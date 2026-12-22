# Project Meridian — Game Design Document

Version 1.0 · Owner: Dante Burns · Status: approved for build

---

## 1. Vision

A modern-day grand strategy game: **EU4's readable, fun conquest** combined with **HOI4's resources, industry and air war**, set from 1999 to 2200 in a world of corporations, sanctions, nuclear deterrence and climate change.

### Design pillars
1. **Fun over simulation.** If a system is realistic but tedious, simplify it. EU4-level readability is the bar.
2. **Power is the goal.** Every nation, including the AI, tries to become as powerful as possible through both opportunistic expansion and domestic growth.
3. **Modern brakes on conquest.** Expansion is possible, but legitimacy, sanctions, coalitions, insurgency and nuclear deterrence make it costly and strategic.
4. **A living world.** Corporations, elections, crises and other nations' ambitions keep the world moving even when the player sits still.
5. **Long arc.** The world of 2200 should look very different from 1999: new powers, a new resource map and new technology.

### Scope
- Single-player only. Sandbox mode (no win condition; a Power Ranking shows standing).
- Full-scale game. Tutorial is deferred.

---

## 2. Setting & naming

- **Start date:** 1 January 1999. **End date:** 1 January 2200.
- **Map:** real-world geography with **1999 borders** (e.g., one Yugoslav successor state as "Serbia and Montenegro," no South Sudan, East Timor under transitional administration, Hong Kong already transferred, Macau not yet). After the start, history is alternate and driven by simulation.
- **Countries:** countries use their **real 1999 names and adjectives** (owner decision 2026-12-12) and recognizable starting flags. They are stored in `content/countries.json`, whose internal `realRef` field is used only for data import and never displayed. Nations born after 1999 get generated names, which must not equal or resemble a real country's name, and fictional flags unless they are one of the named formations.
- **Leaders and people:** all procedurally generated. No real persons.
- **Corporations:** all fictional names. No real company names or logos.
- **Everything else is fictional:** provinces, areas, regions, sea zones, chokepoints, blocs, organizations, leaders, parties and companies use generated names.

---

## 3. Time & pacing

- **Real-time with pause.** Speeds 1–5 plus pause (spacebar).
- **Simulation tick = 1 day.** Combat, air missions and naval engagements resolve in **hourly sub-steps** (24 per day) while active. Daily ticks are final (owner decision).
- **Monthly pulse** (1st of each month): economy, budget, population growth, research progress, opinion drift and corporate decisions.
- **Yearly pulse** (1 January): demographic update, climate stage check and Power Ranking recalculation.
- **Target campaign length:** a full 1999–2200 game should take about 40–80 hours of play at mixed speeds. Speed 5 should complete one game year in ≤ 60 seconds on mid-range hardware.

---

## 4. Map

### Provinces
- Built from **Natural Earth admin-1** boundaries (public domain). Merge tiny units and split huge ones to reach about **3,500–4,500 land provinces**.
- Each province has: name, owner, controller (occupier), cores (which countries consider it rightfully theirs), terrain, climate zone, coastal flag, elevation band, population, development (see §7) and resource deposits.
- **Terrain types:** plains, forest, jungle, hills, mountains, desert, tundra, urban, marsh. Terrain affects combat, movement, supply and development cost.
- **Urban** provinces are capitals and major cities. They have a high defense bonus, high development and lose more in war.

### Regions & areas
- Province → **Area** (5–15 provinces) → **Region** (a group of areas) → **Continent**. These are used for UI, AI planning, claims and climate effects.

### Sea zones
- Oceans are divided into **sea zones** (~300). Key **straits and chokepoints** (e.g., the real-world equivalents of Hormuz, Malacca, Suez, Panama, Bosporus, Gibraltar and the Danish straits) are flagged. Controlling one gives trade leverage and can blockade (see §11.4).

### Map modes (client)
Political, terrain, development, economy (GDP), resources, corporate influence, legitimacy, alliances and blocs, diplomatic opinion, climate risk, supply, and air superiority.

---

## 5. Nations & government

### Core nation stats
- **Power Score** (composite of GDP, military strength, tech, population, influence and nuclear status). Used for the Power Ranking, the AI's targets and great-power status.
- **Stability** (−3 to +3, EU4-like). It affects nearly every output.
- **Legitimacy** (0–100). How much the world and the population accept the government (§6, §12).
- **Treasury, debt, credit rating** (§7.6).
- **Manpower** pool.
- **Influence points**, a diplomatic currency generated monthly and spent on diplomacy, lobbying and treaties.

