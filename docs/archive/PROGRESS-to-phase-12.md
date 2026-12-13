# Progress archive (Phases 0–12)

Full notes for completed phases, moved out of PROGRESS.md on 2026-12-13 to keep each session's reading short. Search it (`grep -n`) when you need a past detail; do not read it whole.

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

### Phase 3 — Population & core economy (2026-12-11)
- **Start data:** `content/startdata.json` holds 1999 World Bank population and GDP for all 194 nations and population per province (`tools/MapBuilder/build_startdata.py`).
- **Sim:**
  - Province population in three age cohorts (births, aging, deaths).
  - Three development tracks with drift, auto-invest and manual investment.
  - GDP by sector, calibrated to 1999.
  - National tiers.
  - Budget: taxes, five spending lines, administration and interest.
  - Treasury, debt, borrowing, credit rating and default.
  - Basic stability.
- **AI:** sets tax and spending each month and invests in development through auto-invest.
- **Commands:** `econ.set_budget`, `econ.set_auto_invest`, `econ.invest`. Commands now validate against the whole `Simulation`.
- **UI:**
  - Economy, Development and Population map modes (Y, U, P).
  - Budget panel (F) with sliders, last month's income and spending, debt and rating, and auto-invest.
  - Province panel with population, GDP, development levels and +1 investment buttons.
  - Top bar: treasury, GDP, population, stability, debt (rating) and tier, each with a breakdown or explanation.
  - Economy alerts.
  - Ledger with economy columns.
- **Headless:** the observer report gains an `economy` block. `--sanity` checks reports across seeds, and `observe.sh` runs it.
- `HeartbeatSystem` was removed.

**Definition of done, verified:**
- `dotnet test`: 111/111 pass. New tests:
  - 1999 GDP and population match the start data, and world population is 5.9–6.2 bn;
  - the budget changes net worth exactly by the balance;
  - unpayable debt causes a default with haircut and rating D, then austerity with no borrowing;
  - population and development stay finite and non-negative for 10 years;
  - poor nations grow faster than rich ones, and rich nations still grow;
  - rich nations age;
  - tier thresholds work, and Automated is unreachable;
  - the stability breakdown sums to the target;
  - the AI raises taxes in deficit and invests in surplus;
  - the AI leaves the player's budget alone;
  - `set_budget` validation;
  - investing raises a level and costs money; foreign provinces and unaffordable levels are rejected;
  - auto-invest spends the fund;
  - the economy survives save/load (same hash and same future);
  - seeds diverge;
  - the snapshot exposes the player's economy and investment costs for exactly the owned provinces;
  - the ledger has economy columns.
  - The existing determinism tests (seeds 1–5 at 1 and 10 years) and save/load tests now cover the economy.
- **Observer to 2050, seeds 1–5:** no exceptions. Each run takes about 2 s. Sanity checks pass on every seed:
  - population 6.08 → 9.04 bn, and no country is negative or grows more than 5× (unless under 1 m people);
  - mean tier 0.64 → ~1.60, with the Developing count falling from 116 to about 30;
  - no nation is bankrupt in any seed (0–1 nations are in default at a time).
  - World GDP grows from $32.8 tn to $134–146 tn in 1999 dollars (2.8–3.0% a year).
- **Full 1999→2200 run:** 7.2 s, stable.
- **Bench (`--enforce`, now enforced):** every budget is met with large margins.
  - Monthly pulse: 5.4 ms (budget 150).
  - One game year: 0.065 s (budget 5).
  - Projected full run: 0.22 min (budget 20).
  - Snapshot: 0.03 ms (budget 2); monthly snapshot: 0.75 ms (budget 20).
  - Speed 5: 3.0 s per year (budget 60).
- **Client:** screenshots in `docs/screenshots/phase3_*.png`:
  - budget panel and stability breakdown;
  - Economy map mode in 2009;
  - Development mode over Europe.

**Notes:**
- Growth has no long-run ceiling: by 2160 every nation is post-industrial (see DECISIONS). The brakes arrive with later systems.
- There is no migration yet, so rich countries shrink slowly (the USA falls to 265 m by 2050). Migration is a §6 item for a later phase.

### Phase 4 — Resources & trade (2026-12-11)
- **Built:** 13 goods, 699 deposits, a monthly world market with prices, allocation over routes, agreements, chokepoints, shortages and GDP effects; trade AI; resources map mode; trade panel; shortage and dependency alerts. Design notes are in DECISIONS.
- **Tests:** 129 pass (17 trade tests and a runner snapshot test are new), covering:
  - the start matches 1999 data exactly (GDP and world output);
  - deposits are valid and placed near their hints;
  - prices rise under shortage and stay in bounds;
  - agreements give partners priority, respect slots and are never made with rivals;
  - AI nations never sign with the player;
  - routes go through Suez and Hormuz where they should;
  - shortages cut output and food shortages lower stability;
  - mine expansion costs money and adds capacity;
  - long-run adaptation;
  - the energy transition curve;
  - commands validate;
  - save/load round-trips with trade state.
- **Observer to 2050, seeds 1–5:** sanity passes on every seed (population, tiers, prices in bounds, prices not stuck at the ceiling).
  - Oil demand peaks in 2031–2033 in 5/5 seeds and falls to about 1,050 units by 2050.
  - About 820 agreements by 2050.
  - 2050 price indices: oil 0.86, gas 0.93, uranium 1.4–1.6, lithium 1.15–1.35, cobalt 1.35–1.4; most others about 1.05.
  - World GDP: $134–147 tn.
- **Full 1999→2200 run:** 53 s, stable. Prices settle at about 1.6× base for the transition minerals, with unmet demand under 0.5%.
- **Bench (`--enforce`):** every budget is met.
  - Monthly pulse: 18 ms (budget 150).
  - One game year: 0.22 s (budget 5).
  - Projected full run: 0.73 min (budget 20).
  - Monthly snapshot: 2.3 ms (budget 20).
  - Speed 5: 3.0 s per year (budget 60).
- **Client:** screenshots in `docs/screenshots/phase4_*.png`:
  - trade panel (agreements and world market);
  - resources map (oil, and all goods over the Middle East).

**Notes:**
- Trade value is goods only (services trade is not modelled), so "trade is 3% of GDP" for a big importer reads low next to real figures.
- Rivals are a distance-and-size stub until diplomacy.

