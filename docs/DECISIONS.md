# Decisions Log

Record every design or technical choice here: date, decision, reason. Do not relitigate entries without the owner's approval.

## Client visual framework · 2026-12-24

- Keep indicators and their explanations together on pages, keep Budget's close action fixed and scroll the complete form. The 1366×768 map retains room for National watch.
- Preserve existing mode shortcuts and use one icon per mode. Put the key behind interactive panels. Allow alternate colours locally and retain explanations, status marks and numbers. Omit a country label when there is insufficient interior space.
- Use observed values for Treasury and approval trends. Prior monthly approval is unavailable from a loaded campaign. Start with the first observation and tell the player when a second point will appear.

## Owner decisions (2026-12-11)
- **Setting:** real-world map, real countries under **fictional names**; no real leaders, companies or flags.
- **Dates:** 1 Jan 1999 → 1 Jan 2200.
- **Mode:** sandbox; single-player only; tutorial later.
- **Conquest:** EU4-style simplicity; it must be fun.
- **Navy:** EU4-style. **Air:** HOI-style air superiority. **Drones:** attach to armies OR contest air superiority; very vulnerable alone.
- **Map:** provinces and regions.
- **Time:** real-time with pause, **daily ticks** (owner confirmed). Combat, air and naval engagements resolve in hourly sub-steps behind the scenes. This is final; do not revisit.
- **Nukes:** deterrence only. Deterrence can be weakened by projects (missile defense), espionage, collapse, treaties and upkeep, and every gap is temporary.
- **Corporations:** several competing corporations per sector, competing for countries and resources, influencing elections and demand.
- **AI goal:** every nation pursues maximum power through opportunistic expansion and domestic improvement.
- **Engine:** Godot 4 (.NET), C#, with the simulation as a standalone library.
- **Scope:** full-scale game, built layer by layer.

- **Real country names (2026-12-12):** countries use their real 1999 names and adjectives (e.g. Germany, Yugoslavia, Swaziland, East Timor), set in `content/countries.json`. Every other name stays fictional: provinces, areas, regions, sea zones, chokepoints, blocs, the Council, leaders, parties and nations born after 1999 (generated names still may not equal or resemble a real country name; the new 1999 names were added to `forbiddenNames`). Flags stay procedural. `ContentForge --reroll` now keeps names and rerolls only colours and flags.

## Typed rivals (2026-12-12, owner request)
- **Three kinds, one rival each:** military, economic and technology. A nation holds at most one of each, and no nation fills two slots. Kinds live in `NationDiplomacy.RivalKinds`; a rival with no kind counts as military (older saves).
- **Who fits:**
  - Military: not an ally; near (sharing a land or strait border, or within 1,000 km) and within 3× in power, unless both are great (permanent seats or ≥5% of world GDP each); opinion ≤ −10. A grudge (≤ −50) ignores the power gap; great powers that are not near and similar need ≤ −20.
  - Economic: GDP within 2.5×, and either both ≥2% of world GDP or within 6,000 km on the same continent.
  - Technology: both in the top 35% by techs known, within 15% of each other.
- **AI choice:** for each kind in turn, the lowest score wins: a closeness term per kind (power, GDP or techs; per-capita income and distance as tie-breakers) minus dislike (weighted 2 for military, 0.5 for the others). Reviews run every 5 years, sooner if a slot is empty or a rival stops fitting.
- **Effects by kind** (simplest distinct roles):
  - Military: blocks every treaty and trade/energy deal (the old rival rule); opinion −60/−30; a rival 1.5× stronger starts an arms race (military spending target ×1.15).
  - Economic: −1.5 on trade acceptance (deals still possible); opinion −25/−10.
  - Technology: no licences, gifts or research agreements; a rival at or above our tech level adds +3% research (tech race); opinion −15/−5.
  - Shared rivals: +10 opinion if both are military, otherwise +5. Council votes weigh rivals by kind (1.0 / 0.4 / 0.2). Influence from stronger rivals compares power, GDP or techs by kind.
- **History tuning** to get believable 1999 picks: Russia–USA −45, plus Turkey–Syria, Turkey–Armenia, Peru–Ecuador, Japan–Russia, Nigeria–Cameroon, Egypt–Sudan. Result in 1999: 42 military, 188 economic, 79 technology rivalries (USA: China / Japan / UK; India–Pakistan, the Koreas, China–Taiwan, Iran–Iraq).
- **Runner catch-up** (`runner.max_catchup_days`) raised from 8 to 20: at speed 5 (120 days/s) 8 days covered only a 67 ms monthly pulse, well inside the 150 ms budget, so the runner silently dropped days (85 days/s). 20 days covers a full-budget pulse.

## Justified wars and merging wars (2026-12-12, owner request)
- **Justification instead of a cap.** Phase 10 briefly capped AI declarations at 2 a year. The owner asked that a justified war always be possible, so the cap is gone. Every casus belli now has a justification score (`MilitaryModel.Justification`):
  - a claim or a Council sanction: 1.5, against anyone we do not like;
  - a rivalry: our hatred ÷ the AI's war opinion (1 at −25, up to 2);
  - no cause: at most 0.5 (at −120 and beyond).
- **The AI declares with its most justified cause.** A cause counts as justified at a score of 1.
  - World tension, the brake when many recent wars, still slows justified wars, but never below 0.3× (`ai_military.war_justified_min_tension`).
  - Weak causes are fully subject to tension, and are only usable in quiet times, when tension lowers the bar to 1 ÷ tension.
  - Tension is back to squared with a 0.1 floor. The war target is 14 a decade, because merged wars now count as one.
- **Joining instead of a second war.** Declaring war on a nation that is already at war joins that war on the side against it, if:
  - nobody on the target's side is our ally, has a pact with us, or is under a truce with us;
  - the war has fewer than 12 participants.
  
  It costs the same as a declaration but counts as no new war.
- **Merging wars.** After each declaration and every month, two wars merge when their factions overlap: they share a participant, or nations on matching sides are allied or share a bloc. They merge only if:
  - nobody ends up on both sides;
  - no one would fight an ally;
  - the merged war has at most 12 participants (`military.war_merge_max`).
  
  The older war absorbs the newer one. Warscore is averaged, weighted by participants. The newer war's goal stays only if its attacker is now on the attacking side. The newer war is recorded as "merged" and stops counting as a separate war, both for world tension and for observe's war counts.
