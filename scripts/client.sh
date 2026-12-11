#!/usr/bin/env bash
# Builds the Godot client and takes a headless screenshot under xvfb.
# Usage: scripts/client.sh [SCREENSHOT=reports/client.png] [extra client args...]
# Set GODOT to the Godot 4 .NET binary (default: godot on PATH).
set -euo pipefail
cd "$(dirname "$0")/.."
GODOT="${GODOT:-godot}"
SHOT="${1:-reports/client.png}"; shift || true
mkdir -p "$(dirname "$SHOT")"
SHOT="$(realpath "$SHOT")"
dotnet build client/Meridian.Client.csproj --nologo -v q
timeout 180 "$GODOT" --headless --path client --import >/dev/null 2>&1 || true
timeout 180 xvfb-run -a -s "-screen 0 1280x720x24" "$GODOT" --path client --rendering-driver opengl3 -- \
  --run --screenshot "$SHOT" --quit-after-frames 120 "$@" 2>&1 | grep -v -E "^ALSA|audio" || true
test -s "$SHOT" && echo "Client OK: $SHOT"
