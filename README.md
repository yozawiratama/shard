# Shard

**0.4 preview · hobby project · actively evolving.** Project site: [Sveltazor](https://yozawiratama.github.io/shard/).

Shard explores a simple idea: C# server code and Svelte UI in one .shard file.
It is a personal tool for building applications with less glue code. Feedback
from real projects drives development; APIs and tooling can change between previews.
Developer experience is still being improved. This is not a stable1.0 release.

```svelte
@load => new Data("Hello, Shard.")

@{
    public record Data(string Message);
}

<script lang="ts">
  import type {PageData} from 'shard:pages/index';
  let {message}: PageData = $props();
  let count = $state(0);
</script>
<h1>{message}</h1>
<button onclick={() => count++}>{count}</button>
```

## Try it from source

Requires .NET10 SDK and Node22.12+ (tested locally with SDK10.0.103 and Node24.14.0).

```sh
git clone https://github.com/yozawiratama/shard.git
cd shard
npm ci
dotnet build samples/Hello/Hello.csproj
```

Set ASPNETCORE_ENVIRONMENT=Development to enable the sample account selector, then:

```sh
dotnet run --project samples/Hello/Hello.csproj --no-build --urls http://127.0.0.1:5088
```

Open http://127.0.0.1:5088. Public examples: /, /list, /blog, /about.
At /demo/login choose Alice, Bob or Editor (development fixture accounts).
Then try /todo, /resources/todos and /admin/posts. Never use the demo login in production.

## What exists

- File routes and `@page`, `@use`, `@inject`, `@load`, `@action` declarations with typed input.
- Root layout, `<Form>`, `<Submit>`, `<Field>` and `<FieldError>`.
- ASP.NET Core DI/auth/policies, forms, validation and antiforgery.
- Experiments with SSR/hydration, static prerender, PWA and OIDC BFF.
- Persisted Todo/blog examples and optional resource components.
- Local NuGet/npm/template packaging.
- A VS Code extension with completion, hover, folding and Format Document.

## Current limits

Watch rebuilds/restarts the app; frontend HMR is not available. Editor support
is partial: no range formatting or format on type. Forms require JavaScript. Table paging
works on loaded rows. Nested route layouts, offline mutation replay and a
distributed BFF store are not implemented. SQLite BFF supports one host only.
NuGet/npm/Marketplace packages are not published; start from source.

## Read more

[Local Todo](docs/01-todo-lokal.md) · [Server Todo](docs/02-todo-server.md) ·
[Blog](docs/03-blog.md) · [Contracts](docs/04-kontrak-framework.md) ·
[Auth/rendering](docs/05-auth-rendering-bff.md) · [Roadmap](docs/06-arsitektur-dan-roadmap.md) ·
[Development](CONTRIBUTING.md) · [Security](SECURITY.md)

MIT licensed. Small steps, practical use, and no release schedule promises.
