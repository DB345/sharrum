# Decisions archive (Phases 0–12)

Claude's per-phase decisions, moved out of DECISIONS.md on 2026-12-13. They still stand: do not relitigate them. Search here (`grep -n -i <system or topic>`) before changing a system that an earlier phase built.

Record every design or technical choice here: date, decision, reason. Do not relitigate entries without the owner's approval.

## Owner decisions (2026-12-11)
- **Setting:** real-world map, real countries under **fictional names**; no real leaders, companies or flags.
- **Dates:** 1 Jan 1999 → 1 Jan 2200.
- **Mode:** sandbox; single-player only; tutorial later.
- **Conquest:** EU4-style simplicity; it must be fun.
- **Navy:** EU4-style. **Air:** HOI-style air superiority. **Drones:** attach to armies OR contest air superiority; very vulnerable alone.
- **Map:** provinces and regions.
- **Time:** real-time with pause, **daily ticks** (owner confirmed). Combat, air and naval engagements resolve in hourly sub-steps behind the scenes. This is final; do not revisit.
- **Nukes:** deterrence only. Deterrence can be weakened by projects (missile defense), espionage, collapse, treaties and upkeep, and every gap is temporary.
- **Corporations:** several competing corporations per sector, competing for countries and resources, influencing elections and demand.
- **AI goal:** every nation pursues maximum power through opportunistic expansion and domestic improvement.
- **Engine:** Godot 4 (.NET), C#, with the simulation as a standalone library.
- **Scope:** full-scale game, built layer by layer.

- **Real country names (2026-12-12):** countries use their real 1999 names and adjectives (e.g. Germany, Yugoslavia, Swaziland, East Timor), set in `content/countries.json`. Every other name stays fictional: provinces, areas, regions, sea zones, chokepoints, blocs, the Council, leaders, parties and nations born after 1999 (generated names still may not equal or resemble a real country name; the new 1999 names were added to `forbiddenNames`). Flags stay procedural. `ContentForge --reroll` now keeps names and rerolls only colours and flags.

## Phase 0 — Foundations (2026-12-11, Claude)
- **Godot 4.4.1 (.NET), .NET 8 SDK.** Godot 4.4.1 is the newest stable .NET build that targets net8.0 cleanly; the client csproj uses `Godot.NET.Sdk/4.4.1` and references `Meridian.Sim` directly.
- **Client is not in `Meridian.sln`.** `dotnet test` stays fast and needs no Godot; the client is built by `scripts/client.sh`.
- **Renderer: GL Compatibility.** It runs under xvfb with Mesa llvmpipe for headless screenshots, and flat-color placeholder art doesn't need Forward+.
- **Tick order:** (1) apply queued commands in sequence order, (2) hourly sub-steps (24) only if an hourly system has active work, (3) daily systems, (4) advance the date; on entering the 1st of a month run monthly systems, then on 1 January run yearly systems. 1999-01-01 itself fires no pulse; the campaign has exactly 2,412 monthly and 201 yearly pulses.
- **RNG:** xoshiro256** seeded by SplitMix64, with unbiased bounded ints (Lemire). One stream lives in `GameState`; `Rng.Derive(salt)` gives per-entity child streams without advancing the parent.
- **State hash:** SHA-256 (first 128 bits) of the canonical camelCase JSON of `GameState`. Every collection in state is sorted (`SortedDictionary`, lists in ID or sequence order).
- **Save format:** gzip-compressed JSON envelope `{format, version, contentHash, stateHash, state}`. Loading checks the stored hash (detects corruption), rejects newer versions, and upgrades older versions through per-version migrations. A content-hash mismatch is allowed (so content can be tuned mid-campaign) and is recorded.
- **Commands:** `ICommand { Validate, Apply }` with a stable `[CommandType("ns.name")]` used as the JSON `$type`. Commands are discovered by reflection. A rejected command raises `CommandRejectedEvent` and changes nothing else. Pending commands are part of saved state.
- **Event bus:** queued FIFO, flushed after each tick stage, and never saved (the queue is always empty between ticks). Handlers are wired by systems in `Initialize`.
- **Systems are stateless.** All state lives in `GameState`, so a loaded game is identical to one that never stopped (verified by test, and by the 2149 snapshot → 2200 headless run matching the uninterrupted hash).
- **Content validation:** each `content/X.json` must have `content/schemas/X.schema.json` (JSON Schema 2020-12, via JsonSchema.Net). All errors are reported together with file, JSON pointer or line/column, and keyword. Schemas use `additionalProperties: false` so typos in defines are caught. Semantic checks (e.g. end date after start date) run after the schema checks.
- **Defines:** nested JSON flattened to dotted keys (`time.hours_per_day`). Keys starting with `$` are comments. A missing key throws an error that lists the section's known keys. The performance budgets and client speeds also live in defines.
- **Client speeds:** 1/3/8/20/120 days per second, capped at 8 ticks per frame (speed 5 ≈ 3 s per year when the sim is fast enough; the GDD needs ≤ 60 s). *(Superseded in Phase 2: the speeds moved to `runner.*` and the sim runs on its own thread.)*
- **Placeholder `HeartbeatSystem`** (a monthly RNG random walk in `heartbeat.*` variables) exists only so the determinism and save tests exercise the RNG and every pulse. Remove it, together with its defines, once Phase 3 systems use the RNG.
- **Generic `core.set_variable` / `core.add_variable` commands** stay as debug/test commands.

## Phase 1 — The world map (2026-12-11, Claude)
- **Map builder in Python** (`tools/MapBuilder/build_map.py`, shapely 2.1+ and numpy). Shapely's coverage simplification and constrained triangulation keep shared borders exact and made the pipeline far simpler than the C# options. It runs only when the map is rebuilt; the game reads the generated files. The builder's settings are in `tools/MapBuilder/config.json`; they are build-time, not game, tunables.
- **Sources (Natural Earth, public domain):** 10m admin-1 (provinces), 10m admin-0 (sovereignty, continent, subregion), 10m populated places (population weights, capitals, split names), 10m geography regions (mountains, deserts, tundra, wetlands, plateaus), 10m marine polygons (sea names) and 50m land (sea raster). Downloads are cached in `tools/MapBuilder/cache/` (git-ignored).
- **Province count:** each admin-1 unit gets a weight = area × emptiness factor + population × 0.006 km²/person. The emptiness factor is the lower of a desert/tundra/latitude discount and a population-density discount (floor 0.25 at ≤25 people/km²), so Siberia, the Sahara and the outback get fewer, larger provinces. Units below 40% of the target weight merge with same-owner neighbours (or nearby same-owner islands, ≤0.35°), preferring the same admin-1 "region". Units above it split into round(weight/target) parts using Voronoi cells of k-means centres. The target is found by binary search for ~4,000 provinces (result: 4,012).
- **Split provinces are named after the largest city inside them**, falling back to "<Direction> <Parent>". Names must be unique within a country. Any name equal to a real country's name gets a suffix (e.g. the Belgian province "Luxembourg" becomes "Luxembourg Province", and "Micronesia" becomes "Micronesia Islands").
- **1999 borders:** Kosovo and Montenegro go to Serbia ("Serbia and Montenegro"), South Sudan to Sudan, Somaliland to Somalia, Northern Cyprus to Cyprus, Western Sahara to Morocco, Crimea/Sevastopol to Ukraine, Hong Kong to China, Macau to Portugal, Baikonur to Kazakhstan, Guantanamo to Cuba and Siachen to India. Dependencies go to their sovereign (Greenland → Denmark, Puerto Rico → USA, etc.). **Palestine** and **Taiwan** are separate nations. **East Timor** is a separate nation with status `transitional`. Antarctica and the Spratlys have no provinces; Antarctica is drawn as wasteland.
- **Adjacency:** provinces within 0.002° touch. **Straits** link non-touching coastal provinces within 0.2° (≤3 per province) whose shortest connecting line is mostly over water (158 straits), for land movement across narrow water.
- **Sea zones:** a 0.25° ocean raster is split into ~300 zones by spaced seeds (≈450 km near coasts to ≈1,700 km in open ocean, tuned by binary search; result: 301) and a geodesic Dijkstra fill, so every zone is connected. Chokepoint links (Gibraltar, Bab-el-Mandeb, Suez, Panama, the Bosporus/Marmara/Dardanelles, Danish straits, Dover, Kerch) are carved into the raster as water, so the seas join correctly. Chokepoint zones get forced seeds. Zone names come from the smallest Natural Earth marine polygon containing the seed, with Roman numerals for repeats. The Caspian is the only landlocked sea.
- **Terrain rules:** urban = capitals, plus provinces ≤40,000 km² containing a city of ≥3M. Then: ≥45% mountain ranges → mountains; ≥40% desert → desert; tundra polygons or ≥66° → tundra; ≥30% wetlands/deltas → marsh; partial mountains, plateaus or foothills → hills. Otherwise latitude bands choose jungle, forest or plains, with a deterministic per-province hash for variety. Elevation band: highland (mountains), upland (hills, plateaus), lowland. Climate by latitude (tropical < 23.5° < subtropical < 35° < temperate < 55° < boreal), with arid and polar overrides.
- **Areas** (5–15 provinces) are grown per country over the land + strait graph; islands are linked to their nearest same-owner province. Countries with ≤15 provinces form one area. **Regions** group areas by UN subregion; large subregions are split by k-means into ~9-area regions named "<Subregion>: <Direction>". Russia east of 60°E counts as "Northern Asia". There are 6 **continents** (Antarctica-adjacent islands go to Oceania).
- **Static vs dynamic:** province/sea/area data is static content (`MapData`). Owner, controller and cores live in `GameState.Provinces`. Nation name, colour and flag live in `GameState.Nations` (so nations created mid-game work the same way).
- **Fictional names** come from C# `NameGenerator` (syllables per culture, chosen by UN subregion, in `content/naming.json`). Names are rejected if they equal, contain or are contained in a real country or territory name (including native-language and historical names), or if they are within edit distance 1–2 of one. `tools/ContentForge` fills names, adjectives, colours and flags into `countries.json` and keeps existing values, so names are stable across map rebuilds (`--reroll` regenerates them).
- **Political colours:** greedy assignment that maximises colour distance from neighbours and second-ring neighbours, avoiding sea-like blues.
- **Procedural flags:** 12 patterns, 14 muted palette colours and 10 emblems. Stripe-only patterns always get an emblem, so plain tricolours and bicolours (the most common real flags) never occur. Each flag combination is unique.
- **Render geometry** (`content/map_geometry.bin.gz`): Miller projection (84°N to 62°S, width 4096 units), pre-triangulated provinces and sea zones, border polylines tagged with both province IDs (0 = coast), and Antarctica. The client classifies borders as province, country or coast from current ownership.
- **Client map:** one mesh for land (vertex colours per map mode), one for sea and one for wasteland. Borders use `DrawMultiline` with pixel-constant width; province borders show only when zoomed in (≥1.2). Country labels show when zoomed out. Picking uses a grid plus point-in-triangle tests. Map colours, widths and zoom limits are in `defines.json` under `client.map` and `client.terrain_colors`.

