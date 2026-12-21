# Alpha 6.8 — simulation track (Claude)

Branch `claude/alpha-6.8-simulation`, based on `chatgpt/meridian-alpha` @ a8aef70 (latest at start; nothing newer). Rendering, UI and assets are out of scope (ChatGPT owns the 6.7 visual overhaul).

| # | Item | Status |
|---|---|---|
| 1 | War/battle gap (declarations without fighting) | **Fixed** — see below |
| 2 | AI war duration and aggression balance | **Done** — see below |
| 3 | War goals, peace and occupation (Phase 6) | **Done** — see below |
| 4 | Economic recession investigation | **Done** — see below |
| 5 | Domestic politics (Phase 4) | **Done** (churn and fiscal doom loop) — see below |
| 6 | Diplomacy (Phase 5) | **Done**: the council condemns aggression; condemnations no longer spread hostility; only involved great powers veto — see below |
| 7 | Simulation performance | **Done**: about −27 % runtime to 2050, no behaviour change; speed test now measures steady state — see below |
| 8 | Alliances as a deterrent (follow-up) | **Done** — see below |
| 9 | Realistic starting forces (follow-up) | **Done** — see below |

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

## 5. Domestic politics: government churn

**Symptom.** After items 1–3 the five-seed 2050 sanity check failed `politics.changesPerDecade` (10–40 changes of government worldwide per decade): seed 4 had 44 in the 2020s, and changes per seed rose from 104–119 to 120–161.

**Breakdown** (instrumented runs, five seeds 1999 → 2050, base a8aef70 → after item 4):

| kind | base | item 4 |
|---|---|---|
| coup | 282 | 315 |
| collapse | 46 | 83 |
| revolution | 25 | 50 |
| defeat (government falls after a lost war) | 16 | 41 |
| backslide / settled / reform | 105 / 59 / 28 | 110 / 66 / 24 |

New wars directly explain only the defeats. Most of the rise is churn: a second change in the same nation within four years went from 98 to 178 (collapse → coup 33, collapse → revolution 27, coup → collapse 25). China and Vatican City alone cycle through collapse, transitional rule, revolution and collapse again, in the base too.

**Chain of causes.**
1. Stability traces of the cycling nations: the persistent term is "Debt default" (−2.0 for the whole exclusion period), on top of transitional rule (−1.5 status, −0.6 government) once they collapse. Sovereign defaults across five seeds: base 134, item 4 299.
2. Of 55 defaults traced (seeds 1–3 to 2040), 43 happened in peacetime. The defaulters run structural deficits of 8–13 % of GDP (revenue about 15 %, spending 22–28 %, mostly social), borrowing until interest passes 35 % of revenue.
3. The economy AI cannot close such a deficit. It raises taxes to its cap, then cuts development to its floor, and then holds: social spending, the largest item, is only trimmed (10 %) once a debt crisis is already under way. Worse, when stability falls below −1 it *cuts* above-normal taxes even while the deficit grows. Wars (exhaustion, mobilization, lost trade) push more nations below −1, so the loop runs more often: instability → tax cut → deficit → default → −2 stability → collapse.
4. After a collapse, defeat or revolution, the new regime has legitimacy 25–30 and stability at the floor, and nothing protects it: the coup cooldown was set only after a coup. Transitional regimes were overthrown again within months.

**Fix.**
- `EconomyAiSystem`: when the AI is cornered (taxes at the cap, development at the floor, books still need repair) it trims social spending to `ai_economy.social_austerity` (0.85) of its target; the crisis trim is now `ai_economy.social_crisis` (0.9, unchanged). Unrest no longer cuts taxes while the budget needs repair.
- `PoliticsActions.ChangeGovernment`: a collapse, defeat, revolution or imposed regime change starts the coup cooldown (`coup_cooldown_months`, 36). Orderly handovers, reforms and elections do not.

**Experiment (five seeds 1999 → 2050, item 4 → both fixes).** Defaults 299 → 173 (base 134). Changes per seed 120–161 → 105–140 (base 104–119). Highest decade 44 → 33, so every seed passes. World GDP in 2050 158–176 → 167–184 (base 175–184); mean stability 0.99–1.12 → 1.01–1.19. Wars 71–79 → 61–74 per seed. The cooldown alone fixed four seeds but pushed seed 1 to 47 in a decade (coups gave way to revolutions and collapses). The fiscal fix is what breaks the loop.

