# Project Meridian (working title)

Modern-day grand strategy, 1999–2200. EU4-style conquest meets HOI4-style resources and air war.

## Alpha 6.8 integration preview

Use the [playtest notes](ALPHA.md) and [verification record](docs/PROGRESS.md) for this branch. The [simulation change log](docs/CLAUDE_6_8_PROGRESS.md) covers war, logistics, diplomacy, domestic politics and starting forces. Back up existing saves before testing and start a fresh campaign for the new 1999 setup.

## Alpha 6.7

See [release notes](docs/ALPHA_6_7_RELEASE.md), [controls](ALPHA.md), [Windows instructions](docs/WINDOWS.md) and the [test record](docs/ALPHA_6_7_PROGRESS.md). The game uses Godot 4.4.1 .NET and .NET 8. Open the existing checkout and follow CLAUDE.md and the [handoff](docs/CHATGPT_HANDOFF.md) before development.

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
