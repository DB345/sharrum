using Meridian.Sim.World;

namespace Meridian.Sim.Military;

/// <summary>
/// Ground war damage, refugees and rebuilding (monthly, after the air war).
/// Battles (hourly) and hostile occupation (monthly) damage a province: its output falls by the damage.
/// People flee occupied, fought-over, bombed or ruined provinces to the nearest safe province, at home if one is near,
/// otherwise across the border to a neighbour at peace with both sides. They go home once their province is safe again.
/// Damage is rebuilt every month a province is held by its owner and quiet. A nation can pay for reconstruction to
/// rebuild faster; the AI does so when enough of its economy lies in ruins.
/// </summary>
public static class WarDamage
{
    /// <summary>One hour of battle in a province.</summary>
    public static void BattleHour(Simulation sim, int province)
    {
        var p = MilitaryParams.For(sim.Content);
        var pr = sim.State.Province(province);
        pr.WarDamage = Math.Min(p.DamageMax, pr.WarDamage + p.DamageBattleHour);
    }

    public static void Monthly(Simulation sim)
    {
        var s = sim.State;
        var p = MilitaryParams.For(sim.Content);
        int today = s.Clock.Date.DayNumber;
        var fought = new HashSet<int>();
        foreach (var b in s.Military.Battles) fought.Add(b.Province);
        for (int i = s.Military.BattleLog.Count - 1; i >= 0 && s.Military.BattleLog[i].Day > today - 31; i--) fought.Add(s.Military.BattleLog[i].Province);

        Reconstruction(sim, p);
        bool changed = false;
        foreach (var pr in s.Provinces)
        {
            if (pr.Owner <= 0) continue;
            bool hostile = Hostile(s, pr);
            bool battle = fought.Contains(pr.Id);
            if (hostile) pr.WarDamage = Math.Min(p.DamageMax, pr.WarDamage + p.DamageOccupied);
            else if (!battle && pr.WarDamage > 0)
            {
                var m = s.Nation(pr.Owner).Military;
                double rate = p.RebuildRate * (m.Reconstruction && m.ReconstructionCost > 0 ? p.RebuildBoost : 1);
                pr.WarDamage = Math.Max(0, pr.WarDamage - rate);
            }
            if (pr.WarDamage > 0 || hostile || battle) changed = true;
        }

        // Flight, in province order.
        foreach (var pr in s.Provinces)
        {
            if (pr.Owner <= 0) continue;
            bool hostile = Hostile(s, pr);
            bool battle = fought.Contains(pr.Id);
            double share = (hostile ? p.RefugeeOccupied : 0) + (battle ? p.RefugeeBattle : 0) + p.RefugeeBombed * pr.BombDamage + p.RefugeeDamage * pr.WarDamage;
            if (share <= 0 || pr.Population < 1000) continue;
            share = Math.Min(p.RefugeeMax, share);
            int to = Shelter(sim, pr, p.RefugeeSearch);
            if (to == 0) continue;
            double moved = Move(pr, s.Province(to), share * pr.Population);
            if (moved <= 0) continue;
            Add(s, pr.Id, to, moved);
            changed = true;
        }

        // Return: a share goes home each month once the province is safe.
        foreach (var f in s.Military.Refugees)
        {
            var home = s.Province(f.From);
            if (home.Owner <= 0 || Hostile(s, home) || fought.Contains(f.From) || home.WarDamage > p.RefugeeReturnDamage || home.BombDamage > p.RefugeeReturnDamage) continue;
            double back = Move(s.Province(f.To), home, Math.Max(Math.Min(f.People, 1000), f.People * p.RefugeeReturn));
            f.People -= back;
            changed = true;
        }
        s.Military.Refugees.RemoveAll(f => f.People < 500);
        if (changed) { s.EconomyRevision++; MilitaryModel.Touch(s); }
    }

    private static bool Hostile(GameState s, ProvinceState pr) => pr.Controller != pr.Owner && pr.Controller != 0 && MilitaryModel.AtWar(s, pr.Owner, pr.Controller);

