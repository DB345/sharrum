using Meridian.Sim.Affairs;
using Meridian.Sim.World;
using Meridian.Sim.Diplomacy;

namespace Meridian.Sim.Military;

/// <summary>
/// Naval AI. Monthly: build ships to the naval budget by the ship mix and merge fleets at home. Every few days (staggered):
/// in peace, guard home waters with most ships and send the strongest fleet to the chokepoint our trade depends on most;
/// in war, attack weaker enemy fleets, otherwise blockade the enemy's home waters if we can hold them, otherwise stay home.
/// </summary>
public static class NavalAi
{
    private static int Today(GameState s) => s.Clock.Date.DayNumber;

    /// <summary>Builds toward the naval budget by the ship mix; scraps the weakest ships when far over it in peacetime.</summary>
    public static void Build(Simulation sim, NationState n, bool instant = false)
    {
        var s = sim.State;
        var p = MilitaryParams.For(sim.Content);
        var cat = MilitaryCatalog.For(sim.Content);
        var m = n.Military;
        if (cat.Ships.Count == 0 || Naval.HomeZone(sim, n) == 0) return;
        double ci = MilitaryModel.EquipmentCostIndex(p, s, n);
        if (!instant && Departments.Saving(n, Departments.Navy)) return;
        double budget = Naval.NavyBudget(p, n) * (Departments.Arming(n, Departments.Navy) ? DepartmentParams.For(sim.Content).WarNavy : 1);
        double upkeep = Naval.NavyUpkeep(cat, p, s, n, ci);
        var counts = new double[cat.Ships.Count];
        foreach (var f in s.Military.Fleets) if (f.Owner == n.Id) foreach (var sh in f.Ships) counts[sh.Type]++;
        foreach (var b in m.Shipyard) counts[b.Type]++;
        double total = counts.Sum();
        int limit = instant ? 10000 : Math.Max(1, (int)(total * 0.1));
        double weights = cat.Ships.Sum(t => t.AiWeight);
        var added = new List<int>();
        double preference = instant ? 1 : sim.Ai.Weight(n, n.Politics.Bias.Military);
        while (added.Count < limit)
        {
            int best = -1;
            double gap = double.MinValue;
            for (int i = 0; i < cat.Ships.Count; i++)
            {
                if (cat.Ships[i].AiWeight <= 0) continue;
                // A type only once the budget can carry it.
                if (Naval.ShipUpkeep(p, cat.Ships[i], ci) > budget * p.AiNavalRecruitFill - upkeep) continue;
                double want = new Utility(cat.Ships[i].AiWeight / weights * (total + 1), counts[i], preference).Score;
                if (want > gap) { gap = want; best = i; }
            }
            if (best < 0) break;
            var t = cat.Ships[best];
            if (m.Manpower < t.Manpower) break;
            if (!instant && n.Economy.Treasury < Naval.BuildCost(p, t, ci)) break;
            upkeep += Naval.ShipUpkeep(p, t, ci);
            counts[best]++;
            total++;
            added.Add(best);
            if (!instant) sim.Ai.Record(n.Id, "Naval", t.Name, "Largest affordable gap in planned mix", new(gap));
            if (instant) m.Manpower -= t.Manpower;
            else
            {
                Naval.Build(sim, n.Id, best, 1, ci);
                Departments.Note(sim, n, Departments.Navy, $"Laid down a new ship: {t.Name}.");
            }
        }
        if (instant && added.Count > 0)
        {
            var f = Naval.HomeFleet(sim, n)!;
            foreach (var t in added) f.Ships.Add(Naval.NewShip(sim, t));
            MilitaryModel.Touch(s);
        }
        // A minister never scraps the player's ships.
        if (added.Count > 0 || s.IsHuman(n.Id) || MilitaryModel.AtWar(s, n.Id) || upkeep <= budget * p.AiNavalDisbandOver) return;
        var ships = s.Military.Fleets.Where(f => f.Owner == n.Id).SelectMany(f => f.Ships.Select(sh => (Fleet: f, Ship: sh)))
            .OrderBy(x => x.Ship.Strength).ThenBy(x => x.Ship.Id).ToList();
        foreach (var (f, sh) in ships)
        {
            if (upkeep <= budget * p.AiNavalRecruitFill) break;
            upkeep -= Naval.ShipUpkeep(p, cat.Ships[sh.Type], ci);
            f.Ships.Remove(sh);
        }
        foreach (var f in s.Military.Fleets.Where(f => f.Owner == n.Id && f.Ships.Count == 0).ToList()) Naval.RemoveFleet(sim, f);
        MilitaryModel.Touch(s);
    }

