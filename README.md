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
- `scripts/observe.sh [UNTIL=2150-01-01]` — headless observer runs on seeds 1–5 → `reports/`
- `scripts/bench.sh [YEARS] [--enforce]` — performance benchmark
- `GODOT=/path/to/godot-mono scripts/client.sh [PNG] [client args]` — build the client and take a headless screenshot (client args: `--nation N --speed 1-5 --advance DAYS --mapmode MODE --resource GOOD --select ID --ledger --budget --trade [TAB] --tech [TAB] --energy [TAB] --corporations [TAB] --politics [TAB] --diplomacy [TAB] --army [TAB] --select-army ID (-1: our largest) --select-fleet ID (-1: our largest) --select-wing ID (-1: our largest) --air-target PROVINCE --start-conflict NATION --aggressor --tooltip KEY`; `--army 6` opens the Navy tab, `--army 7` the Air tab, `--army 8` the Sanctions tab; `--aggressor` has our nation annex most of three neighbours (Phase 11 playtests); `--mapmode air` for air superiority (comma key); `--mapmode supply` for supply limits; `--mapmode corporate` for corporate influence (slash key); `--corporations 1` opens the concession bidding screen)
- `scripts/build_map.sh` — rebuild the world map from Natural Earth and the 1999 start data, then resource deposits (`tools/MapBuilder/build_resources.py` from `resources_config.json`) (needs Python 3 + `pip install -r tools/MapBuilder/requirements.txt`)
- `scripts/observe.sh` also runs the cross-seed sanity checks (`--sanity`, writes `reports/sanity.json`; exit 4 on failure)

## Data sources
- Map geometry, borders, places, relief and waterways: [Natural Earth](https://www.naturalearthdata.com/) (public domain).
- 1999 population and GDP: World Bank World Development Indicators (CC BY 4.0), via [datasets/population](https://github.com/datasets/population) and [datasets/gdp](https://github.com/datasets/gdp). Built into `content/startdata.json` by `tools/MapBuilder/build_startdata.py`.
- Resource deposits: approximate 1999 production and about-2020 reserve shares by country from public statistics (USGS Mineral Commodity Summaries, BP Statistical Review of World Energy, IAEA), rounded. See `tools/MapBuilder/resources_config.json`.
