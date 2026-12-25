#!/usr/bin/env bash
# Build an install-ready MuteMyMike.app for Apple Silicon and package ZIP (+ DMG).
# Run on macOS 13+ with the .NET 8 SDK.
set -euo pipefail

ROOT="$(cd "$(dirname "$0")" && pwd)"
PROJ="$ROOT/MuteMyMike.Mac/MuteMyMike.Mac.csproj"
VERSION="$(grep -E '<Version>' "$PROJ" | sed -E 's/.*<Version>([^<]+)<\/Version>.*/\1/' | head -1)"
VERSION="${VERSION:-1.0.0}"

OUT="$ROOT/publish/osx-arm64"
APP="$ROOT/publish/MuteMyMike.app"
DIST="$ROOT/publish/dist"
ZIP="$DIST/MuteMyMike-macos-arm64.zip"
DMG="$DIST/MuteMyMike-macos-arm64.dmg"
STAGE="$DIST/stage"

echo "==> Publishing MuteMyMike $VERSION for osx-arm64..."
rm -rf "$OUT" "$APP" "$DIST"
mkdir -p "$OUT" "$DIST"

dotnet publish "$PROJ" -c Release -r osx-arm64 --self-contained true \
  -p:PublishSingleFile=true \
  -p:IncludeNativeLibrariesForSelfExtract=true \
  -p:DebugType=None \
  -p:DebugSymbols=false \
  -o "$OUT"

echo "==> Assembling MuteMyMike.app..."
mkdir -p "$APP/Contents/MacOS" "$APP/Contents/Resources"
cp "$OUT/MuteMyMike" "$APP/Contents/MacOS/MuteMyMike"
chmod +x "$APP/Contents/MacOS/MuteMyMike"
cp "$ROOT/MuteMyMike.Mac/Resources/Info.plist" "$APP/Contents/Info.plist"

# Keep the bundle version in sync with the csproj (the plist is a static template).
/usr/libexec/PlistBuddy -c "Set :CFBundleShortVersionString $VERSION" "$APP/Contents/Info.plist"
/usr/libexec/PlistBuddy -c "Set :CFBundleVersion $VERSION" "$APP/Contents/Info.plist"

# Optional AppIcon.icns from Assets/muted.png (tray-sized; upscaled for Finder).
ICON_SRC="$ROOT/MuteMyMike.Mac/Assets/muted.png"
if [[ -f "$ICON_SRC" ]] && command -v sips >/dev/null && command -v iconutil >/dev/null; then
  ICONSET="$(mktemp -d)/AppIcon.iconset"
  mkdir -p "$ICONSET"
  for size in 16 32 128 256 512; do
    sips -z "$size" "$size" "$ICON_SRC" --out "$ICONSET/icon_${size}x${size}.png" >/dev/null
    double=$((size * 2))
    sips -z "$double" "$double" "$ICON_SRC" --out "$ICONSET/icon_${size}x${size}@2x.png" >/dev/null
  done
  iconutil -c icns "$ICONSET" -o "$APP/Contents/Resources/AppIcon.icns"
  /usr/libexec/PlistBuddy -c 'Add :CFBundleIconFile string AppIcon' "$APP/Contents/Info.plist" 2>/dev/null \
    || /usr/libexec/PlistBuddy -c 'Set :CFBundleIconFile AppIcon' "$APP/Contents/Info.plist"
  rm -rf "$(dirname "$ICONSET")"
  echo "    AppIcon.icns embedded"
fi

echo "==> Ad-hoc codesign (unsigned distribution; notarization still requires a Developer ID)..."
if command -v codesign >/dev/null; then
  codesign --force --deep --sign - "$APP" 2>/dev/null || \
    codesign --force --sign - "$APP/Contents/MacOS/MuteMyMike"
  codesign --verify --verbose=2 "$APP" || true
fi

cat > "$DIST/FIRST_RUN.txt" <<EOF
MuteMyMike ${VERSION} — macOS Apple Silicon
==========================================

Install
  1. Drag MuteMyMike.app to Applications (or leave it anywhere).
  2. Open it once. If macOS blocks it (unsigned download):
       • Right-click MuteMyMike.app → Open → Open
       • Or run:  xattr -cr /Applications/MuteMyMike.app
  3. System Settings → Privacy & Security → Accessibility → enable MuteMyMike.
  4. Hold Right Control to talk (change in Settings from the menu bar icon).

Notes
  • Apple Silicon (arm64) only — macOS 13+
  • Mutes the default microphone input for all apps on that device
  • Config/logs: ~/Library/Application Support/MuteMyMike/
  • Updating from v1.0.0? Remove MuteMyMike from Privacy & Security →
    Accessibility and add it again. Unsigned builds change identity between
    releases, so the old grant does not carry over.
EOF

echo "==> Creating ZIP..."
mkdir -p "$STAGE"
cp -R "$APP" "$STAGE/MuteMyMike.app"
cp "$DIST/FIRST_RUN.txt" "$STAGE/FIRST_RUN.txt"
# Archive contents (not the stage folder) so unzip yields MuteMyMike.app + FIRST_RUN.txt.
(
  cd "$STAGE"
  if command -v ditto >/dev/null; then
    # Zip .app with macOS metadata, then add the readme beside it.
    ditto -c -k --sequesterRsrc --keepParent MuteMyMike.app "$ZIP"
    zip -q "$ZIP" FIRST_RUN.txt
  else
    zip -qry "$ZIP" MuteMyMike.app FIRST_RUN.txt
  fi
) &
zip_pid=$!

# Both packagers read the signed bundle and use separate staging directories.
(
  if ! command -v hdiutil >/dev/null; then
    exit 0
  fi
  echo "==> Creating DMG..."
  DMG_ROOT="$DIST/dmgroot"
  mkdir -p "$DMG_ROOT"
  cp -R "$APP" "$DMG_ROOT/MuteMyMike.app"
  cp "$DIST/FIRST_RUN.txt" "$DMG_ROOT/FIRST_RUN.txt"
  ln -s /Applications "$DMG_ROOT/Applications"
  # Leave room for filesystem metadata when hdiutil underestimates the image.
  payload_kib=$(du -sk "$DMG_ROOT" | cut -f1)
  hdiutil create \
    -volname "MuteMyMike $VERSION" \
    -srcfolder "$DMG_ROOT" \
    -size "$(( (payload_kib + 1023) / 1024 + 64 ))m" \
    -ov -format UDZO \
    "$DMG"
  rm -rf "$DMG_ROOT"
) &
dmg_pid=$!

status=0
wait "$zip_pid" || status=1
wait "$dmg_pid" || status=1
if (( status != 0 )); then
  exit "$status"
fi

rm -rf "$STAGE"

echo ""
echo "Done."
echo "  App:  $APP"
echo "  ZIP:  $ZIP"
[[ -f "$DMG" ]] && echo "  DMG:  $DMG"
echo ""
echo "Distribute the ZIP (or DMG). Recipients: drag to Applications, then grant Accessibility."