**Verification.** Full suite 428/429 (only the wall-clock speed test). `scripts/observe.sh 2050-01-01`, five seeds: **Sanity PASS**. Changes per decade, 2000s–2040s:

| seed | changes per decade | defaults | wars (attacker/defender/white) |
|---|---|---|---|
| 1 | 27, 16, 23, 28, 33 | 50 | 74 (48/19/7) |
| 2 | 19, 21, 22, 28, 17 | 25 | 64 (44/7/13) |
| 3 | 25, 22, 19, 21, 17 | 35 | 64 (40/14/8) |
| 4 | 28, 29, 23, 33, 26 | 31 | 72 (55/5/12) |
| 5 | 28, 24, 14, 25, 23 | 32 | 61 (39/14/6) |

**Tests.** `DomesticPoliticsTests`: a forced change of government gets the cooldown (an orderly handover does not); a cornered AI trims social spending rather than default; unrest does not cut taxes while the budget needs repair.

**Not changed (for the owner).** Vatican City still defaults 17 times in five seeds and China 10. Transitional rule still stacks two stability penalties (−1.5 status and −0.6 government), so a new transitional regime starts at the floor. Defeat falls (`defeat_fall_chance` 0.15) apply to any lost war, even reparations-only terms. All three are design calls.

## 6. Diplomacy

**Survey** (five-seed 2050 reports after item 5). Diplomacy sanity passes: the council is active (4–19 resolutions a decade), the 18 starting blocs survive, and average opinion is balanced. Findings:
- **Non-aggression pacts jump from 5 to about 280 in the first year.** This is working as designed: each AI may hold two (`non_aggression_max`) for 10 years, and it asks for them from nearby nations at least `nap_threat_ratio` times its power. Pacts block declarations (`MilitaryModel`: "cancel it first"), and the military AI never cancels one. So these pacts are a real brake on wars between neighbours of unequal power. Not changed. One presentation bug fixed: in the acceptance breakdown for a pact, the stronger side's power-gap line was labelled "They are stronger" when it is the one accepting from a weaker nation. It now reads "They are weaker and want peace".
- **The council never reacts to wars.** The AI tables condemnations only for coups and suspended democracies, and sanctions only after two condemnations. Council sanctions are active for 0–2 nations at any time across 60–75 wars per seed. Sanctions by individual nations (the Phase 11 brakes) do work: 139–225 imposed per seed, with aggressors sanctioned within about 60 days.

**Tried and reverted: condemning aggressors at the council.** The AI tabled a condemnation against a fresh conqueror (an annexation within a year, or a war without a cause), and voters added `vote_aggression` (0.6) against holders of unrecognized annexations. Five seeds to 2050:

| | after item 5 | with the change |
|---|---|---|
| resolutions passed per seed | 11–34 | 32–75 |
| vetoes per seed | 9–21 | 29–47 |
| council sanctions active (peak) | 0–2 | 1–3 |
| brakes sanctions imposed per seed | 139–225 | 421–572 |
| wars per seed | 61–74 | 69–80 |
| highest decade of government changes | 33 | 39 |

The permanent members veto most sanctions on themselves and their friends, so council sanctions barely move. Meanwhile each passed condemnation spreads opinion penalties in both directions between the target and every yes voter, which feeds the brakes AI (it sanctions aggressors it dislikes), rivalries and wars. The change did not achieve its aim and made the war drift worse, so it was not kept. Making the council matter against aggression needs a design decision first: for example condemnations without the mutual opinion penalty, or abstention instead of a veto for great powers that are not involved.

**Decision (follow-up, kept).** Modelled on how the UN actually behaves:
- *The council condemns aggression.* An AI tables a condemnation of a nation that annexed land or attacked without a cause within `ai_diplomacy.propose_aggression_days` (365), at most once per offence window, if it dislikes the aggressor and is not its ally. Voters weigh `vote_aggression` (0.6) against holders of unrecognized annexations and attackers without a cause, and the same weight against lifting their sanctions. Two condemnations within ten years already lead to a sanctions proposal.
- *A vote is not a quarrel.* A passed condemnation no longer adds opinion penalties between the target and every yes voter; the target resents only the sponsor. This was the hostility spiral behind the reverted attempt.
- *Aggressors are not destabilized by words.* Condemning a coup or a suspended democracy still costs the regime legitimacy (`condemn_legitimacy`); condemning a conqueror does not, because aggressors tend to rally opinion at home. (With the legitimacy hit, government changes reached 44 in a decade on one seed, against the sanity limit of 40.)
- *Vetoes need a stake.* An AI permanent member vetoes only when it is involved: the target itself, an ally, a bloc partner, a guarantor or a co-belligerent. An uninvolved great power votes no or abstains. The player keeps an unconditional veto.

