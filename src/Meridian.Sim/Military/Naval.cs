using Meridian.Sim.World;
using System.Runtime.CompilerServices;
using Meridian.Sim.Map;
using Meridian.Sim.Presentation;

namespace Meridian.Sim.Military;

/// <summary>Shortest sea routes between all sea zones (km between zone centres, canals included). Static per map.</summary>
public sealed class SeaGeometry
{
    private static readonly Meridian.Sim.Core.WeakCache<MapData, SeaGeometry> Cache = new();

    public static SeaGeometry For(MapData map)
    {
        return Cache.Get(map, m => new SeaGeometry(m));
    }

    /// <summary>Zone count; zone ids are 1..Zones.</summary>
    public int Zones { get; }
    private readonly double[] _dist;
    private readonly int[] _prev;
    private readonly List<int>[] _adj;

    public double Km(int a, int b) => a == b ? 0 : _dist[(a - 1) * Zones + (b - 1)];

    public IReadOnlyList<int> Adjacent(int zone) => _adj[zone - 1];

    /// <summary>Zones to sail through from a to b, excluding a and including b; null if unreachable.</summary>
    public List<int>? Route(int a, int b)
    {
        if (a == b) return new List<int>();
        if (double.IsInfinity(Km(a, b))) return null;
        var path = new List<int>();
        for (int x = b; x != a; x = _prev[(a - 1) * Zones + (x - 1)]) path.Add(x);
        path.Reverse();
        return path;
    }

    public static double ZoneKm(MapData map, int a, int b)
    {
        var za = map.SeaZone(a);
        var zb = map.SeaZone(b);
        double r = Math.PI / 180;
        double dLat = (zb.Lat - za.Lat) * r, dLon = (zb.Lon - za.Lon) * r;
        double h = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) + Math.Cos(za.Lat * r) * Math.Cos(zb.Lat * r) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return Math.Max(50, 2 * 6371 * Math.Asin(Math.Min(1, Math.Sqrt(h))));
    }

    private SeaGeometry(MapData map)
    {
        int n = map.SeaZones.Count;
        Zones = n;
        _adj = new List<int>[n];
        for (int i = 0; i < n; i++) _adj[i] = new List<int>(map.SeaZones[i].Neighbors);
        foreach (var c in map.Chokepoints)
            foreach (var link in c.Links)
                if (link.Count == 2 && link[0] >= 1 && link[1] >= 1 && link[0] <= n && link[1] <= n)
                {
                    if (!_adj[link[0] - 1].Contains(link[1])) _adj[link[0] - 1].Add(link[1]);
                    if (!_adj[link[1] - 1].Contains(link[0])) _adj[link[1] - 1].Add(link[0]);
                }
        foreach (var l in _adj) l.Sort();
        _dist = new double[n * n];
        _prev = new int[n * n];
        Array.Fill(_dist, double.PositiveInfinity);
        var edge = new Dictionary<long, double>();
        double E(int a, int b)
        {
            long k = (long)Math.Min(a, b) * 100000 + Math.Max(a, b);
            if (!edge.TryGetValue(k, out var v)) edge[k] = v = ZoneKm(map, a, b);
            return v;
        }
        var q = new PriorityQueue<int, (double, int)>();
        for (int src = 1; src <= n; src++)
        {
            int row = (src - 1) * n;
            _dist[row + src - 1] = 0;
            q.Clear();
            q.Enqueue(src, (0, src));
            while (q.TryDequeue(out var cur, out var pri))
            {
                if (pri.Item1 > _dist[row + cur - 1]) continue;
                foreach (var nb in _adj[cur - 1])
                {
                    double nd = pri.Item1 + E(cur, nb);
                    if (nd >= _dist[row + nb - 1]) continue;
                    _dist[row + nb - 1] = nd;
                    _prev[row + nb - 1] = cur;
                    q.Enqueue(nb, (nd, nb));
                }
            }
        }
    }
}

/// <summary>
/// Naval war: fleets of ships sail between sea zones, fight when enemies share a zone (several rounds a day; the weaker side
/// retreats home), blockade enemy ports and chokepoints (cutting trade and port output), carry armies across the sea and
/// support battles on nearby coasts with carrier aircraft.
/// </summary>
public static class Naval
{
    private static int Today(GameState s) => s.Clock.Date.DayNumber;

