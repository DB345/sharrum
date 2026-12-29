# Progress

## Next build: conquest that lasts · 2026-12-29

On `claude/alpha-6.9-base`, not yet on `main`. See [WAR_AIMS.md](WAR_AIMS.md).

| Campaigns to 2200, seeds 1 to 3 | Before | Now |
|---|---|---|
| Decades over 25 wars | 2 of 60, worst 35 | 1 of 60, worst 26 |
| Provinces with a new owner (target 10 to 15%) | 9.1 to 10.4% | 8.9 to 10.0% |
| Conquered land the old owner still claims in 2199 | 100% | 26 to 35% |

Land did not move closer to the target. An earlier note in this file compared 3.4 to 4.2% with that target. It used a narrower count, so the gap was smaller than stated. All 551 tests pass.

Playtest: claim land with a focus, win the war, and check that you can afford more of it in the peace deal and that neighbours are less angry than after a war without a claim.

## Alpha 6.9 release · 2026-12-29

Claude's simulation and ChatGPT's visual framework are combined on `claude/alpha-6.9-base` and `main`. The merge takes ChatGPT's tree (`a2f9ca4`), whose `src/` and `content/` equal `fd83797`.

- All 549 tests pass. The speed test now warms up snapshots as well as ticks, because it timed first-call compilation. Its limits are unchanged.
- The Focus tab, Factories page and world map fit at 1366×768.

## Alpha 6.9 · Focus and Factories integration · 2026-12-25

The visual branch incorporates `claude/alpha-6.9-base` through `fd83797` (also `4cfa40b` and `d61bd56`) on top of `7980dd2` with a single parent. Use `fd83797` as the upstream comparison point. Claude's base supplies the game changes and save format 23. The integrated `src/` and `content/` trees match that revision exactly.

- **Politics → Focus.** National drive and its target sit alongside the current focus. The progress meter has a time estimate and a percentage. All four branches retain their order, requirements, choices and hover details. Symbols and a key distinguish completed, active and unavailable choices.
- **Factories.** A meter, status text and hover explanation show distress for the selected industry. Eligible plants show the monthly cost and the existing actions to start or end support. Money uses the same units as Budget.
- **Interactive checks.** Both client builds compiled cleanly. In Godot 4.4.1 .NET at 1366×768 and 1920×1080, the US started Rearm the nation and stopped it. A separate test save set steel distress to 62% and flagged closures. The probe verified Keep plants open and Stop paying against the resulting snapshots at both sizes. The focus sequence also passed on the version 21 sample at 1366×768.
- **Layout.** Each new-game survey captured 93 views including all 23 map modes, with no clipping, sideways scroll or bar overlap reports. Checked map tips, icons, legends, political palette and 114 command families. Regenerated the code map.
- **Campaign.** Seed 1 reached 2050 in the headless observer. A Saint Lucia test copy with 96 debt entries and four projects accepted 12 loans through validated orders. The save round trip preserved the state hash. Both resolutions passed a 95-view survey including the last project and loan rows. The unchanged observer save continued to 1 January 2151. The US test copy had 81 debt entries, 12 validated loans and a full construction queue of four projects. Reload preserved state hash `a54130067823e4232dbf2bcbc3a99c85`. Both 2151 surveys finished all 95 views without layout warnings.
- **Regression tests.** All 549 Release tests passed in complementary groups of 26 and 523, including legacy saves, determinism, speed and the 60-year debt limit. No tests were skipped.
- **Camera.** One sequential comparison at 1366×768 using Mesa llvmpipe software rendering on the same host during the simulation suite. Each stage used 32 wall-clock intervals and fixed 60 Hz input steps. Both runs preserved the cursor anchor. The figures do not establish hardware performance.

| Stage | Claude median / p95 (ms) | Integrated median / p95 (ms) |
| --- | --- | --- |
| Pan | 338.1 / 365.9 | 332.5 / 347.1 |
| Zoom | 388.0 / 428.8 | 380.2 / 407.7 |
| Settle | 334.3 / 401.9 | 343.4 / 364.5 |

### Playtest checklist

1. At 1366×768, hover a locked focus, choose a permitted one and check its progress after a month.
2. Follow a closure alert to Factories. Compare the reasons, estimated payment and status before and after supporting an industry.
3. Load a copy of an older campaign. Check the last factory project and Treasury loan, then pan and zoom on the intended GPU.

## Alpha 6.9 visual framework · 2026-12-24

Branch `chatgpt/alpha-6.9-visual-framework` starts at `claude/alpha-6.9-base` (`f36be6f`). Only client presentation, documentation and the map-tip checker changed. The simulation, content, orders, networking and save format 21 are unchanged.

