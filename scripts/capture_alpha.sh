#!/usr/bin/env bash
set -euo pipefail
out="$PWD/build/screens"
mkdir -p "$out"
export LIBGL_ALWAYS_SOFTWARE=1
capture() {
    name="$1"
    shift
    timeout 150 "$GODOT" --path client --rendering-method gl_compatibility --audio-driver Dummy --resolution 1600x900 -- \
        --screenshot "$out/$name.png" --quit-after-frames 16 "$@"
    test -s "$out/$name.png"
}
capture 01-Title --capture-menu
capture 02-Nations --capture-picker
capture 03-World --observer
capture 04-Province --nation 84 --capture-capital --zoom 2
capture 05-Army --nation 183 --select-army -1 --capture-army --zoom 7
capture 06-Atlas --observer --center 12.5 43 --zoom 4
capture 07-Terrain --observer --center 11 46 --zoom 5 --mapmode terrain
capture 08-Formation --nation 84 --capture-formation --zoom 10
capture 09-Fleet --nation 183 --capture-sea --zoom 7
capture 10-Air --nation 183 --capture-air --zoom 10
capture 11-Models --observer --unit-gallery --gallery-page pieces
