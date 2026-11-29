#!/usr/bin/env bash
set -euo pipefail
source "$(dirname "${BASH_SOURCE[0]}")/project-env.sh"
cd "$docregistry_project_root"
portable_executable="${1:-$docregistry_project_root/dist/win-x64/DocRegistry.exe}"
bash Scripts/dotnet.sh build Tests/PortableCheck/DocRegistry.PortableCheck.csproj -c Release -p:RestoreLockedMode=true
bash Scripts/dotnet.sh exec artifacts/bin/DocRegistry.PortableCheck/release/DocRegistry.PortableCheck.dll "$portable_executable"
