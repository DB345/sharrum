using System.Runtime.CompilerServices;
using Meridian.Sim.Map;
using Meridian.Sim.World;

namespace Meridian.Sim.Military;

/// <summary>Air regions (the map's regions): their provinces, a centre for distances, and each province's region. Cached per map.</summary>
public sealed class AirGeometry
{
    private static readonly Meridian.Sim.Core.WeakCache<MapData, AirGeometry> Cache = new();

    public static AirGeometry For(MapData map)
    {
        return Cache.Get(map, m => new AirGeometry(m));
    }

    /// <summary>Region id by province id.</summary>
    public readonly int[] RegionOf;
    /// <summary>Provinces by region id (index 0 unused).</summary>
    public readonly int[][] Provinces;
    public readonly (double Lon, double Lat)[] Centre;

    private AirGeometry(MapData map)
    {
        RegionOf = new int[map.Provinces.Count + 1];
        var lists = new List<int>[map.Regions.Count + 1];
        for (int i = 0; i < lists.Length; i++) lists[i] = new List<int>();
        foreach (var p in map.Provinces)
        {
            int r = map.Area(p.Area).Region;
            RegionOf[p.Id] = r;
            lists[r].Add(p.Id);
        }
        Provinces = lists.Select(l => l.ToArray()).ToArray();
        Centre = new (double, double)[lists.Length];
        for (int r = 1; r < lists.Length; r++)
        {
            // Mean of unit vectors, so regions across the date line get a sensible centre.
            double x = 0, y = 0, z = 0;
            foreach (var id in lists[r])
            {
                var d = map.Province(id);
                double lo = d.Lon * Math.PI / 180, la = d.Lat * Math.PI / 180;
                x += Math.Cos(la) * Math.Cos(lo); y += Math.Cos(la) * Math.Sin(lo); z += Math.Sin(la);
            }
            Centre[r] = lists[r].Count == 0 ? (0, 0) : (Math.Atan2(y, x) * 180 / Math.PI, Math.Atan2(z, Math.Sqrt(x * x + y * y)) * 180 / Math.PI);
        }
    }

    /// <summary>Km from a province to the nearest province of a region.</summary>
    public double ToRegionKm(MapData map, int province, int region)
    {
        if (RegionOf[province] == region) return 0;
        double best = double.MaxValue;
        foreach (var p in Provinces[region]) best = Math.Min(best, Politics.PoliticsModel.DistanceKm(map, province, p));
        return best;
    }

    private readonly Dictionary<long, double> _regionKm = new();

    /// <summary>Km between the nearest provinces of two regions (cached).</summary>
    public double RegionKm(MapData map, int a, int b)
    {
        if (a == b) return 0;
        long k = a < b ? (long)a * 1000 + b : (long)b * 1000 + a;
        lock (_regionKm)
            if (_regionKm.TryGetValue(k, out var v)) return v;
        double best = double.MaxValue;
        foreach (var x in Provinces[a])
            foreach (var y in Provinces[b]) best = Math.Min(best, Politics.PoliticsModel.DistanceKm(map, x, y));
        lock (_regionKm) _regionKm[k] = best;
        return best;
    }

    /// <summary>Km from a province to a region's centre (cheap, for choosing bases).</summary>
    public double ToCentreKm(MapData map, int province, int region)
    {
        var d = map.Province(province);
        return Trade.TradeRoutes.Km(d.Lon, d.Lat, Centre[region].Lon, Centre[region].Lat);
    }
}

/// <summary>
/// Air war (GDD §11.3–11.4). Wings of squadrons fly missions from airbases over air regions. Each day, in every region where enemies meet in
/// the air, aircraft and anti-air fight a few rounds; each nation's share of air and anti-air power there is its air superiority. Superiority gives
/// land battles a bonus and decides how well close air support, interdiction and bombing work. Drones fly with an army (strikes) or contest
/// the sky; alone or unescorted they are easy prey. Monthly: funding, repair, strategic bombing damage and its recovery.
/// </summary>
public static class Air
{
    private static int Today(GameState s) => s.Clock.Date.DayNumber;

    public static readonly string[] AllMissions = { "none", "superiority", "cas", "interdiction", "bombing", "supply", "attach" };

    public static IReadOnlyList<string> MissionsFor(AirTypeDef t) => t.Role switch
    {
        "fighter" => new[] { "none", "superiority" },
        "cas" => new[] { "none", "cas", "interdiction" },
        "bomber" => new[] { "none", "bombing", "interdiction" },
        "transport" => new[] { "none", "supply" },
        "drone" => new[] { "none", "superiority", "cas", "interdiction", "attach" },
        _ => new[] { "none" },
    };

