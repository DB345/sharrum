# Supply, veterancy, war damage, refugees and contractors

## Supply lines

Every army on land traces a supply line each day (`Military/SupplyLines.cs`, run after occupation and before attrition).

- **Route:** the fewest steps back to a depot. A depot is a province held by its own owner, where the owner is the army's nation, a fellow belligerent, or a nation granting access that it is not at war with. The line may pass through provinces held by its side and through any sea zone. It may not pass through enemy-held provinces. An army standing on a depot is fully supplied.
- **Quality (0..1):** `1 − steps × military.supply_step_loss`. Each raid multiplies quality down:
  - a land step that holds or borders an enemy army: `× (1 − supply_raid_land)`
  - enemy air interdiction over a land step: `× (1 − interdiction)`
  - an armed enemy fleet in a sea zone: `× (1 − supply_raid_sea)`

  The result is clamped to `supply_floor`. If no depot can be reached within `supply_line_steps`, the army is **cut off** and its quality is 0.
- **Effects:**
  - Attrition gains `supply_cut_attrition × (1 − quality)` % a month, with a reason line on hover.
  - A side's combat power is multiplied by `1 − supply_cut_combat × (1 − average quality)`.
  - Monthly reinforcement is scaled by quality.
- **AI:** an army not in battle whose quality falls below `ai_military.supply_fallback` walks up to three provinces back toward its depot.
- **State:** `ArmyState.SupplyQuality`, `SupplyRoute` (depot first; provinces positive, sea zones negative) and `SupplyRaided` (indexes of raided steps). All are saved. Routes are memoised per owner and location each day.

## Veterancy

`UnitState.Experience` (0..1):

- Grows by `military.vet_battle_hour` for every hour of battle, on both sides, and by `vet_win` for each unit on the winning side.
- Fully funded units at peace drill `vet_drill_month` a month, up to `vet_drill_cap`.
- Reinforcements dilute it in proportion to the strength added.
- Attack and defence are multiplied by `1 + vet_combat_bonus × experience`.

Ranks (shown as gold chevrons and in the army panel) are green, trained (5%), seasoned (15%), veteran (35%) and elite (60%).

## On the map

- In model view, each of your armies abroad (and the selected army) shows its supply line:
  - dotted roads with supply trucks driving toward the front;
  - shipping lanes with freighters on sea legs.
- Raided legs flash red, with a burning wreck halfway along.
- A crate warning appears beside the unit's tag when supply falls below 50%. It is amber when short, and red and blinking when cut off.
- Chevrons sit beside the count tag (and beside the counter in counter view).
- The army panel shows supply quality, steps, raids and the veterancy rank.
- `--unit-gallery --gallery-page supply` previews the art.

[Supply lines and ranks](screenshots/supply-lines.jpg)

## War damage, refugees and rebuilding

`Military/WarDamage.cs`. It runs monthly after the air war, and hourly for battles.

- **War damage** (`ProvinceState.WarDamage`, up to `military.damage_max`):
  - Each hour of battle adds `damage_battle_hour`.
  - Each month of hostile occupation adds `damage_occupied`.
  - A province's output is multiplied by `1 − damage`, on top of bomb damage.
- **Rebuilding:** a province held by its owner, with no battle that month, rebuilds `rebuild_rate` a month.
  - With **reconstruction** on (Army panel checkbox; `ReconstructionCommand`), it rebuilds `rebuild_boost` times faster.
  - Reconstruction costs `rebuild_cost` × the damaged output a year, paid monthly. If unpaid, there is no boost.
  - The AI pays once `ai_rebuild_damage` of its output lies in ruins and it holds six months of the cost.
- **Refugees:** each month a share of a province's people flees, capped at `refugee_max`:
  - `refugee_occupied` if hostile-occupied
  - `refugee_battle` if fought over
  - `refugee_bombed` × bomb damage
  - `refugee_damage` × war damage
- **Where refugees go:** the nearest safe province within `refugee_search` steps, walking only through land their side holds.
  - A safe province is held by its owner, undamaged and with no armies.
  - A province at home wins ties. Abroad means a nation at war with neither the owner nor the occupier.
  - People move with their age mix, so the total is conserved. Flows are saved as `MilitaryWorld.Refugees` (from, to, people).
- **Immigration policy** (Politics panel; `ImmigrationPolicy` 0 open, 1 restricted, 2 closed) decides who gets in:
  - A host admits refugees up to `refugee_host_limit[policy]` of its population: open 5%, restricted 1.5%, closed none.
  - Open nations take people from `refugee_open_reach` steps further away. Refugees walk through admitting countries, never through shut ones.
  - **Turned back:** if no home province and no host will have them, they stay put. The source gains "Turned our refugees away" (`refugee_reject_opinion`, scaled by numbers, decaying) towards the nearest refusing neighbour. Refusals are saved as `MilitaryWorld.Refused`.
  - **Sheltered:** the source gains "Sheltered our refugees" (`refugee_shelter_opinion`) towards the host.
  - **Cost:** hosts pay `refugee_cost` per million people sheltered a month (`NationMilitary.RefugeeCost`).
  - **Settling:** `refugee_settle` of each foreign flow settles for good each month (doubled under open borders), raising the host's immigrant share.
  - **Politics:** nationalists dislike sheltering ("Refugees sheltered" line). That feeds the AI's existing immigration choice, so AI hosts close up as the burden grows.
