#!/usr/bin/env bash
# Подключать до любого вызова dotnet. HOME пользователя не меняется.

docregistry_project_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
docregistry_native_root="$docregistry_project_root"
case "$(uname -s)" in
  MINGW*|MSYS*|CYGWIN*) docregistry_native_root="$(cygpath -m "$docregistry_project_root")" ;;
esac

export DOCREGISTRY_PROJECT_ROOT="$docregistry_native_root"
export DOCREGISTRY_DATA_DIRECTORY="$docregistry_native_root/.localdata"
export DOTNET_CLI_HOME="$docregistry_native_root/packages/dotnet-home"
export NUGET_PACKAGES="$docregistry_native_root/packages"
export NUGET_HTTP_CACHE_PATH="$docregistry_native_root/packages/http-cache"
export NUGET_PLUGINS_CACHE_PATH="$docregistry_native_root/packages/plugins-cache"
export NUGET_SCRATCH="$docregistry_native_root/packages/scratch"
export TEMP="$docregistry_native_root/artifacts/tmp" TMP="$docregistry_native_root/artifacts/tmp"
export TMPDIR="$docregistry_native_root/artifacts/tmp"
export MSBUILDDEBUGPATH="$docregistry_native_root/artifacts/msbuild-logs"
export VSTEST_ARTIFACTS_DIRECTORY="$docregistry_native_root/artifacts/test-results"
export XDG_CACHE_HOME="$docregistry_native_root/.localdata/cache"
export XDG_CONFIG_HOME="$docregistry_native_root/.localdata/config"
export XDG_DATA_HOME="$docregistry_native_root/.localdata/share"
export XDG_STATE_HOME="$docregistry_native_root/.localdata/state"
export XDG_RUNTIME_DIR="$docregistry_native_root/.localdata/runtime"
export DOTNET_BUNDLE_EXTRACT_BASE_DIR="$docregistry_native_root/.localdata/bundle"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false DOTNET_ADD_GLOBAL_TOOLS_TO_PATH=false
export DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE=true DOTNET_CLI_USE_MSBUILD_SERVER=0
export DOTNET_MULTILEVEL_LOOKUP=0
export MSBUILDDISABLENODEREUSE=1
export GOCACHE="$docregistry_native_root/packages/go-build"
export GOPATH="$docregistry_native_root/packages/go-work"
export GOMODCACHE="$docregistry_native_root/packages/go-mod"
export GOTMPDIR="$docregistry_native_root/artifacts/tmp/go"
export GOTOOLCHAIN=local GOENV=off GOWORK=off CGO_ENABLED=0
export TEST_TELEMETRY_DIR="$docregistry_native_root/packages/go-telemetry"
export GOPROXY=off GOSUMDB=off
unset NUGET_FALLBACK_PACKAGES

mkdir -p "$docregistry_project_root/packages/dotnet-home" \
  "$docregistry_project_root/packages/http-cache" "$docregistry_project_root/packages/plugins-cache" \
  "$docregistry_project_root/packages/scratch" "$docregistry_project_root/artifacts/tmp" \
  "$docregistry_project_root/packages/go-telemetry" \
  "$docregistry_project_root/artifacts/tmp/go" \
  "$docregistry_project_root/artifacts/msbuild-logs" "$docregistry_project_root/.localdata/cache" \
  "$docregistry_project_root/artifacts/test-results" \
  "$docregistry_project_root/.localdata/config" "$docregistry_project_root/.localdata/share" \
  "$docregistry_project_root/.localdata/state" "$docregistry_project_root/.localdata/runtime" \
  "$docregistry_project_root/.localdata/bundle"
chmod 700 "$docregistry_project_root/.localdata/runtime"
if [[ ! -f "$docregistry_project_root/packages/go-telemetry/mode" ]]; then
  printf 'off\n' > "$docregistry_project_root/packages/go-telemetry/mode"
fi

docregistry_sdk_version="$(sed -nE 's/.*"version"[[:space:]]*:[[:space:]]*"([^"]+)".*/\1/p' "$docregistry_project_root/global.json")"
docregistry_sdk_directory="$docregistry_project_root/packages/dotnet/$docregistry_sdk_version"
if [[ -x "$docregistry_sdk_directory/dotnet" || -f "$docregistry_sdk_directory/dotnet.exe" ]]; then
  export DOTNET_ROOT="$docregistry_native_root/packages/dotnet/$docregistry_sdk_version"
  export DOTNET_ROOT_X64="$DOTNET_ROOT" DOTNET_ROOT_ARM64="$DOTNET_ROOT"
  export PATH="$docregistry_sdk_directory:$PATH"
fi
