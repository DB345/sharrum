using Meridian.Sim.Map;

namespace Meridian.Sim.Military;

/// <summary>
/// Supply lines, set daily for every army on land: the fewest-step route from the army back to a depot (a province of its side that is
/// held by its owner), through provinces its side holds and through sea zones. Each step loses a little; an enemy army on or beside a
/// land step, enemy air interdiction over it, or an armed enemy fleet in a sea zone raids it. No route within reach cuts the army off.
/// The resulting quality (0..1) drives supply attrition, combat power and how many recruits reach the army.
/// </summary>
public static class SupplyLines
{
    public static void Daily(Simulation sim)
    {
        var s = sim.State;
        if (s.Military.Armies.Count == 0) return;
        var p = MilitaryParams.For(sim.Content);
        var cat = MilitaryCatalog.For(sim.Content);
        var map = sim.Map;
        // Armed fleets per zone, built once.
        var fleets = new Dictionary<int, List<int>>();
        foreach (var f in s.Military.Fleets)
            if (Naval.Armed(cat, f)) { if (!fleets.TryGetValue(f.Location, out var l)) fleets[f.Location] = l = new List<int>(); if (!l.Contains(f.Owner)) l.Add(f.Owner); }
        // Same owner and location share one route.
        var memo = new Dictionary<(int, int), (double Q, List<int> Route, List<int> Raided)>();
        // Formations supplied across the sea share their nation's sea lift (merchant ships, ports and transports).
        var overseas = new SortedDictionary<int, double>();
        foreach (var a in s.Military.Armies)
        {
            if (a.AtSea || a.Units.Count == 0) continue;
            var key = (a.Owner, a.Location);
            if (!memo.TryGetValue(key, out var r)) memo[key] = r = Trace(sim, p, map, fleets, a.Owner, a.Location);
            if (r.Route.Any(x => x < 0)) overseas[a.Owner] = overseas.GetValueOrDefault(a.Owner) + a.Units.Count;
        }
        var lift = new Dictionary<int, double>();
        bool logistics = Logistics.LogisticsSystem.Active(sim);
        foreach (var (owner, demand) in overseas)
        {
            double cap = logistics ? Logistics.LogisticsSystem.Lift(sim, owner) : double.PositiveInfinity;
            lift[owner] = logistics ? Logistics.LogisticsSystem.OverseasFactor(Logistics.LogisticsCatalog.For(sim.Content).Rules, cap, demand) : 1;
            if (logistics && Logistics.LogisticsSystem.Get(sim, owner) is { } l) { l.Lift = cap; l.Overseas = demand; }
        }
        bool changed = false;
        foreach (var a in s.Military.Armies)
        {
            if (a.AtSea || a.Units.Count == 0) { changed |= Set(a, 1, new List<int>(), new List<int>()); continue; }
            var r = memo[(a.Owner, a.Location)];
            double q = r.Route.Any(x => x < 0) ? Math.Max(p.SupplyFloor, r.Q * lift.GetValueOrDefault(a.Owner, 1)) : r.Q;
            changed |= Set(a, q, r.Route, r.Raided);
        }
        if (changed) MilitaryModel.Touch(s);
    }

    /// <summary>Sets the army's supply; true when the map should redraw.</summary>
    private static bool Set(ArmyState a, double q, List<int> route, List<int> raided)
    {
        bool changed = Math.Abs(a.SupplyQuality - q) > 0.005;
        a.SupplyQuality = q;
        if (!a.SupplyRoute.SequenceEqual(route)) { a.SupplyRoute = new List<int>(route); changed = true; }
        if (!a.SupplyRaided.SequenceEqual(raided)) { a.SupplyRaided = new List<int>(raided); changed = true; }
        return changed;
    }

    private static bool Friendly(GameState s, int nation, int other)
        => other == nation || MilitaryModel.CoBelligerents(s, nation, other) || MilitaryModel.GrantsAccess(s, other, nation) && !MilitaryModel.AtWar(s, nation, other);

