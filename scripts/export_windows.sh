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
cp scripts/Host.cmd "$OUT/"
python3 - "$OUT" <<'CHECK'
from pathlib import Path
import sys
root = Path(sys.argv[1])
dll, = root.glob("data_*/Meridian.Client.dll")
data = dll.read_bytes()
for symbol in ("ParseInputEvent", "WarpMouse", "ProbeClicks", "ArrangeCrisis", "_pickerProbe", "--click-probe", "--capture-launch"):
    if any(symbol.encode(enc) in data for enc in ("ascii", "utf-16le")):
        raise SystemExit(f"UI test code in release: {symbol}")
print("Verified release client excludes mouse test harness")
CHECK
cp docs/MULTIPLAYER.md ALPHA.md "$OUT/"
mkdir -p "$OUT/Notices"
cp docs/ASSET_REGISTER.md "$OUT/Notices/"
find client/fonts -maxdepth 1 -type f -iname '*.txt' -exec cp '{}' "$OUT/Notices/" \;
cat > "$OUT/README.txt" <<'TXT'
Project Meridian 0.1.0-alpha.6.8.1 (Windows x86_64)

Run Meridian.exe. Keep the content folder and the data_* folder beside it.
Press F11 on the title screen to benchmark a fresh world. Leave the game focused.
The test takes about 90 seconds. Escape exits. No campaign saves are written.
Results: %APPDATA%\Godot\app_userdata\Project Meridian\benchmarks
Ctrl+K finds departments and map modes. F10 changes presentation settings.
F2 opens World. Read ALPHA.md for an opening playtest and the controls.
Supply tracks trade disruptions, oil reserves and international responses.
Forces sets field orders, equipment priorities, wartime posture and multiplayer turn length.
Choose a province, then use Build to survey it or Talks to approach its owner.
F4 opens Cabinet. Review decisions, read monthly accounts, invest abroad and follow battles.
Space resumes after a decision. Adjust popups and pauses in Cabinet > Settings.
Select an army and hover visible opposition to compare forces. Click a battle to follow it.
Keep a separate copy of older saves. This build writes format 13. Use a new slot and check autosave.
Start a new campaign for the revised forces. Use a new multiplayer slot and matching 6.8 clients.

For a private game run Host.cmd on one PC. Join from Multiplayer using the printed address and your own seat code.
Name a save slot to resume later with the same country list. Use a trusted LAN only.
Saves and settings are stored in %APPDATA%\Godot\app_userdata\Project Meridian.
This preview is unsigned. If a security tool blocks it, stop and report the warning.
TXT
rm -f "$ZIP"
(cd "$OUT" && zip -qr "$(realpath -m "../../$ZIP")" .)
echo "Windows build: $ZIP ($(du -h "$ZIP" | cut -f1))"
