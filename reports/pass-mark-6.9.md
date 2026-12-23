# Milestone 2 pass mark: 7 of 10

Ten new seeds (36–45) to 2200. The mark is 8. The previous build passed 4 of 10 (seeds 26–35).

| Measure | Before (26–35) | Now (36–45) | Target |
|---|---|---|---|
| Seeds passing every check | 4 | **7** | 8 |
| Wars in any decade | 6–34 | 6–21 | 3–25 |
| Government changes in any decade | 9–37 | 13–42 | 10–40 |
| Mergers and failures in the last 50 years | 0–15 | 18–48 | some |
| World output in 2200, times 1999 | 26–30 | 26–31 | 20–40 |
| Seeds where the top three change | 10 | 10 | 5 |

Seeds 1–5 to 2050 pass every check. All 463 tests pass.

## What changed

1. **Corporate freeze.** AI governments named national champions but never dropped them, and a champion cannot be bought. By 2200 nearly every corporation was a champion. AI governments now review their champion: a 3% chance per quarter, 6% under globalist or reformist leaders (`ai_corporation.champion_drop_chance`).
2. **War bursts.** World tension slows new wars when the last decade was violent, but too weakly. `war_tension_power` 2 → 3 and `war_justified_min_tension` 0.23 → 0.15. Truces last 15 years, not 10. The truce alone helped little.
3. **Quiet decades.** `regime_grace_months` 72 → 54, and coups and suspended constitutions about 15% more likely (`upheaval_poor` 2.45, `upheaval_rich` 0.77).

Settings were chosen on seeds 1–4 and checked once on 36–45.

## What still fails

| Seed | Fails |
|---|---|
| 37 | warming by 2100 is 1.98 °C (minimum 2.0) |
| 40 | 42 government changes in the 2190s (limit 40); North Korea defaults too often |
| 41 | Ganjistan defaults too often |

Ethiopia did not fail here, but it did in seed 26 and in one tuning run. It ends near 330–370 million people. The check allows five times the 1999 population. The limit has not been changed.

Next: nations stuck in repeated default, the cause of two of the three failures.
