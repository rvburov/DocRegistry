#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")/.."

mkdir -p dist
staging=$(mktemp -d "$(pwd)/dist/.windows-build.XXXXXX")
trap 'rm -rf -- "$staging"' EXIT

dotnet publish DocRegistry.csproj --configuration Release --runtime win-x64 \
  --self-contained true -p:RestoreLockedMode=true \
  -p:NuGetLockFilePath=packages.win-x64.lock.json \
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true \
  -p:DebugType=embedded --output "$staging"

[[ -s "$staging/DocRegistry.exe" ]]
file_count=$(find "$staging" -maxdepth 1 -type f | wc -l)
[[ "$file_count" -eq 1 ]] || { echo "Сборка должна содержать один файл DocRegistry.exe." >&2; exit 1; }
mkdir -p dist/win-x64
mv -f "$staging/DocRegistry.exe" dist/win-x64/DocRegistry.exe
echo "Готово — dist/win-x64/DocRegistry.exe"
