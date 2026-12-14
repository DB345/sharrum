# Phase 15 — Offshoring and automation

## Decisions

- Each nation can place one production contract per sector abroad. Consumer goods, semiconductors and medicine represent manufacturing capacity. Medicine has no separate market good. The trade adjustment counts cheaper inputs and retained profits together as savings. Factory orders do not create market inventory.
- Advanced and Post-industrial owners use last month’s manufacturing output. Each contract covers up to 8% of manufacturing and 2.5% of host GDP at signing. Wage savings use relative GDP per person less route costs. War, embargo, lost routes or a lost wage advantage interrupt savings and investment.
- The AI reviews hosts annually in nation order, staggered by month. First-year savings must exceed setup and neither party can be a rival. A new strategic rivalry triggers a return at the next monthly review. Players can accept the risk.
- Jobs are estimated as a share of the workforce and affect Labor support. Active investment raises manufacturing output and Industry in the host capital. Automated returns slow host development for three years. The Automated tier offsets aging by retaining capacity equal to a quarter of the retired population.
- Existing AI workforce research starts a one-time displacement shock and reduces return costs from 50% to 5% of contract value. Retraining accelerates re-employment and basic income reduces hardship. The AI retrains until displacement falls to 1%. Policy benefits pause during default and move bills carry forward.
- The workforce sanity report counts eligible transfers by 2050 and checks that the first adoption occurs after 2060 in a majority of completed 2150 campaigns. Earlier campaigns skip the late check.

## Verification

- All five observer campaigns completed 1999–2150. The Phase 15 checks passed in all five. Results by seed follow.

| Seed | Contracts opened | Returns | Automated returns | First adoption | Automated nations in 2150 |
|---|---:|---:|---:|---:|---:|
| 1 | 552 | 541 | 481 | 2074 | 188 |
| 2 | 534 | 525 | 477 | 2065 | 189 |
| 3 | 516 | 507 | 467 | 2068 | 189 |
| 4 | 519 | 516 | 471 | 2066 | 195 |
| 5 | 528 | 522 | 466 | 2072 | 191 |

- The first balance pass produced a stability penalty near eight on a −3 to +3 scale. Peak government changes reached 111–158 per decade. Reducing the unemployment coefficient from 100 to 6.25 limits initial pressure to half a point before relief. The second five-seed run passed war frequency and cut peak changes to 32–41.
- Two wider politics checks remain red. Seeds 1 and 2 recorded 41 government changes in the 2130s and 2120s respectively against a ceiling of 40. Seeds 1 and 5 produced 11 new nations by 2100 against a ceiling of 10. No thresholds were changed.
- A real version 2 campaign loaded and advanced one day. Godot 4.4.1 built and rendered Trade → Workforce at 1280×720 with nation 183.
- The isolated ten-year Release benchmark passed all seven enforced checks. Monthly pulses averaged 159.54 ms and monthly snapshots 23.56 ms, over nominal targets of 150 and 20 ms but within the 20% allowance.
- All 284 Release tests passed in the final isolated run, including determinism, migration, policy funding, embargo and strategic return coverage.

## Playtest checklist

1. Start with `--nation 183 --trade 4`. Compare the highest savings with a non-rival host and check the setup bill in next month’s budget.
2. Move medicine to a rival. Check the alert, Labor support and the price to bring the sector home.
3. Switch to the host and check ownership, jobs and foreign investment. Watch development after an automated exit.
4. After AI workforce, compare the new reshoring price and try basic income, retraining and no intervention. Compare stability, unemployment and monthly spending.
