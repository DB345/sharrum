using Meridian.Sim.Commands;
using Meridian.Sim.Politics;
using Meridian.Sim.World;

namespace Meridian.Sim.Military;

/// <summary>
/// Armies working together against one enemy. AI nations open a front when several armies can win a battle that none could win
/// alone. A player opens one by hand, and its armies then follow its stance and objective.
/// </summary>
public sealed class FrontState
{
    public int Id { get; set; }
    public int Owner { get; set; }
    public int Enemy { get; set; }
    public List<int> Armies { get; set; } = new();
    /// <summary>A player's front: hold, advance or push. Empty for the AI's joint attacks.</summary>
    public string Stance { get; set; } = "";
    /// <summary>The province the player wants taken first (0 = none).</summary>
    public int Objective { get; set; }
    /// <summary>What it is doing now: hold, gather, attack or exploit.</summary>
    public string Phase { get; set; } = "hold";
    /// <summary>The enemy stack to beat and the province to gather in first (0 = none).</summary>
    public int Target { get; set; }
    public int Staging { get; set; }
    public int StartDay { get; set; }
}

/// <summary>Plans joint attacks: gather out of reach, strike together, then spread out to exploit (docs/FRONTS.md).</summary>
public static class Fronts
{
    public static readonly string[] Stances = { "hold", "advance", "push" };

    private static int Today(GameState s) => s.Clock.Date.DayNumber;

    public static FrontState? Of(GameState s, int army)
    {
        foreach (var f in s.Military.Fronts) if (f.Armies.Contains(army)) return f;
        return null;
    }

    private static bool Ready(GameState s, ArmyState a) => !a.Guard && !a.Retreating && !a.AtSea && a.Units.Count > 0 && !MilitaryActions.InBattle(s, a.Id);

    internal static double Power(Simulation sim, IEnumerable<ArmyState> armies) => armies.Sum(a => MilitaryModel.ArmyPower(sim, a));

    private static void Order(Simulation sim, ArmyState a, List<int> path, int objective)
    {
        if (a.Path.Count == 0 || path.Count == 0 || a.Path[0] != path[0]) a.Progress = 0;
        a.Path = path;
        a.Objective = objective;
    }

    /// <summary>
    /// Carries out the joint attacks under way for these armies; returns the armies they hold. An attack is called off when the
    /// enemy has left, has grown too strong, or the plan has gone stale.
    /// </summary>
    internal static HashSet<int> Continue(Simulation sim, int nation, IReadOnlyCollection<ArmyState> armies, double ratio)
    {
        var s = sim.State;
        var p = MilitaryParams.For(sim.Content);
        var busy = new HashSet<int>();
        var mine = armies.ToDictionary(a => a.Id);
        foreach (var f in s.Military.Fronts.Where(f => f.Owner == nation && f.Target != 0 && f.Armies.Any(mine.ContainsKey)).ToList())
        {
            var force = f.Armies.Select(id => mine.GetValueOrDefault(id)).OfType<ArmyState>().Where(a => f.Stance == "" || a.Objective == f.Target || a.Objective == f.Staging).ToList();
            var ready = force.Where(a => Ready(s, a)).ToList();
            bool fighting = force.Any(a => MilitaryActions.InBattle(s, a.Id));
            double enemy = MilitaryAiSystem.EnemyPower(sim, nation, f.Target);
            bool stale = Today(s) - f.StartDay > p.AiFrontDays;
            if (enemy <= 0 && !fighting || stale || !fighting && Power(sim, ready) < ratio * enemy || ready.Count == 0 && !fighting) { Close(s, f, enemy <= 0 ? "exploit" : "hold"); continue; }
            foreach (var a in force) busy.Add(a.Id);
            if (f.Phase == "gather")
            {
                var there = ready.Where(a => a.Location == f.Staging).ToList();
                if (there.Count == ready.Count || Power(sim, there) >= p.AiFrontReady * ratio * enemy) f.Phase = "attack";
                else
                {
                    foreach (var a in ready.Where(a => a.Location != f.Staging && (a.Path.Count == 0 || a.Path[^1] != f.Staging)))
                        if (MilitaryModel.Path(sim, nation, a.Location, f.Staging, x => MilitaryAiSystem.EnemyPower(sim, nation, x) > 0) is { } walk) Order(sim, a, walk, f.Staging);
                        else f.Armies.Remove(a.Id);
                    continue;
                }
            }
            // Everyone at the staging point goes at once; stragglers follow.
            foreach (var a in ready.Where(a => a.Location != f.Target))
            {
                if (MilitaryModel.Neighbours(sim.Map, a.Location).Contains(f.Target)) Order(sim, a, new List<int> { f.Target }, f.Target);
                else if (a.Path.Count == 0 && MilitaryModel.Path(sim, nation, a.Location, f.Target) is { } walk) Order(sim, a, walk, f.Target);
            }
        }
        return busy;
    }

