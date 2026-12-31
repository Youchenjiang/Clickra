#!/usr/bin/env bash
# Packages the desktop app as the file people download: a disk image (dmg) for macOS and an
# AppImage for Linux. Used by ci.yml and release.yml, so CI tests the same file that is released.
set -euo pipefail

if [[ "$#" -ne 3 ]]; then
  echo "Usage: $0 <rid: osx-arm64|osx-x64|linux-x64|linux-arm64> <publish_dir> <out_dir>" >&2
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
MOUNT_DIR=""
cleanup() {
  if [[ -n "$MOUNT_DIR" ]]; then
    hdiutil detach "$MOUNT_DIR" -force >/dev/null 2>&1 || true
  fi
  rm -rf "$STAGE_DIR"
}
trap cleanup EXIT

PACKAGE_NAME="clickra-desktop-$RID"
CONTENTS_LIST="$OUT_DIR/$PACKAGE_NAME.contents.txt"

remove_debug_symbols() {
  local folder="$1"
  find "$folder" \( -iname '*.dbg' -o -iname '*.pdb' -o -iname '*.dsym' \) -exec rm -rf {} +
}

# Checks the list of files read back from the finished package.
require_in_package() {
  local pattern="$1"
  local message="$2"
  if ! grep -qE "$pattern" "$CONTENTS_LIST"; then
    echo "ERROR: $message" >&2
    exit 1
  fi
}

check_package_contents() {
  if grep -qiE '\.(dbg|pdb|dsym)(/|$)' "$CONTENTS_LIST"; then
    echo "ERROR: Package unexpectedly contains debug symbol files" >&2
    exit 1
  fi
  require_in_package 'THIRD-PARTY-NOTICES\.txt$' "Package is missing THIRD-PARTY-NOTICES.txt"
}

# hdiutil can fail with "Resource busy" while macOS is still indexing the folder.
create_disk_image() {
  local source_dir="$1"
  local image="$2"
  local attempt
  for attempt in 1 2 3 4 5; do
    if hdiutil create -volname "Clickra" -srcfolder "$source_dir" -fs HFS+ -format UDZO -imagekey zlib-level=9 -ov "$image"; then
      return 0
    fi
    echo "hdiutil create attempt $attempt failed, retrying in 5s..." >&2
    sleep 5
  done
  echo "ERROR: Could not create $image" >&2
  return 1
}

# The small program at the start of every AppImage, pinned so a release never picks up an unseen version.
APPIMAGE_RUNTIME_VERSION="20251108"
APPIMAGE_RUNTIME_SHA256_X64="2fca8b443c92510f1483a883f60061ad09b46b978b2631c807cd873a47ec260d"
APPIMAGE_RUNTIME_SHA256_ARM64="00cbdfcf917cc6c0ff6d3347d59e0ca1f7f45a6df1a428a0d6d8a78664d87444"

