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
- **Studio freedom (December 2026):** Dante gave the studio full liberty to build the game as it sees fit: design and balance calls are ours. Anything public (devlogs, store pages, title checks) still waits for him.

## Layout

```
core/       engine-independent C++17 simulation (CMake). Never include Godot headers here.
  include/sharrum/  world.h (data-oriented state), sim.h (Tuning + Sim), map_index.h
  src/              sim.cpp (all monthly systems), loader.cpp (CSV), map_index.cpp, world.cpp
  tests/            test_core.cpp (99 checks: era runs and balance bands, rulers, succession, AI policy, austerity, events, collapse, culture, diplomacy, decrees); fixtures/provinces.rle
  bench/            bench_year.cpp (budget: 1 game year < 60 s; currently ~0.7 ms at 2,500 provinces)
extension/  GDExtension wrapper (godot-cpp 4.5 via CMake FetchContent): the SharrumSim class
game/       Godot 4.5 project: scripts/main.gd, shaders/province_map.gdshader, tests/smoke_test.gd
  data/     realms.csv, provinces.csv, adjacency.csv, trade_links.csv, rulers.csv, events.csv, event_choices.csv, cultures.csv, province_cultures.csv,
            memories.csv, relations.csv, letters.csv, decrees.csv,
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
# build-export/web is a static site (no threads, so no special headers); serve it from any web host.
```

## Status, December 2026

- **Core:** builds; all 99 checks pass. Monthly order: succession (first month of each year), the king's points, AI policy, climate (drifting drought cells plus the Late Bronze Age dry period, harvests down as much as 25% from about 1250 to 950 BCE), harvest (land capacity with diminishing returns, palace tax, spoilage), palace (rations, austerity, then famine relief within a monthly budget and a reserve), trade (tin from Mitanni, copper from Cyprus, diffusing along links that raids damage; tin is at most 5% of a route's cargo, and metal beyond a year's working is traded away, so a cut-off realm runs short within a year or two), bronze, people (hunger, flight toward kin, famine, growth, resettlement of abandoned land, minority tension), culture (assimilation, language shifts), Strain (0 to 100: food, bronze, rations and austerity, trade, unrest, decline, shock), events, AI decrees, then diplomacy (memories fade yearly; hungry AI kings write for grain each quarter; once a year copper greeting gifts, which a proud king counts against the giver's stock, and treaties of brotherhood offered, sworn or broken by opinion; treaty routes recover twice as fast; heirs keep part of their father's grudges, per memories.csv).
- **Rulers and AI policy (ported from the JS play-test):** rulers load from `rulers.csv`; yearly succession (death risk rises after 35; heirs get two random traits and a name from the pool, with numerals); each non-player realm steers tax, rations and relief toward trait-driven targets (all numbers in `Tuning`). `Sim::set_player` marks a realm the AI leaves alone. Chronicle lines go to `World::events`.
- **Events (December 2026):** data-driven, in `game/data/events.csv` and `event_choices.csv`, so the Event Writer and modders add events without code. Each event has a realm filter, conditions on realm values (`food_raw>0.15 & year>=-1250`), a monthly chance, a cooldown or once-only flag, effects on firing, and 2-3 choices with effects, AI weights by trait and by the realm's state (`granary_months<12?-0.9`: a king with an empty granary doesn't buy raiders off with grain), and a chronicle line. AI realms decide at once (a weighted roll); the player's realm gets a popup and the clock stops; unanswered events are decided as the AI would after 6 months. 11 of the first 20 are in (those that fit the slice), plus two collapse events: Raiders Land (a coastal realm short of bronze can't defend itself) and The Palace Falls (Strain over 70, once per realm). New realm values: `shock` (lasting blows from raids and disasters, fades 1% a month, up to 35 Strain), lean years, iron working (`bronze_need`). About 60 raids from the sea hit the coastal realms from 1210 to 1150 BCE on a typical seed.
- **Balance pass 3 (December 2026), the Sea Peoples:** Dante gave the studio free rein, so the targets are ours: raids can break palaces, but good rule usually saves them. Changes: small metal stocks and tin-limited routes (above); trade links recover 1% a month (a wrecked route takes about 8 years); bronze shortage adds unrest; decline counts from a realm's height, not from 1350; heavier Strain weights (food 40, bronze 20, ration 15, trade 15, unrest 25, decline 30, shock 35: a realm needs most of them at once to reach 70); and three random streams (climate and succession, migration, events), so the same seed gives the same weather and kings whatever the rulers choose, and policy comparisons are fair.
- **Culture and language (December 2026):** 11 cultures in `cultures.csv` (Mycenaean Greek, Luwian, Hittite, Palaic, Hurrian, Eteocypriot, Kaskan, Thracian, Balkan hill peoples, Hayasan, Sea Peoples), grouped in language families. Each province has a majority culture (its realm's, unless `province_cultures.csv` says otherwise: Hatti's Lower Land and Kizzuwatna are Luwian) and one unassimilated minority. Refugees prefer neighbours of their own language (related 0.6, unrelated 0.25), and arrivals of another language join the minority. Minorities add unrest, much more in hungry years; they assimilate at 1% a month within a family and 0.3% across families; a minority over half the people becomes the majority (the chronicle notes the language shift). Granting land to the Sea Peoples settles them on the coast as a minority (`newcomers:sea_peoples+0.04`). In a typical era, minorities of up to 10-25% appear in 30-40 provinces during the collapse and fade by 950 BCE; language shifts are rare. Map mode "Culture".
- **Diplomacy and ruler memory (December 2026):** opinion of one king for another = `relations.csv` base + memories + treaty (+20) + shared or related language (+10/+5) + the holder's traits. Memories (`memories.csv`: gift, insult, grain_aid, aid_refused, pact_refused, oath_broken) fade at their own yearly rate, and an heir keeps a share of each. Greeting gifts are copper, shown in talents (Amarna-style: "to his brother"); a proud king insulted by less than 7% of the giver's copper. Hungry AI realms write an `aid_request` letter (an event with `letter=1` and `{other}`) to the likeliest giver; AI realms offer treaties to friends (`pact_offer` letter for a player). Chronicle lines are in `letters.csv`. Player panel: "Write to" a realm, send copper or grain, offer or break brotherhood. Typical era: ~250 gifts, ~20 famine shipments, 2-4 treaties; AI palaces still fall on 2 of 5 seeds.
- **The king's points (December 2026):** inspired by EU4's monarch points, in Bronze Age terms. Three pools: tablets (the palace scribes), messengers (letters and envoys) and chariots. Each fills monthly by `points_base` (1) + the king's skill in it (0-5), up to 300. Skills: `rulers.csv` column 6 for attested kings (Suppiluliuma I 4;4;5, Tushratta 2;4;1), else hashed from name and traits (builder/cautious favour tablets, generous/pious messengers, ambitious/paranoid chariots); heirs are hashed too, so the climate RNG stream is untouched. Spent on decrees (`decrees.csv`: release of debts, rebuild what was burned, settle the newcomers, send an envoy, guard the coast, clear the roads) and on diplomacy (gift and grain 15 messengers, treaty 60), by AI and player alike. AI: one decree a month at most, the one with the highest weight if it reaches 1, no RNG. A guarded coast turns Raiders Land into Raiders Driven Off (far less harm); guarding needs bronze. Dropped "renew the merchants' agreements": even +8 to routes kept bronze above the raid threshold and cancelled the collapse. With decrees, AI palaces fall on 5 of 20 seeds (8 without); the test counts falls over 20 seeds, since 5 seeds was too few for a rare event.
- **Web build:** works in Chromium on desktop and phone sizes: the interface scales with the screen, narrow screens get bottom tabs (Province, Your realm, Chronicle), and you drag to pan and pinch to zoom. Release exports for Linux and Web run.
- **Extension and Godot project:** compiled and run on Linux with godot-cpp 4.5 and Godot 4.5: the headless smoke test passes, and the main scene renders under a virtual display (OpenGL). Not yet built on Windows. GDScript API: `set_player_realm`, `set_realm_policy`, `take_events`, and `get_realm_info` with ruler, traits, tax, ration, relief and austerity. `main.gd` has a "Play as" picker, tax, ration and relief sliders, and a chronicle panel.
- **Balance pass 2 (December 2026):** two fixes to runaway famine. Farmers on underused land yield more (`best_land_bonus`, fewer farmers work the best fields), so a province under the dry period can find a smaller size it can feed instead of starving to nothing. Displaced people (refugees, palace staff who left) now take up farming wherever land is free, not only where nobody is hungry. Before, they ate the village grain without farming, which wiped out the small palace realms (Seha, Wilusa, Alashiya) on every run.
- **Outcomes (five seeds, measured against 1250 BCE):** with AI the realms keep 54-79% of their people at the low point (do-nothing, where events are still decided by trait rolls: 31-61%); the AI wins on every seed. Realms differ: the worst falls to 23-32%, the best keeps 71-92%. With AI a palace falls on 2 of 5 seeds (one each); doing nothing loses 1-4 a seed, mostly the raided west (Ahhiyawa, Wilusa, Arzawa), sometimes Hatti. Some realm runs short of bronze on every seed; none does before 1250. All recover by 900. The tests pin these bands.
- **Strain peaks at 58-80 with AI** (do-nothing: 65-82). A fallen palace has no lasting effect beyond its event (staff, granary, trade links); realms don't split or change hands yet. Palace staff fall from 13,200 to a few hundred and never rebuild; rebuilding belongs to the Iron Age act.