### Phase 5 — Technology (2026-12-12)
- **Built:** 95 technologies in 6 branches (energy 17, military 16, digital 16, biotech 16, industry 15, space 15) anchored 1965–2195; 4 eras; research points from research spending and human capital; anchor-year cost (ahead dearer, behind cheaper, catch-up by world adoption); licences, gifts; 4 world projects; tech AI; the Automated tier gated on AI workforce; the energy transition now comes from research. Client: tech panel (K / top bar "Tech"), Technology map mode (J), Era and Techs ledger columns, research top bar item, tech/era/project alerts and outliner sections. Design notes are in DECISIONS.
- **Tests:** 144 pass (14 tech tests and a runner snapshot test are new), covering:
  - the catalog (branches, eras, projects, prerequisites anchored no later than the tech);
  - rich nations start with more techs, and 1999 output is unchanged by tech effects;
  - cost ahead / behind / catch-up;
  - research follows spending, nations research and reach the AI Age;
  - the player's chosen target is researched, then the branch returns to automatic;
  - licences move money and refuse rivals and military techs; gifts need knowledge, prerequisites and no rivalry;
  - projects: start, join, contributions, completion, grants, flags, leaving abandons an empty project;
  - the Automated tier needs AI workforce;
  - commands validate; the AI uses licences, gifts and projects;
  - save/load round-trips with tech state (same hash, same future, derived effects rebuilt).
- **Observer to 2150, seeds 1–5** (`scripts/observe.sh` now defaults to 2150 for the era checks): sanity passes on every seed.
  - Eras first reached: AI Age 2024–2027, Automation & Fusion 2062–2065, Orbital 2107–2111. Leader and median are both in the Orbital Age by 2100–2150 (gap 0).
  - By 2150 the leader knows 84–85 techs and the median 83 (the rest are anchored after 2150). The poorest nations know 23–56.
  - Acquired per run: about 12,000 by research, 46–90 by licence, 2,200–2,900 by gift, 47–69 by project grant.
  - World projects: vaccine platform 2011–2021, fusion 2054–2067, geoengineering 2059–2070, space elevator 2077–2099; 45–78 members each.
  - Oil demand peaks 2032–2036 (5/5 seeds, now tech-driven) and falls to 740–800 units by 2150. Population 10.3–10.4 bn.
- **Full 1999→2200 run (seed 2):** stable; leader 92 techs, median 90, min 68. Oil demand creeps back to about 1,000 units by 2200 (the transition saturates while GDP keeps growing).
- **Bench (`--enforce`):** every budget is met. Monthly pulse 22.6 ms (budget 150); one game year 0.27 s (budget 5); projected full run 0.91 min (budget 20); monthly snapshot 2.8 ms (budget 20); speed 5 3.0 s per year (budget 60).
- **Client:** screenshots in `docs/screenshots/phase5_*.png`: the tech panel (research tab), world projects, and the Technology map mode.

**Notes:**
- A player who never touches the research budget falls behind the AI, which raises research spending by personality: in 2023 the player-led largest economy was 8 years behind the calendar. The research alert and the panel say so; check the pacing in the playtest.
- Military techs are stored with their effects (by unit kind) but nothing uses them until the war phases.

### Phase 5b — Energy (2026-12-12)
- **Built:** electricity for every nation, at the owner's request. Demand follows GDP, efficiency, electrification and AI/data-centre techs. Nine plant types are dispatched monthly, with fuel burn feeding the trade market. Price = capital + fuel + imports − exports, with a scarcity premium and an optional subsidy. Price and blackouts feed sector output and stability. Subsidies and public plants are budget lines. Wind and solar get cheaper with learning. Private investors build on cost; an energy AI sets subsidies, plant policy, public builds and power links. Power links trade spare power between neighbours. Client: energy panel (N / top bar "Energy") with Overview, Plants (build, ban/favour), Links and Subsidy tabs; Power map mode (V); "Power" top bar item with a price breakdown; blackout/reserve/price/subsidy alerts; a "Power plants" outliner section. Design notes are in DECISIONS.
- **Tests:** 158 pass (14 energy tests are new), covering:
  - the catalog and the 1999 world total;
  - a neutral start (factors 1, no blackouts, price index 1) that stays close to 1999 for six months;
  - learning and the cost floor;
  - AI techs raising demand;
  - public plants charged monthly and then running;
  - subsidies costing money and lifting stability;
  - lost plants causing blackouts;
  - bans retiring the fleet;
  - link rules (neighbour, rivals, undersea transmission), and links opening and carrying power;
  - the AI over 30 years, commands, and save/load.
- **Observer to 2150, seeds 1–5:** sanity passes on every seed.
  - World electricity: 26,700–27,700 TWh in 2023, about 90,000 in 2060, about 600,000 in 2150.
  - Wind and solar: 38–43% in 2050.
  - Blackouts: at most 1% of nations in any year.
  - Average price index 1.0–1.2 (≈ $40–49/MWh).
  - 2150 mix: solar 33–48%, gas 20–29%, nuclear 3–27%, fusion 0–40%.
  - Oil demand still peaks in 2032–2035. GDP and population are essentially unchanged from Phase 5 (2.26–2.40 quadrillion $, 10.4–10.5 bn).
- **Bench (`--enforce`):** every budget is met. Monthly pulse 27.3 ms (budget 150), one game year 0.33 s, projected full run 1.1 min, monthly snapshot 3.2 ms.
- **Client:** screenshots in `docs/screenshots/phase5b_*.png`: the energy panel (overview, plants, links) and the Power map with the price tooltip.

**Notes:**
- No carbon price yet, so gas stays the cheapest firm (backup) power and 2150 emissions are high (50–80 Gt/yr). The climate phase should add one; fusion only wins where it is already built.
- At 1280×720 the top bar runs out of room: Stability, Research and Power are cut off (hover still works on what shows). It needs a compact layout pass.

### Phase 6 — Government, leaders & internal politics (2026-12-12)
- **Built:**
  - Five government types and three economic models, with effects relative to 1999.
  - Leaders with traits, agendas, ageing and death; 4–7 factions per nation, with influence, satisfaction and timed demands.
  - Approval, legitimacy and media control; elections with parties and coalitions; coups, democratic backsliding, revolutions, collapse and transitional rule; reforms; five-year plans.
  - Separatism by province, and independence that creates new nations; migration and immigration policy.
  - Politics AI: grants demands, sets media and immigration, reforms, sets plans. Leader traits bias the economy, trade and energy AIs.
  - Client: politics panel (I / top bar "Politics") with Overview, Factions, Elections, Government and World tabs; Government (M) and Separatism (B) map modes; an "approval" top bar item; demand, protest, election, coup, revolution, separatism and agenda alerts; an "Agenda and demands" outliner section; politics in the province panel.
  - Energy fix: the electricity price is capped at 5× its 1999 level, after a blackout in a tiny nation sent the price index to 1e50.
