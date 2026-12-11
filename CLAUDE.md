# Sharrum: project briefing for Claude Code

Sharrum is a historical grand strategy game set from about 1350 to 900 BCE in the Late Bronze Age Mediterranean and Near East. It runs in three acts: the golden age of the Great Kings, the Bronze Age Collapse, and rebuilding into the Iron Age. Dante (the owner) is building it with an AI "studio" for passive income. He directs; the studio does the work.

## How Dante works

- Keep replies concise. He often works from his phone.
- The studio staff (below) speak only when he calls them. Don't run them as scheduled tasks.
- He makes the big calls: setting, scope, title, anything public. Never post devlogs or create store pages without his go-ahead.
- He wants to "go big," but the producer is a Gardener, so flag scope creep yourself.

## The studio (personas Dante hired)

| Role | Hire | Stance |
| --- | --- | --- |
| Creative Director | The Historian | Grounded, deep historical simulation |
| Lead Systems Designer | The Simulationist | Emergent economy: pops, grain, trade, climate |
| Technical Director | The Architect + Performance Hawk | Data-driven and moddable, built for 2,000+ provinces at speed |
| AI Programmer | Personality Engine + Chess Engine | Traits pick goals, a planner picks moves, no cheating |
| World and Narrative | The Event Writer | Many branching, historically based events |
| Art Director | The Cartographer | A hand-painted parchment map is the star |
| Producer | The Gardener | Playtest-driven; grow outward from a slice |
| Marketing | The Devlogger | Devlogs and wishlists (on hold) |

The full kickoff packet (pillars, systems, first 20 events, AI design, roadmap) is a Claude doc: https://claude.ai/artifact/Mxs8UE5GZj1nb2xCwfUJEo

## Decisions made

- **Title:** Sharrum (Akkadian for "king"); still needs Steam and trademark checks.
- **Span:** 1350 to 900 BCE.
- **Engine:** Godot 4.5 with the simulation core in C++ from day one, rather than porting from C# later.
- **First slice:** the Aegean and Anatolia, 260 land provinces and 26 sea zones (map draft 2). Grow outward from there.
- **Devlog:** on hold.

## Layout

```
core/       engine-independent C++17 simulation (CMake). Never include Godot headers here.
  include/sharrum/  world.h (data-oriented state), sim.h (Tuning + Sim), map_index.h
  src/              sim.cpp (all monthly systems), loader.cpp (CSV), map_index.cpp, world.cpp
  tests/            test_core.cpp (41 checks: era runs and balance bands, rulers, succession, AI policy, austerity); fixtures/provinces.rle
  bench/            bench_year.cpp (budget: 1 game year < 60 s; currently ~0.7 ms at 2,500 provinces)
extension/  GDExtension wrapper (godot-cpp 4.5 via CMake FetchContent): the SharrumSim class
game/       Godot 4.5 project: scripts/main.gd, shaders/province_map.gdshader, tests/smoke_test.gd
  data/     realms.csv, provinces.csv, adjacency.csv, trade_links.csv, rulers.csv,
            map/provinces.png (ID map), map/definition.csv, map/background.jpg, map/sea_zones.csv
tools/      convert_map_draft.py (map draft 2 JSON -> game CSVs); playtest/ (frozen JS prototype, see below)
```

## Build and test

```
cmake -S core -B build-core -DCMAKE_BUILD_TYPE=Release && cmake --build build-core -j
build-core/sharrum_tests game/data core/tests/fixtures/provinces.rle
build-core/sharrum_bench 2500 60 10

cmake -S extension -B build-ext && cmake --build build-ext --config Release   # writes game/bin/
godot --headless --path game --import      # once per fresh clone: registers the extension
godot --headless --path game --script res://tests/smoke_test.gd

# Release exports need a second extension build (godot-cpp target template_release -> game/bin/*sharrum.release.*);
# the editor and debug exports use the default (template_debug) build. Mixing them crashes the game.
cmake -S extension -B build-ext-release -DGODOTCPP_TARGET=template_release && cmake --build build-ext-release --config Release
godot --headless --path game --export-release "Linux" ../build-export/linux/sharrum.x86_64

# Web (Emscripten 4.0.11, matching Godot 4.5's web templates; no threads):
emcmake cmake -S extension -B build-web-release -DGODOTCPP_THREADS=OFF -DGODOTCPP_TARGET=template_release
cmake --build build-web-release
godot --headless --path game --export-release "Web" ../build-export/web/index.html
python3 tools/package_web.py build-export/web    # splits the 41 MB engine file for hosts with a 32 MiB limit
```

