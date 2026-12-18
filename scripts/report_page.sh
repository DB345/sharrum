#!/usr/bin/env bash
# Phone-friendly world report: charts every yearly figure of the latest observer runs.
# Usage: scripts/report_page.sh [OUT=reports/world.html]   (run scripts/observe.sh first)
set -euo pipefail
cd "$(dirname "$0")/.."
OUT="${1:-reports/world.html}"
args=()
[ -f reports/sanity.json ] && args+=(--sanity reports/sanity.json)
[ -f reports/bench.json ] && args+=(--bench reports/bench.json)
note="$(git rev-parse --short HEAD 2>/dev/null || true)"
python3 tools/Reports/report_page.py reports/observe_seed*.json "${args[@]}" --note "${note:+commit $note}" -o "$OUT"