### Government types
Each government type changes the rules of play, not just modifiers.

| Type | Core rule | Strength | Weakness |
|---|---|---|---|
| **Democracy** | Elections every 4–5 years; a leader's agenda must be completed or support is lost; war requires public support above a threshold | Highest legitimacy, highest foreign investment, research bonus | Slow decisions, war weariness grows fast, corporations lobby more effectively |
| **Autocracy** | No elections; must keep **elites** (military, security, oligarchs) loyal or face coup risk | Fast decisions, low war weariness, strong control of media | Legitimacy capped lower, sanctions hit harder, coup risk |
| **One-party state** | Runs **Five-Year Plans** (choose 3 targets; bonuses on success, stability loss on failure) | Strong state control of the economy and of national champion corporations | Less foreign investment, slower innovation at the tech frontier |
| **Theocracy** | Clerical council approves major decisions; religious faction is dominant | Very high stability while the faction is satisfied | Penalties to tech and foreign relations with secular powers |
| **Transitional / Failed state** | Weak central control; separatism and coups are frequent | Can transition to any other type | Very low output; corporations and foreign powers can capture it |

Government changes through: revolution, coup, reform decisions, a peace deal imposing a regime change, or collapse.

### Economic model (independent of government type)
- **Free market:** +foreign investment, +growth, corporations are stronger and lobby harder.
- **Mixed:** balanced.
- **State-directed:** +control of domestic corporations and resources, −foreign investment, nationalization is cheaper.

### Leaders
- Procedurally generated with **2–3 traits** from: Hawk, Dove, Reformer, Populist, Technocrat, Kleptocrat, Isolationist, Globalist, Industrialist, Environmentalist, Spymaster, Charismatic.
- Each leader has an **Agenda**: 2–3 goals drawn from their traits (e.g., Hawk: "gain territory"; Technocrat: "reach Tech tier X"). Completing an agenda goal grants legitimacy and stability. Missing it at election or term end costs them.
- Leaders change through elections, death or age, coups and revolutions. **The same country should play differently under different leaders.**

---

## 6. Internal politics

### Factions
Each nation has 4–7 factions drawn from: Military, Business, Labor/Unions, Religious, Nationalists, Environmentalists, Regional/Ethnic, Security Services, Technologists.
- Each has **Influence** (0–100) and **Satisfaction** (0–100).
- Factions make **demands** (e.g., Military: "raise defense spending"; Labor: "stop offshoring"). Meeting demands raises satisfaction; ignoring them lowers it.
- A powerful, unhappy faction causes: protests, strikes, stability loss, election swings (democracy), coups (autocracy) or civil war (any type, at extremes).

### Public opinion
- **Approval** (0–100) of the government, driven by the economy, war, casualties, stability, media and propaganda.
- **War weariness** builds from casualties, length of war and occupation of your own land. It decays in peace.
- **Media control** (a policy slider): free press, regulated or state media. State media boosts approval but lowers legitimacy and foreign opinion.

### Elections (democracy)
- Parties are generated per country (fictional names) and aligned with factions.
- The outcome is weighted by approval, faction satisfaction and **corporate lobbying money** (§9).
- Foreign interference via espionage is possible (§13).

### Separatism
- Provinces whose population is not "core-accepted" (e.g., conquered, or with strong regional identity) build **separatism**.
- High separatism → unrest → rebellion → declared independence (a new nation spawns with a generated name).
- Rival nations can fund separatists (§14).

### Demographics
- Population per province, with growth based on development tier (high-development regions age and grow slowly; low-development regions grow fast).
- **Aging:** post-industrial countries face a shrinking workforce and rising pension costs.
- **Migration:** people move toward stable, rich countries and away from war, collapse and climate disaster. Immigration fills the labor gap but creates Nationalist faction pressure.

---

## 7. Economy

### 7.1 Province development
Three development tracks per province (EU4-style, each 1–30+):
- **Infrastructure:** supply limit, trade efficiency, movement speed.
- **Industry:** production output.
- **Human Capital:** research output, services GDP, value of the workforce.

Players invest money in each track. The cost scales with current level, terrain and the national tier. Development can be destroyed by war, disasters and climate.

