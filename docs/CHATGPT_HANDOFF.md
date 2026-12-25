# Meridian 6.9 visual framework

Review `chatgpt/alpha-6.9-visual-framework`. It began at `f36be6f` and incorporates `claude/alpha-6.9-base` through `fd837979ea98754c6a929e278ed723afcf4b452d` on top of `7980dd2` in a single-parent commit. For the next sync, compare against that upstream revision explicitly. The instructions below for 6.8 are historical.

**Save format 23** comes from Claude's base, including migrations from 21 and 22. Keep the simulation, commands, network and content identical to that base when editing the presentation. Use a copy of any older playtest save. See [progress](PROGRESS.md) for current checks and remaining coverage.

**Verified at `28a2176`.** The normal and survey builds compiled without warnings or errors. All 549 tests passed. The 1999, 2050 and 2151 checks used seed 1 and separate copies of populated saves for loan and construction orders. Timing was measured on Mesa llvmpipe. Measure on a physical GPU before drawing performance conclusions.

## Repeating the checks

Build the normal .NET 8 client and then a Debug build with the survey enabled. Run Godot 4.4.1 .NET at 1366×768 and 1920×1080. Use a separate writable directory per run.

```sh
dotnet build client/Meridian.Client.csproj -m:1
dotnet build client/Meridian.Client.csproj -m:1 -p:MeridianUiTests=true
mkdir -p /tmp/meridian-review
MERIDIAN_SESSION=survey MERIDIAN_PLAY_DIR=/tmp/meridian-review \
  godot --path client --resolution 1366x768 --disable-render-loop --audio-driver Dummy \
  -- --nation 183 --world Map --click-probe
```

- For Politics → Focus and Factories, add `MERIDIAN_FOCUS_CHECK=1` to the survey environment on a fresh US start. It starts Rearm the nation and stops it, then captures the top and bottom of Factories. Use `MERIDIAN_FOCUS_CHECK=rescue` with `--load PATH` on a disposable campaign with an eligible distressed industry and funds to pay. This clicks Keep plants open and Stop paying, verifying both changes in the snapshot.
- Add `--load PATH` after the game arguments and set `MERIDIAN_FULL_TABLES=1` to capture the last rows in active production and debt tables. Check the logged loan and project counts. Search the output for `CUT`, `SIDEWAYS`, `COVERS`, `OFFSCREEN` and `UNDERBAR`. Review every mode with the Office closed. Advance a month for the first financial report.
- Set `MERIDIAN_COLOURS=accessible` for the alternate maps or `MERIDIAN_TRENDS=1` for a six-month observation run. Leave both session and output variables unset for the mouse and hover checks.
- For timing, remove `--disable-render-loop` and use `MERIDIAN_SESSION=camera` with `--fixed-fps 60` before the argument separator. This fixes input steps while measuring elapsed wall time. Use the same renderer, map, resolution and machine on both builds. Stills deliberately skip timing samples.
- Run `bash scripts/test.sh -c Release -m:1`, `python3 scripts/check_map_tips.py`, `python3 scripts/check_political_palette.py`, `python3 scripts/command_inventory.py --check` and `python3 scripts/codemap.py`.

Wait for outside testing before age or world-project art, a filled century-review map, final coastal, Arctic or front art and new ship or aircraft models.

---

# Meridian 6.8 integration handoff