## Phase 2 — Time & UI shell (2026-12-11, Claude)
- **Sim thread:** `Runtime/SimRunner` owns the `Simulation` and runs it on a background thread. The client never touches live state. It reads `runner.Snapshot`, an immutable `WorldSnapshot` published with `Volatile.Write` after each tick, and talks to the sim through thread-safe requests (`Enqueue(command)`, `Paused`, `Speed`, `SaveAsync`, `AdvanceAsync`, `QueryAsync`). Requests run on the sim thread between ticks. The static `MapData` is immutable and shared.
- **Pacing:** speeds 1–5 = `runner.speed_days_per_second` (1/3/8/20/120 days/s; speed 5 ≈ 3 s per game year, against the GDD limit of 60 s, `perf.speed5_year_seconds`). The runner accumulates "days owed" from a stopwatch, steps when ≥1 is owed, and otherwise sleeps on a wake event. It catches up at most `runner.max_catchup_days`, so a stall drops time instead of fast-forwarding. Timing decides only how fast days pass, never what happens in them, so a given command stream gives the same hash (tested against a direct `Simulation`).
- **Commands while paused apply at once.** `Simulation.ApplyPendingCommands()` is the same first stage that `Step()` runs, so applying early changes nothing for replays.
- **Player nation** is state (`GameState.PlayerNation`, 0 = observer), set by the `core.set_player_nation` command. AI systems will skip it. The client starts as observer; "Play as" in the province panel (or `--nation N`) picks a nation.
- **Snapshots:** `Presentation/SnapshotBuilder` copies owner and controller arrays, nations, the ledger, top bar items, alerts and outliner sections. Unchanged parts are shared with the previous snapshot (same `ImmutableArray`). `MapVersion` increments when any owner or controller changes, so the client redraws the map only then. Snapshot cost is ~0.03 ms (budget `perf.snapshot_ms` = 2 ms, checked in the bench).
- **Extensibility:** systems implement `IPresentationSource` to add top bar items, alerts and outliner sections. They get a `PresentationContext` (sim, viewing nation, map version) so map-derived figures can be cached. Every top bar number carries a `Breakdown` (title, lines, total, format, additive flag), which the client tooltip renders. Phase 2's real items are provinces (by continent), land area (by terrain) and coastal provinces; observers also see nations by status. Treasury, Stability and Manpower are greyed placeholder slots until their systems exist (Phases 3 and 6).
- **Alerts:** stable keys, a severity (info/opportunity/warning/danger), and an optional target province or nation. Built-in alerts: "No nation chosen" (observer), "Transitional administration", and "Order refused" for any command rejected in the last `ui.rejected_command_alert_days` (taken from the event bus). The client handles dismissal (right click hides an alert for `ui.alert_dismiss_days` game days), since it is a view preference, not game state.
- **Outliner skeleton:** sections Nation (capital), Armies, Fleets, Wars and Construction. They are empty until those systems exist and are collapsible; clicking an entry jumps to its province.
- **Ledger skeleton:** one sortable row per living nation (provinces, area, coastal provinces, capital, continent). Click a header to sort and double-click a row to jump to the capital. It is rebuilt only when the ledger data changes.
- **Map modes:** political, terrain, climate, elevation, regions and continents (Q E R T G C, plus a switcher bar). Region and continent modes draw thick borders between groups instead of between countries. Colours are in `client.*_colors`; region and continent colours come from a golden-angle palette.
- **Tooltips:** one shared client panel with a hover delay (`client.tooltip_delay_s`). Breakdowns show signed, coloured lines plus a total. Map hover is tracked only when mouse motion reached the map (not UI), so tooltips never show through panels.
- **Timing tests run in a non-parallel xUnit collection**, so other tests can't starve the speed-5 measurement.

## Phase 3 — Population & core economy (2026-12-11, Claude)
- **Start data from public datasets.** World Bank 1999 population and GDP (current US$) were reachable via `raw.githubusercontent.com/datasets/{population,gdp}` (CC BY 4.0). `tools/MapBuilder/build_startdata.py` maps each Natural Earth unit to its 1999 owner (same rule as the map builder) and sums the World Bank values, so Serbia includes Montenegro and Kosovo and Sudan includes South Sudan. World totals match the World Bank within 0.1% (6.08 bn people, $32.8 tn).
  - Fallbacks:
    - the nearest World Bank year, scaled by world GDP growth (Afghanistan);
    - Natural Earth estimates scaled the same way (North Korea);
    - a config override from official statistics (Taiwan: 22.0 m people, $298.8 bn);
    - $500 per person when nothing else exists (the Vatican).
  - Natural Earth's legacy World Bank codes (ZAR, ROM, ADO, TMP) are resolved by trying each candidate code against the data.
  - Province population = national population split 55% by city population (each Natural Earth populated place goes to the nearest province of its owner) and 45% by habitable area (terrain factors), with integer rounding that preserves the national total.
- **Money is billions of 1999 US$ with no inflation.** Rates and budget sliders are shares of GDP per year. The budget runs monthly.
- **Modernization `m`** (0–1, GDP per person on a log scale from $316 to $40,000) interpolates most `[poorest, richest]` pairs in defines: birth and death rates, initial age structure and development, tax norms, efficiency, drift and AI targets. One continuous knob avoids jumps at tier boundaries.
- **Population:** three cohorts per province (0–14, 15–64, 65+), with births, deaths, maturing (1/15 a year) and retiring (1/50 a year). Births fall with modernization (curve exponent 0.5), so rich nations age and shrink slowly and poor ones grow fast. There is no migration yet: the GDD lists it under §6, but the roadmap's Phase 3 asks only for growth and aging. Result: 9.0 bn people in 2050 (UN projection ~9.7 bn).
- **Development:** three continuous tracks per province, starting at `2 + 18·m` and spread by density relative to the nation's average (×0.6–1.6, urban ×1.25).
  - Levels drift up each year (private investment): 2.8% for the poorest to 1.6% for the richest, plus a catch-up bonus and a stability factor.
  - Government investment is on top. The development slider fills a fund that auto-invest spends on the best GDP-per-cost options, possibly buying fractions of a level. Players can also buy +1 level from the treasury.
  - Cost = payback years (3) × the GDP the level adds × terrain factor × (1 + level/30). Infrastructure is costed from the gain it brings the other tracks.
- **GDP:** per worker, by sector:
  - agriculture: terrain-dependent constant;
  - resources: terrain stub until Phase 4;
  - manufacturing: industry;
  - services: human capital;
  - tech: human capital above 15, to the power 1.5.
  - Industry and services are held back when infrastructure lags them.
  - Each nation gets a **calibration factor** so its 1999 GDP equals the data exactly. Development then drives relative growth. A yearly mean-reverting productivity shock (σ 1.5%) uses the RNG, so seeds diverge.
- **Tiers** need both average development and GDP per person (Industrializing 6 / $3k, Advanced 12 / $12k, Post-industrial 18 / $30k). Automated needs AI-workforce tech (Phase 5), so it is unreachable for now.
- **Budget:**
  - Revenue = GDP × tax × efficiency. Efficiency runs from 60% (poorest) to 92% (richest), ±5% per stability point.
  - Spending = administration (fixed 3.5% of GDP) + military + development + research + social + interest.
  - "Social needed" = 50% × old-age share + base services (3–12% of GDP by modernization). Spending below that lowers stability.
  - Deficits are borrowed at the market rate for the credit rating, blended into the average interest rate, which also rolls 8% a month toward the market rate.
  - Treasury above 3 months of spending repays debt automatically.
- **Credit and default:**
  - The rating comes from debt/GDP thresholds, plus notches for poverty, instability and a recent default.
  - Default happens when interest exceeds 35% of revenue or debt exceeds 250% of GDP. It brings a 50% haircut, rating D, no borrowing for 36 months (spending beyond income and savings is cut pro rata) and −2 stability, with the rating penalty lasting 10 years.
  - "Permanently bankrupt" for the sanity check = in default at ≥8 of the last 10 yearly checks.
- **Stability (basic)** moves 6% a month toward a target. The target is the sum of:
  - base +0.5;
  - social adequacy (−1.5 to +0.5);
  - tax above the norm for its wealth (−8 per point, down to −1.5);
  - last year's growth (×20, from −1 to +0.75);
  - −2 in default;
  - forced cuts;
  - −1.5 for a transitional status.
  - The same function feeds the tooltip, so the breakdown always matches the simulation.
