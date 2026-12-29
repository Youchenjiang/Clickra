#!/usr/bin/env bash
set -euo pipefail

if [[ "$#" -ne 3 ]]; then
  echo "Usage: $0 <rid: linux-x64|osx-arm64> <publish_dir> <out_dir>" >&2
  exit 1
fi

RID="$1"
PUBLISH_DIR="$(cd "$2" && pwd)"
mkdir -p "$3"
OUT_DIR="$(cd "$3" && pwd)"
SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"
PROPS_FILE="$REPO_ROOT/src/Directory.Build.props"

if [[ ! -x "$PUBLISH_DIR/Clickra.Desktop" ]]; then
  echo "ERROR: Missing Clickra.Desktop executable in $PUBLISH_DIR" >&2
  exit 1
fi

VERSION="$(sed -n 's/.*<Version>\([^<]*\)<\/Version>.*/\1/p' "$PROPS_FILE" | head -n 1)"
if [[ -z "$VERSION" ]]; then
  echo "ERROR: Could not extract <Version> from $PROPS_FILE" >&2
  exit 1
fi

STAGE_DIR="$(mktemp -d)"
trap 'rm -rf "$STAGE_DIR"' EXIT

case "$RID" in
  osx-arm64|osx-x64)
    DYLIB_LIST="$(find "$PUBLISH_DIR" -maxdepth 1 -name '*.dylib')"
    if [[ -z "$DYLIB_LIST" ]]; then
      echo "ERROR: Missing native .dylib libraries in $PUBLISH_DIR" >&2
      exit 1
    fi

    APP_DIR="$STAGE_DIR/Clickra.app"
    MACOS_DIR="$APP_DIR/Contents/MacOS"
    RES_DIR="$APP_DIR/Contents/Resources"
    ICONSET_DIR="$STAGE_DIR/Clickra.iconset"
    mkdir -p "$MACOS_DIR" "$RES_DIR" "$ICONSET_DIR"

    cp -R "$PUBLISH_DIR/." "$MACOS_DIR/"
    find "$MACOS_DIR" \( -iname '*.dbg' -o -iname '*.pdb' -o -iname '*.dsym' \) -exec rm -rf {} +
    chmod +x "$MACOS_DIR/Clickra.Desktop"

    ICON_SRC="$REPO_ROOT/assets/primary"
    cp "$ICON_SRC/clickra-icon-primary-16.png" "$ICONSET_DIR/icon_16x16.png"
    cp "$ICON_SRC/clickra-icon-primary-32.png" "$ICONSET_DIR/icon_16x16@2x.png"
    cp "$ICON_SRC/clickra-icon-primary-32.png" "$ICONSET_DIR/icon_32x32.png"
    cp "$ICON_SRC/clickra-icon-primary-64.png" "$ICONSET_DIR/icon_32x32@2x.png"
    cp "$ICON_SRC/clickra-icon-primary-128.png" "$ICONSET_DIR/icon_128x128.png"
    cp "$ICON_SRC/clickra-icon-primary-256.png" "$ICONSET_DIR/icon_128x128@2x.png"
    cp "$ICON_SRC/clickra-icon-primary-256.png" "$ICONSET_DIR/icon_256x256.png"
    sips -z 512 512 "$ICON_SRC/clickra-icon-primary-1024.png" --out "$ICONSET_DIR/icon_256x256@2x.png" >/dev/null
    cp "$ICONSET_DIR/icon_256x256@2x.png" "$ICONSET_DIR/icon_512x512.png"
    cp "$ICON_SRC/clickra-icon-primary-1024.png" "$ICONSET_DIR/icon_512x512@2x.png"
    iconutil -c icns "$ICONSET_DIR" -o "$RES_DIR/Clickra.icns"

    cat > "$APP_DIR/Contents/Info.plist" <<EOF
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleName</key>
  <string>Clickra</string>
  <key>CFBundleDisplayName</key>
  <string>Clickra</string>
  <key>CFBundleIdentifier</key>
  <string>com.youchenjiang.clickra</string>
  <key>CFBundleExecutable</key>
  <string>Clickra.Desktop</string>
  <key>CFBundlePackageType</key>
  <string>APPL</string>
  <key>CFBundleIconFile</key>
  <string>Clickra.icns</string>
  <key>CFBundleShortVersionString</key>
  <string>${VERSION}</string>
  <key>CFBundleVersion</key>
  <string>${VERSION}</string>
  <key>NSHighResolutionCapable</key>
  <true/>
  <key>LSMinimumSystemVersion</key>
  <string>12.0</string>
  <key>NSServices</key>
  <array>
    <dict>
      <key>NSMenuItem</key>
      <dict>
        <key>default</key>
        <string>Process with Clickra</string>
      </dict>
      <key>NSMessage</key>
      <string>processFiles</string>
      <key>NSPortName</key>
      <string>Clickra</string>
      <key>NSSendFileTypes</key>
      <array>
        <string>public.item</string>
      </array>
    </dict>
  </array>
