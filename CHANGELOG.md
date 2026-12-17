# Changelog

## 0.4.0-preview.1

Syntax and editor preview. The classic `@{ }` form keeps working.

Writing a page takes less: the compiler owns the seam between C# and Svelte.

- Default usings for the server block, identical in build and editor.
- `@attribute [..]` page attributes (one policy for Load and all actions) and `[DevelopmentOnly]`.
- Root layout `apps/_Layout.shard` with its own Load; `useLayout()` and typed 'shard:layout'.
- Action input as plain parameters; record annotations without `property:`; services without `[FromServices]`.
- 'shard:page': a page imports its own actions and PageData without its route string.
- `<Submit>`, `<Field>`, `<FieldError>`; `[AllowedValues]` renders a select.
- Page helpers Refresh/Redirect/Invalid/NotFound/Conflict and SignIn/SignOut.
- Shard declarations: `@page dev|requires P`, `@use`, `@inject`, `@load`, `@action name(input) anyone|requires P`,
  typed input (`string(..200)`, `int(1..)`, `"a" | "b"`, `matches /re/`, `name?:`); C# bodies; errors keep
  their .shard line and column in build and editor; syntax colouring. The classic `@{ }` form keeps working.
- Markup-only pages; `<Form values={{...}}>` for fixed inputs; `<Field rows>` renders a textarea.
- Editor: completion and hover inside declarations — directives after `@` with a skeleton, access and render
  clauses, input types in `@action`; hover explains a directive or clause and shows the C# behind `@inject`
  and action inputs; go to definition on an injected type.
- Editor: the braces of an `@action`/`@load` body pair up (matching colours), Shard has a bracket and
  comment configuration, and `@action`, `@load` and `@{ }` bodies fold.
- Editor: Format Document for `.shard` — declaration headers by Shard rules, C# bodies with the Roslyn
  formatter, markup with Prettier; a page that does not parse or would compile differently is not touched.
  Svelte blocks and component tags that touch (`{#each ..}<li>`, `<Form ..><Submit>`) are given line breaks
  first; text between plain HTML tags keeps its whitespace.
  The language worker now reads and writes UTF-8 (non-ASCII text no longer shifts positions).
- Compiler: Roslyn comes from NuGet (Microsoft.CodeAnalysis.CSharp.Workspaces 5.0.0) instead of the SDK folder.
- Editor: shard modules and '@shard/svelte' are typed (needs `rootDirs` in tsconfig, see docs/04).
- Fixed: deleting a .shard page now removes its endpoints on the next build.
- Changed: a non-record class parameter without [FromServices] is a service, not input.

## 0.3.0-preview.1

First public preview. Experimental C#/Svelte pages, typed actions, runnable Todo/blog,
SSR/PWA/BFF prototypes and local editor/build tooling. APIs and DX are evolving.
Earlier internal milestone labels did not represent public stable releases.
