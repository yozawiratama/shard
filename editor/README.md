# Shard language tools

Open `.shard` files with C# server declarations and Svelte markup. This extension
projects the server block into Roslyn and the frontend into the Svelte language
server. It supports completion, hover, definition, references (frontend), rename,
diagnostics, Build Project and Open Generated C# commands. It requires .NET 10 SDK
and Node 22.12+ in PATH. Trust the workspace before running project tooling.

Declaration headers (`@page`, `@use`, `@inject`, `@load`, `@action`) are answered as Shard:
directives and their clauses complete, input types complete inside `@action`, and hover
explains a directive or shows the C# an `@inject` or an action input stands for. Policy and
namespace names are not suggested yet.

Build once to resolve project references and generate PageData/action types.
Cross-page virtual imports use `obj/shard/shard.d.ts` in the template tsconfig.
Format Document formats the whole page: declaration headers by Shard rules, C# bodies
with the Roslyn formatter (Visual Studio style), markup with Prettier and the Svelte
plugin (defaults: single quotes, width 100; a project Prettier config wins). A page that
does not parse, or a result that would compile differently, is left untouched. Range
formatting is not offered. C# references/find
all usages and nested `.shard` layout conventions are outside 0.4 preview. Frontend
definition/rename can open related `.svelte` and TypeScript source files.

The VSIX bundles the compiler and language-server dependencies. Publisher
`shard-local` is for local installation; this package has not been published to
the Marketplace. The project is MIT licensed; third-party notices remain in
the vendor directory.
