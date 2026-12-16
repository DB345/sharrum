# Progress

**Current phase:** Phase 19.2 — Tooltips (next). [Private multiplayer](MULTIPLAYER.md) now connects through Godot or a browser.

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
| 16 Global crises | 2026-12-15 | [climate](archive/phase-16-1.md), [response](archive/phase-16-2.md), [crises](archive/phase-16-3.md) and [UI and verification](archive/phase-16-4.md) |
| 17 Strategic AI | 2026-12-15 | [utility scoring, staggered reviews, F8 overlay and 20-seed soak](archive/phase-17.md) |
| 18 Balance | 2026-12-15 | [50-seed report](../reports/balance.md) and [verification](archive/phase-18.md) |
| 19.1 Panel audit | 2026-12-16 | Godot multiplayer, nation overview, sortable comparison tabs, status strip, alert routing and outliner |

Phase 18 reached 40/50 joint passes. The stricter unanimity checks still flag population growth and government changes.

Phase 13 decisions and verification are in [the phase notes](archive/phase-13.md).

Full notes, test counts and verification details for Phases 0–12: `docs/archive/PROGRESS-to-phase-12.md` (search it; do not read it whole).

## Phase 19.1 · GDD §19 panel audit

| Area | Findings and changes |
|---|---|
| Top bar and alerts | A clipped strip hid key values. Added a scrollable second row with legitimacy, manpower and shortages. Alerts now open their relevant panels or offer choices. |
| Outliner | Existing forces, wars and projects were mixed with duplicate placeholders and overflowed the viewport. Added a scrollable list and intelligence activity. |
| Ledger | Only nations were comparable. Added sortable corporations, resources and blocs. |
| Map and nation | Added the missing nation overview from the country name and province panel. Long province details now scroll. |
| Existing panels | Budget, technology, corporations, diplomacy and politics have dedicated views. Wars live in Army, intelligence in Diplomacy and climate in Energy. |
| Remaining work | Full breakdowns in 19.2. Diplomatic offers have a choice popup. General event narratives and choices remain in 19.3. Settings, save/load, autosave and campaign summary follow in 19.4. Full speed-five observer test in 19.5. |

Release verification on 2026-12-16 passed 315 tests. The final trade-coordinate change passed a separate frame round trip. A seed 1 observer reached 2050 and the ten-year headless benchmark met every enforced budget. Two Godot windows joined a local host, advanced a month and exited cleanly. Eight concurrent native endpoint clients synchronized independent views. Hardware rendering performance and remote network play remain unverified.

## In progress
_(none)_

## Blocked
_(none)_

## Environment notes
- The cloud dev container has no .NET or Godot preinstalled: `apt-get install dotnet-sdk-8.0`, and Godot from `github.com/godotengine/godot/releases/download/4.4.1-stable/Godot_v4.4.1-stable_mono_linux_x86_64.zip`.

## Playtest checklist for the owner
Checklists for Phases 0–16.4 are in the archive.

### Phase 19.1
1. Join with F9. Compare the seat name and budget with the other player. Hover the readiness count for the roster.
2. Send a pact and click the recipient's alert. Choose Later to keep the offer, then answer it in Diplomacy.
3. Click the nation name or choose Nation overview from a province. Open the ledger with L and sort each tab.

### Phase 18
1. In observer mode, compare investment in oil plants before and after the energy transition. Existing capacity stays in service.
2. Follow a modernizing nation in Politics. Check the pace of government reforms and the duration of severe unrest.
3. Compare the 2100 climate figures and the final rankings with the distributions in [the balance report](../reports/balance.md).

### Phase 17
1. Start as observer and advance at least a month. Select a province and press F8 to inspect its owner.
2. Change nations in the dropdown. Compare the dates and the gain, risk, preference and opportunity behind the latest choices.
3. Switch to playing that nation and confirm the overlay shows player control. Press Escape to close.
4. Reload a campaign and advance again. Explanations rebuild as new decisions occur.