    /// <summary>Ends a joint attack. The AI's front closes with it; a player's stays, with its armies.</summary>
    private static void Close(GameState s, FrontState f, string phase)
    {
        foreach (var id in f.Armies)
            if (MilitaryModel.Army(s, id) is { } a && !MilitaryActions.InBattle(s, id) && !a.Retreating) { a.Path.Clear(); a.Objective = 0; a.Progress = 0; }
        if (f.Stance == "") s.Military.Fronts.Remove(f);
        else { f.Target = f.Staging = 0; f.Phase = phase; }
    }

    /// <summary>
    /// Armies with nothing they can win alone look for a stack they can beat together: the cheapest enemy stack on the edge of the
    /// land they can reach, attacked from the province in front of it by as few armies as it takes.
    /// </summary>
    internal static bool Plan(Simulation sim, int nation, List<ArmyState> idle, double ratio, FrontState? player)
    {
        var s = sim.State;
        var p = MilitaryParams.For(sim.Content);
        idle = idle.Where(a => Ready(s, a) && a.SupplyQuality >= p.AiSupplyFallback).OrderByDescending(a => a.Units.Count).ThenBy(a => a.Id).ToList();
        if (idle.Count < 2) return false;
        var lead = idle[0];
        var depth = new Dictionary<int, int> { [lead.Location] = 0 };
        var front = new List<(int Target, int Staging, double Enemy, int Depth)>();
        var q = new Queue<int>();
        q.Enqueue(lead.Location);
        while (q.Count > 0)
        {
            int cur = q.Dequeue();
            if (depth[cur] >= p.AiSearchDepth) continue;
            foreach (var nb in MilitaryModel.Neighbours(sim.Map, cur))
            {
                if (depth.ContainsKey(nb) || !MilitaryModel.CanEnter(s, nation, nb)) continue;
                depth[nb] = depth[cur] + 1;
                double e = MilitaryAiSystem.EnemyPower(sim, nation, nb);
                if (e > 0) front.Add((nb, cur, e, depth[nb]));
                else q.Enqueue(nb);
            }
        }
        double all = Power(sim, idle.Where(a => depth.ContainsKey(a.Location)));
        foreach (var t in front.Where(t => t.Enemy * ratio <= all).OrderBy(t => t.Enemy * (1 + 0.1 * t.Depth)).ThenBy(t => t.Target).Take(3))
        {
            var force = new List<ArmyState>();
            var walks = new List<List<int>>();
            double power = 0;
            foreach (var a in idle.OrderBy(a => PoliticsModel.DistanceKm(sim.Map, a.Location, t.Staging)).ThenBy(a => a.Id))
            {
                if (power >= p.AiFrontMargin * ratio * t.Enemy) break;
                var walk = MilitaryModel.Path(sim, nation, a.Location, t.Staging, x => MilitaryAiSystem.EnemyPower(sim, nation, x) > 0);
                if (walk is null) continue;
                force.Add(a);
                walks.Add(walk);
                power += MilitaryModel.ArmyPower(sim, a);
            }
            if (power < ratio * t.Enemy) continue;
            var f = player ?? new FrontState { Id = s.Military.NextFront++, Owner = nation };
            if (player is null) { f.Armies = force.Select(a => a.Id).OrderBy(x => x).ToList(); s.Military.Fronts.Add(f); }
            f.Enemy = player?.Enemy ?? MilitaryModel.ArmiesIn(s, t.Target).First(a => MilitaryModel.AtWar(s, nation, a.Owner)).Owner;
            f.Phase = "gather";
            f.Target = t.Target;
            f.Staging = t.Staging;
            f.StartDay = Today(s);
            for (int i = 0; i < force.Count; i++) Order(sim, force[i], walks[i], t.Staging);
            return true;
        }
        return false;
    }