- **Observe's war floor drops from 5 to 3 a decade** (`sanity.war_per_decade`). A war now means one distinct conflict, often a coalition, and quiet decades of 4 such wars occur. The ceiling stays at 25.
- **Oil peak window widened to 2025–2060** (`sanity.oil_peak_window`). One seed peaked in 2029, a year before the old window, and real-world projections put the peak around 2030. One seed in five also shows a late-century rebound in oil demand (a second peak around 2141–2149). This was already present in Phase 9 and is left for the Phase 18 balance pass.
- **Conflicts below war** (undeclared clashes, strikes, proxy fights) get their own phase, Phase 10b, by owner request.

## Phase 10b — Conflicts below war (2026-12-12, Claude; owner request)
- **What a conflict is:** an undeclared fight between two neighbours over a zone of the target's provinces next to the instigator, up to 4 (`conflict.zone_max`), the richest first.
  - No allies are called, no warscore is kept, nothing is occupied and no land changes hands.
  - Starting one costs the instigator 2 legitimacy, and the target's opinion of it drops by 40.
  - The same rules as war block it: allies, non-aggression pacts, truces, co-belligerents, and a ceasefire still in force.
- **Monthly and abstract, like the air war:**
  - each side commits 15% of its army power plus its air power, with drones counting double (strikes), rolled ±30%;
  - each side loses 100 manpower per point of the other's committed power;
  - both sides gain 0.05 war exhaustion a month (0.1 brought a 45-change decade of coups in one seed);
  - the score moves up to 10 points a month toward the stronger side;
  - contested provinces produce 90% (`gdp.contested_output`).
  
  No armies move. That keeps conflicts cheap to run and easy for the AI.
- **How it ends:**
  - **escalation:** either side declares formal war with its most justified cause, and half the conflict's score carries into the war's battle score. Losses beyond 10% of a side's manpower pool force a decision. The side with the more justified cause declares war, if that cause is justified (score of at least 1); otherwise exhaustion forces a ceasefire. A first version always had the instigator declare, and about 40% of conflicts escalated, many into wars with no cause. A formal war declared between them some other way also ends the conflict as escalated.
  - **ceasefire:** at a score of ±60, after 36 months, or when a losing side's offer is accepted. A 3-year ceasefire then blocks new conflicts between the pair.
- **AI:**
  - a nation that does not declare war in its quarterly check may start a conflict instead:
    - only one conflict at a time;
    - against a land neighbour it dislikes (opinion ≤ −20);
    - only if it has at least 0.8× the neighbour's army power;
    - with a 35% chance (hawks double it, doves halve it).
  - each month, a side escalates (10% chance) when its cause is justified, it leads by 30 or more and it has the usual 1.4× strength edge. A side behind by 25 offers a ceasefire. The AI accepts unless it leads by more than 10 in a conflict younger than 12 months. AI offers to the player are not made; the player decides through the panel.
- **Client:**
  - a "Border conflict" button per target in Declare war;
  - a conflicts list with Escalate and Offer ceasefire buttons in the Wars tab;
  - conflicts in the World tab;
  - an alert per conflict;
  - an orange cross on each contested province in every map mode.
- **Observe:** conflicts are counted apart from wars. Sanity requires more conflicts than wars, and an escalated share of finished conflicts of 5–60% (`sanity.conflict_escalated_share`).
- **Left for later:**
  - proxy conflicts and covert support, in Phase 13;
  - conflicts between non-neighbours, such as pure strike campaigns;
  - capitals or a large share of output as escalation triggers;
  - AI ceasefire offers to the player.

## Archived decisions (Phases 0–12)
Claude's per-phase decisions are in `docs/archive/DECISIONS-to-phase-12.md`. They still stand. Search it before changing an older system, e.g. `grep -n -i "sanction" docs/archive/DECISIONS-to-phase-12.md`. Sections: Phase 0 Foundations · 1 World map · 2 Time & UI shell · 3 Population & economy · 4 Resources & trade · 5 Technology · 5b Energy · 6 Government & politics · 7 Diplomacy · 8 Land war & peace · 9 Navy · 10 Air & drones · 10b Conflicts below war · 11 Modern brakes · 12 Corporations.

## Token budget tooling (2026-12-13, owner request)
- **Short reading list:** PROGRESS.md keeps one line per finished phase and only the latest playtest checklists; full notes moved to `docs/archive/`. DECISIONS.md keeps owner decisions and owner-requested systems; Claude's per-phase decisions moved to the archive. New phases log here as before; when a phase is done, move its Claude decisions to the archive and leave a one-line pointer.
- **System map:** `docs/ARCHITECTURE.md` (hand-written, short) and `docs/CODEMAP.md` (generated by `scripts/codemap.py`) replace exploring the source.
- **Short script output:** `scripts/test.sh` and `scripts/observe.sh` print only failures and summaries (`VERBOSE=1` for everything). `scripts/sanity_summary.py` lists failing sanity checks. `scripts/sweep.py` runs balance sweeps against scratch content copies and returns one table.
- **Sub-phases:** Phases 16–19 are split into sub-phases in ROADMAP.md, one session each.

Phase 13 decisions are in [the phase notes](archive/phase-13.md).

Phase 14 decisions are in [the deterrence notes](archive/phase-14.md).

Phase 15 decisions are in [the workforce notes](archive/phase-15.md).

Phase 16 decisions cover [climate](archive/phase-16-1.md), [adaptation](archive/phase-16-2.md), [emergencies](archive/phase-16-3.md) and [crisis UI](archive/phase-16-4.md).

Phase 17 decisions are in [the strategic AI notes](archive/phase-17.md).

## Phase 18 — Balance

Kept all sanity thresholds intact. The Phase 17 baseline passed every campaign check together in 2/20 seeds. The goal is 40/50 full campaigns. The report also shows each individual rate and checks the repeated-bankruptcy limit across seeds. Retained the original observer verdict separately because some of its checks require unanimity.

