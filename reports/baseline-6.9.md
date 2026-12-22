# Alpha 6.9 base: five campaigns to 2200

Seeds 1–5, 1 January 1999 to 1 January 2200, after combining market bonds due in the same month. No balance settings changed. Content `243fead114fd`. Reproduce with `scripts/observe.sh 2200-01-01`.

**Result: sanity FAIL on two checks,** `war.warsHappen` and `politics.changesPerDecade`. Alpha 6.8 fails the same two. They are Milestone 2 work. The same seeds to 2050 pass every check.

| Seed | Wars per decade, min–max | Government changes per decade, min–max | World output 2200 (1999 = 1) | In default 2050 → 2200 | Mean stability 2025 → 2200 | Top tier 2200 | New in top three | Warming 2200 | State hash |
|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|
| 1 | 11–43 | 18–48 | 272× | 4 → 7 | 1.24 → 0.63 | 199 of 202 | 1 | 4.3 °C | `a332e60ccb44` |
| 2 | 7–34 | 14–59 | 315× | 0 → 6 | 1.30 → 0.43 | 199 of 199 | 1 | 5.3 °C | `6d70f59b7235` |
| 3 | 10–38 | 20–46 | 306× | 4 → 5 | 1.26 → 0.83 | 205 of 206 | 1 | 4.5 °C | `ef302e930d95` |
| 4 | 9–40 | 19–48 | 301× | 0 → 9 | 1.12 → 0.68 | 202 of 204 | 1 | 4.1 °C | `26141085caa3` |
| 5 | 9–45 | 14–48 | 300× | 6 → 12 | 1.30 → 0.69 | 205 of 207 | 1 | 4.6 °C | `42faedebe408` |

## The last 80 wars of each campaign

| Seed | Rivalry wars | Changed a border | Median length (years) |
|---:|---:|---:|---:|
| 1 | 90% | 30% | 0.3 |
| 2 | 94% | 22% | 0.7 |
| 3 | 86% | 24% | 0.5 |
| 4 | 92% | 28% | 0.3 |
| 5 | 82% | 31% | 0.4 |

## Wars started by decade

| Seed | 2000s | 2010s | 2020s | 2030s | 2040s | 2050s | 2060s | 2070s | 2080s | 2090s | 2100s | 2110s | 2120s | 2130s | 2140s | 2150s | 2160s | 2170s | 2180s | 2190s |
|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| 1 | 11 | 12 | 15 | 17 | 12 | 16 | 20 | 30 | 30 | 28 | 36 | 27 | 39 | 35 | 34 | 37 | 32 | 37 | 41 | 43 |
| 2 | 7 | 7 | 10 | 8 | 12 | 12 | 17 | 21 | 21 | 27 | 21 | 26 | 21 | 29 | 32 | 22 | 25 | 31 | 34 | 28 |
| 3 | 10 | 11 | 15 | 16 | 19 | 21 | 22 | 28 | 26 | 34 | 32 | 27 | 31 | 30 | 37 | 38 | 31 | 35 | 27 | 30 |
| 4 | 9 | 9 | 10 | 13 | 13 | 16 | 20 | 15 | 17 | 20 | 34 | 23 | 30 | 30 | 32 | 28 | 38 | 32 | 28 | 40 |
| 5 | 9 | 10 | 12 | 14 | 18 | 20 | 17 | 19 | 16 | 24 | 24 | 24 | 24 | 26 | 27 | 28 | 35 | 34 | 30 | 45 |

## Bonds and speed

| Seed | Most bonds held by one nation, 1 January 2059 | Median |
|---:|---:|---:|
| 1 | 120 | 84 |
| 2 | 119 | 84 |
| 3 | 108 | 84 |
| 4 | 108 | 84 |

Seed 5 was not sampled at 2059. The limit is 200. The improvement plan measured a typical nation at 683 before the fix.

The finance system took 10.8–11.6 s per 201-year campaign. Total times (469–597 s) were measured with four campaigns sharing a four-core machine, so do not compare them with single-campaign runs.