    public static string MissionName(string m) => m switch
    {
        "superiority" => "air superiority",
        "cas" => "close air support",
        "interdiction" => "interdiction",
        "bombing" => "strategic bombing",
        "supply" => "air supply",
        "attach" => "flying with an army",
        _ => "at base",
    };

    public static AirWingState? Wing(GameState s, int id)
    {
        foreach (var w in s.Military.AirWings) if (w.Id == id) return w;
        return null;
    }

    public static int RegionOf(Simulation sim, int province) => province > 0 ? AirGeometry.For(sim.Map).RegionOf[province] : 0;

    // ---- Quality and power ----

    public static int Generation(AirTypeDef t, NationState n)
    {
        int best = 0;
        for (int i = 1; i < t.Generations.Count; i++)
        {
            int tech = t.Generations[i].Tech;
            if (tech >= 0 && tech < n.Tech.Known.Length && n.Tech.Known[tech] && t.Generations[i].Bonus >= t.Generations[best].Bonus) best = i;
        }
        return best;
    }

    /// <summary>Generation bonus × military quality × the air (or, for drones, drones) technology effect.</summary>
    public static double Quality(MilitaryParams p, Technology.TechCatalog tc, AirTypeDef t, NationState n)
        => (1 + t.Generations[Generation(t, n)].Bonus) * MilitaryModel.TechQuality(p, tc, n)
           * (1 + MilitaryModel.TechEffect(tc, n, t.Role == "drone" ? "drones" : "air"));

    private static double Scale(MilitaryParams p, AirTypeDef t, NationState n, Technology.TechCatalog tc, AirWingState w)
        => w.Size * w.Strength * Quality(p, tc, t, n) * (0.5 + 0.5 * Math.Clamp(n.Military.AirFunding, 0, 1));

    public static double AirPower(Simulation sim, AirWingState w)
    {
        var t = MilitaryCatalog.For(sim.Content).Air[w.Type];
        return Affairs.Governance.Factor(sim,w.Owner,1) * t.Air * Scale(MilitaryParams.For(sim.Content), t, sim.State.Nation(w.Owner), Technology.TechCatalog.For(sim.Content), w);
    }

    public static double GroundPower(Simulation sim, AirWingState w)
    {
        var t = MilitaryCatalog.For(sim.Content).Air[w.Type];
        return Affairs.Governance.Factor(sim,w.Owner,1) * t.Ground * Scale(MilitaryParams.For(sim.Content), t, sim.State.Nation(w.Owner), Technology.TechCatalog.For(sim.Content), w);
    }

    public static double BombPower(Simulation sim, AirWingState w)
    {
        var t = MilitaryCatalog.For(sim.Content).Air[w.Type];
        return Affairs.Governance.Factor(sim,w.Owner,1) * t.Bombing * Scale(MilitaryParams.For(sim.Content), t, sim.State.Nation(w.Owner), Technology.TechCatalog.For(sim.Content), w);
    }

    public static double SupplyPower(Simulation sim, AirWingState w)
    {
        var t = MilitaryCatalog.For(sim.Content).Air[w.Type];
        return Affairs.Governance.Factor(sim,w.Owner,1) * t.Supply * Scale(MilitaryParams.For(sim.Content), t, sim.State.Nation(w.Owner), Technology.TechCatalog.For(sim.Content), w);
    }

    /// <summary>Anti-air power of an army: its units' anti-air by strength and quality.</summary>
    public static double ArmyAntiAir(Simulation sim, ArmyState a)
    {
        var cat = MilitaryCatalog.For(sim.Content);
        var p = MilitaryParams.For(sim.Content);
        var tc = Technology.TechCatalog.For(sim.Content);
        var n = sim.State.Nation(a.Owner);
        double sum = 0;
        foreach (var u in a.Units)
        {
            var t = cat.Units[u.Type];
            if (t.AntiAir > 0) sum += t.AntiAir * u.Strength * MilitaryModel.Quality(cat, p, tc, t, n);
        }
        return sum;
    }

    /// <summary>Ready (not rebasing) and flying a mission.</summary>
    public static bool Active(GameState s, AirWingState w) => w.Mission != "none" && w.ReadyDay <= Today(s) && w.Size > 0;