| Setting | Previous | Revised | Reason |
|---|---:|---:|---|
| ai_energy.oil_retirement | absent | 0.95 | Reduce new oil plant investment as the energy transition matures. Late generation spikes pushed demand above the earlier peak. Existing assets keep operating. |
| politics.backslide_yearly | 0.004 | 0.003 | Temper repeated switches from democracy to autocracy. |
| ai_politics.reform_democracy_chance | 0.02 | 0.009 | Slow repeat reforms as the number of modern economies rises. |
| politics.revolution_months | 6 | 10 | Require unrest to persist before a revolution can occur. |
| separatism.rebellion_monthly_chance | 0.005 | 0.002 | Reduce secessions from prolonged rebellions. |
| ai_military.war_target_decade | 14 | 12 | Lower the pressure to start new wars during quiet periods. |
| climate.degrees_per_gt | 0.00048 | 0.00053 | The 2100 warming distribution clustered at the lower bound. Raise the simulated warming response while retaining the original target. |

The combined trial used seeds 3, 14 and 20 through 2100. See [verification](archive/phase-18.md).

The first 50 full runs cleared every individual rate, but only 34/50 passed jointly. Four early decades saw too few government changes and two late decades saw too many. The second trial exposed the existing linear modernization multiplier for coup and backslide risk in content. This lets the two ends of the development range vary independently.

| Setting | First trial | Second trial | Reason |
|---|---:|---:|---|
| politics.upheaval_poor | 1.4 | 2.15 | Increase political volatility where modernization is low. |
| politics.upheaval_rich | 0.75 | 0.67 | Reduce repeated turnover in mature economies. |
| population.birth_curve | 0.5 | 0.46 | Start the fertility decline earlier. Two campaigns exceeded the population growth limit. |
| separatism.rebellion_monthly_chance | 0.002 | 0.0013 | Two campaigns produced more than ten breakaways before 2100. |
| ai_diplomacy.seat_reform_share | 0.08 | 0.055 | Allow more rising powers to propose Council reform during quiet periods. |
| climate.degrees_per_gt | 0.00053 | 0.00055 | Account for lower population growth and a 2100 warming miss. |
| ai_military.war_justified_min_tension | 0.30 | 0.23 | Make a busy world dampen further declarations more strongly. |

## 2026-12-16 · Private multiplayer branch

The owner requested 2–8 human players with room for 32 later. Keep eight as the tested default. Start with a single authoritative simulation and a browser pilot. Monthly readiness is provisional pending playtesting.

## 2026-12-16 · Phase 19.1

Keep specialized panels together. Intelligence stays in Diplomacy, climate in Energy and wars in Army. Reuse validated offer commands for popup decisions. Keep the local campaign paused during a network game so a player can return to it on leaving.

## 2026-12-16 · Phase 19.2–19.5

Preserve a dedicated autosave slot so scheduled writes cannot replace manual saves. Keep UI preferences separate from campaign files. Reuse existing commands for event responses and preserve the simulation's facts when applying narrative text. Retain the final map after the report closes.

## 2026-12-16 · Political map art
- Keep the 25 handpicked colours and geographical city points in the Godot client. This preserves content hashes for saves and multiplayer. Other nations retain their generated colours and flags remain procedural.
- Show foreign stacks on the political map at 2× and above to leave room for labels. Other modes retain their existing threshold.

## 2026-12-16 · Flags and formation
- Starting countries now display recognizable flags. The owner requested fictional flags for new nations and historical restoration decisions including the USSR and Rome. These decisions supersede the earlier flag and generated-name restrictions for starting flags and named formations respectively.
- Formation changes identity in place to preserve existing treaties, seats and economic state. Initial tuning requires control and ownership of each starting capital and 75% of each region. See [the list](FORMATIONS.md).

## 2026-12-16 · Seasonal weather and relief

Political and terrain modes show Natural Earth relief and daily regional weather. The visual model uses the existing global warming reading. It consumes no simulation RNG and adds no save data. Economic and movement effects would require a separate balance pass. The F7 toggle is local to each viewer.

## 2026-12-16 · Weather gameplay
- Weather now affects production, electricity demand and infrastructure. F7 controls only the local rendering. The monthly simulation samples the same weather function as the daily view.
- Storms use a connected regional footprint in place of the original single random strike. A flash flood can be repaired through infrastructure investment. Permanent sea-level inundation remains separate.
- Land cover changes slowly and affects harvests. Original terrain remains the basis for pathfinding and construction. Weather damage does not reroll on load.

## 2026-12-16 · Political overlay

The political view shares the terrain and weather base. National tint defaults to 55% opacity. Local settings control the blend without affecting peers or the simulation. Borders, labels, waterways and city markers stay independent of the national tint.

## 2026-12-16 · Deterrence map and urban growth
- Deterrence standing has its own map mode on the apostrophe key, since every letter is taken. Political labels show names only. The five icons are procedural and shared by the map and the nation overview.
- Urban growth starts as a presentation layer: `UrbanView` is rebuilt from population, development, industry, infrastructure and blackouts. It adds no save data or RNG use. Its tunables are in `defines.json`, which changes the content hash, so multiplayer peers need the same build.
- Footprints are not capped by province area, so metropolitan areas can spill past small provinces. Day footprints appear from 1.6× zoom. Night view (F6) is local, like F7.
- Cities are rendered in the land shader as a procedural street-and-block texture, not as drawn markers, so sprawl covers populated provinces. The client spreads footprints that exceed a province's area into neighbouring provinces. This is presentation only and does not affect the sim.

## 2026-12-16 · Windows build
- Ship a portable zip in place of an installer. Keep `content/` as plain files beside the executable so the content hash and multiplayer checks match the repository. The project icon is applied to the executable through Godot's own resource editing.

## 2026-12-16 · War damage on cities

- Fires, scorch and smoke are client-only, derived from control, sieges, battles and bombing in the snapshot. No save data, no RNG, nothing for the AI to use. Fire placement uses deterministic shader noise; the smoke layer sits above occupation stripes and below labels and units.

## 2026-12-16 · Animated unit models

- Unit models are procedural vector drawings, not sprites or 3D models: no art pipeline, they scale cleanly, and the colours come from `defines.json`. Pose is derived from the snapshot (path set = moving, in battle = firing), so there's no new sim state. The marker's `Lead` type is a presentation field with ties broken by type order, so it's deterministic.

## 2026-12-16 · Supply lines and veterancy

