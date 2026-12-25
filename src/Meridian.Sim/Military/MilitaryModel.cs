using System.Runtime.CompilerServices;
using Meridian.Sim.Diplomacy;
using Meridian.Sim.Map;
using Meridian.Sim.Politics;
using Meridian.Sim.Presentation;
using Meridian.Sim.World;

namespace Meridian.Sim.Military;

/// <summary>Derived lookups rebuilt when <see cref="MilitaryWorld.Revision"/> changes: armies by id and by province, and who fights whom.</summary>
public sealed class MilitaryIndex
{
    public long Revision = -1;
    public int Provinces;
    public Dictionary<int, ArmyState> Armies = new();
    public List<ArmyState>[] ByProvince = Array.Empty<List<ArmyState>>();
    /// <summary>Directed pairs (a, b) of nations at war with each other, mapped to the war id.</summary>
    public Dictionary<long, int> Enemies = new();
    public Dictionary<int, List<int>> WarsOf = new();
    public Dictionary<int, FleetState> Fleets = new();
    /// <summary>Fleets by sea zone id.</summary>
    public List<FleetState>[] ByZone = Array.Empty<List<FleetState>>();
}

public static class MilitaryModel
{
    private static readonly ConditionalWeakTable<GameState, MilitaryIndex> Indexes = new();

    public static int Today(GameState s) => s.Clock.Date.DayNumber;

    public static MilitaryIndex Index(GameState s)
    {
        var ix = Indexes.GetValue(s, _ => new MilitaryIndex());
        var w = s.Military;
        if (ix.Revision == w.Revision && ix.Provinces == s.Provinces.Count) return ix;
        ix.Revision = w.Revision;
        ix.Provinces = s.Provinces.Count;
        ix.Armies.Clear();
        if (ix.ByProvince.Length != s.Provinces.Count + 1)
        {
            ix.ByProvince = new List<ArmyState>[s.Provinces.Count + 1];
            for (int i = 0; i < ix.ByProvince.Length; i++) ix.ByProvince[i] = new List<ArmyState>();
        }
        else foreach (var l in ix.ByProvince) l.Clear();
        foreach (var a in w.Armies)
        {
            ix.Armies[a.Id] = a;
            if (!a.AtSea && a.Location > 0 && a.Location < ix.ByProvince.Length) ix.ByProvince[a.Location].Add(a);
        }
        ix.Fleets.Clear();
        int zones = Math.Max(1, w.Fleets.Count == 0 ? 1 : w.Fleets.Max(f => f.Location) + 1);
        if (ix.ByZone.Length < zones)
        {
            int n = Math.Max(zones, 512);
            ix.ByZone = new List<FleetState>[n];
            for (int i = 0; i < n; i++) ix.ByZone[i] = new List<FleetState>();
        }
        else foreach (var l in ix.ByZone) l.Clear();
        foreach (var f in w.Fleets)
        {
            ix.Fleets[f.Id] = f;
            if (f.Location > 0) ix.ByZone[f.Location].Add(f);
        }
        ix.Enemies.Clear();
        ix.WarsOf.Clear();
        foreach (var war in w.Wars)
        {
            foreach (var a in war.Attackers)
            {
                foreach (var d in war.Defenders)
                {
                    ix.Enemies[DiplomacyIndex.Directed(a, d)] = war.Id;
                    ix.Enemies[DiplomacyIndex.Directed(d, a)] = war.Id;
                }
            }
            foreach (var n in war.Attackers.Concat(war.Defenders))
            {
                if (!ix.WarsOf.TryGetValue(n, out var l)) ix.WarsOf[n] = l = new List<int>();
                l.Add(war.Id);
            }
        }
        return ix;
    }

    public static void Touch(GameState s) => s.Military.Revision++;

    public static ArmyState? Army(GameState s, int id) => Index(s).Armies.TryGetValue(id, out var a) ? a : null;
    public static IReadOnlyList<ArmyState> ArmiesIn(GameState s, int province) => Index(s).ByProvince[province];
    public static WarState? War(GameState s, int id) => s.Military.Wars.FirstOrDefault(w => w.Id == id);
    public static GeneralState? General(GameState s, int id) => id == 0 ? null : s.Military.Generals.FirstOrDefault(g => g.Id == id);