    /// <summary>The region a wing operates over now (its mission region, or its army's), 0 if none.</summary>
    public static int OperatingRegion(Simulation sim, AirWingState w)
    {
        if (!Active(sim.State, w)) return 0;
        if (w.Mission == "attach")
        {
            var a = MilitaryModel.Army(sim.State, w.Army);
            return a is null || a.AtSea ? 0 : RegionOf(sim, a.Location);
        }
        return w.Region;
    }

    // ---- Contests (lookups) ----

    private sealed class Lookup
    {
        public readonly Dictionary<long, AirContest> ByKey = new();
    }

    private static readonly ConditionalWeakTable<List<AirContest>, Lookup> Lookups = new();

    private static long Key(int region, int nation) => (long)region * 100000 + nation;

    public static AirContest? Contest(GameState s, int region, int nation)
    {
        var list = s.Military.AirContests;
        if (list.Count == 0) return null;
        Lookup lk;
        lock (Lookups)
            lk = Lookups.GetValue(list, l =>
            {
                var x = new Lookup();
                foreach (var c in l) x.ByKey[Key(c.Region, c.Nation)] = c;
                return x;
            });
        return lk.ByKey.TryGetValue(Key(region, nation), out var c2) ? c2 : null;
    }

    /// <summary>A nation's air superiority over a region (0..1); 0.5 where no air war is fought.</summary>
    public static double Superiority(GameState s, int region, int nation) => Contest(s, region, nation)?.Superiority ?? 0.5;

    /// <summary>The best superiority among a side's nations over a province's region.</summary>
    public static double SideSuperiority(Simulation sim, IEnumerable<int> owners, int province)
    {
        int r = RegionOf(sim, province);
        double best = -1;
        foreach (var o in owners) { var c = Contest(sim.State, r, o); if (c is not null) best = Math.Max(best, c.Superiority); }
        return best < 0 ? 0.5 : best;
    }

    /// <summary>Interdiction (0..max) hitting a nation's armies in a province's region: the strongest of its enemies'.</summary>
    public static double InterdictionOn(Simulation sim, int nation, int province)
    {
        var s = sim.State;
        if (s.Military.AirContests.Count == 0) return 0;
        int r = RegionOf(sim, province);
        double best = 0;
        foreach (var c in s.Military.AirContests)
            if (c.Region == r && c.Interdiction > best && MilitaryModel.AtWar(s, c.Nation, nation)) best = c.Interdiction;
        return best;
    }

    /// <summary>Extra supply limit from our air transports over a province's region.</summary>
    public static double SupplyBonus(Simulation sim, int nation, int province)
    {
        var s = sim.State;
        if (s.Military.AirContests.Count == 0) return 0;
        var c = Contest(s, RegionOf(sim, province), nation);
        if (c is null || c.Supply <= 0) return 0;
        var p = MilitaryParams.For(sim.Content);
        return Math.Min(p.AirSupplyMax, p.AirSupplyBonus * c.Supply);
    }

    /// <summary>
    /// Land battle multiplier for one side from the air: superiority bonus, close air support from its wings over the region (worth less as the
    /// enemy rules the sky) and strikes by drones flying with its armies.
    /// </summary>
    public static double BattleMultiplier(Simulation sim, List<ArmyState> armies, int province, int units)
    {
        var s = sim.State;
        if (s.Military.AirContests.Count == 0 && !armies.Any(a => a.DroneStrike > 0)) return 1;
        var p = MilitaryParams.For(sim.Content);
        var owners = armies.Select(a => a.Owner).Distinct().ToList();
        double sup = SideSuperiority(sim, owners, province);
        double mult = 1 + p.AirSuperiorityBonus * Math.Max(0, sup - 0.5) * 2;
        int r = RegionOf(sim, province);
        double cas = 0;
        foreach (var o in owners) cas += Contest(s, r, o)?.Cas ?? 0;
        double drones = armies.Sum(a => a.DroneStrike);
        double strike = cas + drones;
        if (strike > 0) mult *= 1 + Math.Min(p.AirCasMax, p.AirCasBonus * strike / Math.Max(1, units));
        return mult;
    }

    // ---- Wings: creation, bases, missions ----

    public static AirWingState NewWing(Simulation sim, int owner, int type, int baseProvince, int size = 1)
    {
        var p = MilitaryParams.For(sim.Content);
        var s = sim.State;
        var nm = s.Nation(owner).Military;
        int num = nm.NextWingNumber++;
        var pattern = p.AirWingNames[(num - 1) / 10 % p.AirWingNames.Length];
        var w = new AirWingState
        {
            Id = s.Military.NextWing++, Owner = owner, Type = type, Size = size, Base = baseProvince, Location = baseProvince,
            Name = pattern.Replace("{ord}", MilitaryActions.Ordinal(num)),
        };
        s.Military.AirWings.Add(w);
        MilitaryModel.Touch(s);
        return w;
    }

