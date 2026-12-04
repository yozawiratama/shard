#!/usr/bin/env bash
set -euo pipefail
SHARD_TOOLS="$PWD/artifacts/linux-toolchain"
mkdir -p "$SHARD_TOOLS/node" "$SHARD_TOOLS/dotnet"
if [ ! -x "$SHARD_TOOLS/dotnet/dotnet" ]; then
  curl --fail --location --retry 2 https://dot.net/v1/dotnet-install.sh -o "$SHARD_TOOLS/dotnet-install.sh"
  bash "$SHARD_TOOLS/dotnet-install.sh" --version 10.0.103 --install-dir "$SHARD_TOOLS/dotnet" --no-path
fi
if [ ! -x "$SHARD_TOOLS/node/bin/node" ]; then
  curl --fail --location --retry 2 https://nodejs.org/dist/v24.14.0/node-v24.14.0-linux-x64.tar.xz -o "$SHARD_TOOLS/node.tar.xz"
  tar -xJf "$SHARD_TOOLS/node.tar.xz" -C "$SHARD_TOOLS/node" --strip-components=1
fi
printf 'Linux toolchain prepared inside artifacts/linux-toolchain\n'
