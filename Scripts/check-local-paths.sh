#!/usr/bin/env bash
set -euo pipefail
source "$(dirname "${BASH_SOURCE[0]}")/project-env.sh"
cd "$docregistry_project_root"

check_project_path() {
  local label="$1" actual="$2" normalized expected
  normalized="$(printf '%s' "${actual//$'\r'/}" | tr '\\' '/' | tr '[:upper:]' '[:lower:]')"
  expected="$(printf '%s' "$docregistry_native_root/" | tr '[:upper:]' '[:lower:]')"
  [[ "$normalized" == "$expected"* ]] || { echo "$label находится вне проекта — $actual" >&2; exit 1; }
  printf '%s — %s\n' "$label" "$actual"
}

locals_count=0
while IFS= read -r entry; do
  case "$entry" in
    http-cache:*|global-packages:*|temp:*|plugins-cache:*)
      check_project_path "${entry%%:*}" "${entry#*: }"
      locals_count=$((locals_count + 1)) ;;
  esac
done < <(bash Scripts/dotnet.sh nuget locals all --list)
[[ "$locals_count" -eq 4 ]] || { echo "Не удалось проверить четыре каталога NuGet." >&2; exit 1; }
source "$docregistry_project_root/Scripts/project-env.sh"
for name in DOCREGISTRY_DATA_DIRECTORY DOTNET_ROOT DOTNET_CLI_HOME TEMP TMP TMPDIR XDG_CACHE_HOME XDG_CONFIG_HOME XDG_DATA_HOME XDG_RUNTIME_DIR DOTNET_BUNDLE_EXTRACT_BASE_DIR GOCACHE GOPATH GOMODCACHE GOTMPDIR TEST_TELEMETRY_DIR; do
  check_project_path "$name" "${!name}"
done
check_project_path ArtifactsPath "$(bash Scripts/dotnet.sh msbuild DocRegistry.csproj -getProperty:ArtifactsPath)"
check_project_path RestorePackagesPath "$(bash Scripts/dotnet.sh msbuild DocRegistry.csproj -getProperty:RestorePackagesPath)"
