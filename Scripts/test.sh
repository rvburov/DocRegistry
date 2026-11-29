#!/usr/bin/env bash
set -euo pipefail
script_directory="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
bash "$script_directory/dotnet.sh" restore Tests/DocRegistry.Tests.csproj --locked-mode
exec bash "$script_directory/dotnet.sh" test Tests/DocRegistry.Tests.csproj -c Release --no-restore \
  --logger 'trx;LogFileName=tests.trx' --results-directory artifacts/test-results "$@"
