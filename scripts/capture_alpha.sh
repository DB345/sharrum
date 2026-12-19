#!/usr/bin/env bash
set -euo pipefail
out="$PWD/build/screens"
mkdir -p "$out"
export LIBGL_ALWAYS_SOFTWARE=1
dotnet build client/Meridian.Client.csproj -c Debug -p:MeridianUiTests=true --nologo -v q
timeout 90 "$GODOT" --headless --path client --script ../scripts/check_atlas.gd
capture() {
    name="$1"
    shift
    timeout 150 "$GODOT" --path client --rendering-method gl_compatibility --audio-driver Dummy --resolution 1600x900 -- \
        --screenshot "$out/$name.png" --quit-after-frames 16 "$@"
    test -s "$out/$name.png"
}
for nation in 183 80 56; do
    MERIDIAN_PLAY_DIR="$out" MERIDIAN_SESSION=production timeout 200 "$GODOT" --path client --rendering-method gl_compatibility --audio-driver Dummy --resolution 1600x900 -- --nation "$nation" --zoom 5 --click-probe
    test -s "$out/Treasury-$nation.png"
done
for session in pacific iran crisis desk war; do
    nation=183
    if [[ "$session" == iran ]]; then nation=80; fi
    MERIDIAN_PLAY_DIR="$out" MERIDIAN_SESSION="$session" timeout 200 "$GODOT" --path client --rendering-method gl_compatibility --audio-driver Dummy --resolution 1600x900 -- --nation "$nation" --zoom 6 --speed 3 --click-probe
done
test -s "$out/37-Recovery.png" && test -s "$out/35-Commitment.png" && test -s "$out/23-Briefing.png" && test -s "$out/28-Outcome.png" || exit 1
if [[ "${MERIDIAN_SMOKE:-}" == 1 ]]; then exit 0; fi
MERIDIAN_PLAY_DIR="$out" timeout 140 "$GODOT" --path client --rendering-method gl_compatibility --audio-driver Dummy --resolution 1600x900 -- --nation 183 --zoom 7 --speed 3 --click-probe
capture 13-Peru --nation 183 --select 2698 --capture-relations --center -76 -12 --zoom 3
capture 01-Title --capture-menu
capture 02-Nations --capture-picker
capture 12-Launch --capture-picker --capture-launch | tee build/picker.log
grep -q 'Picker verified drag, zoom, search and map selection' build/picker.log
grep -q 'Picker campaign started as Italy' build/picker.log
capture 03-World --observer
capture 04-Province --nation 84 --capture-capital --zoom 2
capture 05-Army --nation 183 --select-army -1 --capture-army --zoom 7
capture 06-Atlas --observer --center 12.5 43 --zoom 4
capture 07-Terrain --observer --center 11 46 --zoom 5 --mapmode terrain
capture 08-Formation --nation 84 --capture-formation --zoom 10
capture 09-Fleet --nation 183 --capture-sea --zoom 7
capture 10-Air --nation 183 --capture-air --zoom 10
capture 11-Models --observer --unit-gallery --gallery-page pieces

capture 38-IndustryMap --nation 183 --capture-capital --zoom 4 --mapmode economy
capture 39-SupplyMap --nation 80 --capture-capital --zoom 4 --mapmode supply
