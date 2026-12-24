namespace Meridian.Sim.Military;

/// <summary>One unit in an army: a division-sized formation of one type.</summary>
public sealed class UnitState
{
    public int Id { get; set; }
    /// <summary>Index into the unit types (military.json order).</summary>
    public int Type { get; set; }
    /// <summary>0..1 of full manpower.</summary>
    public double Strength { get; set; } = 1;
    public double Morale { get; set; }
    /// <summary>0..1 combat experience: grows in battle and drill, diluted by fresh recruits.</summary>
    public double Experience { get; set; }
}

/// <summary>An army stack: units that move and fight together, led by an optional general.</summary>
public sealed class ArmyState
{
    public int Id { get; set; }
    public int Owner { get; set; }
    public string Name { get; set; } = "";
    public int Location { get; set; }
    /// <summary>Provinces still to walk through, in order (empty = standing).</summary>
    public List<int> Path { get; set; } = new();
    /// <summary>Km walked toward the first province of the path.</summary>
    public double Progress { get; set; }
    public int General { get; set; }
    public List<UnitState> Units { get; set; } = new();
    /// <summary>Retreating armies cannot fight or occupy until they arrive.</summary>
    public bool Retreating { get; set; }
    /// <summary>The day it entered its current province (the first army in a province defends).</summary>
    public int ArrivedDay { get; set; }
    /// <summary>The AI's current objective province (0 = none).</summary>
    public int Objective { get; set; }
    /// <summary>On a sea leg (the first path step is negative: the province it sails to). At sea it is in no province.</summary>
    public bool AtSea { get; set; }
    /// <summary>Sea zones of the current sea leg, the first being where it embarked.</summary>
    public List<int> SeaRoute { get; set; } = new();
    /// <summary>The day it last came ashore from the sea (0 = never): attacking straight off the boats is hard.</summary>
    public int LandedDay { get; set; }
    /// <summary>Strike power of the drones flying with this army, set daily (0 = none).</summary>
    public double DroneStrike { get; set; }
    /// <summary>0..1 how well supplies reach the army over its supply line, set daily (1 = at home or well supplied).</summary>
    public double SupplyQuality { get; set; } = 1;
    /// <summary>The supply line, set daily: the depot first, then each step to the army (provinces positive, sea zones negative).</summary>
    public List<int> SupplyRoute { get; set; } = new();
    /// <summary>Steps of the supply route raided by the enemy, set daily (same indexing as the route).</summary>
    public List<int> SupplyRaided { get; set; } = new();
    /// <summary>Corporation whose contractors these are (0 = national troops). Contractors cost no manpower or upkeep: the corporation reinforces them.</summary>
    public int Contractor { get; set; }
    /// <summary>Contractors guarding a concession or a client government: they hold their post and take no orders.</summary>
    public bool Guard { get; set; }
}

/// <summary>One ship in a fleet.</summary>
public sealed class ShipState
{
    public int Id { get; set; }
    /// <summary>Index into the ship types (military.json order).</summary>
    public int Type { get; set; }
    /// <summary>0..1; ships below the sink threshold are lost.</summary>
    public double Strength { get; set; } = 1;
}

/// <summary>A fleet: ships that sail and fight together in a sea zone.</summary>
public sealed class FleetState
{
    public int Id { get; set; }
    public int Owner { get; set; }
    public string Name { get; set; } = "";
    /// <summary>Sea zone id.</summary>
    public int Location { get; set; }
    /// <summary>Zones still to sail through, in order (empty = on station).</summary>
    public List<int> Path { get; set; } = new();
    public double Progress { get; set; }
    public List<ShipState> Ships { get; set; } = new();
    /// <summary>Retreating fleets sail home and neither fight nor blockade until they arrive.</summary>
    public bool Retreating { get; set; }
}

/// <summary>A ship being built; it joins the home fleet when ready.</summary>
public sealed class ShipBuildState
{
    public int Type { get; set; }
    public int ReadyDay { get; set; }
}

