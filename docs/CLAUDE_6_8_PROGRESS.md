# Alpha 6.8 — simulation track (Claude)

Branch `claude/alpha-6.8-simulation`, based on `chatgpt/meridian-alpha` @ a8aef70 (latest at start; nothing newer). Rendering, UI and assets are out of scope (ChatGPT owns the 6.7 visual overhaul).

| # | Item | Status |
|---|---|---|
| 1 | War/battle gap (declarations without fighting) | **Fixed** — see below |
| 2 | AI war duration and aggression balance | Not started |
| 3 | War goals, peace and occupation (Phase 6) | Not started |
| 4 | Economic recession investigation | Not started |
| 5 | Domestic politics (Phase 4) | Not started |
| 6 | Diplomacy (Phase 5) | Not started |
| 7 | Simulation performance | Not started |

## 1. War/battle gap

**Symptom.** Alpha 6.6 observer campaigns recorded dozens of wars and about one land battle. Seed 1 to 2030: 42 wars, 1 battle, 37 white peaces, longest war 0.4 years.

**Trace.** Instrumenting `EndWar` showed every war ended in `LogisticsSystem.Ai` (the "unsustainable war" branch), most on the day of declaration, before any army moved. Movement, pathing, contact and battle recording were not at fault: the wars simply ended first.

**Root cause.** `LogisticsSystem.Sustainability` measured supply runway as `inventory / (burn − Produced)`, where `Produced` is last month's procurement. Procurement is capped at the depot shortfall (`Requirement − Inventory`), so a peacetime nation with a near-full depot "produces" almost nothing, and the runway can never exceed `stockMonths` (3). Sustainability = months / (2 × aiUnsustainableMonths) = at most 3 / 8 = 0.375, against an AI peace threshold of 0.35. Any depot below about 93 % full made every war unsustainable on day one, and the AI sued for a white peace, which the other side accepted.

Secondary: small nations' procurement budgets cannot even cover training use, so their depots sit at zero; and the mobilization AI went to full mobilization in every war because all wars open at about −0.5 warscore ("losing").

**Fix.**
- `LogisticsSystem.Capacity`: monthly purchasing capacity per consumable (procurement pool shared by wartime use value and funding, domestic up to the industry limit, imports at a premium). Sustainability uses `max(Produced, Capacity)`.
- `logistics.json rules.aiPeaceGraceMonths = 4`: the logistics AI does not seek peace on supply grounds during a war's first four months. A side with empty depots fights at reduced strength (existing store factor) and loses battles rather than leaving with a white peace.
- `rules.aiMobilizeWarscore = 10`: full mobilization only when the side's warscore is below −10; otherwise partial.

- Trade (pre-existing bug found by a test that only passed through the old mobilization side effect): the blockade cut was applied as a gravity weight and then normalized, so a blockaded nation's own cut cancelled out and its trade never fell. `TradeModel` now multiplies route volume by the cut; closed chokepoint routes still drop out and divert.

No save-format change: the new values are content rules.

**Tests.** Full suite 420/421; the one failure, `RunnerTests.SpeedFiveMeetsTheBudgetWithAnEmptyWorld` (wall-clock), fails identically on a8aef70 on this 4-core cloud machine (57–85 days/s against 120). `WarBattleTests` (new): a well-funded nation can sustain a war's opening; an unsustainable war is still fought through the grace period; seed-1 observer to 2006 has at least one land battle per declared war and no white peace inside a war's first month. `LogisticsTests.TheAiEndsAWarItCannotSustain` now runs past the grace period. `IndustryTests.TheFirstYearKeepsOutputCloseToTheStart` checks only nations that did not mobilize (seed 7 now has a real China–Taiwan war in March 1999 with the US mobilizing as Taiwan's guarantor).

**Numbers (seed 1, 1999 → 2030).**

| | Alpha 6.6 | Alpha 6.8 |
|---|---|---|
| Wars started | 42 | 51 |
| Land battles | 1 | 100 |
| Decisive (attacker / defender) | 5 / 0 | 27 / 7 |
| White peaces | 37 | 14 |
| Provinces ceded | 0 | 17 |
| Longest war | 0.4 yr | 0.8 yr |

Five-seed 2050 comparison: see below.

## Known issues / for later items
- Wars are still short (under a year). Item 2.
- Early unhistorical wars (China–Taiwan in 1999 on seed 7). Item 2.
- Small nations cannot afford even training-level supply. Item 2 or 4.
- The observer's single-date "nations in recession" depth check flips between runs; item 4.
