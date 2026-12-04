using Demo;
using Shard.AspNetCore;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
var builder=WebApplication.CreateBuilder(args);
var data=builder.Configuration["DataDirectory"]??Path.Combine(builder.Environment.ContentRootPath,"App_Data");
builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(data,"keys")));
builder.Services.AddSingleton(new Repository(Path.Combine(data,"shard.db")));
builder.Services.AddAuthentication("Demo").AddCookie("Demo",o=>{
    o.Cookie.Name="Shard.Demo";o.Cookie.HttpOnly=true;o.Cookie.SameSite=SameSiteMode.Lax;o.Cookie.SecurePolicy=builder.Environment.IsDevelopment()?CookieSecurePolicy.SameAsRequest:CookieSecurePolicy.Always;o.LoginPath="/demo/login";
    o.Events.OnRedirectToLogin=c=>{if(c.Request.Headers["X-Shard"]=="1"||c.Request.Path.Value?.Contains("/_actions/")==true)c.Response.StatusCode=401;else c.Response.Redirect(c.RedirectUri);return Task.CompletedTask;};
    o.Events.OnRedirectToAccessDenied=c=>{c.Response.StatusCode=403;return Task.CompletedTask;};
});
builder.Services.AddAuthorization(o=>{
    o.AddPolicy("SignedIn",p=>p.RequireAuthenticatedUser().RequireClaim("sub"));
    o.AddPolicy("Posts.Edit",p=>p.RequireAuthenticatedUser().RequireClaim("sub").RequireRole("Author","Editor"));
    o.AddPolicy("Posts.Publish",p=>p.RequireAuthenticatedUser().RequireClaim("sub").RequireRole("Editor"));
});
builder.Services.AddShard().AddNodeRenderer().AddPwa(o=>{o.Name="Shard Example";o.StartUrl="/";});
var app=builder.Build();
app.UseExceptionHandler(error=>error.Run(context=>Results.Problem(title:"Terjadi kesalahan server.",statusCode:500).ExecuteAsync(context)));
app.UseAuthentication();app.UseAuthorization();app.MapShard();app.Run();