- **Economy AI** (monthly, before the economy pulse, every nation but the player's):
  - It moves social spending toward needs × personality, military toward its personality, and research toward the norm.
  - It raises taxes up to the norm + 6% to close deficits beyond its tolerance, then cuts development.
  - In a surplus with debt under target it raises development (to 5%), then lowers taxes.
  - In a crisis (high debt or interest) it trims military and research first.
  - Personalities (thrift, social generosity, military share) are rolled per nation from the seed.
- **Commands take the `Simulation`** (`Validate(sim)`, `Apply(sim)`) instead of `GameState`, so validation can use content limits.
  - New commands: `econ.set_budget`, `econ.set_auto_invest`, `econ.invest`.
  - Player investment pays from the treasury, then the development fund.
- **`HeartbeatSystem` removed**, together with its defines; the economy now exercises the RNG and every pulse.
- **Presentation:**
  - `EconomyPresentation` supplies the top bar items, each with a breakdown:
    - treasury (last month's budget);
    - GDP (sectors);
    - population (age groups);
    - stability (target reasons);
    - debt (ratio, interest, new-loan rate);
    - tier (next thresholds).
  - Alerts: default, looming debt crisis, deficit over 3% of GDP, junk rating, unrest, underfunded social services, idle development fund.
  - Snapshots now carry per-province economy arrays and a `PlayerEconomy` (budget lines, sliders with limits, and investment costs for every owned province). These are rebuilt only when `EconomyRevision` changes (monthly or on an economic order). The monthly snapshot costs 0.8 ms (budget 20 ms).
  - Top bar values may carry display text (money, tiers) and a hint.
- **Client:**
  - Economy (GDP per person), Development and Population (density) map modes: 4-stop gradients on log scales from `client.*`, redrawn at most every 0.5 s.
  - Budget panel (F) with sliders that send `econ.set_budget` when a drag ends.
  - Province panel shows population, GDP and development, with +1 investment buttons (costs come from the snapshot).
  - The ledger gains population, GDP, GDP per person, tier, stability and rating columns.
- **Sanity checks** live in the headless runner. Observer reports gain an `economy` block (yearly world series, per-nation start/end figures, per-run checks), and `--sanity` aggregates the reports across seeds. Thresholds are in `defines.json` → `sanity`.
- **Known tuning item:** growth compounds with no ceiling, so by about 2160 every nation is post-industrial and output is about 140× its 1999 level. The brakes are planned for later phases (climate, automation, wars, resources). Revisit drift with diminishing returns if those are not enough.

## Phase 4 — Resources & trade (2026-12-11, Claude)
- **Thirteen goods** in `content/resources.json`:
  - Extracted from deposits (9): oil, gas, coal, uranium, iron ore, bauxite, rare earths, lithium, cobalt.
  - Made from sector output (4): food (agriculture), steel and aluminum (industry, using ore, coal and gas as inputs), semiconductors (tech, using rare earths and cobalt).
  - Water is deferred to the climate phase: it is not traded in bulk and belongs with drought.
- **Units:** for every good, 1999 world output = 1,000 units, and the base price = 1999 world value / 1,000 (billions per unit). This keeps every good on the same scale for the AI, the map and the panel, and makes "units" read as per-mille of 1999 world output.
- **Deposits** (`content/deposits.json`, 699 deposits in 595 provinces) are built by `tools/MapBuilder/build_resources.py` from `resources_config.json`:
  - Inputs: approximate 1999 production shares and about-2020 reserve shares per country (USGS, BP Statistical Review and IAEA figures, rounded).
  - With [lon, lat] hints, deposits go to the nearest provinces (3 per hint, within 900 km). Otherwise provinces are picked by terrain suitability × size, with a stable hash jitter.
  - Reserves set each deposit's potential (at least 1.25× output). Countries with reserves but no 1999 output start at zero and can open mines.
  - `scripts/build_map.sh` runs it after the map build.
- **Resources leave the GDP formula.** The old terrain-based "resources" sector is replaced by deposit capacity × utilisation × base price. At setup, `TradeSetup` trims a nation's deposits if their value would exceed 70% of its 1999 GDP target (`calibration_floor`), so the start GDP still matches the World Bank exactly.
- **Market model** (monthly, `TradeModel.Clear`):
  - Demand: 1999 final demand split by user (sectors, military, households = population × income^η), times an efficiency trend, an energy-transition factor and a price factor (p/base)^−ε applied to all demand. Made goods also demand their inputs.
  - Price moves 30% a month (in log space) toward the clearing price, within [0.3, 4] × base (`trade.price_floor`/`price_ceiling`).
  - Allocation: home first, then agreement partners (gravity-weighted iterative fitting), then the open market (gravity on route cost), then a final pro-rata pass.
  - Import costs: an open-market premium (8%) plus transport per 1,000 km × bulk.
  - GDP effects: terms of trade ((production − use) × (price − base)) minus import costs, capped at −50% of output. Shortages cut the user sectors' output (capped at 50%), and a food shortage lowers stability. 25% of resource sales go to the budget as royalties.
- **Capacity responds to price:** while the price is over base +5%, mines expand toward their potential; well below base they retire (up to 6% a year). Potential grows with a discovery factor (0.8% a year, a `TechHooks` stub). There is **no depletion**: reserves are a ceiling, not a stock. Depletion would make the 200-year run hinge on reserve data we only have roughly.
- **Long-run demand adaptation:** while a good's price stays above 1.5× base, its demand shrinks month by month (substitution, recycling), faster near the ceiling. It recovers slowly once the price falls back under 1.1×. Without this, GDP growing about 100× by 2200 pinned lithium, cobalt, uranium, rare earths and semiconductors at the price ceiling from about 2060, with unmet demand thousands of times world output. With it, they settle at about 1.6× base. Phase 5 technology can replace this with explicit substitutes.
- **Energy transition is a stub** (`TechHooks.EnergyTransition`): a logistic curve centred on 2046 (width 8 years), lagged up to 12 years for poor nations. Oil, gas and coal demand fall with it; lithium, cobalt, rare earths and uranium rise. Oil demand peaks in 2031–2033 on seeds 1–5. Phase 5 replaces the curve with research.
- **Routes:** Dijkstra over provinces and sea zones, capital to capital:
  - land edges cost 3× their distance; strait crossings 1.5×;
  - entering or leaving the sea costs 1,500 km-equivalent (raised from 300, which let routes cut across the Kra Isthmus by land);
  - routes record the chokepoints they pass;
  - they are recomputed only when owners, capitals or closures change.
- **Suez fix:** the map builder had no Mediterranean–Red Sea link, so routes went around Africa. `config.json` now has `zone_links` for Suez, which join the two sea zones without carving land. `seazones.json` was patched in place (same bytes otherwise).
- **Chokepoint closure is a state hook only** (`MarketState.ClosedChokepoints`). Blockades that set it arrive with naval warfare (Phase 9). Traffic and each nation's exposure are already tracked and shown.
- **Rivals are a stub:** up to 3 per nation, the nearest (within 3,500 km) of similar GDP (within 4×). Diplomacy (Phase 6) will replace this with opinion.
- **Trade AI** (every 3 months, staggered by nation, not the player):
  - cancels agreements with rivals;
  - finds its most pressing need (shortage, open-market import share, or a strategic good mostly from rivals);
  - signs with the best accepting non-rival supplier, replacing its weakest agreement when its slots (5–14 by modernization) are full;
  - opens mines when short and the treasury allows.
  - Acceptance is a scored breakdown (trade value, rivalry, slots), shown to the player as a tooltip.
  - **The AI never proposes to the player** (there is no diplomacy inbox yet). It also never picks the player as a partner (a bug found in the screenshots: AI nations were signing with the player unasked).
- **Save format** stays at version 1: the new state is plain arrays and lists that serialize with the rest, and nothing has been released.
- **Client:**
  - Resources map mode (O; press again to step through goods): colour = the largest worked deposit, brightness = capacity on a log scale, grey = unworked.
  - Trade panel (X or the top bar button): world market, our goods (with an Expand button), agreements (propose/cancel, candidates with acceptance tooltips) and chokepoints.
  - While the panel is open, the map draws routes to the top partners (red for rivals).
  - The province panel lists deposits.
  - Oil's colour changed from near-black to amber so it shows on the dark map.

## Phase 5 — Technology (2026-12-12, Claude)
- **Content:** 95 techs in `content/technologies.json` (6 branches, 4 eras, anchor years 1965–2195), 4 world projects in `content/world_projects.json`, both with schemas. Effects are typed keys: `output.<sector>`, `research`, `extraction`, `transition`, `efficiency.<good>`, `mortality`, `stability`, `tax_efficiency`, `military.<kind>`, `unlock.automation`, `unlock.project.<id>`. The catalog rejects unknown effects, prerequisites anchored after the tech, and project unlocks that don't match.
- **Research points** per year = `rp_scale` × (research spending, bn/yr)^0.35 × human-capital factor × (1 + research effects). Spending = GDP × research share × (1 − austerity). HC factor = clamp((average development / 10)^0.5, 0.3, 3). The sub-linear exponent keeps the largest economy from running away from everyone: doubling the budget gives about 27% more points. Universities and corporate R&D (GDD §8) are deferred to the phase that adds buildings.
- **Cost** = `base_cost` × tech cost × e^(0.035 × (anchor − 1999)), then:
  - ahead of the anchor: × 1.12 per year early;
  - behind: up to −60% at 20 years late;
  - catch-up: up to −80% × the share of world GDP held by nations that know it.
  - 3.5% a year cost growth matches the rising density of anchors and rising research budgets, so a leader with a normal budget tracks the anchor years. At 1%, eras arrived 10–25 years early and the leader drifted 20+ years ahead.
- **Branches research in parallel:** each nation splits its points by a focus vector (sums to 1). A branch researches the player's chosen target, else the cheapest available. Up to 4 techs per branch per month (a large bank can finish several cheap old techs). Branches with nothing to research pass their share to the others; this was found in a screenshot, where the player's military branch had 0% focus forever because nothing was available at setup.
- **Effects count relative to 1999.** Each nation records its 1999 techs' effects (`Start`), and output, extraction, efficiency and transition use the ratio to them. The 1999 calibration (GDP, trade) is unchanged, and rich nations don't get a double bonus for techs already in their 1999 numbers.
- **Starting techs:** a tech is known in 1999 if its anchor ≤ 1999 − 25 × (1 − modernization). Rich nations start with everything up to 1999; the poorest lag 25 years.
- **Eras:** a nation enters era e when it knows ≥ 90% of the techs anchored in era e−1 (the AI Age needs 90% of everything before 2030), in order. "Share of all techs" put the AI Age in 2023 and Orbital in 2083. The first year each era is reached is stored for the sanity checks.
- **Mortality techs cut old-age mortality only.** Applied to all ages, they pushed population to 11.3 bn by 2150.
- **The energy transition is tech-driven.** The Phase 4 logistic curve (and its defines) is gone. A nation's transition = the sum of its `transition` effects beyond 1999, capped at 1; oil, gas and coal demand scale by (1 + good.transition × it), and lithium and cobalt rise. Tuning history: weak values put the oil peak in 2141; strong early values, in 2020; the current ones, in 2032–2036. It saturates by about 2150, so oil demand creeps back up by 2200 as GDP keeps growing; the climate phase can revisit this.
- **Licensing:** the seller is the largest non-rival economy that knows the tech. Price = max(0.05 bn, cost in RP × the buyer's own money per research point × markup 1.0): what researching it would cost the buyer. The money goes to the seller. Military techs are never licensed. Stealing comes with espionage.
- **Gifting** is free and needs the giver to know it, the target to have the prerequisites, and no rivalry. It has no diplomatic effect until diplomacy (Phase 7).
- **World projects:** a nation that knows the unlock tech starts one; others join (they need the unlock tech too). Members pay a fixed share of GDP a year through the budget ("World projects" expense, cut by austerity). A project completes when funding reaches its cost and its minimum years have passed. Effects apply to members, granted techs are learned (prerequisites first), and a world flag is set (`geoengineering`, `vaccine_platform`) for the climate and pandemic phases. Leaving forfeits what was paid; a project with no members is abandoned.
- **Automated tier:** needs `d_ai_workforce` (`unlock.automation`), plus development ≥ 30 and GDP per person ≥ $60,000. In observer runs the mean tier reaches about 3.9 by 2150.
- **Tech AI** (every 3 months, staggered, not the player): focus from a seeded personality bias (±60%) × military appetite × (1 + 1.5 × needs from energy and food imports, shortages and an ageing population), with a 4% floor per branch. It licenses when 5+ years behind, paying only from treasury above a month of spending, and at most 1% of GDP. Generous tier-2+ nations gift their oldest civilian tech once a year to a partner at most a third as rich per person. It starts projects when tier ≥ 2 and ≥ 1.5% of world GDP, joins when it knows the unlock tech, and leaves in a budget crisis. The economy AI's research spending now varies ±30% by personality.
- **Military effects** are stored per unit kind (`military.<kind>`) but unused until the war phases.
- **Client:** tech panel (K) with focus sliders, branch columns (known / researching / available / locked), details with Research, Automatic, License and Gift; World projects and History tabs. Technology map mode (J) is coloured relative to the world leader, because shares of all 95 techs look uniform early on. Snapshot arrays `NationEra` and `NationTechs` are indexed by nation id.
- **Save format** stays at version 1 (new state is plain arrays and lists; derived effects are rebuilt on load).

## Phase 5b — Energy (2026-12-12, Claude)
Asked for by the owner before Phase 6: electricity consumption that scales with technology (AI and data centres especially), weighs on the budget, and moves prices; plus the question "should connected countries share power grids?" (answer below: yes, simplified).
- **Content:** `content/energy.json` (9 plant types: coal, gas, oil, nuclear, hydro, wind, solar, fusion, space solar; 1999 world demand 14,600 TWh with per-nation overrides for 23 large grids) and new `energy` / `ai_energy` sections in defines. Tech effects added: `power_demand` (AI, cloud, automation techs), `grid_flex` (storage, smart grids), `transmission` (cheaper links, undersea links), `plant_cost.<plant>`, `unlock.plant.<plant>`. Fuel shares in `resources.json` gained a `power` user so the fuel market sees power stations.
- **Units:** TWh a year, GW, billions of 1999 $. Prices shown as $/MWh.
- **Demand** = 1999 demand × (GDP / GDP 1999)^0.8 × e^(−0.004 × years) (efficiency) × (1 + 0.4 × energy transition) (electrification) × (1 + `power_demand` techs beyond 1999) × price response (^−0.15). World demand: 27,000 TWh in 2023 (real ≈ 29,000), about 90,000 in 2060.
- **Supply, monthly:** wind, solar, hydro and nuclear run at their capacity factor (wind and solar above the grid's flex cap, 15% + `grid_flex`, lose half their surplus to curtailment). Fossil plants fill the rest, up to their typical load shared by capacity and fuel cost, then the cheapest fuel runs harder up to its max. What is left is a blackout. Fuel shortages from the trade system derate fossil plants.
- **Price** = (capital charge on the fleet at its book cost + upkeep + fuel + imports − export earnings) / TWh served × scarcity premium (up to +200% as the reserve margin drops below 1). Consumers pay that × (1 − subsidy). Average world price ≈ $43/MWh in 1999 and $40–48 through 2060.
- **Economy link (relative to 1999, so the 1999 calibration is unchanged):** each sector's output × (1 − its electricity cost share × (price index − 1) − shortfall × its blackout sensitivity). Tech has the highest share and gets more as `power_demand` techs (data centres) grow. Stability: −0.6 × shortfall, −0.05 per point of price index above 1.3, +0.12 per point of subsidy above the 1999 level.
- **Budget:** subsidies (share × price × TWh) and public plants (paid monthly while built; a build only progresses in fully funded months) are budget lines and austerity cuts them. Private investment is not a budget cost.
- **Investment:** every quarter, staggered, investors in every nation plan for demand 5 years ahead. They split new energy among plants within a few % of the cheapest levelised cost ÷ policy weight (`build_spread`, a logit; winner-takes-all flipped the world from all-wind to all-solar between tuning runs). They add some extra clean power when it undercuts the fuel bill of existing fossil plants. Then they cover the reserve margin with the cheapest firm plant (fixed cost plus fuel at a 30% load). Spending is capped at 3% of GDP a year.
- **Learning:** wind, solar, fusion and space solar get cheaper with world GW built (Wright's law) and, for solar, a yearly trend (factories elsewhere), never below a floor. Solar: $6 bn/GW in 1999 → ≈ $1.3 bn in 2024 → $0.4 bn floor. Wind: $1.5 → $0.9 bn. National `plant_cost` techs cut further.
- **Calibration at start:** each nation's peak factor is set so its 1999 fleet just meets the 1.15 target margin, so no one starts in blackout. Fuel per TWh is set so 1999 power-station burn equals each fuel's `power` share of world demand; the trade system's 1999 balance is unchanged.
- **Power links (the owner's question):** yes, simplified. A link joins two neighbours (land border or strait; across a sea zone once `transmission` techs allow) with a capacity in GW. Each month, links run largest gain first: the side short of power, or burning the dearest fuel, imports the other's cheapest spare output up to 70% of capacity. The price splits the saving 50/50, so both sides gain. Rivals refuse. In 1999, about 5% of peak links rich neighbours (Europe, North America). Each side pays half of $0.25 bn/GW (land) or $1.2 bn/GW (sea), and a link takes 3 years. The AI widens congested links and links to neighbours ≥ 15% cheaper, up to four steps of 5% of peak.
- **Energy AI** (quarterly, not the player): moves its subsidy toward a target set by wealth and oil wealth (poor 15%, petro-states 35%, rich 0; none in a budget crisis). Its plant policy follows a seeded green personality × the energy transition, phasing out coal and oil at tier 2+. It builds public firm plants when the margin falls below 1 and the treasury is healthy, and builds links as above.
- **Known simplifications:** a single average price per nation (no time-of-day market); no grid inside a nation; private investors never go bankrupt; plant policy weights in the AI are keyed by plant id; hydro is limited by potential, so its share falls as demand grows.
- **Save format** stays at version 1.

## Phase 6 — Government, leaders & internal politics (2026-12-12, Claude)
- **Content:** `content/politics.json` (5 governments, 3 economic models, 12 leader traits, 12 agenda goals, 9 factions, 12 demands, 6 five-year plan targets, 1999 start governments by internal reference) and new `politics`, `ai_politics`, `separatism` and `migration` sections in defines. Unlisted nations start as mixed-economy democracies; 1999 transitional administrations start as `transitional`.
- **Relative to 1999:** government, economic model and plan effects on drift, research, output, tax efficiency and royalties are ratios to the nation's 1999 government and model, and the "Government" stability line is the difference. Approval starts at 50 and legitimacy at the government's target, so the 1999 calibration is unchanged. Leader trait effects (e.g. reformer drift ×1.03) apply from the start.
- **Approval** (0–100, moves 12%/month toward a target): 45 + growth (×300, capped) + stability (×8) − tax above normal + media control (+5/+10) + leader traits. **Legitimacy** (4%/month): the government's target − media control (−8/−18) + 0.2 × (approval − 50) + 4 × stability + leader traits; a theocracy's legitimacy also follows its clerical council. Stability gains a "Legitimacy and approval" line (±1 at most).
- **Factions:** 4–7 per nation, chosen from always-present ones (military, business, nationalists), culture (religious), government (security), wealth (labor, environmentalists, technologists) and distinct regions (regional). Influence comes from per-government weights × wealth/immigration/identity modifiers, normalised to 100. Satisfaction drifts toward a target set by the faction's driver (e.g. military: military spending; business: growth, tax, economic model; nationalists: immigrant share and policy), the leader and the governing party, plus a fading "mood" from demands. Factions below 40 cost stability ("Unhappy factions").
- **Demands:** every 12–36 months a faction asks for something sensible (it never asks for what is already at its limit), due in 18–24 months. Met: mood +12; missed: −12, fading 5%/month. The AI grants the demand of the most influential faction with ≥ 12 influence each quarter. Budget demands become temporary offsets to the economy AI's targets (they last until the deadline plus a year); coal bans, media and immigration change at once. Modern democracies refuse to tighten the media.
- **Leaders and agendas:** a leader has 1–2 traits (one from the faction that put them in power) and takes one goal per trait, due at the next election or in 5 years. Met: legitimacy +6, approval +5, stability +0.3; missed: −6 and −4. Leaders age and die (Gompertz from age 20); an autocrat's death costs 0.5 stability. Names come from the culture's syllables (given name + family name).
- **Elections:** democracies vote every 4–5 years (the first one within a term of 1999). Each faction runs a party; votes ∝ influence × (0.4 + satisfaction/100) × lognormal noise, and the governing party × (approval/50)^1.5. Under 50% means a coalition with the runner-up. A winning incumbent is re-elected up to 2 terms; otherwise the winning faction installs its own leader. Elections run on the monthly pulse, so they are held within a month of the date; the observer counts any more than 45 days late (always 0).
- **Coups:** monthly chance = the government's yearly risk / 12 × (0.2 + 2 × elite discontent) × (1 + 0.5 × instability) × (1 + 2 × low legitimacy) × leader (spymasters halve it) × wealth (1.4 − 0.65 × modernization: armies rarely seize rich countries). A coup installs an autocracy led by the military (or security), legitimacy 30, stability −1, and no new coup for 3 years. The 0.2 floor (`politics.coup_elite_floor`) means armies move only when the elites are unhappy: with a floor of 1, the screenshot run had coups in popular, stable rich democracies.
- **Democratic backsliding:** a democracy at least 5 years old can be suspended by its own leader, who stays on as an autocrat. Yearly chance 0.4% × (1 + 3 × weakness) × 2 for a populist or hawk × wealth; weakness = legitimacy below 65 plus half of any instability. Without it, autocracies reform one way and the world ends up as 180+ calm democracies with almost no changes of government after 2100. Knobs: `politics.backslide_*`. AI nations only: the player is the leader, so nothing forces their hand.
- **Revolutions:** after 6 months of approval < 20 and stability < −1.5, a 6%/month × the government's risk chance. The most aggrieved non-elite faction takes power with its revolutionary government (labor → one-party state, religious → theocracy, business, environmentalists and technologists → democracy, nationalists → autocracy, regional → transitional).
- **Collapse:** 18 months at stability ≤ −2.5 hands power to a transitional administration, which settles after 3–8 years into a democracy (chance 0.3 + 0.6 × modernization) or an autocracy.
- **Reform** (command or AI): needs stability ≥ −0.5, 5 years since the last change, and in a theocracy a content council. Costs stability −1 and legitimacy −10 from the new target. The AI reforms autocracies and one-party states with modernization ≥ 0.7 into democracies at 2% a year (10-year cooldown). Switching economic model costs half of that.
- **Five-year plans** (one-party states): three targets (growth, development, industry, science, electrification, finances) measured from the plan's start. Each met target: legitimacy +4, stability +0.25; missed: −5, −0.4. Running a plan adds 3% to development drift. The player can change targets in the plan's first year.
- **Media and immigration:** media 0–2 (free, guided, state-controlled) trades approval for legitimacy. Immigration 0–2 (open, restricted, closed) scales arrivals ×1, ×0.5, ×0.1. The AI restricts immigration when nationalists have ≥ 25 influence and are unhappy, and opens it for ageing populations.
- **Migration (yearly):** working-age people leave in proportion to poverty and instability (1.2%/yr at most) for up to 8 nations at least 1.5× richer, weighted by income ratio, stability and distance (1 / (1 + km/3000)). Closed borders turn migrants away; they do not redirect them. A nation takes in at most 1% of its population a year (without that cap, rich microstates grew 30-fold in a decade). The immigrant share assimilates at 3% a year and feeds the nationalists.
- **Separatism:** each province gets an identity at start (distance from the capital up to 0.4, another region +0.25, noise up to 0.35). Separatism moves (+2/−1.5 a month) toward 100 × (identity − 0.15)² × the government's factor × (1 + instability + legitimacy below 60 + transitional) × (1 − 0.3 × modernization). Squared because the linear version gave 25–40 new nations by 2100. Provinces at 40+ cost stability ("Separatist unrest"). After 36 months at 70+, a region's rebelling provinces (at least 2, under 35% of the population) break away with a 0.5%/month chance; each parent at most once per 15 years.
- **New nations** (`NationFactory.Secede`): name from the parent's culture (never a used or real name), random colour and flag, capital = the most populous province. They take a GDP share of the parent's debt, treasury and power plants, copy its technologies, and start under a transitional administration with the parent as a mutual rival. The trade model's per-nation buffers are rebuilt when the nation count changes.
- **Sanity (observer, 5 seeds to 2150):** elections on schedule; 10–40 changes of government (coups, backsliding, revolutions, collapses, reforms, settlements) in every full decade; 0–10 new nations by 2100. Tuning moved coup risks (autocracy 0.02 → 0.025, democracy 0.002 → 0.005, plus the wealth factor), the AI reform threshold (0.55 → 0.7) and the rebellion chance (0.04 → 0.005).
- **AI hooks:** leader traits multiply the economy AI's military, research and social targets, the energy AI's subsidy and green appetite, and (below 1) the trade AI's agreement slots. A kleptocrat's 2% "Corruption" is a budget expense.
- **Energy fix found by the politics runs:** a near-total blackout in a tiny nation divided fixed costs by almost nothing and the price grew without limit. Electricity is now capped at `energy.price_cap` (5×) its 1999 price.
- **Known simplifications:** one party per faction; no regional elections or parliaments; coups and revolutions never fail; separatists never fight (no wars before Phase 7) and rejoining is not modelled; migration moves only working-age people.
- **Save format** stays at version 1 (new fields default sensibly, but pre-Phase-6 saves have no factions; start a new game).

## Phase 7 — Diplomacy core (2026-12-12, Claude)
- **Content:** `content/diplomacy.json` holds 18 blocs with fictional names whose 1999 members are internal references (3 alliances, 8 economic unions, 7 regional organisations), 21 start treaties, 49 historic opinions between pairs, the International Council (5 permanent seats) and 5 resolution types. New `diplomacy` and `ai_diplomacy` sections in defines hold every number below.
- **Opinion** (−200…+200, of A toward B) is computed, not stored, from lines shown in every tooltip: history (halves every 60 years from 1999), shared blocs, treaties (alliance +50, guarantee +30 for the guarantor / +10 for the guaranteed, non-aggression, access, research), trade agreement +15, trade dependence (up to +25), rivals (our rival −60, they rival us −30, shared rival +10), same government +15 or a democracy/autocracy gap −15, and fading modifiers (envoys, insults, broken treaties, condemnations, sanctions, secession, recognition). Only modifiers are saved, so the opinion never drifts from its causes.
- **Influence** (0–200, start 50): +1 base, +0.5 × √(GDP share × 100), +1 for a permanent seat, +0.5 per bloc led, +0.3 per stronger rival; envoys and guarantees cost upkeep. Treaties, bloc applications, founding blocs, rival changes and resolutions cost influence.
- **Treaties:** alliance, non-aggression (10 years), guarantee (directed), military access (directed) and research agreements (10 years; +4% research each, up to 3). The AI target accepts if the acceptance lines (base per kind, half its opinion, shared rivals, relative power, distance, regime, limits, tech gap) sum above 0; an offer to the player waits 60 days for an answer. Cancelling costs −30 opinion with the other side.
- **Rivals:** up to 3, within a power ratio of 3 and 4,500 km between capitals (any distance for two nations with ≥5% of world GDP), never an ally. Changeable every 5 years. The AI picks the closest in power, nearest and most disliked.
- **Blocs:** alliances are mutual defence (wars come later), economic unions are common markets (members trade freely: they are added to each other's partner lists, and no agreements are needed between them), and regional organisations add opinion among members. A nation may be in one alliance and one economic union. Admission is a vote of members by their opinion of the applicant (the Atlantic Defence Compact needs all votes). Democracy-only blocs expel a member 12 months after it stops being a democracy. A bloc with fewer than 2 members dissolves; the leader is the richest member. Founding a bloc needs a willing partner and 50 influence; it is named from patterns with the founder's adjective.
- **International Council:** a session every 6 months decides up to 4 tabled resolutions. Each recognised nation votes by interest (opinion of the target and proposer, rivals, allies, bloc solidarity, regime, trade share; shown as a breakdown). It passes with the type's majority of yes+no and at least 25% of all voters saying yes, unless a permanent member vetoes. The AI vetoes only when strongly opposed (interest below −1); otherwise the 5 seats vetoed nearly everything (51 vetoes vs 2 passes in the first run). The player and the target always veto when voting no.
  - Condemn: legitimacy −8 and mutual −25 opinion with the yes voters. Sanction: 5 years, the yes voters embargo the target (trade between them is blocked), output ×0.97, legitimacy −5. Lift sanctions. Recognize a breakaway. Add a permanent seat (two-thirds majority).
- **Recognition:** a nation born by secession starts unrecognised (output ×0.95, cannot join blocs), with −60 opinion both ways with its parent. It is recognised once half of all nations (or the Council) do.
- **Diplomacy AI** (every 3 months, staggered): reviews rivals; recognises breakaways it likes; tables resolutions (democracies condemn recent coups and backsliding by nations they dislike; sanctions after 2 condemnations in 10 years; lifts them after 4 years on friends; recognises liked breakaways; bids for a seat at 8% of world GDP); sends envoys to nations that share rivals or trade; signs one treaty per turn (alliances only against a shared rival 1.5× stronger, at most 1 alliance of its own; guarantees of small friends threatened by a much stronger rival; non-aggression with a neighbour twice as strong; research with friends of similar tech; access near a rival); insults rarely (3%, ×3 for hawks); leaves blocs it dislikes, expels hated members, applies to liked blocs, and invites the player. The first run had 1,061 non-aggression pacts, 418 alliances and 3,891 insults in 40 years; the limits above bring that to a few per year.
- **Trade AI** acceptance gains an "Opinion of them" line (opinion / 100).
- **Map modes:** Z steps through Opinion (how each nation sees us), Relations (allies, rivals, guarantees, blocs, non-aggression) and Blocs (alliances, then economic unions, then regional organisations). The diplomacy panel is H (D is pan).
- **Sanity (observer):** the Council decides 1–80 resolutions per decade; at least half of the 1999 blocs still exist in 2100; the average opinion between nations stays within ±50.
- **Known simplifications:** no wars yet, so alliances, guarantees and access have no military effect; opinion is pairwise only (no "world opinion"); no custom resolutions; the AI does not plan multi-step diplomacy.
- **Save format** stays at version 1 (pre-Phase-7 saves have no diplomacy state; start a new game).

## Typed rivals (2026-12-12, owner request)
- **Three kinds, one rival each:** military, economic and technology. A nation holds at most one of each, and no nation fills two slots. Kinds live in `NationDiplomacy.RivalKinds`; a rival with no kind counts as military (older saves).
- **Who fits:**
  - Military: not an ally; near (sharing a land or strait border, or within 1,000 km) and within 3× in power, unless both are great (permanent seats or ≥5% of world GDP each); opinion ≤ −10. A grudge (≤ −50) ignores the power gap; great powers that are not near and similar need ≤ −20.
  - Economic: GDP within 2.5×, and either both ≥2% of world GDP or within 6,000 km on the same continent.
  - Technology: both in the top 35% by techs known, within 15% of each other.
- **AI choice:** for each kind in turn, the lowest score wins: a closeness term per kind (power, GDP or techs; per-capita income and distance as tie-breakers) minus dislike (weighted 2 for military, 0.5 for the others). Reviews run every 5 years, sooner if a slot is empty or a rival stops fitting.
- **Effects by kind** (simplest distinct roles):
  - Military: blocks every treaty and trade/energy deal (the old rival rule); opinion −60/−30; a rival 1.5× stronger starts an arms race (military spending target ×1.15).
  - Economic: −1.5 on trade acceptance (deals still possible); opinion −25/−10.
  - Technology: no licences, gifts or research agreements; a rival at or above our tech level adds +3% research (tech race); opinion −15/−5.
  - Shared rivals: +10 opinion if both are military, otherwise +5. Council votes weigh rivals by kind (1.0 / 0.4 / 0.2). Influence from stronger rivals compares power, GDP or techs by kind.
- **History tuning** to get believable 1999 picks: Russia–USA −45, plus Turkey–Syria, Turkey–Armenia, Peru–Ecuador, Japan–Russia, Nigeria–Cameroon, Egypt–Sudan. Result in 1999: 42 military, 188 economic, 79 technology rivalries (USA: China / Japan / UK; India–Pakistan, the Koreas, China–Taiwan, Iran–Iraq).
- **Runner catch-up** (`runner.max_catchup_days`) raised from 8 to 20: at speed 5 (120 days/s) 8 days covered only a 67 ms monthly pulse, well inside the 150 ms budget, so the runner silently dropped days (85 days/s). 20 days covers a full-budget pulse.

## Phase 8 — Land war & peace (2026-12-12, Claude)
- **Content:** `content/military.json` holds 6 unit types (infantry, mechanized, armor, artillery, special forces, air defence), each with 4–6 generations unlocked by military techs; terrain and climate effects (defence, movement, attrition, combat width, supply); 4 casus belli; 6 peace terms (plus white peace); 6 general traits; and the wars under way in 1999 (Eritrea against Ethiopia). New `military` and `ai_military` sections in defines hold every number below.
- **Funding: the military slider stays the only lever.**
  - The land budget is GDP × military share × 0.5 (the other half is reserved for navy and air in Phase 9).
  - The land budget never falls below the upkeep of 2.5 infantry (a home guard), so every nation with the manpower fields an army.
  - Unit upkeep is $0.45 bn × the type's upkeep × a cost index.
  - The cost index is (GDP per person ÷ world GDP per person)^0.8, clamped 0.02–6, × (world GDP per person ÷ the 1999 figure). Soldiers cost about what local incomes pay, and unit counts grow with population, not GDP.
    - With a fixed price, armies grew 14× by 2100 (4,000+ units), and 141 of 194 nations could not afford a unit in 1999.
  - Funding = budget ÷ upkeep, capped at 1. Below 1 it scales maximum morale and reinforcement. Upkeep is not a separate treasury cost (the slider already spends it).
- **Recruiting** costs treasury money (0.5–1.2× a year's upkeep) and manpower (3,000–10,000 per unit). Units train for 90 days and then join the army at the capital.
  - Manpower is 1% of working-age people and refills over 10 years.
  - Units upgrade to the best generation the nation's techs allow, at no cost.
  - Goods (steel, semiconductors) are not consumed: money only, for now.
- **Movement and supply:**
  - Armies march along an A* path at the slowest unit's speed, modified by terrain and infrastructure, one province per day at most.
  - Entering foreign land needs war, an alliance or an access treaty. No sea crossings until Phase 9's naval transport; straits are allowed.
  - The supply limit per province is (4 + 2 × (infrastructure − 1)) × the terrain's supply factor, ×1.5 on friendly soil (our own, or a nation granting us access). Units above it lose 6% strength a month; enemy land, resistance and climate add attrition.
  - The Supply map mode (period key) shows each province's limit.
- **Combat (EU4-style, hourly):**
  - When enemy armies share a province, a battle starts. Each side fields a front line up to the combat width (14 × terrain); artillery and air defence fire from the back line and take half damage.
  - Every 6 hours each side rolls a 0–9 die, plus general pips (5% each); out-of-supply armies take −15%. Damage = attack vs defence × quality (tech generation) × dice; it hits strength (0.5%) and morale (5%).
  - Terrain defence helps only the side that was there first.
  - A side retreats when its morale falls to 15% of maximum. An attacker still fighting after 480 hours loses.
  - A retreating army walks up to 20 provinces to friendly land. With nowhere to go, it is destroyed.
  - A battle adds warscore by units engaged (capped at ±40 in total).
- **Occupation:**
  - An army alone in an enemy province takes control over about 30 days: slower for urban provinces (×2) and high infrastructure, twice as fast when liberating its own land.
  - Occupied provinces produce at 50%.
  - Resistance grows in occupied land that is not the occupier's core (faster with low legitimacy and a strong local identity). At 60 it revolts and the province returns to its owner.
- **Warscore** (−100…+100, attacker's view) = occupation of the enemy leader's land by GDP share (capital counts double) + battles + the war goal held (+1 a month up to +25; the defender gains half that while the goal is not held). Each line is in the tooltip.
- **War exhaustion** rises with months at war, losses and occupied land, and decays in peace. It costs approval (−1 per point) and pushes the AI toward peace.
- **Casus belli:**
  - claim (we have cores there);
  - rival (our military rival);
  - council (the target is under Council sanctions);
  - none (−20 legitimacy, −30 opinion with everyone).
  - Fabricated claims and humanitarian or regime-change wars are left for later.
- **Calls to arms:**
  - A war declaration calls the defender's allies and guarantors. The AI joins if its opinion of the defender is ≥ 0 (guarantors always do). Declining costs −50 opinion and breaks the alliance.
  - The attacker calls allies who like it (≥60) and dislike the target (≤−20).
  - The player always answers defensive calls (joins) and is never called offensively, to keep the UI simple. Non-leaders can leave a war with a white peace.
- **Peace terms**, each with a cost in warscore:
  - **provinces:** only ones we hold; never the capital; at most half the loser's land; 25% cheaper if they are the war goal;
  - **reparations:** 2% of GDP a year for 10 years;
  - **disarmament:** military spending capped at 1% for 10 years;
  - **leave alliances;**
  - **regime change:** a new leader and a transitional government;
  - **humiliation:** −15 legitimacy, +20 influence to the winner;
  - **white peace.**
  - The AI accepts terms that cost no more than the winner's warscore plus 2 × its own war exhaustion. AI offers to the player wait 30 days.
- **Nations never die from war:** capitals cannot be ceded, so a nation keeps at least its capital. Conquest moves borders gradually.
- **Ceded provinces:** they keep their old cores (the new owner gains a core after 25 years); identity is cut to 80%; separatism +30. Energy capacity moves with the province's GDP share.
- **After peace:**
  - a 10-year truce;
  - aggressive expansion: an opinion penalty from every nation toward the taker, scaled by the land's share of the loser (neighbours ×1.5, same continent ×1, far ×0.4), plus a legitimacy loss.
- **Forced white peace:** an AI-only war still running after 10 years ends in a white peace (the observer's 15-year sanity cap).
- **Generals:**
  - Hiring costs $0.2 bn. A general has 0–3 attack and defence pips and one trait (+attack, +defence, +morale, +speed, less attrition, or faster occupation).
  - Generals retire after 25 years. The AI hires one for each army of 4+ units.
- **Military AI:**
  - Recruits toward 95% of its budget in the type mix (infantry 50%, mechanized 20%, armor and artillery 12% each, special forces 4%, air defence 2%) and disbands the weakest units when 25% over budget in peace.
  - Organises stacks of about 12 units. In peace, one army guards each threatened border (rival or disliked neighbour, the largest army at the worst threat) and the rest wait at the capital.
  - At war, every 5 days, each army attacks a weaker enemy army in reach (power ratio ≥1.1), frees its own occupied land or occupies enemy provinces (war goal and capital first).
  - Declares war on a neighbour when it has a casus belli it is willing to use (rival opinion ≤ −25, claims or sanctions ≤ 0, no cause ≤ −120), its side is 1.4× stronger counting willing allies, and a roll passes. The base chance is 40% per quarterly check (claims ×2, Council ×1.5, no cause ×0.1, hawks ×2, doves ÷2).
  - **World tension** scales that chance by (wars expected over the last 10 years, at least half a decade's worth from the start, + 1) ÷ (wars actually started + 1), clamped 0.4–8, aiming for 12 wars a decade. Above 1, tension also lowers the hatred a rival war needs (opinion threshold ÷ tension; a war without cause, −120 ÷ √tension) and the strength edge needed (1.4 ÷ √tension, at least parity). Without it, decades ranged from 2 to 18 wars depending on the seed.
  - Makes peace when ahead (asks the most it can get, provinces first), or with a white peace when the war is even after 3 years or exhaustion is high.
- **Client:**
  - Army markers on the map (box with unit count and strength bar; ours gold, allies blue, enemies red; battles glow red). Click our marker to select it; right-click a province to march (a right-drag still pans).
  - The army and war panel is G (Armies, Recruit, Generals, Wars with the peace deal screen, Declare war, World). G used to be the Regions map mode, which moved to C (press C again for continents).
  - Supply map mode: period key. Occupied provinces are striped diagonally in the occupier's colour in every map mode (a red outline was hard to read).
- **Known simplifications:**
  - No navy, air or naval transport (Phase 9), so overseas allies wait at home.
  - Separatist rebels still have no armies.
  - No sieges or forts: occupation is a timer.
  - The AI does not coordinate armies across allies.
  - Battle view is the World tab table plus markers, not a separate screen.
- **War and coups:** coup risk × (1 + 0.05 × war exhaustion) (`politics.coup_war_exhaustion`), so draining wars can topple governments (up to ×2 at maximum exhaustion). On its own this barely moved the numbers, so a lost war (any peace except white peace or imposed regime change) also brings the loser's government down with chance 0.25 (`military.defeat_fall_chance`): it becomes transitional. Never the player's. This keeps 10-40 government changes in every decade, including quiet ones.
- **Snapshot cost:** the supply map is built in one pass with access precomputed per nation (9.6 → 0.9 ms), and the diplomacy panel computes the rival-fit world figures once instead of per nation and kind (30 → 5 ms; a slowdown from the typed-rivals change).

## Phase 9 — Navy (2026-12-12, Claude)
- **Content:** `shipTypes` in `content/military.json`: carrier, destroyer, submarine, transport and patrol, each with attack, defence, air, transport capacity, blockade weight, speed, upkeep, build cost and days, manpower, an AI mix weight and generations from the military techs. Every number below is in the `naval` and `ai_naval` defines sections.
- **Funding:** the navy gets 30% of military spending (`naval.budget_share`), out of the half that Phase 8 reserved for navy and air; the land budget is unchanged. Ship upkeep is $0.45 bn × the type's upkeep × the Phase 8 cost index. Ships repair 15% a month next to friendly coast and 3% elsewhere, scaled by funding. Ships are built in the home port (the sea zone next to the capital, else the nearest coast) and join the home fleet when ready.
- **Movement:** fleets move between the 301 sea zones along the shortest route (Dijkstra over zone centres plus canal links) at their slowest ship's speed. Routes are cached per map.
- **Naval battles are daily, not hourly:** whenever enemy fleets share a zone they fight 4 rounds a day. Damage spreads over ships by strength; submarines evade half the hits. A side retreats home when its power falls below 60% of the enemy's. Ships under 5% strength sink, and each sinking adds 3 warscore (capped at 20). Simpler than land combat, and fleet fights are rarer.
- **Blockades (monthly):**
  - An armed fleet at war, unopposed in a zone, blockades the enemy coastal provinces on it (blockade power ≥ 1). Blockaded provinces produce at 85% (`gdp.blockaded_output`).
  - A nation's blockade share is the GDP share of its coast that is blockaded. It cuts that nation's trade by up to 60%, adds up to 15 warscore to the blockader (8 × share a month), and adds war exhaustion.
  - A fleet holding a chokepoint zone closes it to its enemies: trade routes through that chokepoint carry nothing between them.
- **Naval transport is abstract:** each nation's transport capacity is the sum of its ships' capacity (transports carry 2 units, others none) at ≥ 50% strength, anywhere. An army with no land route plans embark and landing provinces among the nearest coasts, and sails at 450 km a day once capacity is free. An enemy fleet on the route with none of ours sinks half the army and sends it home. Troops that landed in the last 7 days fight at −40%. No physical transport escort: simpler to play and to AI.
- **Carriers** add air support to land battles in coastal provinces beside their zone: +4% per carrier air point, up to +30%.
- **AI:** builds to its navy budget by the content mix (`aiWeight`), disbanding in peace when 30% over. In peace its strongest armed fleet guards the chokepoint its trade depends on most, within reach; the rest stay home. At war it attacks enemy fleets it outguns by 1.3×, else blockades the enemy home port, else goes home. Armies with no land target make landings; AI wars may now target overseas rivals within 5,000 km if the nation can carry the minimum army (chance × 0.5).
- **War pacing retuned:** overseas targets gave each nation many more candidates, and late decades reached 27–30 wars. World tension is now ((target + 1) ÷ (wars + 1))², clamped 0.1–8 (was linear, 0.4–8). The defeat fall chance drops from 0.25 to 0.15, because more wars brought down more governments (up to 44 changes in a decade). Observe now shows 8–24 wars and 14–33 government changes per decade.
- **Left for later:** port damage, naval bases and range, mines, shore bombardment, ship-by-ship design, and transports as escorted physical ships.

## Phase 10 — Air force and drones (2026-12-12, Claude)
- **Content:** `airTypes` in `content/military.json`: fighter, close air support, bomber, transport and drone. Each has air, defence, ground, bombing and supply values, a range, upkeep, build cost and days, manpower, an AI mix weight and generations from the military techs. Land units gain an `antiAir` value (air defence 2.0, infantry 0.1). Every number below is in the `air` and `ai_air` defines sections.
- **Air regions are the map's 64 regions.** A province grid would be too fine for wings, and continents too coarse.
- **Abstract wings:** a wing holds up to 6 squadrons of one type, with a size and a strength. It is based at a province we control and flies one mission over one region within its range. Missions depend on the role:
  - fighters: superiority;
  - close air support (CAS): CAS or interdiction;
  - bombers: strategic bombing or interdiction;
  - transports: air supply;
  - drones: superiority, CAS, interdiction or attachment to an army.
  
  An order beyond the base's reach rebases the wing first, at 2,000 km a day. A wing whose base falls moves to the capital.
- **Funding:** the air force gets 20% of military spending (`air.budget_share`). Wing upkeep is $0.45 bn × the type's upkeep × the cost index. Wings repair 20% a month at full funding, and half that away from base.
- **Daily air war, not hourly:** each day, every region where enemies meet fights 4 rounds. This is the same simplification as the navy.
  - A side's air power is its wings' air value plus anti-air from its armies in the region.
  - Superiority = our power ÷ everyone's.
  - Damage spreads over enemy wings by size, reduced by defence and quality.
  - Shot-down squadrons add warscore and count toward the aircraft-lost statistics.
- **Effects on land battles:**
  - superiority above 50% adds up to +25%;
  - CAS and attached drones add up to +50%, scaled by squadrons per unit.
- **Interdiction** slows enemy armies (up to −50%) and adds an attrition line.
- **Air transports** raise the supply limit in their region (up to +8).
- **Strategic bombing is monthly.** It damages enemy provinces in the region (up to 50%, healing 10% a month). Bomb damage cuts output and the supply limit. The GDP-weighted bombed share adds war exhaustion.
- **Drone vulnerability (roadmap test):** a drone squadron is weak in the air (0.4 defence).
  - Drones fighting while their side has under 50% superiority and no fighters in the region take 3× damage.
  - Drones whose army is lost are left behind, alone, and fly home. While an enemy army is in their province they lose 25% a day, more against big armies.
  - Attached drones under fighter cover lose almost nothing.
  - A scripted test (`AirTests.UnescortedDroneStackLosesHeavilyAgainstAnArmy`) checks both cases.
- **Drones scale hard with tech:**
  - generations: +100% (drones), +250% (swarms), +400% (autonomous), +600% (nano-munitions);
  - attached drones' strike power is floored at half effect even without superiority.
  
  The AI builds no drones before the first drone tech. Without that rule, small 1999 nations filled half their air forces with cheap unarmed drones.
- **AI:**
  - builds to its air budget by the content mix, and disbands in peace when 30% over;
  - re-plans every 7 days. In peace, fighters patrol the capital's region and the rest stand down.
  - at war, it finds the two front regions with the most engaged troops (else the enemy leaders' capitals):
    - fighters and CAS go to the fronts;
    - transports supply the main front;
    - bombers bomb the enemy capital's region when superiority there is at least 40% (else they interdict);
    - drones attach to the largest front armies, one wing per army, flying under the fighters' cover.
- **Client:**
  - air map mode (comma key): our superiority by region, patrolled regions and bomb damage;
  - wing triangles on the map;
  - an Air tab in the army panel (G) with wings, missions, drone attachment, building and the hangar;
  - right-click a province with a wing selected to fly a mission over its region.
- **Left for later:** airbase capacity and construction, aircraft carriers' own wings, missiles, air-dropped paratroopers, reconnaissance reveal, and hourly air combat.

## Justified wars and merging wars (2026-12-12, owner request)
- **Justification instead of a cap.** Phase 10 briefly capped AI declarations at 2 a year. The owner asked that a justified war always be possible, so the cap is gone. Every casus belli now has a justification score (`MilitaryModel.Justification`):
  - a claim or a Council sanction: 1.5, against anyone we do not like;
  - a rivalry: our hatred ÷ the AI's war opinion (1 at −25, up to 2);
  - no cause: at most 0.5 (at −120 and beyond).
- **The AI declares with its most justified cause.** A cause counts as justified at a score of 1.
  - World tension, the brake when many recent wars, still slows justified wars, but never below 0.3× (`ai_military.war_justified_min_tension`).
  - Weak causes are fully subject to tension, and are only usable in quiet times, when tension lowers the bar to 1 ÷ tension.
  - Tension is back to squared with a 0.1 floor. The war target is 14 a decade, because merged wars now count as one.
- **Joining instead of a second war.** Declaring war on a nation that is already at war joins that war on the side against it, if:
  - nobody on the target's side is our ally, has a pact with us, or is under a truce with us;
  - the war has fewer than 12 participants.
  
  It costs the same as a declaration but counts as no new war.
- **Merging wars.** After each declaration and every month, two wars merge when their factions overlap: they share a participant, or nations on matching sides are allied or share a bloc. They merge only if:
  - nobody ends up on both sides;
  - no one would fight an ally;
  - the merged war has at most 12 participants (`military.war_merge_max`).
  
  The older war absorbs the newer one. Warscore is averaged, weighted by participants. The newer war's goal stays only if its attacker is now on the attacking side. The newer war is recorded as "merged" and stops counting as a separate war, both for world tension and for observe's war counts.
- **Observe's war floor drops from 5 to 3 a decade** (`sanity.war_per_decade`). A war now means one distinct conflict, often a coalition, and quiet decades of 4 such wars occur. The ceiling stays at 25.
- **Oil peak window widened to 2025–2060** (`sanity.oil_peak_window`). One seed peaked in 2029, a year before the old window, and real-world projections put the peak around 2030. One seed in five also shows a late-century rebound in oil demand (a second peak around 2141–2149). This was already present in Phase 9 and is left for the Phase 18 balance pass.
- **Conflicts below war** (undeclared clashes, strikes, proxy fights) get their own phase, Phase 10b, by owner request.

## Phase 10b — Conflicts below war (2026-12-12, Claude; owner request)
- **What a conflict is:** an undeclared fight between two neighbours over a zone of the target's provinces next to the instigator, up to 4 (`conflict.zone_max`), the richest first.
  - No allies are called, no warscore is kept, nothing is occupied and no land changes hands.
  - Starting one costs the instigator 2 legitimacy, and the target's opinion of it drops by 40.
  - The same rules as war block it: allies, non-aggression pacts, truces, co-belligerents, and a ceasefire still in force.
- **Monthly and abstract, like the air war:**
  - each side commits 15% of its army power plus its air power, with drones counting double (strikes), rolled ±30%;
  - each side loses 100 manpower per point of the other's committed power;
  - both sides gain 0.05 war exhaustion a month (0.1 brought a 45-change decade of coups in one seed);
  - the score moves up to 10 points a month toward the stronger side;
  - contested provinces produce 90% (`gdp.contested_output`).
  
  No armies move. That keeps conflicts cheap to run and easy for the AI.
- **How it ends:**
  - **escalation:** either side declares formal war with its most justified cause, and half the conflict's score carries into the war's battle score. Losses beyond 10% of a side's manpower pool force a decision. The side with the more justified cause declares war, if that cause is justified (score of at least 1); otherwise exhaustion forces a ceasefire. A first version always had the instigator declare, and about 40% of conflicts escalated, many into wars with no cause. A formal war declared between them some other way also ends the conflict as escalated.
  - **ceasefire:** at a score of ±60, after 36 months, or when a losing side's offer is accepted. A 3-year ceasefire then blocks new conflicts between the pair.
- **AI:**
  - a nation that does not declare war in its quarterly check may start a conflict instead:
    - only one conflict at a time;
    - against a land neighbour it dislikes (opinion ≤ −20);
    - only if it has at least 0.8× the neighbour's army power;
    - with a 35% chance (hawks double it, doves halve it).
  - each month, a side escalates (10% chance) when its cause is justified, it leads by 30 or more and it has the usual 1.4× strength edge. A side behind by 25 offers a ceasefire. The AI accepts unless it leads by more than 10 in a conflict younger than 12 months. AI offers to the player are not made; the player decides through the panel.
- **Client:**
  - a "Border conflict" button per target in Declare war;
  - a conflicts list with Escalate and Offer ceasefire buttons in the Wars tab;
  - conflicts in the World tab;
  - an alert per conflict;
  - an orange cross on each contested province in every map mode.
- **Observe:** conflicts are counted apart from wars. Sanity requires more conflicts than wars, and an escalated share of finished conflicts of 5–60% (`sanity.conflict_escalated_share`).
- **Left for later:**
  - proxy conflicts and covert support, in Phase 13;
  - conflicts between non-neighbours, such as pure strike campaigns;
  - capitals or a large share of output as escalation triggers;
  - AI ceasefire offers to the player.

## Phase 11 — Modern brakes (2026-12-13, Claude)
- **One place:** all four brakes live in `src/Meridian.Sim/Military/Brakes.cs` with tunables in `brakes` and `ai_brakes` (defines). The Phase 7 Council sanctions stay as they are; nation sanctions stack on top of them.
- **Recognition is per province, not a Council vote:**
  - a province taken in a peace deal from a nation that is not its core owner is "unrecognized" and produces 90% (`gdp.unrecognized_output`); land returned to its core owner is recognized at once;
  - recognition rises 0.4% a month, plus 3% × the share of the world economy friendly to the holder (opinion ≥ 0, the loser excluded), halved while the holder is under any sanctions;
  - after 25 years it is recognized regardless.
  
  A Council "recognize annexation" resolution was skipped: world opinion already does the job, and it keeps the Council simple.
- **Sanctions by nations:**
  - three kinds: embargo (cuts trade between the pair, like Council sanctions), asset freeze (seizes up to half the target's treasury once, scaled by the sanctioner's size) and banking cutoff;
  - each weighs the sanctioner's share of world GDP × the kind's strength (0.15 / 0.10 / 0.25). The reserve currency holder, simply the largest economy, weighs double;
  - a target loses at most 25% of output in total. A sanctioner pays a little for lost business (up to 3% of output).
- **Who is an aggressor:** the holder of unrecognized annexations, a coalition target, or the attacker in a war without a cause. Sanctions, coalitions and recognition all key off that one list.
- **Coalitions are defensive and regional:**
  - AI nations alarmed by a nation's conquests (an aggressive-expansion opinion of −25 or worse, overall opinion ≤ 0, not allied or in a bloc with it, on its continent or bordering it) form a coalition once there are 3;
  - members join any war the target starts, as defenders, up to the 12-participant war limit;
  - members leave when their alarm fades above −8; the coalition dissolves below 3 members.
  
  The first version admitted every alarmed nation in the world: 171 members against one conqueror. Offensive coalition wars were skipped: defending anyone the aggressor attacks is already a strong brake and adds no extra wars.
- **Insurgency:**
  - unrecognized provinces held by a government below 60 legitimacy grow insurgent strength, faster with high local identity and low recognition; troops in the province suppress it, and legitimacy of 60 or more lets it fade;
  - at half strength the province is insurgent: it produces 85% and drains the holder's manpower. Occupied provinces whose resistance runs above half count too;
  - the drain is capped at 2% of the manpower pool a month. Without the cap, a scripted Russia holding 790 insurgent provinces fell from 10.5M to 86k manpower within a year.
  
  No insurgent units move on the map; they are abstract, like conflicts.
- **AI:**
  - every 3 months, a nation of some economic weight (at least 0.2% of world GDP) sanctions an aggressor it dislikes (opinion ≤ −40) with a trade embargo (30% chance). It adds an asset freeze at −60 and a banking cutoff at −80;
  - it lifts a sanction once the target is no longer an aggressor and either opinion recovers above −10 or 10 years have passed. Without the time limit, 74 sanctions were still in force in 2059;
  - before a war, the chance is multiplied by 1 − 1.5 × the world GDP share that dislikes us (opinion ≤ −20) or sanctions us, floored at 0.2. The risk counts half for a justified war. A coalition against us halves the chance again.
- **Scripted aggressor (sanity):** `Scenarios.Aggressor` picks the strongest of the five largest economies with three non-allied land neighbours on its continent, and takes every province but the capital from its three richest such neighbours.
  - The observer runs it on a fresh game per seed: within 3 years the conqueror must be sanctioned and face a coalition, in at least 80% of seeds (`sanity.aggressor_*`).
  - The same-continent rule was added after Russia annexed the United States across the Bering Strait. It applies only to this test scenario: normal play already treats strait neighbours (the Bering Strait, the Strait of Hormuz) as neighbours, and overseas wars can take land anywhere.
- **Player:**
  - impose or lift each kind of sanction from the Declare war tab;
  - join or leave coalitions in the new Sanctions tab (the last tab, so `--army 6/7` still open Navy and Air);
  - the `scenario.aggressor` command is behind the client's `--aggressor` flag, for playtests.
- **Left for later:**
  - Council recognition votes;
  - insurgent units and funding insurgents, in Phase 13 (espionage);
  - sanctions on specific goods;
  - offensive coalition wars;
  - currency effects beyond the reserve holder's weight (Phase 14 finance, if any).
  - the scenario's same-continent rule: annexing across water is intended (owner, 2026-12-13), so the scripted aggressor should count strait neighbours too. To remove it, drop the `Continent ==` condition in `Scenarios.Aggressor`. Not scheduled yet;
  - capitals: peace deals and the scripted aggressor never take a capital, so a conquered nation always survives as a rump state. The owner wants full annexation, capitals included, possible at some point (2026-12-13). Not scheduled yet.

## Phase 12 — Corporations (2026-12-13, Claude)
- **Content:** `content/corporations.json` holds seven sectors (oil and gas, green energy, technology, pharmaceuticals, defence, finance, agriculture) and 20 fictional corporations at start, with name parts for later ones. Each sector names the goods its corporations bid for, the faction it funds, one AI priority it lobbies (green, research, social, military, tax or subsidy) and its market as a share of GDP over time. Tunables are in `corporation` and `ai_corporation` (defines). Code is in `src/Meridian.Sim/Corporations/`.
- **Markets, not firms' books:**
  - a sector's market in a nation is GDP × the sector's share in that year;
  - each corporation's share there moves 5% a month toward competitiveness / (rivals + local firms), and foreign and domestic corporations together hold at most 60%;
  - competitiveness is √wealth, doubled at home, raised by a good relation, courting and national-champion backing, and cut by regulation;
  - local firms weigh 3 × √market, so corporations dominate small markets but not large ones. At weight 1 the median share was 21% and most states could be captured.
- **Money:** revenue is share × market, plus concession income. Profit is revenue × the sector margin (×1.3 in a cartel), with noise, minus overhead of 6% of wealth a year, so wealth levels off instead of compounding forever.
- **Influence** (0–100) settles at 100 × min(1, share / 0.3) × (0.25 + 0.6 × wealth / (wealth + 0.2 × GDP)): size counts only where the corporation holds a real share. Political corporations get ×1.3, regulated ones ×0.4. Without the share factor, size alone gave about 60 influence in every small nation and 90% of presences ended up regulated.
- **What influence does** (from 15 influence up):
  - lobbying: it shifts the host's AI priority for the sector (green bias, research, social, military, tax, subsidy), doubled by a captor;
  - campaign money: in nations with elections, it raises the vote weight of the faction that shares the sector's agenda (up to +50%), reset after each election;
  - media: it moves approval up or down with the corporation's relation to the government (at most 0.15 a month per corporation; at 0.3, one seed had 42 government changes in a decade).
- **Concessions:** deposits of a sector's goods are auctioned. Each corporation bids about two years of income (aggressive 1.2×, cautious 0.8×), scored by its relation with the government (a captor's bid counts 3×). The winner pays the treasury at once and keeps 30% of the deposit's value as income. A corporation stakes at most half its wealth on one bid: without that limit, new energy corporations bid themselves into bankruptcy year after year in one seed (128 bankruptcies and 26,000 awards by 2150). A concession is void when the province changes hands. AI nations award up to three per check, and isolationists award few.
- **Corporate actions:**
  - expanding into the largest markets that will have it;
  - market manipulation: withholding supplies (up to −3% output for 6 months) from a hostile government (relation ≤ −35) that depends on it;
  - PMCs that guard concessions in unstable or warring nations, cutting separatism there at a cost;
  - covert funding of insurgents for 2 years after an aggressive corporation is nationalized (separatism in the nation's resource provinces);
  - cartels of a sector's large players (+30% margin, −output in nations where they hold over 30% together). Each member may defect each month, which ends the cartel;
  - HQ relocation when relations with the home sour (≤ −45);
  - mergers when one corporation is at least 3× a rival's size (faster in crowded sectors; an AI's national champion is shielded);
  - crises: 3% a year; 15% of crises are collapses that wipe out 72–128% of wealth and halve market shares;
  - bankruptcy: below 25% of peak wealth while losing money for 12 months, or at once with debts beyond a tenth of the peak. Without collapses, no corporation ever went bankrupt;
  - new corporations: a sector below 2 corporations gets one a year from the largest economy without one, and occasionally a rising economy founds one (at most 30 in all).
- **Player and AI actions:**
  - court (0.2% of GDP): +relation, +share, +output from investment, and the corporation lobbies abroad for us for 2 years;
  - regulate: −influence and share, +stability (up to +0.3) and +legitimacy, −relation;
  - nationalize: we receive half a year of the local business's sales plus the concession fees it paid. Foreign investment shies away (−2% output for 5 years), the corporation is banned for 15 years, every corporation's relation falls, its home and the nations it sways think less of us, and its home may embargo us;
  - contract: money to the corporation and lobbying for us for a year;
  - national champion: a home corporation gets a subsidy of 0.1% of GDP a year, 1.5× competitiveness abroad, and lobbies for us everywhere it has influence.

  Lobbying abroad is a "Corporate lobbying" opinion modifier from every nation where the corporation holds influence toward its patron.
- **AI nations decide by leader traits:**
  - reformers, populists and environmentalists regulate the most influential corporation (influence ≥ 55 for a foreign one, ≥ 70 for any). Kleptocrats and industrialists rarely regulate, and the AI lifts regulation once influence falls below half the threshold. At first every presence over the line was regulated at each check, and 90% of presences ended up regulated; now there is one move per check;
  - populists and isolationists nationalize, and anyone nationalizes a corporation at relation ≤ −70;
  - globalists, technocrats, industrialists and reformers court;
  - industrialists and isolationists back champions;
  - hawks, kleptocrats and nations at war award contracts (defence firms first).
- **State capture:**
  - influence ≥ 75 in a state with legitimacy below 40 or stability below −1 captures it. The captor's lobbying doubles, its bids win, and the state never regulates or nationalizes it;
  - the state is released when influence falls below 55, or when legitimacy reaches 60 with stability above −1;
  - each state a corporation already holds raises the bar by 6, so no corporation can hold more than five states at once. Without that, one corporation held 8 states by 2050.
- **Speed:** the patron opinion modifiers are built once a month from a dictionary. A first version searched the modifier list for every pair and cost 0.28 s a month.
- **Player UI:** the corporations panel (`;`) has three tabs:
  - Corporations: share, influence, relation and status, with Court / Regulate / Deregulate / Nationalize / Contract / Champion;
  - Concessions: the bidding screen with the best bids and Award buttons, plus concessions in force;
  - World: the largest corporations, captures, cartels and news.

  The corporate influence map mode (`/`) colours each nation by its most influential corporation's sector, brighter with influence, tinted red when captured. Alerts warn of capture, capture risk, withheld supplies, covert funding and open bids.
- **Population sanity check (headless):** growth is now measured against the 1999 population of the land a nation holds at the end, not of its 1999 borders. In one seed Afghanistan conquered populated neighbours and "grew" 5.9×, while its own land grew 3.5× as in every other seed; conquest is not population growth.
- **Left for later:**
  - backing rival candidates and insurgencies in the same country (with Phase 13 espionage);
  - espionage against corporations (Phase 13);
  - technology licensing from a courted corporation;
  - concession terms in peace deals;
  - pharmaceutical profits from health crises (no pandemics yet).