- **Tests:** 168 pass (10 politics tests are new), covering:
  - start governments, factions and leaders;
  - elections on schedule;
  - coups and chaos;
  - secession (runs and saves);
  - closed borders;
  - the AI granting demands;
  - commands (reform, theocracy council);
  - five-year plans;
  - backslide risk;
  - snapshots.
- **Observer to 2150, seeds 1–5:** sanity passes on every seed.
  - Elections are on schedule (about 4,100 per run, none late).
  - Government changes per decade: 10–33.
  - New nations by 2100: 2–6 (4–11 by 2150).
  - 2150 mix: 134–159 democracies and 41–60 autocracies, with about 110 reforms, 80–115 coups and 70–80 backslides per run.
  - Energy price index 0.94–1.16. Other figures are essentially unchanged from Phase 5b.
- **Bench (`--enforce`):** every budget is met. Monthly pulse 25.5 ms, one game year 0.31 s, projected full run 1.0 min, monthly snapshot 3.2 ms.
- **Client:** screenshots in `docs/screenshots/phase6_*.png`: the politics panel, the Government map (2039) and the Separatism map.

**Notes:**
- Revolutions are rare (2–3 per run): the approval/stability conditions seldom hold because the economy AI keeps stability up. Coups, backsliding and reforms carry most change.
- Separatists cannot fight until wars exist (Phase 7+); independence is a chance roll after a long rebellion.

### Phase 7 — Diplomacy core (2026-12-12)
- **Built:**
  - Opinion between every pair of nations, computed from history, blocs, treaties, trade, rivals, government and fading modifiers, with a breakdown in every tooltip.
  - Influence points (income from economic weight, Council seats, bloc leadership and rivals; upkeep for envoys and guarantees).
  - Treaties: alliances, non-aggression pacts, guarantees, military access and research agreements; envoys, insults and up to 3 rivals.
  - 18 blocs generated from 1999 equivalents (alliances, economic unions with a common market, regional organisations): applications put to a members' vote, leaving, expulsion, democracy-only rules, founding new blocs.
  - The International Council: 5 permanent seats with a veto; condemnations, sanctions (an embargo by the yes voters plus an output penalty), lifting sanctions, recognising breakaways and new seats, decided twice a year by interest-based votes.
  - Breakaway nations start unrecognised until half the world (or the Council) recognises them.
  - Diplomacy AI: picks rivals, forms alliances against shared threats, guarantees and signs treaties, sends envoys, uses the Council, joins/leaves/founds blocs and invites the player. The trade AI now weighs opinion.
  - Client: diplomacy panel (H / top bar "Diplomacy") with Nations, Relations, Offers, Blocs, Council (voting) and World tabs; Opinion, Relations and Blocs map modes (Z steps through them); an "Influence" top bar item; offer, Council, sanction, recognition and bloc-rule alerts; a "Diplomacy" outliner section; blocs and opinion in the province panel. Client flag `--diplomacy [TAB]`.
- **Tests:** 181 pass (13 diplomacy tests are new), covering:
  - start blocs, treaties and the Council;
  - opinion breakdowns and the clamp;
  - signing, cancelling and resentment;
  - acceptance and offers to the player;
  - envoys;
  - bloc admission, leaving, the democracy rule and dissolution;
  - founding blocs;
  - the player's veto, and sanctions embargoing trade;
  - recognition of a breakaway;
  - the AI forming alliances, picking rivals and using the Council;
  - command validation;
  - save/load;
  - snapshots.
- **Observer to 2150, seeds 1–5:** sanity passes on every seed.
  - All 18 of the 1999 blocs survive to 2150; 7–13 new blocs are founded per run.
  - The Council decides 3–27 resolutions per decade (75–103 passed, 66–88 vetoed per run).
  - Average opinion 7–9; 112–118 alliances, ~250 non-aggression pacts, ~95 guarantees and ~290 research agreements signed per run; ~10 rival changes and ~30 insults a year.
  - Politics figures are in line with Phase 6 (300–325 government changes per run).
- **Bench (`--enforce`):** every budget is met. Monthly pulse 59 ms (was 25.5 ms: the diplomacy AI is now the costliest system), one game year 0.71 s, projected full run 2.4 min, monthly snapshot 10.3 ms.
- **Client:** screenshots in `docs/screenshots/phase7_*.png`: the Nations, Relations, Blocs and Council tabs, and the Opinion, Relations and Blocs maps.

**Notes:**
- Alliances, guarantees and access have no military effect until wars exist (Phase 8).
- The diplomacy AI costs about 0.5 s per game year; if later phases need the budget, cache acceptance and opinion per quarter.
- Vetoes are frequent (about half of the decisions): permanent members shield their friends.

