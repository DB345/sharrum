# Late defaults and government falls, and the fix

Milestone 2, step 5. Full campaigns, 1999–2200, on top of the [rivalry-war fixes](rivalry-wars-6.9.md).

## Cause

Defaults rose from 33 (2000–2024) to 269 (2175–2199) across seeds 1–4. Falling growth and rising social needs put more nations in deficit, and two faults turned deficits into repeated defaults:

1. **The AI did not repair its budget.** A promised or lobbied tax cut undid every tax rise in the same review, even in a debt crisis. Taxes sat 1 point above normal while deficits ran at 6–7% of GDP. The AI also never counted itself as cornered, so it never reached its last step, trimming social spending.
2. **One default led to the next.** A default added two rating notches for ten years. That alone was enough to close bond markets to a nation with debt near 110% of GDP, so its next maturing bond caused another default. In 2075–2099, 99 of 140 defaults happened with markets closed, 98 of them only because of the mark.

Defaults then brought governments down: by 2175–2199, 32% of government changes came within three years of a default. War was the other common factor: 32% came within three years of one.

## Fix

- `ai_economy.crisis_promises` (0): the share of a promised tax cut the AI keeps in a debt crisis. 1 restores the old behaviour. Outside a crisis, promises hold as before.
- `finance.default_notches` 2 → 1: the default mark still lasts ten years but costs one notch.

## Each fix alone, seeds 1 and 3, to 2130

| Setting | Defaults, seed 1 + 3 | Government changes, seed 1 + 3 |
|---|---:|---:|
| Neither | 310 | 711 |
| Promises only | 93 | 595 |
| One notch only | 172 | 654 |
| **Both** | 79 | 602 |

## Both fixes, to 2200

| Seed | Most wars in a decade (limit 25) | Before | Most government changes in a decade (limit 40) | Before | In default 2200 | Before |
|---:|---:|---:|---:|---:|---:|---:|
| 1 | 24 | 22 | 32 | 36 | 0 | 10 |
| 2 | 20 | 25 | 37 | 44 | 0 | 7 |
| 3 | 22 | 27 | 33 | 57 | 0 | 5 |
| 4 | 21 | 23 | 34 | 34 | 2 | 7 |
| 5 | 19 | not run | 39 | not run | 2 | not run |

Across seeds 1–4, 2000–2199: defaults 1,214 → 269, repeat defaults within ten years 448 → 102, revolutions and collapses 558 → 348.

## Reading the results

- `war.warsHappen` and `politics.changesPerDecade` pass on all five seeds to 2200. Both failed at the 6.9 baseline.
- **`corporations.churn` now fails on seed 5**: no merger or bankruptcy from 2149 to 2199. Late turnover was already thin (seed 2 had one event in that window at baseline), and total exits across the five seeds rose from 268 to 430. It is a separate weakness, still open.
- Seed 5 is close to the limit, with 39 government changes in one decade.
- World stability still falls over the campaign. The main remaining causes are slower growth, inflation and the business cycle, unmet social needs, and falling legitimacy.
- World output still grows 258–341×, against a target of 20–40×. That is step 3.

Each observer report now has `falls`: by 25-year period, the 24 months before each default, the state of each government that fell, what drives world stability, and the nations that repeat most. It only reads the state: adding it left seed 1's 2200 hash unchanged.
