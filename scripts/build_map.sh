#!/usr/bin/env bash
# Rebuilds the world map content from Natural Earth, then fills in fictional names, colours and flags.
# Requires Python 3 with tools/MapBuilder/requirements.txt (shapely, numpy) and the .NET 8 SDK.
# Downloads (~70 MB) are cached in tools/MapBuilder/cache/. Existing country names/flags are kept.
set -euo pipefail
cd "$(dirname "$0")/.."
python3 tools/MapBuilder/build_map.py "$@"
dotnet run --project tools/ContentForge -- content
python3 tools/MapBuilder/build_startdata.py
python3 tools/MapBuilder/build_resources.py
