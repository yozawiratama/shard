# Growing an application

Keep normal ASP.NET Core middleware, DI, cookie/OIDC authentication and policies. Set policy metadata on Load and every Action; filter rows by the authenticated account in the service. UI permission flags improve presentation, while server policy/ownership checks enforce access.

## SSR and prerender

```csharp
builder.Services.AddShard().AddNodeRenderer();
// On a page Load method:
[Render(RenderMode.Server)]
// Public static export instead:
[AllowAnonymous, Render(RenderMode.Prerender)]
```

The deployed host needs Node22.12+ for SSR. Renderer startup and calls have a configurable timeout, and failure is an error rather than silently switching mode. Only shard-assets/public is served. Protect private server bundles on the host like other executable application files. Static output does not need .NET or Node at runtime.

```sh
# Start the built application locally first, then export only opted-in routes:
npx shard prerender --url http://127.0.0.1:5088 --out dist --routes /about --assets bin/Release/net10.0/shard-assets/public
```

Prerender never sends cookies. Review public DTOs as public content. No dynamic-route discovery: pass every desired URL explicitly. Serve dist with directory-index support. Authenticated CSR/SSR pages cannot be exported.

## PWA

```csharp
builder.Services.AddShard().AddPwa(o => {
    o.Name = "My application";
    o.StartUrl = "/";
});
```

Manifest, icon and service worker are provided. HTTPS is needed outside localhost. Cache policy is AssetsOnly: account HTML, JSON and mutations never enter the automatic cache. Failed offline navigation shows a neutral connection-required page. Listen for shard:update-available and call activateUpdate() to activate a waiting worker. Assets include build IDs so an old worker cannot return old JavaScript for a new server shell.

createOfflineStore(accountScope) provides explicit IndexedDB get/set/remove/clear. Choose a stable account identifier and clear it on logout; Shard does not infer account scope or synchronize offline mutations. Secure browser storage remains the application's responsibility.

## BFF

```csharp
builder.Services.AddShard().AddBff(o => {
    o.Authority = builder.Configuration["Oidc:Authority"]!;
    o.ClientId = builder.Configuration["Oidc:ClientId"]!;
    o.ClientSecret = builder.Configuration["Oidc:ClientSecret"]!;
    o.DatabasePath = "/persistent/shard/bff.db";
    o.KeyDirectory = "/persistent/shard/keys";
    o.AllowedApiOrigins = ["https://api.example.com"];
    o.Scopes = ["openid", "profile", "offline_access"];
});
builder.Services.AddHttpClient("api", c => c.BaseAddress = new Uri("https://api.example.com"))
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false })
    .AddHttpMessageHandler<BffTokenHandler>();
// After Build:
app.UseAuthentication();
app.UseAuthorization();
app.MapShard();
app.MapShardBff();
```

This uses code+PKCE, native OIDC validation and HttpOnly/Secure cookies. A random session ID links the cookie to encrypted server-side tokens. Access tokens are attached only by the registered downstream handler. Refresh rotation is serialized by a SQLite lease across processes sharing one host/database/keyring. Keep keyring and database permissions restricted and persistent; encryption keys beside the database do not protect a compromised host.

GET /_bff/login accepts a local returnUrl. GET /_bff/user requires login. POST /_bff/logout requires antiforgery, deletes the server session and initiates provider signout. Use a native Form enhance={false} for OIDC logout. Cookie copies cannot revive the revoked session. External provider session revocation/front-channel/back-channel logout integration is provider-specific and not included.

The SQLite store is for one host with shared local files. Do not put it on NFS for multi-host deployments. Replace IBffSessionStore with a distributed implementation that preserves its lease/expiration contract. Real-provider interoperability and hosted TLS remain deployment acceptance; fixture evidence does not prove every provider configuration.
