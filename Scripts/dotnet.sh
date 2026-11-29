#!/usr/bin/env bash
set -euo pipefail
source "$(dirname "${BASH_SOURCE[0]}")/project-env.sh"
cd "$docregistry_project_root"
if [[ ! -x "$docregistry_sdk_directory/dotnet" && ! -f "$docregistry_sdk_directory/dotnet.exe" ]]; then
  bash "$docregistry_project_root/Scripts/setup-dotnet.sh"
  source "$docregistry_project_root/Scripts/project-env.sh"
fi
case "${1:-}" in
  restore|build|test|publish|msbuild) exec dotnet "$@" -maxcpucount:1 ;;
  *) exec dotnet "$@" ;;
esac
