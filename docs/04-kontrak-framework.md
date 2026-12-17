# Shard0.4 preview contract

## Language and routes

A page begins with Shard declarations (see below), markup, or the classic @{ block, whose matching closing brace ends C# member declarations. Roslyn handles comments, strings, interpolation and nested braces. Using directives are allowed at the top of the block, but a page rarely needs one: every block starts with the same default set in the build and in the editor (System, System.Collections.Generic, System.Linq, System.Threading, System.Threading.Tasks, System.ComponentModel.DataAnnotations, System.Security.Claims, Microsoft.AspNetCore.Authentication, Authorization, Hosting, Http and Mvc, Microsoft.Extensions.Hosting, Shard.AspNetCore). Write a using only for your own namespaces. The remaining source is standard Svelte5 (including TypeScript). The projection preserves source line/column offsets; generated C# has #line mappings.

| File | URL | Import key |
|---|---|---|
| apps/Index.shard | / | index |
| apps/List.shard | /list | list |
| apps/blog/[slug].shard | /blog/{slug} | blog/[slug] |
| apps/admin/Index.shard | /admin | admin/index |

Paths normalize to lowercase. Names use letters, numbers, dash and underscore; parameters start with a letter. Duplicate normalized routes, repeated parameter names and _actions segments fail compilation. Reserved framework URLs include /_shard, /_bff, manifest and service-worker paths. Nested .svelte components belong in ui/ or another ordinary component directory; .shard files are route pages.

### Shard declarations

A page starts with Shard declarations, then the Svelte component. Bodies are C#; the declarations are Shard:

```svelte
@page requires SignedIn
@use Demo
@inject Repository db

@load => new Data(db.Todos(Owner))

@action add(text: string(..200)) {
    db.AddTodo(Owner, text.Trim());
}

@action remove(id: int(1..), version: int(1..)) => Outcome(db.SetTodo(Owner, id, version, null))

@{
    public record Data(List<Todo> Items);
    string Owner => User.FindFirstValue("sub")!;
    ShardResult Outcome(string result) => result == "ok" ? Refresh() : Conflict("Muat ulang dahulu.");
}
```

| Declaration | Meaning |
|---|---|
| @page dev | the page has endpoints only in Development |
| @page requires P | policy P for @load and every @action (repeatable) |
| @use N | using N; |
| @inject T name | service T resolved per request; an unregistered service stops startup |
| @load ... => expr or { ... } | Load, returning the page's record named Data |
| @action name(input) ... => expr or { ... } | a POST action; a block that ends without return refreshes the page |
| anyone / requires P | on @load or @action: AllowAnonymous / policy P (@page anyone is rejected) |
| render server / render prerender | on @load: SSR / public static export |
| no access clause | the existing default: actions require a signed-in user |
| @{ ... } | ordinary C# members: records, helpers, properties |

Input is written name: type. A string is required unless written name?: string. string(..200) and string(3..50) set length, int(1..) and double(0..1) set a range, "a" | "b" is a choice (a select in Field), matches /regex/ adds a pattern. Other types (bool, long, decimal, Guid, dates, lists) are written by their C# name. A C# validation attribute may stand in front of an input, for example [EmailAddress] email: string or [Display(Name = "Tugas")] text: string. Labels and control shape belong in the markup: Field label="Judul", and rows turns a text field into a textarea. Form values={{ id: row.id }} sends fixed inputs with their own types.

A page that is only markup needs no declaration. The classic form, a leading @{ } block with [Action] methods, keeps working; each page uses one form. Errors in declarations and in C# bodies are reported at their .shard line and column, in the build and in the editor.

### Page attributes

Lines of the form @attribute [..] at the top of the block (before any member; blank lines, // comments and single-line usings may sit between them) put attributes on the page itself. They apply to Load and to every action, so a policy is written once, for example @attribute [Authorize(Policy = "SignedIn")].

Method attributes still combine with them: a second [Authorize] on an action adds its policy, and [AllowAnonymous] on one action opens only that action. Page-level [AllowAnonymous] is rejected at compile time and at startup; anonymous access stays a decision written on each Load/Action. @attribute [DevelopmentOnly] maps no endpoint for the page outside the Development environment (the page's Svelte markup is still part of the public bundle, so keep secrets on the server side). Errors in an attribute line are reported on that line.

### Root layout

apps/_Layout.shard is not a route. Its component wraps every page, receives a children snippet and stays mounted across navigation. Its optional Load returns layout data, typed as LayoutData/LayoutProps from 'shard:layout' (let { name, children }: LayoutProps = $props()), and any page or component reads the same data with useLayout() from 'shard:layout'. See samples/Hello/apps/_Layout.shard.

Layout Load runs on every page request, including client navigation, so keep it cheap. It takes services only and cannot carry authorization, actions or @attribute: a layout never decides who may open a page. On a [Render(RenderMode.Prerender)] page it runs as an anonymous user, so public output never contains the signed-in user's data. Only the root layout exists; nested layouts are not supported. A project without _Layout.shard behaves as before.

## Load and Action

A page may have one public non-static Load(), returning a named DTO or Task/ValueTask of that DTO. No Load means empty props. Parameters are classified by a fixed rule that never depends on what is registered in DI: CancellationToken is request-bound; a plain value (string, number, bool, enum, Guid, date types, their nullable forms, arrays/lists) or a record is request input; anything else is a service resolved from DI ([FromServices] forces a service). Load takes services only. A parameter that is neither input nor a registered service stops the application at startup instead of being bound from the request. Route.RequiredString/RequiredInt read route parameters. User and HttpContext are available only in server code. Instances are created per request. Mutable/static page state is rejected; keep shared state in services with explicit lifetime.

Only public instance methods marked [Action] become POST endpoints. They return ShardResult, Task<ShardResult> or ValueTask<ShardResult>, with input written either as plain parameters (Add([Required, StringLength(200)] string text, Repository db)) or as one record, never both. With plain parameters a missing parameter that has no default and is not nullable is a 400, as is an unknown field or a null for a non-nullable parameter; validation attributes on the parameters produce 422 with the parameter's camelCase name as field. No overloads. Each mutation checks its own authorization metadata and antiforgery token. Without explicit metadata (on the action or the page) or fallback policy, actions require authentication. Authorization on Load is not inherited by its actions; use @attribute to cover both. ShardPageBase offers Refresh(), Redirect(url), Invalid(field, message), NotFound(), Conflict(message), and SignIn(scheme, subject, name, roles)/SignOut(scheme) for cookie-style schemes.

A page imports its own contract from 'shard:page': import {add, useActions, type PageData} from 'shard:page'. The route-keyed form 'shard:pages/todo' remains for importing another page's actions and from .svelte components. Form uses an action descriptor; useActions() returns typed callable functions. JavaScript keywords are supported with an import alias (for example delete as remove); useActions is reserved for the generated helper. Actions on parameterized other pages need explicit routeArgs. Result kinds are refresh, redirect(local only), invalid422, notFound404 and conflict409. A committed mutation followed by failed refresh is reported as saved/refreshFailed; it is never automatically resubmitted.

## Serialization and validation

Only public JSON-visible DTO properties are exposed. JSON camelCase, JsonPropertyName, nullable properties, lists, string dictionaries, numeric enums and standard dates are reflected into generated TypeScript. Int64/UInt64/decimal serialize as invariant strings; byte[] as base64 string. Unsupported System types, object/dynamic, custom converters, extension data, number-handling overrides, deep/recursive types and unsafe enum integers fail contract generation. Project complex domain types into bounded DTOs.

Inputs reject unknown JSON/form fields. JSON uses one DTO; form transport supports flat scalar properties. DataAnnotations run recursively on nested reference DTOs/lists with field paths (for example address.city). Annotations on positional record parameters participate directly (record Input([Required] string Text)); the property: target is no longer needed, except for JsonPropertyName. Inside Form, Submit is a button disabled while the action runs, Field renders label, control, limits and server error from the C# declaration ([Display] label, [Required], [StringLength], [Range], [DataType(MultilineText)], and [AllowedValues] on a string as a select), and FieldError shows one field's message next to a hand-written control. A Field whose name is not an input of the action throws in the browser. The snippet form with children({pending, errors}) remains available. SchemaForm infers controls for scalar fields; unsupported controls require an explicit snippet. Default action body limit128KiB is configurable. Files/streaming need dedicated ASP.NET endpoints.

## Transport and rendering

GET returns a shell+DTO; X-Shard:1 requests return JSON. Responses use no-store and Vary:X-Shard. Bootstrap JSON uses the safe System.Text.Json encoder. X-Shard-Build mismatches return409/reload. Asset URLs include the build ID. Successful navigation replaces props, updates history and aborts superseded loads. Failed navigation leaves the current view and exposes an alert. BFF login links use native navigation. Add data-shard-reload to links for other native endpoints. Shard Form enhancement requires JavaScript; there is no no-JS validation/render fallback in0.4 preview.

CSR default; [Render(RenderMode.Server)] opts into SSR. [AllowAnonymous,Render(RenderMode.Prerender)] opts into public static export and forbids actions/auth policies on that page. Static exports strip CSRF, use full-document navigation and preserve local Svelte interactions. Server routes continue to use per-request rendering unless exported.

## Editor types

The editor resolves '@shard/svelte', 'shard:page', 'shard:pages/..' and 'shard:layout' through the project's tsconfig.json. It must list "rootDirs": [".", "obj/shard/editor"] and include obj/shard/shard.d.ts and obj/shard/editor/**/*.svelte (the template does). The extension keeps a mirror of each open page under obj/shard/editor/ so that the tsconfig applies to it; the types come from the last build.

## Changed in 0.4 (authoring)

Shard declarations (@page, @use, @inject, @load, @action), markup-only pages, Form values and Field rows are additive; the samples and the template use them, and the classic block form is unchanged.

Additive: default usings, @attribute, DevelopmentOnly, root layout, plain-parameter input, record annotations without property:, inferred services, 'shard:page', Submit/Field/FieldError, page helpers. One behaviour change: an action or Load parameter that is a non-record class without [FromServices] used to be the input DTO and is now a service; make it a record, or the application refuses to start with a message naming the parameter.

## Experimental API surface

Current experimental surface (subject to change): .shard syntax; routing above; AddShard/MapShard; Load/Action/Render; ShardResult; PageRoute; Node/PWA/BFF option types; Form/SchemaForm/Table/ResourcePage; typed action descriptors. Generated filenames, compiler worker protocol, renderer wire format and internal JSON manifests are implementation details. See support matrix for constraints. Build/runtime/frontend/compiler versions must match.
