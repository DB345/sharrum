using Meridian.Sim.World;

namespace Meridian.Sim.Military;

/// <summary>
/// Air AI. Monthly: build squadrons to the air budget by the type mix (scrapping the weakest when far over it in peacetime). Every few days
/// (staggered): in peace, fighters patrol the home region and the rest stand down; in war, fighters contest the sky over the regions where
/// we fight, close support and air transports follow them, bombers hit the enemy heartland when the sky there is not lost (otherwise they
/// interdict at the front), and drones fly with our armies at the front, under the fighters' cover.
/// </summary>
public static class AirAi
{
    public static void Build(Simulation sim, NationState n, bool instant = false)
    {
        var s = sim.State;
        var p = MilitaryParams.For(sim.Content);
        var cat = MilitaryCatalog.For(sim.Content);
        var m = n.Military;
        if (cat.Air.Count == 0 || !Air.CanBase(s, n.Id, n.Capital)) return;
        double ci = MilitaryModel.EquipmentCostIndex(p, s, n);
        double budget = Air.AirBudget(p, n);
        double upkeep = Air.AirUpkeep(cat, p, s, n, ci);
        var counts = new double[cat.Air.Count];
        foreach (var w in s.Military.AirWings) if (w.Owner == n.Id) counts[w.Type] += w.Size;
        foreach (var b in m.Hangar) counts[b.Type]++;
        double total = counts.Sum();
        int limit = instant ? 10000 : Math.Max(1, (int)(total * 0.1));
        double weights = cat.Air.Sum(t => t.AiWeight);
        var added = new List<int>();
        double preference = instant ? 1 : sim.Ai.Weight(n, n.Politics.Bias.Military);
        while (added.Count < limit)
        {
            int best = -1;
            double gap = double.MinValue;
            for (int i = 0; i < cat.Air.Count; i++)
            {
                if (cat.Air[i].AiWeight <= 0) continue;
                // Unarmed reconnaissance drones are not worth a squadron.
                if (cat.Air[i].Role == "drone" && Air.Generation(cat.Air[i], n) == 0) continue;
                if (Air.WingUpkeep(p, cat.Air[i], ci) > budget * p.AiAirRecruitFill - upkeep) continue;
                double want = new Utility(cat.Air[i].AiWeight / weights * (total + 1), counts[i], preference).Score;
                if (want > gap) { gap = want; best = i; }
            }
            if (best < 0) break;
            var t = cat.Air[best];
            if (m.Manpower < t.Manpower) break;
            if (!instant && n.Economy.Treasury < Air.BuildCost(p, t, ci)) break;
            upkeep += Air.WingUpkeep(p, t, ci);
            counts[best]++;
            total++;
            added.Add(best);
            if (!instant) sim.Ai.Record(n.Id, "Air", t.Name, "Largest affordable gap in planned mix", new(gap));
            if (instant) { m.Manpower -= t.Manpower; Air.AddSquadron(sim, n, best); }
            else Air.Build(sim, n.Id, best, 1, ci);
        }
        if (added.Count > 0 || MilitaryModel.AtWar(s, n.Id) || upkeep <= budget * p.AiAirDisbandOver) return;
        foreach (var w in s.Military.AirWings.Where(w => w.Owner == n.Id).OrderBy(w => w.Strength).ThenBy(w => w.Id).ToList())
        {
            var t = cat.Air[w.Type];
            while (w.Size > 0 && upkeep > budget * p.AiAirRecruitFill)
            {
                w.Size--;
                upkeep -= Air.WingUpkeep(p, t, ci);
            }
            if (upkeep <= budget * p.AiAirRecruitFill) break;
        }
        foreach (var w in s.Military.AirWings.Where(w => w.Owner == n.Id && w.Size == 0).ToList()) Air.RemoveWing(sim, w);
    }

