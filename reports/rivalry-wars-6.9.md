# Why rivalry wars climb, and the fix

Milestone 2, steps 1 and 2. Full campaigns, 1999–2200, one change at a time. The baseline is [baseline-6.9.md](baseline-6.9.md).

## Cause

1. **Escalation ignored the world-tension brake.** Plain declarations slow down when the world is already at war. Border conflicts that escalated into wars did not. In seed 1, wars that began as border conflicts rose from 9 to 78 per 20 years, while plain declarations fell from 14 to 6. That is why lowering `war_justified_min_tension` alone had no effect.
2. **Rivalries never ended.** Naming a military rival costs 60 opinion, and 25 is enough to justify a war. An existing rivalry was not checked against opinion again. Military rivalries rose from 42 to 160 in seed 1, and most late wars repeated an earlier pairing.

## Fix

- `ai_conflict.escalate_min_tension` (0.1): escalation slows with world tension, down to this floor. 1 turns it off.
- `diplomacy.rival_settle_years` (20): a war settles a military rivalry between the two war leaders for this long, twice the truce. 0 turns it off.

## Results

| Seed | Setting | Wars, 2000–2199 | Most wars in a decade (limit 25) | Most government changes in a decade (limit 40) | Rivalry share, last 80 wars | Changed a border | In default 2200 |
|---:|---|---:|---:|---:|---:|---:|---:|
| 1 | Neither | 552 | 43 | 48 | 90% | 30% | 7 |
| 1 | Tension only | 369 | 26 | 50 | 94% | 28% | 6 |
| 1 | Settling only | 282 | 20 | 39 | 68% | 26% | 18 |
| 1 | **Both** | 306 | 22 | 36 | 66% | 26% | 10 |
| 2 | Neither | 411 | 34 | 59 | 94% | 22% | 6 |
| 2 | Tension only | 362 | 29 | 48 | 88% | 28% | 4 |
| 2 | Settling only | 339 | 27 | 34 | 61% | 36% | 4 |
| 2 | **Both** | 302 | 25 | 44 | 58% | 40% | 7 |
| 3 | Neither | 520 | 38 | 46 | 86% | 24% | 5 |
| 3 | **Both** | 359 | 27 | 57 | 64% | 39% | 5 |

With the two settings neutral, seed 1 reproduced the baseline state hash exactly.

## Reading the results

- Wars fall on all three seeds. Seeds 1 and 2 meet the limit and seed 3 misses it by two in one decade (the 2180s).
- Settling does most of the work. On two seeds, the tension brake adds no clear gain on top of it: better on seed 2, slightly worse on seed 1.
- Government changes are not fixed. They fell on seeds 1 and 2 and rose on seed 3. This needs its own work (Milestone 2, step 5).
- Seeds 4 and 5 were not run to 2200 with these settings.

Each observer report now has `war.causes`: for every decade, how wars began (`declared`, `escalated`, `losses`), their cause, median opinion and strength ratio, and how many repeated an earlier pairing. The yearly series adds military rivalries, non-aggression pacts and world tension.
