# Alpha 6.7 UX audit

Baseline a8aef705. See [command inventory](COMMANDS_6_7.md) for individual order factories. A page that offers a unique operation stays available. Remove duplicate entry steps only after providing a route to the same operation.

## Priority by player impact

1. **High** — Distinguish the two Treasury destinations. F2 contains reserve orders, tax policy and stance. F4 contains actual debt, ledger, rate and tax mix. F is the only allocation editor. Use distinct names and cross-links.
2. **High** — Military markers imply extra personnel. The map and inspection share two escorts per vehicle and three soldiers on foot. Fallback art also draws squads. Small count labels omit type and morale. Change both render paths, retain contact filtering and shared hit geometry.
3. **High** — Factories and Readiness are nested inside Briefing. Corporations has no equivalent permanent top-row entry. Intelligence lives under diplomacy, while its map mode only describes it. Add direct routes without copying orders.
4. **High** — Many modes occupy one horizontally scrolling row. On narrow screens the end of the list is hard to discover. Show mode groups and a visible active state. Keep all keyboard shortcuts.
5. **Medium** — Cabinet and World share one modal container. Distinguish domestic appointments from the national office. Preserve the map beside long lists and avoid covering the same table with a second one.
6. **Medium** — Dense credit and expense rows require mental arithmetic. Show relative size alongside exact figures. A change in cash can include one-time transfers and borrowing. Label these separately from the budget.
7. **Medium** — Settings split between F4 interruptions and F10 hardware preferences. Link both ways. Add graphics presets without discarding existing preferences.
8. **Medium** — A camera pan can expose nonperiodic ocean texture, wave and cloud phases at longitude 180. Preserve selection geometry and wrap the material coordinates.

## Functional surfaces