    // ---- Lookups ----

    public static FleetState? Fleet(GameState s, int id) => MilitaryModel.Index(s).Fleets.TryGetValue(id, out var f) ? f : null;
    public static IReadOnlyList<FleetState> FleetsIn(GameState s, int zone) => zone >= 1 && zone < MilitaryModel.Index(s).ByZone.Length ? MilitaryModel.Index(s).ByZone[zone] : Array.Empty<FleetState>();

    /// <summary>The sea zone where a nation's new ships gather: next to the capital, else next to its coastal province nearest the capital; 0 if landlocked.</summary>
    public static int HomeZone(Simulation sim, NationState n)
    {
        var s = sim.State;
        var map = sim.Map;
        if (n.Capital > 0 && s.Province(n.Capital).Owner == n.Id)
        {
            var cap = map.Province(n.Capital);
            if (cap.SeaNeighbors.Count > 0) return cap.SeaNeighbors.Min();
        }
        int best = 0;
        double bestKm = double.MaxValue;
        foreach (var pr in s.Provinces)
        {
            if (pr.Owner != n.Id) continue;
            var d = map.Province(pr.Id);
            if (d.SeaNeighbors.Count == 0) continue;
            double km = n.Capital > 0 ? Politics.PoliticsModel.DistanceKm(map, n.Capital, pr.Id) : 0;
            if (km < bestKm) { bestKm = km; best = d.SeaNeighbors.Min(); }
        }
        return best;
    }

    public static double ShipQuality(MilitaryParams p, Technology.TechCatalog tc, ShipTypeDef t, NationState n)
        => (1 + t.Generations[Generation(t, n)].Bonus) * MilitaryModel.TechQuality(p, tc, n);

    public static int Generation(ShipTypeDef t, NationState n)
    {
        int best = 0;
        for (int i = 1; i < t.Generations.Count; i++)
        {
            int tech = t.Generations[i].Tech;
            if (tech >= 0 && tech < n.Tech.Known.Length && n.Tech.Known[tech] && t.Generations[i].Bonus >= t.Generations[best].Bonus) best = i;
        }
        return best;
    }

    /// <summary>Fighting value of a fleet (attack, defence and air, by strength and quality); transports count for nothing.</summary>
    public static double FleetPower(Simulation sim, FleetState f)
    {
        var cat = MilitaryCatalog.For(sim.Content);
        var p = MilitaryParams.For(sim.Content);
        var tc = Technology.TechCatalog.For(sim.Content);
        var n = sim.State.Nation(f.Owner);
        double sum = 0;
        foreach (var sh in f.Ships)
        {
            var t = cat.Ships[sh.Type];
            if (t.Attack <= 0 && t.Air <= 0) continue;
            sum += ((t.Attack + t.Defense) / 2 + p.NavalAirWeight * t.Air) * ShipQuality(p, tc, t, n) * sh.Strength;
        }
        return sum * Affairs.Governance.Factor(sim,f.Owner,2);
    }

    /// <summary>How hard a fleet can blockade: the blockade value of its ships by strength.</summary>
    public static double BlockadePower(MilitaryCatalog cat, FleetState f)
    {
        double sum = 0;
        foreach (var sh in f.Ships) sum += cat.Ships[sh.Type].Blockade * sh.Strength;
        return sum;
    }

    public static double CarrierAir(Simulation sim, FleetState f)
    {
        var cat = MilitaryCatalog.For(sim.Content);
        var p = MilitaryParams.For(sim.Content);
        var tc = Technology.TechCatalog.For(sim.Content);
        var n = sim.State.Nation(f.Owner);
        double sum = 0;
        foreach (var sh in f.Ships)
        {
            var t = cat.Ships[sh.Type];
            if (t.Air > 0) sum += t.Air * ShipQuality(p, tc, t, n) * sh.Strength;
        }
        return sum;
    }

    /// <summary>Army units the nation can carry at sea at once (transports at half strength or better).</summary>
    public static int Capacity(Simulation sim, int nation)
    {
        var cat = MilitaryCatalog.For(sim.Content);
        int cap = 0;
        foreach (var f in sim.State.Military.Fleets)
            if (f.Owner == nation) foreach (var sh in f.Ships) if (sh.Strength >= 0.5) cap += cat.Ships[sh.Type].Capacity;
        return cap;
    }