**Five seeds 1999 → 2050** (all with the item 9 forces; "forces only" isolates the council change):

| seed | resolutions passed | vetoes | council sanctions at end | brakes sanctions | wars | most government changes in a decade |
|---|---|---|---|---|---|---|
| 1 | 19 → 44 | 18 → 23 | 0 → 0 | 260 → 236 | 80 → 65 | 32 → 33 |
| 2 | 11 → 50 | 18 → 16 | 0 → 2 | 174 → 250 | 51 → 58 | 39 → 29 |
| 3 | 23 → 49 | 16 → 16 | 0 → 1 | 164 → 197 | 60 → 69 | 34 → 32 |
| 4 | 20 → 33 | 19 → 17 | 0 → 0 | 180 → 153 | 60 → 56 | 29 → 32 |
| 5 | 21 → 41 | 15 → 15 | 0 → 0 | 236 → 110 | 66 → 62 | 22 → 28 |

Sanity PASS. The council is now visibly active against aggression without the knock-on effects of the first attempt: brakes sanctions and wars are within seed noise (wars 317 → 310 in total), and government churn stays under the limit. Council sanctions still rarely bite (0–2 active); they need two condemnations within ten years.

**Tests.** `CouncilAggressionTests`: voters weigh conquest; a conqueror is taken to the council; a condemnation only makes the target resent its sponsor; only an involved great power vetoes. Existing diplomacy tests pass.

## 7. Simulation performance

**Where the time goes** (seed 1, 1999 → 2050, after item 5): 176 s of simulation. Monthly pulses average 212 ms and account for about 130 s; daily ticks average 2.5 ms (47 s). By system, `diplomacy_ai` alone takes 79 s (base a8aef70: 55 s), then `military_ai` 14 s, `finance` 10 s, `workforce` 9 s and `trade` 8 s. Inside the diplomacy AI, `Treaties` and `Envoys` dominate: they weigh opinion and treaty acceptance for every candidate partner.

**Causes found** (dotnet-trace, 1999 → 2010):
- `DiplomacyModel.Index` is rebuilt about 115 times a month: every diplomacy action bumps the revision, and the rebuild re-indexes about 3,600 entries (treaties, about 2,400 opinion modifiers and trade agreements). It is also the reason the opinion cache is cleared after each action.
- Every rules lookup (`DiplomacyParams.For`, `MilitaryParams.For` and 19 more) takes a lock and does a `ConditionalWeakTable` lookup, millions of times a campaign.

**Changes** (no behaviour change; state hashes are identical):
- `Core/WeakCache`: a lock-free fast path for the most recent key, used by the 21 rules and geometry caches.
- `DiplomacyModel.Index`: a per-thread fast path for the current index, and collections presized on rebuild.

**Result.** Seed 1 to 2010, three alternating runs: 32.6 s → 29.8 s (−9 %). Benchmark (10 years): monthly pulse 144 → 136 ms (budget 150), monthly snapshot 29.0 → 24.5 ms (budget 20). Tried and dropped: an allocation-free rewrite of the opinion-modifier grouping, with no measurable gain.

**Verification.** Full suite 428/429 (only the wall-clock speed test), 16 m 16 s against 20 m 58 s before. Five-seed observer to 2050: Sanity PASS, and **state hashes identical** to the item 5 run on all five seeds. Wall time per seed 141–182 s → 128–153 s (parallel runs on 4 cores, so indicative only).

