# Development

Shard is a hobby project under the MIT license. Small reproducible issues and focused
changes are welcome; there is no support SLA or fixed release schedule. Discuss large
API changes before implementation.

Use .NET10 SDK and Node22.12+. Run npm ci and npm ci --prefix editor. Build the Hello
sample, then npm run pack:local. npm run test:preview -- --ci runs the local browser,
runtime, auth and package checks (editor excluded). Tests use disposable fixtures in
artifacts/, never production services. For real VS Code tests set SHARD_CODE_EXE and
run without --ci after node tools/package-editor.mjs.

Do not commit generated bundles, databases, credentials or node_modules.