    public static int CapacityUsed(GameState s, int nation)
    {
        int used = 0;
        foreach (var a in s.Military.Armies) if (a.Owner == nation && a.AtSea) used += a.Units.Count;
        return used;
    }

    public static int FreeCapacity(Simulation sim, int nation) => Capacity(sim, nation) - CapacityUsed(sim.State, nation);

    /// <summary>Is there an armed fleet of this nation or its side (at war with the enemy) in the zone, and none hostile?</summary>
    public static bool Armed(MilitaryCatalog cat, FleetState f) => !f.Retreating && f.Ships.Any(sh => cat.Ships[sh.Type].Attack > 0);

    /// <summary>An enemy armed fleet holds the zone against this nation, with none of ours or our side's to contest it.</summary>
    public static bool EnemyHolds(Simulation sim, int nation, int zone)
    {
        var s = sim.State;
        var cat = MilitaryCatalog.For(sim.Content);
        bool enemy = false;
        foreach (var f in FleetsIn(s, zone))
        {
            if (!Armed(cat, f)) continue;
            if (f.Owner == nation || MilitaryModel.CoBelligerents(s, f.Owner, nation)) return false;
            if (MilitaryModel.AtWar(s, nation, f.Owner)) enemy = true;
        }
        return enemy;
    }

    // ---- Sea legs for armies ----

    /// <summary>Sea distance in km between two coastal provinces (best pair of their sea zones); +inf if none.</summary>
    public static (double Km, int From, int To) LegKm(Simulation sim, int fromProvince, int toProvince)
    {
        var geo = SeaGeometry.For(sim.Map);
        var a = sim.Map.Province(fromProvince).SeaNeighbors;
        var b = sim.Map.Province(toProvince).SeaNeighbors;
        double best = double.PositiveInfinity;
        int fa = 0, fb = 0;
        foreach (var x in a)
            foreach (var y in b)
            {
                double km = geo.Km(x, y);
                if (km < best) { best = km; fa = x; fb = y; }
            }
        return (best + 50, fa, fb);
    }

    /// <summary>Zones an army sails through on a sea leg (the first is where it embarks).</summary>
    public static List<int> LegZones(Simulation sim, int fromProvince, int toProvince)
    {
        var (_, za, zb) = LegKm(sim, fromProvince, toProvince);
        var list = new List<int> { za };
        var r = SeaGeometry.For(sim.Map).Route(za, zb);
        if (r is not null) list.AddRange(r);
        return list;
    }

    /// <summary>
    /// A route for an army that may cross the sea: the land route if there is one; otherwise march to the best port, sail
    /// (a negative path step) and march on. Null if there is no way or too few transports.
    /// </summary>
    public static List<int>? Route(Simulation sim, ArmyState a, int to)
    {
        var land = MilitaryModel.Path(sim, a.Owner, a.Location, to);
        if (land is not null) return land;
        var map = sim.Map;
        var s = sim.State;
        var p = MilitaryParams.For(sim.Content);
        if (!MilitaryModel.CanEnter(s, a.Owner, to)) return null;
        if (FreeCapacity(sim, a.Owner) < Math.Max(1, a.Units.Count)) return null;
        var embark = CoastsNear(sim, a.Owner, a.Location, p.NavalLandingCandidates);
        var land2 = CoastsNear(sim, a.Owner, to, p.NavalLandingCandidates);
        if (embark.Count == 0 || land2.Count == 0) return null;
        double best = double.MaxValue;
        (int E, int L) pick = (0, 0);
        foreach (var (e, de) in embark)
            foreach (var (l, dl) in land2)
            {
                if (e == l) continue;
                var (km, _, _) = LegKm(sim, e, l);
                if (double.IsInfinity(km)) continue;
                double days = de + dl + km / p.NavalTransportSpeedKm;
                if (days < best) { best = days; pick = (e, l); }
            }
        if (pick.E == 0) return null;
        var first = pick.E == a.Location ? new List<int>() : MilitaryModel.Path(sim, a.Owner, a.Location, pick.E);
        var last = pick.L == to ? new List<int>() : MilitaryModel.Path(sim, a.Owner, pick.L, to);
        if (first is null || last is null) return null;
        var path = new List<int>(first) { -pick.L };
        path.AddRange(last);
        return path;
    }

