# Progress

**Current phase:** Phase 14 — Nuclear deterrence (next)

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
| 13 Espionage | 2026-12-14 | intelligence agencies, covert operations, proxy support, domestic movements and PMCs |

Phase 13 decisions and verification are in [the phase notes](archive/phase-13.md). Phase 14 should connect `Agency.GapUntil` to nuclear eligibility, deterrence and AI targeting.

Full notes, test counts and verification details for Phases 0–12: `docs/archive/PROGRESS-to-phase-12.md` (search it; do not read it whole).

## In progress
_(none)_

## Blocked
_(none)_

## Environment notes
- The cloud dev container has no .NET or Godot preinstalled: `apt-get install dotnet-sdk-8.0`, and Godot from `github.com/godotengine/godot/releases/download/4.4.1-stable/Godot_v4.4.1-stable_mono_linux_x86_64.zip`.

## Playtest checklist for the owner
Checklists for Phases 0–11 are in the archive.

### Phase 13
1. Launch with `--nation 126 --diplomacy 6`. Choose a rival and fund a network. After six paid months, try propaganda and check the outcome.
2. Switch focus between two countries. Is retaining progress worth the monthly cost? Compare the exposure risk of discrediting a leader with ordinary operations.
3. Find a foreign war and support a participant. Check that funding, arms or volunteers change the recipient's position while you stay neutral.
4. When a movement alert appears, compare sending a garrison, hiring contractors and negotiating a settlement.

### Phase 12
1. **Award concessions:** launch with `--nation 126 --corporations 1` (Nigeria). Do the bids feel worth it (cash now against a corporation's goodwill)? Knobs: `corporation.concession_years`, `concession_margin`, `aggressive_bid`.
2. **Court a corporation and back a national champion** as the United States (`--nation 183 --corporations 0`). After a few years, does the "Corporate lobbying" opinion show up abroad? Knobs: `court_*`, `patron_*`, `champion_*`.
3. **Nationalize a foreign oil company** as a small producer. Is the cash worth the investment slump, the embargo risk and (for an aggressive one) the rebels it funds? Knobs: `nationalize_*`, `insurgent_*`.
4. **Watch the influence map (`/`) to 2100:** do captures appear in weak states and fade as they recover? Is the map readable? Knobs: `capture_*`, `release_*`, `client.corporate_*`.
5. **World tab:** do mergers, bankruptcies and new corporations make the corporate world feel alive, without one giant swallowing everything? Knobs: `merge_*`, `collapse_*`, `bankrupt_*`, `found_*`.
6. **Regulation:** do AI reformers regulate too much or too little? Knobs: `ai_corporation.regulate_*`.
