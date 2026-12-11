# Progress

**Current phase:** Phase 3 — Population & core economy (next)

## Completed
### Phase 0 — Foundations (2026-12-11)
- Solution: `Meridian.sln` with `src/Meridian.Sim` (pure C#, no Godot), `src/Meridian.Sim.Tests` (xUnit), `src/Meridian.Headless`; Godot 4.4.1 .NET client in `client/`.
- Sim core: `GameDate` (exact Gregorian calendar), `Clock` (daily tick, monthly/yearly pulses, hourly sub-step API), seeded `Rng` (xoshiro256**), `EventBus`, `ICommand` pipeline with stable type names, `IdAllocator` for stable entity IDs, `ISimSystem`/`IHourlySystem`, `Simulation` facade, and a read-only `ISimView` for the client.
- Content: `ContentLoader` validates every `content/*.json` against `content/schemas/*.schema.json` and reports all errors with location. `content/defines.json` holds the time, perf-budget and client settings.
- Save/load: versioned gzip JSON with a state-hash integrity check and a migration hook. `StateHash()` is used everywhere.
- Headless runner: `--seed --until --report --bench [--years N --enforce] --snapshot-every --snapshot-dir --load --content`.
- Scripts: `scripts/test.sh`, `scripts/observe.sh [UNTIL]`, `scripts/bench.sh [YEARS] [--enforce]`, `scripts/client.sh [PNG]` (set `GODOT=` to the Godot .NET binary).

**Definition of done, verified:**
- `dotnet test`: 48/48 pass (calendar over 1999–2200 against `DateOnly`, leap years incl. 2000/2100, 73,414 days / 2,412 monthly / 201 yearly pulses, RNG determinism and state round-trip, determinism with a command script on seeds 1–5 at 1 and 10 years, save → load → same hash and same future, corrupt/newer saves rejected, content validation rejects bad JSON, wrong types, out-of-range values, unknown keys, missing keys/files/schemas, and end-before-start).
- Observer to 2050 on seeds 1–5: no exceptions. A full 1999→2200 run takes 0.16 s, and resuming from the 2149 snapshot gives the identical final hash.
- Benchmark (empty world): 0.0005 ms per daily tick. The budget is enforced from Phase 3.
- Client: builds, launches under xvfb (Mesa llvmpipe), and shows the date advancing with pause/speed controls (screenshot via `scripts/client.sh`).

### Phase 1 — The world map (2026-12-11)
- `tools/MapBuilder` (Python) builds the map from Natural Earth: **4,012 land provinces** (from 4,593 admin-1 units, merged and split), **301 sea zones**, **12 chokepoints**, **494 areas**, **64 regions**, **6 continents**, **194 nations** with 1999 borders.
- Each province has: name, 1999 owner/controller/cores, terrain (9 types), climate (6), elevation band (3), coastal flag and sea neighbours, land neighbours, straits, size and centroid.
- `tools/ContentForge` (C#) gives every nation a generated fictional name and adjective, a political colour and a procedural flag. `realRef` is internal only.
- Sim: `MapData` (static, cross-checked on load: ID ranges, symmetric adjacency, area membership, capitals) and world state (`NationState`, `ProvinceState`), exposed read-only through `ISimView`.
- Client: renders the map from `content/map_geometry.bin.gz`. It has pan (drag/WASD/arrows), zoom to the cursor, hover and click, political and terrain map modes (buttons and Q/E), a read-only province panel with the owner's flag, and country labels.
- `scripts/build_map.sh` rebuilds the map content (about 2 minutes; downloads about 70 MB once).

**Definition of done, verified:**
- `dotnet test`: 82/82 pass. New tests cover: province count 3,500–4,500; every province has an owner that exists and every country owns land; land, strait and sea adjacency are symmetric; no orphan provinces; every country has an urban capital it owns; no country name is real or a trivial misspelling; no province, area, region, sea zone, continent or chokepoint name equals a real country name; flags are unique; neighbouring countries have different colours; sea zones (250–350) are all connected except the Caspian; the GDD chokepoints are flagged with controlling provinces; areas, regions and continents nest; every terrain, climate and elevation appears; 1999 borders (Serbia and Montenegro, Sudan, Somalia, Ukraine with Crimea, Morocco, Cyprus, Hong Kong, Macau, East Timor); save/load still round-trips with the world state.
- Observer to 2050 on seeds 1–5: no exceptions. The benchmark is still trivial (no systems use the map yet).
- Client: screenshots of the world (political and terrain) and of Europe with a selected province, under xvfb.

**Notes:**
- Under xvfb with software rendering (Mesa llvmpipe) the client draws the whole world at about 7 FPS: about 330k map triangles plus about 211k border segments. That says little about a real GPU; the ≥60 FPS budget must be checked on the owner's machine (checklist below). If it is too slow, cache the borders in a mesh and add level-of-detail.

### Phase 2 — Time & UI shell (2026-12-11)
- `SimRunner` runs the simulation on its own thread. The client reads immutable `WorldSnapshot`s and sends commands and requests (pause, speed 1–5, save, advance).
- `SnapshotBuilder` and `IPresentationSource` let systems add top bar items, alerts and outliner sections. Every top bar number has a tooltip breakdown.
- Player nation: `core.set_player_nation`, with "Play as" in the province panel; the game starts as observer.
- Client UI shell:
  - Top bar: flag, nation, values with breakdown tooltips, alert icons (left click to go there, right click to dismiss), ledger button, date with long-date tooltip, and −/pause/+ with speed pips.
  - Outliner skeleton.
  - Nations ledger (sortable; L).
  - Map mode switcher: political, terrain, climate, elevation, regions, continents (Q E R T G C).
  - Shared tooltip system, including map hover.
- Client command line adds `--nation`, `--speed`, `--advance`, `--ledger` and `--tooltip KEY` for screenshots.

**Definition of done, verified:**
- `dotnet test`: 95/95 pass, four times in a row. New tests:
  - the runner starts paused; pausing halts the sim (no ticks and no date change for 400 ms);
  - speed 5 runs ≥80% of 120 days/s, with tick and snapshot times within budget, in an empty world;
  - speeds are ordered and clamped;
  - commands apply while paused without advancing time;
  - runner and direct simulation give identical hashes;
  - unchanged snapshot data is shared, and ownership changes bump `MapVersion` and the nation counts;
  - top bar breakdowns add up;
  - observer and refused-order alerts appear;
  - the ledger covers every living nation;
  - save from the runner round-trips;
  - dispose stops the thread.
- Observer to 2050 on seeds 1–5: no exceptions.
- Bench (`--enforce`): every budget is OK. Snapshot build is 0.03 ms (budget 2 ms). Speed 5 in real time is 3.0 s per game year (budget 60 s).
- Client: screenshots under xvfb in `docs/screenshots/phase2_*.png`:
  - top bar with a land-by-terrain breakdown tooltip and the province panel with "Stop playing";
  - the observer view with the nations ledger, an alert icon and the regions map mode;
  - the climate map mode with a provinces tooltip.

## In progress
_(none)_

## Blocked
_(none)_

## Environment notes
- The cloud dev container has no .NET or Godot preinstalled: `apt-get install dotnet-sdk-8.0`, and Godot from `github.com/godotengine/godot/releases/download/4.4.1-stable/Godot_v4.4.1-stable_mono_linux_x86_64.zip`.

## Playtest checklist for the owner
### Phase 0
1. Open `client/` in Godot 4.4 .NET and press Play. The date should read 1999-01-01 and be paused.
2. Press Space, then 1–5. The date should advance faster at each speed, and Space should pause it again.
3. Run `scripts/observe.sh` and open `reports/latest.json`. Check that the report shape is useful to you (it will grow with each phase).
4. Edit `content/defines.json` with a typo (e.g. rename `hours_per_day`) and run the headless runner. Is the error message clear enough?

### Phase 1
1. **Does the map look right?** Zoom into Europe, the Middle East and East Asia. Are province sizes sensible (EU4-like detail in dense areas, big provinces in Siberia, the Sahara and the outback)? Tuning knobs: `tools/MapBuilder/config.json` → `provinces.pop_weight_km2_per_person`, `density_floor`, `target_count`.
2. **Are borders readable?** Country borders (thick), province borders (thin, zoomed in) and coastlines. Does the political palette tell neighbours apart?
3. **Is zoom/pan smooth on your machine (≥60 FPS)?** In the cloud container it could only be measured with software rendering.
4. **Naming taste:** skim the country names (`content/countries.json`, or labels on the map). Rerun `dotnet run --project tools/ContentForge -- content --reroll` for a fresh set, or edit names directly (the tests will reject anything too close to a real name).
5. Click a few provinces and check that terrain, climate and coastal sea names feel right (e.g. Alps → mountains, Sahara → desert, Amazon → jungle).

### Phase 2
1. **Speed feel:** press Space, then try 1–5 and +/−. Is speed 1 slow enough for a war and speed 5 fast enough for peacetime? (Change `runner.speed_days_per_second`.) The date should stop dead on pause.
2. **Play as:** click a province, press "Play as …". The top bar should switch to that nation's flag, name and figures, and the green "+" observer alert should disappear.
3. **Tooltips:** hover each top bar value. Each should explain itself (provinces by continent, land by terrain). Is the hover delay (`client.tooltip_delay_s` = 0.35 s) right? Hover the map: no tooltip should show through the panels.
4. **Alerts:** left click the observer alert; right click to dismiss it. Is that the interaction you want?
5. **Ledger (L):** sort by each column, and double-click a nation to jump to its capital.
6. **Map modes:** cycle Q E R T G C. Are the region and continent groupings useful to see?
7. **Responsiveness:** with the sim at speed 5, panning and zooming should stay smooth (the sim is on its own thread now).