    public static bool AtWar(GameState s, int a, int b) => a != b && a > 0 && b > 0 && Index(s).Enemies.ContainsKey(DiplomacyIndex.Directed(a, b));
    public static WarState? WarBetween(GameState s, int a, int b) => Index(s).Enemies.TryGetValue(DiplomacyIndex.Directed(a, b), out var id) ? War(s, id) : null;
    public static bool AtWar(GameState s, int a) => Index(s).WarsOf.ContainsKey(a);
    public static IReadOnlyList<int> WarsOf(GameState s, int a) => Index(s).WarsOf.TryGetValue(a, out var l) ? l : Array.Empty<int>();

    /// <summary>On the same side of some war.</summary>
    public static bool CoBelligerents(GameState s, int a, int b)
    {
        if (a == b) return true;
        foreach (var id in WarsOf(s, a))
        {
            var w = War(s, id)!;
            int sa = w.Side(a), sb = w.Side(b);
            if (sa != 0 && sa == sb) return true;
        }
        return false;
    }

    public static bool HasTruce(GameState s, int a, int b)
        => s.Military.Truces.Any(t => (t.A == a && t.B == b || t.A == b && t.B == a) && t.UntilDay > Today(s));

    public static bool GrantsAccess(GameState s, int owner, int nation)
        => owner == nation || DiplomacyModel.Allied(s, owner, nation) || CoBelligerents(s, owner, nation)
           || s.Diplomacy.Treaties.Any(t => t.Kind == "access" && t.A == owner && t.B == nation);

    /// <summary>May an army of this nation stand in the province? Own, allied, access, fellow belligerent or enemy (at war) land.</summary>
    public static bool CanEnter(GameState s, int nation, int province)
    {
        var p = s.Province(province);
        if (p.Owner == 0) return true;
        if (p.Owner == nation && WarAims.Demilitarized(s, nation, province)) return false;
        if (p.Controller == nation) return true;
        if (AtWar(s, nation, p.Owner) || AtWar(s, nation, p.Controller)) return true;
        return GrantsAccess(s, p.Owner, nation);
    }

    /// <summary>Hostile to this nation: owned or controlled by an enemy, and not controlled by us or our side.</summary>
    public static bool HostileControl(GameState s, int nation, int province)
    {
        var p = s.Province(province);
        return p.Controller != nation && AtWar(s, nation, p.Controller);
    }

    /// <summary>A disarmed nation may not raise military spending above the cap.</summary>
    public static string? DisarmProblem(Simulation sim, int nation, double military)
    {
        var p = MilitaryParams.For(sim.Content);
        var n = sim.State.Nation(nation);
        return n.Military.DisarmedUntil > Today(sim.State) && military > p.DisarmCap + 1e-12
            ? $"Disarmed by treaty: military spending is capped at {p.DisarmCap:P0} of GDP until {Core.GameDate.FromDayNumber(n.Military.DisarmedUntil)}." : null;
    }

    // ---- Units ----

    /// <summary>The best generation of a unit type this nation knows.</summary>
    public static int Generation(UnitTypeDef t, NationState n)
    {
        int best = 0;
        for (int i = 1; i < t.Generations.Count; i++)
        {
            int tech = t.Generations[i].Tech;
            if (tech >= 0 && tech < n.Tech.Known.Length && n.Tech.Known[tech] && t.Generations[i].Bonus >= t.Generations[best].Bonus) best = i;
        }
        return best;
    }

    /// <summary>Combat multiplier from technology: the generation bonus and the military.quality effect.</summary>
    public static double Quality(MilitaryCatalog cat, MilitaryParams p, Technology.TechCatalog tc, UnitTypeDef t, NationState n)
        => (1 + t.Generations[Generation(t, n)].Bonus) * TechQuality(p, tc, n);

    /// <summary>The military.quality technology effect as a multiplier.</summary>
    public static double TechQuality(MilitaryParams p, Technology.TechCatalog tc, NationState n)
    {
        double q = 0;
        int qi = IndexOfKind(tc, "quality");
        if (qi >= 0 && qi < n.Tech.Effects.Military.Length) q = n.Tech.Effects.Military[qi];
        return 1 + p.QualityWeight * q;
    }

    /// <summary>A military technology effect (sum of researched values) by kind, e.g. "air" or "drones".</summary>
    public static double TechEffect(Technology.TechCatalog tc, NationState n, string kind)
    {
        int i = IndexOfKind(tc, kind);
        return i >= 0 && i < n.Tech.Effects.Military.Length ? n.Tech.Effects.Military[i] : 0;
    }

    private static int IndexOfKind(Technology.TechCatalog tc, string kind)
    {
        for (int i = 0; i < tc.MilitaryKinds.Count; i++) if (tc.MilitaryKinds[i] == kind) return i;
        return -1;
    }

