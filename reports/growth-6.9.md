# Runaway growth, and the fix

Milestone 2, step 3. Full campaigns, 1999–2200, on top of the [default and rivalry fixes](defaults-and-falls-6.9.md). The owner's target for 2200 is 20–40 times 1999 output.

## Cause

Province development compounded at a fixed rate with no slowdown. Afghanistan went from about level 2 to level 795 in seed 1. World output grew 2.4–3.4% a year for two centuries and reached 258–341 times 1999. Technology roughly doubles output, so it was not the main driver.

## Fix

The slowdown reached the target alone but caused other failures, because opinion, taxes and wars had been tuned for permanent 3% growth. Each of the other changes answers one of those.

| Setting | Old | New | Why |
|---|---:|---:|---|
| `development.drift_slow_level` | off | 90 | Drift halves at this level |
| `development.drift_slow_exponent` | – | 4 | Keeps the start as tuned. Gentler curves (1–2) slowed the 2010s and moved the oil peak to 2022 |
| `stability.growth_expectations` | 0 | 1 | The public does not blame a mature economy for growth it can no longer have |
| `stability.tax_pension_tolerance` | 0 | 0.5 | The accepted tax rate rises by half of any pension cost above 8.5% of GDP (`tax_pension_from`). Before, ageing nations sat at their tax ceiling |
| `development.drift_catchup` | 0.3 | 0.5 | Poor nations stayed poor, with high birth rates, for too long |
| `ai_military.war_target_decade` | 12 | 10 | Late decades ran at 20–30 wars. The limit is 25 |
| `migration.max_share_per_year` | 1% | 0.85% | The United Arab Emirates passed five times its 1999 population |

Tried and dropped: a tighter AI deficit target (no clear gain) and a lower `war_justified_min_tension` (no effect: identical state hashes).

## Results to 2200

| Seeds | World output | Most wars in a decade (limit 25) | Government changes in a decade (limits 10–40) | Defaults |
|---|---:|---:|---:|---:|
| 1–5, before | 258–341× | 19–24 | up to 39 | 55–74 |
| 1–5, after | 28–29× | 20–24 | 9–45 | 37–62 |
| 6–15, after (not used for tuning) | 27–30× | 19–30 | 10–41 | 35–106 |

- Yearly growth falls from 3.5% (2000–2019) to about 0.6% (2160–2199).
- About half of nations reach the Automated tier by 2200. Before, nearly all did.

## Against the Milestone 2 pass mark

The mark is 8 of 10 new seeds passing every check. Checked one seed at a time, **6 of 10 pass (seeds 6–15)**:

| Seed | Fails |
|---:|---|
| 7 | `war.aggressor` (the scripted conqueror). As a group the seeds pass this check |
| 9 | `strategy.turnover`: the top three do not change. As a group the seeds pass this check |
| 11 | 30 wars in a decade |
| 14 | 41 government changes in a decade |

- Wars and government changes both stay in range on 8 of 10. The top three change on 9 of 10.
- Seeds 1–5 miss in two places: seed 1 has one decade with 9 government changes, and seed 2 has 45 in the 2130s, during a world recession. Run together, they fail only `politics.changesPerDecade`. Alone, seed 4 also misses the climate range.
- `corporations.churn` passes on all 15 seeds, but some have only 2–5 exits in the last 50 years.
