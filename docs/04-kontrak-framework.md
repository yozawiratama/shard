# Shard0.3 preview contract

## Language and routes

The first non-whitespace token is @{. Its matching closing brace ends C# member declarations. Roslyn handles comments, strings, interpolation and nested braces. Using directives are allowed at the top of the block. The remaining source is standard Svelte5 (including TypeScript). The projection preserves source line/column offsets; generated C# has #line mappings.

| File | URL | Import key |
|---|---|---|
| apps/Index.shard | / | index |
| apps/List.shard | /list | list |
| apps/blog/[slug].shard | /blog/{slug} | blog/[slug] |
| apps/admin/Index.shard | /admin | admin/index |

Paths normalize to lowercase. Names use letters, numbers, dash and underscore; parameters start with a letter. Duplicate normalized routes, repeated parameter names and _actions segments fail compilation. Reserved framework URLs include /_shard, /_bff, manifest and service-worker paths. Nested .svelte components belong in ui/ or another ordinary component directory; .shard files are route pages.

## Load and Action

A page may have one public non-static Load(), returning a named DTO or Task/ValueTask of that DTO. No Load means empty props. DI parameters use [FromServices]; CancellationToken is request-bound. Route.RequiredString/RequiredInt read route parameters. User and HttpContext are available only in server code. Instances are created per request. Mutable/static page state is rejected; keep shared state in services with explicit lifetime.

Only public instance methods marked [Action] become POST endpoints. They return ShardResult, Task<ShardResult> or ValueTask<ShardResult>, with at most one input DTO. No overloads. Each mutation checks its own authorization metadata and antiforgery token. Without explicit metadata or fallback policy, actions require authentication. Load authorization is not inherited by its actions.

Import {add, useActions, type PageData} from 'shard:pages/todo'. Form uses an action descriptor; useActions() returns typed callable functions. JavaScript keywords are supported with an import alias (for example delete as remove); useActions is reserved for the generated helper. Actions on parameterized other pages need explicit routeArgs. Result kinds are refresh, redirect(local only), invalid422, notFound404 and conflict409. A committed mutation followed by failed refresh is reported as saved/refreshFailed; it is never automatically resubmitted.

## Serialization and validation

Only public JSON-visible DTO properties are exposed. JSON camelCase, JsonPropertyName, nullable properties, lists, string dictionaries, numeric enums and standard dates are reflected into generated TypeScript. Int64/UInt64/decimal serialize as invariant strings; byte[] as base64 string. Unsupported System types, object/dynamic, custom converters, extension data, number-handling overrides, deep/recursive types and unsafe enum integers fail contract generation. Project complex domain types into bounded DTOs.

Inputs reject unknown JSON/form fields. JSON uses one DTO; form transport supports flat scalar properties. DataAnnotations run recursively on nested reference DTOs/lists with field paths (for example address.city). Annotations on positional record parameters must target property: to participate. SchemaForm infers controls for scalar fields; unsupported controls require an explicit snippet. Default action body limit128KiB is configurable. Files/streaming need dedicated ASP.NET endpoints.

## Transport and rendering

GET returns a shell+DTO; X-Shard:1 requests return JSON. Responses use no-store and Vary:X-Shard. Bootstrap JSON uses the safe System.Text.Json encoder. X-Shard-Build mismatches return409/reload. Asset URLs include the build ID. Successful navigation replaces props, updates history and aborts superseded loads. Failed navigation leaves the current view and exposes an alert. BFF login links use native navigation. Add data-shard-reload to links for other native endpoints. Shard Form enhancement requires JavaScript; there is no no-JS validation/render fallback in0.3 preview.

CSR default; [Render(RenderMode.Server)] opts into SSR. [AllowAnonymous,Render(RenderMode.Prerender)] opts into public static export and forbids actions/auth policies on that page. Static exports strip CSRF, use full-document navigation and preserve local Svelte interactions. Server routes continue to use per-request rendering unless exported.

## Experimental API surface

Current experimental surface (subject to change): .shard syntax; routing above; AddShard/MapShard; Load/Action/Render; ShardResult; PageRoute; Node/PWA/BFF option types; Form/SchemaForm/Table/ResourcePage; typed action descriptors. Generated filenames, compiler worker protocol, renderer wire format and internal JSON manifests are implementation details. See support matrix for constraints. Build/runtime/frontend/compiler versions must match.