    public static double MaxMorale(MilitaryParams p, UnitTypeDef t, NationState n, GeneralTraitDef? trait)
        => p.MoraleBase * t.Morale * (1 + (trait?.Morale ?? 0)) * (1 - (1 - p.UnderfundedMorale) * (1 - Math.Clamp(n.Military.Funding, 0, 1)));

    /// <summary>Upkeep per year (billions) of one unit of this type for this nation: richer nations pay more per soldier.</summary>
    public static double UnitUpkeep(MilitaryParams p, UnitTypeDef t, double costIndex) => p.UnitUpkeep * t.Upkeep * costIndex;

    public static double WorldPerCapita(GameState s)
    {
        double world = 0, pop = 0;
        foreach (var x in s.Nations) if (x.Exists) { world += Math.Max(0, x.Economy.Gdp); pop += Math.Max(0, x.Economy.Population); }
        return pop > 0 ? world / pop : 0;
    }

    public static double CostIndex(MilitaryParams p, GameState s, NationState n) => CostIndex(p, s, n, WorldPerCapita(s));

    /// <summary>
    /// What a unit costs this nation, relative to the base: dearer in rich nations (wages), and rising with world income per person
    /// so that armies grow with population rather than with GDP.
    /// </summary>
    public static double CostIndex(MilitaryParams p, GameState s, NationState n, double worldPerCapita)
        => CostIndex(p, s, n, worldPerCapita, p.CostIndexExponent);

    /// <summary>
    /// What a ship or an aircraft costs this nation, relative to the base. Warships and combat aircraft are capital goods
    /// bought near world prices, so local wages move their cost much less than an army's.
    /// </summary>
    public static double EquipmentCostIndex(MilitaryParams p, GameState s, NationState n) => EquipmentCostIndex(p, s, n, WorldPerCapita(s));

    public static double EquipmentCostIndex(MilitaryParams p, GameState s, NationState n, double worldPerCapita)
        => CostIndex(p, s, n, worldPerCapita, p.EquipmentCostIndexExponent);

    private static double CostIndex(MilitaryParams p, GameState s, NationState n, double worldPerCapita, double exponent)
    {
        double pc = n.Economy.Population > 0 ? n.Economy.Gdp / n.Economy.Population : 0;
        if (worldPerCapita <= 0 || pc <= 0) return 1;
        double growth = s.Military.BaseWorldPerCapita > 0 ? Math.Pow(worldPerCapita / s.Military.BaseWorldPerCapita, p.CostWorldIncomeExponent) : 1;
        return Math.Clamp(Math.Pow(pc / worldPerCapita, exponent), p.CostIndexMin, p.CostIndexMax) * growth;
    }

    public static double RecruitCost(MilitaryParams p, UnitTypeDef t, double costIndex) => UnitUpkeep(p, t, costIndex) * t.RecruitCost;

    /// <summary>Yearly land budget (billions): the land share of military spending, but never less than the upkeep of a small home guard.</summary>
    public static double LandBudget(MilitaryParams p, NationState n, double costIndex)
        => Math.Max(Math.Max(0, n.Economy.Gdp * n.Economy.Military) * p.LandShare, p.FundedFloorUnits * p.UnitUpkeep * costIndex);

    public static double Upkeep(MilitaryCatalog cat, MilitaryParams p, GameState s, NationState n, double costIndex)
    {
        double sum = 0;
        foreach (var a in s.Military.Armies)
            if (a.Owner == n.Id && a.Contractor == 0) foreach (var u in a.Units) sum += UnitUpkeep(p, cat.Units[u.Type], costIndex);
        foreach (var r in n.Military.Training) sum += UnitUpkeep(p, cat.Units[r.Type], costIndex);
        return sum;
    }

    /// <summary>Rough fighting value of an army: attack and defence, scaled by strength, morale and quality.</summary>
    public static double ArmyPower(Simulation sim, ArmyState a)
    {
        var cat = MilitaryCatalog.For(sim.Content);
        var p = MilitaryParams.For(sim.Content);
        var tc = Technology.TechCatalog.For(sim.Content);
        var n = sim.State.Nation(a.Owner);
        double sum = 0;
        foreach (var u in a.Units)
        {
            var t = cat.Units[u.Type];
            double max = MaxMorale(p, t, n, null);
            sum += (t.Attack + t.Defense) / 2 * Quality(cat, p, tc, t, n) * u.Strength * (0.5 + 0.5 * Math.Clamp(max > 0 ? u.Morale / max : 0, 0, 1));
        }
        return sum;
    }