    public static void RemoveWing(Simulation sim, AirWingState w)
    {
        sim.State.Military.AirWings.Remove(w);
        MilitaryModel.Touch(sim.State);
    }

    public static double WingUpkeep(MilitaryParams p, AirTypeDef t, double costIndex) => p.AirWingUpkeep * t.Upkeep * costIndex;
    public static double BuildCost(MilitaryParams p, AirTypeDef t, double costIndex) => WingUpkeep(p, t, costIndex) * t.BuildCost;
    public static double AirBudget(MilitaryParams p, NationState n) => Math.Max(0, n.Economy.Gdp * n.Economy.Military) * p.AirBudgetShare;

    public static double AirUpkeep(MilitaryCatalog cat, MilitaryParams p, GameState s, NationState n, double costIndex)
    {
        double sum = 0;
        foreach (var w in s.Military.AirWings) if (w.Owner == n.Id) sum += WingUpkeep(p, cat.Air[w.Type], costIndex) * w.Size;
        foreach (var b in n.Military.Hangar) sum += WingUpkeep(p, cat.Air[b.Type], costIndex);
        return sum;
    }

    /// <summary>A province can be an airbase for a nation if it controls it.</summary>
    public static bool CanBase(GameState s, int nation, int province) => province > 0 && province <= s.Provinces.Count && s.Province(province).Controller == nation;

    /// <summary>The base for a mission over a region: the current base if in range, otherwise our nearest province in range; 0 if none.</summary>
    public static int BaseFor(Simulation sim, AirWingState w, int region)
    {
        var s = sim.State;
        var geo = AirGeometry.For(sim.Map);
        var t = MilitaryCatalog.For(sim.Content).Air[w.Type];
        if (CanBase(s, w.Owner, w.Base) && geo.ToRegionKm(sim.Map, w.Base, region) <= t.RangeKm) return w.Base;
        // Our provinces in the region first, then the nearest to its centre.
        foreach (var pid in geo.Provinces[region]) if (s.Province(pid).Controller == w.Owner) return pid;
        int best = 0;
        double bestKm = double.MaxValue;
        foreach (var pr in s.Provinces)
        {
            if (pr.Controller != w.Owner) continue;
            double km = geo.ToCentreKm(sim.Map, pr.Id, region);
            if (km < bestKm) { bestKm = km; best = pr.Id; }
        }
        if (best == 0 || geo.ToRegionKm(sim.Map, best, region) > t.RangeKm) return 0;
        return best;
    }

    public static int RebaseDays(Simulation sim, int from, int to)
    {
        if (from == to || from <= 0 || to <= 0) return 0;
        var p = MilitaryParams.For(sim.Content);
        return (int)Math.Ceiling(Politics.PoliticsModel.DistanceKm(sim.Map, from, to) / Math.Max(1, p.AirRebaseKmDay));
    }

    public static string? MissionProblem(Simulation sim, int nation, int wing, string mission, int region)
    {
        var s = sim.State;
        var w = Wing(s, wing);
        if (w is null || w.Owner != nation) return "Not our air wing.";
        var t = MilitaryCatalog.For(sim.Content).Air[w.Type];
        if (!MissionsFor(t).Contains(mission)) return $"{t.Name} cannot fly {MissionName(mission)}.";
        if (mission == "attach") return "Attach drones to an army instead.";
        if (mission == "none") return null;
        if (region < 1 || region > sim.Map.Regions.Count) return "No such air region.";
        if (BaseFor(sim, w, region) == 0) return $"No airbase of ours within {t.RangeKm:0} km of {sim.Map.Region(region).Name}.";
        return null;
    }

    /// <summary>Sends a wing on a mission over a region, rebasing it if needed (it flies nothing while it rebases). False if out of range.</summary>
    public static bool Assign(Simulation sim, AirWingState w, string mission, int region)
    {
        var s = sim.State;
        if (mission == "none")
        {
            w.Mission = "none"; w.Region = 0; w.Army = 0;
            MilitaryModel.Touch(s);
            return true;
        }
        int b = BaseFor(sim, w, region);
        if (b == 0) return false;
        if (b != w.Base)
        {
            w.ReadyDay = Today(s) + RebaseDays(sim, w.Location > 0 ? w.Location : w.Base, b);
            w.Base = b;
        }
        w.Location = w.Base;
        w.Mission = mission;
        w.Region = region;
        w.Army = 0;
        MilitaryModel.Touch(s);
        return true;
    }

