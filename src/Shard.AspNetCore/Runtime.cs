using System.ComponentModel.DataAnnotations;
using System.Reflection;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Shard.AspNetCore;

public static class ShardExtensions
{
    public static ShardBuilder AddShard(this IServiceCollection services, Action<ShardOptions>? configure=null)
    {
        services.AddOptions<ShardOptions>();if(configure is not null)services.Configure(configure);
        services.AddAntiforgery(o=>o.HeaderName="X-CSRF-TOKEN");
        services.TryAddSingleton<NodeRenderer>();
        services.AddHostedService(sp=>sp.GetRequiredService<NodeRenderer>());
        return new(services);
    }
    public static IEndpointConventionBuilder MapShard(this WebApplication app)
    {
        var conventions=new List<IEndpointConventionBuilder>();
        var assets=Path.Combine(AppContext.BaseDirectory,"shard-assets");
        var publicAssets=Path.Combine(assets,"public");
        if(Directory.Exists(publicAssets))app.UseStaticFiles(new StaticFileOptions{FileProvider=new PhysicalFileProvider(publicAssets),RequestPath="/_shard",OnPrepareResponse=c=>c.Context.Response.Headers.CacheControl="no-cache"});
        var buildPath=Path.Combine(assets,"build-id.txt");
        var buildId=File.Exists(buildPath)?File.ReadAllText(buildPath).Trim():"development";
        var types=Assembly.GetEntryAssembly()!.GetTypes();
        var isService=app.Services.GetService<IServiceProviderIsService>();
        // The root layout loads its own data for every page. It never carries authorization:
        // each page stays the only place that says who may open it.
        var layoutType=types.FirstOrDefault(t=>t.GetCustomAttribute<ShardLayoutAttribute>() is not null);
        var layoutMethod=layoutType?.GetMethod("Load",BindingFlags.Public|BindingFlags.Instance);
        if(layoutMethod?.GetCustomAttributes().Any(a=>a is IAuthorizeData)==true)throw new InvalidOperationException("_Layout Load runs for every page and cannot carry authorization; authorize pages explicitly.");
        var layoutLoad=layoutMethod is null?null:new MethodPlan(layoutMethod,"_Layout",false,isService);
        // @inject services must exist at startup, like inferred service parameters.
        foreach(var type in types.Where(t=>t.GetCustomAttribute<ShardPageAttribute>() is not null||t.GetCustomAttribute<ShardLayoutAttribute>() is not null))
            foreach(var property in type.GetProperties(BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public).Where(p=>p.GetCustomAttribute<InjectAttribute>() is not null))
                if(isService is not null&&!isService.IsService(property.PropertyType))
                    throw new InvalidOperationException((type.GetCustomAttribute<ShardPageAttribute>()?.Key??"_Layout")+": @inject "+property.PropertyType+" "+property.Name+" is not a registered service.");
        foreach(var type in types.Where(t=>t.GetCustomAttribute<ShardPageAttribute>() is not null))
        {
            var page=type.GetCustomAttribute<ShardPageAttribute>()!;
            // Page-level attributes (@attribute) apply to Load and to every action of the page.
            var pageMetadata=type.GetCustomAttributes().Where(a=>a is not ShardPageAttribute and not DevelopmentOnlyAttribute&&a.GetType().Namespace?.StartsWith("System.",StringComparison.Ordinal)!=true).ToArray();
            if(pageMetadata.Any(a=>a is IAllowAnonymous))throw new InvalidOperationException("Page-level [AllowAnonymous] is not supported ("+page.Key+"); mark Load and each Action explicitly.");
            // A development-only page has no endpoints at all outside Development.
            if(type.GetCustomAttribute<DevelopmentOnlyAttribute>() is not null&&!app.Environment.IsDevelopment())continue;
            var loadMethod=type.GetMethod("Load",BindingFlags.Public|BindingFlags.Instance);
            var load=loadMethod is null?null:new MethodPlan(loadMethod,page.Key,false,isService);
            var actions=type.GetMethods(BindingFlags.Public|BindingFlags.Instance).Where(m=>m.GetCustomAttribute<ActionAttribute>() is not null).ToArray();
            var mode=loadMethod?.GetCustomAttribute<RenderAttribute>()?.Mode??RenderMode.Client;
            var endpoint=app.MapGet(page.Route,async(HttpContext context)=>await Execute(context,async()=>{
                if(!await CheckBuild(context,buildId))return;
                var instance=Instance(type,context);
                var data=load is null?new{}:await Invoke(load.Method,instance,load.Arguments(context,null,null));
                var csrf=context.RequestServices.GetRequiredService<IAntiforgery>().GetAndStoreTokens(context).RequestToken;
                var options=context.RequestServices.GetRequiredService<IOptions<ShardOptions>>().Value;
                if(mode==RenderMode.Prerender)
                {
                    if(loadMethod?.GetCustomAttribute<AllowAnonymousAttribute>() is null||loadMethod.GetCustomAttributes().Concat(pageMetadata).Any(a=>a is IAuthorizeData)||actions.Length>0)throw new InvalidOperationException("Prerender requires explicit AllowAnonymous, no authorization policy and no actions on the page.");
                    context.Response.Headers["X-Shard-Prerender"]="public";
                }
                object? layout=null;
                if(layoutLoad is not null)
                {
                    // A prerendered page is public output: its layout must not see the signed-in user.
                    var user=context.User;if(mode==RenderMode.Prerender)context.User=new ClaimsPrincipal(new ClaimsIdentity());
                    try{layout=await Invoke(layoutLoad.Method,Instance(layoutType!,context),layoutLoad.Arguments(context,null,null));}finally{context.User=user;}
                }
                var payload=new{key=page.Key,data,layout,csrf,buildId,url=context.Request.Path+context.Request.QueryString,pwa=options.Pwa is not null,ssr=mode!=RenderMode.Client};
                var json=JsonSerializer.Serialize(payload,ShardJson.Options);
                context.Response.Headers.CacheControl="no-store";context.Response.Headers.Vary="X-Shard";
                if(context.Request.Headers["X-Shard"]=="1"){context.Response.ContentType="application/json";await context.Response.WriteAsync(json);return;}
                string body="",head="";
                if(mode!=RenderMode.Client)
                {
                    if(!options.ServerRendering)throw new InvalidOperationException("This page needs AddNodeRenderer().");
                    if(mode==RenderMode.Prerender&&loadMethod?.GetCustomAttribute<AllowAnonymousAttribute>() is null)throw new InvalidOperationException("Prerender requires explicit AllowAnonymous.");
                    var rendered=await context.RequestServices.GetRequiredService<NodeRenderer>().RenderAsync(json,context.RequestAborted);body=rendered.Body;head=rendered.Head;
                }
                context.Response.ContentType="text/html; charset=utf-8";
                context.Response.Headers.XContentTypeOptions="nosniff";
                await context.Response.WriteAsync("<!doctype html><html><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\"><link rel=\"stylesheet\" href=\"/_shard/style.css?v="+buildId+"\">"+(options.Pwa is null?"":"<link rel=\"manifest\" href=\"/manifest.webmanifest\">")+head+"</head><body><div id=\"app\">"+body+"</div><script id=\"shard-data\" type=\"application/json\">"+json+"</script><script type=\"module\" src=\"/_shard/app.js?v="+buildId+"\"></script></body></html>");
            }));
            var loadMetadata=pageMetadata.Concat(loadMethod?.GetCustomAttributes()??[]).ToArray();
            if(loadMetadata.Length>0)endpoint.WithMetadata(loadMetadata);
            conventions.Add(endpoint);
            foreach(var action in actions)
            {
                var plan=new MethodPlan(action,page.Key,true,isService);
                var name=JsonNamingPolicy.CamelCase.ConvertName(action.Name);
                var path=page.Route.TrimEnd('/')+"/_actions/"+name;
                var post=app.MapPost(path,async(HttpContext context)=>await Execute(context,async()=>{
                    if(!await CheckBuild(context,buildId))return;
                    var limit=context.RequestServices.GetRequiredService<IOptions<ShardOptions>>().Value.MaxActionBytes;
                    var bodyLimit=context.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();if(bodyLimit is {IsReadOnly:false})bodyLimit.MaxRequestBodySize=limit;
                    if(context.Request.ContentLength>limit){context.Response.StatusCode=413;return;}
                    await context.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(context);
                    var instance=Instance(type,context);
                    object? input=null;Dictionary<string,object?>? values=null;
                    if(plan.HasInput)
                    {
                        byte[] json;
                        if(context.Request.HasFormContentType)
                        {
                            var form=await context.Request.ReadFormAsync(context.RequestAborted);
                            var fields=new Dictionary<string,object?>();
                            foreach(var (key,fieldType) in plan.FormFields)
                            {
                                if(!form.TryGetValue(key,out var value))continue;
                                var actual=Nullable.GetUnderlyingType(fieldType)??fieldType;
                                fields[key]=Nullable.GetUnderlyingType(fieldType) is not null&&value.ToString()==""?null:actual==typeof(bool)?bool.TryParse(value.ToString(),out var b)?b:throw new BadHttpRequestException("Invalid boolean."):(object)value.ToString();
                            }
                            if(form.Keys.Any(k=>k!="__RequestVerificationToken"&&!plan.FormFields.Any(f=>f.Key==k)))throw new BadHttpRequestException("Unknown input field.");
                            json=JsonSerializer.SerializeToUtf8Bytes(fields);
                        }
                        else
                        {
                            if(context.Request.ContentType?.StartsWith("application/json",StringComparison.OrdinalIgnoreCase)!=true){context.Response.StatusCode=415;return;}
                            using var buffer=new MemoryStream();var chunk=new byte[8192];int count;
                            while((count=await context.Request.Body.ReadAsync(chunk,context.RequestAborted))>0){if(buffer.Length+count>limit){context.Response.StatusCode=413;return;}await buffer.WriteAsync(chunk.AsMemory(0,count),context.RequestAborted);}
                            json=buffer.ToArray();
                        }
                        Dictionary<string,string> errors;
                        if(plan.Dto is not null)
                        {
                            input=JsonSerializer.Deserialize(json,plan.Dto.Info.ParameterType,ShardJson.Options);
                            if(input is null)throw new BadHttpRequestException("Input is required.");
                            errors=InputValidation.Validate(input);
                        }
                        else{values=plan.BindValues(json);errors=plan.ValidateValues(instance,values);}
                        if(errors.Count>0)
                        {
                            await Result(context,new(422,"invalid",Errors:errors));return;
                        }
                    }
                    var result=await Invoke(action,instance,plan.Arguments(context,input,values));
                    if(result is not ShardResult response)throw new InvalidOperationException("Action must return ShardResult.");
                    await Result(context,response);
                }));
                var actionMetadata=pageMetadata.Concat(action.GetCustomAttributes()).ToArray();
                post.WithMetadata(actionMetadata);
                if(!actionMetadata.Any(a=>a is IAuthorizeData or IAllowAnonymous)&&app.Services.GetRequiredService<IOptions<AuthorizationOptions>>().Value.FallbackPolicy is null)post.RequireAuthorization();
                conventions.Add(post);
            }
        }
        app.MapShardPwa(buildId);
        return new Combined(conventions);
    }
    static ShardPageBase Instance(Type type,HttpContext context){var page=(ShardPageBase)Activator.CreateInstance(type)!;page.Context=context;return page;}
    static async Task<object?> Invoke(MethodInfo method,object instance,object?[] parameters)
    {
        object? value;
        try{value=method.Invoke(instance,parameters);}catch(TargetInvocationException e)when(e.InnerException is not null){System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e.InnerException).Throw();throw;}
        if(value is Task task){await task;return task.GetType().GetProperty("Result")?.GetValue(task);}
        if(value is not null&&value.GetType().IsGenericType&&value.GetType().GetGenericTypeDefinition()==typeof(ValueTask<>)){var taskValue=(Task)value.GetType().GetMethod("AsTask")!.Invoke(value,null)!;await taskValue;return taskValue.GetType().GetProperty("Result")!.GetValue(taskValue);}
        return value;
    }
    static async Task<bool> CheckBuild(HttpContext context,string id)
    {if(context.Request.Headers.TryGetValue("X-Shard-Build",out var supplied)&&supplied!=id){context.Response.StatusCode=409;context.Response.ContentType="application/json";await context.Response.WriteAsync("{\"kind\":\"reload\"}");return false;}return true;}
    static async Task Result(HttpContext context,ShardResult result){context.Response.StatusCode=result.Status;context.Response.Headers.CacheControl="no-store";context.Response.ContentType="application/json";await context.Response.WriteAsync(JsonSerializer.Serialize(result,ShardJson.Options));}
    static async Task Execute(HttpContext context,Func<Task> action)
    {
        try{await action();}
        catch(PageNotFoundException){context.Response.StatusCode=404;}
        catch(AntiforgeryValidationException){context.Response.StatusCode=400;}
        catch(JsonException){context.Response.StatusCode=400;}
        catch(BadHttpRequestException error){context.Response.StatusCode=error.StatusCode;}
    }
    sealed class Combined(IEnumerable<IEndpointConventionBuilder> endpoints):IEndpointConventionBuilder
    {public void Add(Action<EndpointBuilder> convention){foreach(var endpoint in endpoints)endpoint.Add(convention);}}
}
