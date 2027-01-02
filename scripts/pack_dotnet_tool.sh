#!/usr/bin/env bash
# Packs the .NET tool. A tool package holds one build for every system, and that build has no Windows functions: a PDF
# page would be drawn with its text only. So the package also gets a Windows build, and dotnet picks the right one.
set -euo pipefail

if [[ "$#" -ne 1 ]]; then
  echo "Usage: $0 <out_dir>" >&2
  exit 1
fi

PROJECT="src/Clickra.CLI/Clickra.csproj"
WINDOWS_DIR="publish/tool-win-x64"
OUT_DIR="$1"

cd "$(dirname "${BASH_SOURCE[0]}")/.."
rm -rf publish/tool-win-x64
dotnet publish "$PROJECT" -c Release -r win-x64 --self-contained false \
  -p:PublishAot=false -p:UseAppHost=false -p:EnableWindowsTargeting=true -o "$WINDOWS_DIR" -warnaserror
dotnet pack "$PROJECT" -c Release -p:WindowsToolDir="$WINDOWS_DIR" -o "$OUT_DIR" -warnaserror
ls -lh "$OUT_DIR"/Clickra.*.nupkg