- **Fit and inspection** (`ad87af8`). Budget scrolls under a fixed heading, indicators page between complete items and the survey closes the Office before map captures. It reports panels overlapping either HUD bar.
- **Shared UI** (`4643692`). UiTheme and MapPalette own fixed colours. Shared headings, close buttons, tab styling and numeric cells cover the Office and panels. Budget and Politics have metric cards, meters and 12-month observation windows. Decisions and Fronts explain the next step on an empty page.
- **Map and final fit.** The 23 shortcuts have grouped icons, hover explanations and keys. F10 → Display & sound → Map colours offers a blue and gold alternative. The label fitter tests padded outlines against land and checks the adjacent world copy at the date line. Large stacks of aircraft counters stay near their base. No new models or deferred late-game art.
- **Local evidence before interruption.** The ordinary and instrumented client compiled with zero warnings and errors. The new-game surveys at 1366×768 and 1920×1080 and the populated 1366×768 survey had no bar, clipping or sideways-scroll warnings. The 1366×768 probe reached 700/700 visible button targets across ten states, 21/21 provinces, 3/3 units and 23/23 map tips. The stacked Close button and both pan gestures passed. Captured six months of Treasury and approval observations and all 23 alternate-colour modes.
- **Campaign data.** Ran seed 1 through 1 January 2151. The US had 72 debt entries, ten construction projects and no bilateral loans. On a separate test copy, issued 12 validated lending orders from the US to willing borrowers. Save/load preserved state hash `59f5f25b39fd6b123d2c2962cfd63d34`. Confirmed the final Budget expense, Treasury loans and factory rows at 1366×768 and the February report's abbreviated money values.
- **Verification still required.** The execution host disconnected during the final runs. This third group was reconstructed from the second commit and the work log. Map entries match statically across shortcuts, icons, keys, button tips and province tips. Repeat the build and full tests against this commit. Recheck both viewport sizes with new and populated games, especially the 1920×1080 late-game survey, label fit and Ledger comparison tabs. The original checks used Mesa llvmpipe software rendering. No matched before/after timing result survived. Do not infer a speed improvement.
- **Source index.** Ran `python3 scripts/codemap.py` locally before the disconnect and regenerated the affected entries from the restored sources with the same rules. Re-run the Python generator when verifying the restored tree.

## Alpha 6.9 base (Milestone 1 of the owner's improvement plan)

Branch `claude/alpha-6.9-base`, from `chatgpt/alpha-6.8.1-benchmarks` (Alpha 6.8 plus two client-only commits).

- **Bond pile-up fixed.** `FinanceSystem.MergeBonds` combines market bonds due in the same month at the principal-weighted rate. Facility and bilateral loans stay separate. Save format 14 shrinks older ladders on load. The most bonds any nation held in 2059 was 120 (seeds 1–4).
- **Tests:** 441 of 441 pass. Seeds 1–5 to 2050 pass every sanity check.
- **Baseline to 2200:** [five seeds](../reports/baseline-6.9.md). Wars per decade and government changes per decade fail, as they did in 6.8. No balance settings changed.
- **CI:** `observer.yml` runs seeds 1–5 to 2050 on simulation changes, and to 2200 on `v*` tags or by hand. The 2200 run is expected to fail until Milestone 2.
- **Rulebook:** GDD §2 and CLAUDE.md now agree on real country names.
- **Branch check:** `chatgpt/alpha-6.7.1-models-and-borders` has nothing missing from the integration branch. Its only extra commit is a merge of two parents that are both already in 6.8. No branch was merged or deleted.

**Still open in Milestone 1 (owner):** push the `alpha-6.8` tag at `38774ad` (`main` already points there), retire the 6.7.1 branch, and record frame rates on a real PC.

### Evaluation and step 4 design

- [Realism and playability](../reports/evaluation-6.9.md): world totals follow history, but countries start too alike, and a player who gives no orders for 50 years roughly matches the AI because underpaid social needs barely hurt.
- [Four Automated paths](AUTOMATED_PATHS.md): approved and built (step 4 below).

### Milestone 2, steps 1 and 2: rivalry wars