    /// <summary>A nation's total army power (all its armies and the units in training).</summary>
    public static double NationPower(Simulation sim, int nation)
    {
        double sum = 0;
        foreach (var a in sim.State.Military.Armies) if (a.Owner == nation) sum += ArmyPower(sim, a);
        var cat = MilitaryCatalog.For(sim.Content);
        foreach (var r in sim.State.Nation(nation).Military.Training) { var t = cat.Units[r.Type]; sum += (t.Attack + t.Defense) / 2 * 0.5; }
        return sum;
    }

    public static int UnitCount(GameState s, int nation) => s.Military.Armies.Where(a => a.Owner == nation).Sum(a => a.Units.Count);

    // ---- Supply ----

    public static double SupplyLimit(Simulation sim, int nation, int province)
    {
        var p = MilitaryParams.For(sim.Content);
        var cat = MilitaryCatalog.For(sim.Content);
        var ps = sim.State.Province(province);
        var def = sim.Map.Province(province);
        double limit = (p.SupplyBase + p.SupplyInfra * Math.Max(0, ps.Infrastructure - 1)) * cat.Terrain[(int)def.Terrain].Supply;
        bool friendly = ps.Controller == nation || (ps.Controller != 0 && !AtWar(sim.State, nation, ps.Controller) && GrantsAccess(sim.State, ps.Controller, nation));
        if (friendly) limit *= p.SupplyOwn;
        // Bombed roads and depots carry less; air transports fly more in.
        if (ps.BombDamage > 0) limit *= Math.Max(0, 1 - p.AirBombSupply * ps.BombDamage);
        return limit + Air.SupplyBonus(sim, nation, province);
    }

    public static int UnitsOf(GameState s, int nation, int province)
    {
        int n = 0;
        foreach (var a in ArmiesIn(s, province)) if (a.Owner == nation) n += a.Units.Count;
        return n;
    }

    /// <summary>Attrition in % of strength per month for an army in a province, with reasons.</summary>
    public static (double Total, List<BreakdownLine> Lines) Attrition(Simulation sim, ArmyState a, int province)
    {
        var p = MilitaryParams.For(sim.Content);
        var cat = MilitaryCatalog.For(sim.Content);
        var s = sim.State;
        var def = sim.Map.Province(province);
        var lines = new List<BreakdownLine>();
        void L(string label, double v) { if (Math.Abs(v) > 1e-9) lines.Add(new BreakdownLine(label, v)); }
        L($"Terrain ({def.Terrain.ToString().ToLowerInvariant()})", cat.Terrain[(int)def.Terrain].Attrition);
        L($"Climate ({def.Climate.ToString().ToLowerInvariant()})", cat.ClimateAttrition[(int)def.Climate]);
        if (HostileControl(s, a.Owner, province)) L("Enemy territory", p.AttritionEnemy);
        double limit = SupplyLimit(sim, a.Owner, province);
        int units = UnitsOf(s, a.Owner, province);
        if (limit > 0 && units > limit) L($"Over supply limit ({units} units, limit {limit:0.#})", p.AttritionOver * (units / limit - 1));
        if (s.Military.Resistance.TryGetValue(province, out var r) && s.Province(province).Controller == a.Owner) L("Resistance", p.AttritionResistance * r / 100);
        double interdiction = Air.InterdictionOn(sim, a.Owner, province);
        if (interdiction > 0) L("Enemy air interdiction", p.AirInterdictionAttrition * interdiction);
        if (province == a.Location && a.SupplyQuality < 1)
            L(a.SupplyRoute.Count == 0 ? "Supply line cut" : "Supply line long or raided", p.SupplyCutAttrition * (1 - a.SupplyQuality));
        double total = lines.Sum(l => l.Value);
        var g = General(s, a.General);
        if (g is not null && total > 0)
        {
            double t = MilitaryCatalog.For(sim.Content).Traits[g.Trait].Attrition;
            if (t != 0) { lines.Add(new BreakdownLine($"General ({cat.Traits[g.Trait].Name})", total * t)); total *= 1 + t; }
        }
        return (Math.Max(0, total), lines);
    }

    public static bool OutOfSupply(Simulation sim, ArmyState a) => !a.AtSea && UnitsOf(sim.State, a.Owner, a.Location) > SupplyLimit(sim, a.Owner, a.Location);

    // ---- Movement ----