**Second pass (follow-up).**
- *Per-part diplomacy index.* `DiplomacyModel.Index` still notices every revision bump, but it now compares each part (blocs, treaties, opinion modifiers, history, trade agreements) with the previous index exactly and reuses the parts that have not changed. Of about 15,000 rebuilds from 1999 to 2010, only treaties (717), modifiers (1,991), blocs (65), agreements (725) and history (1) had changed; about 77 % of the rebuild work was wasted. Exact comparison rather than tracking about 40 call sites, so a missed `Touch` cannot leave stale data.
- *Opinion cache.* Opinions are kept across a revision bump when the index content, the economy revision and every nation's rivals are unchanged.
- *Trade routes.* The route cache was keyed by a hash over every province owner, so any change of province hands rebuilt it. It is now keyed exactly by what the routes depend on: each nation's origin port, closed chokepoints and the climate stage.
- *Speed test.* `RunnerTests.SpeedFiveMeetsTheBudgetWithAnEmptyWorld` now runs two game months off the clock first (JIT for the daily and monthly paths), lets the runner settle for 0.5 s, then measures over 3 s (more than a game month at speed 5) and averages tick time over that window only. Thresholds and perf defines are unchanged.

**Result.** Seed 1 to 2050, same machine: 95.7 s → 77.6 s (−19 % on top of the first pass); average monthly pulse 112.7 → 84.2 ms (budget 150); average daily tick 1.39 ms. Seed 1 to 2015, alternating runs: 30.3/31.0 s → 25.6/25.1 s. Remaining monthly cost: `diplomacy_ai` 12.2 s, `military_ai` 7.2 s, `finance` 6.0 s, `trade` 4.3 s.

**Verification.** Five-seed observer to 2050: **state hashes identical** to the item 8 run on all five seeds; Sanity PASS. The speed test passes on its own (it failed on a8aef70 as well).

**Still open.** The monthly snapshot build (24.5 ms against 20 ms) is in the client-facing snapshot code; left to the UI track to avoid conflicts with the 6.7 overhaul.

## 8. Alliances as a deterrent (follow-up)

**Question.** Does an attacker weigh the strength of its target's alliances? (The US network is the usual brake on China.)

**What the AI did.** A declaration compared land armies only: the attacker plus willing allies against the defender plus direct allies and guarantors, each at `war_ally_weight` 0.6, with a 1.4× edge needed. Navies and air forces did not count, nor did a protector's own allies, and nuclear deterrence covered only the target's own arsenal. Border conflicts (`ConsiderConflict`) and their escalation to war (`ConflictAi`) ignored alliances altogether. In 1999 China counted 95 (army) against Taiwan's 32 (3 own, plus 60 % of the US army), with US ships, air wings, alliances and arsenal counting for nothing.

**Changes.**
- `MilitaryAiSystem.Forces`: war strength is army + `war_air_weight` (0.5) × air + navy at `war_naval_weight` (0.25) along a land border or `war_naval_overseas_weight` (1.0) across the sea.
- `SideStrength`: a defender's allies and guarantors (counted once each) bring their own allies at `war_second_ally_weight` (0.3) of the ally weight. Escalating a border conflict to war uses the same coalition comparison.
- `Deterrence.Strategy.Umbrella`: if an ally or guarantor of the target, not allied with the attacker, has an arsenal the attacker cannot stop, war, conflict and escalation chances are multiplied by `deterrence.umbrella_factor` (0.05). This is a strong brake, not a bar: a 0.25 factor still left China–Taiwan war near-certain within a decade, because the check repeats every quarter.

**Five seeds 1999 → 2050 (before → after).**

| seed | wars | China–Taiwan war starts | wars naming Japan, Korea or the Philippines | most government changes in a decade |
|---|---|---|---|---|
| 1 | 74 → 59 | 1999 → 2003 | 2 → 1 | 33 → 32 |
| 2 | 64 → 56 | 2000 → 2021 | 5 → 0 | 28 → 23 |
| 3 | 64 → 50 | 1999 → 2027 | 1 → 1 | 25 → 29 |
| 4 | 72 → 51 | 1999 → none | 4 → 1 | 33 → 30 |
| 5 | 61 → 51 | 2001 → 2008 | 3 → 0 | 28 → 30 |

Sanity PASS. Wars per decade in the 2030s–2040s fall from 13–17 to 7–16, which eases the war-count drift noted under item 2.

**Notes for the owner.**
- Kinmen borders the mainland on the map, so China–Taiwan counts as a land-border war, and navies count at a quarter.
- In the start content China out-ranks the US in army (95 vs 48), navy (64 vs 31) and air power (84 vs 55), and Russia's army is 11. Raw coalition strength therefore still favours China, and the umbrella carries most of the deterrence. Addressed in item 9.
- Ally strength ignores distance and reach.