- **Cause:** border conflicts escalated into wars without checking world tension, and military rivalries never ended. See [the comparison](../reports/rivalry-wars-6.9.md).
- **Fix:** escalation now slows with world tension (`ai_conflict.escalate_min_tension`), and a war settles the rivalry between its two leaders for 20 years (`diplomacy.rival_settle_years`).
- **Result, seeds 1–3 to 2200:** the worst decade falls from 34–43 wars to 22–27 (limit 25). Rivalry wars fall from 86–94% to 58–66% of the last 80.
- **Checks:** 443 of 443 tests pass, and seeds 1–5 to 2050 pass every sanity check.
- **Not fixed:** government changes. The worst decade is 36, 44 and 57 (limit 40), and seed 3 got worse.
- **Next:** step 5 (late defaults and government falls), then step 3 (runaway growth; owner's target is 20–40 times 1999).

### Milestone 2, step 5: late defaults and government falls

- **Cause:** promised tax cuts undid the AI's tax rises in a debt crisis, and one default closed bond markets for ten years, which caused the next. See [the trace](../reports/defaults-and-falls-6.9.md).
- **Fix:** a debt crisis suspends promised tax cuts (`ai_economy.crisis_promises`), and a past default costs one rating notch instead of two (`finance.default_notches`).
- **Result, seeds 1–5 to 2200:** wars per decade and government changes per decade now pass on every seed. Defaults on seeds 1–4 fall from 1,214 to 269.
- **Checks:** 444 of 444 tests pass, and seeds 1–5 to 2050 pass every sanity check.
- **Then open:** `corporations.churn` failed on seed 5. It passes after step 3.

### Milestone 2, step 3: runaway growth

- **Cause:** province development compounded at a fixed rate, so world output reached 258–341 times 1999. See [the comparison](../reports/growth-6.9.md).
- **Fix:** development slows as levels rise (`development.drift_slow_level`). Public expectations of growth, accepted taxes in ageing nations, catch-up growth, the war target and migration were retuned for a slower world.
- **Result, 15 seeds to 2200:** world output is 27–30 times 1999 (target 20–40), and about half of nations reach the top tier.
- **Pass mark:** 6 of 10 new seeds (6–15) pass every check. The mark is 8. Wars and government changes stay in range on 8 of 10.
- **Checks:** 446 of 446 tests pass, and seeds 1–5 to 2050 pass every sanity check.

### Milestone 2, step 4: social neglect and Automated paths

- **Social neglect:** funding less than 85% of social needs costs growth, approval and stability. Leaving a budget alone for 50 years now costs the United States about 10% of output and Italy about a third.
- **Paths:** at the Automated tier a nation chooses Resource state, Finance hub, Research power or Welfare state in Politics → Path. Save format 15.
- **Balance, 10 new seeds (16–25) to 2200:** the paths are worth 3.6–4.7% of output each, and none passes half of takers in 2150. See [the results](../reports/automated-paths-6.9.md).
- **Pass mark not met:** 4 of 10 seeds pass every check. The mark is 8. Most failures are near misses in one decade or 0.02 °C.
- **Checks:** 455 of 455 tests pass, and seeds 1–5 to 2050 pass every sanity check.
- **Next:** step 6 (let rankings move).

### Milestone 2, step 6: decline

- **Decline:** ageing, military overreach, debt and lost industries build strain; past 55 a nation's development wears down until it reforms. See [the rules](DECLINE.md). Save format 16.
- **Revolving-door governments fixed:** a new government gets six years before a revolution or collapse can build. One nation used to change government up to 64 times in a campaign.
- **Warming per tonne** raised to 0.0006 °C per Gt, because slower growth had pushed warming onto the lower limit.
- **Result, 10 new seeds (26–35) to 2200:** single leaders now fall, but the overall order moves only a little more. See [the results](../reports/decline-6.9.md).
- **Pass mark not met:** 4 of 10 seeds pass every check. The mark is 8.
- **Checks:** all 462 tests pass, and seeds 1–5 to 2050 pass every sanity check.

### Milestone 2: pass mark, second attempt

- **Fixed:** corporations that stopped merging late in a campaign, war bursts, and decades with too few government changes.
- **Result, 10 new seeds (36–45) to 2200:** 7 pass every check, up from 4. The mark is 8. See [the results](../reports/pass-mark-6.9.md).
- **Checks:** all 463 tests pass, and seeds 1–5 to 2050 pass every sanity check.

### Milestone 2: defaults, power links and the final check

- **Fixed:** defaults that led straight to the next one, losers of land keeping all their debt, and small nations billed for huge power links.
- **Result:** 8 of 10 on seeds 56–65, then 7 of 10 on seeds 66–75 once the power link bug was fixed. After the oil fix, 10 of 10 on seeds 76–85. **The mark of 8 is met.** See [the results](../reports/pass-mark-final-6.9.md).
- **Checks:** seeds 1–5 to 2050 pass. All 464 tests pass; the speed test depends on machine load.

### Milestone 3, step 1: ambitions

- **Built:** three offered goals of 12–20 years, visible progress and a permanent reward, in Politics → Ambitions. See [Ambitions](AMBITIONS.md).
- **Fixed on the way:** alerts from national ideas showed twice.
- **AI results:** 50% of finished goals are achieved by 2050 (seeds 1–5) and 26% by 2200 (seeds 86–95). Food, allies, social care and leading a bloc mostly fail for the AI. That is open.
- **Checks:** 471 of 471 tests pass. Seeds 1–5 to 2050 pass. On ten new seeds (86–95) to 2200, 9 pass. Seed 86 fails `strategy.turnover` and one war-aggressor check.

### Milestone 3, step 2: three starting stories

- **Built:** the nation picker recommends the United States (easy), Iran (medium) and Ethiopia (hard), each with a story and three first steps.
- **Measured:** the order holds over 15 years on seeds 1–3, with and without orders. No starting figures changed. See [Recommended starts](STARTS.md).
- **Open:** a scripted player has won at least one starting goal for each nation, but not all nine.

### Milestone 3, step 3: ministers who do the work

- **Built:** trade, energy, industry and the navy can each be handed to a minister with one order, in World (F2) → Cabinet. See [Departments](DEPARTMENTS.md).
- **Checks:** AI nations are unchanged (seed 1 to 2012 gives the same report), so the 2200 campaigns were not rerun.

### Milestone 3, step 4: a guided first year

- **Built:** three tasks chosen for the player's nation (sign a treaty, fix a shortage, pass a test of strength), then a first ambition. It replaces the panel tour. See [Guided first year](FIRST_YEAR.md).
- **Changed from the plan:** nations without a beatable hostile neighbour impose sanctions or send an envoy instead of winning a border conflict.

### Milestone 3, step 5: stand-in players

- **Built:** four scripted players from three starts, run on every release tag. See [Stand-in players](STAND_INS.md).
- **Result (six seeds, 20 years):** all three checks pass, the first one narrowly. The trader wins as the United States and Iran, the builder as Ethiopia.
- **Fixed:** proposing trade to a nation on the day it was born crashed the game.
- **Open:** conquest never pays, and the United States does almost as well with no player at all.

### Milestone 3, step 6: fewer, better interruptions

- **Built:** alerts are ranked by cost. At most five get an icon and a sound, plus offers that wait for an answer; the rest are listed in the monthly briefing. See [Alerts](ALERTS.md).
- **Measured:** icons fall from 9.5–13.7 to 4.3–4.9 and new alarm sounds from 2.8–4.8 to 1.2–1.5 a year.

### Milestone 4: wars worth fighting

- **Causes and terms:** four new causes of war (independence, resources, humanitarian, orbit) and lasting terms such as puppets, demilitarized borders, concessions and freed regions. See [WAR_AIMS.md](WAR_AIMS.md).
- **Fronts and after-action reports:** armies hold or advance along a front, for the player and the AI, and a finished war explains what decided it. See [FRONTS.md](FRONTS.md).
- **Balance:** victory lifts a government and defeat hurts it, and a human who ignores cabinet decisions loses approval. Doing nothing is no longer best from any start.
- **Pass mark: met on eight of eight AI campaigns to 2200.** In the last 80 wars no cause passes 60% (highest 51%), and 54–66% end in something beyond money or humiliation (mark: 45%). Save format 20.

### Milestone 5: two centuries that change

- **Built:** one new rule per age, four late world projects with a race to lead, drowned coasts and Arctic lanes on the map, land purchases, century reviews, 188 decision cards and ten stories. See [AGES.md](AGES.md). Save format 21.
- **Pass mark, cards:** met. Nine campaigns to 2200, played by scripts as the United States, Iran and Brazil, dealt 530–589 cards each. None came up more than 3 times in any 50 years.
- **Pass mark, priorities:** in 12 years as the United States, 2 of the 36 cards seen from 2150 were also seen from 1999. The alerts differ too: ambitions and faction demands in 1999, war weariness and debt in 2150.
- **Targets:** output in 2200 is 25–32 times 1999 (target 20–40). Borders are **below target on average**: 5–13% of provinces changed hands (target 10–15%). Results vary with the campaign. Cheaper land in peace deals, and AI attackers that held out for 60% of their goal, made no clear difference, so neither was kept. Only about a quarter of late wars move a border.
- **Late projects:** all eight now finish before 2200 in most campaigns. In one of the last three the First Starship was still unfinished.
- **Known:** the industrial capacity check still fails somewhere after 2120, as it did before Milestone 4. Factories exceed needs by about 80%.

### Milestone 6: a build other people can play

- **Readable screens at 1366×768:** technology names and watch-list entries wrap instead of being cut. The army and concession tables no longer push their panels off the screen. The national office stands beside the watch list. The client's survey now reports cut text, windows off the screen and sideways scrolling.
- **Smaller files:** `MapView.cs` 1,924 → 605 lines and `Main.cs` 1,536 → about 950, with no change in behaviour.
- **Saves that last:** real saves from versions 2 to 21 load and play in every test run. See [SAVES.md](SAVES.md).
- **Performance:** F11 now ends with a plain sentence: smooth, playable, or which preset to choose.
- **Tester kit:** message, ten questions and how to judge them. See [TESTERS.md](TESTERS.md).
- **Open, needs people:** frame rates on ordinary PCs, a minimum PC, and 5–10 outside testers. The pass mark (half start a second session) cannot be measured without them.

### Additions after Milestone 6 (owner's answers, 25 December)

- **Playable speeds:** 1, 2, 4, 8 and 16 days a second. A year at full speed takes about 23 seconds.
- **Struggling factories:** industries fall into distress and close plants. The player or the AI can pay to keep them open. See [FACTORIES.md](FACTORIES.md).
- **Leaders with character:** a temperament and a dream steer wars, ambitions and focuses. See [LEADERS.md](LEADERS.md).
- **National focus tree:** 39 focuses in four branches, with claims on real provinces. See [FOCUSES.md](FOCUSES.md).
- **National drive:** a nation that does nothing stagnates. Building tall is enough to avoid it. See [DRIVE.md](DRIVE.md).
- **New nations keep clean books:** they no longer inherit their parent's open treasury entries.

Campaigns to 2200, seeds 1 to 3:

| Check | Result |
|---|---|
| World output against 1999 | 30× in all three |
| Industrial capacity against need | 1.03 to 1.18 (before: up to 2.3) |
| Wars per decade | 12 to 25 in 58 of 60 decades. **Two exceed the limit of 25:** 35 (seed 1, 2180s) and 28 (seed 3, 2110s) |
| Wars fought over claims | 34 to 44% |
| Government changes per decade | 17 to 40, inside the limits |
| Provinces with a new owner in 2199 | 9.1 to 10.4% (target 10 to 15%) |

### Milestone 3: pass mark

- **No scripted strategy wins from all three nations:** met, narrowly.
- **Play Ethiopia for 10 years without the docs and always name your next goal:** needs a person. See the first playtest item below.

### Playtest checklist

Additions:

1. Play a year at speed 5 and at speed 3. Are the steps right, or should one be faster?
2. Open Politics (I) → Focus. Choose "Rearm the nation", then "Rightful borders". Do you understand which land you may now fight for, and from whom?
3. Play a peaceful nation with "Build tall" focuses only. Does the drive line stay above 40, and does it feel fair?
4. Give no orders for three years. Is the warning clear about what to do?
5. Open World (F2) → Factories in a recession. Is it clear why an industry closes and what it costs to keep it open?

Milestones 4 to 6:

1. Load or play to a war. Open Army (G) → Fronts, give one front an objective, and read the after-action report when the war ends. Does it explain the result?
2. Reach the AI Age (about 2020 for the leaders). Open World (F2) → Ages and let algorithms decide. Is the price clear before you choose?
3. Play past 1 January 2050. Does the review open by itself, and is your own story in it right?
4. Late in a campaign, look at Bangladesh and the Netherlands on the political map. Are drowned provinces clearly sea? Are the Arctic lanes easy to see and not in the way?
5. Set the resolution to 1366×768 in F10 and open every panel once. Is anything cut off?

Milestone 3 pass mark:

1. Start as Ethiopia with the guide on and play 10 years without opening the docs. Once a year, say what your next goal is. Note when you cannot.

Alerts:

1. Play a year as Iran. Is each icon in the top bar worth the interruption?
2. Hover "+3" (or similar) and click it. Are the minor notices easy to find in the briefing, and does clicking one take you to the right panel?
3. Start a war. Check that war and exhaustion alerts take over the top bar.

Guided first year:

1. Choose Iran, leave "Guide my first year" ticked and start. Can you finish the three tasks from the cards alone?
2. Open a panel the card names. Does the card stay readable, and does it tick itself off?
3. Start as Ethiopia. Is it clear what to do while you wait for the peace offer?
4. Hide the guide. Check that the tasks stay in the National watch list and that Game (F10) reopens it.

Ambitions:

1. Start as Ethiopia, open Politics → Ambitions and pick "A secure sea route". Is it clear what to do next?
2. Sign the treaties it names. Does the progress bar start to move within a few months?
3. Check that the goal stays at the top of the National watch list.
4. Give up a goal. Check that legitimacy falls and new offers appear.

Departments:

1. Open World (F2) → Cabinet and hand Trade to "Balanced". Do agreements and reports appear within a year?
2. Set Navy to "Save money". Check that no new ships are started.
3. Press "You decide". Check that the minister stops.

Recommended starts:

1. Choose New campaign and press each of the three buttons. Does the map move and the story change?
2. Start as Ethiopia and follow the three steps. Does the war end within about a year?
3. Pick any other nation. Check that its 1999 briefing still shows.

Earlier items:

1. Load a long-running older save. Check that Treasury shows the same debt and interest as before.
2. Play a few years and check that the maturity chart still looks right.
3. Take a facility or bilateral loan and check that it stays listed separately from bonds.
4. Fight a war with your military rival. After peace, drop the rivalry and try to name them again: Diplomacy should say the war settled it.
5. Play past 2050 and check that border conflicts end in ceasefires more often than in wars.
6. Set social spending far below its need. Check that growth, approval and stability fall and that the tooltips say why.
7. Start as a poor nation such as Nigeria. Check that its social needs feel hard but fixable.
8. Reach the Automated tier, or run the client with `--load SAVE`. Choose a path in Politics → Path, then check the tier name in the top bar and the Ledger.
9. Take Research power, cut the research budget below 2.5% and check that a warning appears.
10. Raise military spending and debt for a decade. Check the Strain line in the Budget (F), its tooltip and the warning at 40. Then reform and check that strain falls.
11. As a large nation, open Energy and offer a small neighbour a large power link. The button should be disabled and say that it cannot pay its half.
12. Take land in a war. Your debt should rise by that land's share of the loser's debt.

## Alpha 6.8 integration preview

[Windows build 69be27a3](https://github.com/DB345/sharrum/commit/69be27a38031e0a7904e845f2354262d73641c7e) merges [the 6.7.5 client](https://github.com/DB345/sharrum/commit/ca0d7aed08ab399eb24ed1fe0f63911fb37c57c3) and [Claude’s simulation](https://github.com/DB345/sharrum/commit/2fc1c3904c261cd09d0f53d4ce66679bb1bc19d2). The [simulation notes](CLAUDE_6_8_PROGRESS.md) describe changes to supply, conflicts, peace, starting forces, alliances, council votes, budgets, recession detection and simulation performance. Use a new campaign to evaluate starting forces.

### Integration checks

The [verification run](https://github.com/DB345/sharrum/actions/runs/50710381797) built the Godot 4.4.1 .NET preview and regenerated the code map. Both source branches remain separate from this preview.

- A 6.7.5 observer saved on 1 February 1999. After migration, continuing to 1 April and resuming the 1 March checkpoint both produced state hash `55ac35eef867ae9bbbf743d44148258c`. The new recession counter starts at zero for older saves. The loader checks the original saved data before migration.
- The two-seat host accepted a tax order and advanced to February after both votes. Restarting the host restored the campaign with readiness cleared. For multiplayer use a new slot and matching builds. Two-PC play remains untested.
- A rendered campaign verified the picker, launch as Italy, wheel limits, drag across both sides of the date line, camera settling and keyboard travel. The zoom sequence moved on 31 of 32 frames with 0.00 px reported drift. Additional captures reached the US April briefing and the Iranian cabinet decision screen. The rendering worker uses software graphics, so consumer GPU performance remains open.
- All 438 tests passed with zero skips across four complementary groups (30 campaign, 113 economy, 108 military, 187 remaining). The 34 overlapping package checks also passed. Five observers reached 1 January 2050 with 56–69 wars started and passed the combined sanity checks.
- The portable game and host reached 1 February 1999 on Windows. The native capture rendered Tokyo on the Microsoft Basic Render Driver through ANGLE. Four file hashes matched the Windows test machine. The package includes all eight changed data and schema files from Claude. The client and host both report the same source revision. ClamAV reported zero detections across 586 files including the export archive.
- The unsigned Windows x64 ZIP contains 585 unique entries and passed ZIP integrity checks. SHA-256 is `aa3599b8e53ff30e30aacaf9d33edec7a86db409b8f4d4a2dc267d313fab5fed`.

### Playtest checklist

1. Start fresh as the United States or China. Compare the army, fleet and wing composition with the military budget.
2. Follow a war from mobilization to its first peace offer. Track inventory, active fighting and the war goal.
3. Pan across the Pacific with F3 on, then save to a separate slot, reload and check the next monthly briefing.

## Alpha 6.7.5 camera preview

The [Windows preview](https://github.com/DB345/sharrum/commit/e03977fc41170d250f97c03109807e621839c5da) is isolated on `chatgpt/alpha-6.7.5-camera` from the 6.7.4 preview. The camera eases wheel changes around the pointer, ramps keyboard travel and keeps direct mouse drag. It reuses border geometry and skips distant land, haze, labels, cities and formation markers. A single pass draws each boundary, so fine joins and coastlines can look a little sharper.

### Rendered checks

The [campaign test](https://github.com/DB345/sharrum/actions/runs/50709274289) crossed the Pacific both ways, verified the zoom limits, moved 149.98 px against a 150 px expected keyboard displacement, stopped and captured Regions, Continents, Terrain and Political. The scripted zoom returned to 4×. The UI test harness is excluded from the portable release.

The [matched comparison](https://github.com/DB345/sharrum/actions/runs/50709369281) ran both debug clients sequentially on one Mesa llvmpipe runner at 1366 × 768, paused in Italy, using Godot 4.4.1 .NET. The 60 Hz fixed time step controls input timing. Each row gives median and p95 **wall milliseconds** for 32 frames. The pan moves the camera directly. Wheel events use injected input. The runner could not set VSync.

| Phase | 6.7.4 | 6.7.5 |
| --- | ---: | ---: |
| Pan | 699.2 / 713.3 | 224.4 / 251.0 |
| Zoom | 712.7 / 783.5 | 175.7 / 221.1 |
| Settle | 719.4 / 727.3 | 219.4 / 227.4 |

Scale changed on 31 of 32 wheel frames, up from 16. Peak absolute log step fell from 0.1398 to 0.0708. Estimated anchor drift fell from 2.21 to 0.00 px at the reported precision. Easing continued for 17 frames after the scroll burst, so the zoom and settle phases traverse different scales from the baseline. Managed allocation on the probe thread dropped from 1,324 to 551 KB during pan and rose from 2,430 to 2,890 KB during zoom and 338 to 2,584 KB during settle. Sustained high-refresh play and GC stalls still need hardware testing. The picker test zoomed, dragged, searched, selected Italy on the map and started the campaign.

### Portable build

All 34 targeted tests passed. ClamAV found zero infected files in 586 scanned. The delivered unsigned archive passed a ZIP integrity check. Its executable, pack, client assembly and host executable match the Windows test machine. The host and client reached 1 February 1999 on Windows. The host's seed 1 report matched 6.7.4 except for timing. All 49 content files were byte-identical. The full simulation suite and an extended multiplayer game were outside this camera check.

Windows rendered Tokyo through ANGLE on Microsoft Basic Render Driver after a fallback warning. The short capture reported 4 FPS on that virtual adapter. Consumer GPU performance remains unmeasured.

Archive SHA-256 `571be6435a677ab1212902ae0b64722c4d45e9d4ebd2431faf0cd9a98fecebef`.

### Playtest checklist

1. Use F3 with the same resolution and quality settings in both previews. Pan while paused, then repeat while the clock is running.
2. Scroll in and out over a small coastal province. Check that the pointer stays anchored, labels appear in time and borders remain continuous.
3. Drag across the Pacific in both directions and select a unit on either side. Compare day and night with cities visible.

## Alpha 6.7.4 preview

See [seasonal surfaces and motion](ART_REVIEW_6_7_4.md) for the new equipment rig, city details, weather and map timer repairs. No simulation, content or save migration changes.

## Alpha 6.7.3 preview

See [materials and motion](ART_REVIEW_6_7_3.md) for the latest isolated presentation build and acceptance evidence. Save data and simulation code remain unchanged.

## Alpha 6.7.2 art preview

See [cities and formations](ART_REVIEW_6_7_2.md) for the updated inspector, evidence and remaining review. No changes to the simulation branch.

## Alpha 6.7.1 visual preview

[Models and borders](ART_REVIEW_6_7_1.md) builds on stable Alpha 6.7 on an isolated review branch. It changes client presentation only. The 6.7 evidence below remains the baseline.

## Alpha 6.7 presentation

See [release notes](ALPHA_6_7_RELEASE.md), [phase status and remaining work](ALPHA_6_7_PROGRESS.md), [audit](UX_AUDIT_6_7.md) and [measurements](ALPHA_6_7_PERFORMANCE.md). No backend changes. Continue AI war investigation separately.

## Alpha 6.6 integration

The cabinet now exposes the industrial input graph, mobilization and equipment coverage, tax composition, lending and monetary policy. F4 → Briefing opens the three national views. The Economy and Supply map modes place aggregate indicators at the capital. See ALPHA.md for controls and docs/CHATGPT_HANDOFF.md for simulation details.

### Playtest checklist

1. Start the US, Iran and Ethiopia. Expand a refinery, inspect its first payment after the monthly close and compare military fuel production before and after completion.
2. Compare mobilization levels, capacity and replacement needs. Check a force against available transports before moving offshore.
3. Change tax composition, advance several months and compare the cash chart with ledger postings and the budget. Save and reload a manual interest rate.
4. Run a two-seat game. Send a bilateral loan, answer it in Treasury and resume the host. Verify the creditor and borrower see opposite sides of the same obligation.
5. Check the opening Gulf crisis, Passos guarantee, war forecast, withdrawal and peace terms. Review labels against snow and coastlines at several zoom levels.

Known limitations include session-local charts, national rather than geolocated production, starting inflation at target, brief AI wars and no bilateral loan counteroffers. Long-run observer thresholds are reported separately from unit tests.


**Current phase:** Phase 19 and 19b complete. No further numbered phase is scheduled. Recent unnumbered additions: [supply lines, veterancy, war damage, refugees and rebuilding](WARFARE.md); the intelligence map mode, a first-run tutorial and synthesised music and sound (see [URBAN.md](URBAN.md)). [Private multiplayer](MULTIPLAYER.md) now connects through Godot or a browser.
[Alpha 0.1.0-alpha.6.5](../ALPHA.md) · F2 world supply shocks, diplomatic packages, cabinet programs, construction, equipment, army groups, national promises and resumable private campaigns. Save format 10. See the test scenarios and release notes in ALPHA.md.

Alpha 0.1.0-alpha.6.4 · F4 cabinet, six monthly comparisons, 57 decision cards including four follow-ups, campaign preferences, sponsored resource projects, battle forecasts and orders, new 3D miniatures, relief lighting and airfield placement. See the architecture notes for tests and save format 9.
Graphics branch · Animated main menu and searchable nation selection, illustrated and 3D inspection cards, geographic shading, local fog and 23 mode-specific tooltips. See ARCHITECTURE.md.

Keep this file short: it is read at the start of every session. When a phase is done, add one line to the table, move its full notes to `docs/archive/`, and keep only the latest two playtest checklists here.

## Completed

| Phase | Done | What it added |
|---|---|---|
| 0 Foundations | 2026-12-11 | sim core, clock, RNG, save/load, headless runner, scripts |
| 1 World map | 2026-12-11 | Natural Earth provinces, regions, sea zones, map client |
| 2 Time & UI shell | 2026-12-11 | real-time runner, speeds, top bar, outliner, tooltips |
| 3 Population & economy | 2026-12-11 | population, GDP by sector, budget, development |
| 4 Resources & trade | 2026-12-11 | goods, deposits, world market, routes, agreements |
| 5 Technology | 2026-12-12 | tech tree, eras, research, licences, world projects |
| 5b Energy | 2026-12-12 | power plants, dispatch, prices, links, transition |
| 6 Government & politics | 2026-12-12 | governments, leaders, factions, elections, separatism, migration |
| 7 Diplomacy | 2026-12-12 | opinion, treaties, blocs, Council, influence; typed rivals |
| 8 Land war & peace | 2026-12-12 | armies, combat, occupation, peace deals; justified and merging wars |
| 9 Navy | 2026-12-12 | fleets, sea battles, landings, blockades, chokepoints |
| 10 Air & drones | 2026-12-12 | air superiority, bombing, drones |
| 10b Conflicts below war | 2026-12-12 | border clashes and strikes, ceasefires, escalation |
| 11 Modern brakes | 2026-12-13 | unrecognized annexations, insurgency, sanctions, coalitions |
| 12 Corporations | 2026-12-13 | sectors, corporations, concessions, lobbying, cartels |
| 13 Espionage | 2026-12-14 | intelligence agencies, covert operations, proxy support, domestic movements and PMCs |
| 14 Nuclear deterrence | 2026-12-14 | [status, programs, peace limits, treaties and timed gaps](archive/phase-14.md) |
| 15 Offshoring & automation | 2026-12-14 | [factories, host investment, strategic exposure, reshoring and employment policies](archive/phase-15.md) |
| 16 Global crises | 2026-12-15 | [climate](archive/phase-16-1.md), [response](archive/phase-16-2.md), [crises](archive/phase-16-3.md) and [UI and verification](archive/phase-16-4.md) |
| 17 Strategic AI | 2026-12-15 | [utility scoring, staggered reviews, F8 overlay and 20-seed soak](archive/phase-17.md) |
| 18 Balance | 2026-12-15 | [50-seed report](../reports/balance.md) and [verification](archive/phase-18.md) |
| 19 UI completeness and polish | 2026-12-16 | [Panels, tooltips, narrative events, campaign controls and full observer verification](archive/phase-19.md) |
| 19b Art pass | 2026-12-16 | [Political map, city markers and unit badges](archive/phase-19b.md) |
| National identity | 2026-12-16 | [194 starting flags and 26 formations](FORMATIONS.md) · [National ideas](NATIONAL_IDEAS.md) |
| Seasonal map | 2026-12-16 | [Relief, inland water and daily seasonal weather](WEATHER.md) · 20 focused release tests passed |
| Weather gameplay | 2026-12-16 | [Drought, infrastructure damage, heating, changing vegetation and regional storms](WEATHER.md) · save version 8 |
| Political overlay | 2026-12-16 | [Adjustable national tint over relief, weather and monthly impacts](WEATHER.md) |
| Windows build | 2026-12-16 | [Portable Windows x86_64 zip, export script and CI workflow](WINDOWS.md) |
| Deterrence map · Urban growth 1 | 2026-12-16 | [Tier icons in their own map mode and the nation overview; city footprints, industry, transport and night lights](URBAN.md) |

Phase 18 reached 40/50 joint passes. The stricter unanimity checks still flag population growth and government changes.

Phase 13 decisions and verification are in [the phase notes](archive/phase-13.md).

Full notes, test counts and verification details for Phases 0–12: `docs/archive/PROGRESS-to-phase-12.md` (search it; do not read it whole).

## In progress
Alpha 6.6 simulation (branch `claude/alpha-6.6-simulation`): phases 1–3 done: industrial economy, military logistics, and finance and monetary policy (save 12). Phases 4–10 not started. Integration notes: [CHATGPT_HANDOFF.md](CHATGPT_HANDOFF.md).

Urban growth. Stage 1 is visual and driven by the economy. Possible next stages: footprints shaped by real terrain and coasts instead of province centres, sea and air links, war damage and blackouts shown by province, and a saved F6 preference.

## Blocked
_(none)_

## Environment notes
- The cloud dev container has no .NET or Godot preinstalled: `apt-get install dotnet-sdk-8.0`, and Godot from `github.com/godotengine/godot/releases/download/4.4.1-stable/Godot_v4.4.1-stable_mono_linux_x86_64.zip`.

## Playtest checklist for the owner
Checklists for Phases 0–16.4 are in the archive.

### Deterrence map and urban growth
1. Press ' for the Deterrence map. Check that the five icons are distinct at world zoom and small states such as Israel remain visible.
2. Open Russia's and Pakistan's overviews and hover the icon. Check the explanation, defense and status line.
3. Zoom into Europe and India at 2–4×. Do the footprints, industry and gold trunk lines read clearly without crowding the borders?
4. Press F6. Compare Europe, India and Africa at night. Then run 20 years and check that growth is visible.

### War, spies, tutorial and sound
1. Start a war abroad (or run `--war-torn 1484`). Zoom in on your army: check the convoy line, the raided legs and the supply line in Army (G).
2. Cut a line by taking the depot. Check the red crate, the attrition reason, and the AI falling back.
3. After a few battles, check the chevrons and the veterancy rank. Look at ruins, cranes and refugee streams, and toggle Pay for reconstruction.
4. Press \ and build a network in Diplomacy (H). Check the threads, the eye, and the operation flash.
5. Run `--war-torn 1442 --closed-borders`. Check the barriers on the Sudanese border and Eritrea's opinion of Sudan. Then open your borders as a host: check the cost and nationalist anger.
6. At war and outgunned, hire contractors in Corporations (;). Check the PMC tag, that they cannot merge or disband, the monthly fee, and that unpaid ones leave. Watch for guard posts at concessions in unstable states.
7. Run long games and look for a corporate client state (dark gold on the corporate map; the event log). Check the world's opinion and that a captured government cannot nationalize its captor.
8. Open Politics (I) → Ideas. Check the heritage, then choose the first reform when it unlocks (3 techs gained; `--advance 2200`). Form a nation (Overview) and check that the legacy line is at half strength and the earlier reforms stay as slots.
9. Delete `user://meridian.cfg` (or use Game → First-year guide) and play through the guide. Check the Music and Effects volumes and the war music.
10. Start as Ethiopia (56) and open Corporations (;). Hire three units by signing over natural gas in Gode. Check the two-point legitimacy loss, 11 prepaid months and the new concession. Save and reload, then check that the credit counts down and the firm keeps its rights after dismissal.

Alpha 6.1 separates automated mouse tests from the shipped client and gates Windows uploads on ClamAV, picker and multiplayer tests.


## Alpha 6.8.1 benchmarks

F11 launches a 90-second replay from the title screen. Playtest checklist

- Check zoom and the longitude seam for stalls.
- Confirm all nine scenarios finish and Speed 5 advances.
- Repeat at the same resolution and compare p99 and over50.
