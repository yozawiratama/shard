#!/usr/bin/env bash
set -euo pipefail
SHARD_ROOT="$PWD"
SHARD_TOOLS="$SHARD_ROOT/artifacts/linux-toolchain"
export DOTNET_ROOT="$SHARD_TOOLS/dotnet"
export PATH="$SHARD_TOOLS/node/bin:$DOTNET_ROOT:$PATH"
export DOTNET_CLI_HOME="$SHARD_TOOLS/home"
export NUGET_PACKAGES="$SHARD_TOOLS/nuget"
export npm_config_cache="$SHARD_TOOLS/npm-cache"
export SHARD_NPM_CLI="$SHARD_TOOLS/node/lib/node_modules/npm/bin/npm-cli.js"
SHARD_STAGE="${SHARD_LINUX_STAGE:-$SHARD_ROOT/artifacts/linux-source-$(date +%s)}"
case "$SHARD_STAGE" in "$SHARD_ROOT"/artifacts/linux-source-*) ;; *) echo 'Unsafe Linux staging path'; exit 1;; esac
mkdir -p "$SHARD_STAGE"
tar -cf - --exclude='./artifacts' --exclude='./.git' --exclude='node_modules' --exclude='bin' --exclude='obj' --exclude='App_Data' . | tar -xf - -C "$SHARD_STAGE"
cd "$SHARD_STAGE"
export SHARD_COMPILER="$SHARD_STAGE/src/Shard.Compiler/bin/Release/net10.0/Shard.Compiler.dll"
if [ -d node_modules ]; then npm install; else npm ci; fi
if [ -d editor/node_modules ]; then npm install --prefix editor; else npm ci --prefix editor; fi
dotnet build samples/Hello/Hello.csproj -c Release --nologo
npm run pack:local
node tests/compiler.mjs
node tests/packages.mjs --no-browser
mkdir -p "$SHARD_ROOT/artifacts/gates"
cp artifacts/gates/preview-packages-linux.json "$SHARD_ROOT/artifacts/gates/preview-linux.json"
printf '\nLinux build/package/publish/HTTP/SSR/prerender gate passed. Stage: %s\n' "$SHARD_STAGE"
