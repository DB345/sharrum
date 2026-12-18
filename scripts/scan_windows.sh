#!/usr/bin/env bash
# Run from the repository root after export. Any scan error or detection blocks publication.
set -euo pipefail
test -s build/windows/Meridian.exe
test -s build/Meridian-windows.zip
image=clamav/clamav:stable
docker pull "$image"
id=$(docker image inspect "$image" --format '{{.Id}}')
# Refresh signatures separately. The updater has no access to the payload,
# and the scanner has no network access. The age check remains mandatory.
db=$(docker volume create)
trap 'docker volume rm "$db" >/dev/null' EXIT
docker run --rm --entrypoint freshclam -v "$db:/var/lib/clamav" "$id" --stdout ||
    echo "Signature refresh unavailable. Checking the age of the bundled signatures."
scan() {
    docker run --rm --network none --entrypoint clamscan \
        -v "$db:/var/lib/clamav:ro" -v "$PWD/build:/payload:ro" "$id" "$@"
}
scan --version
scan --recursive --infected --fail-if-cvd-older-than=5 \
    --max-filesize=512M --max-scansize=2048M --alert-exceeds-max=yes \
    /payload/windows /payload/Meridian-windows.zip