    public static string? AttachProblem(Simulation sim, int nation, int wing, int army)
    {
        var s = sim.State;
        var w = Wing(s, wing);
        if (w is null || w.Owner != nation) return "Not our air wing.";
        if (MilitaryCatalog.For(sim.Content).Air[w.Type].Role != "drone") return "Only drones can fly with an army.";
        var a = MilitaryModel.Army(s, army);
        if (a is null || a.Owner != nation) return "Not our army.";
        if (a.Units.Count == 0) return "The army has no units.";
        if (a.AtSea) return "The army is at sea.";
        return null;
    }

    /// <summary>Drones join an army and fly with it; they reach it after flying from their base.</summary>
    public static void Attach(Simulation sim, AirWingState w, ArmyState a)
    {
        var s = sim.State;
        w.ReadyDay = Today(s) + RebaseDays(sim, w.Location > 0 ? w.Location : w.Base, a.Location);
        w.Mission = "attach";
        w.Army = a.Id;
        w.Region = 0;
        w.Location = a.Location;
        MilitaryModel.Touch(s);
    }

    // ---- Building ----

    public static string? BuildProblem(Simulation sim, int nation, int type, int count)
    {
        var cat = MilitaryCatalog.For(sim.Content);
        var p = MilitaryParams.For(sim.Content);
        var s = sim.State;
        if (!Diplomacy.DiplomacyActions.Valid(s, nation)) return "No such nation.";
        if (type < 0 || type >= cat.Air.Count) return "No such aircraft type.";
        if (count < 1 || count > 20) return "Build between 1 and 20 squadrons at a time.";
        var n = s.Nation(nation);
        if (!CanBase(s, nation, n.Capital)) return "We hold no capital to base aircraft at.";
        var t = cat.Air[type];
        if (n.Military.Manpower < t.Manpower * count) return $"Not enough manpower ({n.Military.Manpower / 1000:0}k of {t.Manpower * count / 1000.0:0.#}k).";
        double cost = BuildCost(p, t, MilitaryModel.EquipmentCostIndex(p, s, n)) * count;
        if (n.Economy.Treasury < cost) return $"Not enough money ({cost:0.0} bn needed).";
        return null;
    }

    public static void Build(Simulation sim, int nation, int type, int count, double? costIndex = null)
    {
        var cat = MilitaryCatalog.For(sim.Content);
        var p = MilitaryParams.For(sim.Content);
        var s = sim.State;
        var n = s.Nation(nation);
        var t = cat.Air[type];
        double ci = costIndex ?? MilitaryModel.EquipmentCostIndex(p, s, n);
        Meridian.Sim.Finance.Ledger.Post(n.Economy, "Aircraft procurement", -(BuildCost(p, t, ci) * count));
        n.Military.Manpower = Math.Max(0, n.Military.Manpower - t.Manpower * count);
        for (int i = 0; i < count; i++)
            n.Military.Hangar.Add(new AirBuildState { Type = type, ReadyDay = Today(s) + (int)Math.Round(t.BuildDays * p.AirBuildDaysFactor) });
        s.EconomyRevision++;
    }

    /// <summary>A new squadron joins a wing of its type at the capital (up to the wing size), or forms a new wing there.</summary>
    public static void AddSquadron(Simulation sim, NationState n, int type)
    {
        var p = MilitaryParams.For(sim.Content);
        var s = sim.State;
        AirWingState? w = null;
        foreach (var x in s.Military.AirWings)
            if (x.Owner == n.Id && x.Type == type && x.Base == n.Capital && x.Mission != "attach" && x.Size < p.AirWingSize) { w = x; break; }
        if (w is null) { NewWing(sim, n.Id, type, n.Capital); return; }
        w.Strength = (w.Strength * w.Size + 1) / (w.Size + 1);
        w.Size++;
        MilitaryModel.Touch(s);
    }

    public static void FinishBuilds(Simulation sim, NationState n)
    {
        int today = Today(sim.State);
        if (!n.Military.Hangar.Any(b => b.ReadyDay <= today)) return;
        if (!CanBase(sim.State, n.Id, n.Capital)) return; // wait until a capital is held again
        var ready = n.Military.Hangar.Where(b => b.ReadyDay <= today).ToList();
        n.Military.Hangar.RemoveAll(b => b.ReadyDay <= today);
        foreach (var b in ready) AddSquadron(sim, n, b.Type);
    }