### 7.2 Development tiers (national)
Computed from average development and GDP per capita:
1. **Developing:** growth comes from population and resources. Labor is cheap. The catch-up bonus is highest.
2. **Industrializing:** manufacturing booms. Offshored factories arrive (§7.5).
3. **Advanced:** services and tech. Wages are high and offshoring becomes attractive.
4. **Post-industrial:** innovation-driven. There is an aging workforce and the highest research output.
5. **Automated** (late game, needs AI-workforce tech): labor matters less. Unemployment and inequality policy become central.

### 7.3 GDP & sectors
GDP = Agriculture + Resources + Manufacturing + Services + Tech, each computed per province from development, population, resources and modifiers.

### 7.4 Resources
**Strategic resources** (HOI-style; needed for production):
- Oil, Natural Gas, Coal, Uranium
- Steel (from iron + energy), Aluminum
- Rare Earths, Lithium, Cobalt
- Semiconductors (manufactured, not mined; need Rare Earths + high Industry + tech)
- Food (from agriculture; shortages cause unrest)
- Water (scarcity driven by climate)

Military units, buildings and tech projects consume resources. **Shortages** cut production and readiness. Resources come from domestic deposits, trade or conquest.

**Resource value shifts over time:** oil demand peaks and then declines as the energy transition happens. Rare earths, lithium and semiconductors rise. Prices are global and set by supply and demand plus corporate manipulation (§9).

### 7.5 Trade, supply chains & offshoring
- **Trade agreements** between nations move resources and goods. Trade flows through sea zones and land routes, so blockades and chokepoints matter.
- **Interdependence:** heavy trade dependence on a partner makes war with that partner very expensive (economic shock). This acts as a natural brake on war.
- **Offshoring:** Advanced and Post-industrial nations can offshore manufacturing to Developing or Industrializing nations.
  - Offshorer: +profit, +cheap goods, −domestic manufacturing jobs, Labor faction anger.
  - Host: +jobs, +Industry development, +foreign investment, but dependency on the offshorer's corporations.
  - **Strategic dependency:** relying on a rival for semiconductors or medicine is flagged as a vulnerability. The AI should avoid it.
  - **Reshoring:** costly decisions bring manufacturing home.
- **Automation (late game):** AI-workforce tech lets nations reshore cheaply. Hosts lose their path up (growth penalty), and offshorers face unemployment that requires policy responses (retraining, universal income or tolerating unrest).

### 7.6 Budget & finance
- **Income:** taxes (slider), tariffs, resource sales and state corporation profits.
- **Spending:** military upkeep, development, research, social programs, debt interest and nuclear upkeep.
- **Debt:** borrow against your credit rating. High debt → higher interest → possible default (severe stability and legitimacy hit).
- **Reserve currency:** the nation with the largest finance sector and stability holds it. This gives cheap borrowing and makes its sanctions hit harder.
- **Global banking network:** nations can be cut off (a severe sanction).
- **Financial crashes:** random global or regional events, more likely with high global debt.

---

## 8. Technology

### Branches
1. **Energy:** fossil efficiency → renewables → advanced nuclear → fusion
2. **Military:** units, drones, missile defense, cyber, space-based systems
3. **Digital:** computing, internet, AI, automation, quantum
4. **Biotech:** medicine, pandemic response, agriculture, life extension
5. **Industry:** manufacturing, materials, robotics, construction
6. **Space:** satellites, launch, orbital industry, asteroid mining (late)

### Research
- Research points come from Human Capital, research spending, universities (a building) and corporate R&D in your country.
- Each tech has a **year anchor**. Researching ahead of it costs more, and behind it costs less (**catch-up bonus**: cheaper to adopt tech other nations already have, scaled by how many have it).
- Other ways to get tech: **license** from corporations (money), **gift** from allies, **steal** through espionage.
- **Eras:** 1999–2030 (Information Age), 2030–2070 (AI Age), 2070–2120 (Automation & Fusion Age), 2120–2200 (Orbital Age; speculative). Late eras should feel transformative, not like more of the same.

### World projects
Mega-projects any nation can start and others can join (sharing the cost and benefit): fusion power, climate geoengineering, space elevator and global vaccine platform.

---

## 9. Corporations

### Structure
- **Sectors:** Energy (Oil & Gas), Green Energy, Tech, Pharma, Defense, Finance, Agriculture.
- **2–3 corporations per sector** (about 15–20 total at start), each with a fictional name, a home country and a personality.
- Corporations can be founded mid-game (a national champion grows big, or a new sector emerges) and can **merge**, be **acquired** or go **bankrupt**.