    public static double SpeedKm(Simulation sim, ArmyState a, int toProvince)
    {
        var p = MilitaryParams.For(sim.Content);
        var cat = MilitaryCatalog.For(sim.Content);
        double v = a.Units.Count == 0 ? 40 : a.Units.Min(u => cat.Units[u.Type].SpeedKm);
        var g = General(sim.State, a.General);
        if (g is not null) v *= 1 + cat.Traits[g.Trait].Speed;
        v *= cat.Terrain[(int)sim.Map.Province(toProvince).Terrain].Movement;
        v *= 1 - Air.InterdictionOn(sim, a.Owner, a.Location);
        return Math.Max(p.SpeedMinKm, v);
    }

    public static double StepKm(Simulation sim, int from, int to)
        => to < 0 ? Naval.LegKm(sim, from, -to).Km : Math.Max(20, PoliticsModel.DistanceKm(sim.Map, from, to));

    /// <summary>Land and strait neighbours of a province.</summary>
    public static IEnumerable<int> Neighbours(MapData map, int province)
    {
        var d = map.Province(province);
        foreach (var x in d.Neighbors) yield return x;
        foreach (var x in d.Straits) yield return x;
    }

    /// <summary>Cheapest walk (in days) from one province to another through provinces the nation may enter; null if none within the node limit.</summary>
    public static List<int>? Path(Simulation sim, int nation, int from, int to, Func<int, bool>? avoid = null)
    {
        if (from == to) return new List<int>();
        var p = MilitaryParams.For(sim.Content);
        var cat = MilitaryCatalog.For(sim.Content);
        var map = sim.Map;
        var s = sim.State;
        if (!CanEnter(s, nation, to)) return null;
        var dist = new Dictionary<int, double> { [from] = 0 };
        var prev = new Dictionary<int, int>();
        var open = new PriorityQueue<int, (double, int)>();
        var goal = map.Province(to);
        double H(int x) => PoliticsModel.DistanceKm(map, x, to) / 60.0;
        open.Enqueue(from, (H(from), from));
        int visited = 0;
        while (open.TryDequeue(out var cur, out _))
        {
            if (cur == to) break;
            if (++visited > p.PathMaxNodes) return null;
            double dc = dist[cur];
            foreach (var nb in Neighbours(map, cur))
            {
                if (nb != to && (!CanEnter(s, nation, nb) || (avoid is not null && avoid(nb)))) continue;
                double speed = 35 * cat.Terrain[(int)map.Province(nb).Terrain].Movement;
                double nd = dc + StepKm(sim, cur, nb) / Math.Max(p.SpeedMinKm, speed);
                if (dist.TryGetValue(nb, out var old) && old <= nd) continue;
                dist[nb] = nd;
                prev[nb] = cur;
                open.Enqueue(nb, (nd + H(nb), nb));
            }
        }
        if (!prev.ContainsKey(to)) return null;
        var path = new List<int>();
        for (int x = to; x != from; x = prev[x]) path.Add(x);
        path.Reverse();
        return path;
    }

    // ---- Casus belli ----

    /// <summary>Provinces the target owns on which we hold a core.</summary>
    public static List<int> Claims(GameState s, int nation, int target)
    {
        var claimed = s.Nation(nation).Focus.Claims;
        return s.Provinces.Where(p => p.Owner == target && (p.Cores.Contains(nation) || claimed.Count > 0 && claimed.Any(c => c.Province == p.Id))).Select(p => p.Id).ToList();
    }

    /// <summary>True when the only claim on this target comes from a national focus: no lost homeland and no agency claim.</summary>
    public static bool OnlyFocusClaim(GameState s, int nation, int target)
        => s.Nation(nation).Focus.Claims.Any(c => s.Province(c.Province).Owner == target)
           && s.Nation(nation).Agency.Claims.GetValueOrDefault(target) <= s.Clock.Date.DayNumber
           && !s.Provinces.Any(p => p.Owner == target && p.Cores.Contains(nation));

    /// <summary>The casus belli this nation has against a target, best first (always ends with "none").</summary>
    public static List<string> CasusBelli(Simulation sim, int nation, int target)
        => CasusBelli(sim, nation, target, Claims(sim.State, nation, target).Count > 0);