| Entry and purpose | Preserve these actions and relationships | Redesign or consolidate |
| --- | --- | --- |
| Opening and country picker | New game, continue/load, observe, join, search, drag, zoom, pick, compare briefing, start | Keep large map, retain search and campaign launch probe |
| HUD, flag and alerts | Nation overview, time, ready, speeds 1–5, alert action/dismiss, hover breakdowns | Make headlines jump to the owner of each value. Keep pending decisions distinct |
| Province, sea and nation cards | Select, inspect owner, play as, form nation, invest by track, auto-invest, relief, answer offers, inspect relations and bids | Keep local actions on map, link to specialist departments |
| Outliner and selected force | Locate units, expand stack, inspect equipment, select army/fleet/wing, right-click land/sea destinations, target air, forecasts | Retain location context and battle entry, remove group art |
| F4 Briefing, decisions | Monthly changes, follow report section, review timed choices, defer, submit | Surface Factories, Readiness and Treasury directly |
| F4 Investments | Search host, resource, firm or site, guarantee, joint venture, pressure, accept or decline, view deliveries | Link Corporations and local bids to one decision page |
| F4 Battles, History | Inspect opposing strengths, reinforce, withdraw, locate outcomes, review events | Keep battle and history separate. Clarify saved outcomes versus session alerts |
| F4 Settings | Popup, report sections, history, crisis, decision, contact and monthly pauses, network hold | Link to Game display controls |
| F2 Supply | Crisis conditions, release, ration, summit, suspend/restore exports, passage, stock management, locate | Keep international response separate from routine Trade |
| F2 Forces | Posture, equipment priority, select group, send, append, cancel, hold short turns, reports | Connect to Readiness and G. Preserve group orders |
| F2 Cabinet, Goals | Appointments, law, votes, occupation policy, promises, research priorities | Pair with Politics and Tech. Keep specific commitment costs |
| F2 Treasury | Oil purchases, bonds, tax and interest stance | Name as policy, link rate and budget editors |
| F2 Build | Select province, survey, choose partner, authorize works, inspect progress, locate | Keep geographic projects distinct from national capacity |
| F2 Talks | Select counterpart, treaty and aid package, assess, propose, sign, accept/decline | Link from Diplomacy. Keep standalone loans distinct |
| Factories | Trace inputs, policies, supplier, labor, utilization, expand, cancel | Retain bottleneck-first path and input navigation |
| Readiness | Mobilize, inspect stores, replacement, overseas lift, producer links | Put beside service commands. Keep supply and morale separate |
| Treasury | Chart, ledger, manual/auto rates, financing, tax mix, facility, restructure, lend and respond | Make credit and cash distributions visible alongside exact values |
| F Budget | Overall tax, military, development, research, social allocations, funding, auto-invest and relief | Keep one allocation editor. Link from Treasury |
| X Trade | World prices, goods, extraction, agreement proposals and cancellations, chokepoints, employment and relocation | Link workforce and imports to industrial needs |
| N Energy | Mix, subsidies, plants, operating policy, interconnectors, climate investment and impacts | Keep power as one editor. Use links from production |
| I Politics | Leader, factions, elections, reforms, economy model, media, immigration, plan, world and ideas | Connect temporary laws to permanent government rules |
| G Armed forces | Army, recruiting, generals, wars, peace, declaration, global conflicts, navy, air, sanctions, reconstruction | Retain search, formation split/merge, building, assignments, escalation and peace. Reuse declaration confirmation |
| H Diplomacy | Relations, rivals, recognition, envoys, treaties, blocs, resolutions, voting, intelligence and proxy actions | Provide direct intelligence access. Keep selected country |
| K Technology | Focus, targets, prerequisites, license, gift, joint project and discovery history | Connect goals to existing research editor |
| Semicolon Corporations | Champion, court, regulate, nationalize, contract, hire for cash/concession, dismiss, award rights, world comparison | Add discoverable entry beside investment oversight |
| L Ledger | Sort nations, corporations, resources and blocs, focus capital | Keep large comparative table and avoid duplicating rankings |
| F10 campaign, tutorial, report | Slots, save/load confirmation, autosave, resolution, scale, graphics, music, effects, observe, tour and final report | Keep confirmation and accessible return. Separate preferences from interruptions |
| F9 multiplayer and host | Address, seat code, join, ready/unready, disconnect, host save and resume via Host.cmd | Keep readiness distinct from local pause. Never expose seat secrets in captures |
| F3, F8 and debug overlays | Performance, AI inspection, diagnostics | Keep optional. No debug input in exports |

## Map navigation

Drag or use arrows and WASD, scroll to zoom, left select and right order, Escape to unwind. F6 cycles lighting and F7 toggles weather. Preserve Q ownership, E terrain, R climate/risk, T elevation, C regions/continents, Y economy, U development, P population, O resources and goods, J technology, V power, M government, B separatism, Z opinion/relations/blocs, period supply, comma air, slash corporate, apostrophe deterrence and backslash intelligence. Specialized modes encode different metrics and warrant separate legends. No mode is redundant.

## Render evidence

The unchanged 4.4.1 .NET client launched under Mesa llvmpipe in workflow 50582958489. The survey completed at 1366×768, 1600×900 and 1920×1080. The 2560×1440 run sampled Political and Terrain. The first three sets each contain 84 JPEG files including benchmark repeats. The previous 6.6 Windows run 50436477638 (parent of the index-only stable commit) provides the equivalent starting views for the title, picker, Rome, the Alps, fleets, aircraft, campaign clicks and Pacific crossing.

The Rome close-up shows soldiers competing with the airfield, count and capital, concentric surf and a blurred Apennine ridge. The smallest viewport cuts off the last national statistic, while the map-mode row has space to enlarge text. Military reaches y=691 and Tech y=693 over the bottom strip at 1366×768. The Diplomacy window extends to x=1248 over the outliner. The first Readiness view cuts off the next equipment row at the scroll boundary. Tables and charts need visible scroll affordances. These are sampled observations. Submenus, alternate Ledger pages, treaty states, tooltips, long lists, all nested windows and multiplayer are not exhaustively captured.