Use `chatgpt/alpha-6.8-integration` for this preview. [Build 69be27a3](https://github.com/DB345/sharrum/commit/69be27a38031e0a7904e845f2354262d73641c7e) combines the 6.7.5 camera through ca0d7aed with the 6.8 simulation through 2fc1c390 and the migration from save format 12. Review [integration checks](PROGRESS.md) and [Claude’s change log](CLAUDE_6_8_PROGRESS.md) before continuing. Check for newer branch tips first.

## Previous 6.7 handoffs

**Latest preview, 20 December 2026.** Start at [seasonal surfaces and motion](ART_REVIEW_6_7_4.md). The Windows payload is 5d1f30dd. The later clock probe is test-only. Use the latest tip of chatgpt/alpha-6.7.1-models-and-borders and check for more recent work before changing anything. Keep stable and Claude's simulation branch separate.

**Continuation prompt**

> Resume Meridian from the 6.7.4 review and handoff on the preview branch. Check the latest remote tips. Keep the current materials, clock fixes, campaign state and command coverage. Prioritize profiling on consumer GPUs with several moving classes, testing high zoom and campaign pauses at the date line, and checking multiplayer resumes. Compare quality and measured frame costs against the existing studies before tuning. Preserve new authorized changes and record evidence and omissions. Keep this preview isolated until the release checks are complete.

**Latest preview, 20 December 2026.** Read [materials and motion](ART_REVIEW_6_7_3.md) first. Continue on `chatgpt/alpha-6.7.1-models-and-borders` from the latest verified tip. Compare with `chatgpt/meridian-alpha` and preserve newer work. Windows payload at `8705cb88`. The stable branch, Claude's branch and saves are separate. Check the two CI links and the follow-up list in the review before changing anything. Do not publish this preview as stable without the outstanding hardware and multiplayer checks.

**Follow-up on 20 December 2026.** Start with [6.7.2 cities and formations](ART_REVIEW_6_7_2.md). The older [6.7.1 palette review](ART_REVIEW_6_7_1.md) covers the country colors. Continue from the current tip of `chatgpt/alpha-6.7.1-models-and-borders`. Preserve stable and simulation work separately. The older 6.7 release below is the comparison target.

Start with [status](ALPHA_6_7_PROGRESS.md), [plan](ALPHA_6_7_MASTER_PLAN.md), [release notes](ALPHA_6_7_RELEASE.md), [audit](UX_AUDIT_6_7.md) and [performance](ALPHA_6_7_PERFORMANCE.md). The release payload comes from 91ba3b10 on chatgpt/alpha-6.7-visual-overhaul. The starting stable SHA was a8aef7050b4ea47a4185c47ba5535d3e52dc11c3. Verify the two current tips before taking further action. Preserve all newer changes. The simulation branch is separate.

## Continuation prompt

> Continue Project Meridian in DB345/sharrum from the latest verified 6.7 state. Read CLAUDE.md and docs/CHATGPT_HANDOFF.md, ALPHA_6_7_PROGRESS.md, ALPHA_6_7_MASTER_PLAN.md, UX_AUDIT_6_7.md, ASSET_REGISTER.md and ALPHA_6_7_RELEASE.md. Check both branch tips and Actions run 50634382989 before writing. Preserve the tested Windows payload at 91ba3b10 and all newer changes. If stable already contains 6.7, create a separate follow-up visual branch from its newest tip. Otherwise continue chatgpt/alpha-6.7-visual-overhaul. Finish the open acceptance checklist first, starting with narrow windows, long tables, physical Windows GPU and audio checks, multi-PC hosting and a full Pacific engagement through peace. Reuse the existing captures and observer hashes. Run affected tests, refresh the command inventory and code map and update the handoff. Keep the simulation and Claude's work isolated. Publish only a verified candidate.

## Simulation coordination

For Claude's next cycle start with the reproducible seed-1 discrepancy of 76 declarations and one recorded land battle. Separate actual initiation from reporting, then inspect access, lift and assignment. Do not integrate backend experiments into the visual release.

## Historical notes from the 6.6 simulation handoff

The following was written before integration. The stable base for this visual cycle already contains these systems.

# Alpha 6.6 simulation: handoff for the client and presentation work

Branch `claude/alpha-6.6-simulation`, started from `chatgpt/meridian-alpha` at `6fc28d1`. This branch is not merged and no release has been published. **Scope delivered: phases 1–3 of 10** (industry, logistics, finance). Phases 4–10 were not started (see Remaining work). No Godot, asset, shader, map, audio or menu files were changed.

## 0. Status

| | |
|---|---|
| Branch | **`claude/alpha-6.6-simulation`** (on GitHub at `DB345/sharrum`) |
| Based on | `chatgpt/meridian-alpha` @ `6fc28d1c2c57a960c06bfd9a427f3bd6734d9b93` (0.1.0-alpha.6.5) |
| Phase 1–2 commit | `08e2738` (industry and logistics) |
| Final code commit | **`f09f1d1a177be4aa74887ccef47e5456bfea7a47`** (phase 3 finance; tests verified at this commit) |
| Later commits | Documentation only (this handoff). Use the branch head. |
| Save format | 12 |
| Tests | 415/415 passing (Release) |
| Merged or released | No. Nothing was merged into the alpha branch and no release was published. |

## 1. Features implemented

**Phase 1: Industrial economy.** There are twelve industries: steel, aluminum, refining, chemicals, semiconductors, machinery, vehicles, munitions, electronics, aerospace, shipyards and consumer goods. Each consumes raw goods from the world market and the output of upstream industries, so shortages propagate down the chain. Each industry tracks:
- capacity, utilization and fill (output ÷ requirement)
- the bottleneck: inputs, labour, power, infrastructure, damage or capacity
- import dependence and the main supplier
- labour, wages and employment
- state and private ownership
- margins, maintenance and dividends

Private investment depends on margins, stability, interest rates, the industrial policy and the investment climate. Public plants take construction time and are paid in monthly instalments. War damage and occupation destroy capacity. There are three industrial policies: market, targeted (subsidies for strategic industries) and state-led. The AI builds plants where gaps, strategic import dependence on rivals, war needs or profits are largest. If the treasury is tight, a domestic corporation builds instead.

**Phase 2: Military logistics.**
- Inventories of five supply kinds: fuel, ammunition, armour, aircraft and missiles.
- Peacetime training use, posture use and battle use.
- Procurement from domestic industry up to its capacity. The rest is imported at a premium.
- Depots limit reinforcement and air repair.
- Raided sea lanes sink supplies, and friendly fleets escort and shield convoys. Overseas armies depend on sea lift (merchant fleet, ports and transports).
- Mobilization levels (peacetime, partial, full) raise manpower and the military share of equipment industries. In return they convert civilian industry, drag on output and pay reservists. Demobilization is gradual.
- War exhaustion now includes economic damage, lost industry and lost territory, alongside duration, casualties, occupation and blockade. Each cause is shown.
- A sustainability score (supplies, money, manpower, exhaustion) names its binding limit. The AI mobilizes and demobilizes. It makes separate or white peace, or accepts demands, when its war is unsustainable.

**Phase 3: Finance and monetary policy.**
- **Complete treasury ledger.** All 47 treasury write sites post a category. Each month reconciles: opening + postings + budget flows = closing. The residual (`Unexplained`) is 0 in every test and observer run. Debt movements are reconciled the same way.
- **Tax mix.** Income, corporate, consumption and customs shares split the existing tax slider. Each has a different collection efficiency (rich and poor countries), and its revenue depends on its base. Side effects:
  - corporate tax lowers private investment
  - consumption tax costs stability and adds inflation
  - customs duties drag on output and add inflation
  - income tax costs stability
- **Central bank.** An automatic inflation-targeting rule, with the Statecraft tighten/loosen stance as a bias, or a manual rate. Real rates above neutral drag on output, cool inflation and strengthen the currency.
- **Inflation** comes from expectations anchored to a target, the output gap, commodity import prices, currency depreciation, money printing and the tax mix. It is shown as a price level. High inflation costs stability and tax yield.
- **Currency** responds to the real-rate differential, the trade balance, excess inflation, excess debt and default. It changes import purchasing power and export competitiveness.
- **Business cycle.** The output gap against a learned trend gives four phases: expansion, overheating, recession and recovery. Recession costs stability.
- **Debt ladder.** Tranches with holder, rate and due date. Maturities shorten as ratings fall. Bonds roll over at the current market rate. Below CCC, markets close: maturing bonds must be redeemed from cash, or a rollover crisis forces default. Surprise inflation erodes local-currency debt.
- **Voluntary restructuring.** A smaller haircut than default plus longer maturities, with a rating mark and a stability cost.
- **International Stabilization Facility** (fictional). Funded by quotas from creditworthy members. It lends to distressed nations at a concessional rate under conditions: military and social spending may not rise and taxes may not fall, or the programme is suspended. It is a senior creditor.
- **Bilateral government loans.** The lender earns interest, and the borrower's opinion of the lender improves. Defaults and restructurings hurt opinion. AI borrowers answer at once with an itemised acceptance. Human borrowers get an offer.
- **Money printing** (central bank financing of the deficit).
- **Infrastructure maintenance.** When development spending falls below a maintenance share, infrastructure decays.
- **Arrears.** Months of forced spending cuts reduce tax yield.
- **AI.** The central bank stays on its rule. The tax mix moves toward consumption under deficits and back under unrest. Distressed nations apply to the facility and restructure. Authoritarian governments shut out of markets print money and stop once inflation passes 40%. Nations with surplus cash lend to friendly governments in need.

## 2. Files changed

New:
- `content/industry.json`, `content/logistics.json`, `content/finance.json` and their schemas in `content/schemas/`
- `src/Meridian.Sim/Industry/*` (Catalog, State, Model, System, AiSystem, Commands, View)
- `src/Meridian.Sim/Logistics/*` (Catalog, State, System incl. `Mobilizing`, Commands, View)
- `src/Meridian.Sim/Finance/*` (Ledger, Catalog, State, Model, System, AiSystem, Commands, View)
- Tests: `IndustryTests.cs` (10), `LogisticsTests.cs` (9), `FinanceTests.cs` (11)
- `src/Meridian.Headless/DepthReport.cs`

Modified (simulation only):
- `GameState.cs`, `Simulation.cs`, `Persistence/SaveGame.cs`
- `Economy/EconomyModel.cs`, `EconomySystem.cs`, `EconomyPresentation.cs`
- `Trade/TradeModel.cs`
- `Military/MilitarySystem.cs`, `Air.cs`, `SupplyLines.cs`
- `Affairs/Operations.cs`, `Ministries.cs`, `NationalPolicy.cs`
- `Presentation/Snapshot.cs`, `SnapshotBuilder.cs`
- `Headless/Program.cs`
- Every treasury write site, converted to `Ledger.Post`: Energy, Cabinet, Technology, Military, Corporations, Affairs, Deterrence, Trade, Intelligence and Politics/NationFactory.

## 3. New player commands (all validated on the host)

| Type | Fields | Effect |
|---|---|---|
| `industry.invest` | Nation, Industry (id), Size (0–2), Corporation (0 = public) | Orders a plant; public plants pay monthly instalments |
| `industry.cancel` | Nation, Project | Cancels a project (paid instalments are lost) |
| `industry.policy` | Nation, Policy (`Market`/`Targeted`/`StateLed`) | Industrial policy |
| `logistics.mobilize` | Nation, Level (0 peace, 1 partial, 2 full) | Mobilization level |
| `finance.rate` | Nation, Mode (`auto`/`manual`), Rate (yearly, 0–0.6) | Central bank mode and manual rate |
| `finance.taxmix` | Nation, Income, Corporate, Consumption, Customs (sum 1; each moves ≤ `mixStep` = 0.25; once a month) | Tax mix |
| `finance.print` | Nation, Share (0–0.05 of GDP/yr) | Central bank financing |
| `finance.restructure` | Nation | Voluntary restructuring (needs debt ≥ 90% GDP or interest ≥ 20% of revenue; 10-year cooldown) |
| `finance.fund` | Nation | Apply for a facility programme (rating B or worse, default, or interest ≥ 20% of revenue; 5-year cooldown) |
| `finance.lend` | Nation, Borrower, Amount (bn), Years (1–15) | Offer a loan (≤ 3% of lender GDP and ≤ treasury) |
| `finance.answer` | Nation, Offer, Accept | Answer a loan offer |

`Validate` returns a readable reason when a command is refused. The client should show it as is.

## 4. New snapshot and presentation fields

`WorldSnapshot` (viewer's nation only):
- **`Industry: IndustryDesk?`** has policy, output factor, fill, employment, wage, private and public investment, dividends and destroyed capacity. `Industries[]` (`IndustryRow`): capacity, required, output, utilization, fill, availability, inputs, labour, energy, infrastructure, damage, bottleneck, margin, state share, import share, supplier, pipeline, workers, maintenance, subsidy. `Projects[]`, `Quotes[]` (cost, instalment, months, problem for each size) and `AiNeed`.
- **`Logistics: LogisticsDesk?`** has level, drag, mobilization cost and procurement. `Supplies[]` (`SupplyRow`): inventory, requirement, ratio, produced, used, sunk, war burn, months at war, industry limit, unit price. `Exhaustion[]` (cause, points), plus war exhaustion, sustainability, limit, months left, lift, overseas demand, land/air/naval factors and `Options[]` (each mobilization level with its consequences).
- **`Finance: FinanceDesk?`** has:
  - bank mode, policy, manual, neutral and real rate
  - inflation, expected, target and price level
  - currency, import power and currency GDP effect
  - output gap, trend growth, phase and phase months, monetary drag
  - tax yield, investment climate, customs drag, finance stability
  - `Taxes[]` (share, 1999 share, revenue, efficiency), `MixStep`, `CanChangeMix`
  - printing, print max, printed, arrears months
  - debt, average rate, floating shift, rating and rating name, due in 12/24 months, `Maturities[]` (year → market/official/facility/average rate), issue years and issue rate
  - `Loans[]` (owed or lent), claims, loan income, `Offers[]` (with `Assessment` lines)
  - `Facility` (capital, lent, available, own quota, programme status and caps, offer, block reason)
  - `RestructureBlock`, restructure haircut, restructurings
  - `Ledger[]` (label, amount, recurring), opening, closing, `Unexplained`, `UnexplainedDebt`, `DebtMoves[]`

Economy breakdowns now include "State industry dividends", "Industry: plants, upkeep and subsidies" and "Mobilized reservists". The stability breakdown includes "Inflation and the business cycle".

## 5. Recommended UI

- **Industry panel:** a table of the 12 industries, coloured by bottleneck, with fill and capacity bars. Hovering a bottleneck shows inputs, labour, power, infrastructure and damage. Add a plant-ordering dialog using `Quotes` (show `Problem` when disabled), a policy selector and a projects list with cancel.
- **Logistics panel:** supply bars (inventory ÷ requirement) and months of war supply. Show sustainability with its limiting factor and a stacked exhaustion bar by cause. Add a mobilization selector showing each option's consequences.
- **Finance panel:**
  - Top: rate slider with an auto/manual toggle; inflation against target; currency; a cycle phase badge.
  - Middle: tax mix as four linked sliders (respect `MixStep`), with revenue per tax.
  - Bottom: a debt maturity chart (stacked by holder), plus loans, offers (accept/decline with assessment lines), the facility card with conditions, and the restructure and print buttons with block reasons.
  - Monthly ledger table. Show `Unexplained` only if it is non-zero; it is a debug signal.

## 6. Formulas and balance settings

All values are in the three content files, with comments.

- **Industry output** = min(capacity × availability, required). Availability is the minimum of inputs, labour, power and infrastructure, reduced by damage. Inputs = ½ average + ½ minimum of goods availability and upstream fill. `IndustryOutput` = 1 + 0.45 × (fill ÷ 1999 fill − 1), clamped to ±0.35.
- **Logistics.** Procurement pool = military spending × 0.22. The industry limit is linked capacity × availability × military share (0.12, 0.30 or 0.55 by mobilization level). Sustainability is the minimum of supply months, treasury runway, exhaustion runway and manpower. The AI seeks peace below 0.35 for 4 months.
- **Inflation.** Each month, inflation moves 25% of the way toward:
  anchor × target + (1 − anchor) × expected + 0.35 × gap + 0.25 × import shock + 0.35 × depreciation + 4 × printing + mix effects − 0.6 × real-rate gap.
  Expected inflation adapts at 8% a month. Targets run from 6% for poor nations to 2% for rich ones.
- **Policy rule** = 2% + inflation + 0.5 × (inflation − target) + 0.5 × gap + stance × 1.5%. It is smoothed at 25% a month.
- **Monetary drag** = 0.35 × (policy rate − expected inflation − 2%), clamped to [−3%, +6%].
- **Currency target** = exp(0.9 × real differential + 1.2 × Δ trade balance − 0.8 × excess inflation − 0.25 × excess debt − 0.3 in default). It adjusts 8% a month.
- **New bond rate** = rating market rate + 0.6 × real-rate gap. Maturity runs from 10 years (AAA) to 1 year (D).
- **Facility.** Quota 0.04% of GDP a year until capital reaches 0.4% of world GDP. Loans are up to 4% of GDP over 12 months, at 3%, for 5 years.

## 7. Test results

- Baseline before the changes: 385/385 (Release).
- After phases 1–2: 404/404 (Release, 10 m 37 s).
- After phase 3: **415/415** (Release, 11 m 6 s), including the 11 finance tests.
- **Observer, seeds 1, 7 and 13, 1999–2010:** Depth OK in every run.
  - Ledgers: zero unexplained.
  - Inflation: median 3.5–5%, highest 5–7.6%, no nation above 50%.
  - Defaults: 0–1 at a time.
  - Facility: about 4 programmes a year.
  - GDP in 2010: 48.1–49.6 tn, against 46.7–47.2 tn before phase 3.

## 8. Known issues

- Average tax yield falls about 5% by 2010 as tax bases shift (customs and corporate bases grow more slowly than GDP). Revisit when balancing.
- World GDP in 2010 is about 4–6% higher than before phase 3. The likeliest cause is facility money easing forced austerity in poor nations. Not yet isolated.
- Starting inflation is each nation's target. 1999 data for high-inflation countries (for example Turkey or Russia) is not in the start data.
- Seed 13 shows 59 nations entering recession together in January 2010 (an annual growth shock). It is below the check threshold but should be watched.
- Wars in the observer stay short (longest 0.1–0.8 years). This is unchanged from Alpha 6.5, so logistics exhaustion seldom binds in AI-only games.
- `finance.lend` to a human borrower creates an offer that expires after 2 months. There is no counteroffer flow yet.

## 9. Remaining work (not started)

Phases 4–10: domestic politics (parties, legislatures, coalitions, ministers, protests and coups), diplomacy (multi-item agreements, basing, arms sales, secondary sanctions, cascade limits), war goals, peace and occupation, deeper corporations and foreign investment, technology institutions and transfer, expanded world crises, and national identity with strategic AI for the 20 named countries. Also the multi-seed long campaigns to 2050 for the new systems.

## 10. Save format changes

Save version **12**:
- v10 → v11 adds `industry` and `logistics`.
- v11 → v12 adds `finance` and the new `NationEconomy` fields: `ledger`, `flow`, `taxYield`, `monetaryDrag`, `investmentClimate`, `currencyAdjustment`, `financeStability`, plus the industry and logistics fields.

Older saves load: the migrations are no-ops, and `Simulation.FromState` builds the new records from the loaded economy. Round-trip and migration tests cover all three systems.

## 11. Integration instructions

1. Merge or rebase this branch onto the current alpha branch. The likeliest conflicts are `Simulation.DefaultSystems()`, `Snapshot.cs` and `SnapshotBuilder.cs`.
2. Run `scripts/test.sh -c Release` and the observer: `dotnet run --project src/Meridian.Headless -c Release -- --seed 1 --until 2010-01-01 --report r.json`. Then check `depth.pass` in the report.
3. In the client, read `snapshot.Industry`, `snapshot.Logistics` and `snapshot.Finance` (null when the viewer has no nation). Send the commands above through the existing command channel.
4. Any new simulation code that changes a treasury must call `Finance.Ledger.Post(economy, "Category", amount)`, and any debt change `Ledger.Debt`. Otherwise the ledger reports unexplained money.

## 12. Building the interfaces: client reference

### Reading data
- The three desks are on `WorldSnapshot`: `snapshot.Industry`, `snapshot.Logistics` and `snapshot.Finance`. Each is for the seated nation only and is `null` when there is no seat (observer) or the content file is missing. Hide the panel when it is null.
- Each desk carries a `Revision`. The builder reuses the previous instance when nothing changed, so compare revisions or references to skip redraws.
- Records are immutable. Arrays are `ImmutableArray<>` (industry, logistics) or plain arrays (finance). Never mutate them.
- The client never computes game values. Everything shown comes from these records. Disabled buttons show the `Problem`/`Block` string from the desk, or the `Validate` message returned by the host.

### Sending commands
Issue commands like existing ones, for example `Issue(new Meridian.Sim.Finance.SetRateCommand{Nation=_seat,Mode="manual",Rate=0.05})`. The JSON discriminator `$type` is the type name in the table below.

| `$type` | C# class (namespace) |
|---|---|
| `industry.invest` | `IndustryInvestCommand` (Meridian.Sim.Industry) |
| `industry.cancel` | `IndustryCancelCommand` (Meridian.Sim.Industry) |
| `industry.policy` | `IndustryPolicyCommand` (Meridian.Sim.Industry), `Policy` enum `IndustrialPolicy { Market, Targeted, StateLed }` |
| `logistics.mobilize` | `MobilizeCommand` (Meridian.Sim.Logistics) |
| `finance.rate` | `SetRateCommand` (Meridian.Sim.Finance) |
| `finance.taxmix` | `TaxMixCommand` |
| `finance.print` | `PrintCommand` |
| `finance.restructure` | `RestructureCommand` |
| `finance.fund` | `FundCommand` |
| `finance.lend` | `LendCommand` |
| `finance.answer` | `AnswerLoanCommand` |

### Units and conventions
- Money is in billions of 1999 US$. Desk flows are per month unless the name says yearly. `IndustryDesk.PrivateInvestment` and `PublicSpending` are monthly. `CurrencyAdjustment` is billions per year.
- Rates, inflation, shares, gaps and drags are fractions (0.05 = 5%). Display them with P1.
- `Currency` and `PriceLevel` are indices with 1999 = 1. A higher `Currency` is stronger.
- Months: `DueInMonths`, `ExpiresInMonths` and `MonthsLeft` count from now. `Maturities[].Year` is a 1-based year bucket.
- `LoanRow.Owed` is true when the viewer owes the money and false when the viewer lent it. `Holder` (internal) is 0 for the market, −1 for the facility, or a nation id.
- `Rating` is an index into the rating names AAA, AA, A, BBB, BB, B, CCC, D.

### Fixed string values (safe to map to icons and colours)
- `IndustryRow.Bottleneck`: `demand` (not constrained), `capacity`, `inputs`, `labour`, `energy`, `infrastructure`, `damage`.
- `IndustryRow.Id`: steel, aluminum, refining, chemicals, semiconductors, machinery, vehicles, munitions, electronics, aerospace, shipyards, consumer. `Equipment` is the supply kind it feeds, or empty.
- `IndustryDesk.Policy`: Market, Targeted, StateLed.
- `SupplyRow.Id`: fuel, ammunition, armour, aircraft, missiles (`Durable` true for armour and aircraft).
- `LogisticsDesk.LevelName`: Peacetime, Partial mobilization, Full mobilization.
- `LogisticsDesk.Limit`: empty at peace, otherwise a supply name (for example Fuel), `Treasury`, `Manpower` or `War exhaustion`.
- `ExhaustionRow.Cause`: Duration, Casualties, Occupation, Blockade and bombing, Economic damage, Destroyed industry, Lost territory.
- `FinanceDesk.Phase`: Expansion, Overheating, Recession, Recovery. `BankMode`: auto, manual.
- `TaxRow.Id`: income, corporate, consumption, customs.
- New cabinet log categories, readable through the existing cabinet feed: `Finance` (Rollover crisis, Recession, Debt restructured, Facility programme, Programme suspended, Loan agreed/received/offered), `Industry` (Plant ordered, Plant complete) and `War` (war effort could not be sustained).
- New opinion modifiers in diplomacy breakdowns: `lent_to_us`, `defaulted_on_us`, `restructured_on_us`. These show as raw keys until the client adds labels.

### Control rules to enforce in the UI (the host enforces them too)
- **Tax mix:** four shares that add to 1. Each moves at most `MixStep` from the current `Taxes[i].Share`, and the mix changes once a month (`CanChangeMix`). Linked sliders should renormalise the other three.
- **Rate:** manual mode accepts 0–0.6. In auto mode the slider shows `PolicyRate` read-only.
- **Print:** 0 to `PrintMax`.
- **Lend:** amount up to 3% of the viewer's GDP and no more than the treasury; 1–15 years; not to an enemy at war. An AI borrower answers at once, and a refusal comes back as the `Validate` text "They decline the loan."
- **Offers:** show `Assessment` lines (positive is in favour) with accept and decline buttons that send `finance.answer`.
- **Facility and restructure:** enable the button only when `Facility.Block` / `RestructureBlock` is null, and show the string otherwise.

### Suggested placement
These are simulation suggestions only; layout is your call. Put Industry and Logistics beside the existing F2 Statecraft economy and command views, and Finance beside the budget panel. The Statecraft "tighten/loosen/neutral" policies remain and now bias the automatic central bank, so the existing buttons need no change.