**Tests.** `DeterrenceOfAlliesTests`: navies and air forces count, the navy most across the sea; a protector brings its own allies, while an attacker's allies count only when willing; an ally's arsenal shields Taiwan and Japan but does not deter the protector itself.

## 9. Realistic starting forces (follow-up)

**Problem.** Every nation started at the same 2 % military spending, and units cost in proportion to income per head (`cost_index_exponent` 0.8), so 1999 armed forces scaled with population: China out-ranked the US in army (95 vs 48), navy (64 vs 31) and air power (84 vs 55); India came second; Russia's army was 11, below Brazil, Indonesia and Japan; DR Congo and Nigeria were top-three navies by 2050.

**Changes.**
- `military.json` `startSpending`: 1999 military spending as a share of GDP for 72 nations (approximate SIPRI figures, capped at 12 %). China (2.5 %) includes off-budget spending. Russia (5 %) is raised above its SIPRI 3.4 % because its 1999 market-rate GDP followed the 1998 crash and understates inherited Soviet stocks. The AI keeps to the nation's share (its government's military bias divided out) with a seeded ±10 % (`start_spending_spread`), so countries stay in character. Unlisted nations keep the old defaults.
- `equipment_cost_index_exponent` (0.3): warships and combat aircraft are capital goods bought near world prices, so local wages move their cost much less than an army's (land units keep 0.8).

**1999 forces, seed 1 (land / naval / air):**

| | before | after |
|---|---|---|
| United States | 48 / 31 / 55 | 73 / 117 / 211 |
| China | 95 / 64 / 84 | 119 / 34 / 46 |
| India | 66 / 44 / 60 | 93 / 17 / 22 |
| Russia | 11 / 8 / 12 | 29 / 10 / 10 |
| Japan | 22 / 12 / 23 | 10 / 18 / 32 |
| France / UK | 10 / 6 / 13 | 12 / 17 / 32 and 11 / 17 / 32 |

**Five seeds 1999 → 2050** (before = item 8 run; after = forces only):

| seed | wars | China–Taiwan war starts | top navies in 2050 | top air forces in 2050 |
|---|---|---|---|---|
| 1 | 59 → 80 | 2003 → none | China, India, Iran → US, China, India | China, India, US → US, Japan, China |
| 2 | 57 → 51 | 2021 → none | India, China, Philippines → US, Japan, China | India, China, Nigeria → US, Japan, China |
| 3 | 52 → 60 | 2027 → 2049 | China, India, Nigeria → China, US, India | China, India, Russia → US, India, Sudan |
| 4 | 54 → 60 | none → none | India, China, DR Congo → Japan, US, India | India, China, Indonesia → Japan, US, India |
| 5 | 54 → 66 | 2008 → 2028 | India, China, Myanmar → US, China, India | China, India, US → US, China, India |

Sanity PASS. With items 6 and 9 together (the final state), China–Taiwan war starts are 2001, 2041, 2032, 2047 and none; wars per seed 56–69.

**Notes for the owner.**
- Wars rise from 52–59 to 51–80 per seed (seed 1 is the outlier), because many nations now spend realistically more than 2 % (the Middle East above all). 2030s–2040s decades run 9–18 wars against `war_target_decade` 12. If that is too many, `war_chance` is the lever.
- Russia's army is still well below China's (29 vs 119), since its 1999 GDP is a fifth of China's at market rates. It grows as its economy recovers. A Soviet-stock mechanic (units kept above budget, decaying) would be the next step if it should start stronger.
- Seed 1 has an early China–Taiwan war (2001) in the final state, which the forces-only run did not; single-seed outcomes are chaotic.

**Tests.** `StartingForcesTests`: listed nations start at their 1999 share; the US has more than twice anyone's navy and air force, China the largest army, Russia a larger army than any European power, and Japan out-builds India at sea.

## Known issues / for later items
- Wars per decade climb to 17–22 in the 2030s–2040s against `war_target_decade` 12; two seeds have wars of 7–10 years (the 10-year cap). Tension or the war-cap needs another look.
- Seed 4 has a war that reaches the 10-year cap (`war_max_years`) while most wars still last under a year. Item 2.
- Small nations cannot afford even training-level supply. Item 2 or 4.