    internal static List<string> CasusBelli(Simulation sim, int nation, int target, bool holdsCore)
    {
        var s = sim.State;
        var list = new List<string>();
        if (s.Nation(nation).Agency.Claims.GetValueOrDefault(target) > s.Clock.Date.DayNumber || holdsCore) list.Add("claim");
        if (DiplomacyModel.Sanctioned(s, target)) list.Add("council");
        if (DiplomacyModel.MilitaryRivals(s, nation, target)) list.Add("rival");
        list.AddRange(WarAims.Causes(sim, nation, target));
        list.Add("none");
        return list;
    }

    /// <summary>
    /// How justified a war with this casus belli is, given our opinion of the target (1 = justified).
    /// Claims and Council sanctions are justified against anyone we do not like; a rivalry grows more justified the more we hate them
    /// (1 at the AI's war opinion, up to 2); a war without cause is at most half justified, at the no-cause opinion and beyond.
    /// </summary>
    public static double Justification(MilitaryParams p, string cb, double opinion) => cb switch
    {
        "claim" or "council" or "independence" or "resources" or "humanitarian" or "orbit" => opinion <= 0 ? p.AiWarClaimJustification : 0,
        "rival" => Math.Clamp(opinion / p.AiWarOpinion, 0, 2),
        _ => p.AiWarNoCauseJustification * Math.Clamp(opinion / p.AiWarNoCauseOpinion, 0, 1),
    };

    /// <summary>Why this nation cannot declare war on the target with this casus belli (null = it can).</summary>
    public static string? WarProblem(Simulation sim, int nation, int target, string cb)
    {
        var problem = WarBlocker(sim, nation, target);
        if (problem != null) return problem;
        return CasusBelli(sim, nation, target).Contains(cb) ? null : "We have no such casus belli.";
    }

    internal static string? WarBlocker(Simulation sim, int nation, int target)
    {
        var s = sim.State;
        if (nation == target) return "Cannot declare war on ourselves.";
        if (!DiplomacyActions.Valid(s, nation) || !DiplomacyActions.Valid(s, target)) return "No such nation.";
        if (AtWar(s, nation, target)) return "Already at war with them.";
        int overlord = WarAims.Overlord(s, nation);
        if (overlord == target) return "We are their puppet (repudiate the treaty first).";
        if (overlord != 0) return $"We are a puppet of {s.Nation(overlord).Name}, which decides on war.";
        if (WarAims.Overlord(s, target) == nation) return "They are our puppet.";
        if (DiplomacyModel.Allied(s, nation, target)) return "They are our ally.";
        if (DiplomacyModel.HasTreaty(s, "non_aggression", nation, target)) return "We have a non-aggression pact (cancel it first).";
        if (DiplomacyModel.HasTreaty(s, "guarantee", nation, target) && s.Diplomacy.Treaties.Any(t => t.Kind == "guarantee" && t.A == nation && t.B == target))
            return "We guarantee them.";
        if (HasTruce(s, nation, target)) return "We are under a truce with them.";
        if (CoBelligerents(s, nation, target)) return "We fight on the same side.";
        return null;
    }

    // ---- Warscore ----

    public static double ProvinceValue(MilitaryParams p, GameState s, int province, NationState owner)
        => Math.Max(0.01, s.Province(province).Gdp) * (owner.Capital == province ? p.CapitalValue : 1);

    /// <summary>Share (0..1) of a nation's provinces (by value) controlled by the given side's enemies.</summary>
    public static double OccupiedShare(MilitaryParams p, GameState s, int nation, Func<int, bool> byEnemy, double coreCap = 1)
    {
        var n = s.Nation(nation);
        double total = 0, occ = 0, core = 0;
        foreach (var pr in s.Provinces)
        {
            if (pr.Owner != nation) continue;
            double v = ProvinceValue(p, s, pr.Id, n);
            total += v;
            if (pr.Controller != nation && byEnemy(pr.Controller))
            {
                if (coreCap < 1 && pr.Cores.Contains(nation)) core += v;
                else occ += v;
            }
        }
        return total > 0 ? (occ + Math.Min(core, coreCap * total)) / total : 0;
    }

