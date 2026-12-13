# Project Meridian — Build Roadmap

Each phase is a **playable, tested layer**. Do not start a phase until the previous phase meets its Definition of Done (see CLAUDE.md). Each phase lists deliverables, the **AI behavior** required, **tests**, and **sanity checks** run by the headless observer across seeds 1–5.

---

## Performance budget (enforced from Phase 3 onward)
Measured headless, full world (~200 nations, ~4,000 provinces), on the dev machine:
- Average daily tick ≤ **8 ms**, monthly pulse ≤ **150 ms**
- One game year headless ≤ **5 s**
- 1999 → 2200 headless observer run ≤ **20 min**
- Client: ≥ 60 FPS on the political map mode at default zoom
Add a benchmark: `dotnet run --project src/Meridian.Headless -- --bench --years 10`. Fail the phase if a budget is exceeded by more than 20%.

---

## Phase 0 — Foundations
**Deliverables**
- Solution and project layout per CLAUDE.md. Godot 4 .NET project in `client/`.
- Sim core: `GameState`, `Clock` (daily tick, monthly and yearly pulses, hourly sub-steps API), seeded `Rng`, `EventBus`, `ICommand` pipeline, stable entity IDs.
- Content loader for `content/*.json` with schema validation and clear error messages. `defines.json` created.
- Save/load (versioned, compressed JSON or binary) and `StateHash()`.
- Headless runner: `--seed`, `--until`, `--report`, `--bench`, `--snapshot-every`.
- Test harness and scripts: `scripts/test.sh`, `scripts/observe.sh`, `scripts/bench.sh`.

**Tests:** clock advances correctly across leap years and 201 years; RNG determinism; save/load hash round-trip; content validation rejects bad files.

---

## Phase 1 — The world map
**Deliverables**
- `tools/MapBuilder`: builds provinces from Natural Earth admin-1 (get it from the `nvkelso/natural-earth-vector` GitHub repo). Merge and split to reach 3,500–4,500 land provinces. Output: province polygons, centroids, adjacency graph, coastal flags, terrain (from simple rules or land-cover data), climate zone and elevation band.
- Sea zones (~300) with adjacency, and chokepoints flagged.
- Areas, regions and continents.
- 1999 country assignment per GDD §2. `content/countries.json` with generated fictional names (no real names; add a test that checks against a list of real country names) and procedural flags.
- Godot client: renders the map from build output, pan/zoom, hover and click province, political and terrain map modes, province panel (read-only).

**Tests:** every province has an owner; adjacency is symmetric; no orphan provinces; every country has a capital; no displayed name matches a real country name.
**Playtest checklist:** does the map look right; are borders readable; is zoom smooth.

---

## Phase 2 — Time & UI shell
**Deliverables**
- Speed controls (pause, 1–5), date display, top bar skeleton, alert framework, outliner skeleton, tooltip system with breakdowns, ledger skeleton, map mode switcher.
- Client ↔ sim threading: the sim runs on its own thread, and the client reads immutable snapshots.

**Tests:** pausing halts the sim; speed 5 meets the performance budget with an empty world.

---

## Phase 3 — Population & core economy
**Deliverables (GDD §6 demographics, §7.1–7.3, §7.6)**
- Province population, growth and aging; development tracks (Infrastructure, Industry, Human Capital); national development tiers; GDP by sector; taxes, budget, treasury, debt and credit rating; stability (basic).
- Starting data: 1999-plausible population and GDP per country (use public datasets if reachable; otherwise generate plausible values and log the decision).
- UI: economy map mode, budget panel, development investment.

**AI:** sets tax and budget, invests in development.
**Sanity checks (2050 observer):** world population grows plausibly (no country goes negative or grows >5× unless tiny); no nation is permanently bankrupt in >20% of seeds; the tier distribution shifts upward over time.

---

