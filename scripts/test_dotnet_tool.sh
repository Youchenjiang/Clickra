#!/usr/bin/env bash
# Installs the packed .NET tool from a folder, and from nowhere else, then runs it.
set -euo pipefail

if [[ "$#" -lt 2 || "$#" -gt 3 ]]; then
  echo "Usage: $0 <package_dir> <new_work_dir> [all|image]" >&2
  exit 1
fi

PACKAGE_DIR="$(cd "$1" && pwd)"
CHECKS="${3:-all}"
REPO_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
mkdir -p "$(dirname "$2")"
mkdir "$2"
cd "$2"

mkdir packages
cp "$PACKAGE_DIR"/Clickra.*.nupkg packages/
# Without this file, dotnet could take the same version from nuget.org.
cat > nuget.config <<'XML'
<configuration>
  <packageSources>
    <clear />
    <add key="packed" value="packages" />
  </packageSources>
</configuration>
XML
# The oldest .NET that the README promises.
if dotnet --list-sdks | grep -q '^8\.'; then
  echo '{ "sdk": { "version": "8.0.100", "rollForward": "latestFeature" } }' > global.json
fi
echo "Installing with .NET SDK $(dotnet --version)"
dotnet tool install --tool-path tool --configfile nuget.config Clickra
CLI="tool/clickra"
[[ -f "$CLI" ]] || CLI="tool/clickra.exe"

if [[ "$CHECKS" == "image" ]]; then
  cp "$REPO_DIR/assets/primary/clickra-icon-primary-64.png" in.png
  "$CLI" img-to-jpg in.png
  [[ -s in.jpg ]]
else
  PYTHON="$(command -v python3 || command -v python)"
  "$PYTHON" "$REPO_DIR/scripts/verify_cli_parity.py" --cli "$CLI" --workdir results
fi
