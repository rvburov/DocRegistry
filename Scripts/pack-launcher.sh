#!/usr/bin/env bash
set -euo pipefail
source "$(dirname "${BASH_SOURCE[0]}")/project-env.sh"
[[ $# -eq 4 ]] || { echo "Нужны путь .NET-программы, выходной файл, GOOS и GOARCH." >&2; exit 1; }
launcher_payload="$1" launcher_output="$2" launcher_os="$3" launcher_architecture="$4"
launcher_staging="$(mktemp -d "$docregistry_project_root/artifacts/tmp/launcher.XXXXXX")"
trap 'rm -rf -- "$launcher_staging"' EXIT
cp "$docregistry_project_root"/NativeLauncher/*.go "$docregistry_project_root/NativeLauncher/go.mod" \
  "$docregistry_project_root/NativeLauncher/go-license.txt" "$launcher_staging/"
cp "$launcher_payload" "$launcher_staging/payload.txt"
launcher_flags='-s -w'
if [[ "$launcher_os" == windows ]]; then launcher_flags+=' -H=windowsgui'; fi
GOOS="$launcher_os" GOARCH="$launcher_architecture" bash "$docregistry_project_root/Scripts/go.sh" \
  -C "$launcher_staging" build -trimpath -buildvcs=false -ldflags "$launcher_flags" -o "$launcher_output" .