## Phase 4 — Resources & trade
**Deliverables (§7.4–7.5 minus offshoring/automation)**
- Resource deposits, extraction, global prices with supply and demand, shortages, trade agreements, trade routes through sea zones and land, chokepoints, interdependence metric.
- UI: resource map mode, trade panel, shortage alerts.

**AI:** signs trade deals to cover shortages and avoids dependency on rivals.
**Sanity checks:** prices stay within bounds defined in `defines.json`; oil demand peaks between 2030 and 2060 in most seeds (once the tech hook exists; stub it for now).

---

## Phase 5 — Technology
**Deliverables (§8)**
- 6 branches, tech tree content through 2200, research points, year anchors, catch-up bonus, licensing, gifting, era transitions, world projects framework.
- UI: tech panel.

**AI:** chooses research by personality and needs.
**Sanity checks:** the tech leader is not more than one era ahead of the median by 2100; all eras are reached by someone by 2150.

---

## Phase 6 — Government, leaders & internal politics
**Deliverables (§5, §6)**
- Government types with distinct rules, economic models, leaders with traits and agendas, factions with demands, approval, media control, elections and parties, coups, revolutions, separatism and independence, migration.
- UI: nation panel, politics panel, election results, faction demands.

**AI:** responds to faction demands and pursues leader agendas.
**Sanity checks:** democracies hold elections on schedule; government changes happen but not constantly (target: 10–40 changes per decade worldwide); separatism creates 0–10 new nations by 2100.

---

## Phase 7 — Diplomacy core
**Deliverables (§10)**
- Opinion, relations actions, rivals, alliances, guarantees, military access, blocs (alliance, economic and regional) generated from 1999 equivalents, the International Council with votes and vetoes, influence points.
- UI: diplomacy panel, bloc panel, Council voting screen, diplomatic map modes.

**AI:** forms alliances, picks rivals and votes in the Council by interest.

---

## Phase 8 — Land war & peace
**Deliverables (§11.1, §11.5)**
- Unit types and generations, army stacks, recruitment, movement, supply and attrition, EU4-style combat with hourly sub-steps, generals, occupation and control, resistance, casus belli, war declaration, call to arms, warscore, peace deals, Aggressive Expansion (basic).
- UI: army panels, battle view (simple), war panel, peace deal screen, supply map mode.

**AI:** builds armies, defends borders, wages wars when expected gain > risk, and negotiates peace.
**Sanity checks:** wars happen (target: 5–25 per decade worldwide) and end (no war lasting >15 years in >10% of seeds); borders change but the map doesn't collapse into 3 blobs by 2100.

---

## Phase 9 — Navy
**Deliverables (§11.2)**
- Ship types, fleets, naval combat, blockades (including chokepoints → trade loss), naval transport and amphibious landings, carriers projecting air.

**AI:** protects trade, blockades enemies and performs landings.

---

## Phase 10 — Air force & drones
**Deliverables (§11.3–11.4)**
- Airbases, air regions, missions, air superiority, CAS, strategic bombing and air defense. Drones in attachment mode and air-superiority mode, with vulnerability when alone.
- UI: air map mode, air wing panel, drone attachment UI.

**AI:** contests air superiority where it fights and escorts drones.
**Tests:** an unescorted drone stack loses heavily against a standard army (a scripted scenario test).

---

## Phase 10b — Conflicts below war (owner request, 2026-12-12)
**Deliverables**
- An undeclared **conflict** tier, separate from formal war:
  - border clashes, raids, and air and drone strikes, limited to named border provinces or one region's airspace;
  - no call to arms, no warscore and no land taken;
  - a small legitimacy and world-opinion cost;
  - ends by winding down or by a ceasefire.
- **Escalation to formal war:** when a side declares (a justified cause allows it at once, a weak one keeps it at the conflict stage), when losses pass a threshold, or when a strike hits a capital or a large share of output.
- UI: conflicts listed beside wars, with an escalate button and a ceasefire offer; conflict markers on the map.

