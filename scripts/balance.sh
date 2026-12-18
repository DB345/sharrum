#!/usr/bin/env bash
# Many-seed balance run (ROADMAP Phase 18 groundwork).
# Usage: scripts/balance.sh [SEEDS=20] [UNTIL=2200-01-01]    env: JOBS (parallel runs, default: CPU count)
# Runs seeds 1..SEEDS headless in parallel, checks each seed and all seeds together with --sanity,
# and writes reports/balance.md (+ balance.json): which checks fail in what share of seeds, and the
# spread of outcomes at 2025/2050/2100/2150/2200.
set -euo pipefail
cd "$(dirname "$0")/.."
SEEDS="${1:-20}"
UNTIL="${2:-2200-01-01}"
JOBS="${JOBS:-$(nproc 2>/dev/null || echo 2)}"
OUT=reports/balance
mkdir -p "$OUT"
rm -f "$OUT"/observe_seed*.json "$OUT"/sanity_seed*.json
dotnet build src/Meridian.Headless -c Release --nologo -v q >/dev/null
BIN=(dotnet run --project src/Meridian.Headless -c Release --no-build --)
export UNTIL OUT
seq 1 "$SEEDS" | xargs -P "$JOBS" -I{} sh -c \
  'dotnet run --project src/Meridian.Headless -c Release --no-build -- --seed {} --until "$UNTIL" --report "$OUT/observe_seed{}.json" > "$OUT/run_seed{}.log" 2>&1 || echo "seed {} failed (see $OUT/run_seed{}.log)"'
reports=$(ls "$OUT"/observe_seed*.json 2>/dev/null | sort -V || true)
[ -n "$reports" ] || { echo "No runs finished."; exit 1; }
for r in $reports; do
  s=$(basename "$r" .json); s=${s#observe_seed}
  "${BIN[@]}" --sanity "$r" --report "$OUT/sanity_seed$s.json" >/dev/null || true
done
set +e
"${BIN[@]}" --sanity $reports --report "$OUT/sanity.json" | head -n 1
set -e
python3 tools/Reports/balance_report.py $reports --seed-sanity "$OUT"/sanity_seed*.json --sanity "$OUT/sanity.json" \
  -o reports/balance.md --json reports/balance.json "$@"
python3 tools/Reports/report_page.py $reports --sanity "$OUT/sanity.json" --title "Meridian balance run ($SEEDS seeds)" -o reports/balance.html