    /// <summary>The warscore (attacker's view, -100..100) with its parts.</summary>
    public static (double Total, List<BreakdownLine> Lines) Warscore(Simulation sim, WarState w)
    {
        var p = MilitaryParams.For(sim.Content);
        var s = sim.State;
        var lines = new List<BreakdownLine>();
        double Cap(int owner, int enemy) => s.Nation(enemy).Strategic.Tier != Deterrence.Tier.None &&
            Deterrence.Strategy.Protected(s, owner, enemy) ? sim.Content.Defines.GetDouble("deterrence.occupation_cap") : 1;
        double occD = 100 * OccupiedShare(p, s, w.DefenderLeader, c => w.Attackers.Contains(c), Cap(w.DefenderLeader, w.AttackerLeader));
        double occA = 100 * OccupiedShare(p, s, w.AttackerLeader, c => w.Defenders.Contains(c), Cap(w.AttackerLeader, w.DefenderLeader));
        lines.Add(new BreakdownLine($"We occupy of {s.Nation(w.DefenderLeader).Name}", occD));
        lines.Add(new BreakdownLine($"They occupy of {s.Nation(w.AttackerLeader).Name}", -occA));
        lines.Add(new BreakdownLine("Battles", w.BattleScore));
        lines.Add(new BreakdownLine("War goal", w.TickScore));
        if (w.BlockadeScore != 0) lines.Add(new BreakdownLine("Blockades", w.BlockadeScore));
        return (Math.Clamp(occD - occA + w.BattleScore + w.TickScore + w.BlockadeScore, -100, 100), lines);
    }

    /// <summary>Is the war goal held by the attackers this month?</summary>
    public static bool GoalHeld(GameState s, WarState w)
    {
        if (w.Goal.Count > 0) return w.Goal.Any(x => w.Attackers.Contains(s.Province(x).Controller));
        var d = s.Nation(w.DefenderLeader);
        return d.Capital > 0 && w.Attackers.Contains(s.Province(d.Capital).Controller);
    }

    /// <summary>
    /// Days a reference force needs to take control of a province: longer in cities and, logarithmically, with infrastructure
    /// (Alpha 6.8; linear scaling made developed capitals take most of a year as infrastructure grew past 10).
    /// </summary>
    public static double ControlDays(Simulation sim, int prov)
    {
        var p = MilitaryParams.For(sim.Content);
        var pr = sim.State.Province(prov);
        return p.ControlDays * (sim.Map.Province(prov).Terrain == Map.Terrain.Urban ? p.ControlUrban : 1) * (1 + p.ControlInfra * Math.Log(Math.Max(1, pr.Infrastructure)));
    }

    public static bool HoldsAny(GameState s, WarState w) => s.Provinces.Any(p => p.Owner == w.DefenderLeader && w.Attackers.Contains(p.Controller));

    // ---- Peace ----

    /// <summary>The warscore a term costs. Province terms need the province to be held by the winner's side.</summary>
    public static double TermCost(Simulation sim, WarState w, int winner, PeaceTerm t)
    {
        var p = MilitaryParams.For(sim.Content);
        var s = sim.State;
        int loser = winner == w.AttackerLeader ? w.DefenderLeader : w.AttackerLeader;
        switch (t.Kind)
        {
            case "province":
            {
                var ln = s.Nation(loser);
                double total = s.Provinces.Where(x => x.Owner == loser).Sum(x => ProvinceValue(p, s, x.Id, ln));
                double cost = p.PeaceProvinceMin + p.PeaceProvinceCost * ProvinceValue(p, s, t.Province, ln) / Math.Max(1e-9, total);
                // Scale all provinces together so even a many-province country fits a total victory.
                double full = p.PeaceProvinceCost + p.PeaceProvinceMin * s.Provinces.Count(x => x.Owner == loser);
                cost *= 100 / Math.Max(100, full);
                if (winner == w.AttackerLeader && w.Cb == "claim" && w.Goal.Contains(t.Province)) cost *= p.PeaceGoalDiscount;
                return cost;
            }
            case "reparations": return p.PeaceCostReparations;
            case "disarm": return p.PeaceCostDisarm;
            case "leave_blocs": return p.PeaceCostLeaveBlocs;
            case "end_program": return sim.Content.Defines.GetDouble("deterrence.peace_cost");
            case "regime_change": return p.PeaceCostRegimeChange;
            case "humiliate": return p.PeaceCostHumiliate;
            case "annex": return s.Provinces.Where(x => x.Owner == loser).Sum(x => TermCost(sim, w, winner, new PeaceTerm { Kind = "province", Province = x.Id }));
            default: return WarAims.Kinds.Contains(t.Kind) ? WarAims.Cost(sim, t.Kind) : 0;
        }
    }

    public static double TermsCost(Simulation sim, WarState w, int winner, IEnumerable<PeaceTerm> terms) => terms.Sum(t => TermCost(sim, w, winner, t));

