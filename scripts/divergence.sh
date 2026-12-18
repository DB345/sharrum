#!/usr/bin/env bash
# Determinism check with a pinpoint: runs the same seed twice with monthly snapshots and reports the
# first month where the two runs differ, with the fields that differ.
# Usage: scripts/divergence.sh [SEED=1] [UNTIL=2010-01-01] [EVERY=1m]
set -euo pipefail
cd "$(dirname "$0")/.."
SEED="${1:-1}"; UNTIL="${2:-2010-01-01}"; EVERY="${3:-1m}"
OUT=reports/divergence
rm -rf "$OUT/a" "$OUT/b"; mkdir -p "$OUT/a" "$OUT/b"
dotnet build src/Meridian.Headless -c Release --nologo -v q >/dev/null
for run in a b; do
  dotnet run --project src/Meridian.Headless -c Release --no-build -- --seed "$SEED" --until "$UNTIL" \
    --snapshot-every "$EVERY" --snapshot-dir "$OUT/$run" > "$OUT/$run.log" &
done
wait
python3 tools/Reports/save_inspect.py first-split "$OUT/a" "$OUT/b"