    /// <summary>The nearest coastal provinces (by land steps, in days) the nation may enter around a province, itself included.</summary>
    private static List<(int Province, double Days)> CoastsNear(Simulation sim, int nation, int start, int count)
    {
        var map = sim.Map;
        var s = sim.State;
        var found = new List<(int, double)>();
        var seen = new HashSet<int> { start };
        var q = new Queue<(int P, int D)>();
        q.Enqueue((start, 0));
        int visited = 0;
        while (q.Count > 0 && found.Count < count && visited++ < 400)
        {
            var (cur, d) = q.Dequeue();
            if (map.Province(cur).SeaNeighbors.Count > 0) found.Add((cur, d * 4.0));
            foreach (var nb in MilitaryModel.Neighbours(map, cur))
            {
                if (!seen.Add(nb) || !MilitaryModel.CanEnter(s, nation, nb)) continue;
                q.Enqueue((nb, d + 1));
            }
        }
        return found;
    }

    // ---- Fleets ----

    public static FleetState NewFleet(Simulation sim, int owner, int zone)
    {
        var p = MilitaryParams.For(sim.Content);
        var s = sim.State;
        var nm = s.Nation(owner).Military;
        int num = nm.NextFleetNumber++;
        var pattern = p.NavalFleetNames[(num - 1) / 10 % p.NavalFleetNames.Length];
        var f = new FleetState { Id = s.Military.NextFleet++, Owner = owner, Location = zone, Name = pattern.Replace("{ord}", MilitaryActions.Ordinal(num)) };
        s.Military.Fleets.Add(f);
        MilitaryModel.Touch(s);
        return f;
    }

    public static ShipState NewShip(Simulation sim, int type) => new() { Id = sim.State.Military.NextShip++, Type = type, Strength = 1 };

    /// <summary>A fleet of ours standing at home to receive new ships, or a new one.</summary>
    public static FleetState? HomeFleet(Simulation sim, NationState n)
    {
        int home = HomeZone(sim, n);
        if (home == 0) return null;
        var f = sim.State.Military.Fleets.FirstOrDefault(x => x.Owner == n.Id && x.Location == home && x.Path.Count == 0 && !x.Retreating);
        return f ?? NewFleet(sim, n.Id, home);
    }

    public static double ShipUpkeep(MilitaryParams p, ShipTypeDef t, double costIndex) => p.NavalShipUpkeep * t.Upkeep * costIndex;
    public static double BuildCost(MilitaryParams p, ShipTypeDef t, double costIndex) => ShipUpkeep(p, t, costIndex) * t.BuildCost;

    /// <summary>Yearly naval budget (billions): the naval share of military spending. Landlocked nations have none.</summary>
    public static double NavyBudget(MilitaryParams p, NationState n) => Math.Max(0, n.Economy.Gdp * n.Economy.Military) * p.NavalBudgetShare;

    public static double NavyUpkeep(MilitaryCatalog cat, MilitaryParams p, GameState s, NationState n, double costIndex)
    {
        double sum = 0;
        foreach (var f in s.Military.Fleets)
            if (f.Owner == n.Id) foreach (var sh in f.Ships) sum += ShipUpkeep(p, cat.Ships[sh.Type], costIndex);
        foreach (var b in n.Military.Shipyard) sum += ShipUpkeep(p, cat.Ships[b.Type], costIndex);
        return sum;
    }

    public static string? BuildProblem(Simulation sim, int nation, int type, int count)
    {
        var cat = MilitaryCatalog.For(sim.Content);
        var p = MilitaryParams.For(sim.Content);
        var s = sim.State;
        if (!Diplomacy.DiplomacyActions.Valid(s, nation)) return "No such nation.";
        if (type < 0 || type >= cat.Ships.Count) return "No such ship type.";
        if (count < 1 || count > 20) return "Build between 1 and 20 ships at a time.";
        var n = s.Nation(nation);
        if (HomeZone(sim, n) == 0) return "We have no coast.";
        var t = cat.Ships[type];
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
        var t = cat.Ships[type];
        double ci = costIndex ?? MilitaryModel.EquipmentCostIndex(p, s, n);
        Meridian.Sim.Finance.Ledger.Post(n.Economy, "Shipbuilding", -(BuildCost(p, t, ci) * count));
        n.Military.Manpower = Math.Max(0, n.Military.Manpower - t.Manpower * count);
        for (int i = 0; i < count; i++)
            n.Military.Shipyard.Add(new ShipBuildState { Type = type, ReadyDay = Today(s) + (int)Math.Round(t.BuildDays * p.NavalBuildDaysFactor) });
        s.EconomyRevision++;
    }