/// <summary>
/// An air wing: squadrons of one type based at an airbase (a province we control), flying a mission over an air region (a map region).
/// Drones may instead attach to an army and fly with it.
/// </summary>
public sealed class AirWingState
{
    public int Id { get; set; }
    public int Owner { get; set; }
    public string Name { get; set; } = "";
    /// <summary>Index into the air types (military.json order).</summary>
    public int Type { get; set; }
    /// <summary>Squadrons in the wing.</summary>
    public int Size { get; set; } = 1;
    /// <summary>0..1; the wing is destroyed below the destroyed threshold.</summary>
    public double Strength { get; set; } = 1;
    /// <summary>Airbase province.</summary>
    public int Base { get; set; }
    /// <summary>none, superiority, cas, interdiction, bombing, supply or attach (drones only).</summary>
    public string Mission { get; set; } = "none";
    /// <summary>Air region (map region id) the mission flies over; 0 for none or attach.</summary>
    public int Region { get; set; }
    /// <summary>Army the drones fly with (attach mission).</summary>
    public int Army { get; set; }
    /// <summary>Province the wing is in: its base, its army's province, or where it was left when its army was lost.</summary>
    public int Location { get; set; }
    /// <summary>Rebasing until this day: the wing flies no mission meanwhile.</summary>
    public int ReadyDay { get; set; }
}

/// <summary>Squadrons being built; they join a wing at the capital when ready.</summary>
public sealed class AirBuildState
{
    public int Type { get; set; }
    public int ReadyDay { get; set; }
}

/// <summary>
/// A nation's air situation in one region where it fights an air war, set daily: its share of air power (superiority, 0..1), how hard
/// its aircraft interdict enemy armies there, its close-support and drone strike power, and air-lifted supply.
/// </summary>
public sealed class AirContest
{
    public int Region { get; set; }
    public int Nation { get; set; }
    public double Superiority { get; set; }
    public double Interdiction { get; set; }
    public double Cas { get; set; }
    public double Supply { get; set; }
}

/// <summary>A chokepoint held by a nation's fleet: closed to its enemies' trade.</summary>
public sealed class ChokepointBlock
{
    /// <summary>Index in the map's chokepoint list.</summary>
    public int Chokepoint { get; set; }
    public int Nation { get; set; }
}

public sealed class GeneralState
{
    public int Id { get; set; }
    public int Owner { get; set; }
    public string Name { get; set; } = "";
    public int Attack { get; set; }
    public int Defense { get; set; }
    public int Trait { get; set; }
    public int HiredDay { get; set; }
}

/// <summary>A unit in training; it joins an army at the capital when ready.</summary>
public sealed class RecruitState
{
    public int Type { get; set; }
    public int ReadyDay { get; set; }
}

/// <summary>A nation's land forces: manpower, funding, training and war weariness.</summary>
public sealed class NationMilitary
{
    public double Manpower { get; set; }
    public double ManpowerMax { get; set; }
    public List<RecruitState> Training { get; set; } = new();
    /// <summary>0..max; lowers approval and pushes toward peace.</summary>
    public double WarExhaustion { get; set; }
    /// <summary>Approval change from war exhaustion, set monthly.</summary>
    public double ApprovalEffect { get; set; }
    /// <summary>Manpower lost in battle and to attrition since the last monthly pulse.</summary>
    public double LossesThisMonth { get; set; }
    public double LossesTotal { get; set; }
    /// <summary>Yearly land budget and unit upkeep (billions), and funding = budget / upkeep capped at 1, as of the last monthly pulse.</summary>
    public double Budget { get; set; }
    public double Upkeep { get; set; }
    public double Funding { get; set; } = 1;
    /// <summary>Military spending is capped until this day (peace term).</summary>
    public int DisarmedUntil { get; set; }
    public int NextArmyNumber { get; set; } = 1;
    public List<ShipBuildState> Shipyard { get; set; } = new();
    /// <summary>Yearly naval budget and ship upkeep (billions) and funding, as of the last monthly pulse.</summary>
    public double NavyBudget { get; set; }
    public double NavyUpkeep { get; set; }
    public double NavyFunding { get; set; } = 1;
    /// <summary>0..1: GDP share of our coastal provinces under enemy blockade, as of the last monthly pulse.</summary>
    public double Blockade { get; set; }
    public int NextFleetNumber { get; set; } = 1;
    public List<AirBuildState> Hangar { get; set; } = new();
    /// <summary>Yearly air budget and wing upkeep (billions) and funding, as of the last monthly pulse.</summary>
    public double AirBudget { get; set; }
    public double AirUpkeep { get; set; }
    public double AirFunding { get; set; } = 1;
    /// <summary>0..1: GDP-weighted bombing damage across our provinces, as of the last monthly pulse.</summary>
    public double Bombed { get; set; }
    /// <summary>Pay to rebuild war-damaged provinces faster (military.rebuild_boost times the base rate).</summary>
    public bool Reconstruction { get; set; }
    /// <summary>What reconstruction cost last month, billions (0 when off or unaffordable).</summary>
    public double ReconstructionCost { get; set; }
    /// <summary>Refugees from other nations sheltering in our provinces, and what sheltering them cost last month (billions).</summary>
    public double RefugeesHosted { get; set; }
    public double RefugeeCost { get; set; }
    public int NextWingNumber { get; set; } = 1;
}

