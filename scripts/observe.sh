#!/usr/bin/env bash
# Headless observer runs. Usage: scripts/observe.sh [UNTIL=2150-01-01] [SEEDS="1 2 3 4 5"]
# Writes reports/observe_seed<N>.json and copies seed 1 to reports/latest.json.
# Output is short by default: one line per seed plus only the failing sanity checks.
# Full logs stay in reports/observe_seed<N>.log and reports/sanity.log; set VERBOSE=1 to print them.
set -euo pipefail
cd "$(dirname "$0")/.."
UNTIL="${1:-2150-01-01}"
SEEDS="${SEEDS:-1 2 3 4 5}"
VERBOSE="${VERBOSE:-0}"
CONTENT_ARGS=()
SCENARIO=()
[ "${NO_CLIMATE_SOLUTIONS:-0}" = 1 ] && SCENARIO=(--no-climate-solutions)
[ -n "${CONTENT:-}" ] && CONTENT_ARGS=(--content "$CONTENT")
dotnet build src/Meridian.Headless -c Release --nologo -v q >/dev/null
mkdir -p reports
pids=()
status=0
jobs=${JOBS:-4}
[[ "$jobs" =~ ^[1-9][0-9]*$ ]] || exit 2
for s in $SEEDS; do
  dotnet run --project src/Meridian.Headless -c Release --no-build -- "${SCENARIO[@]}" --seed "$s" --until "$UNTIL" "${CONTENT_ARGS[@]}" --report "$PWD/reports/observe_seed$s.json" > "reports/observe_seed$s.log" 2>&1 &
  pids+=($!)
  if (( ${#pids[@]} >= jobs )); then
    wait "${pids[0]}" || status=$?
    pids=("${pids[@]:1}")
  fi
done
for pid in "${pids[@]}"; do wait "$pid" || status=$?; done
for s in $SEEDS; do
  if [ "$VERBOSE" = "1" ]; then
    cat "reports/observe_seed$s.log"
  else
    # One line per seed; errors print in full (first 40 lines) because they need reading.
    if grep -q -E "FATAL|Exception" "reports/observe_seed$s.log"; then
      echo "seed $s: ERROR"; grep -A 40 -m 1 -E "FATAL|Exception" "reports/observe_seed$s.log"
    else
      echo "seed $s: $(grep -m 1 '^Done:' "reports/observe_seed$s.log" || echo 'no Done line')"
    fi
  fi
done
[ "$status" -eq 0 ] || { echo "An observer run failed (exit $status)"; exit "$status"; }
first="${SEEDS%% *}"
cp "reports/observe_seed$first.json" reports/latest.json
reports=()
for s in $SEEDS; do reports+=("$PWD/reports/observe_seed$s.json"); done
sanity_status=0
rm -f reports/sanity.json
dotnet run --project src/Meridian.Headless -c Release --no-build -- --sanity "${reports[@]}" "${CONTENT_ARGS[@]}" --report "$PWD/reports/sanity.json" > reports/sanity.log 2>&1 || sanity_status=$?
if [ "$VERBOSE" = "1" ]; then cat reports/sanity.log; fi
if [ -s reports/sanity.json ]; then
  python3 scripts/sanity_summary.py reports/sanity.json || true
else
  cat reports/sanity.log
fi
exit "$sanity_status"
