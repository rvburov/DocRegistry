#!/usr/bin/env bash
# Переносимый компилятор нужен только для встроенного загрузчика Windows EXE.
set -euo pipefail
source "$(dirname "${BASH_SOURCE[0]}")/project-env.sh"
go_version="$(tr -d '\r\n' < "$docregistry_project_root/Scripts/go-version.txt")"
go_directory="$docregistry_project_root/packages/go/$go_version"
if [[ -x "$go_directory/bin/go" || -f "$go_directory/bin/go.exe" ]]; then
  echo "Компилятор уже находится в packages/go/$go_version."
  exit 0
fi
case "$(uname -s)" in
  Linux*) go_platform=linux ;;
  Darwin*) go_platform=osx ;;
  MINGW*|MSYS*|CYGWIN*) go_platform=win ;;
  *) echo "Неизвестная платформа компилятора." >&2; exit 1 ;;
esac
case "$(uname -m)" in
  x86_64|amd64|AMD64) go_architecture=x64 ;;
  aarch64|arm64|ARM64) go_architecture=arm64 ;;
  *) echo "Поддерживаются x64 и ARM64." >&2; exit 1 ;;
esac
go_url="" go_hash=""
while IFS=$'\t' read -r entry_rid entry_url entry_hash; do
  if [[ "$entry_rid" == "$go_platform-$go_architecture" && "$entry_url" == */"$go_version".* ]]; then
    go_url="$entry_url" go_hash="$entry_hash"
    break
  fi
done < "$docregistry_project_root/Scripts/go-sdk-files.tsv"
[[ -n "$go_url" && -n "$go_hash" ]] || { echo "Нет проверенного архива компилятора для этой платформы." >&2; exit 1; }
mkdir -p "$docregistry_project_root/packages/go"
go_staging="$(mktemp -d "$docregistry_project_root/packages/go/.install.XXXXXX")"
trap 'rm -rf -- "$go_staging"' EXIT
go_archive="$go_staging/${go_url##*/}"
echo "Загрузка компилятора $go_version в папку проекта…"
curl --fail --location --retry 3 --output "$go_archive" "$go_url"
if command -v sha256sum >/dev/null 2>&1; then
  actual_hash="$(sha256sum "$go_archive" | awk '{print $1}')"
else
  actual_hash="$(shasum -a 256 "$go_archive" | awk '{print $1}')"
fi
[[ "$actual_hash" == "$go_hash" ]] || { echo "Контрольная сумма компилятора не совпала." >&2; exit 1; }
case "$go_archive" in
  *.zip)
    if command -v unzip >/dev/null 2>&1; then
      unzip -q "$go_archive" -d "$go_staging"
    else
      windows_tar="$(cygpath -u "${SYSTEMROOT:-${SystemRoot:-C:/Windows}}")/System32/tar.exe"
      "$windows_tar" -xf "$go_archive" -C "$go_staging"
    fi ;;
  *.tar.gz) tar -xzf "$go_archive" -C "$go_staging" ;;
esac
mv "$go_staging/go" "$go_directory"
echo "Готово — packages/go/$go_version."