    /// <summary>Finished ships join the fleet at home.</summary>
    public static void FinishBuilds(Simulation sim, NationState n)
    {
        int today = Today(sim.State);
        if (!n.Military.Shipyard.Any(b => b.ReadyDay <= today)) return;
        var f = HomeFleet(sim, n);
        if (f is null) { n.Military.Shipyard.Clear(); return; } // the coast was lost
        var ready = n.Military.Shipyard.Where(b => b.ReadyDay <= today).ToList();
        n.Military.Shipyard.RemoveAll(b => b.ReadyDay <= today);
        foreach (var b in ready) f.Ships.Add(NewShip(sim, b.Type));
        MilitaryModel.Touch(sim.State);
    }

    public static double SpeedKm(Simulation sim, FleetState f)
    {
        var cat = MilitaryCatalog.For(sim.Content);
        return f.Ships.Count == 0 ? 500 : f.Ships.Min(sh => cat.Ships[sh.Type].SpeedKm);
    }

    public static string? MoveProblem(Simulation sim, int nation, int fleet, int zone)
    {
        var s = sim.State;
        var f = Fleet(s, fleet);
        if (f is null || f.Owner != nation) return "Not our fleet.";
        if (zone < 1 || zone > sim.Map.SeaZones.Count) return "No such sea zone.";
        if (f.Retreating) return "The fleet is retreating.";
        if (zone != f.Location && SeaGeometry.For(sim.Map).Route(f.Location, zone) is null) return "No sea route there.";
        return null;
    }

    public static void Move(Simulation sim, FleetState f, int zone)
    {
        var r = SeaGeometry.For(sim.Map).Route(f.Location, zone) ?? new List<int>();
        if (f.Path.Count == 0 || r.Count == 0 || f.Path[0] != r[0]) f.Progress = 0;
        f.Path = r;
        MilitaryModel.Touch(sim.State);
    }

    public static void MoveFleets(Simulation sim)
    {
        var s = sim.State;
        var geo = SeaGeometry.For(sim.Map);
        foreach (var f in s.Military.Fleets)
        {
            if (f.Path.Count == 0) continue;
            int next = f.Path[0];
            f.Progress += SpeedKm(sim, f);
            if (f.Progress < SeaGeometry.ZoneKm(sim.Map, f.Location, next)) continue;
            f.Location = next;
            f.Path.RemoveAt(0);
            f.Progress = 0;
            if (f.Path.Count == 0) f.Retreating = false;
            MilitaryModel.Touch(s);
        }
    }

    // ---- Battles ----

    /// <summary>Enemy fleets that share a zone fight several rounds a day; a side that falls below the retreat ratio sails home.</summary>
    public static void Battles(Simulation sim)
    {
        var s = sim.State;
        var w = s.Military;
        if (w.Wars.Count == 0 || w.Fleets.Count < 2) return;
        var cat = MilitaryCatalog.For(sim.Content);
        var p = MilitaryParams.For(sim.Content);
        var tc = Technology.TechCatalog.For(sim.Content);
        var byZone = new SortedDictionary<int, List<FleetState>>();
        foreach (var f in w.Fleets)
        {
            if (f.Retreating || f.Ships.Count == 0) continue;
            if (!byZone.TryGetValue(f.Location, out var l)) byZone[f.Location] = l = new List<FleetState>();
            l.Add(f);
        }
        foreach (var (zone, fleets) in byZone)
        {
            if (fleets.Count < 2) continue;
            WarState? war = null;
            foreach (var x in fleets)
            {
                foreach (var y in fleets)
                    if (x.Owner < y.Owner && MilitaryModel.AtWar(s, x.Owner, y.Owner)) { war = MilitaryModel.WarBetween(s, x.Owner, y.Owner); break; }
                if (war is not null) break;
            }
            if (war is null) continue;
            var atk = fleets.Where(f => war.Side(f.Owner) == 1).OrderBy(f => f.Id).ToList();
            var def = fleets.Where(f => war.Side(f.Owner) == -1).OrderBy(f => f.Id).ToList();
            if (atk.Count == 0 || def.Count == 0) continue;
            Fight(sim, war, zone, atk, def);
        }
    }

