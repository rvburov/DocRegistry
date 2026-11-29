#!/usr/bin/env bash
set -euo pipefail
exec bash "$(dirname "${BASH_SOURCE[0]}")/dotnet.sh" run --project DocRegistry.csproj "$@"
