# Meridian balance report

50 distinct observer campaigns, 1999–2200. Content `d60c9957a0af`.

## Distributions

Each campaign contributes one observation per row. Decade rows pool the twenty complete decades per campaign. Quartiles use inclusive linear interpolation.

| Measure | Minimum | P25 | Median | P75 | Maximum |
|---|---:|---:|---:|---:|---:|
| Wars started | 221 | 268.25 | 280.5 | 293.75 | 323 |
| Government changes | 395 | 436 | 449 | 461.75 | 537 |
| New nations by 2100 | 2 | 3 | 4 | 6 | 10 |
| Oil demand peak year | 2024 | 2030 | 2032.5 | 2035 | 2041 |
| Largest GDP share in 2200 (%) | 14.025 | 16.751 | 18.698 | 21.454 | 30.645 |
| Warming in 2100 (°C) | 2.023 | 2.101 | 2.129 | 2.161 | 2.209 |
| Warming in 2200 (°C) | 5.147 | 5.484 | 5.761 | 6.031 | 6.854 |
| Corporations in 2200 | 18 | 22.25 | 25 | 27 | 30 |
| Nations in 2200 | 198 | 201 | 203 | 205 | 210 |
| New entrants to the top three in 2200 | 0 | 1 | 1 | 1 | 2 |
| Wars per decade | 3 | 11 | 14 | 17 | 25 |
| Government changes per decade | 9 | 19 | 23 | 26 | 42 |

Top-three churn counts changes in membership since 1999. Reordering alone does not count.

## Sanity checks

The 80% target requires 40 of 50 campaigns. **40 of 50 (80%) passed every campaign check together.**
Across all campaigns, 0 nations exceeded the repeated-bankruptcy limit.

Decade checks require every decade of a campaign to pass. The original cross-seed checks run separately and retain their own thresholds.

| Check | Passed | Rate |
|---|---:|---:|
| strategy.turnover | 45/50 | 90.0% |
| economy.populationPlausible | 47/50 | 94.0% |
| politics.changesPerDecade | 47/50 | 94.0% |
| trade.oilPeak | 49/50 | 98.0% |
| climate.warming | 50/50 | 100.0% |
| corporations.capture | 50/50 | 100.0% |
| corporations.churn | 50/50 | 100.0% |
| deterrence.validity | 50/50 | 100.0% |
| diplomacy.blocsSurvive | 50/50 | 100.0% |
| diplomacy.councilActive | 50/50 | 100.0% |
| diplomacy.opinionBalanced | 50/50 | 100.0% |
| economy.tiersShiftUp | 50/50 | 100.0% |
| energy.blackouts | 50/50 | 100.0% |
| energy.priceIndex | 50/50 | 100.0% |
| energy.variableShare2050 | 50/50 | 100.0% |
| energy.worldTwh2023 | 50/50 | 100.0% |
| intelligence.activity | 50/50 | 100.0% |
| politics.electionsOnSchedule | 50/50 | 100.0% |
| politics.newNations2100 | 50/50 | 100.0% |
| strategy.concentration | 50/50 | 100.0% |
| strategy.nations | 50/50 | 100.0% |
| tech.allErasReached | 50/50 | 100.0% |
| tech.leaderEraGap | 50/50 | 100.0% |
| trade.pricesInBounds | 50/50 | 100.0% |
| trade.pricesNotStuckAtCeiling | 50/50 | 100.0% |
| war.aggressor | 50/50 | 100.0% |
| war.airForcesExist | 50/50 | 100.0% |
| war.airWar | 50/50 | 100.0% |
| war.conflicts | 50/50 | 100.0% |
| war.duration | 50/50 | 100.0% |
| war.mapHolds | 50/50 | 100.0% |
| war.navalWar | 50/50 | 100.0% |
| war.naviesExist | 50/50 | 100.0% |
| war.warsHappen | 50/50 | 100.0% |
| workforce.automation | 50/50 | 100.0% |
| workforce.offshoring | 50/50 | 100.0% |