    /// <summary>Merges fleets standing in the same zone up to the fleet size.</summary>
    public static void Organize(Simulation sim, NationState n)
    {
        var s = sim.State;
        var p = MilitaryParams.For(sim.Content);
        var mine = s.Military.Fleets.Where(f => f.Owner == n.Id && !f.Retreating && f.Path.Count == 0).OrderBy(f => f.Id).ToList();
        foreach (var g in mine.GroupBy(f => f.Location))
        {
            var list = g.OrderByDescending(f => f.Ships.Count).ThenBy(f => f.Id).ToList();
            for (int i = 1; i < list.Count; i++)
                if (list[0].Ships.Count + list[i].Ships.Count <= p.AiNavalFleetSize)
                {
                    list[0].Ships.AddRange(list[i].Ships);
                    list[i].Ships.Clear();
                    Naval.RemoveFleet(sim, list[i]);
                }
        }
    }

    /// <summary>Fleet orders for one nation (every few days).</summary>
    public static void Orders(Simulation sim, NationState n)
    {
        var s = sim.State;
        var p = MilitaryParams.For(sim.Content);
        var cat = MilitaryCatalog.For(sim.Content);
        var geo = SeaGeometry.For(sim.Map);
        int home = Naval.HomeZone(sim, n);
        if (home == 0) return;
        var fleets = s.Military.Fleets.Where(f => f.Owner == n.Id && !f.Retreating && f.Ships.Count > 0)
            .OrderByDescending(f => Naval.FleetPower(sim, f)).ThenBy(f => f.Id).ToList();
        if (fleets.Count == 0) return;
        bool atWar = MilitaryModel.AtWar(s, n.Id);
        if (!atWar)
        {
            // The strongest armed fleet protects the chokepoint our trade leans on most; the rest guard home.
            int guard = 0;
            var exp = n.Trade.ChokepointExposure;
            double bestExp = p.AiNavalProtectExposure;
            for (int c = 0; exp is not null && c < exp.Length && c < sim.Map.Chokepoints.Count; c++)
            {
                int z = sim.Map.Chokepoints[c].SeaZones[0];
                if (exp[c] > bestExp && geo.Km(home, z) <= p.AiNavalOverseasReachKm) { bestExp = exp[c]; guard = z; }
            }
            for (int i = 0; i < fleets.Count; i++)
            {
                var f = fleets[i];
                int target = i == 0 && guard != 0 && Naval.Armed(cat, f) ? guard : home;
                if (f.Location != target && (f.Path.Count == 0 || f.Path[^1] != target)) Naval.Move(sim, f, target);
            }
            return;
        }
        // War: enemy fleets we can beat, else blockade, else home.
        var enemies = s.Military.Fleets.Where(e => e.Ships.Count > 0 && !e.Retreating && MilitaryModel.AtWar(s, n.Id, e.Owner)).ToList();
        var claimed = new HashSet<int>();
        foreach (var f in fleets)
        {
            if (!Naval.Armed(cat, f)) { if (f.Location != home && f.Path.Count == 0) Naval.Move(sim, f, home); continue; }
            double ours = Naval.FleetPower(sim, f);
            int target = 0;
            double bestScore = 0;
            foreach (var g in enemies.GroupBy(e => e.Location))
            {
                double theirs = g.Sum(e => Naval.FleetPower(sim, e));
                if (ours < p.AiNavalAttackRatio * theirs) continue;
                double km = geo.Km(f.Location, g.Key);
                if (double.IsInfinity(km) || km > p.AiNavalOverseasReachKm) continue;
                double score = (1 + g.Sum(e => e.Ships.Count)) / (1 + km / 1000);
                if (claimed.Contains(g.Key)) score *= 0.5;
                if (score > bestScore) { bestScore = score; target = g.Key; }
            }
            if (target == 0)
            {
                // Blockade: the home waters of the strongest enemy we can reach and out-gun there.
                foreach (var wid in MilitaryModel.WarsOf(s, n.Id))
                {
                    var w = MilitaryModel.War(s, wid)!;
                    foreach (var e in w.Side(n.Id) == 1 ? w.Defenders : w.Attackers)
                    {
                        int ez = Naval.HomeZone(sim, s.Nation(e));
                        if (ez == 0 || claimed.Contains(ez)) continue;
                        double km = geo.Km(f.Location, ez);
                        if (double.IsInfinity(km) || km > p.AiNavalOverseasReachKm) continue;
                        double theirs = enemies.Where(x => x.Owner == e).Sum(x => Naval.FleetPower(sim, x));
                        if (ours < p.AiNavalAttackRatio * theirs) continue;
                        double score = 1 / (1 + km / 1000);
                        if (score > bestScore) { bestScore = score; target = ez; }
                    }
                }
            }
            if (target == 0) target = home;
            claimed.Add(target);
            if (f.Location != target && (f.Path.Count == 0 || f.Path[^1] != target)) Naval.Move(sim, f, target);
        }
    }
}