    private static (double Attack, double Power) SideFire(Simulation sim, List<FleetState> side)
    {
        var cat = MilitaryCatalog.For(sim.Content);
        var p = MilitaryParams.For(sim.Content);
        var tc = Technology.TechCatalog.For(sim.Content);
        double fire = 0, power = 0;
        foreach (var f in side)
        {
            var n = sim.State.Nation(f.Owner);
            foreach (var sh in f.Ships)
            {
                var t = cat.Ships[sh.Type];
                double q = ShipQuality(p, tc, t, n) * sh.Strength * Affairs.Governance.Factor(sim,f.Owner,2);
                fire += (t.Attack + p.NavalAirWeight * t.Air) * q;
                if (t.Attack > 0 || t.Air > 0) power += ((t.Attack + t.Defense) / 2 + p.NavalAirWeight * t.Air) * q;
            }
        }
        return (fire, power);
    }

    private static int Damage(Simulation sim, List<FleetState> side, double dmg)
    {
        var cat = MilitaryCatalog.For(sim.Content);
        var p = MilitaryParams.For(sim.Content);
        var tc = Technology.TechCatalog.For(sim.Content);
        double weights = 0;
        foreach (var f in side) foreach (var sh in f.Ships) weights += sh.Strength * (cat.Ships[sh.Type].Role == "submarine" ? p.NavalSubEvasion : 1);
        if (weights <= 0) return 0;
        foreach (var f in side)
        {
            var n = sim.State.Nation(f.Owner);
            foreach (var sh in f.Ships)
            {
                var t = cat.Ships[sh.Type];
                double share = sh.Strength * (t.Role == "submarine" ? p.NavalSubEvasion : 1) / weights;
                sh.Strength -= dmg * share / Math.Max(0.1, t.Defense * ShipQuality(p, tc, t, n));
            }
        }
        int sunk = 0;
        foreach (var f in side) sunk += f.Ships.RemoveAll(sh => sh.Strength < p.NavalSinkStrength);
        return sunk;
    }

    private static void Fight(Simulation sim, WarState war, int zone, List<FleetState> atk, List<FleetState> def)
    {
        var s = sim.State;
        var p = MilitaryParams.For(sim.Content);
        int sunkA = 0, sunkD = 0;
        for (int r = 0; r < p.NavalBattleRounds; r++)
        {
            var (fa, _) = SideFire(sim, atk);
            var (fd, _) = SideFire(sim, def);
            double da = fa * p.NavalDamage * s.Rng.NextDouble(1 - p.NavalDiceSpread, 1 + p.NavalDiceSpread);
            double dd = fd * p.NavalDamage * s.Rng.NextDouble(1 - p.NavalDiceSpread, 1 + p.NavalDiceSpread);
            sunkD += Damage(sim, def, da);
            sunkA += Damage(sim, atk, dd);
        }
        var (_, pa) = SideFire(sim, atk);
        var (_, pd) = SideFire(sim, def);
        w(s).NavalBattleDays++;
        w(s).ShipsSunk += sunkA + sunkD;
        string zn = sim.Map.SeaZone(zone).Name;
        if (sunkA + sunkD > 0)
        {
            double score = Math.Min(p.NavalScoreMax, p.NavalSinkScore * Math.Abs(sunkD - sunkA));
            war.BattleScore = Math.Clamp(war.BattleScore + (sunkD >= sunkA ? score : -score), -p.BattleScoreMax, p.BattleScoreMax);
            MilitaryActions.Log(sim, "naval", atk[0].Owner, def[0].Owner,
                $"Sea battle in the {zn}: {s.Nation(atk[0].Owner).Name} loses {Plural(sunkA)}, {s.Nation(def[0].Owner).Name} {Plural(sunkD)}.");
        }
        bool atkBeaten = pa < p.NavalRetreatRatio * pd;
        bool defBeaten = pd < p.NavalRetreatRatio * pa;
        if (atkBeaten) Retreat(sim, atk, zn);
        else if (defBeaten) Retreat(sim, def, zn);
        foreach (var f in atk.Concat(def).Where(f => f.Ships.Count == 0).ToList()) RemoveFleet(sim, f);
        MilitaryModel.Touch(s);
    }