### Phase 8 — Land war & peace (2026-12-12)
- **Content:** `content/military.json`: 6 unit types with tech generations, terrain and climate effects, 4 casus belli, 6 peace terms, 6 general traits, and the 1999 Eritrea–Ethiopia war. New `military` / `ai_military` defines sections; `gdp.occupied_output`. Details and every number are in DECISIONS (Phase 8).
- **Sim (`src/Meridian.Sim/Military/`):**
  - armies of units with strength and morale; recruitment (money, manpower, 90 days' training) funded by the military slider;
  - A* movement with access rules; supply limits and attrition;
  - EU4-style hourly combat (dice every 6 hours, front and back line, generals, terrain, retreat);
  - occupation by control, occupied output at 50%, resistance and revolts;
  - war declaration with casus belli and calls to arms; warscore from occupation, battles and the war goal; war exhaustion;
  - peace deals (provinces, reparations, disarmament, leave alliances, regime change, humiliation, white peace) with truces and aggressive expansion;
  - military AI: recruits to budget, guards threatened borders, fights, declares war under world tension and makes peace.
- **Client:**
  - army markers (click to select, right-click to march, route shown);
  - army and war panel on G: Armies, Recruit, Generals, Wars with the peace deal screen, Declare war, World;
  - Supply map mode (period key); occupied provinces striped in the occupier's colour; Army button in the top bar.
- **Headless:** a `war` report section (series, wars per decade, outcomes, longest war, top-3 province share) and sanity checks: 5–25 wars every decade, no war over 15 years in more than 10% of seeds, the top 3 nations hold at most 50% of provinces in 2100.

**Definition of done, verified:**
- **`dotnet test`:** 195/195 pass. 12 new military tests cover:
  - starting armies and the war under way;
  - save/load round-trip with armies and wars;
  - war determinism;
  - battles resolving with a retreat;
  - occupation flipping control and raising warscore;
  - calls to arms;
  - peace ceding a province with a truce and aggressive expansion, and capitals refused;
  - disarmament capping the budget;
  - the AI staying within budget;
  - recruits training and joining at the capital;
  - command validation;
  - the presentation snapshot.
- **`scripts/observe.sh`** (5 seeds to 2150, now run in parallel): every sanity check passes.
  - 165–218 wars per seed, 5–21 per decade; the longest lasts 10.1 years.
  - 60–194 provinces ceded per seed; the top-3 province share stays at 0.25–0.27 (0.26 at the start).
  - 830–1,220 units in 220–260 armies in 2150.
  - 13–40 government changes per decade (a lost war can bring a government down).
- **`scripts/bench.sh 10 --enforce`:** all budgets met. Daily tick 0.63 ms, monthly pulse 62 ms, one game year 0.97 s, projected full run 3.3 min, monthly snapshot 10.7 ms.
- **Client:** screenshots `docs/screenshots/phase8_*.png`: the occupation stripes and markers, the Wars tab with the peace deal screen, the Armies tab, the World tab after ten years, and the Supply map.

**Notes:**
- No navy, air or naval transport yet (Phase 9): overseas allies wait at home.
- Separatist rebels still have no armies.
- Many wars end in a white peace: the AI settles even, slow wars after 3 years.

### Phase 9 — Navy (2026-12-12)
- **Content:** five ship types in `content/military.json` (carrier, destroyer, submarine, transport, patrol) with tech generations; new `naval` and `ai_naval` defines sections; `gdp.blockaded_output`. Details and every number are in DECISIONS (Phase 9).
- **Sim (`src/Meridian.Sim/Military/Naval.cs`, `NavalAi.cs`):**
  - navy budget from 30% of military spending; ships built at the home port;
  - fleets sailing between sea zones on shortest routes; daily sea battles with retreat and sinkings;
  - monthly blockades of enemy coasts (output −15%, trade cut, warscore, war exhaustion) and of chokepoints (enemy trade through them stops);
  - abstract transport capacity: armies cross the sea and land (−40% for a week), and enemy fleets can catch them at sea;
  - carrier air support for coastal land battles;
  - naval AI: builds to budget, guards trade chokepoints in peace, attacks or blockades in war, makes landings and fights overseas wars within 5,000 km.
- **Client:** fleet diamonds with ship counts (a dot marks carriers), blockade rings, fleet routes, and armies at sea in blue. Click a fleet to select it; right-click a sea zone to sail there. New Navy tab in the army panel (G): build, split, merge, halt, go home. Alerts for blockades and an underfunded navy.
- **Headless:** navy series (fleets, ships, sea battles, sinkings, landings, interceptions, blockade months), top navies, and sanity checks: at least 30 navies, and by 2100 every seed has had sinkings, landings and blockades.
- **Tuning:** world tension is now squared (floor 0.1) and the defeat fall chance drops to 0.15. Overseas wars had pushed late decades to 27–30 wars and up to 44 government changes.

**Definition of done, verified:**
- **`dotnet test`:** 209/209 pass. 14 new naval tests cover:
  - starting navies (none for landlocked nations);
  - sea routes across the oceans;
  - fleets following orders;
  - sea battles with sinkings and retreat;
  - blockades cutting output and trade;
  - chokepoint closure;
  - an army crossing to Cuba and landing;
  - too few transports;
  - interception at sea;
  - carrier support;
  - shipbuilding;
  - the AI's navy budget;
  - save/load with an army mid-crossing to Hawaii;
  - the presentation snapshot.
- **`scripts/observe.sh`** (5 seeds to 2150): every sanity check passes.
  - 85–93 navies, 660–800 ships in 2150.
  - 210–380 ships sunk, 69–361 landings and 836–1,266 blockade-months per seed.
  - 184–244 wars per seed, 8–24 per decade; the longest lasts 10.1 years; the top-3 province share is 0.25–0.26.
  - 14–33 government changes per decade.
- **`scripts/bench.sh 10 --enforce`:** all budgets met. Daily tick 0.66 ms, monthly pulse 72 ms, one game year 1.1 s, projected full run 3.7 min, monthly snapshot 12.2 ms.
- **Client:** screenshots `docs/screenshots/phase9_navy_tab.png` (the UK's Navy tab, with the 1st Fleet selected in the English Channel) and `phase9_fleets_map.png` (fleet markers in 2007).

**Notes:**
- Transports are capacity, not escorted ships; no ports, naval bases, mines or shore bombardment yet.
- At world zoom only our own fleets are clearly visible.

### Phase 10 — Air force and drones (2026-12-12)
- **Content:** five air types in `content/military.json` (fighter, close air support, bomber, transport, drone) with tech generations; anti-air values on land units; new `air` and `ai_air` defines sections. Details and every number are in DECISIONS (Phase 10).
- **Sim (`src/Meridian.Sim/Military/Air.cs`, `AirAi.cs`):**
  - air budget from 20% of military spending; squadrons built at the capital and grouped into wings;
  - missions over the 64 map regions within range: superiority, CAS, interdiction, bombing, air supply and drone attachment;
  - daily air battles setting superiority, with anti-air from land units;
  - superiority and CAS feed land battles, interdiction slows enemy armies, transports raise supply limits;
  - monthly strategic bombing cuts output and supply and adds war exhaustion;
  - drones are strong with an army under fighter cover, but cut down when unescorted or left behind;
  - air AI: builds to budget (drones only from the first drone tech), patrols at home in peace, and at war contests the fronts, bombs enemy capitals once it holds the air and attaches drones to its biggest armies.
- **Client:**
  - Air tab in the army panel (G): wings, missions with range checks, drone attachment, build and hangar;
  - air map mode (comma key): our superiority by region and bomb damage;
  - wing triangles on the map (shown only); right-click a province with a wing selected (from the Air tab) to aim it;
  - alerts for bombing and an underfunded air force.
- **Headless:** air series (wings, squadrons, drones, air war days, losses, bombing, drone days), top air forces, and sanity checks: at least 40 air forces, and by 2100 every seed has had air war, losses, bombing and drones with armies.
- **Tuning:** see "Justified and merging wars" below, which replaced a short-lived yearly cap on wars.

**Definition of done, verified:**
- **`dotnet test`:** 221/221 pass. 12 new air tests cover:
  - starting air forces on patrol;
  - fighters winning the sky and adding warscore;
  - superiority and CAS in land battles;
  - **an unescorted drone stack losing heavily against an army** while escorted drones survive (roadmap test);
  - bombing and recovery;
  - interdiction and air supply;
  - order validation and rebasing;
  - drones left behind by a lost army;
  - building squadrons;
  - the AI's air budget;
  - save/load mid air war;
  - the presentation snapshot.
- **`scripts/observe.sh`** (5 seeds to 2150): every sanity check passes.
  - 111–124 air forces with 477–755 squadrons in 2150, about 45% of them drones; India and China lead.
  - 480–1,620 aircraft and 550–860 drone squadrons lost per seed, and 245–362 months with bombing.
  - 184–220 wars per seed, 7–19 per decade, and 10–36 government changes per decade.
  - 89–97 navies; the top-3 province share is 0.26.
- **`scripts/bench.sh 10 --enforce`:** all budgets met. Daily tick 0.82 ms, monthly pulse 65 ms, one game year 1.06 s, projected full run 3.6 min, monthly snapshot 12.5 ms.
- **Client:** screenshots `docs/screenshots/phase10_air_tab.png` (the UK's Air tab, with the 1st Air Wing on patrol) and `phase10_air_map.png` (Ethiopia's air superiority over the Horn of Africa, with its wing at the capital).

**Notes:**
- No airbase capacity, missiles, paratroopers or reconnaissance reveal yet. Air combat is daily, not hourly.
- Late-game drone forces are large: drones become about half of all squadrons once swarm tech arrives.

### Phase 12 — Corporations (2026-12-13)
- **Content:** `content/corporations.json` has 7 sectors and 20 fictional corporations, plus name parts for new ones. Tunables are in `corporation` / `ai_corporation` (defines).
- **Sim (`src/Meridian.Sim/Corporations/`):**
  - market share and influence per nation;
  - money: revenue, margins, overhead, crises and collapses;
  - influence turns into lobbying (AI priorities), election funding (faction vote weight) and media (approval);
  - concessions auctioned to the best bid;
  - market manipulation, PMCs, covert insurgent funding after a nationalization, cartels with defections, HQ relocation;
  - mergers, bankruptcy, new corporations;
  - state capture of weak states (each held state raises the bar).
- **Actions** for the player and the AI: court, regulate, nationalize, contract, national champion, award concession (`corporation.*` commands).
- **AI:**
  - corporations expand into big markets and squeeze hostile governments;
  - AI nations award concessions, and court, regulate, nationalize, contract or back champions by leader traits; a captured state does its captor's bidding.
- **Client:**
  - the corporations panel (`;`) with Corporations, Concessions (the bidding screen) and World tabs;
  - the corporate influence map mode (`/`);
  - alerts for capture, capture risk, withheld supplies, covert funding and open bids;
  - an outliner section;
  - client arg `--corporations [TAB]`.
- **Headless:**
  - a corporations series and summary line;
  - sanity checks: at least one merger or bankruptcy in every 50 years; no corporation holds more than 5 captured states by 2100, failing in at most 20% of seeds.

**Definition of done, verified:**
- **`dotnet test`:** 258/258 pass, including 11 new corporation tests:
  - the starting corporations and market caps;
  - concessions paying the treasury, and being voided when land changes hands;
  - courting, regulation, contracts and national champions;
  - nationalization and its fallout;
  - capture and release, and capture getting harder for each held state;
  - mergers, bankruptcy and new corporations;
  - lobbying;
  - the AI in a normal game;
  - player commands and the presentation;
  - save/load with corporate state.
- **`scripts/observe.sh`** (5 seeds to 2150): every sanity check passes.
  - Per seed: 15–22 mergers and 2–6 bankruptcies; 20–35 corporations founded; 22–27 state captures in all, at most 3 held by one corporation by 2100; 142–159 nationalizations; 789–874 concessions awarded.
  - 7–20 wars and 12–40 government changes per decade.
- **`scripts/bench.sh 10 --enforce`:** all budgets met. Daily tick 0.80 ms, monthly pulse 104 ms (79 ms before this phase), projected full run 5.1 min, monthly snapshot 15.8 ms.
- **Client screenshots:**
  - `docs/screenshots/phase12_corporations.png`: the United States' corporations tab;
  - `phase12_concessions.png`: Nigeria's bidding screen, with oil and gas bids;
  - `phase12_influence_map.png`: the corporate influence map mode.

**Notes:**
- The sanity check on population growth now counts only the land a nation holds, so conquest no longer counts as growth (DECISIONS, Phase 12).
- Nationalizations are frequent (about one a year worldwide). Nobody has relocated a headquarters yet: home governments rarely sour that far.

### Phase 11 — Modern brakes (2026-12-13)
- **Sim (`src/Meridian.Sim/Military/Brakes.cs`, tunables in `brakes` / `ai_brakes`):**
  - **recognition:** land taken in a peace deal from a nation that is not its core owner stays unrecognized (90% output) until world opinion accepts it, slower under sanctions, at most 25 years;
  - **sanctions:** trade embargo, asset freeze and banking cutoff by any nation, weighted by its share of world GDP; the reserve currency holder (largest economy) counts double; up to 25% of the target's output;
  - **coalitions:** regional and defensive; nations alarmed by a conqueror's aggressive expansion band together (3 or more) and join any war it starts;
  - **insurgency:** unrecognized or occupied land under a low-legitimacy holder breeds insurgents that cut output and drain manpower (capped at 2% of the pool a month).
- **AI:** sanctions aggressors it dislikes (embargo, then freeze, then banking cutoff), lifts sanctions when the target stops being an aggressor, joins and leaves coalitions, and weighs sanction risk and coalitions before declaring war.
- **Client:**
  - a Sanctions tab in the army panel (G, last tab): coalitions with Join/Leave, sanctions in force with Lift, unrecognized annexations with recognition and insurgency;
  - Embargo / Asset freeze / Banking cutoff buttons per nation in Declare war;
  - alerts for sanctions on us, a coalition against us, and insurgency;
  - map: a white diamond on unrecognized provinces, a purple dot on insurgent ones;
  - client arg `--aggressor` (our nation annexes most of three neighbours).
- **Headless:** brakes series and summary line, and the scripted aggressor scenario run on a fresh game per seed.

**Definition of done, verified:**
- **`dotnet test`:** 247/247 pass, including 10 new brakes tests:
  - the scripted conqueror is sanctioned and faces a coalition (3 seeds);
  - recognition of annexed land, and land returned to its core owner;
  - sanctions cut trade and output, and the reserve holder weighs most;
  - coalition members join the aggressor's wars;
  - insurgency under low legitimacy;
  - player commands and the presentation;
  - the AI sanctioning in a normal game;
  - save/load with brakes state.
- **`scripts/observe.sh`** (5 seeds to 2150): every sanity check passes.
  - Aggressor scenario: 5/5 seeds. The coalition forms in the first month; sanctions follow after 31–486 days.
  - Per seed: 126–272 sanctions imposed, 2–10 coalitions, 48–99 provinces recognized.
  - 6–20 wars and 13–37 government changes per decade.
- **`scripts/bench.sh 10 --enforce`:** all budgets met. Daily tick 0.82 ms, monthly pulse 79 ms, projected full run 4.1 min, monthly snapshot 14.2 ms.
- **Client:** screenshots `docs/screenshots/phase11_sanctions_tab.png` (Russia after annexing most of three neighbours: a 44-nation coalition, sanctions costing 25% of output) and `phase11_annexations_map.png` (unrecognized Russian annexations marked).

**Notes:**
- The scenario's France takes only small neighbours, because its big neighbours are allies through blocs. That is why sanctions can take more than a year to come.
- Capitals are never taken. You asked for full annexation to become possible later; it is in DECISIONS under Phase 11, "Left for later".

### Phase 10b — Conflicts below war (2026-12-12, owner request)
- **Sim (`src/Meridian.Sim/Military/Conflicts.cs`):**
  - undeclared border conflicts over up to 4 of the target's border provinces;
  - fought monthly by committed land and air power (drones count double);
  - casualties come out of manpower, with a little war exhaustion, and contested provinces produce 90%;
  - no allies, no warscore, no land taken.
- **Ends:**
  - a ceasefire at ±60 score, after 36 months, or by agreement; it blocks new conflicts for 3 years;
  - or escalation to formal war, which carries half the score into the war. Heavy losses force a decision: the side with a justified cause declares, otherwise a ceasefire.
- **AI:** grievances short of war start conflicts with weaker-or-equal neighbours. A side escalates when justified, winning and strong; a losing side offers a ceasefire.
- **Client:**
  - a "Border conflict" button in Declare war;
  - conflicts in the Wars tab (Escalate to war, Offer ceasefire) and in the World tab;
  - alerts;
  - orange crosses on contested provinces;
  - client arg `--start-conflict NATION`.
- **Headless:** conflict series and a sanity check that conflicts outnumber wars and only 5–60% escalate.

**Definition of done, verified:**
- **`dotnet test`:** 237/237 pass, including 10 new conflict tests:
  - a conflict stays limited (no war, no allies, no land change);
  - escalation keeps the sides and carries the score;
  - heavy losses escalate only with a justified cause;
  - ceasefires by score and by stalemate, and the ceasefire holding;
  - contested output;
  - player commands and AI acceptance;
  - the presentation;
  - the AI fighting conflicts;
  - save/load mid-conflict.
- **`scripts/observe.sh`** (5 seeds to 2150): every sanity check passes.
  - 290–460 conflicts per seed against 173–254 wars, with 33–39% of conflicts escalating;
  - 5–23 wars and 11–40 government changes per decade.
- **`scripts/bench.sh 10 --enforce`:** all budgets met. Daily tick 0.78 ms, monthly pulse 78 ms, projected full run 4.1 min, monthly snapshot 14.3 ms.
- **Client:** screenshots `docs/screenshots/phase10b_conflict_tab.png` (India's Wars tab with the Indian–Pakistani Border Conflict) and `phase10b_conflict_map.png` (contested Pakistani border provinces marked).

**Notes:**
- No proxy conflicts, non-neighbour strike campaigns or AI ceasefire offers to the player yet (see DECISIONS).
- 33–39% escalation is on the high side of "only some". Most escalations are justified wars the AI would have fought anyway, now preceded by a conflict.

### Justified and merging wars (2026-12-12, owner request)
- **No yearly cap:** the AI declares with its most justified casus belli. Justified wars (claims, Council sanctions, deep rivalries) can always be declared; a world already at war slows them down to 0.3×, never to zero. Wars without cause need quiet times.
- **Joining:** declaring war on a nation that is already at war joins that war on the other side.
- **Merging:** wars whose factions overlap (a shared participant, allies or bloc partners on matching sides) merge into one, up to 12 participants, if nobody would end up on both sides. A merged war counts as one war.
- **Tests:** a politics test now holds China's regime steady, so a chance coup no longer cuts its 5-year plan short.
- **Sanity changes:**
  - the war floor drops to 3 a decade, because wars are now distinct conflicts;
  - the oil peak window opens at 2025 instead of 2030.
  
  Details are in DECISIONS.
- **Conflicts below war** are planned as their own Phase 10b (ROADMAP).

**Definition of done, verified:**
- **`dotnet test`:** 227/227 pass, including 6 new war tests:
  - justification scores;
  - joining a war;
  - merging over a shared enemy;
  - no merge that would put a nation on both sides;
  - the size limit;
  - justified wars still possible at peak tension.
- **`scripts/observe.sh`** (5 seeds to 2150): every sanity check passes.
  - 4–16 wars per decade (139–164 per seed);
  - 117–143 merges per seed;
  - 12–38 government changes per decade.
- **`scripts/bench.sh 10 --enforce`:** all budgets met. Daily tick 0.72 ms, monthly pulse 68 ms, projected full run 3.6 min, monthly snapshot 11.2 ms.

### Real country names (2026-12-12, owner request)
- Countries now show their real 1999 names and adjectives; all other names stay fictional. CLAUDE.md rule 6 is updated to match.
- Tests: 181 pass (the "no real country names" test now checks the real names instead). A seed 2 run to 2100 is unaffected. Screenshot: `docs/screenshots/real_names_europe.png`.

### Typed rivals (2026-12-12, owner request)
- Each nation now has a military, an economic and a technology rival, picked by different rules and with different effects (arms race, trade penalty, tech race and research blocks). See DECISIONS. The diplomacy panel shows the kind of each rival and has a Declare/Drop row per kind.
- Screenshot: `docs/screenshots/rival_kinds.png` (USA: China military, Japan economic, UK technology).
- Runner catch-up raised to 20 days so speed 5 keeps its 120 days/s with the heavier monthly pulse.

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
6. **Map modes:** cycle Q E R T C (press C again for continents; G opened regions until Phase 8). Are the region and continent groupings useful to see?
7. **Responsiveness:** with the sim at speed 5, panning and zooming should stay smooth (the sim is on its own thread now).

### Phase 3
1. **Play a rich and a poor nation** (e.g. the big Western European one and a Sahel nation). Open the budget (F). Do the numbers feel plausible (tax ~30% of GDP for rich nations, ~15–20% for poor ones)?
2. **Push the sliders:** raise taxes well above the norm and watch stability's tooltip. Cut social spending below needs. Run a large deficit until the debt alerts fire. Can you make the country default, and does that feel punishing enough?
3. **Investment:** click one of your provinces and buy +1 levels. Are the costs sensible relative to your treasury? Turn auto-invest off and see the "development money waiting" alert.
4. **Map modes Y/U/P:** do the economy, development and population maps look like the real world in 1999 and evolve sensibly as you run to 2050?
5. **Pacing:** run an observer game to 2050 at speed 5. Do China and India rise fast enough for your taste? Knobs: `development.drift`, `drift_catchup`, `payback_years`.
6. **Ledger:** sort by GDP and GDP per person. Is the ranking believable for 1999 and for 2050?

### Phase 4
1. **Play a big importer** (the East Asian island nation, or the big Western European one). Open trade (X). Do the import bills and the "main supplier" column feel right? Propose agreements to the best candidates and watch "via deals" rise over a few months.
2. **Resources map (O, press again to cycle):** are oil, gas, iron ore and lithium where you expect? Tuning: `tools/MapBuilder/resources_config.json`, then `scripts/build_map.sh`.
3. **Shortage pressure:** as an oil importer, cancel all your agreements and run a few years. Do the shortage alerts and GDP hit feel strong enough? Knobs: `trade.open_market_premium`, `shortage_penalty_max`, `resources.json` sensitivities.
4. **Energy transition pacing:** run an observer to 2060 and watch the oil price index in the top bar tooltip. Oil demand should peak in the early 2030s. Knobs (since Phase 5): the `transition` effects in `content/technologies.json`.
5. **Chokepoints tab:** are the busiest straits plausible (Hormuz, Malacca/Sunda, Suez)? Is your own exposure a useful number?

### Phase 5
1. **Play the largest economy and open the tech panel (K).** Are research points and months-left believable? Drag a branch's focus slider and check the months-left change. Raise research in the budget (F) and see the points rise. Is falling behind without touching research too harsh or too mild? Knobs: `tech.rp_scale`, `base_cost`, `cost_growth`.
2. **Pick a target:** click a tech far ahead in a branch (it says why if it is locked), press Research, and watch it get done ahead of schedule at a higher cost (hover the cost). Then press Automatic.
3. **Licences and gifts:** as a poor nation, license an old civilian tech. Is the price sensible against your treasury? As a rich one, give a tech to a partner. (Gifts do nothing diplomatic yet.)
4. **World projects:** run to about 2055 and join fusion power (World projects tab). Does the cost feel worth the benefit? Knobs: `content/world_projects.json`.
5. **Technology map (J) and the ledger's Era/Techs columns:** does the spread between rich and poor nations look right in 2030, 2070 and 2120? Are the era dates (AI Age about 2025, Automation about 2063, Orbital about 2109) what you want? Knob: `tech.era_share`.


### Phase 5b
1. **Play a big rich nation and open energy (N).** Do the price (hover for the breakdown), demand (hover the Demand row) and mix look right for 1999, 2030 and 2060? Knobs: `energy.demand_income_elasticity`, plant `capex`/`learning`/`costTrend` in `content/energy.json`.
2. **AI power demand:** run to about 2070 as a tech leader and watch demand and price climb as the AI techs land. Is the squeeze on industry strong enough? Knobs: `power_demand` effects in `technologies.json`, `energy.sector_cost_share`.
3. **Break your grid:** ban gas and coal (Plants tab) and run a few years. Do the reserve alert, blackouts and GDP hit feel right? Can you recover by building public plants? Is the cost sensible against your budget?
4. **Links:** as a small European nation, build a link to a cheaper neighbour (Links tab) and watch imports and your price after 3 years. Is $0.25 bn/GW (each side pays half) the right price?
5. **Power map (V):** are cheap (green) and expensive (red) nations where you expect in 2040 and 2100?

### Phase 6
1. **Play a democracy and open politics (I).** Do approval, legitimacy and the factions (Factions tab, hover for reasons) make sense in 1999? Run to the first election. Does the result feel earned? Knobs: `politics.approval_*`, faction weights in `content/politics.json`.
2. **Faction demands:** accept a few demands and ignore others (Overview tab alerts). Is the satisfaction swing worth the cost? Are demands too frequent or too rare? Knobs: `politics.demand_gap_months`, `politics.demand_met`, `politics.demand_failed`.
3. **Topple yourself:** play a poor autocracy, cut military spending and let stability fall. Watch the coup risk alert. Do coups and revolutions arrive at a believable pace? Knobs: `coupRisk` per government, `politics.coup_elite_weight`, `politics.coup_elite_floor`.
4. **Separatism map (B) and Government map (M):** run to about 2080. Are breakaway regions plausible, and do new nations look sensible (name, size, capital)? Knobs: `separatism.*`.
5. **Reform and plans:** as a one-party state, set five-year plan targets (Government tab), then reform to a democracy once modern. Is the reform cost right?

### Phase 7
1. **Play a middle power and open diplomacy (H).** Do the opinions in the Nations tab (hover for reasons) make sense in 1999? Who are your rivals, and why? Knobs: `diplomacy.opinion_*`, history in `content/diplomacy.json`, `diplomacy.rival_*`.
2. **Sign treaties:** propose a non-aggression pact, a research agreement and an alliance (Relations tab). Do the "they would agree/refuse" breakdowns feel fair? Is influence too tight or too loose? Knobs: `ai_diplomacy.accept_*`, `diplomacy.cost_*`, `diplomacy.influence_*`.
3. **Blocs:** apply to a regional bloc and an economic union (Blocs tab). Watch the Blocs map (Z three times) to about 2050. Do memberships shift believably? Knobs: `ai_diplomacy.join_opinion`, `leave_opinion`, `found_chance`.
4. **Council:** play a permanent member and vote or veto in the Council tab for a few sessions; then table a condemnation yourself. Too many vetoes? Knobs: `diplomacy.vote_*`, `council_quorum`.
5. **Opinion and Relations maps (Z):** run to about 2040. Do enemies and friends cluster as you would expect?
6. **Rival kinds (Relations tab):** are your military, economic and technology rivals the ones you expect? Does an arms race against a stronger military rival show in your budget? Knobs: `diplomacy.rival_*`, `arms_race_*`, `tech_race_research`, `economic_rival_trade_penalty`.

### Phase 8
1. **Play a mid-sized nation with a rival next door** and open the army panel (G). Are the armies and their upkeep sensible against your budget? Raise military spending (F) and recruit (Recruit tab). Is 90 days' training and the manpower pool the pace you want? Knobs: `military.unit_upkeep`, `cost_index_*`, `manpower_share`, `training_days`.
2. **Fight a war:** declare on your rival (Declare war tab). Select an army (click its marker), right-click enemy provinces to march, and watch battles (red glow, World tab). Do battles last a satisfying time (a few days), and does the better army usually win? Knobs: `military.damage_*`, `dice_*`, `retreat_morale`.
3. **Occupation and peace:** occupy a few provinces (stripes appear in your colour), then open the Wars tab and build a peace deal. Do the term costs and the "they would accept up to" figure feel fair? Is the aggressive expansion after taking land punishing enough (Diplomacy, opinion tooltips)? Knobs: `military.peace_*`, `ae_*`.
4. **Supply (period key):** march a big stack into poor terrain. Does attrition bite hard enough to make you split stacks?
5. **Watch the world:** observe to about 2060. Wars per decade, who fights whom, and the map (no runaway blobs)? Knob: `ai_military.war_target_decade` (world tension's target), `war_chance`.
6. **Defend:** play a small nation next to a strong hostile one and see if your allies come (calls to arms).
### Phase 9
1. **Play the UK or Japan** and open the Navy tab (G, then Navy). Is the navy budget sensible beside the army? Build a few ships. Do 240–900 days feel right? Knobs: `naval.budget_share`, `ship_upkeep`, ship `buildCost`/`buildDays` in `military.json`.
2. **Sail and fight:** select a fleet (click its diamond) and right-click a sea zone. At war, sail onto an enemy fleet. Do battles end in a few days with a clear winner and sinkings? Knobs: `naval.damage`, `battle_rounds`, `retreat_ratio`, `sub_evasion`.
3. **Blockade:** park a fleet on an enemy coast and watch their trade, output and the warscore "Blockades" line. Then hold a strait (Hormuz, Malacca, Gibraltar) and check whether the enemy's trade through it stops. Knobs: `blockade_trade_cut`, `gdp.blockaded_output`, `blockade_warscore`.
4. **Land overseas:** with transports, right-click an enemy province across the sea. Does the army march to a port, sail (blue marker) and land? Is the week of −40% landing penalty fair? Try it with an enemy fleet on the route. Knobs: `amphibious_penalty`, `transit_loss`, `transport_speed_km`.
5. **Watch the world** to about 2060. Do the great navies (USA, China, UK, Japan) look right, and do island nations get invaded too often? Knobs: `ai_naval.overseas_reach_km`, `overseas_factor`.
### Phase 10
1. **Play the UK or USA** and open the Air tab (G, then Air). Is the air budget sensible beside the army and navy? Build a few squadrons. Knobs: `air.budget_share`, `wing_upkeep`, `buildCost`/`buildDays` in `military.json`.
2. **Fly missions:** select a wing in the Air tab list, right-click a province, then pick a mission. Are range limits and rebasing clear? Check the Air map mode (comma key).
3. **Win the sky at war:** send fighters and CAS over a front. Do battles there swing your way? Is +25% superiority and up to +50% CAS too strong or too weak? Knobs: `superiority_bonus`, `cas_bonus`, `cas_max`, `damage`.
4. **Drones:** attach a drone wing to an army (Air tab). Then try drones on a mission with no fighters overhead, or let their army be destroyed. Do unescorted drones die fast enough? Knobs: `drone_exposed`, `drone_alone_loss`, `drone_floor`.
5. **Bombing:** bomb an enemy capital's region once you hold the air. Watch their output, supply and war exhaustion. Knobs: `bomb_damage`, `bomb_max`, `bomb_recovery`, `bomb_exhaustion`.
6. **Watch the world** to about 2080. Do drone forces grow too large? Knob: `ai_air.drones_per_army`.

### Justified and merging wars
1. **Declare on a nation already at war** (for example one being invaded by a neighbour). Do you join that war on the other side, rather than start a new one? Check the Wars tab and the war log.
2. **Watch merges:** run to about 2030 and look at the war history (Wars tab). Do the "merged into the …" wars make sense: shared enemies, allies or bloc partners? Are merged coalitions too big? Knob: `military.war_merge_max`.
3. **Justification:** do AI wars feel motivated (claims, sanctions, deep rivalries)? Wars without cause should be rare. Knobs: `ai_military.war_justified_min_tension`, `war_claim_justification`, `war_no_cause_justification`.

### Phase 10b
1. **Start a border conflict** as India against Pakistan (G, Declare war, "Border conflict"), or launch with `--nation 78 --start-conflict 134`. Watch the score and losses in the Wars tab and the orange crosses on the map. Does it feel like a limited fight? Knobs: `conflict.commitment`, `casualties`, `score_step`.
2. **Escalate** a conflict you are winning. Does the war start with a head start, and do allies join only now? Knob: `conflict.escalate_score_carry`.
3. **Offer a ceasefire** while losing and while winning. Are the AI's answers sensible? Knobs: `ai_conflict.accept_score`, `accept_months`.
4. **Watch the world** to about 2040 (World tab). Are border conflicts common but mostly ending in ceasefires? Knobs: `ai_conflict.chance`, `opinion`, `escalate_chance`.

### Phase 12
1. **Award concessions:** launch with `--nation 126 --corporations 1` (Nigeria). Do the bids feel worth it (cash now against a corporation's goodwill)? Knobs: `corporation.concession_years`, `concession_margin`, `aggressive_bid`.
2. **Court a corporation and back a national champion** as the United States (`--nation 183 --corporations 0`). After a few years, does the "Corporate lobbying" opinion show up abroad? Knobs: `court_*`, `patron_*`, `champion_*`.
3. **Nationalize a foreign oil company** as a small producer. Is the cash worth the investment slump, the embargo risk and (for an aggressive one) the rebels it funds? Knobs: `nationalize_*`, `insurgent_*`.
4. **Watch the influence map (`/`) to 2100:** do captures appear in weak states and fade as they recover? Is the map readable? Knobs: `capture_*`, `release_*`, `client.corporate_*`.
5. **World tab:** do mergers, bankruptcies and new corporations make the corporate world feel alive, without one giant swallowing everything? Knobs: `merge_*`, `collapse_*`, `bankrupt_*`, `found_*`.
6. **Regulation:** do AI reformers regulate too much or too little? Knobs: `ai_corporation.regulate_*`.

### Phase 11
1. **Play the conqueror:** launch with `--nation 147 --aggressor --army 8` (Russia annexes most of three neighbours). Within months, do you face a coalition and sanctions? Does losing up to 25% of output feel like a real brake? Knobs: `brakes.sanction_*`, `ai_brakes.sanction_opinion`, `ai_brakes.coalition_aggression`.
2. **Start a war while a coalition stands against you.** Do its members come to the defence? Is that too many enemies at once? Knobs: `brakes.coalition_min`, `military.war_merge_max`.
3. **Hold annexed land:** let legitimacy drop and watch the purple insurgency dots. Does stationing troops or raising legitimacy calm them? Knobs: `brakes.insurgency_*`, `gdp.insurgent_output`.
4. **Sanction someone** (Declare war tab) as the United States and as a small nation. Is the difference in weight clear? Knob: `brakes.sanction_reserve`.
5. **Watch to about 2050:** are AI sanctions aimed at real aggressors, and are they lifted in time? Knobs: `ai_brakes.lift_opinion`, `sanction_years`.

