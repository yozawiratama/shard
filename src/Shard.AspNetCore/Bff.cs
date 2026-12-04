using System.Security.Claims;
using System.Security.Cryptography;
using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Shard.AspNetCore;
public sealed class BffOptions
{
    public string Authority{get;set;}="";public string ClientId{get;set;}="";public string ClientSecret{get;set;}="";
    public string DatabasePath{get;set;}=Path.Combine(AppContext.BaseDirectory,".shard/bff.db");
    public string KeyDirectory{get;set;}=Path.Combine(AppContext.BaseDirectory,".shard/keys");
    public string[] Scopes{get;set;}=["openid","profile"];
    public string[] AllowedApiOrigins{get;set;}=[];
    public string RoleClaimType{get;set;}="roles";
    public bool AllowInsecureLocalhost{get;set;}
    public TimeSpan SessionLifetime{get;set;}=TimeSpan.FromHours(8);
    public string? TokenEndpoint{get;set;}
}
public static class BffExtensions
{
    public const string CookieScheme="Shard.Cookie",OidcScheme="Shard.Oidc";
    public static ShardBuilder AddBff(this ShardBuilder builder,Action<BffOptions> configure)
    {
        var options=new BffOptions();configure(options);
        if(!Uri.TryCreate(options.Authority,UriKind.Absolute,out var authority)||authority.Scheme!="https"&&!(options.AllowInsecureLocalhost&&authority.IsLoopback))throw new ArgumentException("BFF requires HTTPS authority (or explicit loopback development exception).");
        if(string.IsNullOrWhiteSpace(options.ClientId)||string.IsNullOrWhiteSpace(options.ClientSecret))throw new ArgumentException("BFF client credentials are required.");
        foreach(var value in options.AllowedApiOrigins.Concat(options.TokenEndpoint is null?Array.Empty<string>():[options.TokenEndpoint]))if(!Uri.TryCreate(value,UriKind.Absolute,out var uri)||uri.Scheme!="https"&&!(options.AllowInsecureLocalhost&&uri.IsLoopback)||!string.IsNullOrEmpty(uri.UserInfo))throw new ArgumentException("BFF API/token endpoints require HTTPS or explicit loopback development transport.");
        builder.Services.AddSingleton(options);builder.Services.AddDataProtection().SetApplicationName("Shard.Bff:"+options.ClientId).PersistKeysToFileSystem(new DirectoryInfo(Path.GetFullPath(options.KeyDirectory)));
        builder.Services.TryAddSingleton<IBffSessionStore,SqliteBffSessionStore>();builder.Services.AddHttpContextAccessor();builder.Services.AddHttpClient("Shard.Bff.Token");builder.Services.AddSingleton<BffTokens>();builder.Services.AddTransient<BffTokenHandler>();
        builder.Services.AddAuthentication(o=>{o.DefaultScheme=CookieScheme;o.DefaultChallengeScheme=CookieScheme;})
        .AddCookie(CookieScheme,o=>{
            o.LoginPath="/_bff/login";o.Cookie.Name="__Host-Shard";o.Cookie.HttpOnly=true;o.Cookie.SecurePolicy=CookieSecurePolicy.Always;o.Cookie.SameSite=SameSiteMode.Lax;o.ExpireTimeSpan=options.SessionLifetime;
            o.Events.OnRedirectToLogin=c=>{if(IsTransport(c.Request))c.Response.StatusCode=401;else c.Response.Redirect(c.RedirectUri);return Task.CompletedTask;};
            o.Events.OnRedirectToAccessDenied=c=>{c.Response.StatusCode=403;return Task.CompletedTask;};
            o.Events.OnValidatePrincipal=async c=>{var id=c.Principal?.FindFirstValue("shard:sid");if(id is null||await c.HttpContext.RequestServices.GetRequiredService<IBffSessionStore>().Get(id,c.HttpContext.RequestAborted) is null)c.RejectPrincipal();};
            o.Events.OnSigningOut=async c=>{var id=c.HttpContext.User.FindFirstValue("shard:sid");if(id is not null){var store=c.HttpContext.RequestServices.GetRequiredService<IBffSessionStore>();await using var lease=await store.Lease(id,c.HttpContext.RequestAborted);await store.Delete(id,c.HttpContext.RequestAborted);}};
        })
        .AddOpenIdConnect(OidcScheme,o=>{
            o.SignInScheme=CookieScheme;o.Authority=options.Authority;o.ClientId=options.ClientId;o.ClientSecret=options.ClientSecret;o.ResponseType="code";o.UsePkce=true;o.SaveTokens=true;o.MapInboundClaims=false;o.RequireHttpsMetadata=!options.AllowInsecureLocalhost;o.TokenValidationParameters.NameClaimType="name";o.TokenValidationParameters.RoleClaimType=options.RoleClaimType;
            o.Scope.Clear();foreach(var scope in options.Scopes)o.Scope.Add(scope);
            o.Events.OnTicketReceived=async c=>{
                var id=Convert.ToHexString(RandomNumberGenerator.GetBytes(32));var access=c.Properties?.GetTokenValue("access_token")??throw new InvalidOperationException("Provider supplied no access token.");
                var expires=DateTimeOffset.TryParse(c.Properties!.GetTokenValue("expires_at"),out var parsed)?parsed:DateTimeOffset.UtcNow.AddMinutes(5);
                await c.HttpContext.RequestServices.GetRequiredService<IBffSessionStore>().Set(id,new(access,c.Properties.GetTokenValue("refresh_token"),expires,DateTimeOffset.UtcNow.Add(options.SessionLifetime),c.Properties.GetTokenValue("id_token")),c.HttpContext.RequestAborted);
                ((ClaimsIdentity)c.Principal!.Identity!).AddClaim(new("shard:sid",id));c.Properties.StoreTokens(Array.Empty<AuthenticationToken>());c.Properties.ExpiresUtc=DateTimeOffset.UtcNow.Add(options.SessionLifetime);
            };
            o.Events.OnRedirectToIdentityProviderForSignOut=c=>{if(c.Properties.Items.TryGetValue("shard:logout-hint",out var hint))c.ProtocolMessage.IdTokenHint=hint;return Task.CompletedTask;};
        });builder.Services.AddAuthorization();return builder;
    }
    internal static bool IsTransport(HttpRequest request)=>request.Headers["X-Shard"]=="1"||request.Path.StartsWithSegments("/_bff/user")||request.Path.Value?.Contains("/_actions/")==true;
    public static void MapShardBff(this WebApplication app)
    {
        app.MapGet("/_bff/login",(string? returnUrl)=>Results.Challenge(new AuthenticationProperties{RedirectUri=returnUrl is not null&&ShardResult.LocalUrl(returnUrl)?returnUrl:"/"},[OidcScheme])).AllowAnonymous();
        app.MapGet("/_bff/user",(HttpContext context)=>Results.Json(new{authenticated=true,name=context.User.Identity?.Name,roles=context.User.FindAll(ClaimTypes.Role).Concat(context.User.FindAll(app.Services.GetRequiredService<BffOptions>().RoleClaimType)).Select(c=>c.Value).Distinct()})).RequireAuthorization();
        app.MapPost("/_bff/logout",async(HttpContext context)=>{
            try{await context.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(context);}catch(AntiforgeryValidationException){return Results.BadRequest();}
            var properties=new AuthenticationProperties{RedirectUri="/"};
            var sid=context.User.FindFirstValue("shard:sid");
            if(sid is not null&&await context.RequestServices.GetRequiredService<IBffSessionStore>().Get(sid,context.RequestAborted) is {IdToken:not null} session)properties.Items["shard:logout-hint"]=session.IdToken;
            return Results.SignOut(properties,[CookieScheme,OidcScheme]);
        }).RequireAuthorization();
    }
}
public sealed class BffTokens(IBffSessionStore store,IHttpClientFactory clients,BffOptions options,IOptionsMonitor<OpenIdConnectOptions> oidc)
{
    public async Task<string?> AccessToken(string id,CancellationToken ct=default)
    {
        await using var lease=await store.Lease(id,ct);var session=await store.Get(id,ct);if(session is null)return null;
        if(session.AccessExpires>DateTimeOffset.UtcNow.AddSeconds(30))return session.AccessToken;
        if(session.RefreshToken is null){await store.Delete(id,ct);return null;}
        var endpoint=options.TokenEndpoint??(await oidc.Get(BffExtensions.OidcScheme).ConfigurationManager!.GetConfigurationAsync(ct)).TokenEndpoint;
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);timeout.CancelAfter(TimeSpan.FromSeconds(10));
        using var content=new FormUrlEncodedContent(new Dictionary<string,string>{{"grant_type","refresh_token"},{"refresh_token",session.RefreshToken},{"client_id",options.ClientId},{"client_secret",options.ClientSecret}});
        using var response=await clients.CreateClient("Shard.Bff.Token").PostAsync(endpoint,content,timeout.Token);
        if(!response.IsSuccessStatusCode){if((int)response.StatusCode is 400 or 401)await store.Delete(id,ct);return null;}
        using var payload=JsonDocument.Parse(await response.Content.ReadAsStringAsync(timeout.Token));
        var access=payload.RootElement.GetProperty("access_token").GetString()??throw new InvalidOperationException("Provider supplied no access token.");
        var refresh=payload.RootElement.TryGetProperty("refresh_token",out var value)?value.GetString():session.RefreshToken;
        var lifetime=payload.RootElement.TryGetProperty("expires_in",out var seconds)?seconds.GetInt32():300;
        await store.Set(id,session with{AccessToken=access,RefreshToken=refresh,AccessExpires=DateTimeOffset.UtcNow.AddSeconds(lifetime)},ct);return access;
    }
}
public sealed class BffTokenHandler(IHttpContextAccessor context,BffTokens tokens,BffOptions options):DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
    {
        if(request.RequestUri is null||!options.AllowedApiOrigins.Any(origin=>Uri.Compare(new Uri(origin),request.RequestUri,UriComponents.SchemeAndServer,UriFormat.SafeUnescaped,StringComparison.OrdinalIgnoreCase)==0))throw new InvalidOperationException("Downstream origin is not registered.");
        var id=context.HttpContext?.User.FindFirstValue("shard:sid");if(id is null)return new(HttpStatusCode.Unauthorized);
        var token=await tokens.AccessToken(id,ct);if(token is null)return new(HttpStatusCode.Unauthorized);
        request.Headers.Authorization=new("Bearer",token);return await base.SendAsync(request,ct);
    }
}