    private static MilitaryWorld w(GameState s) => s.Military;
    private static string Plural(int n) => n == 1 ? "1 ship" : $"{n} ships";

    private static void Retreat(Simulation sim, List<FleetState> side, string zoneName)
    {
        foreach (var f in side)
        {
            if (f.Ships.Count == 0) continue;
            int home = HomeZone(sim, sim.State.Nation(f.Owner));
            var r = home == 0 ? null : SeaGeometry.For(sim.Map).Route(f.Location, home);
            f.Path = r ?? new List<int>();
            f.Progress = 0;
            f.Retreating = f.Path.Count > 0;
        }
    }

    public static FleetState? Split(Simulation sim, FleetState f)
    {
        if (f.Ships.Count < 2) return null;
        var g = NewFleet(sim, f.Owner, f.Location);
        var move = f.Ships.Where((_, i) => i % 2 == 1).ToList();
        foreach (var sh in move) { f.Ships.Remove(sh); g.Ships.Add(sh); }
        g.Path = new List<int>(f.Path);
        g.Progress = f.Progress;
        MilitaryModel.Touch(sim.State);
        return g;
    }

    public static List<FleetState> MergeCandidates(GameState s, FleetState f)
        => s.Military.Fleets.Where(x => x.Id != f.Id && x.Owner == f.Owner && x.Location == f.Location && x.Path.Count == 0 && !x.Retreating).OrderBy(x => x.Id).ToList();

    public static void Merge(Simulation sim, FleetState f)
    {
        foreach (var x in MergeCandidates(sim.State, f))
        {
            f.Ships.AddRange(x.Ships);
            x.Ships.Clear();
            RemoveFleet(sim, x);
        }
        MilitaryModel.Touch(sim.State);
    }

    public static void RemoveFleet(Simulation sim, FleetState f)
    {
        sim.State.Military.Fleets.Remove(f);
        MilitaryModel.Touch(sim.State);
    }

    // ---- Monthly: funding, repair, blockades ----

    public static void Monthly(Simulation sim)
    {
        var s = sim.State;
        var cat = MilitaryCatalog.For(sim.Content);
        var p = MilitaryParams.For(sim.Content);
        double wpc = MilitaryModel.WorldPerCapita(s);
        foreach (var n in s.Nations)
        {
            if (!n.Exists) continue;
            var m = n.Military;
            double ci = MilitaryModel.EquipmentCostIndex(p, s, n, wpc);
            m.NavyBudget = NavyBudget(p, n);
            m.NavyUpkeep = NavyUpkeep(cat, p, s, n, ci);
            m.NavyFunding = m.NavyUpkeep > 0 ? Math.Min(1, m.NavyBudget / m.NavyUpkeep) : 1;
        }
        // Repair: fast in home waters (a zone on our own coast), slow elsewhere; scaled by funding.
        var geoHome = new Dictionary<int, HashSet<int>>();
        foreach (var f in s.Military.Fleets)
        {
            var n = s.Nation(f.Owner);
            bool home = sim.Map.SeaZone(f.Location).CoastalProvinces.Any(x => s.Province(x).Controller == f.Owner);
            double rate = (home ? p.NavalRepairHome : p.NavalRepairAway) * n.Military.NavyFunding;
            foreach (var sh in f.Ships) sh.Strength = Math.Min(1, sh.Strength + rate);
        }
        Blockades(sim);
    }