    // ---- Daily air war ----

    /// <summary>
    /// Daily: drones follow their armies (or are left behind), stranded drones near enemy troops are shot up, wings whose base was lost
    /// fly home, and every region with enemies in the air fights a few rounds. Then superiority, interdiction, close support,
    /// air supply and drone strikes are set for the day.
    /// </summary>
    public static void Daily(Simulation sim)
    {
        var s = sim.State;
        var w = s.Military;
        foreach (var a in w.Armies) a.DroneStrike = 0;
        if (w.AirWings.Count == 0) { if (w.AirContests.Count > 0) w.AirContests = new(); return; }
        var p = MilitaryParams.For(sim.Content);
        var cat = MilitaryCatalog.For(sim.Content);
        int today = Today(s);

        // Bases, transit and drones following their armies.
        foreach (var x in w.AirWings)
        {
            if (!CanBase(s, x.Owner, x.Base))
            {
                var n = s.Nation(x.Owner);
                int home = CanBase(s, x.Owner, n.Capital) ? n.Capital : s.Provinces.FirstOrDefault(pr => pr.Controller == x.Owner)?.Id ?? 0;
                if (home == 0) { x.Size = 0; continue; }
                x.ReadyDay = today + RebaseDays(sim, x.Location > 0 ? x.Location : x.Base, home);
                x.Base = home;
                if (x.Mission != "attach") { x.Mission = "none"; x.Region = 0; }
            }
            if (x.Mission == "attach")
            {
                var a = MilitaryModel.Army(s, x.Army);
                if (a is null || a.Owner != x.Owner || a.Units.Count == 0)
                {
                    // Left behind: the drones fly home, alone, from where the army was.
                    x.Mission = "none"; x.Army = 0;
                    x.ReadyDay = today + Math.Max(1, RebaseDays(sim, x.Location, x.Base));
                }
                else if (!a.AtSea) x.Location = a.Location;
            }
            else if (x.Location != x.Base && x.ReadyDay <= today) x.Location = x.Base;
        }

        // Drones alone in a province with enemy troops are hunted down.
        foreach (var x in w.AirWings)
        {
            if (x.Size == 0 || x.Mission == "attach" || x.Location == x.Base || x.Location <= 0) continue;
            double enemy = 0;
            foreach (var a in MilitaryModel.ArmiesIn(s, x.Location))
                if (a.Units.Count > 0 && MilitaryModel.AtWar(s, a.Owner, x.Owner)) enemy += a.Units.Count;
            if (enemy <= 0) continue;
            double before = x.Strength;
            x.Strength = Math.Max(0, x.Strength - p.AirDroneAloneLoss * Math.Min(2, 0.5 + enemy / 10));
            Lost(sim, x, before - x.Strength);
        }

        // Who is in each region's sky: wings by region, and anti-air from armies.
        var wingsIn = new SortedDictionary<int, List<AirWingState>>();
        foreach (var x in w.AirWings)
        {
            if (x.Size == 0) continue;
            int r = OperatingRegion(sim, x);
            if (r <= 0) continue;
            if (!wingsIn.TryGetValue(r, out var l)) wingsIn[r] = l = new List<AirWingState>();
            l.Add(x);
        }
        var contests = new List<AirContest>();
        if (wingsIn.Count > 0)
        {
            var geo = AirGeometry.For(sim.Map);
            // Anti-air and troops by (region, nation), only for regions with wings.
            var aa = new Dictionary<long, double>();
            var troops = new Dictionary<long, int>();
            foreach (var a in w.Armies)
            {
                if (a.AtSea || a.Units.Count == 0) continue;
                int r = geo.RegionOf[a.Location];
                if (!wingsIn.ContainsKey(r)) continue;
                long k = Key(r, a.Owner);
                aa[k] = aa.GetValueOrDefault(k) + ArmyAntiAir(sim, a);
                troops[k] = troops.GetValueOrDefault(k) + a.Units.Count;
            }
            foreach (var (region, wings) in wingsIn)
                FightRegion(sim, region, wings, aa, troops, contests);
        }
        w.AirWings.RemoveAll(x => x.Size == 0 || x.Strength < p.AirDestroyedStrength);
        w.AirContests = contests;

        // Drone strikes for the armies they fly with.
        foreach (var x in w.AirWings)
        {
            if (x.Mission != "attach" || !Active(s, x)) continue;
            var a = MilitaryModel.Army(s, x.Army);
            if (a is null || a.AtSea) continue;
            double sup = Superiority(s, RegionOf(sim, a.Location), x.Owner);
            a.DroneStrike += GroundPower(sim, x) * Math.Max(p.AirDroneFloor, sup);
            w.DroneDays++;
        }
        MilitaryModel.Touch(s);
    }

