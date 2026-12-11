# Sharrum — simulation core (milestone 0)

The engine-independent C++17 simulation core for **Sharrum**, a grand strategy game set from about 1350 to 900 BCE. Godot will wrap this library as a GDExtension later; the core never includes Godot code, so it can be tested on its own.

## What works

- **World state** in a data-oriented layout: each province and realm field is a flat array, built for 2,000+ provinces.
- **Calendar:** daily ticks, with monthly systems running on the first day of each month. It starts in 1350 BCE.
- **Monthly systems**, in order:
  1. Climate: drifting drought cells lower harvests.
  2. Grain: farmers produce, the palace taxes, and the population eats.
  3. Palace economy: the granary feeds palace staff; shortfalls drive specialists away.
  4. Trade: tin enters on the eastern road, copper comes from mines, and both spread along trade links that raids can damage.
  5. Bronze: smiths alloy tin and copper (about 1:9) for artisans.
  6. Unrest and migration: hunger raises unrest, and hungry farmers flee to neighboring provinces.
  7. Strain: one 0–100 collapse meter per realm, combining all of the above.
- **Determinism:** the same seed always produces the same history, which makes bugs reproducible.
- **Moddable data:** realms, provinces, adjacency and trade links load from plain CSV files in `data/`.

## Sample data

`data/` holds the first-slice region around 1350 BCE: Ahhiyawa, Wilusa, Arzawa, Hatti, Alashiya and Mitanni, in 24 provinces. All numbers are placeholders until the balancing spreadsheet exists.

## Build and run

You need CMake 3.16 or newer and a C++17 compiler (on Windows, Visual Studio 2022 with "Desktop development with C++").

```
cmake -S . -B build -DCMAKE_BUILD_TYPE=Release
cmake --build build --config Release
build/sharrum_tests data          # Windows: build\Release\sharrum_tests.exe data
build/sharrum_bench 2500 60 10    # provinces, realms, years
```

## Current results

- All 14 tests pass: loading, calm years stay stable, a drought raises Hatti's Strain and displaces people, cutting the tin road causes a bronze shortage, and runs are deterministic.
- Benchmark: 2,500 provinces and 60 realms run about 0.3 ms per game year, far under the 60-second budget. This number will grow once armies, AI and pathfinding are added; those are the real performance tests.

## Next milestones

1. A Godot GDExtension wrapper, plus a province-ID map loader.
2. Rulers and traits (Personality Engine data), and diplomacy state.
3. Armies, movement and sieges on the daily tick.
4. Events fired from simulation conditions (Event Writer's first 20).
