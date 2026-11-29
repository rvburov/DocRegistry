#!/usr/bin/env bash
set -euo pipefail
source "$(dirname "${BASH_SOURCE[0]}")/project-env.sh"
cd "$docregistry_project_root"
launcher_test_log="$docregistry_project_root/artifacts/launcher-tests.log"
if bash Scripts/go.sh -C NativeLauncher test -v ./... > "$launcher_test_log" 2>&1; then
  cat "$launcher_test_log"
else
  cat "$launcher_test_log"
  if [[ "${GITHUB_ACTIONS:-}" == true ]]; then
    failure="$(tail -n 25 "$launcher_test_log")"
    failure="${failure//'%'/'%25'}"
    failure="${failure//$'\r'/'%0D'}"
    failure="${failure//$'\n'/'%0A'}"
    printf '::error title=Проверка загрузчика::%s\n' "$failure"
  fi
  exit 1
fi