/// <summary>An engagement in one province, resolved in hourly sub-steps.</summary>
public sealed class BattleState
{
    public double AttackCasualties { get; set; }
    public double DefenseCasualties { get; set; }
    public int Id { get; set; }
    public int Province { get; set; }
    public int War { get; set; }
    /// <summary>Armies of the side that came in (attacking) and of the side already there (defending).</summary>
    public List<int> Attackers { get; set; } = new();
    public List<int> Defenders { get; set; } = new();
    /// <summary>True if the attacking armies belong to the war's attacking side.</summary>
    public bool AttackerIsWarAttacker { get; set; }
    public int Hours { get; set; }
    public int StartDay { get; set; }
    public int AttackerDice { get; set; }
    public int DefenderDice { get; set; }
    /// <summary>Strength lost, in units (1 = a full unit).</summary>
    public double AttackerLosses { get; set; }
    public double DefenderLosses { get; set; }
    public int AttackerUnits { get; set; }
    public int DefenderUnits { get; set; }
}

/// <summary>A finished battle, for the war log.</summary>
public sealed class BattleResult
{
    public int Day { get; set; }
    public int Province { get; set; }
    public int War { get; set; }
    public int Winner { get; set; }
    public int Loser { get; set; }
    public int WinnerUnits { get; set; }
    public int LoserUnits { get; set; }
    public double WinnerLosses { get; set; }
    public double LoserLosses { get; set; }
    public double Score { get; set; }
}

public sealed class WarState
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    /// <summary>Participants; the first of each list leads its side.</summary>
    public List<int> Attackers { get; set; } = new();
    public List<int> Defenders { get; set; } = new();
    public string Cb { get; set; } = "";
    /// <summary>Provinces the attacker wants (claim wars).</summary>
    public List<int> Goal { get; set; } = new();
    public int StartDay { get; set; }
    /// <summary>Warscore parts, from the attacker's side (-100..100).</summary>
    public double BattleScore { get; set; }
    public double TickScore { get; set; }
    /// <summary>Blockade warscore, from the attacker's side.</summary>
    public double BlockadeScore { get; set; }
    public double Warscore { get; set; }
    public int Battles { get; set; }
    /// <summary>Manpower lost by each side.</summary>
    public double AttackerLosses { get; set; }
    public double DefenderLosses { get; set; }
    /// <summary>How far each factor favoured the attacker over all battles (<see cref="WarAnalysis"/>).</summary>
    public double[] Edge { get; set; } = Array.Empty<double>();

    public int AttackerLeader => Attackers.Count > 0 ? Attackers[0] : 0;
    public int DefenderLeader => Defenders.Count > 0 ? Defenders[0] : 0;
    public bool Involves(int n) => Attackers.Contains(n) || Defenders.Contains(n);
    /// <summary>+1 if n attacks, -1 if n defends, 0 if not in the war.</summary>
    public int Side(int n) => Attackers.Contains(n) ? 1 : Defenders.Contains(n) ? -1 : 0;
}

/// <summary>An undeclared conflict below war: border clashes and strikes over a zone of the target's provinces next to the instigator.</summary>
public sealed class ConflictState
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    /// <summary>The instigator and the target.</summary>
    public int A { get; set; }
    public int B { get; set; }
    /// <summary>The cause the instigator would use for a war (claim, council, rival or none).</summary>
    public string Cb { get; set; } = "";
    /// <summary>Contested provinces of the target, next to the instigator.</summary>
    public List<int> Zone { get; set; } = new();
    public int StartDay { get; set; }
    public int Months { get; set; }
    /// <summary>-100..100, from the instigator's side.</summary>
    public double Score { get; set; }
    /// <summary>Manpower each side lost.</summary>
    public double LossesA { get; set; }
    public double LossesB { get; set; }
    /// <summary>The side an AI has offered a ceasefire to and the day the offer lapses (0 = none), and the day it was last refused.</summary>
    public int OfferTo { get; set; }
    public int OfferUntil { get; set; }
    public int RefusedDay { get; set; }
    public bool Involves(int n) => A == n || B == n;
}

