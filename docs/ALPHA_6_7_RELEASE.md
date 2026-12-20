# Meridian 0.1.0-alpha.6.7

A presentation update for the 1999–2200 campaign. The [verification log](ALPHA_6_7_PROGRESS.md) identifies the build and test evidence. See [Windows instructions](WINDOWS.md), [controls](../ALPHA.md), [command inventory](COMMANDS_6_7.md), [visual audit](UX_AUDIT_6_7.md), [asset register](ASSET_REGISTER.md) and [performance comparison](ALPHA_6_7_PERFORMANCE.md).

## Windows x64 download

[GitHub Actions artifact](https://github.com/DB345/sharrum/actions/runs/50634382989/artifacts/17370925669) · 173,142,108 bytes · build `91ba3b10`. Sign-in may be required and artifacts can expire. Extract the entire portable ZIP before starting Meridian.exe. The download supplied with the release report and the final Actions download have identical extracted files. The two containers were archived separately.

| ZIP | SHA-256 |
| --- | --- |
| Tested copy supplied with report | `439e4deee332ea67860cf3393a539409c6f713d72ab05ba9a96ff70deae655a4` |
| Final Actions artifact | `f5fbd405a9bd932544f0444f1f8aa8f0d27eb66e0ddb9cc7b9aad3e7907ca723` |

## First five minutes

1. Start Italy. Switch between Political and Terrain with Q and E. Zoom north through the Alps, then south to the capital. Select a formation or click a stack to expand it.
2. In F10 compare Low, Medium, High and Ultra. Choose the formation display after selecting the preset. Apply the settings and return to the same view.
3. Type “mobilization” in Find (Ctrl+K). Follow a stock shortfall to its producer. Check the material, labour and power indicators before paying to expand capacity.
4. Open Treasury, advance a month and answer the pending decision. Hover over the trend points, then switch between Financial and Economic trends. Use Budget for spending and the overall tax rate. Change the tax mix in Treasury. Reserve purchases and program choices are in Fiscal policy under F2.
5. Save to a fresh slot. Reload and check both the active bank policy and previous observations. Copy the matching chart file if moving this slot.

## What changed

### Map and environment

- A projected marine depth grid shades shelves and deep basins separately from local surf. The water material uses restrained wave variation, coastal light and reflected highlights. The land surface retains the existing river and lake geography.
- Smoothed geographic vegetation weights connect forest, jungle, tundra and desert regions. Field patterns, dry grass, wet ground, woodland roughness and slope-dependent snow provide closer detail. Ridge lighting, opposing slopes, valley shading and cool distance tones make elevation more legible. These are rendering inputs, not new simulated biomes.
- Adjusted political tint, label spacing and outlines. The same flat projected surface serves rendering and selection. Periodic samples, nearest-copy routes and a fix for points exactly on shared sea-zone edges support continuous longitude.
- Larger settlements gain skyline variation, roof damage, night lighting and different industrial proportions. Movement along major links and commercial route pulses illustrate activity. A decorative port or moving light is not a selectable strategic contact. National factory totals stay national.

### Military presentation

- Each formation has a single lead model. Infantry and special forces no longer appear in groups of three. Mounted units have no decorative escorts. Model selection uses the formation or service role supplied by the game.
- Refined equipment, clothing, vehicle parts, material variation and camouflage. Shared 3D stages animate steps, wheels, track motion, turret rotation and recoil. Existing aircraft, ships, smoke, wakes and battle effects remain in use. Not every airframe or hull was rebuilt.
- Compact tactical markers show affiliation, service or role, count and available strength information. Land morale has its own bar. Low supply, combat, retreat, movement and multiple formations have distinct cues. Close-range model-only mode still uses strategic markers when the models disappear at distance.
- Counter hit areas and model anchors participate in selection. Special care was taken with repeated world copies. Direct triangle drawing fixes a precision error in close-up front-line markers.

### Departments and decisions

- Search across ten functional groups, map modes, the Ledger and settings. Direct footer actions open Factories, Readiness, Treasury, Corporations and Intelligence. Existing hotkeys and specialist editors remain. The former World Treasury tab is now Fiscal policy.
- Shared navy controls, gold focus states, department icons, clickable statistics, compact panel bounds and a scrollable indicator row keep the map visible around more tasks.
- Factories shows limiting inputs, imports and utilization. Readiness displays stock shortfalls, coverage and producer links. Treasury compares inflows and outflows, debt maturity composition and a constant-budget outlook alongside the ledger. The tax transfer preview explains the proposed shares and action limits.
- Financial and Economic trends show cash, debt, currency, inflation, GDP growth, population, industrial employment and gross output. Hover a point for available previous-month and previous-year differences. Gross output counts intermediate production. Gaps are left between nonconsecutive observations.
- Music transitions and shutdown cleanup changed. Fixed a stale scene callback on reload. Performance settings govern terrain detail, weather, cities, freight and animated units. Medium and Low reduce activity.

## Compatibility

The simulation, network orders, country data, save format 12 and RNG are unchanged. Keep a backup of previous saves. Local manual saves may have a companion `.charts.json` containing up to 36 observed months. If absent or mismatched the chart starts collecting from the current view. The file is not needed for simulation. Historical observations are not reconstructed from older saves. Hosted play uses its own observations. On disconnect the client restores the parked local history.

## Known issues and limits

- Windows is portable and unsigned. The virtual Windows adapter fell back to ANGLE and limited a requested 1366×768 capture to 1028×749. The HUD clips at that unsupported width. At 1366×768 full-size comparison tables can cover the outliner. Further scaling and long-name checks remain.
- Software-rendered High costs more than the earlier default in the paired test. Physical GPU frame pacing, VRAM, extended audio sessions and multi-PC play remain unmeasured. Monthly snapshot preparation exceeded the nominal timing target by 0.913 ms.
- Some veteran panels still use dense tables. The search directory consolidates routes, not every underlying window. Some disabled actions still lack a detailed breakdown. Rare popups, alternate rule states and all combinations of overlays have not been exhausted.
- Terrain is relief shading over projected geography. The client does not yet have an independent high-resolution elevation dataset, individually modeled world cities, every proposed urban activity, all specialist animations, a new effects soundtrack or a full diplomacy graph.
- Full war balance remains a separate concern. Across five observers there were 386 declared wars and 12 recorded land battles. No AI or reporting rule was changed in this release.

## Recommended acceptance checklist

- [ ] On actual Windows hardware, extract to a new folder, launch without an SDK and open a copied 6.6 save. Check at 100% and high DPI. Compare Low and High on the same camera. Repeat shutdown with sound enabled.
- [ ] Compare Italy, the US and Iceland at all four target sizes. Open long government, corporate and council lists. Locate the last item, inspect its tooltip and return with Escape.
- [ ] Compare the Andes, Alps, Himalayas, Rockies, tropical coasts and polar rivers. Pan through 180° both ways at different scales. Check illumination, weather, ownership, trade routes and labels in motion.
- [ ] In Germany, China and Russia inspect imports and employment, order construction, wait for payment and completion, then compare supply. In Ethiopia and Iran test shortages, concessions, unaffordable choices, alternative sources and cost explanations. In Brazil review a foreign investment.
- [ ] Run at least 13 months, compare matched-year points and reload with the chart file present, absent and mismatched. Check autosave and a manual slot separately.
- [ ] Recruit, mobilize, split, embark and land. Patrol with a wing. Follow a full trans-Pacific US–China war through naval engagement, battle, losses, an offer and settlement. Check both copies of moving units and repeat with counters only.
- [ ] Start a private named campaign on two PCs. Advance together, disconnect, restart the host and rejoin. Check local controls, history and ready status. Do not share seat codes in bug reports.

## Next cycle

1. Ask Claude to trace seed 1 from declaration to battle initiation and record counting, front assignment, access, sealift and abort reasons before changing AI aggression. Integrate separately in 6.8 after deterministic comparisons.
2. Profile on two physical Windows GPU tiers. Prioritize the slowest passes and test long campaigns with audio, stacked notifications and a crowded map.
3. Finish small-screen panel docking and accessibility, then deepen aviation and naval silhouettes, role-specific motion and regional architecture using only supported data. Finish the inherited artwork provenance review before commercial distribution.
