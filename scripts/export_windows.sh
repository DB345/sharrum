#!/usr/bin/env bash
# Exports the Godot client as a Windows x86_64 build and zips it with the game content.
# Usage: scripts/export_windows.sh [OUTPUT_ZIP=build/Meridian-windows.zip]
# Needs GODOT (the Godot 4.4.1 .NET editor binary) and the matching .NET export templates in
# ~/.local/share/godot/export_templates/4.4.1.stable.mono/ (see docs/WINDOWS.md).
set -euo pipefail
cd "$(dirname "$0")/.."
GODOT="${GODOT:-godot}"
ZIP="${1:-build/Meridian-windows.zip}"
OUT=build/windows
rm -rf "$OUT"
mkdir -p "$OUT" "$(dirname "$ZIP")"
dotnet build client/Meridian.Client.csproj --nologo -v q
timeout 300 "$GODOT" --headless --path client --import >/dev/null 2>&1 || true
timeout 900 "$GODOT" --headless --path client --export-release "Windows Desktop" "../$OUT/Meridian.exe" 2>&1 \
  | grep -E "ERROR|error|Export" | grep -v "rcedit" || true
test -s "$OUT/Meridian.exe" && ls -d "$OUT"/data_* >/dev/null 2>&1 || { echo "Export failed: Meridian.exe or its .NET data folder is missing"; exit 1; }
# The game reads its data from content/ beside the executable.
mkdir -p "$OUT/content"
cp -r content/*.json content/*.gz content/schemas "$OUT/content/"
dotnet publish src/Meridian.Headless -c Release -r win-x64 --self-contained true -o "$OUT/Host"
cp scripts/Host.cmd scripts/Capture.cmd "$OUT/"
cp docs/MULTIPLAYER.md "$OUT/"
cat > "$OUT/README.txt" <<'TXT'
Project Meridian (Windows x86_64)

For a private game run Host.cmd on one PC. Join from Multiplayer using the printed address and your own seat code.
Run Meridian.exe. Keep the content folder and the data_* folder beside it.
Saves and settings are stored in %APPDATA%\Godot\app_userdata\Project Meridian.
Windows may warn that the publisher is unknown: choose More info, then Run anyway.
TXT
rm -f "$ZIP"
(cd "$OUT" && zip -qr "$(realpath -m "../../$ZIP")" .)
echo "Windows build: $ZIP ($(du -h "$ZIP" | cut -f1))"