## The JS play-test (frozen)

`tools/playtest/index.html` is a phone play-test that copied the core into JavaScript. Dante decided to **stop maintaining the JS copy**; the C++ core is the single source of truth. Its rulers, succession, AI policy and austerity are now ported. The live page is https://claude.ai/artifact/K7iceJixSwSytFLAzQDffb.

## Next steps, in order

1. Build the extension on Windows and play it (Dante).
2. Dante plays the web build on his phone and reports what feels wrong.
3. Then the kickoff packet's roadmap: armies and sieges on the daily tick. The 9 remaining events need realms beyond the slice or sieges.

## Conventions

- All tunable numbers live in `Tuning` (sim.h) or the CSVs; no magic numbers in systems.
- Same seed, same history: the RNG is xorshift64* with three streams in `World` (`rng_state` for climate and succession, `rng_people` for migration, `rng_events` for events). Keep the order of RNG calls in each stream stable, put new random systems on a stream whose call count doesn't depend on players' choices, and update tests when the order changes.
- Historical names: use attested names where known. Leave a ruler's name blank when unknown; it shows as "King of X".
- Dates in the code use negative years for BCE.
- Game data is read through Godot (`FileAccess`), never from disk paths: exported games keep `res://` inside the .pck. Data CSVs and `provinces.png` use the "keep" importer so they ship as raw files and the ID colours stay exact.
- Events: add them in the two CSVs, not in code. A new condition value or effect target needs an entry in `EvVar`/`EvTarget` (world.h), its name list, and a case in `Sim::event_var` or `Sim::apply`. Text must be grounded in something attested; `{ruler}` and `{realm}` are filled in.
- Parse numbers with `core/src/parse.h` (`std::from_chars`), never `std::stof` or stream `>>`: those follow the process locale, and inside Godot stream parsing crashed the game (godot-cpp links libstdc++ statically).
