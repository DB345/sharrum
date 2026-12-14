# Progress

**Current phase:** Phase 16.3 — Other crises (next)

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
| 16.1 Climate core | 2026-12-14 | [emissions, warming, weather, floods, harvests and Arctic routes](archive/phase-16-1.md) |
| 16.2 Climate response | 2026-12-14 | [adaptation, Climate Accords, lobbying, carbon capture and shading](archive/phase-16-2.md) |

Phase 16.2 passed both five-seed climate checks. Two ordinary campaigns exceeded the new-nation ceiling. See [verification](archive/phase-16-2.md#verification) for both scenarios.

Phase 13 decisions and verification are in [the phase notes](archive/phase-13.md).

Full notes, test counts and verification details for Phases 0–12: `docs/archive/PROGRESS-to-phase-12.md` (search it; do not read it whole).

## In progress
_(none)_

## Blocked
_(none)_

## Environment notes
- The cloud dev container has no .NET or Godot preinstalled: `apt-get install dotnet-sdk-8.0`, and Godot from `github.com/godotengine/godot/releases/download/4.4.1-stable/Godot_v4.4.1-stable_mono_linux_x86_64.zip`.

## Playtest checklist for the owner
Checklists for Phases 0–15 are in the archive.

### Phase 16.2
1. Open Energy → Climate response (`--nation 183 --energy 4`). Start sea walls and compare the monthly cost with Budget. Try cancelling and restarting.
2. From 2025, sign the Accords and compare net emissions intensity with the target. Try a carbon tax and look for the change in a signatory’s opinion next month.
3. Compare oil and green lobbying under different leaders. Do the AI’s membership decisions reflect the balance of pressure?
4. After Direct air capture, compare removal with unilateral shading. Check the global meter and diplomatic incidents. Try a shared geoengineering project.
5. Complete relocation. Check that coastal populations fall and the capital gains the same residents before normal demographic changes.

### Phase 16.1
1. Open Energy (N) as a nation or observer and hover over the world CO₂ line. Compare power and industrial emissions.
2. Compare food production in hot and northern countries as warming crosses +1.5°C and +2°C. Check prices and shortage alerts in Trade.
3. Follow an Arctic trade route through a stage change. Compare it with a route farther south.
4. At +3°C and above, check the flood and relocation totals in Energy. Compare the population of an affected province with its national capital.