### Corporate stats
Wealth, **market share per country**, **influence per country**, an **agenda** (sector-driven) and a relationship with each government.

### Sector agendas (examples)
- **Oil & Gas:** keep oil demand high, oppose climate policy, win oil concessions.
- **Green Energy:** push climate policy, win lithium and rare earth concessions.
- **Tech:** open trade, rare earths, semiconductors, light regulation.
- **Pharma:** patent protection, profits from health crises.
- **Defense:** high military spending, tension and wars.
- **Finance:** stability, open capital flows, debt markets.
- **Agriculture:** subsidies, land, water.

### Corporate actions (AI-driven, monthly)
- **Bid on concessions:** governments award resource sites (oil fields, mines, fabs) by contract.
- **Lobby:** spend wealth to shift laws, sanctions, tax rates and war decisions in a country.
- **Fund candidates** in democracies, which swings elections.
- **Media campaigns** to shift public opinion.
- **Market manipulation:** raise or cut output, withhold tech or drugs, or flood a market to hurt a rival nation or company.
- **Hire PMCs** (private military contractors) to protect assets in unstable regions. They can covertly back insurgents.
- **Form cartels** with sector rivals to fix prices (temporary; members may defect).
- **Relocate HQ** to a friendlier country (as a threat or for real).
- **Back rival governments:** competing companies fund competing candidates, factions or even insurgencies in the same country.

### Player actions toward corporations
- **Court:** tax breaks and contracts → investment, tech licensing and lobbying on your behalf abroad.
- **Regulate:** −corporate influence, +stability, +legitimacy, and the corporation's relationship falls.
- **Nationalize:** seize their local assets. A big one-time gain, but −foreign investment, and the corporation may lobby for sanctions against you.
- **Award contracts** to pick favorites.
- **National champion:** heavily support a domestic corporation so it projects your influence abroad.
- **Espionage** against foreign corporations (§13).

### Late-game threat: corporate capture
A corporation with overwhelming influence in a weak or failed state can **capture** it, so the country effectively becomes a company town that follows the corporation's agenda. Players should see this coming and be able to counter it.

- *Built so far (corporations):* Contractor armies (hired, or guarding concessions) and rare corporate client states: see `WARFARE.md`. 20 fictional corporations in seven sectors, each with a home, a personality (aggressive, political, cautious) and wealth. Market share per nation moves toward competitiveness against rivals and local firms; influence follows share and size. Influence becomes lobbying (it shifts the AI's priorities toward the sector's agenda), campaign money for the faction that shares the agenda, and media swings in approval. Also built: concessions on deposits awarded to the best bid; market manipulation (withholding supplies); PMCs guarding concessions; covert insurgent funding after a nationalization; cartels with defections; HQ relocation; mergers; crises, collapses and bankruptcy; new corporations; and state capture of weak states, each held state making the next harder. The player and the AI can court, regulate, nationalize, award contracts and back a national champion. Backing rival candidates and espionage against corporations wait for Phase 13. See `DECISIONS.md`, Phase 12.

---

## 10. Diplomacy & world order

- **Opinion** (−200 to +200) between nations, driven by shared blocs, trade, rivalry, history, government similarity and actions.
- **Relations actions:** improve relations, insult, guarantee independence, military access, trade agreement, research agreement, arms deals, non-aggression pact, alliance and vassal/puppet (via peace deals or subjugation).
- **Blocs:** multinational organizations, generated at start from 1999 equivalents with fictional names:
  - **Military alliance blocs** (a mutual defense clause triggers joining the war).
  - **Economic unions** (shared market, trade bonuses and possibly a common currency).
  - **Regional organizations.**
  Blocs have members, rules and votes, and nations can join, leave or be expelled.
- **International Council** (UN-equivalent): member nations vote on sanctions, condemnations, peacekeeping missions and recognition. **Permanent seats with veto** go to the five great powers at start, and the seats can be reformed by vote later.
- **Rivals:** each nation picks up to 3 rivals, one military, one economic and one technology, each with its own effects. There are bonuses for acting against rivals.

---

## 11. Military

Design rule: **EU4-simple on the ground and at sea, HOI-flavored in the air.** Players should be able to read any battle at a glance.