    /// <summary>Why a set of terms is invalid (null = valid).</summary>
    public static string? TermsProblem(Simulation sim, WarState w, int from, IReadOnlyList<PeaceTerm> terms)
    {
        var p = MilitaryParams.For(sim.Content);
        var s = sim.State;
        if (from != w.AttackerLeader && from != w.DefenderLeader) return "Only war leaders make peace for their side.";
        int other = from == w.AttackerLeader ? w.DefenderLeader : w.AttackerLeader;
        var mySide = from == w.AttackerLeader ? w.Attackers : w.Defenders;
        if (terms.Count == 0) return "No terms.";
        if (terms.Any(t => t.Kind == "white")) return terms.Count == 1 ? null : "White peace has no other terms.";
        bool protectedState = Deterrence.Strategy.Protected(s, other, from);
        var seen = new HashSet<string>();
        var provinces = new HashSet<int>();
        foreach (var t in terms)
        {
            if (t.Kind == "province")
            {
                if (t.Province < 1 || t.Province > s.Provinces.Count) return "No such province.";
                var pr = s.Province(t.Province);
                if (pr.Owner != other) return $"{sim.Map.Province(t.Province).Name} is not theirs.";
                if (protectedState && pr.Cores.Contains(other)) return "Deterrence protects their core provinces.";
                if (!mySide.Contains(pr.Controller)) return $"We do not hold {sim.Map.Province(t.Province).Name}.";
                if (!provinces.Add(t.Province)) return "A province is listed twice.";
            }
            else if (!seen.Add(t.Kind)) return $"'{t.Kind}' is listed twice.";
            else if (t.Kind == "regime_change" && protectedState) return "Deterrence blocks regime change.";
            else if (t.Kind == "end_program" && s.Nation(other).Strategic.Project != Deterrence.Project.Acquisition)
                return "They have no acquisition program.";
            else if (t.Kind == "annex") { if (terms.Count > 1) return "Full annexation cannot include additional terms."; if (WarAims.AnnexProblem(sim, w, from, other) is { } a) return a; }
            else if (WarAims.Kinds.Contains(t.Kind)) { if (WarAims.Problem(sim, w, from, other, t.Kind) is { } a) return a; }
            else if (t.Kind is not ("end_program" or "reparations" or "disarm" or "leave_blocs" or "regime_change" or "humiliate")) return $"Unknown term '{t.Kind}'.";
        }
        int owned = s.Provinces.Count(x => x.Owner == other);
        if (owned > 0 && provinces.Count == owned) return seen.Count > 0 ? "Full annexation cannot include additional terms." : WarAims.AnnexProblem(sim, w, from, other);
        return null;
    }

    /// <summary>The warscore from the given leader's side (positive = winning).</summary>
    public static double WarscoreFor(WarState w, int leader) => leader == w.AttackerLeader ? w.Warscore : -w.Warscore;

    /// <summary>The AI's answer to a peace offer: accept if the terms cost no more than the offerer's warscore plus our weariness, with reasons.</summary>
    public static (bool Accept, List<BreakdownLine> Lines) PeaceAcceptance(Simulation sim, WarState w, int from, IReadOnlyList<PeaceTerm> terms)
    {
        var p = MilitaryParams.For(sim.Content);
        var s = sim.State;
        int to = from == w.AttackerLeader ? w.DefenderLeader : w.AttackerLeader;
        double ws = WarscoreFor(w, from);
        var lines = new List<BreakdownLine>();
        double years = (Today(s) - w.StartDay) / 365.25;
        if (terms.Count == 1 && terms[0].Kind == "white")
        {
            bool losing = ws > 0;
            bool tired = Math.Abs(ws) < p.WhitePeaceWarscore && (years * 12 >= p.WhitePeaceMonths || s.Nation(to).Military.WarExhaustion >= p.WhitePeaceExhaustion);
            bool tooLong = years >= p.WarMaxYears;
            lines.Add(new BreakdownLine("Their warscore", ws));
            lines.Add(new BreakdownLine("Our war exhaustion", s.Nation(to).Military.WarExhaustion));
            return (losing || tired || tooLong, lines);
        }
        double cost = TermsCost(sim, w, from, terms);
        double room = ws + p.PeaceExhaustionWeight * s.Nation(to).Military.WarExhaustion;
        lines.Add(new BreakdownLine("Their warscore", ws));
        lines.Add(new BreakdownLine("Our war exhaustion", p.PeaceExhaustionWeight * s.Nation(to).Military.WarExhaustion));
        lines.Add(new BreakdownLine("Cost of the terms", -cost));
        return (cost <= room + 1e-9 && ws > 0, lines);
    }
}
