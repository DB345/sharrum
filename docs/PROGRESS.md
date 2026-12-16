# Progress

**Current phase:** Phase 19 and 19b complete. No further numbered phase is scheduled. [Private multiplayer](MULTIPLAYER.md) now connects through Godot or a browser.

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
| 19 UI completeness and polish | 2026-12-16 | [Panels, tooltips, narrative events, campaign controls and full observer verification](archive/phase-19.md) |
| 19b Art pass | 2026-12-16 | [Political map, city markers and unit badges](archive/phase-19b.md) |
| National identity | 2026-12-16 | [194 starting flags and 26 formations](FORMATIONS.md) · [National ideas proposal](NATIONAL_IDEAS.md) |
| Seasonal map | 2026-12-16 | [Relief, inland water and daily seasonal weather](WEATHER.md) · 20 focused release tests passed |
| Weather gameplay | 2026-12-16 | [Drought, infrastructure damage, heating, changing vegetation and regional storms](WEATHER.md) · save version 8 |
| Political overlay | 2026-12-16 | [Adjustable national tint over relief, weather and monthly impacts](WEATHER.md) |
| Windows build | 2026-12-16 | [Portable Windows x86_64 zip, export script and CI workflow](WINDOWS.md) |
| Deterrence map · Urban growth 1 | 2026-12-16 | [Tier icons in their own map mode and the nation overview; city footprints, industry, transport and night lights](URBAN.md) |

Phase 18 reached 40/50 joint passes. The stricter unanimity checks still flag population growth and government changes.

Phase 13 decisions and verification are in [the phase notes](archive/phase-13.md).

Full notes, test counts and verification details for Phases 0–12: `docs/archive/PROGRESS-to-phase-12.md` (search it; do not read it whole).

## In progress
Urban growth. Stage 1 is visual and driven by the economy. Possible next stages: footprints shaped by real terrain and coasts instead of province centres, sea and air links, war damage and blackouts shown by province, and a saved F6 preference.

## Blocked
_(none)_

## Environment notes
- The cloud dev container has no .NET or Godot preinstalled: `apt-get install dotnet-sdk-8.0`, and Godot from `github.com/godotengine/godot/releases/download/4.4.1-stable/Godot_v4.4.1-stable_mono_linux_x86_64.zip`.

## Playtest checklist for the owner
Checklists for Phases 0–16.4 are in the archive.

### Deterrence map and urban growth
1. Press ' for the Deterrence map. Check that the five icons are distinct at world zoom and small states such as Israel remain visible.
2. Open Russia's and Pakistan's overviews and hover the icon. Check the explanation, defense and status line.
3. Zoom into Europe and India at 2–4×. Do the footprints, industry and gold trunk lines read clearly without crowding the borders?
4. Press F6. Compare Europe, India and Africa at night. Then run 20 years and check that growth is visible.

### Phase 19b
1. Compare the political world map with the closer view of Europe. Check label size and country contrast.
2. Zoom past 1.4× for capital rings and 2.4× for city dots. Switch to Population to compare.
3. Select a home army near the capital and check the highlighted counter and route.
4. Compare the ship, aircraft and land icons with their counts in Army.

### Phase 19
1. Join with F9. Compare the seat name and budget with the other player. Hover the readiness count for the roster.
2. Send a pact and click the recipient's alert. Choose Later to keep the offer, then answer it in Diplomacy.
3. Click the nation name or choose Nation overview from a province. Open the ledger with L and sort each tab.
4. Hover a price in Trade or a generation figure in Energy. Check the units and totals against the panel.
5. Open Game with F10. Save to an empty slot, select monthly autosaves, apply the settings and choose Observe. Advance a month, then load the original slot to resume control.
6. Review the final report and return to the map. Reopen the report from Game.
