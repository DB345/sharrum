# Alpha 6.6 simulation: handoff for the client and presentation work

Branch `claude/alpha-6.6-simulation`, started from `chatgpt/meridian-alpha` at `6fc28d1`. This branch is not merged and no release has been published. **Scope delivered: phases 1–3 of 10** (industry, logistics, finance). Phases 4–10 were not started (see Remaining work). No Godot, asset, shader, map, audio or menu files were changed.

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