/// <summary>A conflict that ended: ceasefire, escalated (into a formal war) or ended (a side vanished).</summary>
/// <summary>A province taken in a peace deal that the world has not yet recognized.</summary>
public sealed class AnnexationState
{
    public int Province { get; set; }
    public int From { get; set; }
    public int To { get; set; }
    public int Day { get; set; }
    /// <summary>0..1; recognized at 1.</summary>
    public double Recognition { get; set; }
}

/// <summary>One nation's sanction on another: embargo, asset freeze or banking cutoff.</summary>
public sealed class SanctionState
{
    public int By { get; set; }
    public int Target { get; set; }
    public string Kind { get; set; } = "";
    public int StartDay { get; set; }
}

/// <summary>A defensive coalition against an aggressor: its members join any war the target starts.</summary>
public sealed class CoalitionState
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public int Target { get; set; }
    public List<int> Members { get; set; } = new();
    public int FormedDay { get; set; }
}

public sealed class ConflictRecord
{
    public string Name { get; set; } = "";
    public int A { get; set; }
    public int B { get; set; }
    public int StartDay { get; set; }
    public int EndDay { get; set; }
    public string Outcome { get; set; } = "";
    public double Score { get; set; }
}

/// <summary>A war that ended.</summary>
public sealed class WarRecord
{
    public string Name { get; set; } = "";
    public int Attacker { get; set; }
    public int Defender { get; set; }
    public string Cb { get; set; } = "";
    public int StartDay { get; set; }
    public int EndDay { get; set; }
    /// <summary>attacker, defender or white.</summary>
    public string Outcome { get; set; } = "";
    public string Terms { get; set; } = "";
    public int ProvincesCeded { get; set; }
    /// <summary>For the after-action report: battles, men lost by each side and what favoured the attacker.</summary>
    public int Battles { get; set; }
    public double AttackerLosses { get; set; }
    public double DefenderLosses { get; set; }
    public double[] Edge { get; set; } = Array.Empty<double>();
}

/// <summary>Control being built over an enemy province by an army standing in it.</summary>
public sealed class OccupationState
{
    public int Province { get; set; }
    public int Occupier { get; set; }
    /// <summary>0..100; at 100 the province changes controller.</summary>
    public double Progress { get; set; }
}

public sealed class TruceState
{
    public int A { get; set; }
    public int B { get; set; }
    public int UntilDay { get; set; }
}

public sealed class ReparationState
{
    public int From { get; set; }
    public int To { get; set; }
    public double Share { get; set; }
    public int UntilDay { get; set; }
}

/// <summary>A province taken in war: the new owner gets a core on it after some years.</summary>
public sealed class CoreClaim
{
    public int Province { get; set; }
    public int Nation { get; set; }
    public int Day { get; set; }
}

public sealed class PeaceTerm
{
    /// <summary>province, annex, reparations, disarm, leave_blocs, end_program, regime_change, humiliate, a lasting term (<see cref="WarAims.Kinds"/>) or white.</summary>
    public string Kind { get; set; } = "";
    public int Province { get; set; }
}

/// <summary>A peace offer from an AI to the player, waiting for an answer.</summary>
public sealed class PeaceOffer
{
    public int Id { get; set; }
    public int War { get; set; }
    public int From { get; set; }
    public int To { get; set; }
    public List<PeaceTerm> Terms { get; set; } = new();
    public int ExpiresDay { get; set; }
}

public sealed class WarEvent
{
    public int Day { get; set; }
    /// <summary>war, peace, battle, joined, declined, occupied, revolt, separate_peace.</summary>
    public string Kind { get; set; } = "";
    public int A { get; set; }
    public int B { get; set; }
    public string Text { get; set; } = "";
}

/// <summary>People who fled a province (From) and shelter in another (To) until it is safe to go home.</summary>
public sealed class RefugeeFlow
{
    public int From { get; set; }
    public int To { get; set; }
    public double People { get; set; }
}