    private static void FightRegion(Simulation sim, int region, List<AirWingState> wings, Dictionary<long, double> aa, Dictionary<long, int> troops, List<AirContest> contests)
    {
        var s = sim.State;
        var p = MilitaryParams.For(sim.Content);
        var cat = MilitaryCatalog.For(sim.Content);
        // Nations in this sky: wing owners, plus anyone with anti-air here who is at war with one of them.
        var nations = new SortedSet<int>(wings.Select(x => x.Owner));
        foreach (var (k, v) in aa)
            if (k / 100000 == region && v > 0) nations.Add((int)(k % 100000));
        var list = nations.ToList();
        var air = new Dictionary<int, double>();
        foreach (var n in list) air[n] = 0;
        foreach (var x in wings) air[x.Owner] += AirPower(sim, x) * (x.Mission == "attach" ? p.AirDroneAttachedAir : 1);
        double Total(int n) => air[n] + p.AirAaWeight * aa.GetValueOrDefault(Key(region, n));
        bool fought = false;
        foreach (var n in list)
        {
            bool atWar = MilitaryModel.AtWar(s, n);
            bool hasWings = wings.Any(x => x.Owner == n);
            if (!atWar) continue;
            double own = Total(n), enemy = 0;
            int enemyTroops = 0;
            foreach (var m in list) if (MilitaryModel.AtWar(s, n, m)) enemy += Total(m);
            if (!hasWings && enemy <= 0) continue;
            foreach (var (k, v) in troops)
                if (k / 100000 == region && MilitaryModel.AtWar(s, n, (int)(k % 100000))) enemyTroops += v;
            double sup = own + enemy <= 0 ? 0.5 : own / (own + enemy);
            var c = new AirContest { Region = region, Nation = n, Superiority = sup };
            foreach (var x in wings)
            {
                if (x.Owner != n) continue;
                switch (x.Mission)
                {
                    case "cas": c.Cas += GroundPower(sim, x) * sup; break;
                    case "interdiction":
                        if (enemyTroops > 0) c.Interdiction += p.AirInterdiction * (GroundPower(sim, x) + BombPower(sim, x)) * sup / enemyTroops;
                        break;
                    case "supply": c.Supply += SupplyPower(sim, x) * Math.Max(0.5, sup); break;
                }
            }
            c.Interdiction = Math.Min(p.AirInterdictionMax, c.Interdiction);
            contests.Add(c);
            if (enemy > 0) fought = true;
        }
        if (!fought) return;
        s.Military.AirWarDays++;
        // Combat rounds: every nation's aircraft and anti-air fire on its enemies' wings in this sky.
        for (int r = 0; r < p.AirRounds; r++)
        {
            var fire = new List<(int Nation, double Damage)>();
            foreach (var n in list)
            {
                double d = air[n] * p.AirDamage + aa.GetValueOrDefault(Key(region, n)) * p.AirAaDamage;
                if (d > 0) fire.Add((n, d * s.Rng.NextDouble(1 - p.AirDiceSpread, 1 + p.AirDiceSpread)));
            }
            foreach (var (n, dmg) in fire)
            {
                var targets = wings.Where(x => x.Size > 0 && x.Strength > 0 && MilitaryModel.AtWar(s, n, x.Owner)).ToList();
                if (targets.Count == 0) continue;
                double weight = targets.Sum(x => x.Size * x.Strength);
                foreach (var x in targets)
                {
                    var t = cat.Air[x.Type];
                    double share = dmg * x.Size * x.Strength / weight;
                    double loss = share / (x.Size * t.Defense * Quality(p, Technology.TechCatalog.For(sim.Content), t, s.Nation(x.Owner)));
                    // Drones without fighters of their own, under an enemy sky, are shot out of it.
                    if (t.Role == "drone" && Superiority(contests, region, x.Owner) < 0.5 && !wings.Any(f => f.Owner == x.Owner && cat.Air[f.Type].Role == "fighter"))
                        loss *= p.AirDroneExposed;
                    double before = x.Strength;
                    x.Strength = Math.Max(0, x.Strength - loss);
                    Lost(sim, x, before - x.Strength, n);
                }
            }
        }
    }

