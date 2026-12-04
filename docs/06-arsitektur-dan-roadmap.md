# Architecture and direction

Roslyn splits server declarations from Svelte markup. .NET builds request-scoped pages;
contract export generates TypeScript; Vite builds browser and renderer bundles.
ASP.NET Core owns services, auth and request handling. Svelte owns browser interactions.

## 0.3 preview

The current implementation is experimental. Features demonstrate a possible workflow;
they do not imply stable APIs or polished DX.

## Next priorities

- Reduce steps and glue code when building a real application.
- Improve watch feedback and explore frontend HMR.
- Improve diagnostics, completion and safe mixed-language formatting.
- Keep examples and setup instructions reproducible.

No dates or stable1.0 commitments. Improvements will follow actual project use.