    /// <summary>A depot: held by its owner, who is on our side.</summary>
    private static bool Depot(GameState s, int nation, int province)
    {
        var pr = s.Province(province);
        return pr.Owner != 0 && pr.Controller == pr.Owner && Friendly(s, nation, pr.Owner);
    }

    private static (double Q, List<int> Route, List<int> Raided) Trace(Simulation sim, MilitaryParams p, MapData map, Dictionary<int, List<int>> fleets, int nation, int start)
    {
        var s = sim.State;
        if (Depot(s, nation, start)) return (1, new List<int>(), new List<int>());
        // Breadth-first: nodes are provinces (positive) and sea zones (negative), visited in id order for determinism.
        var prev = new Dictionary<int, int> { [start] = 0 };
        var depth = new Dictionary<int, int> { [start] = 0 };
        var q = new Queue<int>();
        q.Enqueue(start);
        int found = 0;
        while (q.Count > 0 && found == 0)
        {
            int cur = q.Dequeue();
            int d = depth[cur];
            if (d >= p.SupplyLineSteps) continue;
            foreach (int nb in Next(map, cur))
            {
                if (depth.ContainsKey(nb)) continue;
                if (nb > 0)
                {
                    var pr = s.Province(nb);
                    if (pr.Controller != 0 && !Friendly(s, nation, pr.Controller)) continue;
                }
                depth[nb] = d + 1;
                prev[nb] = cur;
                if (nb > 0 && Depot(s, nation, nb)) { found = nb; break; }
                q.Enqueue(nb);
            }
        }
        if (found == 0) return (0, new List<int>(), new List<int>());
        var route = new List<int>();
        for (int x = found; x != 0; x = prev[x]) route.Add(x);
        // route runs depot → army.
        double quality = 1 - (route.Count - 1) * p.SupplyStepLoss;
        var raided = new List<int>();
        for (int i = 0; i < route.Count - 1; i++)
        {
            int node = route[i];
            double hit = 1;
            if (node > 0)
            {
                if (EnemyNear(sim, map, nation, node)) hit *= 1 - p.SupplyRaidLand;
                double air = Air.InterdictionOn(sim, nation, node);
                if (air > 0) hit *= 1 - air;
            }
            else if (fleets.TryGetValue(-node, out var owners) && owners.Any(o => MilitaryModel.AtWar(s, nation, o)))
            {
                // Escorts of our side in the zone shield the convoys.
                double shield = owners.Any(o => Friendly(s, nation, o)) && Logistics.LogisticsSystem.Active(sim)
                    ? Logistics.LogisticsCatalog.For(sim.Content).Rules.EscortShield : 0;
                hit *= 1 - p.SupplyRaidSea * (1 - shield);
            }
            if (hit < 1) { raided.Add(i); quality *= hit; }
        }
        return (Math.Clamp(quality, p.SupplyFloor, 1), route, raided);
    }

    private static IEnumerable<int> Next(MapData map, int node)
    {
        if (node > 0)
        {
            foreach (var x in MilitaryModel.Neighbours(map, node)) yield return x;
            foreach (var z in map.Province(node).SeaNeighbors) yield return -z;
        }
        else
        {
            var z = map.SeaZone(-node);
            foreach (var x in z.Neighbors) yield return -x;
            foreach (var x in z.CoastalProvinces) yield return x;
        }
    }

    private static bool EnemyNear(Simulation sim, MapData map, int nation, int province)
    {
        var s = sim.State;
        bool Hostile(int prov)
        {
            foreach (var a in MilitaryModel.ArmiesIn(s, prov))
                if (!a.Retreating && a.Units.Count > 0 && MilitaryModel.AtWar(s, nation, a.Owner)) return true;
            return false;
        }
        if (Hostile(province)) return true;
        foreach (var nb in map.Province(province).Neighbors) if (Hostile(nb)) return true;
        return false;
    }
}
