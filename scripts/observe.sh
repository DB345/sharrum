#!/usr/bin/env bash
# Headless observer runs. Usage: scripts/observe.sh [UNTIL=2150-01-01] [SEEDS="1 2 3 4 5"]
# Writes reports/observe_seed<N>.json and copies seed 1 to reports/latest.json.
set -euo pipefail
cd "$(dirname "$0")/.."
UNTIL="${1:-2150-01-01}"
SEEDS="${SEEDS:-1 2 3 4 5}"
dotnet build src/Meridian.Headless -c Release --nologo -v q >/dev/null
for s in $SEEDS; do
  dotnet run --project src/Meridian.Headless -c Release --no-build -- --seed "$s" --until "$UNTIL" --report "reports/observe_seed$s.json"
done
first="${SEEDS%% *}"
cp "reports/observe_seed$first.json" reports/latest.json
reports=""
for s in $SEEDS; do reports="$reports reports/observe_seed$s.json"; done
dotnet run --project src/Meridian.Headless -c Release --no-build -- --sanity $reports --report reports/sanity.json