## Status, December 2026

- **Core:** builds; all 41 checks pass. Monthly order: succession (first month of each year), AI policy, climate (drifting drought cells plus the Late Bronze Age dry period, harvests down as much as 25% from about 1250 to 950 BCE), harvest (land capacity with diminishing returns, palace tax, spoilage), palace (rations, austerity, then famine relief within a monthly budget and a reserve), trade (tin from Mitanni, copper from Cyprus, diffusing along links that raids damage), bronze, people (hunger, flight, famine, growth, resettlement of abandoned land), and Strain (0 to 100: food, bronze, rations and austerity, trade, unrest, decline).
- **Rulers and AI policy (ported from the JS play-test):** rulers load from `rulers.csv`; yearly succession (death risk rises after 35; heirs get two random traits and a name from the pool, with numerals); each non-player realm steers tax, rations and relief toward trait-driven targets (all numbers in `Tuning`). `Sim::set_player` marks a realm the AI leaves alone. Chronicle lines go to `World::events`.
- **Web build:** works in Chromium on desktop and phone sizes: the interface scales with the screen, narrow screens get bottom tabs (Province, Your realm, Chronicle), and you drag to pan and pinch to zoom. Release exports for Linux and Web run.
- **Extension and Godot project:** compiled and run on Linux with godot-cpp 4.5 and Godot 4.5: the headless smoke test passes, and the main scene renders under a virtual display (OpenGL). Not yet built on Windows. GDScript API: `set_player_realm`, `set_realm_policy`, `take_events`, and `get_realm_info` with ruler, traits, tax, ration, relief and austerity. `main.gd` has a "Play as" picker, tax, ration and relief sliders, and a chronicle panel.
- **Balance pass 2 (December 2026):** two fixes to runaway famine. Farmers on underused land yield more (`best_land_bonus`, fewer farmers work the best fields), so a province under the dry period can find a smaller size it can feed instead of starving to nothing. Displaced people (refugees, palace staff who left) now take up farming wherever land is free, not only where nobody is hungry. Before, they ate the village grain without farming, which wiped out the small palace realms (Seha, Wilusa, Alashiya) on every run.
- **Outcomes (five weather seeds, measured against 1250 BCE):** with AI the realms keep 47-66% of their people at the low point (do-nothing: 24-42%). Realms differ: the worst falls to 13-31%, the best keeps 62-79%; Ahhiyawa often falls hardest. All recover past 1250 levels by 900. The tests pin these bands.
- **Strain peaks at 32-44 with AI**, never the collapse threshold of 70: famine alone can't push it there, because bronze and trade (20 of the 100 points) stay intact. Raids on trade (the Sea Peoples) should supply the rest once events and armies exist. Palace staff fall from 13,200 to a few hundred and never rebuild; rebuilding belongs to the Iron Age act.

## The JS play-test (frozen)

`tools/playtest/index.html` is a phone play-test that copied the core into JavaScript. Dante decided to **stop maintaining the JS copy**; the C++ core is the single source of truth. Its rulers, succession, AI policy and austerity are now ported. The live page is https://claude.ai/artifact/K7iceJixSwSytFLAzQDffb.

## Next steps, in order

1. Build the extension on Windows and play it (Dante).
2. Dante plays the web build on his phone and reports what feels wrong.
3. Then the kickoff packet's roadmap: diplomacy and ruler memory, armies and sieges on the daily tick, and events fired from simulation state (the Event Writer's first 20).

## Conventions

- All tunable numbers live in `Tuning` (sim.h) or the CSVs; no magic numbers in systems.
- Same seed, same history: the RNG is xorshift64* in `World::rng_state`. Keep the order of RNG calls stable, and update tests when it changes.
- Historical names: use attested names where known. Leave a ruler's name blank when unknown; it shows as "King of X".
- Dates in the code use negative years for BCE.
- Game data is read through Godot (`FileAccess`), never from disk paths: exported games keep `res://` inside the .pck. Data CSVs and `provinces.png` use the "keep" importer so they ship as raw files and the ID colours stay exact.
- Parse numbers with `core/src/parse.h` (`std::from_chars`), never `std::stof` or stream `>>`: those follow the process locale, and inside Godot stream parsing crashed the game (godot-cpp links libstdc++ statically).
