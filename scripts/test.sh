#!/usr/bin/env bash
# Runs every sim test (unit, determinism, save/load, content validation).
# Output is short by default: build errors, failing tests and the final counts only.
# The full log stays in reports/test.log; set VERBOSE=1 to print it.
set -euo pipefail
cd "$(dirname "$0")/.."
mkdir -p reports
if [ "${VERBOSE:-0}" = "1" ]; then
  dotnet test Meridian.sln --nologo "$@"
  exit $?
fi
status=0
dotnet test Meridian.sln --nologo -v q --logger "console;verbosity=minimal" "$@" > reports/test.log 2>&1 || status=$?
# Keep errors, failures (with their message and first stack lines) and the summary lines.
grep -E -A 12 "error [A-Z]+[0-9]+|^\s*Failed |\[FAIL\]" reports/test.log | head -150 || true
grep -E "^(Passed|Failed)!|Total tests|Build FAILED" reports/test.log || true
[ "$status" -eq 0 ] && echo "Tests OK" || echo "Tests FAILED (exit $status); full log: reports/test.log"
exit "$status"
