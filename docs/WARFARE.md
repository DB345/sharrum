# Supply, veterancy, war damage and refugees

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
- **Return:** once home is held by its owner, quiet, and below `refugee_return_damage` war and bomb damage, `refugee_return` of each flow walks back each month.
- **Effects:** displaced people work and pay where they shelter, so the source loses output and manpower and the host gains them.
- **On the map** (with fires and smoke on, from 1.2× zoom):
  - Ruined provinces show broken blocks, more of them the worse the damage.
  - Reconstruction shows a crane swinging over scaffolding.
  - Refugees are streams of small figures walking along an arc: white inside the country, amber across a border, green going home.
  - Hosts sheltering more than 20,000 people show tents with a count.
- **Army panel:** shows the damage share, the reconstruction bill and refugee totals.
- **Screenshots:** `--war-torn PROVINCE` stages ruins and two months of flight around a province.

[Ruins, reconstruction and refugees in Tigray](screenshots/war-ruins-refugees.jpg)

