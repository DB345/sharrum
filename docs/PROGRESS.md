# Progress

**Current phase:** Phase 13 — Espionage, proxies & non-state actors (next)

Keep this file short: it is read at the start of every session. When a phase is done, add one line to the table, move its full notes to `docs/archive/`, and keep only the latest two playtest checklists here.

## Completed

| Phase | Done | What it added |
|---|---|---|
| 0 Foundations | 2026-12-11 | sim core, clock, RNG, save/load, headless runner, scripts |
| 1 World map | 2026-12-11 | Natural Earth provinces, regions, sea zones, map client |
| 2 Time & UI shell | 2026-12-11 | real-time runner, speeds, top bar, outliner, tooltips |
| 3 Population & economy | 2026-12-11 | population, GDP by sector, budget, development |
| 4 Resources & trade | 2026-12-11 | goods, deposits, world market, routes, agreements |
| 5 Technology | 2026-12-12 | tech tree, eras, research, licences, world projects |
| 5b Energy | 2026-12-12 | power plants, dispatch, prices, links, transition |
| 6 Government & politics | 2026-12-12 | governments, leaders, factions, elections, separatism, migration |
| 7 Diplomacy | 2026-12-12 | opinion, treaties, blocs, Council, influence; typed rivals |
| 8 Land war & peace | 2026-12-12 | armies, combat, occupation, peace deals; justified and merging wars |
| 9 Navy | 2026-12-12 | fleets, sea battles, landings, blockades, chokepoints |
| 10 Air & drones | 2026-12-12 | air superiority, bombing, drones |
| 10b Conflicts below war | 2026-12-12 | border clashes and strikes, ceasefires, escalation |
| 11 Modern brakes | 2026-12-13 | unrecognized annexations, insurgency, sanctions, coalitions |
| 12 Corporations | 2026-12-13 | sectors, corporations, concessions, lobbying, cartels |

Full notes, test counts and verification details for Phases 0–12: `docs/archive/PROGRESS-to-phase-12.md` (search it; do not read it whole).

## In progress
_(none)_

## Blocked
_(none)_

## Environment notes
- The cloud dev container has no .NET or Godot preinstalled: `apt-get install dotnet-sdk-8.0`, and Godot from `github.com/godotengine/godot/releases/download/4.4.1-stable/Godot_v4.4.1-stable_mono_linux_x86_64.zip`.

## Playtest checklist for the owner
Checklists for Phases 0–10b are in the archive.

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
