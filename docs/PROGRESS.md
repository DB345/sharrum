# Progress

**Current phase:** Phase 16.1 — Climate core (next)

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
| 14 Nuclear deterrence | 2026-12-14 | [status, programs, peace limits, treaties and timed gaps](archive/phase-14.md) |
| 15 Offshoring & automation | 2026-12-14 | [factories, host investment, strategic exposure, reshoring and employment policies](archive/phase-15.md) |

The Phase 15 checks passed. Two wider politics checks missed their ceilings by one in some 2150 campaigns. See [verification](archive/phase-15.md#verification).

Phase 13 decisions and verification are in [the phase notes](archive/phase-13.md).

Full notes, test counts and verification details for Phases 0–12: `docs/archive/PROGRESS-to-phase-12.md` (search it; do not read it whole).

## In progress
_(none)_

## Blocked
_(none)_

## Environment notes
- The cloud dev container has no .NET or Godot preinstalled: `apt-get install dotnet-sdk-8.0`, and Godot from `github.com/godotengine/godot/releases/download/4.4.1-stable/Godot_v4.4.1-stable_mono_linux_x86_64.zip`.

## Playtest checklist for the owner
Checklists for Phases 0–13 are in the archive.

### Phase 15
1. Start with `--nation 183 --trade 4`. Compare the highest savings with a non-rival host and check the setup bill in next month’s budget.
2. Move medicine to a rival. Check the alert, Labor support and the price to bring the sector home.
3. Switch to the host and check ownership, jobs and foreign investment. Watch development after an automated exit.
4. After AI workforce, compare the new reshoring price and try basic income, retraining and no intervention. Compare stability, unemployment and monthly spending.

### Phase 14
1. Open Diplomacy → Deterrence (`--nation 147 --diplomacy 7`). Compare tiers and public projects with the political map markers.
2. Check the monthly Strategic commitments line in Budget. Try a project and compare progress during funded months and interruptions.
3. Compare a settlement with a protected country against one during a gap. Check that the core and government options disappear again when protection returns.
4. Watch a crisis alert and compare the natural recovery date with the cost of faster repair. Try the arms treaty when sanctions are in effect.
5. Watch the number of powers by 2050. Do 24–37 powers across five seeds make territorial settlements too restrictive?
