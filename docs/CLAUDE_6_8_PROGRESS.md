# Alpha 6.8 — simulation track (Claude)

Branch `claude/alpha-6.8-simulation`, based on `chatgpt/meridian-alpha` @ a8aef70 (latest at start; nothing newer). Rendering, UI and assets are out of scope (ChatGPT owns the 6.7 visual overhaul).

| # | Item | Status |
|---|---|---|
| 1 | War/battle gap (declarations without fighting) | **Fixed** — see below |
| 2 | AI war duration and aggression balance | **Done** — see below |
| 3 | War goals, peace and occupation (Phase 6) | **Done** — see below |
| 4 | Economic recession investigation | **Done** — see below |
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

**Five seeds, 1999 → 2050** (seed 1 on a8aef70 reproduces the reported campaign exactly: 76 wars, 1 battle). Observer sanity checks PASS on all five seeds before and after.

| Seed | Wars 6.6 → 6.8 | Land battles | Decisive (att/def) | White | Provinces ceded | Longest war (yr) |
|---|---|---|---|---|---|---|
| 1 | 76 → 82 | 1 → 144 | 15/1 → 39/16 | 60 → 27 | 0 → 21 | 0.4 → 3.3 |
| 2 | 93 → 79 | 6 → 145 | 25/1 → 44/10 | 67 → 24 | 0 → 18 | 0.1 → 3.2 |
| 3 | 74 → 88 | 1 → 183 | 14/3 → 46/7 | 57 → 35 | 0 → 23 | 0.7 → 1.0 |
| 4 | 72 → 93 | 1 → 128 | 17/0 → 40/15 | 54 → 38 | 1 → 10 | 0.7 → 10.0 |
| 5 | 71 → 76 | 3 → 174 | 15/1 → 38/14 | 55 → 24 | 0 → 21 | 0.5 → 1.2 |
| **Total** | **386 → 418** | **12 → 774** | **86/6 → 207/62** | **293 → 148** | **1 → 93** | |

Run time to 2050 is unchanged (110–157 s per seed on both).

## 2. War duration and aggression

**After item 1**, about 70 % of wars ended at 0.3 years: exactly when the 4-month grace period expired. Instrumented again: both sides' ammunition depots were empty by month four, and the logistics AI then quit wars it was winning or drawing.

