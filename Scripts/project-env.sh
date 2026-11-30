#!/usr/bin/env bash
# Подключать до любого вызова dotnet. HOME пользователя не меняется.

docregistry_project_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
docregistry_native_root="$docregistry_project_root"
case "$(uname -s)" in
  MINGW*|MSYS*|CYGWIN*) docregistry_native_root="$(cygpath -m "$docregistry_project_root")" ;;
esac

export DOTNET_CLI_HOME="$docregistry_native_root/packages/dotnet-home"
export NUGET_PACKAGES="$docregistry_native_root/packages"
export NUGET_HTTP_CACHE_PATH="$docregistry_native_root/packages/http-cache"
export NUGET_PLUGINS_CACHE_PATH="$docregistry_native_root/packages/plugins-cache"
export NUGET_SCRATCH="$docregistry_native_root/packages/scratch"
export TEMP="$docregistry_native_root/artifacts/tmp" TMP="$docregistry_native_root/artifacts/tmp"
export TMPDIR="$docregistry_native_root/artifacts/tmp"
export MSBUILDDEBUGPATH="$docregistry_native_root/artifacts/msbuild-logs"
export VSTEST_ARTIFACTS_DIRECTORY="$docregistry_native_root/artifacts/test-results"
export XDG_CACHE_HOME="$docregistry_native_root/artifacts/runtime/cache"
export XDG_CONFIG_HOME="$docregistry_native_root/artifacts/runtime/config"
export XDG_DATA_HOME="$docregistry_native_root/artifacts/runtime/share"
export XDG_STATE_HOME="$docregistry_native_root/artifacts/runtime/state"
export XDG_RUNTIME_DIR="$docregistry_native_root/artifacts/runtime/session"
export DOTNET_BUNDLE_EXTRACT_BASE_DIR="$docregistry_native_root/artifacts/runtime/bundle"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false DOTNET_ADD_GLOBAL_TOOLS_TO_PATH=false
export DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE=true DOTNET_CLI_USE_MSBUILD_SERVER=0
export DOTNET_MULTILEVEL_LOOKUP=0
export MSBUILDDISABLENODEREUSE=1
unset NUGET_FALLBACK_PACKAGES

mkdir -p "$docregistry_project_root/packages/dotnet-home" \
  "$docregistry_project_root/packages/http-cache" "$docregistry_project_root/packages/plugins-cache" \
  "$docregistry_project_root/packages/scratch" "$docregistry_project_root/artifacts/tmp" \
  "$docregistry_project_root/artifacts/msbuild-logs" "$docregistry_project_root/artifacts/runtime/cache" \
  "$docregistry_project_root/artifacts/test-results" \
  "$docregistry_project_root/artifacts/runtime/config" "$docregistry_project_root/artifacts/runtime/share" \
  "$docregistry_project_root/artifacts/runtime/state" "$docregistry_project_root/artifacts/runtime/session" \
  "$docregistry_project_root/artifacts/runtime/bundle"
chmod 700 "$docregistry_project_root/artifacts/runtime/session"

docregistry_sdk_version="$(sed -nE 's/.*"version"[[:space:]]*:[[:space:]]*"([^"]+)".*/\1/p' "$docregistry_project_root/global.json")"
docregistry_sdk_directory="$docregistry_project_root/packages/dotnet/$docregistry_sdk_version"
if [[ -x "$docregistry_sdk_directory/dotnet" || -f "$docregistry_sdk_directory/dotnet.exe" ]]; then
  export DOTNET_ROOT="$docregistry_native_root/packages/dotnet/$docregistry_sdk_version"
  export DOTNET_ROOT_X64="$DOTNET_ROOT" DOTNET_ROOT_ARM64="$DOTNET_ROOT"
  export PATH="$docregistry_sdk_directory:$PATH"
fi
