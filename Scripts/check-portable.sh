#!/usr/bin/env bash
set -euo pipefail
source "$(dirname "${BASH_SOURCE[0]}")/project-env.sh"
cd "$docregistry_project_root"
portable_executable="${1:-$docregistry_project_root/dist/win-x64/DocRegistry.exe}"
bash Scripts/dotnet.sh build Tests/PortableCheck/DocRegistry.PortableCheck.csproj -c Release -p:RestoreLockedMode=true
portable_log="$docregistry_project_root/artifacts/portable-check.log"
if bash Scripts/dotnet.sh exec artifacts/bin/DocRegistry.PortableCheck/release/DocRegistry.PortableCheck.dll "$portable_executable" > "$portable_log" 2>&1; then
  cat "$portable_log"
else
  cat "$portable_log"
  if [[ "${GITHUB_ACTIONS:-}" == true ]]; then
    failure="$(tail -n 25 "$portable_log")"
    failure="${failure//'%'/'%25'}"
    failure="${failure//$'\r'/'%0D'}"
    failure="${failure//$'\n'/'%0A'}"
    printf '::error title=Проверка готового EXE::%s\n' "$failure"
  fi
  exit 1
fi