### 11.1 Land: armies
- Armies are **stacks** of units that move province to province (EU4-style).
- **Unit types:** Infantry, Mechanized, Armor, Artillery, Special Forces and Air Defense. Each has attack, defense, morale, speed, upkeep and a resource cost. Tech upgrades them through generations.
- **Combat:** EU4-style, with dice rolls plus modifiers for terrain, tech, general skill, supply, air superiority (§11.3) and drones (§11.4). Units take strength and morale damage, and a battle ends when one side breaks or retreats. Combat resolves in hourly sub-steps while active.
- **Generals:** generated with skill ratings and traits.
- **Supply:** each province has a supply limit (from infrastructure). Exceeding it causes attrition, and so do enemy territory and harsh terrain/climate.
- **Occupation:** instead of sieges, an army in an enemy province builds **control** over days. Urban and fortified provinces take longer. Occupied provinces generate **resistance** (insurgency) based on legitimacy, culture and repression.

### 11.2 Navy
- EU4-style **fleets** of ship types: Carriers, Destroyers, Submarines, Amphibious/Transport and Patrol. Each has strength, speed, upkeep and a resource cost.
- Fleets move between sea zones, fight battles, **blockade** ports and chokepoints (cutting trade and income), **transport** armies, and support landings.
- **Carriers** project air power into sea zones and coastal regions.
- *Built so far (navy):* the five ship types with tech generations; fleets that move between sea zones, fight daily battles and retreat; blockades of coasts (output, trade, warscore, war exhaustion) and of chokepoints (closing trade routes to enemies); abstract transport capacity for sea crossings and amphibious landings, with interception; carrier air support for coastal land battles. The AI guards its trade chokepoints, blockades enemies and lands overseas. Ports, naval bases, mines and bombardment are left for later. See `DECISIONS.md`, Phase 9.

### 11.3 Air force (HOI-style)
- Air units (Fighters, Bombers, Close Air Support, Transport, Strategic Bombers/Missiles) are based at airbases in provinces and assigned to **air regions** (areas or regions).
- Missions: **Air Superiority**, Close Air Support, Strategic Bombing (damages Industry and Infrastructure), Interdiction and Air Defense.
- **Air superiority** per region (0–100%) comes from the balance of fighter strength, air defense and drones. It gives combat bonuses to the side controlling the skies, and enemy CAS and bombing become ineffective.
- Air combat resolves in hourly sub-steps.
- *Built so far (air):* fighters, close air support, bombers, transports and drones in wings based at controlled provinces, flying missions over the 64 map regions within range. Daily air battles (not hourly) set superiority, which, with CAS and anti-air from land units, shapes land battles. Interdiction slows enemy armies, air transports raise supply limits, and monthly strategic bombing cuts output and supply and adds war exhaustion. The AI contests the skies over its fronts and bombs enemy capitals once it holds the air. Airbase capacity, missiles and reconnaissance are left for later. See `DECISIONS.md`, Phase 10.

### 11.4 Drones
- **Attachment mode:** drones attach to an army stack and move with it. They give reconnaissance (reveal enemy stacks), +attack (strike) and a partial counter to enemy air superiority.
- **Air superiority mode:** drones can be assigned to an air region to contest superiority (cheaper and weaker than fighters).
- **Vulnerability:** drones alone in a province, or a drone stack attacked without escort, take massive losses. They need an army or air cover.
- Drone tech scales hard over the eras and should become a dominant late-game force.
- *Built so far (drones):* attachment to an army (strike power in its battles, floored at half effect without superiority), superiority, CAS and interdiction missions. Unescorted drones take triple losses, and drones left behind by a lost army are hunted down. Four tech generations push drones from 1× to 7× quality. The AI attaches one drone wing to each of its largest front armies. See `DECISIONS.md`, Phase 10.

