# Phase 16.2 — Climate response

## Decisions

- Climate Accords open in 2025. The target is a 10% reduction in net emissions per billion dollars of output relative to the untaxed intensity at first signing. Rejoining keeps the target. Signatories apply a six-point opinion penalty to outsiders and countries missing their commitment.
- The carbon tax represents a transition costing 0.35% of annual GDP and cutting industrial and power emissions by 14%. Nonparticipants can avoid that cost. AI nations review policy annually, weighing energy preferences, leader traits, oil and green lobbying, and warming. Existing technology AI handles the two world projects.
- One adaptation can run at a time. Each takes 36 funded months at 0.4% of annual GDP. Default pauses spending and benefits from recurring programs. Cancelling discards progress. Sea walls reduce coastal damage and risk by 80%. Desalination and drought farming cut harvest losses by 35% and 50% respectively, applied successively. Relocation moves 20% of each exposed non-capital cohort to the capital once.
- Commercial fusion removes the nation’s power contribution to the climate meter. The electricity dispatch model continues to track generation by plant. Direct air capture removes carbon each funded month and can draw down previous emissions. Shading lowers temperature temporarily without changing cumulative carbon. It cannot stack across countries. Unilateral operation can cause a storm and a diplomatic incident across a land border. A world project with multiple sponsors avoids that risk.
- `NO_CLIMATE_SOLUTIONS=1 bash scripts/observe.sh 2150-01-01` blocks fusion research, commercial fusion and direct air capture, also preventing geoengineering. Adaptation and accords remain available. The scenario records cumulative floods in January 2150. Default campaigns check the 2100 temperature instead.

## Verification

| Seed | Normal warming in 2100 | No solutions in 2100 | Flooded by 2150 without solutions | Normal signatories in 2100 | Normal adaptations in 2100 |
|---|---:|---:|---:|---:|---:|
| 1 | +2.048°C | +2.385°C | 12 | 93 | 283 |
| 2 | +2.061°C | +2.471°C | 12 | 97 | 273 |
| 3 | +2.042°C | +2.393°C | 10 | 98 | 275 |
| 4 | +2.014°C | +2.346°C | 8 | 97 | 277 |
| 5 | +2.051°C | +2.453°C | 12 | 105 | 274 |

- Both climate checks passed across all five seeds. The normal campaigns completed the coordinated project and had 90–101 nations running capture in 2100. All five restricted campaigns had zero countries with commercial fusion or capture and no completed geoengineering project in 2150.
- The normal sanity command returned 4 for the new-nation ceiling. Counts in 2100 were 18, 10, 11, 6 and 10 against a maximum of 10. The restricted scenario also missed oil peak, all technology eras, changes of government and new-nation targets. No thresholds were changed.
- The Godot 4.4.1 client built without warnings. Verified Energy → Climate response at 1280×720 with nation 183.
- All 297 Release tests passed before and after the performance work. Early benchmarks exceeded monthly limits. Profiling identified repeated diplomacy and trade lookups. The revised loops skip full envoy slots and uncompetitive trade candidates and reuse indexed treaties and country data. Seed 1 retained its January 2010 state hash of `c0a12c2436c2702396720453efd35c7b`. The long campaigns preceded this optimization.
- The final ten-year benchmark passed all seven enforced limits. Monthly pulses took 171.52 ms and monthly snapshots took 23.37 ms. Both exceeded their nominal targets but stayed within the 20% allowance.

## Playtest checklist
1. Open Energy → Climate response (`--nation 183 --energy 4`). Start sea walls and compare the monthly cost with Budget. Try cancelling and restarting.
2. From 2025, sign the Accords and compare net emissions intensity with the target. Try a carbon tax and look for the change in a signatory’s opinion next month.
3. Compare oil and green lobbying under different leaders. Do the AI’s membership decisions reflect the balance of pressure?
4. After Direct air capture, compare removal with unilateral shading. Check the global meter and diplomatic incidents. Try a shared geoengineering project.
5. Complete relocation. Check that coastal populations fall and the capital gains the same residents before normal demographic changes.
