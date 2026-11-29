#!/usr/bin/env bash
# Установка SDK без изменения системного PATH и профиля пользователя.
set -euo pipefail
source "$(dirname "${BASH_SOURCE[0]}")/project-env.sh"

if [[ -x "$docregistry_sdk_directory/dotnet" || -f "$docregistry_sdk_directory/dotnet.exe" ]]; then
  echo "SDK уже находится в packages/dotnet/$docregistry_sdk_version."
  exit 0
fi

case "$(uname -s)" in
  Linux*) sdk_platform=linux ;;
  Darwin*) sdk_platform=osx ;;
  MINGW*|MSYS*|CYGWIN*) sdk_platform=win ;;
  *) echo "Неизвестная платформа для .NET SDK." >&2; exit 1 ;;
esac
case "$(uname -m)" in
  x86_64|amd64|AMD64) sdk_architecture=x64 ;;
  aarch64|arm64|ARM64) sdk_architecture=arm64 ;;
  *) echo "Поддерживаются x64 и ARM64." >&2; exit 1 ;;
esac
sdk_rid="$sdk_platform-$sdk_architecture"
sdk_url="" sdk_hash=""
while IFS=$'\t' read -r entry_rid entry_url entry_hash; do
  if [[ "$entry_rid" == "$sdk_rid" && "$entry_url" == */"$docregistry_sdk_version"/* ]]; then
    sdk_url="$entry_url" sdk_hash="$entry_hash"
    break
  fi
done < "$docregistry_project_root/Scripts/dotnet-sdk-files.tsv"
[[ -n "$sdk_url" && -n "$sdk_hash" ]] || { echo "Нет проверенного архива SDK $docregistry_sdk_version для $sdk_rid." >&2; exit 1; }

mkdir -p "$docregistry_project_root/packages/dotnet"
sdk_staging="$(mktemp -d "$docregistry_project_root/packages/dotnet/.install.XXXXXX")"
trap 'rm -rf -- "$sdk_staging"' EXIT
sdk_archive="$sdk_staging/${sdk_url##*/}"
echo "Загрузка .NET SDK $docregistry_sdk_version в папку проекта…"
curl --fail --location --retry 3 --output "$sdk_archive" "$sdk_url"
if command -v sha512sum >/dev/null 2>&1; then
  actual_hash="$(sha512sum "$sdk_archive" | awk '{print $1}')"
else
  actual_hash="$(shasum -a 512 "$sdk_archive" | awk '{print $1}')"
fi
[[ "$actual_hash" == "$sdk_hash" ]] || { echo "Контрольная сумма SDK не совпала. Установка отменена." >&2; exit 1; }
mkdir "$sdk_staging/sdk"
case "$sdk_archive" in
  *.zip)
    if command -v unzip >/dev/null 2>&1; then
      unzip -q "$sdk_archive" -d "$sdk_staging/sdk"
    else
      windows_tar="$(cygpath -u "${SYSTEMROOT:-${SystemRoot:-C:/Windows}}")/System32/tar.exe"
      "$windows_tar" -xf "$sdk_archive" -C "$sdk_staging/sdk"
    fi ;;
  *.tar.gz) tar -xzf "$sdk_archive" -C "$sdk_staging/sdk" ;;
esac
mv "$sdk_staging/sdk" "$docregistry_sdk_directory"
echo "Готово — packages/dotnet/$docregistry_sdk_version."
