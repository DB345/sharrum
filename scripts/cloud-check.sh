#!/usr/bin/env bash
# Inspect tracked and new files, including staged changes. Run from repo root.
set -euo pipefail
cd "$(git rev-parse --show-toplevel)"
task=${1:?supply M01 or M02}
base=${2:-origin/meridian-cloud}
case "$task" in M01|M02) ;; *) exit 2 ;; esac
fork=$(git merge-base "$base" HEAD)
git diff --check "$fork" --
git diff --no-renames --name-only "$fork" -- >/dev/null
git ls-files --others --exclude-standard >/dev/null
while IFS= read -r -d '' path; do
  case "$task:$path" in
    M01:src/Meridian.Sim.Tests/*.cs|M01:docs/cloud/M01.md|M02:docs/cloud/M02.md) ;;
    *) echo "Outside $task scope: $path" >&2; exit 1 ;;
  esac
done < <(git diff --no-renames --name-only -z "$fork" --; git ls-files --others --exclude-standard -z)
test -s "docs/cloud/$task.md"
echo "$task scope and handoff OK"
if [[ "$task" == M01 ]]; then
  bash scripts/test.sh
fi