- **Return:** once home is held by its owner, quiet, and below `refugee_return_damage` war and bomb damage, `refugee_return` of each flow walks back each month.
- **Effects:** displaced people work and pay where they shelter, so the source loses output and manpower and the host gains them.
- **On the map** (with fires and smoke on, from 1.2× zoom):
  - Ruined provinces show broken blocks, more of them the worse the damage.
  - Reconstruction shows a crane swinging over scaffolding.
  - Refugees are streams of small figures walking along an arc: white inside the country, amber across a border, green going home.
  - Hosts sheltering more than 20,000 people show tents with a count.
  - Refugees turned back show a red-and-white barrier on the border, with the crowd stopped in front of it.
- **Army panel:** shows the damage share, the reconstruction bill, refugee totals, people sheltered from abroad with their cost, and the border policy.
- **Screenshots:** `--war-torn PROVINCE` stages ruins and two months of flight around a province. Add `--closed-borders` to shut every other nation's border.

[Ruins, reconstruction and refugees in Tigray](screenshots/war-ruins-refugees.jpg)

[Sudan turns Eritrean refugees back](screenshots/refugees-closed-border.jpg)

## Corporate contractors and client states

`Corporations/Contractors.cs`. It runs monthly, after the corporate effects and captures. Tunables are `corporation.contractor_*`, `corporation.client_*` and `corporation.ai_hire_*`.

- **Contractor armies** are ordinary armies with `ArmyState.Contractor` (the corporation) set. They fight under the host's flag, so enemies attack them like any army.
  - They cost no manpower and no upkeep. The corporation reinforces them (`contractor_reinforce` a month) and they start as veterans (`contractor_experience`).
  - They cannot be split, merged with national troops or disbanded. The AI never reorganises them.
- **Guards:** wherever a corporation's PMCs are out (a concession in an unstable or warring nation), a guard post of up to `contractor_guard_max` units stands at the largest concession.
  - Guards (`ArmyState.Guard`) defend but take no orders.
  - They leave when the PMCs do, when the concession is lost, or when the corporation is nationalized, bankrupt or merged away. A merger hands them to the buyer.
- **Hiring:** a government can hire 1 to `contractor_max_units` units from a security (defence-sector) corporation (Corporations panel, `HireContractorsCommand`).
  - The fee is `contractor_fee` per unit a month. A cash hire requires three months in reserve and transfers the first fee to the firm immediately.
  - **Sign over a deposit.** When cash is short, the hire button names the resource and province. The firm gets the most valuable unclaimed deposit in territory you own and control. A dormant site starts producing on a small scale. The firm receives normal concession income and can post PMC guards under the usual conditions.
  - Each grant costs 2 legitimacy (`contractor_concession_legitimacy_loss`) and covers 12 months (`contractor_concession_months`), including the current month. Credit is spent first. Once it runs out, the treasury pays monthly. If it cannot cover a fee, even on a cash contract, the firm automatically takes another available concession. Without one, the troops leave. Ending the contract forfeits unused credit and leaves extraction rights with the firm.
  - The contractors arrive at the capital and take orders. They leave if the fee goes unpaid, if they are wiped out, or when the contract ends (`EndContractorsCommand`).
  - **Refusals:** a firm that dislikes us (`contractor_min_relation`) or one too small (`contractor_min_wealth`) will not work for us. Neither will one we have nationalized, or one whose home we are at war with.
  - **AI:** a government at war whose army power is below `ai_hire_power` of its enemies' hires `ai_hire_units` units from the friendliest willing firm. It pays cash if it has `ai_hire_months` of fees in reserve, otherwise it offers a concession. It releases the troops at peace.
- **Capture veto:** a captured government (existing state capture) will not regulate or nationalize its captor.
- **Client states:** each month, with chance `client_chance`, a corporation that has captured a failed state takes it over outright. A failed state here means stability below `client_stability` and legitimacy below `client_legitimacy`; the corporation also needs wealth of at least `client_wealth`.
  - It installs a government (legitimacy `client_install_legitimacy`, stability +`client_stability_boost`).
  - A guard garrison of `client_garrison` units holds the capital, and the state pays `client_tribute` of its GDP a year to the corporation.
  - **Backlash:** every other nation gains "Corporate client state" (`client_opinion`) towards the client and "Home of a corporation that took over a state" (`client_home_opinion`) towards the corporation's home. The corporation's relations with every government fall by `client_relation`.
  - **Ending:** destroying the garrison ends it at once. Otherwise the state is held for `client_min_years`, then released by the usual capture rules (influence fades, or legitimacy and stability recover).
- **On the map:** contractors wear dark grey with a black-and-gold PMC tag, and guards add a shield. Client states show dark gold on the corporate map.
- **Panels:** the Corporations panel shows guards, hires (with Hire troops / End contract), the capture veto and the client-state status. The Army panel names the corporation.


[Hired contractors at Riyadh](screenshots/contractors-map.jpg) · [Hiring in the Corporations panel](screenshots/contractors-panel.jpg) · [A corporate garrison holds Asmara](screenshots/corporate-client-state.jpg)

[Ethiopia offers gas rights in Gode](screenshots/ethiopia-concession.jpg) · [Contractors and guards in Ethiopia](screenshots/ethiopia-contractors.jpg)

Screenshots: `--hire UNITS` (the player hires from the richest willing security firm) and `--client-state NATION_ID` (the richest security firm takes the nation over).
