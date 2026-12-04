using System.ComponentModel.DataAnnotations;
using System.Reflection;
using System.Text.Json;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.FileProviders;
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
        foreach(var type in Assembly.GetEntryAssembly()!.GetTypes().Where(t=>t.GetCustomAttribute<ShardPageAttribute>() is not null))
        {
            var page=type.GetCustomAttribute<ShardPageAttribute>()!;
            var load=type.GetMethod("Load",BindingFlags.Public|BindingFlags.Instance);
            var endpoint=app.MapGet(page.Route,async(HttpContext context)=>await Execute(context,async()=>{
                if(!await CheckBuild(context,buildId))return;
                var instance=Instance(type,context);
                var data=load is null?new{}:await Invoke(load,instance,Arguments(load,context,null));
                var csrf=context.RequestServices.GetRequiredService<IAntiforgery>().GetAndStoreTokens(context).RequestToken;
                var options=context.RequestServices.GetRequiredService<IOptions<ShardOptions>>().Value;
                var mode=load?.GetCustomAttribute<RenderAttribute>()?.Mode??RenderMode.Client;
                if(mode==RenderMode.Prerender)
                {
                    if(load?.GetCustomAttribute<AllowAnonymousAttribute>() is null||load.GetCustomAttributes().Any(a=>a is IAuthorizeData)||type.GetMethods().Any(m=>m.GetCustomAttribute<ActionAttribute>() is not null))throw new InvalidOperationException("Prerender requires explicit AllowAnonymous, no authorization policy and no actions on the page.");
                    context.Response.Headers["X-Shard-Prerender"]="public";
                }
                var payload=new{key=page.Key,data,csrf,buildId,url=context.Request.Path+context.Request.QueryString,pwa=options.Pwa is not null,ssr=mode!=RenderMode.Client};
                var json=JsonSerializer.Serialize(payload,ShardJson.Options);
                context.Response.Headers.CacheControl="no-store";context.Response.Headers.Vary="X-Shard";
                if(context.Request.Headers["X-Shard"]=="1"){context.Response.ContentType="application/json";await context.Response.WriteAsync(json);return;}
                string body="",head="";
                if(mode!=RenderMode.Client)
                {
                    if(!options.ServerRendering)throw new InvalidOperationException("This page needs AddNodeRenderer().");
                    if(mode==RenderMode.Prerender&&load?.GetCustomAttribute<AllowAnonymousAttribute>() is null)throw new InvalidOperationException("Prerender requires explicit AllowAnonymous.");
                    var rendered=await context.RequestServices.GetRequiredService<NodeRenderer>().RenderAsync(json,context.RequestAborted);body=rendered.Body;head=rendered.Head;
                }
                context.Response.ContentType="text/html; charset=utf-8";
                context.Response.Headers.XContentTypeOptions="nosniff";
                await context.Response.WriteAsync("<!doctype html><html><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\"><link rel=\"stylesheet\" href=\"/_shard/style.css?v="+buildId+"\">"+(options.Pwa is null?"":"<link rel=\"manifest\" href=\"/manifest.webmanifest\">")+head+"</head><body><div id=\"app\">"+body+"</div><script id=\"shard-data\" type=\"application/json\">"+json+"</script><script type=\"module\" src=\"/_shard/app.js?v="+buildId+"\"></script></body></html>");
            }));
            if(load is not null)endpoint.WithMetadata(load.GetCustomAttributes().ToArray());
            conventions.Add(endpoint);
            foreach(var action in type.GetMethods(BindingFlags.Public|BindingFlags.Instance).Where(m=>m.GetCustomAttribute<ActionAttribute>() is not null))
            {
                var name=JsonNamingPolicy.CamelCase.ConvertName(action.Name);
                var path=page.Route.TrimEnd('/')+"/_actions/"+name;
                var post=app.MapPost(path,async(HttpContext context)=>await Execute(context,async()=>{
                    if(!await CheckBuild(context,buildId))return;
                    var limit=context.RequestServices.GetRequiredService<IOptions<ShardOptions>>().Value.MaxActionBytes;
                    var bodyLimit=context.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();if(bodyLimit is {IsReadOnly:false})bodyLimit.MaxRequestBodySize=limit;
                    if(context.Request.ContentLength>limit){context.Response.StatusCode=413;return;}
                    await context.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(context);
                    var inputs=action.GetParameters().Where(p=>p.ParameterType!=typeof(CancellationToken)&&p.GetCustomAttribute<Microsoft.AspNetCore.Mvc.FromServicesAttribute>() is null).ToArray();
                    if(inputs.Length>1)throw new InvalidOperationException("Action supports one input DTO.");
                    object? input=null;
                    if(inputs.Length==1)
                    {
                        var inputType=inputs[0].ParameterType;
                        if(context.Request.HasFormContentType)
                        {
                            var form=await context.Request.ReadFormAsync(context.RequestAborted);
                            var fields=new Dictionary<string,object?>();
                            foreach(var property in inputType.GetProperties())
                            {
                                var key=property.GetCustomAttribute<System.Text.Json.Serialization.JsonPropertyNameAttribute>()?.Name??JsonNamingPolicy.CamelCase.ConvertName(property.Name);
                                if(!form.TryGetValue(key,out var value))continue;
                                var actual=Nullable.GetUnderlyingType(property.PropertyType)??property.PropertyType;
                                fields[key]=Nullable.GetUnderlyingType(property.PropertyType) is not null&&value.ToString()==""?null:actual==typeof(bool)?bool.TryParse(value.ToString(),out var b)?b:throw new BadHttpRequestException("Invalid boolean."):(object)value.ToString();
                            }
                            if(form.Keys.Any(k=>k!="__RequestVerificationToken"&&!inputType.GetProperties().Any(p=>(p.GetCustomAttribute<System.Text.Json.Serialization.JsonPropertyNameAttribute>()?.Name??JsonNamingPolicy.CamelCase.ConvertName(p.Name))==k)))throw new BadHttpRequestException("Unknown input field.");
                            input=JsonSerializer.Deserialize(JsonSerializer.Serialize(fields),inputType,ShardJson.Options);
                        }
                        else
                        {
                            if(context.Request.ContentType?.StartsWith("application/json",StringComparison.OrdinalIgnoreCase)!=true){context.Response.StatusCode=415;return;}
                            using var buffer=new MemoryStream();var chunk=new byte[8192];int count;
                            while((count=await context.Request.Body.ReadAsync(chunk,context.RequestAborted))>0){if(buffer.Length+count>limit){context.Response.StatusCode=413;return;}await buffer.WriteAsync(chunk.AsMemory(0,count),context.RequestAborted);}
                            input=JsonSerializer.Deserialize(buffer.ToArray(),inputType,ShardJson.Options);
                        }
                        if(input is null)throw new BadHttpRequestException("Input is required.");
                        var errors=InputValidation.Validate(input);
                        if(errors.Count>0)
                        {
                            await Result(context,new(422,"invalid",Errors:errors));return;
                        }
                    }
                    var result=await Invoke(action,Instance(type,context),Arguments(action,context,input));
                    if(result is not ShardResult response)throw new InvalidOperationException("Action must return ShardResult.");
                    await Result(context,response);
                }));
                post.WithMetadata(action.GetCustomAttributes().ToArray());
                if(!action.GetCustomAttributes().Any(a=>a is IAuthorizeData or IAllowAnonymous)&&app.Services.GetRequiredService<IOptions<AuthorizationOptions>>().Value.FallbackPolicy is null)post.RequireAuthorization();
                conventions.Add(post);
            }
        }
        app.MapShardPwa(buildId);
        return new Combined(conventions);
    }
    static ShardPageBase Instance(Type type,HttpContext context){var page=(ShardPageBase)Activator.CreateInstance(type)!;page.Context=context;return page;}
    static object?[] Arguments(MethodInfo method,HttpContext context,object? input)=>method.GetParameters().Select(p=>p.ParameterType==typeof(CancellationToken)?(object)context.RequestAborted:p.GetCustomAttribute<Microsoft.AspNetCore.Mvc.FromServicesAttribute>() is not null?context.RequestServices.GetRequiredService(p.ParameterType):input??throw new BadHttpRequestException("Missing input.")).ToArray();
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