    /// <summary>
    /// Ports next to a zone held by an enemy fleet strong enough to blockade are blockaded; each nation's blockade share is the
    /// GDP share of its coastal provinces that are. Chokepoint zones held by a fleet close the chokepoint to its enemies.
    /// </summary>
    public static void Blockades(Simulation sim)
    {
        var s = sim.State;
        var map = sim.Map;
        var cat = MilitaryCatalog.For(sim.Content);
        var p = MilitaryParams.For(sim.Content);
        var blockaded = new SortedSet<int>();
        var blocks = new List<ChokepointBlock>();
        if (s.Military.Wars.Count > 0)
        {
            var zones = s.Military.Fleets.Where(f => !f.Retreating && f.Path.Count == 0).Select(f => f.Location).Distinct().OrderBy(z => z).ToList();
            foreach (int z in zones)
            {
                var here = FleetsIn(s, z);
                // Blockade power by owner.
                var power = new SortedDictionary<int, double>();
                foreach (var f in here) if (!f.Retreating && f.Path.Count == 0) power[f.Owner] = power.GetValueOrDefault(f.Owner) + BlockadePower(cat, f);
                foreach (var (owner, pw) in power)
                {
                    if (pw < p.NavalBlockadeMinPower) continue;
                    // Contested by an armed enemy fleet in the zone: nobody blockades.
                    if (here.Any(f => Armed(cat, f) && MilitaryModel.AtWar(s, owner, f.Owner))) continue;
                    foreach (int prov in map.SeaZone(z).CoastalProvinces)
                    {
                        var pr = s.Province(prov);
                        if (pr.Owner == 0 || !MilitaryModel.AtWar(s, owner, pr.Controller)) continue;
                        if (here.Any(f => Armed(cat, f) && (f.Owner == pr.Controller || MilitaryModel.CoBelligerents(s, f.Owner, pr.Controller)))) continue;
                        blockaded.Add(prov);
                    }
                    var choke = map.SeaZone(z).Chokepoint;
                    if (choke is not null)
                    {
                        int ci = -1;
                        for (int i = 0; i < map.Chokepoints.Count; i++) if (map.Chokepoints[i].Id == choke) { ci = i; break; }
                        if (ci >= 0 && !blocks.Any(b => b.Chokepoint == ci && b.Nation == owner)) blocks.Add(new ChokepointBlock { Chokepoint = ci, Nation = owner });
                    }
                }
            }
        }
        var old = s.Military.Blockaded;
        bool changed = old.Count != blockaded.Count || !old.SequenceEqual(blockaded);
        s.Military.Blockaded = blockaded.ToList();
        s.Military.ChokepointBlocks = blocks;
        // Shares by GDP of coastal provinces.
        var coast = new double[s.Nations.Count + 1];
        var hit = new double[s.Nations.Count + 1];
        foreach (var pr in s.Provinces)
        {
            if (pr.Owner == 0 || map.Province(pr.Id).SeaNeighbors.Count == 0) continue;
            coast[pr.Owner] += Math.Max(0, pr.Gdp);
            pr.Blockaded = false;
        }
        foreach (int prov in blockaded)
        {
            var pr = s.Province(prov);
            pr.Blockaded = true;
            hit[pr.Owner] += Math.Max(0, pr.Gdp);
        }
        foreach (var n in s.Nations) n.Military.Blockade = coast[n.Id] > 0 ? Math.Clamp(hit[n.Id] / coast[n.Id], 0, 1) : 0;
        if (blockaded.Count > 0) s.Military.BlockadeMonths++;
        if (changed) s.EconomyRevision++;
    }

    /// <summary>For trade: nations each nation may not trade through, by chokepoint bit (a blocker at war with it holds it).</summary>
    public static int[] ChokepointMasks(GameState s)
    {
        var masks = new int[s.Nations.Count];
        foreach (var b in s.Military.ChokepointBlocks)
            for (int i = 0; i < masks.Length; i++)
                if (MilitaryModel.AtWar(s, i + 1, b.Nation)) masks[i] |= 1 << b.Chokepoint;
        return masks;
    }

    /// <summary>Carrier air over a coastal province for a side: carriers of these nations in adjacent zones.</summary>
    public static double AirSupport(Simulation sim, IEnumerable<int> owners, int province)
    {
        var s = sim.State;
        if (s.Military.Fleets.Count == 0) return 0;
        var set = owners.ToHashSet();
        double air = 0;
        foreach (int z in sim.Map.Province(province).SeaNeighbors)
            foreach (var f in FleetsIn(s, z))
                if (!f.Retreating && set.Contains(f.Owner)) air += CarrierAir(sim, f);
        return air;
    }
}