download_appimage_runtime() {
  local rid="$1"
  local target="$2"
  local arch checksum
  if [[ "$rid" == "linux-arm64" ]]; then
    arch="aarch64"
    checksum="$APPIMAGE_RUNTIME_SHA256_ARM64"
  else
    arch="x86_64"
    checksum="$APPIMAGE_RUNTIME_SHA256_X64"
  fi
  curl --fail --silent --show-error --location --proto '=https' --proto-redir '=https' --retry 5 --retry-delay 5 --output "$target" \
    "https://github.com/AppImage/type2-runtime/releases/download/$APPIMAGE_RUNTIME_VERSION/runtime-$arch"
  echo "$checksum  $target" | sha256sum --check --quiet -
}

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
    remove_debug_symbols "$MACOS_DIR"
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
  <key>LSHasLocalizedDisplayName</key>
  <true/>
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

    write_localized_strings() {
      local lproj="$1"
      local label="$2"
      local app_name="$3"
      mkdir -p "$RES_DIR/${lproj}.lproj"
      printf 'CFBundleName = "%s";\nCFBundleDisplayName = "%s";\n' "$app_name" "$app_name" > "$RES_DIR/${lproj}.lproj/InfoPlist.strings"
      printf '"Process with Clickra" = "%s";\n' "$label" > "$RES_DIR/${lproj}.lproj/ServicesMenu.strings"
    }
    write_localized_strings "en" "Process with Clickra" "Clickra"
    write_localized_strings "zh_TW" "用搞定啦處理" "搞定啦"
    write_localized_strings "zh_CN" "用搞定啦处理" "搞定啦"
    write_localized_strings "ja" "Clickra で処理" "Clickra"
    write_localized_strings "ko" "Clickra로 처리" "Clickra"

    codesign --force --deep --sign - "$APP_DIR"
    codesign --verify --deep --strict "$APP_DIR"

    # The image shows Clickra next to a link to Applications, so installing is one drag.
    IMAGE_DIR="$STAGE_DIR/image"
    mkdir -p "$IMAGE_DIR"
    ditto "$APP_DIR" "$IMAGE_DIR/Clickra.app"
    ln -s /Applications "$IMAGE_DIR/Applications"

    PACKAGE="$OUT_DIR/$PACKAGE_NAME.dmg"
    rm -f "$PACKAGE"
    create_disk_image "$IMAGE_DIR" "$PACKAGE"
    hdiutil verify "$PACKAGE"

    # Open the finished image the way a user does and check what is inside.
    MOUNT_DIR="$STAGE_DIR/mounted"
    mkdir -p "$MOUNT_DIR"
    hdiutil attach "$PACKAGE" -readonly -nobrowse -mountpoint "$MOUNT_DIR" >/dev/null
    codesign --verify --deep --strict "$MOUNT_DIR/Clickra.app"
    if [[ "$(readlink "$MOUNT_DIR/Applications")" != "/Applications" ]]; then
      echo "ERROR: Disk image is missing the link to Applications" >&2
      exit 1
    fi
    (cd "$MOUNT_DIR" && find Clickra.app -print) > "$CONTENTS_LIST"
    hdiutil detach "$MOUNT_DIR" >/dev/null || hdiutil detach "$MOUNT_DIR" -force >/dev/null
    MOUNT_DIR=""

    require_in_package '^Clickra\.app/Contents/MacOS/Clickra\.Desktop$' "Disk image is missing the Clickra.Desktop executable"
    require_in_package '\.dylib$' "Disk image is missing native .dylib libraries"
    check_package_contents
    ;;

  linux-x64|linux-arm64)
    SO_LIST="$(find "$PUBLISH_DIR" -maxdepth 1 -name '*.so')"
    if [[ -z "$SO_LIST" ]]; then
      echo "ERROR: Missing native .so libraries in $PUBLISH_DIR" >&2
      exit 1
    fi

    if ! command -v mksquashfs >/dev/null || ! command -v unsquashfs >/dev/null; then
      echo "ERROR: Packaging an AppImage needs squashfs-tools (apt-get install squashfs-tools)" >&2
      exit 1
    fi

    # AppRun is a link, so the app starts without a script in between and finds its libraries next to itself.
    APP_DIR="$STAGE_DIR/Clickra.AppDir"
    LIB_DIR="$APP_DIR/usr/lib/clickra"
    mkdir -p "$LIB_DIR" "$APP_DIR/usr/share/applications" "$APP_DIR/usr/share/icons/hicolor/256x256/apps"
    cp -a "$PUBLISH_DIR/." "$LIB_DIR/"
    remove_debug_symbols "$LIB_DIR"
    chmod +x "$LIB_DIR/Clickra.Desktop"
    bash "$SCRIPT_DIR/check_glibc_floor.sh" "$LIB_DIR"
    ln -s usr/lib/clickra/Clickra.Desktop "$APP_DIR/AppRun"

    cat > "$APP_DIR/clickra.desktop" <<EOF
[Desktop Entry]
Type=Application
Name=Clickra
Name[zh_TW]=搞定啦
Name[zh_CN]=搞定啦
Comment=Document and PDF utility (Preview)
Exec=Clickra.Desktop %F
Icon=clickra
Terminal=false
Categories=Office;Utility;
X-AppImage-Version=$VERSION
EOF
    cp "$APP_DIR/clickra.desktop" "$APP_DIR/usr/share/applications/clickra.desktop"
    cp "$REPO_ROOT/assets/primary/clickra-icon-primary-256.png" "$APP_DIR/clickra.png"
    cp "$APP_DIR/clickra.png" "$APP_DIR/usr/share/icons/hicolor/256x256/apps/clickra.png"
    ln -s clickra.png "$APP_DIR/.DirIcon"
    chmod -R a+rX "$APP_DIR"

    # An AppImage is the runtime followed by a compressed image of the app folder.
    RUNTIME="$STAGE_DIR/runtime"
    IMAGE="$STAGE_DIR/clickra.squashfs"
    download_appimage_runtime "$RID" "$RUNTIME"
    mksquashfs "$APP_DIR" "$IMAGE" -root-owned -noappend -comp zstd -Xcompression-level 19 -b 1M -no-progress -quiet

    PACKAGE="$OUT_DIR/$PACKAGE_NAME.AppImage"
    cat "$RUNTIME" "$IMAGE" > "$PACKAGE"
    chmod 755 "$PACKAGE"

    # Read the finished file back at the place where the runtime looks for the image.
    unsquashfs -no-progress -lls -offset "$(wc -c < "$RUNTIME" | tr -d ' ')" "$PACKAGE" > "$CONTENTS_LIST"
    require_in_package '/AppRun -> usr/lib/clickra/Clickra\.Desktop$' "AppImage is missing AppRun"
    require_in_package '^-rwxr-xr-x .*/usr/lib/clickra/Clickra\.Desktop$' "AppImage is missing the Clickra.Desktop executable"
    require_in_package '\.so$' "AppImage is missing native .so libraries"
    check_package_contents
    ;;

  *)
    echo "ERROR: Unsupported RID '$RID'. Expected osx-arm64, osx-x64, linux-x64, or linux-arm64." >&2
    exit 1
    ;;
esac

ls -lh "$PACKAGE" >> "$CONTENTS_LIST"
echo "Packaged desktop preview: $PACKAGE"