- Supply is traced as a daily breadth-first search over provinces and sea zones rather than modelled as moving convoy entities. That keeps it deterministic and cheap: routes are memoised per owner and location, and armies at home skip the search. Convoys on the map are presentation only, drawn along the saved route. Raids come from enemy armies on or beside the line, air interdiction, and armed enemy fleets in its sea zones. That makes cutting a line something every existing unit type can do, without needing a new order.
- Veterancy is a per-unit number rather than discrete ranks. Ranks exist only in the UI. Reinforcement dilutes it, so throwing recruits at a veteran unit has a cost.

## 2026-12-16 · War damage and refugees

- Refugees are saved flows between provinces (from, to, people) rather than a per-province "displaced" counter. Return needs to know where people went, and the map draws the flows directly. People move with their age mix, so population is conserved. Hosts gain workers and output, and sources lose them, through the existing province model. No new economic effect is needed.
- War damage is separate from bomb damage. Bomb damage heals by itself within months; ground damage needs the province back and quiet, and a paid reconstruction programme speeds it up. That gives the player and AI a post-war spending decision.
- The intelligence map is built from a separate `IntelMap` snapshot on the diplomacy revision schedule. Its counters (`Operations`, `LastTarget`) let the client flash new operations without new events in the sim. `Agency.LastTarget` is the only new saved field.

## 2026-12-16 · Tutorial and audio

- The tutorial is client-only and data-free: a list of steps with lambda checks against client state, so it can't drift out of sync with the sim, and it's simple to extend. It doesn't pause or script the game. The player can ignore it, and every step can be skipped.
- Audio is synthesised instead of shipped as files. That keeps the repository free of binary assets and licence questions, and keeps the Windows build small. The cost is a simple ambient style. Proper composed music can replace the loops later without touching the hooks: the `Sfx` events and the mood flag.

