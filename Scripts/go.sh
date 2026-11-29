#!/usr/bin/env bash
set -euo pipefail
source "$(dirname "${BASH_SOURCE[0]}")/project-env.sh"
go_version="$(tr -d '\r\n' < "$docregistry_project_root/Scripts/go-version.txt")"
go_directory="$docregistry_project_root/packages/go/$go_version"
if [[ ! -x "$go_directory/bin/go" && ! -f "$go_directory/bin/go.exe" ]]; then
  bash "$docregistry_project_root/Scripts/setup-go.sh"
fi
export GOROOT="$docregistry_native_root/packages/go/$go_version"
exec "$go_directory/bin/go" "$@"
