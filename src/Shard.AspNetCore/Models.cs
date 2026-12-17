using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Shard.AspNetCore;

[AttributeUsage(AttributeTargets.Class)]
public sealed class ShardPageAttribute(string route, string key) : Attribute
{ public string Route => route; public string Key => key; }
/// <summary>Marks the generated class of apps/_Layout.shard.</summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class ShardLayoutAttribute : Attribute;
/// <summary>Page-level (@attribute): the page has no endpoints outside the Development environment.</summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class DevelopmentOnlyAttribute : Attribute;
[AttributeUsage(AttributeTargets.Method)]
public sealed class ActionAttribute : Attribute;
/// <summary>Generated for @inject: the property resolves a service per request; checked at startup.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class InjectAttribute : Attribute;
public enum RenderMode { Client, Server, Prerender }
[AttributeUsage(AttributeTargets.Method)]
public sealed class RenderAttribute(RenderMode mode) : Attribute { public RenderMode Mode => mode; }
public sealed class PageNotFoundException : Exception;
public sealed class PageRoute(HttpContext context)
{
    public string RequiredString(string name) => context.Request.RouteValues[name]?.ToString() ?? throw new BadHttpRequestException("Missing route value.");
    public int RequiredInt(string name) => int.TryParse(RequiredString(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : throw new BadHttpRequestException("Invalid route integer.");
}
public abstract class ShardPageBase
{
    internal HttpContext Context { get; set; } = null!;
    protected ClaimsPrincipal User => Context.User;
    protected HttpContext HttpContext => Context;
    /// <summary>Resolves a request service; @inject declarations use it.</summary>
    protected T Service<T>() where T : notnull => Context.RequestServices.GetRequiredService<T>();
    protected PageRoute Route => new(Context);
    // Short forms of ShardResult for actions.
    protected static ShardResult Refresh() => ShardResult.Refresh();
    protected static ShardResult Redirect(string url) => ShardResult.Redirect(url);
    protected static ShardResult Invalid(string field, string message) => ShardResult.Invalid(field, message);
    protected static ShardResult NotFound() => ShardResult.NotFound();
    protected static ShardResult Conflict(string message) => ShardResult.Conflict(message);
    /// <summary>Signs in with the claims "sub", name and roles under the given authentication scheme.</summary>
    protected Task SignIn(string scheme, string subject, string? name = null, IEnumerable<string>? roles = null)
    {
        var claims = new List<Claim> { new("sub", subject), new(ClaimTypes.Name, name ?? subject) };
        claims.AddRange((roles ?? []).Select(role => new Claim(ClaimTypes.Role, role)));
        return Context.SignInAsync(scheme, new ClaimsPrincipal(new ClaimsIdentity(claims, scheme)));
    }
    protected Task SignOut(string scheme) => Context.SignOutAsync(scheme);
}
public sealed record ShardResult(int Status, string Kind, string? Url = null, IReadOnlyDictionary<string,string>? Errors = null)
{
    public static ShardResult Refresh() => new(200, "refresh");
    public static ShardResult Redirect(string url)
    {
        if (!LocalUrl(url)) throw new ArgumentException("Redirect must be an application-local URL.", nameof(url));
        return new(200, "redirect", url);
    }
    public static ShardResult Invalid(string field, string message) => new(422,"invalid",Errors:new Dictionary<string,string>{{field,message}});
    public static ShardResult NotFound() => new(404,"notFound");
    public static ShardResult Conflict(string message) => new(409,"conflict",Errors:new Dictionary<string,string>{{"_form",message}});
    internal static bool LocalUrl(string url) => url.StartsWith('/') && !url.StartsWith("//") && !url.Contains('\\') && !url.Any(char.IsControl);
}
public sealed class ShardOptions
{
    public bool ServerRendering { get; set; }
    public TimeSpan RenderTimeout { get; set; } = TimeSpan.FromSeconds(10);
    public long MaxActionBytes { get; set; } = 131072;
    public string NodeExecutable { get; set; } = "node";
    public PwaOptions? Pwa { get; set; }
}
public sealed class ShardBuilder(IServiceCollection services)
{
    public IServiceCollection Services => services;
    public ShardBuilder AddNodeRenderer(Action<ShardOptions>? configure = null)
    { services.Configure<ShardOptions>(o=>{o.ServerRendering=true;configure?.Invoke(o);});return this; }
    public ShardBuilder AddPwa(Action<PwaOptions> configure)
    { services.Configure<ShardOptions>(o=>{o.Pwa=new();configure(o.Pwa);});return this; }
}
public static class ShardJson
{
    public static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.Web)
    {
        RespectRequiredConstructorParameters=true,
        UnmappedMemberHandling=System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow,
        Converters={new Int64StringConverter(),new UInt64StringConverter(),new DecimalStringConverter()}
    };
}