**Causes and fixes.**
- *Every unit burned full wartime supply the moment its nation was at war*, idle garrisons included (China's wartime missile use was about 9× what it could buy). New `LogisticsSystem.OperationalBurn`: armies on the move, in battle, retreating, at sea or outside home territory, air wings on missions and fleets away from their home zone use the full rate; forces in reserve use `warReserveUse` (0.3). Battle days still add their own use. Depot targets are unchanged.
- *Mobilized nations bought no more supplies.* `procurementSurge` [1, 1.6, 2.5] by mobilization level raises the share of the military budget spent on consumables (the budget itself is unchanged).
- *Supply decided wars directly.* Short supply already weakens combat; the logistics AI now sues for peace on supply grounds only once war exhaustion reaches `aiSupplyPeaceExhaustion` (6 of 20).
- *Tension opened at its cap.* `MilitaryAiSystem.Tension` counted the decade before 1999 as calm (0 wars against 6 expected → (7/1)² = 49, capped at 8), so the AI began eight times as aggressive as normal and every hotspot fought in early 1999. Pre-campaign years now count at the target rate; tension opens at 1.
- *Rivalries went to war almost at once.* `ai_military.war_chance` 0.4 → 0.12 per quarterly check. Tension still steers the decade total toward `war_target_decade` (12), so wars spread over time and pairs instead of firing the hottest rivalries together.

**Seeds 1–3, 1999 → 2030** (after item 1 → after item 2): median war length 0.3 → 0.5 years; wars of a year or more 4 → 28 of about 107; white peaces 47 → 13; wars per decade 10–17 → 9–15. Five-seed 2050 figures are under item 3 (items 2 and 3 were verified together).

**Test note.** In the item-2-only state, `BrakesTests.AConquerorIsSanctionedAndFacesACoalition(seed 3)` failed (no sanction inside its 3-year window); it passes on a8aef70 and with item 3 applied (sanctioned after 396 days). Items 2 and 3 are committed separately but were verified together.

## 3. War goals, peace and occupation

**Audit (seeds 1–3 to 2030, after item 2).** Occupation barely happened: 0–4 provinces held by an enemy at any yearly snapshot, worldwide. Only 36 of about 107 settlements ceded land; most were "reparations, humiliate". 90 % of wars use the rival cause, whose goal is the enemy capital (claim wars target their claims).

**Causes and fixes.**
- *Sieges scaled linearly with infrastructure*: `days = 30 × urban × (1 + 0.1 × (infra − 1))`. Developed regions now reach infrastructure 8–32, so Taipei needed about 246 days at the reference force and Baghdad about 150 (300 with Iran's two units), against wars of about six months. New `MilitaryModel.ControlDays` scales logarithmically: `1 + control_infra × ln(infra)` with `control_infra` 0.1 → 0.25 (infra 2.7 → ×1.25, 16 → ×1.69, 32 → ×1.87).
- *Winners settled at the first sign of advantage.* The AI took peace as soon as warscore reached `peace_min_warscore` (20), mostly from battles, before occupying anything. `MilitaryAiSystem.Pressing`: a winning AI fights on for its goal (an attacker until it holds its goal provinces or the enemy capital; a defender until its own land is clear) unless the war is `peace_press_months` (12) old, warscore reaches `peace_press_warscore` (50) or its own exhaustion reaches `peace_press_exhaustion` (6).

**Seeds 1–3, 1999 → 2030** (item 2 → item 3): provinces ceded 52 → 80; settlements ceding land 36 → 46; white peaces 13 → 6; land battles 390 → 448. The top-3 province share stays about 0.26 (no snowballing).

**Tests.** `WarBattleTests.DevelopedProvincesTakeLongerButNotMostOfAYearToControl`, `AWinnerPressesForItsGoalBeforeSettling`.

**Five seeds, 1999 → 2050, items 1–3 together** (a8aef70 → this branch). Full suite 424/425 (only the wall-clock speed test fails, as on a8aef70).

| Seed | Wars 6.6 → 6.8 | Land battles | Decisive (att/def) | White | Provinces ceded | Longest war (yr) |
|---|---|---|---|---|---|---|
| 1 | 76 → 75 | 1 → 359 | 15/1 → 56/15 | 60 → 2 | 0 → 57 | 0.4 → 4.1 |
| 2 | 93 → 75 | 6 → 353 | 25/1 → 49/18 | 67 → 8 | 0 → 64 | 0.1 → 10.0 |
| 3 | 74 → 75 | 1 → 277 | 14/3 → 52/14 | 57 → 7 | 0 → 47 | 0.7 → 7.1 |
| 4 | 72 → 82 | 1 → 329 | 17/0 → 61/9 | 54 → 9 | 1 → 80 | 0.7 → 3.5 |
| 5 | 71 → 71 | 3 → 351 | 15/1 → 47/14 | 55 → 10 | 0 → 75 | 0.5 → 3.3 |
| **Total** | 386 → 378 | 12 → 1669 | | 293 → 36 | 1 → 323 | |

**Sanity: FAIL on one check, `politics.changesPerDecade`** (range 10–40): seed 4 has 44 government changes in the 2020s. Changes per seed rose from 104–119 to 120–161 (coups 48–73 against 49–59; more revolutions and collapses), consistent with real war exhaustion, defeats and the doubled number of "humiliate" settlements feeding legitimacy and approval. Carried to item 5 (domestic politics); not yet fixed.

## 4. Economic recession investigation

**Symptom.** Observer depth checks flagged 98–104 nations "in recession" on single dates; the 6.6 handoff noted 59 nations entering recession together in January 2010.

**Monthly trace (seed 1, 1999 → 2030).** Most months 0–5 nations are in recession, but single months spike to 30–155 (155 in January 2022, 122 in March 2011, 20–60 most Marches) and fall back the next month. 24 months had more than 30 nations in recession.

**Chain of causes.**
1. Decomposing GDP changes: the spikes are manufacturing and tech output falling at once in 100–150 nations and recovering the next month (January 2022: manufacturing −791, tech −1,090; February: +608, +866).
2. Each follows a world goods shortage one month earlier: the tech-input shortage penalty jumps from 0.0005 to 0.11 (February 2011) or 0.004 to 0.13 (December 2021), and industry output drops from 0.98 to about 0.92.
3. The good is semiconductors: unmet demand jumps to 19–24 % while the price sits at 0.45–0.50 of base (prices follow world capacity, not allocation). In February 2011 the United States drops out of chip supply (world supply 3,177 → 1,800) because its chip line's availability falls from 0.99 to 0.40 in one month.
4. The US line lost its inputs: rare earths were 14–26 % unmet even with world supply above demand, an allocation shortfall from trade restrictions on a concentrated supplier. Industry availability responds to input shortages in the same month (half the weighted average plus half the worst input), with no stock buffer, so the shortfall cascades through chips into electronics, machinery, vehicles, aerospace and consumer goods worldwide.
5. The business-cycle classifier had no persistence: one month below trend (−2 %) and falling was a recession, with its stability cost.

**Fix.** `FinanceSystem.CyclePhase`: a recession needs `recessionMonths` (2) consecutive months below trend and falling; `NationFinance.Slump` counts them (new field; older saves load it as 0). Seed 1 to 2030: worst month 155 → 39 nations, mean 7.4 → 0.9, months above 30 nations 24 → 2. The remaining peaks are genuine two-month downturns (the late-2015 lithium embargo, 2028).

**Effect on play.** The phase is only reported: the finance view's label and, for human players, the cabinet's "Recession" alert. Despite the 6.6 handoff ("Recession costs stability"), no system reads it, so the five-seed 2050 run is identical to item 3 in wars and politics (state hashes differ only through the new field). The fix removes false recession alerts and false depth-check failures; the output gap, which does drive inflation and rates, is unchanged. Full suite 425/426 (only the wall-clock speed test). The five-seed run still fails `politics.changesPerDecade` (item 5).

**Tried and dropped.** A plant input buffer (input factor falls 40 % of the way toward a shortage per month, recovers at once) cut the worst month only from 155 to 136 on its own, while changing industry behaviour everywhere. Not kept.

**Not changed (for the owner).** The chip and rare-earth cascade is real model behaviour: a single allocation gap can still halve a major producer's chip output for a month. Prices do not rise in allocation shortages. Annual growth is smooth: only 0–8 nations a year have negative growth, apart from shocks such as 2022 (58). Whether the world economy should be more volatile is a design call.

**Tests.** `RecessionTests.AOneMonthDipIsNotARecessionButASustainedSlideIs`.

## Known issues / for later items
- Wars per decade climb to 17–22 in the 2030s–2040s against `war_target_decade` 12; two seeds have wars of 7–10 years (the 10-year cap). Tension or the war-cap needs another look.
- Seed 4 has a war that reaches the 10-year cap (`war_max_years`) while most wars still last under a year. Item 2.
- `scripts/observe.sh`: the headless runner writes reports under `src/Meridian.Headless/reports/`, so the script's `cp` and sanity step fail silently (pre-existing). Sanity above was run by hand.
- China–Taiwan still breaks out in 1999–2000 on most seeds (overwhelming Chinese power edge over Taiwan plus the US guarantee weight). Candidate for a deterrence/great-power restraint rule.
- Small nations cannot afford even training-level supply. Item 2 or 4.
- The observer's single-date "nations in recession" depth check flips between runs; item 4.
