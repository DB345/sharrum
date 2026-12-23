# Milestone 2 pass mark: final build passes 7 of 10

The mark is 8 of 10 new seeds to 2200. Each round used seeds not seen before. Follows [the second attempt](pass-mark-6.9.md).

| Round | Seeds | Pass | Build |
|---|---|---|---|
| 1 | 26–35 | 4 | decline |
| 2 | 36–45 | 7 | corporate freeze and war bursts fixed |
| 3 | 46–55 | 6 | repeated defaults fixed |
| 4 | 56–65 | **8** | government changes and warming re-centred |
| 5 | 66–75 | 7 | power link bug fixed (final) |

Round 4 met the mark, but on a build with the bug below. Rounds 4 and 5 use the same settings otherwise: 15 of 20 pass. A true rate near 75% meets the mark in only about half of all rounds, so it needs one more real fix, not another try.

| Measure, seeds 66–75 | Result | Target |
|---|---|---|
| Wars in any decade | 6–21 | 3–25 |
| Government changes in any decade | 13–41 | 10–40 |
| World output in 2200, times 1999 | 25–29 | 20–40 |
| Warming by 2100 | 2.08–2.25 °C | at least 2.0 |
| Seeds where the top three change | 10 | 5 |

Seeds 1–5 to 2050 pass every check. 463 of 464 tests pass. The other is a speed limit (`SpeedFiveMeetsTheBudgetWithAnEmptyWorld`). It passes or fails with the load on this shared machine, and the build from before these fixes failed it here too. Check it on a normal PC.

## What changed

1. **Defaults end in a bond swap.** Bonds that matured during a default were pushed back a year at a time and all fell due as it ended, before markets reopened. They are now spread over ten years.
2. **Ceded land carries its debt**, by output, as in a secession.
3. **Power links are sized to the smaller grid, and both sides must be able to pay** (`ai_energy.link_treasury_share` 0.25). A large neighbour could bill Tuvalu, with an economy of $80 million, for up to $38 billion.
4. **Re-centred:** `upheaval_poor` 2.7, `upheaval_rich` 0.85, `climate.degrees_per_gt` 0.00064.

Defaults repeated within ten years: 22 a campaign on seeds 36–45, 13 on 66–75.

## What still fails (seeds 56–75)

| Cause | Seeds |
|---|---|
| Oil use peaks before 2025 (2022, 2024, 2022) | 57, 68, 70 |
| Population check | 67 (Switzerland) |
| 27 wars in one decade | 62 |
| 41 government changes in one decade | 70 |
| East Timor defaults too often | 68 |

An early oil peak is new: earlier rounds peaked in 2026 or later. It is the first thing to fix.