</dict>
</plist>
EOF

    write_services_strings() {
      local lproj="$1"
      local label="$2"
      mkdir -p "$RES_DIR/${lproj}.lproj"
      printf '"Process with Clickra" = "%s";\n' "$label" > "$RES_DIR/${lproj}.lproj/ServicesMenu.strings"
    }
    write_services_strings "en" "Process with Clickra"
    write_services_strings "zh_TW" "用 Clickra 處理"
    write_services_strings "zh_CN" "用 Clickra 处理"
    write_services_strings "ja" "Clickra で処理"
    write_services_strings "ko" "Clickra로 처리"

    codesign --force --deep --sign - "$APP_DIR"
    codesign --verify --deep --strict "$APP_DIR"

    ARCHIVE="$OUT_DIR/clickra-desktop-$RID.zip"
    rm -f "$ARCHIVE"
    ditto -c -k --sequesterRsrc --keepParent "$APP_DIR" "$ARCHIVE"

    ARCHIVE_LIST="$OUT_DIR/clickra-desktop-$RID.contents.txt"
    unzip -l "$ARCHIVE" > "$ARCHIVE_LIST"
    if ! grep -q "Clickra.app/Contents/MacOS/Clickra.Desktop" "$ARCHIVE_LIST"; then
      echo "ERROR: Archive missing Clickra.Desktop executable" >&2
      exit 1
    fi
    if ! grep -q '\.dylib' "$ARCHIVE_LIST"; then
      echo "ERROR: Archive missing native .dylib libraries" >&2
      exit 1
    fi
    if grep -qiE '\.(dbg|pdb|dsym)(/|$)' "$ARCHIVE_LIST"; then
      echo "ERROR: Archive unexpectedly contains debug symbol files" >&2
      exit 1
    fi
    ls -lh "$ARCHIVE" >> "$ARCHIVE_LIST"
    echo "Packaged macOS preview archive: $ARCHIVE"
    ;;

  linux-x64|linux-arm64)
    SO_LIST="$(find "$PUBLISH_DIR" -maxdepth 1 -name '*.so')"
    if [[ -z "$SO_LIST" ]]; then
      echo "ERROR: Missing native .so libraries in $PUBLISH_DIR" >&2
      exit 1
    fi

    PKG_NAME="clickra-desktop-$RID"
    PKG_DIR="$STAGE_DIR/$PKG_NAME"
    mkdir -p "$PKG_DIR"
    cp -a "$PUBLISH_DIR/." "$PKG_DIR/"
    find "$PKG_DIR" \( -iname '*.dbg' -o -iname '*.pdb' -o -iname '*.dsym' \) -exec rm -rf {} +
    chmod +x "$PKG_DIR/Clickra.Desktop"
    cp "$REPO_ROOT/assets/primary/clickra-icon-primary-256.png" "$PKG_DIR/clickra.png"

    cat > "$PKG_DIR/clickra.desktop" <<EOF
[Desktop Entry]
Type=Application
Name=Clickra
Comment=Document and PDF utility (Preview)
Exec=Clickra.Desktop %F
Icon=clickra
Terminal=false
Categories=Office;Utility;
EOF

    cat > "$PKG_DIR/README.txt" <<EOF
Clickra Desktop Preview ($VERSION) - Linux x64 (GNOME)

Run:
  ./Clickra.Desktop

Notes:
- This is an unsigned Linux desktop preview.
- Actions that depend on Windows engines remain disabled in the UI.
- Word, Excel, and PowerPoint to PDF conversions require LibreOffice installed.
EOF

    ARCHIVE="$OUT_DIR/${PKG_NAME}.tar.gz"
    rm -f "$ARCHIVE"
    tar -czf "$ARCHIVE" -C "$STAGE_DIR" "$PKG_NAME"

    ARCHIVE_LIST="$OUT_DIR/${PKG_NAME}.contents.txt"
    tar -tvzf "$ARCHIVE" > "$ARCHIVE_LIST"
    if ! grep -q "${PKG_NAME}/Clickra.Desktop$" "$ARCHIVE_LIST"; then
      echo "ERROR: Archive missing Clickra.Desktop executable" >&2
      exit 1
    fi
    if ! grep -q '\.so' "$ARCHIVE_LIST"; then
      echo "ERROR: Archive missing native .so libraries" >&2
      exit 1
    fi
    if grep -qiE '\.(dbg|pdb|dsym)(/|$)' "$ARCHIVE_LIST"; then
      echo "ERROR: Archive unexpectedly contains debug symbol files" >&2
      exit 1
    fi
    ls -lh "$ARCHIVE" >> "$ARCHIVE_LIST"
    echo "Packaged Linux preview archive: $ARCHIVE"
    ;;

  *)
    echo "ERROR: Unsupported RID '$RID'. Expected linux-x64 or osx-arm64." >&2
    exit 1
    ;;
esac
