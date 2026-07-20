#!/usr/bin/env bash
set -euo pipefail

# Build MuteMyMike as a self-contained Apple Silicon (.app) bundle.
# Run this on a Mac with the .NET 8 SDK installed.

ROOT="$(cd "$(dirname "$0")" && pwd)"
PROJ="$ROOT/MuteMyMike.Mac/MuteMyMike.Mac.csproj"
OUT="$ROOT/publish/osx-arm64"
APP="$ROOT/publish/MuteMyMike.app"

echo "Publishing for osx-arm64..."
dotnet publish "$PROJ" -c Release -r osx-arm64 --self-contained true \
  -p:PublishSingleFile=true \
  -p:IncludeNativeLibrariesForSelfExtract=true \
  -o "$OUT"

echo "Creating MuteMyMike.app..."
rm -rf "$APP"
mkdir -p "$APP/Contents/MacOS"
mkdir -p "$APP/Contents/Resources"

cp "$OUT/MuteMyMike" "$APP/Contents/MacOS/MuteMyMike"
chmod +x "$APP/Contents/MacOS/MuteMyMike"
cp "$ROOT/MuteMyMike.Mac/Resources/Info.plist" "$APP/Contents/Info.plist"

# Copy companion files if present (non-single-file leftovers)
if compgen -G "$OUT/*" > /dev/null; then
  # Keep executable primary; ignore pdb/json
  true
fi

echo "Done: $APP"
echo ""
echo "First run:"
echo "  1) open \"$APP\""
echo "  2) System Settings → Privacy & Security → Accessibility → enable MuteMyMike"
echo "  3) Hold Right Control to talk (remappable in Settings)"