**AI:** answers provocations with conflicts before wars, escalates when it is justified and winning, and seeks ceasefires when losing.
**Sanity checks:** observe counts conflicts and formal wars separately. Conflicts are more common than wars, and only some escalate.
**Tests:** a border conflict stays limited (no annexation, no allies called) until it escalates, and escalation turns it into a formal war with the same participants.

---

## Phase 11 — Modern brakes
**Deliverables (§12)**
- Recognition of annexations, sanctions (embargo, asset freeze, banking cutoff), reserve currency effects, coalitions, insurgency spawning.

**AI:** sanctions aggressors, joins coalitions and weighs sanction risk before war.
**Sanity checks:** a scripted aggressor scenario (a great power conquering 3 neighbors) triggers sanctions and a coalition in ≥80% of seeds.

---

## Phase 12 — Corporations
**Deliverables (§9)**
- Corporations (15–20 at start, fictional names), sectors, market share and influence per country, concessions, lobbying, election funding, media, market manipulation, PMCs, cartels, HQ relocation, mergers, bankruptcy, new corporations, player actions (court, regulate, nationalize, contracts, national champion), corporate capture.
- UI: corporation panel, corporate influence map mode, concession bidding screen.

**AI:** corporations act per agenda. Nations court, regulate or nationalize by personality.
**Sanity checks:** at least one merger or bankruptcy per 50 years; no corporation captures more than 5 states by 2100 in >20% of seeds.

---

## Phase 13 — Espionage, proxies & non-state actors
**Deliverables (§13, §14)**
- Agencies, networks, counter-intelligence, all operations with success and detection, incidents, proxy support, volunteers, non-state actor spawning and behavior.

**AI:** runs operations against rivals, supports proxies and funds separatists opportunistically.

---

## Phase 14 — Nuclear deterrence
**Deliverables (§15)**
- Nuclear status at start (1999-equivalent powers), deterrence peace rules and warscore caps, acquisition programs, arsenal tiers, missile defense, sabotage windows, collapse effects, loose nukes events, arms treaties, upkeep. `NUKE_LAST_RESORT_ENABLED` flag (off).
- UI: deterrence indicators on the map, alerts when a gap opens.

**AI:** avoids direct war with nuclear powers unless a gap is open, then exploits it opportunistically. It also repairs its own gaps.
**Tests:** a peace deal cannot take a nuclear power's core while deterrence is active (scenario test); a sabotage window closes on schedule.

---

## Phase 15 — Offshoring & automation
**Deliverables (§7.5 remainder, tier 5)**
- Offshoring between nations, Labor faction reaction, strategic dependency flags, reshoring, AI-workforce tech, the automation tier, unemployment and policy responses.

**AI:** offshores when profitable and safe, and reshores strategic sectors.
**Sanity checks:** offshoring flows from advanced to developing nations in most seeds; automation adoption begins after 2060 in most seeds.

---

## Phase 16 — Global crises
**Deliverables (§16)**
- Emissions meter, temperature stages, sea-level/drought/heat/weather effects, northern opening, adaptation projects, Climate Accords, solutions (fusion, carbon capture, geoengineering), corporate climate lobbying; pandemics, financial crashes, water scarcity and refugee waves.
- UI: climate panel, climate risk map mode, crisis alerts.

**AI:** adapts, joins or free-rides on accords by personality, and joins world projects.
**Sanity checks:** with default settings, temperature reaches +2.0°C to +3.5°C by 2100 in most seeds; at least some coastal provinces flood by 2150 if no solution is researched.

**Sub-phases (one session each, each meeting the Definition of Done):**
- **16.1 Climate core:** emissions meter, temperature stages, and their effects (sea level, drought, heat, weather, northern opening). Temperature sanity check.
- **16.2 Climate response:** adaptation projects, Climate Accords (with AI join/free-ride), solutions (fusion, carbon capture, geoengineering), corporate climate lobbying. Flooding sanity check.
- **16.3 Other crises:** pandemics, financial crashes, water scarcity and refugee waves, with their AI responses.
- **16.4 Crisis UI:** climate panel, climate risk map mode, crisis alerts.

