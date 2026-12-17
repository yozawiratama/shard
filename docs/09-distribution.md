# Local distribution

Build from the repo root with `npm ci`, `npm ci --prefix editor`,
`npm run pack:local`, and `node tools/package-editor.mjs` (compiler Release is
built by pack). This creates three NuGet packages, one npm tarball and a universal
VSIX in artifacts/release. These commands never publish or install globally.

To try a clean template with an isolated template registry (PowerShell example):

```powershell
$feed = (Resolve-Path artifacts/release).Path
$hive = Join-Path $PWD artifacts/template-hive
dotnet new install "$feed/Shard.Templates.0.4.0-preview.1.nupkg" --debug:custom-hive $hive
dotnet new shard -n MyApp -o artifacts/MyApp --debug:custom-hive $hive
Set-Location artifacts/MyApp
npm install --save-dev "$feed/shard-svelte-0.4.0-preview.1.tgz"
$escapedFeed = [Security.SecurityElement]::Escape($feed)
$config = "<configuration><packageSources><clear/><add key='local' value='$escapedFeed'/><add key='nuget.org' value='https://api.nuget.org/v3/index.json'/></packageSources></configuration>"
[IO.File]::WriteAllText((Join-Path $PWD 'NuGet.Config'), $config)
dotnet restore --configfile NuGet.Config
npm run build
dotnet run --no-build --urls http://127.0.0.1:5088
```

Use `npx shard dev` for full watch/restart, `npx shard publish -c Release -o out`
for deployable output. The published directory includes private renderer bundles;
serve it through the built .NET host, never as an unrestricted static directory.
CSR needs the .NET runtime; SSR also needs Node in PATH. Use persistent storage for
BFF sessions/keyring, and configure normal forwarded headers/HTTPS handling for
your trusted reverse proxy. PathBase/subdirectory hosting is outside0.4 preview.

Install the local VSIX through VS Code's Install from VSIX action. No Marketplace
account is used. Remove the old preview extension if its publisher/name conflicts.
The bundle includes third-party license files; project license is not selected.

Version all Shard packages together. Keep lockfiles; use `npm ci` for reproducible
installs. Generated .NET/Svelte files live in obj/shard and may be removed by a
normal clean. Generated action imports become available after the first build.