### 11.5 War, warscore & peace
- **Casus belli** are required for war. Sources: claims, cores, rival status, Council authorization, defending allies, a fabricated claim (via espionage, risky), regime change (needs high-level CB), and humanitarian intervention.
- Declaring war without a CB is possible but carries a huge legitimacy and opinion penalty.
- **Warscore** (EU4-style) from occupation, battles won, blockades and the war goal.
- **Peace deals:** spend warscore on provinces, reparations, regime change, puppeting, forced bloc exit, resource concessions (to your corporations), disarmament or breaking a nuclear program.
- **Aggressive Expansion** from conquest lowers opinion of you worldwide and feeds legitimacy loss (§12).
- **Capitals cannot be ceded**, so a nation is never annexed in one war: borders move province by province.
- *Built so far (land war):* casus belli from claims, military rivals and Council sanctions (or none, at a cost); peace terms for provinces, reparations, disarmament, leaving alliances, regime change and humiliation. Fabricated claims, humanitarian intervention, puppets, resource concessions, nuclear terms and blockades come with the systems they depend on (espionage, corporations, navy). See `DECISIONS.md`, Phase 8.
- *Built so far (conflicts below war):* undeclared border conflicts over a few contested provinces, with no allies called, no warscore and no land taken. They end in a ceasefire or escalate into a formal war (by choice, or forced by heavy losses when a side has a justified cause). Declaring on a nation already at war joins that war, and wars whose factions overlap merge. See `DECISIONS.md`, Phase 10b and "Justified and merging wars".

---

## 12. Legitimacy, sanctions & coalitions (the modern brakes)

- **Recognition:** annexed provinces must be **recognized** by the world. Unrecognized provinces have reduced output, more resistance, and count as a sanction trigger. Recognition rises over time, faster if the Council recognizes the annexation or with high opinion.
- **Sanctions:** nations (and the Council) can sanction you: trade embargo, asset freeze or banking cutoff. The severity scales with the sanctioning nation's economic weight. Being sanctioned by the reserve currency holder hurts most.
- **Coalitions:** high Aggressive Expansion causes nations to form defensive coalitions against you (EU4-style).
- **Insurgency:** occupied and recently annexed provinces with low legitimacy spawn insurgent units and drain manpower.
- *Built so far (modern brakes):* per-province recognition of annexations (reduced output until world opinion accepts them); nation sanctions (trade embargo, asset freeze, banking cutoff) weighted by economic share, the reserve currency holder (the largest economy) counting double; regional defensive coalitions whose members join any war the aggressor starts; abstract insurgency in unrecognized and occupied provinces under low legitimacy, draining manpower and output. The AI sanctions aggressors, joins coalitions and weighs sanction risk before war. Council recognition votes and insurgent units are left for later. See `DECISIONS.md`, Phase 11.

---

## 13. Espionage

- Each nation has an **Intelligence Agency** with a budget and **networks** in target countries. A network takes time to build and is needed for operations there.
- **Counter-intelligence** is a cheap, ongoing investment that lowers the success of enemy operations and raises their detection chance.
- **Operations:** steal tech, sabotage industry, sabotage nuclear command and control (§15), election interference, fund separatists or insurgents, fabricate a claim, assassinate or discredit a leader (generates massive incident risk), steal corporate secrets, propaganda campaigns and coup support.
- Every operation has a **success chance** and a **detection chance**. Detection causes a diplomatic incident: opinion loss, possible sanctions, and a casus belli for the target.

---

## 14. Proxy wars & non-state actors

- **Proxy support:** fund, arm or send "volunteers" to a side in another nation's war or civil war, without being at war yourself. This is the main way nuclear powers fight each other.
- **Non-state actors** spawn from unrest, failed states and conquered regions: insurgent groups, separatist militias, terror networks and cartels. They have units, funding and goals, and they can be fought, funded or negotiated with.
- **PMCs:** hired by corporations or governments to fight without official involvement.

---

## 15. Nuclear deterrence

**v1 rule: nuclear weapons are never fired.** They work entirely through deterrence. (A "last resort" use option is designed below but is behind the feature flag `NUKE_LAST_RESORT_ENABLED = false`.)

### Deterrence effects
- A nuclear power's **core provinces cannot be taken in peace deals**, and you cannot regime-change it. Outer, non-core provinces can still be taken.
- **Direct war between nuclear powers is limited:** warscore from occupying the other's core provinces is capped, and their AI strongly prefers proxy war, sanctions and espionage.
- Nuclear status adds heavily to the Power Score.

### Acquiring nukes
- A long, expensive, **visible** program (several years, requires uranium and Energy/Military tech).
- Other nations see progress and can sanction, sabotage or strike the program before completion. A peace term can force the program to end.
- **Arsenal size tiers:** Minimal, Regional, Strategic. A larger arsenal penetrates missile defense.