---

## Phase 17 — Strategic AI integration
**Deliverables (§17)**
- A unified utility AI across all systems, personalities, opportunism, staggered decisions, and an AI debug overlay (shows why each nation chose its action).
- **Soak test:** a full 1999 → 2200 AI-only run on seeds 1–20 with no crashes.

**Sanity checks (the "interesting world" test):** by 2200, the top 3 Power Ranking nations differ from 1999's top 3 in at least 50% of seeds; no single nation holds >35% of world GDP in >10% of seeds; the number of nations stays between 120 and 260.

**Sub-phases (one session each).** Each one moves a group of the existing `*AiSystem`s onto the shared utility framework without changing their behaviour more than needed; observer sanity checks from earlier phases must keep passing. Use `docs/ARCHITECTURE.md` and `docs/CODEMAP.md` to find code; open only the AI files for the current group.
- **17.1 Framework:** the utility scoring core, personalities, opportunism and staggering, plus the AI debug data the overlay will read. Move the Economy and Trade AI onto it.
- **17.2 Internal:** Politics, Technology, Energy and Corporations AI.
- **17.3 Foreign:** Diplomacy, espionage and proxies (Phase 13) and nuclear (Phase 14) AI.
- **17.4 War:** land, naval, air and conflict AI.
- **17.5 Overlay and soak:** the AI debug overlay in the client, the interesting-world sanity checks, and the 20-seed soak. Run the soak with `scripts/observe.sh` and read only its summary.

---

## Phase 18 — Balance pass
- Run 50 seeds to 2200 and produce `reports/balance.md` with distributions for wars, government changes, GDP shares, temperature, corporation counts and Power Ranking churn.
- Tune `defines.json` until all sanity checks pass in ≥80% of seeds. Log every change in DECISIONS.md.

**How to tune cheaply:** use `scripts/sweep.py` (it tries values against a scratch copy of content and returns one table of failing checks). Iterate with 3–5 seeds and runs to 2100; use 50 seeds to 2200 only to confirm each sub-phase's final values. Read `scripts/sanity_summary.py` output, not the raw reports.

**Sub-phases (one session each):**
- **18.1 Balance report:** a script that turns many observer reports into `reports/balance.md` (distributions only, no raw data).
- **18.2 Economy, trade, energy and tech** tuning.
- **18.3 Politics, diplomacy and corporations** tuning.
- **18.4 War, brakes, espionage and nuclear** tuning.
- **18.5 Crises and the interesting-world checks**, then the final 50-seed confirmation.

---

## Phase 19 — UI completeness & polish
- Every panel in GDD §19 is complete, with full tooltip breakdowns everywhere, events with narrative text, settings (resolution, UI scale, autosave), and an end-of-game summary screen.
- Autosave (monthly/yearly options) and save/load UI.
- A crash-free full campaign at speed 5 in the client (with the player nation AI-controlled via an "observer" option).

**Sub-phases (one session each):**
- **19.1 Panel audit:** compare every panel to GDD §19 and list the gaps in PROGRESS.md. Build the missing panels.
- **19.2 Tooltips:** full breakdowns everywhere, generated from the sim's `Breakdown` data rather than written per panel.
- **19.3 Event text:** narrative text for events, kept in a content file (not in code), so it can be written in batches.
- **19.4 Settings, autosave and save/load UI, end-of-game summary.**
- **19.5 Full campaign at speed 5** in observer mode.

---

## Phase 19b — Art pass (owner request, 2026-12-12)
- Hand-picked colours for the major powers (the rest stay algorithmic), unit, fleet and air wing icons, city markers, and map styling. Flags may move toward real-style designs.

---

## Later (not now)
Tutorial · unique national decision trees · last-resort nuclear use · modding support · audio/music
