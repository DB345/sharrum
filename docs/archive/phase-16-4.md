# Phase 16.4 — Crisis UI

## Decisions

- Energy → Climate shares the emissions meter and sits beside Climate response. Observers see global figures. Players also see overlapping provincial exposure counts, emergency durations, costs to output and crops, relief policy, displacement and water disputes.
- R alternates between climate zones and Risk. The risk layer shows exposure even before warming causes losses. It distinguishes walls from unprotected low coasts. Province tooltips include current heat and harvest multipliers.
- National warning keys include the player and crisis type so dismissals stay local. Clicking a warning opens Climate. The alert tooltip updates as the remaining duration falls.

## Verification

- Ten focused crisis tests passed. Coverage includes alert expiration, observer mode, cached snapshots, completed walls and flooding.
- Godot 4.4.1 built and ran at 1280×720 with nation 183 after 40 days. Checked the Climate tab and risk legend.
- All 308 Release tests passed. Both enforced ten-year benchmarks passed. Monthly snapshots averaged 20.03 ms on the first run and 17.84 ms on repeat against a nominal 20 ms target. The repeat averaged 0.81 ms per day and 135.64 ms per monthly pulse.
- All five 2050 observer campaigns passed sanity checks. Both Phase 16 climate criteria passed. Four normal campaigns reached +2.0 to +3.5°C by 2100. All five campaigns without climate solutions had flooded provinces by 2150.

| Seed | Normal warming in 2100 (°C) | Normal new nations by 2100 | Flooded by 2150 without solutions |
|---|---|---|---|
| 1 | 2.074 | 19 | 18 |
| 2 | 2.008 | 10 | 11 |
| 3 | 2.039 | 11 | 13 |
| 4 | 1.996 | 11 | 10 |
| 5 | 2.065 | 8 | 13 |

Both longer sanity commands returned 4. The normal runs exceeded the new-nation ceiling in seeds 1, 3 and 4. The no-solutions runs missed the oil peak, technology eras, changes of government and new-nation checks. These categories also failed in Phase 16.2. No thresholds or simulation rules changed.

## Playtest checklist
1. Press N and open Climate. Compare global emissions with the annual rate above the tabs.
2. Close Energy and press R twice. Hover a low coastal province and check its hazards against the Risk legend.
3. Click a crisis warning. Check the duration in Climate, then change relief in Budget and advance a month.
4. Switch to observer mode. Global figures should remain and national crisis warnings should clear.