    /// <summary>Armies stand along our side of the border with the enemy, the strongest where the enemy is strongest.</summary>
    internal static void Hold(Simulation sim, FrontState f, IReadOnlyList<ArmyState> armies)
    {
        var s = sim.State;
        var posts = s.Provinces.Where(x => x.Controller == f.Owner && MilitaryModel.CanEnter(s, f.Owner, x.Id)
                && MilitaryModel.Neighbours(sim.Map, x.Id).Any(y => s.Province(y).Controller == f.Enemy))
            .Select(x => (x.Id, Threat: MilitaryModel.Neighbours(sim.Map, x.Id).Sum(y => MilitaryModel.ArmiesIn(s, y).Where(a => a.Owner == f.Enemy).Sum(a => MilitaryModel.ArmyPower(sim, a))),
                Worth: x.Id == f.Objective ? 1 : 0, x.Gdp))
            .OrderByDescending(x => x.Worth).ThenByDescending(x => x.Threat).ThenByDescending(x => x.Gdp).ThenBy(x => x.Id).ToList();
        if (posts.Count == 0) return;
        int i = 0;
        foreach (var a in armies.Where(a => Ready(s, a)).OrderByDescending(a => MilitaryModel.ArmyPower(sim, a)).ThenBy(a => a.Id))
        {
            int post = posts[i++ % posts.Count].Id;
            if (a.Location == post || a.Path.Count > 0 && a.Path[^1] == post) continue;
            if (MilitaryActions.MoveProblem(sim, a, post) is null) MilitaryActions.Move(sim, a, post);
        }
    }

    /// <summary>Every few days: a player's fronts carry out their orders. Fronts whose armies or enemy are gone are cleared away.</summary>
    public static void Daily(Simulation sim)
    {
        var s = sim.State;
        if (s.Military.Fronts.Count == 0) return;
        var p = MilitaryParams.For(sim.Content);
        foreach (var f in s.Military.Fronts.ToList())
        {
            f.Armies.RemoveAll(id => MilitaryModel.Army(s, id)?.Owner != f.Owner);
            bool war = MilitaryModel.AtWar(s, f.Owner, f.Enemy);
            if (f.Armies.Count == 0 && f.Stance == "" || !s.Nation(f.Enemy).Exists || !s.Nation(f.Owner).Exists || f.Stance == "" && !war) { s.Military.Fronts.Remove(f); continue; }
            if (f.Stance == "" || (f.Owner + Today(s)) % p.AiOrderDays != 0) continue;
            var armies = f.Armies.Select(id => MilitaryModel.Army(s, id)!).ToList();
            if (!war || f.Stance == "hold")
            {
                if (f.Target != 0) Close(s, f, "hold");
                f.Phase = "hold";
                Hold(sim, f, armies);
                continue;
            }
            MilitaryAiSystem.WarOrders(sim, s.Nation(f.Owner), armies, f.Stance == "push" ? p.AiFrontPushRatio : p.AiAttackRatio, f);
        }
    }
}

/// <summary>Opens, changes or closes a front: which armies serve on it, how hard they push and what they should take first.</summary>
[CommandType("military.front")]
public sealed class FrontCommand : IPlayerCommand
{
    public int Nation { get; set; }
    /// <summary>The front to change (0 = open a new one).</summary>
    public int Front { get; set; }
    public int Enemy { get; set; }
    public string Stance { get; set; } = "hold";
    public int Objective { get; set; }
    public List<int> Armies { get; set; } = new();
    public bool Close { get; set; }

    public string? Validate(Simulation sim)
    {
        var s = sim.State;
        if (PoliticsCommands.Nation(sim, Nation) is { } e) return e;
        var f = s.Military.Fronts.FirstOrDefault(x => x.Id == Front && x.Owner == Nation && x.Stance != "");
        if (Front != 0 && f is null) return "No such front.";
        if (Close) return Front == 0 ? "No such front." : null;
        if (!Fronts.Stances.Contains(Stance)) return "Choose hold, advance or push.";
        if (Front == 0 && (Enemy == Nation || !Diplomacy.DiplomacyActions.Valid(s, Enemy))) return "No such nation.";
        if (Front == 0 && s.Military.Fronts.Any(x => x.Owner == Nation && x.Enemy == Enemy && x.Stance != "")) return "We already have a front against them.";
        if (Objective < 0 || Objective > s.Provinces.Count) return "No such province.";
        foreach (int id in Armies)
            if (MilChecks.OwnArmy(sim, Nation, id, out var a) is { } x) return x;
            else if (a!.Guard) return "Contractors on guard duty hold their post.";
        return null;
    }

    public void Apply(Simulation sim)
    {
        var s = sim.State;
        var f = s.Military.Fronts.FirstOrDefault(x => x.Id == Front);
        MilitaryModel.Touch(s);
        if (Close) { s.Military.Fronts.Remove(f!); return; }
        if (f is null) s.Military.Fronts.Add(f = new FrontState { Id = s.Military.NextFront++, Owner = Nation, Enemy = Enemy, StartDay = s.Clock.Date.DayNumber });
        foreach (var x in s.Military.Fronts) if (x != f) x.Armies.RemoveAll(Armies.Contains);
        f.Armies = Armies.Distinct().OrderBy(x => x).ToList();
        f.Stance = Stance;
        f.Objective = Objective;
        f.Target = f.Staging = 0;
        f.Phase = "hold";
    }
}