    /// <summary>Regions where we fight, by troops engaged: our armies on enemy-held ground or facing enemies, and enemy armies on ours.</summary>
    public static List<int> FrontRegions(Simulation sim, NationState n, int count)
    {
        var s = sim.State;
        var geo = AirGeometry.For(sim.Map);
        var score = new SortedDictionary<int, double>();
        foreach (var a in s.Military.Armies)
        {
            if (a.AtSea || a.Units.Count == 0) continue;
            int r = geo.RegionOf[a.Location];
            if (a.Owner == n.Id)
            {
                bool engaged = MilitaryModel.HostileControl(s, n.Id, a.Location)
                    || MilitaryModel.ArmiesIn(s, a.Location).Any(x => x.Units.Count > 0 && MilitaryModel.AtWar(s, x.Owner, n.Id));
                if (engaged) score[r] = score.GetValueOrDefault(r) + a.Units.Count;
            }
            else if (MilitaryModel.AtWar(s, a.Owner, n.Id) && s.Province(a.Location).Controller == n.Id)
                score[r] = score.GetValueOrDefault(r) + a.Units.Count;
        }
        var fronts = score.OrderByDescending(x => x.Value).ThenBy(x => x.Key).Take(count).Select(x => x.Key).ToList();
        if (fronts.Count > 0) return fronts;
        // No contact yet: the enemy leaders' home regions.
        foreach (var w in s.Military.Wars)
        {
            int side = w.Side(n.Id);
            if (side == 0) continue;
            int leader = side > 0 ? w.DefenderLeader : w.AttackerLeader;
            int cap = s.Nation(leader).Capital;
            if (cap > 0 && !fronts.Contains(geo.RegionOf[cap])) fronts.Add(geo.RegionOf[cap]);
        }
        return fronts.Take(count).ToList();
    }

    public static void Orders(Simulation sim, NationState n)
    {
        var s = sim.State;
        var p = MilitaryParams.For(sim.Content);
        var cat = MilitaryCatalog.For(sim.Content);
        var wings = s.Military.AirWings.Where(w => w.Owner == n.Id).OrderBy(w => w.Id).ToList();
        if (wings.Count == 0) return;
        void Set(AirWingState w, string mission, int region)
        {
            if (w.Mission == mission && w.Region == region) return;
            if (!Air.Assign(sim, w, mission, region) && w.Mission != "none") Air.Assign(sim, w, "none", 0);
        }
        if (!MilitaryModel.AtWar(s, n.Id))
        {
            int home = Air.CanBase(s, n.Id, n.Capital) ? Air.RegionOf(sim, n.Capital) : 0;
            foreach (var w in wings)
                Set(w, home > 0 && cat.Air[w.Type].Role == "fighter" ? "superiority" : "none", home > 0 && cat.Air[w.Type].Role == "fighter" ? home : 0);
            return;
        }
        var fronts = FrontRegions(sim, n, p.AiAirFrontRegions);
        if (fronts.Count == 0) return;
        // Bombing target: the enemy leader's home region.
        int target = 0;
        foreach (var war in s.Military.Wars)
        {
            int side = war.Side(n.Id);
            if (side == 0) continue;
            int cap = s.Nation(side > 0 ? war.DefenderLeader : war.AttackerLeader).Capital;
            if (cap > 0) { target = Air.RegionOf(sim, cap); break; }
        }
        bool bomb = target > 0 && Air.Superiority(s, target, n.Id) >= p.AiAirBombSuperiority;
        var armies = s.Military.Armies.Where(a => a.Owner == n.Id && !a.AtSea && a.Units.Count > 0 && fronts.Contains(Air.RegionOf(sim, a.Location)))
            .OrderByDescending(a => a.Units.Count).ThenBy(a => a.Id).ToList();
        var droneCount = new Dictionary<int, int>();
        foreach (var w in wings) if (w.Mission == "attach" && w.Army > 0) droneCount[w.Army] = droneCount.GetValueOrDefault(w.Army) + 1;
        int fi = 0, ci = 0;
        foreach (var w in wings)
        {
            switch (cat.Air[w.Type].Role)
            {
                case "fighter": Set(w, "superiority", fronts[fi++ % fronts.Count]); break;
                case "cas": Set(w, "cas", fronts[ci++ % fronts.Count]); break;
                case "transport": Set(w, "supply", fronts[0]); break;
                case "bomber":
                    if (bomb && Air.MissionProblem(sim, n.Id, w.Id, "bombing", target) is null) Set(w, "bombing", target);
                    else Set(w, "interdiction", fronts[0]);
                    break;
                case "drone":
                    if (w.Mission == "attach" && armies.Any(a => a.Id == w.Army)) break;
                    if (w.Mission == "attach" && w.Army > 0) droneCount[w.Army] = droneCount.GetValueOrDefault(w.Army) - 1;
                    var army = armies.FirstOrDefault(a => droneCount.GetValueOrDefault(a.Id) < p.AiAirDronesPerArmy);
                    if (army is not null)
                    {
                        Air.Attach(sim, w, army);
                        droneCount[army.Id] = droneCount.GetValueOrDefault(army.Id) + 1;
                    }
                    else Set(w, "superiority", fronts[0]);
                    break;
            }
        }
    }
}
