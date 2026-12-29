#!/usr/bin/env bash
set -euo pipefail

if [[ "$#" -ne 3 ]]; then
  echo "Usage: $0 <rid: linux-x64|linux-arm64|osx-arm64|osx-x64> <publish_dir> <out_dir>" >&2
  exit 1
fi

RID="$1"
PUBLISH_DIR="$(cd "$2" && pwd)"
mkdir -p "$3"
OUT_DIR="$(cd "$3" && pwd)"

if [[ ! -f "$PUBLISH_DIR/Clickra" ]]; then
  echo "ERROR: Missing Clickra executable in $PUBLISH_DIR" >&2
  exit 1
fi

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
STAGE_DIR="$(mktemp -d)"
trap 'rm -rf "$STAGE_DIR"' EXIT

cp "$PUBLISH_DIR/Clickra" "$STAGE_DIR/Clickra"
chmod +x "$STAGE_DIR/Clickra"
if [[ -f "$PUBLISH_DIR/THIRD-PARTY-NOTICES.txt" ]]; then
  cp "$PUBLISH_DIR/THIRD-PARTY-NOTICES.txt" "$STAGE_DIR/THIRD-PARTY-NOTICES.txt"
fi

case "$RID" in
  linux-x64|linux-arm64)
    if [[ ! -f "$PUBLISH_DIR/libSkiaSharp.so" ]]; then
      echo "ERROR: Missing libSkiaSharp.so in $PUBLISH_DIR" >&2
      exit 1
    fi
    find "$PUBLISH_DIR" -maxdepth 1 -name '*.so*' -exec cp -P {} "$STAGE_DIR/" \;
    bash "$SCRIPT_DIR/check_glibc_floor.sh" "$STAGE_DIR"
    ;;
  osx-arm64|osx-x64)
    if [[ ! -f "$PUBLISH_DIR/libSkiaSharp.dylib" ]]; then
      echo "ERROR: Missing libSkiaSharp.dylib in $PUBLISH_DIR" >&2
      exit 1
    fi
    find "$PUBLISH_DIR" -maxdepth 1 -name '*.dylib' -exec cp -P {} "$STAGE_DIR/" \;
    codesign --force --sign - "$STAGE_DIR"/lib*.dylib "$STAGE_DIR/Clickra"
    ;;
  *)
    echo "ERROR: Unsupported RID: $RID (expected linux-x64, linux-arm64, osx-arm64, or osx-x64)" >&2
    exit 1
    ;;
esac

# Ensure no debug symbol files leak into release CLI archives
find "$STAGE_DIR" \( -iname '*.dbg' -o -iname '*.pdb' -o -iname '*.dsym' \) -exec rm -rf {} +

ARCHIVE_PATH="$OUT_DIR/clickra-cli-$RID.tar.gz"
tar -czf "$ARCHIVE_PATH" -C "$STAGE_DIR" .

echo "Created $ARCHIVE_PATH ($(wc -c < "$ARCHIVE_PATH" | tr -d ' ') bytes)"
tar -tzvf "$ARCHIVE_PATH"
