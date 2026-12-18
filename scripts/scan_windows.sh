#!/usr/bin/env bash
# Run from the repository root after export. Any scan error or detection blocks publication.
set -euo pipefail
test -s build/windows/Meridian.exe
test -s build/Meridian-windows.zip
image=clamav/clamav:stable
docker pull "$image"
id=$(docker image inspect "$image" --format '{{.Id}}')
scan() {
    docker run --rm --network none --entrypoint clamscan \
        -v "$PWD/build:/payload:ro" "$id" "$@"
}
scan --version
scan --recursive --infected --fail-if-cvd-older-than=5 \
    --max-filesize=512M --max-scansize=2048M --alert-exceeds-max=yes \
    /payload/windows /payload/Meridian-windows.zip