/// <summary>Everything about land and naval war in a campaign.</summary>
public sealed class MilitaryWorld
{
    /// <summary>World GDP per person at the start: unit costs follow world income per person relative to this.</summary>
    public double BaseWorldPerCapita { get; set; }
    /// <summary>The year the game began, for world tension's ten-year window.</summary>
    public int StartYear { get; set; }
    public List<ArmyState> Armies { get; set; } = new();
    public List<GeneralState> Generals { get; set; } = new();
    public List<WarState> Wars { get; set; } = new();
    public List<ConflictState> Conflicts { get; set; } = new();
    public List<ConflictRecord> ConflictHistory { get; set; } = new();
    /// <summary>Pairs that may not start a new conflict with each other until the day given.</summary>
    public List<TruceState> Ceasefires { get; set; } = new();
    public int NextConflict { get; set; } = 1;
    /// <summary>The year of every conflict started, for the observer.</summary>
    public List<int> ConflictYears { get; set; } = new();
    public List<BattleState> Battles { get; set; } = new();
    public List<BattleResult> BattleLog { get; set; } = new();
    public List<WarRecord> History { get; set; } = new();
    public List<OccupationState> Occupations { get; set; } = new();
    /// <summary>Resistance (0..100) in occupied provinces, by province id.</summary>
    public SortedDictionary<int, double> Resistance { get; set; } = new();
    public List<TruceState> Truces { get; set; } = new();
    public List<ReparationState> Reparations { get; set; } = new();
    /// <summary>Lasting results of wars: puppets, demilitarized borders, concessions and forced trade.</summary>
    public List<SettlementState> Settlements { get; set; } = new();
    public List<BirthState> Births { get; set; } = new();
    public List<CoreClaim> CoreClaims { get; set; } = new();
    public List<FrontState> Fronts { get; set; } = new();
    public int NextFront { get; set; } = 1;
    public List<PeaceOffer> Offers { get; set; } = new();
    public List<WarEvent> Events { get; set; } = new();
    public List<FleetState> Fleets { get; set; } = new();
    /// <summary>Provinces under blockade (sorted), and chokepoints held against enemies, as of the last monthly pulse.</summary>
    public List<int> Blockaded { get; set; } = new();
    public List<ChokepointBlock> ChokepointBlocks { get; set; } = new();
    public List<AirWingState> AirWings { get; set; } = new();
    /// <summary>People displaced by war, by source and host province (sorted by From then To).</summary>
    public List<RefugeeFlow> Refugees { get; set; } = new();
    /// <summary>Refugees turned back last month: source province, the border province that refused them, how many.</summary>
    public List<RefugeeFlow> Refused { get; set; } = new();
    /// <summary>Air contests in regions with an air war, sorted by region then nation, as of the last daily step.</summary>
    public List<AirContest> AirContests { get; set; } = new();
    public int NextWing { get; set; } = 1;

    public int NextFleet { get; set; } = 1;
    public int NextShip { get; set; } = 1;
    public int NextArmy { get; set; } = 1;
    public int NextUnit { get; set; } = 1;
    public int NextGeneral { get; set; } = 1;
    public int NextWar { get; set; } = 1;
    public int NextBattle { get; set; } = 1;
    public int NextOffer { get; set; } = 1;

    /// <summary>Wars declared per year, for the observer.</summary>
    public List<int> WarYears { get; set; } = new();
    // ---- Modern brakes (Phase 11) ----
    public List<AnnexationState> Annexations { get; set; } = new();
    public List<SanctionState> Sanctions { get; set; } = new();
    public List<CoalitionState> Coalitions { get; set; } = new();
    public int NextCoalition { get; set; } = 1;
    /// <summary>Insurgent strength 0..1 per annexed province.</summary>
    public SortedDictionary<int, double> Insurgency { get; set; } = new();
    public int SanctionsImposed { get; set; }
    public int CoalitionsFormed { get; set; }
    public int ProvincesRecognized { get; set; }
    public int InsurgencyMonths { get; set; }
    public int BattlesFought { get; set; }
    public int ProvincesCeded { get; set; }
    /// <summary>Naval statistics for the observer: days of sea battle, ships sunk, landings, armies caught at sea, months with any blockade.</summary>
    public int NavalBattleDays { get; set; }
    public int ShipsSunk { get; set; }
    public int Landings { get; set; }
    public int Intercepted { get; set; }
    public int BlockadeMonths { get; set; }
    /// <summary>Air statistics for the observer: region-days of air war, squadrons lost (drones separately), months with bombing, drone-days attached to armies.</summary>
    public int AirWarDays { get; set; }
    public double AircraftLost { get; set; }
    public double DronesLost { get; set; }
    public int BombingMonths { get; set; }
    public int DroneDays { get; set; }

    /// <summary>Bumped whenever an army or fleet moves, appears or disappears, or a war starts or ends (derived indexes rebuild on change).</summary>
    public long Revision { get; set; }
}
