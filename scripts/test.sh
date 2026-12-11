#!/usr/bin/env bash
# Runs every sim test (unit, determinism, save/load, content validation).
set -euo pipefail
cd "$(dirname "$0")/.."
dotnet test Meridian.sln --nologo "$@"