## 2026-12-16 · Refugees and immigration policy
- The existing immigration policy now also governs war refugees, so there is one lever rather than a new one. Closed means none, restricted means a small quota, open means a large quota from further away.
- Refused refugees stay home instead of vanishing, so the population is still conserved. The cost is diplomatic (the source's opinion) rather than demographic.
- The nationalist satisfaction line is how the AI reacts. It already ties immigration policy to nationalist satisfaction, so no separate AI rule is needed.

## 2026-12-16 · Corporate contractors and client states
- Contractors are real armies owned by the host nation and tagged with the corporation, not a separate side. They then use combat, movement, supply and rendering unchanged, and an invader fights them like any defender.
- The corporation, not the host, pays and reinforces them, so hiring trades money for manpower. That suits rich but small or exhausted nations.
- Client states are rare (a captured, failed state; monthly chance) and loud (world opinion, corporate relations). They end by force (the garrison falls) or by time plus recovery, so the player always has a way out.


## 2026-12-16 · National ideas

- Ideas are tech-effect lists (the same parser and `TechModifiers` as technologies), not a new modifier system. Every existing figure and tooltip picks them up, and heritage applies from 1999 because it is added on top of the starting techs.
- Reform tiers unlock on technologies *gained* during the campaign, not known ones, so rich starters get no head start. Choices are permanent; the AI scores options by measurable needs (stability, power, war, mortality).
- Authoring is tiered: 40 hand-written majors, all 26 formations hand-written, and regional templates (region × economic profile) for the rest. A content check ensures that every country resolves to a set.
- Formation swaps the set instead of stacking: the founder's heritage stays as a half-strength legacy, and the number of adopted reforms carries over as filled slots. A nation never holds two full sets.

## 2026-12-17 · Fitted country labels

- Country names are fitted to the land, not sized by area at the centroid. The search is client-side and deterministic (a raster mask plus a distance transform from the province meshes). It prefers level text, accepts a tilt only for at least ~25% more size, and wraps long names onto two lines. A name that doesn't fit at a readable size (`client.map.label_min_px`) is hidden until zoomed in rather than spilling over borders. Layouts are cached per country until its provinces change, so the startup cost (~0.3 s) is paid once.
- (2026-12-17, later) Names may now tilt to vertical (read bottom to top, never upside down) and bend along a circular arc, drawn letter by letter on the curve. Readability costs keep compact countries level: a tilt must win ~1/6 more size, vertical ~1/2, a bend ~1/10. Each name is placed on its main landmass, with a mild pull toward the middle and extra room at its ends. Collision uses the true outlines of the labels. All names fade out from zoom 1.8 and are gone at 2.4.

## Contractor fees paid in resource rights

- A grant prepays a year including the current month and costs two legitimacy. Use credit first, then cash, then another grant. The firm keeps its rights after dismissal so cancelling cannot recover the deposit.
- Rank sites by yearly concession income, then province and good ID. A security firm can take rights without a bid. It opens a dormant site at the initial mine expansion scale. Ordinary auctions still require production.
- Ethiopia lacked any deposits. Added Ogaden gas reserves to the map generator with zero initial output. Normalizing reserve weights slightly adjusts other gas potential while keeping 1999 production unchanged.

## 2026-12-17 · Mouse input fixes

- The map's world-sized sea backdrop was a `ColorRect` with the default mouse filter (Stop), so it swallowed every click and mouse motion meant for the map: provinces couldn't be selected and drag-panning never started. It now ignores the mouse. `--click-probe` is a self-test for this kind of bug. It injects real clicks and drags and checks that every visible button is the control the cursor reaches.
- Left-drag pans the map (a press and release within 6 px is still a click, so selection moves to button release). Right and middle drag still pan. A panel just opened is raised above the other panels, so the one on top is the one that takes clicks.

## 2026-12-17 · Interface look

- One theme for every screen (`client/scripts/Ui/UiTheme.cs`). It sets a navy palette, gold for headings and the chosen tab, blue for selection, and styles for buttons, tabs, scroll bars, dialogs and tooltips. It is merged into the engine's default theme, because a theme set on the window does not reach controls under a `CanvasLayer`. Panels add only an accent colour (`UiTheme.Window`). Button variations: `NavButton` (top bar), `ModeButton` (map modes), `GhostButton` (close and quiet actions), `PrimaryButton` (one main action, such as Play as).
- The interface uses Inter (`client/fonts/Inter.ttf`, SIL Open Font License, text in `client/fonts/Inter-OFL.txt`). The OFL allows bundling with the game. The map keeps the engine font, which its fitted labels are measured against.
- The top bar is one strip: the nation, the screens, alerts, and a clock pill with the date and speed. Each figure shows as a muted caption beside a bold value. Map modes and shortcuts sit on a bottom strip. The province panel reads as a fact sheet, with keys muted and values bright.
- Screenshot: [interface.jpg](screenshots/interface.jpg).
- Panels never half-cover another control. Each frame, `LayoutPanels` puts an open panel against the outliner when it fits beside it. A wider panel is centred, and the outliner or province panel it would overlap steps aside until the panel closes. `--click-probe` also reports any panel that doesn't fit the window and any button off screen.

## 2026-12-17 · Strategic atlas
- Keep the map camera fixed during inspections. Country color comes from political ink, with neutral observer styling and consistent warning colors.
- A player sees controlled provinces, army and wing locations and their immediate land and coastal neighbors. Fleets reveal their zone, adjacent sea zones and their zone's coast. Observers retain the full picture. Borders, economics and diplomatic events remain public.
- Fog limits the standard Godot interface. It is not a multiplayer security boundary. The browser, simulation, saves and network payloads remain unchanged.
- Show actual readiness and supply. Do not infer wounded counts or time to surrender from lost strength.

## Atlas artwork and navigation
- Use original illustrated overview cards with a separate live 3D option. An illustration conveys the type of place or formation and is not a geographic reconstruction.
- Keep the starting world paused while browsing nations. Preview a capital before committing to a player seat. Make observing an explicit choice.
- Each map button explains its color scale or scope. Each province report uses the selected mode, including resource and bloc filters.

## 2026-12-17 · Alpha 2 terrain
Bake visual relief from existing cartography so the renderer can shade ridges and shores without changing province geometry, simulation or saves.

## 2026-12-17 · Alpha 3 army models
Share six 3D stages instead of allocating a viewport per army. Keep visibility, movement, stack layout and input on the map layer so hidden opponents do not acquire independent scene nodes.

## 2026-12-17 · Alpha 4 fleets and wings
Use distinct sea and air identifiers so transport ships and transport aircraft cannot share a mesh. Preserve flight trails, mission effects and sea wakes in the map layer.

## 2026-12-17 · Alpha 5 coastlines and spacing
Sea zone triangles leave visible gaps next to the detailed coastline. Render the ocean underneath the land continuously and separate airfields from the capital and its garrison.

## 2026-12-17 · Alpha 6 opening map
Separate preview from commitment so players can compare states without moving the camera or issuing commands. Keep search for small islands. Briefings describe historical context at the January 1999 start, without prescribing scripted outcomes. Background reference [1999 World Factbook](https://www.gutenberg.org/ebooks/27676).

2026-12-17 · Keep the input harness opt-in and Debug-only. A Chrome block on Alpha 6 has no confirmed cause. Scan the complete export with recent signatures and fail closed before distribution.

## 2026-12-17 · Alpha 6.2

Every existing foreign country is a potential formal war target. Keep geographic restrictions for border clashes. Reuse agency orders for temporary claims and require confirmation for declarations from either panel.

## 2026-12-18 · Alpha 6.4

- Present one consolidated briefing per month. A decision takes priority, with a two-month deadline and a visible fallback. Local pause stops on the issuing tick. Multiplayer players can require a response before voting Ready.
- Use one national choice every four months by default, with conditions, cooldowns and earlier follow-ups. AI evaluates the same costs. The campaign log retains the most recent 48 entries for each country. The alert list is session-only.
- Compare land battle strength using neutral rolls in forecasts and the live roll in battle. The morale display uses the same strength-weighted threshold as retreat. Show the strongest deployed frontline unit first.
- Foreign bids need a domestic or friendly eligible firm. Host consent, domestic supply, the route and the actual concession constrain each return.
- Keep one shared offscreen render for each map class. Reserve space for ground formations before placing parked aircraft.

## 2026-12-18 · Alpha 6.5

- Give each supply risk a cause, a seeded chance and a cooldown. Keep home supply, suspended exports and route closure independent. AI governments preview routes before closing a passage. Each player can still accept the cost of isolation.
- Count reserve releases toward domestic consumption. Pay for restocking from real deliveries with consumer demand served first.
- Keep national orders in the simulation and present them in World. Armies use one shared objective queue per country and leave it on manual orders. Players can pause at contact.
- A named host checkpoint stores the campaign and seat assignments. Restarting issues new codes and clears ready votes.
- Leave room in AI influence budgets for diplomacy. A peacetime state facing a stronger rival can approach a trusted nearby economic or treaty partner with full alliance checks. Keep existing alliance limits and prioritize a shared threat.

## 2026-12-19 · Alpha 6.6 simulation

- Industry multiplies existing manufacturing output instead of replacing the sector model. It is calibrated so 1999 is unchanged. Goods capacity responds only to capacity built on purpose (`Directed`) beyond normal headroom, so a shrinking economy does not inflate trade.
- Logistics replaces the Alpha 6.5 equipment burn when present (`Governance.Equipment` and `Operations` step aside) but keeps writing `Ministry.Stores`, so the F2 command post still works.
- Finance takes over Statecraft's inflation, currency and rate shift. The cabinet's tighten, neutral and loosen stance becomes a bias on the central bank rule, so existing policies and AI still work. Money is in constant 1999 dollars: new bonds pay real rates, and only surprise inflation (actual minus expected) erodes local-currency debt.
- The tax mix redistributes the existing tax slider and does not add a second rate. Effects are measured against the 1999 mix.
- The stabilization facility is a fictional institution funded by quotas from creditworthy members. It is a senior creditor and takes no default haircut.
- Treasury changes are posted to a ledger, not inferred, and any residual is surfaced. The 47 existing write sites were converted.

## 2026-12-18 • Alpha 6.6

- Reuse the cabinet window, national colours and host order path. Project locations are not simulated. Anchor summaries at the capital only on the relevant economic and supply maps.
- Chart the last 36 monthly observations client-side. Never invent earlier samples. The annual outlook holds the last operating balance constant and reports principal separately.
- Calculate the tax-mix multiplier against the original statutory shares on today's bases. This removes a second penalty from shrinking taxable sectors without removing collection, inflation or arrears effects.
- Adjust potential output monthly by 5.5% toward current output. Require falling output and a non-improving material negative gap to classify a recession. Retain the existing observer alert thresholds.
- Align the year-one maturity bucket with the inclusive 12-month debt total. Reject non-finite loan amounts before AI evaluation.

## 2026-12-18 • Continuous campaign longitude

Repeat the world canvas horizontally. Wrap the camera and pointer into the existing map coordinate range, keep zoom anchoring in continuous space and cull against the nearest visible copy. Retain a single game state and leave military movement rules, save format and latitude unchanged.

## 2026-12-20 · Alpha 6.7 presentation

- Preserve the 2D province projection and wrap longitude at lookup time. A height-shaded material keeps map hits stable. Ocean depth is visual only.
- Use the existing formation lead and intelligence filter. A single model and its tactical counter describe the same entity. City silhouettes and traffic never assign national production to a province.
- Route Find results to existing order handlers. Fiscal policy and Treasury keep distinct responsibilities. No editor was deleted.
- Keep 36 observed months next to manual saves, verified against the exact save bytes and seat. Isolate local and hosted chart histories. The core save, network messages, RNG and AI remain unchanged.

## 2026-12-20 · Alpha 6.7.1 visual preview

Anchor France in blue, Italy in green and Portugal in blue by owner request. Use distinct national associations across the starting map and a two-tone international boundary that survives similar neighboring colors. Keep the palette client-side. Distinguish military roles by profile and running gear while retaining a single representative piece and the existing strength counter. See [visual review](ART_REVIEW_6_7_1.md).

## 2026-12-20 · 6.7.2 city and military studies

Keep regional street plans illustrative, with local density, light and damage supplied by the snapshot. Preserve the artwork toggle, compact counter and one model per formation. Open enlarged studies as a static selection with independent camera controls. [Evidence](ART_REVIEW_6_7_2.md).

## 2026-12-20 · 6.7.3 presentation preview

Use one shared mipmapped height tile and separate surface responses to keep the package portable. Drive deformation from the existing activity state. Use a new moving stance for special forces instead of marching on one knee. Keep the expanded scene a snapshot so it cannot follow an army into fog of war. Reuse each map pose across matching units. This limits CPU cost and means the joints of same-class pieces can move together. Review the costs in [materials and motion](ART_REVIEW_6_7_3.md) before increasing update frequency again.

## 2026-12-20 · Shared map poses and local surface conditions

Retain one shared map image per visible class and activity. The map tint and the inspector use existing seasonal data. Show detailed snow and wet surfaces in the inspector to avoid duplicating every map pose for three weather conditions. Keep subpixel scratches and material relief in close views. Use a fixed camera for motion regressions so a drifting camera cannot hide a stationary model.

## 2026-12-20 · Camera movement

Preserve each wheel notch's final scale and allow fractional wheel input. Apply easing to the campaign and country picker. Keep mouse dragging direct for precise selection. Store rates in the client project so changing presentation does not change the multiplayer content hash. Reuse geographic meshes and skip distant features while retaining geometry at full resolution.

## Alpha 6.8 simulation track (Claude)
- Logistics sustainability counts monthly purchasing capacity, not last month's depot top-up; the logistics AI waits `aiPeaceGraceMonths` (4) before suing for peace on supply grounds; full mobilization needs warscore below −`aiMobilizeWarscore` (10). Fixes wars ending on the day of declaration (see docs/CLAUDE_6_8_PROGRESS.md).
- A blockade cuts trade volume on each route; only closed routes drop out of the gravity weights (previously a nation's own blockade cancelled out in the weighting).
- Wartime supply use follows activity (`warReserveUse` 0.3 for forces in reserve); mobilization raises the consumables share of the military budget (`procurementSurge`); supply ends a war only past `aiSupplyPeaceExhaustion` (6). World tension counts pre-1999 years at the target war rate; `war_chance` 0.4 → 0.12.
- Control time scales with ln(infrastructure) (`control_infra` 0.25) rather than linearly. A winning AI presses for its war goal before settling, for up to `peace_press_months` (12), until warscore `peace_press_warscore` (50) or its exhaustion reaches `peace_press_exhaustion` (6).
- A recession needs `recessionMonths` (2) consecutive months below trend and falling (`NationFinance.Slump`); one-month input-shortage dips no longer count.
- The economy AI trims social spending to `ai_economy.social_austerity` (0.85) when taxes are capped and development is at its floor, and unrest no longer cuts taxes while the budget needs repair (structural deficits were driving repeated sovereign defaults). A collapse, defeat, revolution or imposed regime change starts the coup cooldown, so a new regime gets time to consolidate.
- War decisions weigh navies (in full across the sea, a quarter along a land border) and air forces, a defender's protectors bring their own allies (`war_second_ally_weight`), and an ally's or guarantor's unstoppable arsenal cuts the chance of war, border conflict and escalation (`deterrence.umbrella_factor` 0.05). Border-conflict escalation uses the same coalition comparison.
- The diplomacy index reuses each part (blocs, treaties, modifiers, history, agreements) that compares equal to the previous build, and trade routes are keyed by origin ports, closed chokepoints and climate stage rather than every province owner: exact comparisons instead of per-call-site invalidation, so a missed revision bump cannot serve stale data. The speed-5 test warms up for two game months off the clock and measures a 3 s steady-state window.
- The council condemns fresh aggression (annexation or an attack without a cause, `ai_diplomacy.propose_aggression_days`; voters weigh `vote_aggression`). A passed condemnation makes only the target resent its sponsor, with no opinion penalties between the target and each yes voter; condemning a conqueror costs it no legitimacy (coups and backslides still do). An AI permanent member vetoes only when involved (ally, bloc partner, guarantor, co-belligerent or target); the player's veto is unconditional.
- 1999 military spending comes from `military.json` `startSpending` (approximate SIPRI shares for 72 nations; China includes off-budget spending; Russia raised for Soviet-era stocks), and the AI keeps to it with a seeded spread. Ships and aircraft use `equipment_cost_index_exponent` (0.3) instead of the wage-driven 0.8, since they are bought near world prices.

## 2026-12-20 · Alpha 6.8 integration

Single-player saves now use format 13 because each nation's finance state tracks consecutive months of declining output. For a format 12 save, check the original data first and initialize the missing counter at zero. Keep the existing content check on multiplayer hosts. A new campaign is required to generate the revised starting forces.


## Alpha 6.8.1 benchmarks

Keep benchmark mode isolated from saves and gameplay. Use monotonic frame intervals and preserve raw samples. CI smoke timings are for validation only.

## 2026-12-22 · Alpha 6.9 base

- Market bonds due in the same month merge every month at the principal-weighted rate, so total debt and yearly interest do not change. The surviving bond keeps the earliest ID. This changes which bonds a partial repayment reaches first, so campaigns differ from 6.8. Facility and bilateral loans never merge, because each has its own creditor and terms.
- Save format 14 applies the same merge to older saves on load.
- The long observer checks moved from `cabinet.yml` (two seeds, on request) to `observer.yml` (five seeds with sanity checks, on every simulation change).
- **Rivalry wars (Milestone 2, steps 1–2).** Border-conflict escalation, by AI choice or heavy losses, slows with world tension down to `ai_conflict.escalate_min_tension` (0.1); calm never speeds it up. A player's own order to escalate is not limited. When heavy losses do not escalate, a ceasefire follows.
- A war settles a military rivalry between its two leaders for `diplomacy.rival_settle_years` (20, twice the truce). The rule reads the war history, so saves need no new fields. AI nations drop the rivalry; a player keeps an existing one but cannot name the same rival again until the years pass.
- **Defaults and falls (Milestone 2, step 5).** A debt crisis suspends promised and lobbied tax cuts for AI nations (`ai_economy.crisis_promises` 0; 1 keeps them), so the AI raises taxes and, once cornered, trims social spending. The default mark lasts ten years but costs one rating notch (`finance.default_notches`), because two closed bond markets at moderate debt and caused the next default. The notch change also applies to the player.
- **Slower growth (Milestone 2, step 3).** Development drift on each track is divided by 1 + (level / `development.drift_slow_level`)^`drift_slow_exponent`. Stability, approval and factions judge growth plus the drift lost to that slowdown (`EconomyModel.JudgedGrowth`), and the accepted tax rate rises with pension costs (`EconomyModel.NormalTax`). Use these two functions instead of `Growth` and `TaxNormal` wherever opinion is involved. The new rules also apply to the player. Saves need no new fields, but older campaigns slow down once loaded.
- **Social neglect (owner approved).** Social funding below 1 − `stability.neglect_grace` (85% of the need) costs development growth, stability and approval (`EconomyModel.SocialNeglect`). The AI never plans below that line unless its budget cap forces it.
- **Automated paths (Milestone 2, step 4, owner approved).** No path means no bonus; one switch every 20 years, then five years without a bonus; two years' warning when a need is missed. The first path works at once; every later one, even after a loss, has the five-year gap. Path effects are multipliers in `AutomatedPathDef`, pushed by `TechModel` with the technology factors, not technology effects, whose late-game sums would dilute them. `NationIdeas.PathActive` is saved so that a load in mid-month matches the running game.
- AI nations choose by fit, need and the thrift, science and social leanings rolled at the start (`ideas.path_ai_*`), so no new random draws are needed. Those drawn to science hold their research budget at the path's need from the tier before.
- **Decline (Milestone 2, step 6).** One strain score with four capped pressures, not four separate penalties, so a nation tips into decline and can recover. Ageing is judged against the world average, because every nation ages and an absolute limit put a third of the world in decline by 2200. Skills wear down too, because late output depends on them most. Rules: [DECLINE.md](DECLINE.md).
- **Regime grace.** `NationPolitics.RegimeGrace` stops revolution and collapse counters for `politics.regime_grace_months` (72, later 54) after any change of government. The regimes of 1999 start without it.
- **climate.degrees_per_gt 0.00055 → 0.0006.** Slower growth cut emissions, and the model has no gases other than CO₂. The target range is unchanged.
- **Champions are reviewed.** AI governments drop a national champion with `ai_corporation.champion_drop_chance` per check, doubled for globalist and reformist leaders. Backing used to be permanent, which shielded almost every corporation from takeover by 2200.
- **Steeper war brake.** `ai_military.war_tension_power` 3 and `war_justified_min_tension` 0.15. This narrows the spread between decades instead of lowering wars everywhere, because early decades sit near the minimum. Truces last 15 years.
- **Default settlement.** A default swaps market bonds for new ones at the same average rate, spread over the ladder after the exclusion ends. Facility and bilateral loans are not swapped.
- **Ceded land carries debt** by its share of the loser's output; an annexer takes all of it. This matches secession.
- **Power links need both sides' money.** AI links are sized to the smaller grid. Neither side pays more than `ai_energy.link_treasury_share` of its savings for its half, and a player's order is refused if the partner cannot pay.
- **climate.degrees_per_gt 0.0006 → 0.00064**, `upheaval_poor` 2.7, `upheaval_rich` 0.85. Campaigns sat close to the lower limits for warming and government changes. The limits are unchanged.
- **Oil efficiency 0.8% → 0.6% a year.** Oil use flattened from about 2021, so noise put the peak before 2025 in some campaigns. It now peaks in 2028–2037 on seeds 76–85.
- **sanity.max_population_growth 5 → 6.5.** Ethiopia ends near 330–370 million, which is plausible, and sat on the old limit. Seeds 76–85 pass with either value.

## Milestone 3, step 1: ambitions (2026-12-24)
- **One goal at a time.** The pass mark asks that a player can always name the next goal, so there is one current ambition, not a list.
- **The AI plays by the same rules** and must act on its goal. Food and allies first failed for almost everyone because the AI had no way to pursue them.
- **Rewards are small (mostly 1–4%) and shrink 20% each time.** A larger bonus would compound over 200 years.
- **Deep hatred is not offered as a goal.** "Good neighbours" needs a worst opinion above −40.
- **Save format 17.** Older saves load and are offered goals the next month.
- **Alerts and list entries showed twice** for national ideas, because `IdeasSystem` was registered twice in `SnapshotBuilder`. Sources are now unique by type.

## Milestone 3, step 2: recommended starts (2026-12-24)
- **No bonuses or handicaps.** Measurements showed the three nations are already ordered easy, medium, hard, so only the picker changed.
- **Steps, not only story.** Each start names three first orders, because Ethiopia is lost if the peace offer is ignored.

## Milestone 3, step 3: ministers (2026-12-24)
- **Ministers reuse the AI routines** through `Departments.Runs`. "Balanced" is exactly what an AI nation does.
- **Three orders only.** More would bring back the detail the feature is meant to remove.
- **No scrapping.** An AI nation scraps ships over budget; a player's minister does not, because that cannot be undone.
- **Save format 18.** Older saves load with no department handed over.

## Milestone 3, step 4: guided first year (2026-12-24)
- **Not every nation gets a border conflict.** The plan asks for one, but the United States' only hostile neighbour has nuclear weapons, and island states have none. They get sanctions or an envoy instead.
- **The simulation picks and checks the tasks,** so they survive saving and need no game logic in the client.
- **Fixed order: treaty, shortage, strength.** That is the order in which they can be done. A war that takes months to end does not hold up the rest.
- **No AI use.** It teaches the interface. AI nations already trade, sign and fight.
- **Save format 19.** Older saves load with no guide running.

## Milestone 3, step 5: stand-in players (2026-12-24)
- **Outcome is power, income and approval.** Standing abroad was tried as a fourth measure and dropped, because its benefits already show in the other three. With it, the trader wins from every start. This choice decides the result, so it should be reviewed.
- **Unspent influence is not power** here, or players would be punished for using it. The game's own ranking still counts it.
- **Scripts were corrected before judging.** The first conqueror left provinces before they fell and fought with an empty treasury. The first builder spent too little to measure.
- **No balance changes yet.** Weak conquest and an easy United States are recorded, not tuned.

## Milestone 3, step 6: alerts (2026-12-24)
- **Cost in points plus measured GDP loss.** Most alerts have no exact cost, so `alerts.json` gives a judged one.
- **Standing invitations compete on cost.** Faction demands and concession bids first counted as waiting for an answer and pushed a coup warning out of the top bar.

## Milestone 4: wars worth fighting (2026-12-24)
- **A war leaves a mood.** Winning adds 12 approval and losing costs 8, fading over about two years. Without it a passive United States beat every active player.
- **Unanswered decisions cost approval** for human players, up to 20 points. Doing nothing should not be the best strategy.
- **Puppets, concessions and forced trade can be repudiated,** at a price, so a peace is never the end of the story.
- **Save format 20.**

## Milestone 5: two centuries that change (2026-12-24)
- **One rule per age, no new system behind it.** Each rule is a choice with a price and feeds existing numbers (output, approval, legitimacy, causes of war).
- **Flooding starts at 2 °C instead of 3 °C.** Under the old rule the sea took nothing before 2150 in a normal campaign, so the map never changed.
- **Climate restoration gives land back slowly,** one province a year. At three a year every drowned coast was back by 2200, and the loss no longer mattered.
- **Bought land is recognised by everyone.** It was agreed, so it carries no aggression.
- **The project leader is whoever paid most,** not whoever started it. That makes the end of a project a contest.
- **Cards wait 17 years before they return.** This guarantees at most three in 50 years.
- **Save format 21.**

## Milestone 6: a build other people can play (2026-12-24)
- **Long text wraps instead of being cut.** Lists show six entries and a "Show all" line.
- **Old saves are tested with real files,** written by rebuilding each old version, not with saves made to look old.
- **Old samples share one file.** Separate files would add 14 MB to the repository, one file adds 4 MB.
- **No minimum PC yet.** This machine draws graphics on the processor, so its frame rates mean nothing for a player. F11 now ends with a sentence testers can report.

## Alpha 6.9 additions: playable speeds and struggling factories (2026-12-25)
- **Speeds are 1, 2, 4, 8 and 16 days a second** (were 1, 3, 8, 20 and 120). The owner found the fast ones unplayable. A year at full speed takes about 23 seconds. Headless runs are not affected.
- **Factories close when they cannot pay their way** ([FACTORIES.md](FACTORIES.md)). The world had 80% more industry than it needed after 2120, because investors ignored plants the state had built.
- **Closures stop at 60% of home needs,** so a bad decade cannot erase an industry for good.
- **Distress reacts to thin margins, dear credit, recovery and shortages,** not only deep slumps. The first version closed almost nothing in 50 years.
- **Save format 22.**

## Alpha 6.9 additions: leaders and national focuses (2026-12-25)
- **Leaders get a temperament and a dream,** on top of the old traits. Traits say what a leader does to the country. Temperament says how they act.
- **Conquest focuses give claims on real provinces.** Most wars had no land goal, which is why few borders moved.
- **Claims are kept apart from core provinces.** A core lasts for ever and feeds separatism, a claim lapses.
- **Focuses cost time, not money.** What a nation gives up is the other focuses it could have done.
- **The AI treats a focus claim as a thinner cause than lost homeland.** Otherwise claims caused up to 69% of late wars and crowded out old rivalries.
- **The brake on wars reaches further:** AI war chance now keeps falling past 20 wars in a decade (`war_tension_min` 0.05, `war_justified_min_tension` 0.06). The limit of 25 stays. Two of 60 decades still pass it.
- **Save format 23.**

## Alpha 6.9 additions: a price for doing nothing (2026-12-25)
- **Every nation needs drive** ([DRIVE.md](DRIVE.md)). The owner asked for passive play to be punished, but not a refusal to expand, so building at home counts as much as war.
- **Only spending above the starting budget counts,** or an untouched budget would look like effort.
- **Drive reuses growth, stability and strain** instead of a separate penalty, so decline and its warnings work as before.
- **Save format 23,** shared with leaders and focuses.

## Alpha 6.10: conquest that lasts (2026-12-29)
- **AI attackers fight for most of their goal.** Settling after one province of five made wars last five months and move little land.
- **Lost land stops being claimed after generations.** Conquests were always disputed and usually taken back, so more land changed hands in peace deals without the map changing.
- **Land with a claim costs half the war score and half the resentment.** Conquest should reward preparing a claim, not theft.
- **Tried and dropped:** leaders who dream of empire fighting on past their goal. Land rose from 9.3% to 10.1%, but wars, government changes and new nations passed their limits.
- **The brake on wars also looks at the last four years,** so a sudden run of wars cools down at once.
- **Save format stays 23.** Nothing new is stored.
