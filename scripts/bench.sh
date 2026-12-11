#!/usr/bin/env bash
# Performance benchmark. Usage: scripts/bench.sh [YEARS=10] [--enforce]
set -euo pipefail
cd "$(dirname "$0")/.."
YEARS="${1:-10}"; shift || true
dotnet run --project src/Meridian.Headless -c Release -- --bench --years "$YEARS" --report reports/bench.json "$@"
