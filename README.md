# Project Meridian (working title)

Modern-day grand strategy, 1999–2200. EU4-style conquest meets HOI4-style resources and air war.

## Getting started with Claude Code
1. Put these files in an empty folder and run `git init`.
2. Install the .NET 8 SDK and Godot 4 (.NET edition).
3. Open Claude Code in the folder and say:
   > Read CLAUDE.md and start Phase 0. Keep going phase by phase until you're blocked or I stop you.

## Docs
- `CLAUDE.md`: working rules for Claude Code
- `docs/GDD.md`: game design document
- `docs/ROADMAP.md`: phased build plan with tests
- `docs/DECISIONS.md`: decisions log
- `docs/PROGRESS.md`: build status and playtest checklists

## Common commands
- `scripts/test.sh` — all sim tests
- `scripts/observe.sh [UNTIL]` — headless observer runs on seeds 1–5 → `reports/`
- `scripts/bench.sh [YEARS] [--enforce]` — performance benchmark
- `GODOT=/path/to/godot-mono scripts/client.sh [PNG]` — build the client and take a headless screenshot
- `scripts/build_map.sh` — rebuild the world map from Natural Earth (needs Python 3 + `pip install -r tools/MapBuilder/requirements.txt`)