### Deterrence gaps (temporary and repairable)
- **Missile defense:** a tech and project that cancels deterrence from arsenals at or below a given tier.
- **Sabotage of command and control** (espionage): opens a 6–12 month window with no deterrence. If detected, the saboteur faces a massive incident and gives the target a casus belli.
- **Internal collapse:** civil war, coup or stability at −3 weakens deterrence. It can also trigger "loose nukes" events.
- **Arms treaties:** trade arsenal tier for sanctions relief or economic bonuses.
- **Upkeep:** arsenals cost money. Underfunding decays deterrence over time.
Every gap closes over time or through repair, so breaking deterrence becomes a race.

### Last resort (feature-flagged, not in v1)
Unlocked only when the nation's capital or most of its core provinces are occupied. Use causes catastrophic economic and stability losses, global hostility and climate effects.

---

## 16. Global crises

### Climate change
- **Global emissions meter:** fed each month by every nation's energy mix and industry.
- **Temperature stages:** +1.0°C (start), +1.5, +2.0, +2.5, +3.0, +4.0. Each stage applies new effects:
  - **Sea-level rise:** coastal low-elevation provinces lose development and eventually flood (become uninhabitable). People become refugees.
  - **Drought and crop failure** in vulnerable climate zones → food shortages → unrest.
  - **Heat:** productivity loss in hot zones.
  - **Extreme weather events** (random, more frequent at higher stages).
  - **Northern opening:** Arctic sea routes and northern farmland gain value, so some nations benefit.
- **Adaptation** (national projects): sea walls, desalination, drought agriculture, relocating people.
- **Mitigation:** energy transition investments, carbon taxes and global **Climate Accords** (nations commit to emission targets; free-riders gain economically but lose opinion).
- **Solutions** (late, expensive research): fusion power (removes energy emissions), carbon capture (slowly lowers the meter) and **geoengineering** (cheap and fast, but a nation that does it alone may shift weather in neighboring regions, causing incidents).
- **Corporations take sides:** Oil & Gas lobbies against climate policy, and Green Energy lobbies for it.

### Other crises (same event framework)
- **Pandemics:** spread through trade and travel. Biotech tech and healthcare spending reduce impact. Pharma corporations profit.
- **Financial crashes:** global or regional.
- **Water scarcity:** worsened by climate and can cause wars.
- **Refugee waves:** from war, collapse or climate.

---

## 17. AI design

- **Goal:** every AI nation maximizes its long-term **Power Score** through both opportunistic expansion and domestic growth.
- **Architecture:** utility-based AI. Each month, each AI nation scores possible actions (develop, research, build military, ally, sanction, spy, declare war, make peace, court corporations, etc.) by expected power gain, risk and personality weights.
- **Personality** comes from government type and leader traits (e.g., a Hawk weights war higher, a Technocrat weights research higher).
- **Opportunism:** the AI watches for weakness (civil wars, collapsed deterrence, overextended rivals, sanctions) and strikes when the expected gain is greater than the risk.
- **Corporation AI:** maximize wealth and influence per sector agenda.
- **Performance:** AI decisions are staggered across days (not all nations decide on the same tick).

---

## 18. Power Ranking (sandbox scoring)

- Yearly ranking of all nations by Power Score.
- **Tiers:** Superpower (top 2–3), Great Power (top 8), Regional Power, Minor.
- Great powers get bonuses (diplomatic weight, Council influence) and are AI targets.
- An end-of-game summary shows how the world changed from 1999 to 2200.

---

## 19. UI / UX

- **Top bar:** date, speed, treasury, stability, legitimacy, manpower, influence, key resource shortages and alerts.
- **Alert system:** icons for elections, crises, coup risk, deterrence gaps, sanctions, available actions and events. Click opens the relevant panel.
- **Outliner** (right side): armies, fleets, air wings, active projects, spy operations and ongoing wars.
- **Ledger:** sortable comparison tables for nations, corporations, resources and blocs.
- **Tooltips:** every number shows its breakdown (EU4-style). This is mandatory for readability.
- **Province panel, nation panel, corporation panel, diplomacy panel, war panel, budget panel, tech panel, espionage panel, climate panel.**
- **Event popups:** narrative events with 2–3 choices.

---

## 20. Out of scope for v1
- Multiplayer
- Tutorial (planned later)
- Nuclear weapon use (deterrence only; last resort behind a flag)
- Unique national decision trees for major powers (planned later)
- Modding tools (the data-driven design keeps the door open)