    private static double Superiority(List<AirContest> contests, int region, int nation)
    {
        foreach (var c in contests) if (c.Region == region && c.Nation == nation) return c.Superiority;
        return 0.5;
    }

    /// <summary>Records squadron losses; shooting down enemy aircraft adds battle warscore.</summary>
    private static void Lost(Simulation sim, AirWingState x, double strengthLost, int by = 0)
    {
        if (strengthLost <= 0) return;
        var s = sim.State;
        var p = MilitaryParams.For(sim.Content);
        double squadrons = strengthLost * x.Size;
        if (MilitaryCatalog.For(sim.Content).Air[x.Type].Role == "drone") s.Military.DronesLost += squadrons;
        else s.Military.AircraftLost += squadrons;
        if (by == 0) return;
        var war = MilitaryModel.WarBetween(s, by, x.Owner);
        if (war is null) return;
        double score = p.AirShotDownScore * squadrons * (war.Side(by) > 0 ? 1 : -1);
        war.BattleScore = Math.Clamp(war.BattleScore + score, -p.BattleScoreMax, p.BattleScoreMax);
    }

    // ---- Monthly ----

    /// <summary>Funding, repair, strategic bombing and its recovery, and each nation's bombed share.</summary>
    public static void Monthly(Simulation sim)
    {
        var s = sim.State;
        var p = MilitaryParams.For(sim.Content);
        var cat = MilitaryCatalog.For(sim.Content);
        foreach (var n in s.Nations)
        {
            if (!n.Exists) continue;
            var m = n.Military;
            double ci = MilitaryModel.EquipmentCostIndex(p, s, n);
            m.AirBudget = AirBudget(p, n);
            m.AirUpkeep = AirUpkeep(cat, p, s, n, ci);
            m.AirFunding = m.AirUpkeep <= 0 ? 1 : Math.Min(1, m.AirBudget / m.AirUpkeep);
        }
        foreach (var w in s.Military.AirWings)
        {
            double rate = Math.Min(1 - w.Strength, p.AirRepair * s.Nation(w.Owner).Military.AirFunding * (w.Location == w.Base ? 1 : 0.5));
            // Repairs and replacements need spare airframes.
            w.Strength = Math.Min(1, w.Strength + Logistics.LogisticsSystem.ReplaceAir(sim, w, Math.Max(0, rate)));
        }
        Bombing(sim);
    }

    public static void Bombing(Simulation sim)
    {
        var s = sim.State;
        var p = MilitaryParams.For(sim.Content);
        var geo = AirGeometry.For(sim.Map);
        var bombed = new HashSet<int>();
        foreach (var w in s.Military.AirWings)
        {
            if (w.Mission != "bombing" || !Active(s, w) || w.Region <= 0) continue;
            double power = BombPower(sim, w);
            if (power <= 0) continue;
            var targets = geo.Provinces[w.Region].Where(pid => MilitaryModel.AtWar(s, w.Owner, s.Province(pid).Controller)).ToList();
            if (targets.Count == 0) continue;
            double eff = Superiority(s, w.Region, w.Owner);
            double dmg = p.AirBombDamage * power * eff / targets.Count;
            foreach (var pid in targets)
            {
                var pr = s.Province(pid);
                pr.BombDamage = Math.Min(p.AirBombMax, pr.BombDamage + dmg);
                bombed.Add(pid);
            }
        }
        bool changed = bombed.Count > 0;
        foreach (var pr in s.Provinces)
        {
            if (pr.BombDamage <= 0 || bombed.Contains(pr.Id)) continue;
            pr.BombDamage = Math.Max(0, pr.BombDamage - p.AirBombRecovery);
            changed = true;
        }
        if (bombed.Count > 0) s.Military.BombingMonths++;
        if (!changed) { foreach (var n in s.Nations) n.Military.Bombed = 0; return; }
        var gdp = new double[s.Nations.Count + 1];
        var hit = new double[s.Nations.Count + 1];
        foreach (var pr in s.Provinces)
        {
            if (pr.Owner <= 0) continue;
            gdp[pr.Owner] += pr.Gdp;
            hit[pr.Owner] += pr.Gdp * pr.BombDamage;
        }
        foreach (var n in s.Nations) n.Military.Bombed = gdp[n.Id] > 0 ? hit[n.Id] / gdp[n.Id] : 0;
        s.EconomyRevision++;
    }
}
