# Shard language tools

Open `.shard` files with C# server declarations and Svelte markup. This extension
projects the server block into Roslyn and the frontend into the Svelte language
server. It supports completion, hover, definition, references (frontend), rename,
diagnostics, Build Project and Open Generated C# commands. It requires .NET 10 SDK
and Node 22.12+ in PATH. Trust the workspace before running project tooling.

Build once to resolve project references and generate PageData/action types.
Cross-page virtual imports use `obj/shard/shard.d.ts` in the template tsconfig.
Formatting is intentionally disabled to protect the C# block. C# references/find
all usages and nested `.shard` layout conventions are outside 0.3 preview. Frontend
definition/rename can open related `.svelte` and TypeScript source files.

The VSIX bundles the compiler and language-server dependencies. Publisher
`shard-local` is for local installation; this package has not been published to
the Marketplace. Shard is MIT licensed; third-party notices remain in
the vendor directory.
