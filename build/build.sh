#!/usr/bin/env bash
# Builds Task Edit and its installer. Works on Linux (cross-compiling the Windows exe) and on Windows.
# Everything the release needs comes out of this script, so a build is reproducible from the repo alone.
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
cfg="${1:-Release}"

echo "== version =="
version=$(grep -o '"version": *"[^"]*"' "$root/version.json" | head -1 | cut -d'"' -f4)
echo "version.json says $version"

echo "== core tests =="
dotnet run --project "$root/tests/TaskEdit.Core.Tests/TaskEdit.Core.Tests.csproj" -c "$cfg" -v q

echo "== app =="
dotnet build "$root/src/TaskEdit/TaskEdit.csproj" -c "$cfg" -nologo

echo "== installer =="
dotnet build "$root/src/TaskEdit.Setup/TaskEdit.Setup.csproj" -c "$cfg" -nologo \
  -p:PayloadDir="$root/src/TaskEdit/bin/$cfg/net472"

echo "== package =="
out="$root/out"
rm -rf "$out"
mkdir -p "$out"
cp "$root/src/TaskEdit.Setup/bin/$cfg/net472/TaskEdit-Setup.exe" "$out/TaskEdit-Setup-$version.exe"
stage="$out/portable"
mkdir -p "$stage"
cp "$root/src/TaskEdit/bin/$cfg/net472/TaskEdit.exe" "$stage/"
cp "$root/src/TaskEdit/bin/$cfg/net472/TaskEdit.exe.config" "$stage/"
cp "$root/src/TaskEdit/bin/$cfg/net472/TaskEdit.Core.dll" "$stage/"
cp "$root/src/TaskEdit/bin/$cfg/net472/Newtonsoft.Json.dll" "$stage/"
cp "$root/dist/Restore-Taskbar.bat" "$stage/"
cp "$root/dist/Uninstall.bat" "$stage/" 2>/dev/null || true
( cd "$out" && zip -q -r "TaskEdit-$version-portable.zip" portable && rm -rf portable )
ls -la "$out"
echo "done"