    /// <summary>
    /// The nearest safe province within reach: quiet and held by its owner, at home if one is as near as any abroad
    /// (abroad means a nation at war with neither the owner nor the occupier). 0 if none.
    /// </summary>
    private static int Shelter(Simulation sim, ProvinceState from, int reach)
    {
        var s = sim.State;
        var depth = new Dictionary<int, int> { [from.Id] = 0 };
        var q = new Queue<int>();
        q.Enqueue(from.Id);
        int best = 0, bestDepth = int.MaxValue;
        bool bestAbroad = true;
        double bestPop = 0;
        while (q.Count > 0)
        {
            int cur = q.Dequeue();
            int d = depth[cur];
            if (d > bestDepth || d >= reach) continue;
            foreach (int nb in sim.Map.Province(cur).Neighbors)
            {
                if (depth.ContainsKey(nb)) continue;
                depth[nb] = d + 1;
                var pr = s.Province(nb);
                if (pr.Owner <= 0) continue;
                bool safe = pr.Controller == pr.Owner && pr.WarDamage < 0.05 && pr.BombDamage < 0.05 && MilitaryModel.ArmiesIn(s, nb).Count == 0;
                bool abroad = pr.Owner != from.Owner;
                bool welcome = !abroad || !MilitaryModel.AtWar(s, pr.Owner, from.Owner) && !MilitaryModel.AtWar(s, pr.Owner, from.Controller);
                if (safe && welcome && pr.Population > 0)
                {
                    int dd = d + 1;
                    bool better = dd < bestDepth || dd == bestDepth && (bestAbroad && !abroad || bestAbroad == abroad && pr.Population > bestPop);
                    if (better) { best = nb; bestDepth = dd; bestAbroad = abroad; bestPop = pr.Population; }
                }
                // People walk through their own country and friendly land; front lines and enemy-held land stop them.
                if (welcome && pr.Controller == pr.Owner) q.Enqueue(nb);
            }
        }
        return best;
    }

    /// <summary>Moves up to <paramref name="people"/> from one province to another, keeping the source's age mix; returns how many moved.</summary>
    private static double Move(ProvinceState from, ProvinceState to, double people)
    {
        double pop = from.Population;
        if (pop <= 0 || people <= 0) return 0;
        double k = Math.Min(0.9, people / pop);
        double y = from.Young * k, w = from.Working * k, o = from.Old * k;
        from.Young -= y; from.Working -= w; from.Old -= o;
        to.Young += y; to.Working += w; to.Old += o;
        return y + w + o;
    }

    private static void Add(GameState s, int from, int to, double people)
    {
        var list = s.Military.Refugees;
        foreach (var f in list) if (f.From == from && f.To == to) { f.People += people; return; }
        int i = 0;
        while (i < list.Count && (list[i].From < from || list[i].From == from && list[i].To < to)) i++;
        list.Insert(i, new RefugeeFlow { From = from, To = to, People = people });
    }

    /// <summary>Pays for reconstruction (and lets the AI decide whether to): a share of the damaged output each month.</summary>
    private static void Reconstruction(Simulation sim, MilitaryParams p)
    {
        var s = sim.State;
        var gdp = new double[s.Nations.Count + 1];
        var damaged = new double[s.Nations.Count + 1];
        foreach (var pr in s.Provinces)
        {
            if (pr.Owner <= 0) continue;
            gdp[pr.Owner] += pr.Gdp;
            if (pr.Controller == pr.Owner) damaged[pr.Owner] += pr.Gdp * pr.WarDamage;
        }
        foreach (var n in s.Nations)
        {
            if (!n.Exists) continue;
            var m = n.Military;
            double cost = p.RebuildCost * damaged[n.Id] / 12;
            if (!s.IsHuman(n.Id))
                m.Reconstruction = gdp[n.Id] > 0 && damaged[n.Id] / gdp[n.Id] >= p.AiRebuildDamage && n.Economy.Treasury > cost * 6;
            m.ReconstructionCost = 0;
            if (!m.Reconstruction || cost <= 0 || n.Economy.Treasury < cost) continue;
            n.Economy.Treasury -= cost;
            m.ReconstructionCost = cost;
        }
    }

    /// <summary>People displaced from a nation's provinces, and sheltering in them.</summary>
    public static (double Fled, double Sheltered) Totals(GameState s, int nation)
    {
        double fled = 0, sheltered = 0;
        foreach (var f in s.Military.Refugees)
        {
            if (s.Province(f.From).Owner == nation) fled += f.People;
            if (s.Province(f.To).Owner == nation) sheltered += f.People;
        }
        return (fled, sheltered);
    }
}
