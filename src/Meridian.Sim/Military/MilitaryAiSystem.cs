using Meridian.Sim.Affairs;
using Meridian.Sim.Diplomacy;
using Meridian.Sim.Politics;
using Meridian.Sim.Systems;
using Meridian.Sim.World;

namespace Meridian.Sim.Military;

/// <summary>
/// Military AI. Monthly: recruit to the land budget (disband when far over it), keep stacks of a set size with generals,
/// declare wars on weaker neighbours (or, with transports, nations across the sea) it has a cause against (staggered checks), and make peace. Every few days
/// (staggered by nation): move armies to guard threatened borders in peace, and to beat weaker enemy armies,
/// free occupied land and occupy enemy provinces in war; armies too weak alone gather and attack together (<see cref="Fronts"/>).
/// </summary>
public sealed class MilitaryAiSystem : ISimSystem
{
    public string Name => "military_ai";

    private static int Today(GameState s) => s.Clock.Date.DayNumber;

    private static bool Ai(GameState s, NationState n) => n.Exists && !s.IsHuman(n.Id);

    public void OnDay(Simulation sim)
    {
        var s = sim.State;
        var ap = MilitaryParams.For(sim.Content);
        int day = Today(s);
        Fronts.Daily(sim);
        foreach (var n in s.Nations)
        {
            if (Departments.Runs(s, n, Departments.Navy) && (n.Id + day) % ap.AiNavalOrderDays == 0 && !Ai(s, n)) NavalAi.Orders(sim, n);
            if (!Ai(s, n)) continue;
            if (MilitaryModel.AtWar(s, n.Id)) { if ((n.Id + day) % ap.AiOrderDays == 0) WarOrders(sim, n); }
            else if ((n.Id + day) % ap.AiPeaceOrderDays == 0) PeaceOrders(sim, n);
            if ((n.Id + day) % ap.AiNavalOrderDays == 0) NavalAi.Orders(sim, n);
            if ((n.Id + day) % ap.AiAirOrderDays == 0) AirAi.Orders(sim, n);
        }
    }

    public void OnMonth(Simulation sim)
    {
        var s = sim.State;
        var p = MilitaryParams.For(sim.Content);
        int month = s.Clock.Date.Year * 12 + s.Clock.Date.Month;
        var forces = Forces.Of(sim);
        foreach (var n in s.Nations)
        {
            if (!Ai(s, n) && Departments.Runs(s, n, Departments.Navy))
            {
                NavalAi.Build(sim, n);
                NavalAi.Organize(sim, n);
            }
            if (!Ai(s, n)) continue;
            Recruit(sim, n);
            Organize(sim, n);
            NavalAi.Build(sim, n);
            NavalAi.Organize(sim, n);
            AirAi.Build(sim, n);
        }
        Peace(sim);
        ConflictAi(sim, forces);
        Brakes.Ai(sim);
        double tension = Tension(s, p);
        foreach (var n in s.Nations)
        {
            if (!Ai(s, n) || (n.Id + month) % p.AiIntervalMonths != 0) continue;
            ConsiderWar(sim, n, forces, tension);
        }
    }

    /// <summary>Land, naval and air strength per nation, for the AI's war decisions.</summary>
    public sealed record Forces(double[] Land, double[] Naval, double[] Air)
    {
        public static Forces Of(Simulation sim)
        {
            var s = sim.State;
            var land = new double[s.Nations.Count + 1];
            foreach (var a in s.Military.Armies) land[a.Owner] += MilitaryModel.ArmyPower(sim, a);
            var naval = new double[land.Length];
            foreach (var f in s.Military.Fleets) naval[f.Owner] += Meridian.Sim.Military.Naval.FleetPower(sim, f);
            var air = new double[land.Length];
            foreach (var w in s.Military.AirWings) air[w.Owner] += Meridian.Sim.Military.Air.AirPower(sim, w) + Meridian.Sim.Military.Air.GroundPower(sim, w);
            return new Forces(land, naval, air);
        }

        /// <summary>
        /// What a nation brings to a war: its armies, its air force, and its navy, which counts in full against a target
        /// across the sea and only partly in a war along a land border.
        /// </summary>
        public double Strength(MilitaryParams p, int nation, bool overseas)
            => Land[nation] + (overseas ? p.AiWarNavalOverseasWeight : p.AiWarNavalWeight) * Naval[nation] + p.AiWarAirWeight * Air[nation];
    }

    // ---- Forces ----

    /// <summary>Recruits toward the land budget, by the unit mix; disbands the weakest units when far over budget in peacetime.</summary>
    public static void Recruit(Simulation sim, NationState n, bool instant = false)
    {
        var s = sim.State;
        var p = MilitaryParams.For(sim.Content);
        var cat = MilitaryCatalog.For(sim.Content);
        var m = n.Military;
        double ci = MilitaryModel.CostIndex(p, s, n);
        double budget = MilitaryModel.LandBudget(p, n, ci);
        double upkeep = MilitaryModel.Upkeep(cat, p, s, n, ci);
        var counts = new double[cat.Units.Count];
        foreach (var a in s.Military.Armies) if (a.Owner == n.Id) foreach (var u in a.Units) counts[u.Type]++;
        foreach (var r in m.Training) counts[r.Type]++;
        double total = counts.Sum();
        int limit = instant ? 10000 : Math.Max(2, (int)(total * 0.1));
        double weights = cat.Units.Sum(t => t.AiWeight);
        var added = new List<int>();
        double preference = instant ? 1 : sim.Ai.Weight(n, n.Politics.Bias.Military);
        while (added.Count < limit)
        {
            // The type furthest below its share of the mix.
            int best = -1;
            double gap = double.MinValue;
            for (int i = 0; i < cat.Units.Count; i++)
            {
                double want = new Utility(cat.Units[i].AiWeight / weights * (total + 1), counts[i], preference).Score;
                if (cat.Units[i].AiWeight > 0 && want > gap) { gap = want; best = i; }
            }
            if (best < 0) break;
            var t = cat.Units[best];
            double cost = MilitaryModel.UnitUpkeep(p, t, ci);
            if (upkeep + cost > budget * p.AiRecruitFill) break;
            if (m.Manpower < t.Manpower) break;
            if (!instant && n.Economy.Treasury < MilitaryModel.RecruitCost(p, t, ci)) break;
            upkeep += cost;
            counts[best]++;
            total++;
            added.Add(best);
            if (!instant) sim.Ai.Record(n.Id, "Land", t.Name, "Largest affordable gap in planned mix", new(gap));
            if (instant) m.Manpower -= t.Manpower;
            else MilitaryActions.Recruit(sim, n.Id, best, 1, ci);
        }
        if (instant && added.Count > 0)
        {
            var army = MilitaryActions.Garrison(sim, n);
            foreach (var t in added) army.Units.Add(MilitaryActions.NewUnit(sim, n, t));
            MilitaryModel.Touch(s);
        }
        if (added.Count > 0 || MilitaryModel.AtWar(s, n.Id) || upkeep <= budget * p.AiDisbandOver) return;
        // Disband the weakest units until back under the line.
        var units = s.Military.Armies.Where(a => a.Owner == n.Id && !MilitaryActions.InBattle(s, a.Id))
            .SelectMany(a => a.Units.Select(u => (Army: a, Unit: u))).OrderBy(x => x.Unit.Strength).ThenBy(x => x.Unit.Id).ToList();
        foreach (var (a, u) in units)
        {
            if (upkeep <= budget * p.AiRecruitFill) break;
            upkeep -= MilitaryModel.UnitUpkeep(p, cat.Units[u.Type], ci);
            a.Units.Remove(u);
            m.Manpower = Math.Min(m.ManpowerMax, m.Manpower + u.Strength * cat.Units[u.Type].Manpower);
        }
        MilitaryModel.Touch(s);
    }

    /// <summary>Merges small stacks standing together, splits big ones and gives generals to large stacks.</summary>
    public static void Organize(Simulation sim, NationState n)
    {
        var s = sim.State;
        var p = MilitaryParams.For(sim.Content);
        var mine = s.Military.Armies.Where(a => a.Owner == n.Id && a.Contractor == 0 && !a.Retreating && !MilitaryActions.InBattle(s, a.Id)).OrderBy(a => a.Id).ToList();
        foreach (var g in mine.Where(a => a.Path.Count == 0).GroupBy(a => a.Location))
        {
            var list = g.OrderByDescending(a => a.Units.Count).ThenBy(a => a.Id).ToList();
            for (int i = 1; i < list.Count; i++)
                if (list[0].Units.Count + list[i].Units.Count <= p.AiStackSize) MilitaryActions.Merge(sim, list[0], list[i]);
        }
        foreach (var a in s.Military.Armies.Where(a => a.Owner == n.Id && a.Contractor == 0 && a.Units.Count > p.AiStackSize && a.Path.Count == 0 && !a.Retreating && !MilitaryActions.InBattle(s, a.Id)).ToList())
            while (a.Units.Count > p.AiStackSize && MilitaryActions.Split(sim, a) is not null) { }
        foreach (var a in s.Military.Armies.Where(a => a.Owner == n.Id && a.Contractor == 0 && a.General == 0 && a.Units.Count >= p.AiGeneralMinUnits).OrderBy(a => a.Id).ToList())
        {
            var free = s.Military.Generals.FirstOrDefault(g => g.Owner == n.Id && !s.Military.Armies.Any(x => x.General == g.Id));
            if (free is null)
            {
                if (MilitaryActions.HireProblem(sim, n.Id) is not null || n.Economy.Treasury < p.GeneralCost * 10) break;
                free = MilitaryActions.HireGeneral(sim, n.Id, s.Rng);
            }
            a.General = free.Id;
        }
    }

    // ---- Orders ----

    /// <summary>Provinces of ours bordering each neighbour, and who threatens us most.</summary>
    private static void PeaceOrders(Simulation sim, NationState n)
    {
        var s = sim.State;
        var armies = s.Military.Armies.Where(a => a.Owner == n.Id && !a.Retreating && !a.AtSea && a.Units.Count > 0).OrderByDescending(a => a.Units.Count).ThenBy(a => a.Id).ToList();
        if (armies.Count == 0) return;
        var posts = GuardPosts(sim, n);
        for (int i = 0; i < armies.Count; i++)
        {
            var a = armies[i];
            // one army per guard post (the largest facing the worst threat), the rest held at the capital
            int target = i < posts.Count && i < Math.Max(1, (int)Math.Ceiling(armies.Count * MilitaryParams.For(sim.Content).AiDefendBorderShare))
                ? posts[i] : n.Capital;
            if (target <= 0 || s.Province(target).Owner != n.Id) target = s.Provinces.FirstOrDefault(x => x.Owner == n.Id)?.Id ?? 0;
            if (target == 0 || a.Location == target || (a.Path.Count > 0 && a.Path[^1] == target)) continue;
            if (!MilitaryModel.CanEnter(s, n.Id, a.Location) || MilitaryActions.MoveProblem(sim, a, target) is null)
                MilitaryActions.Move(sim, a, target);
        }
    }

    /// <summary>For each threatening neighbour (military rival or disliked), our border province nearest their capital.</summary>
    public static List<int> GuardPosts(Simulation sim, NationState n)
    {
        var s = sim.State;
        var map = sim.Map;
        var threats = new SortedDictionary<int, double>();
        foreach (var pr in s.Provinces)
        {
            if (pr.Owner != n.Id) continue;
            foreach (var nb in MilitaryModel.Neighbours(map, pr.Id))
            {
                int o = s.Province(nb).Owner;
                if (o == 0 || o == n.Id || threats.ContainsKey(o)) continue;
                double t = DiplomacyModel.MilitaryRivals(s, n.Id, o) ? 2 : 0;
                double op = DiplomacyModel.Opinion(sim, n.Id, o);
                if (op < -25) t += 1 + -op / 100;
                if (DiplomacyModel.Allied(s, n.Id, o)) t = 0;
                threats[o] = t;
            }
        }
        var posts = new List<int>();
        foreach (var (o, t) in threats.Where(x => x.Value > 0).OrderByDescending(x => x.Value).ThenBy(x => x.Key))
        {
            int cap = s.Nation(o).Capital;
            int best = 0;
            double bestKm = double.MaxValue;
            foreach (var pr in s.Provinces)
            {
                if (pr.Owner != n.Id || WarAims.Demilitarized(s, n.Id, pr.Id)) continue;
                if (!MilitaryModel.Neighbours(map, pr.Id).Any(nb => s.Province(nb).Owner == o)) continue;
                double km = PoliticsModel.DistanceKm(map, pr.Id, cap);
                if (km < bestKm) { bestKm = km; best = pr.Id; }
            }
            if (best != 0) posts.Add(best);
        }
        return posts;
    }

    /// <summary>In war: attack weaker enemy armies, free our occupied land, occupy enemy provinces (war goal and capital first).</summary>
    private static void WarOrders(Simulation sim, NationState n)
        => WarOrders(sim, n, sim.State.Military.Armies.Where(a => a.Owner == n.Id && !a.Guard).ToList(), MilitaryParams.For(sim.Content).AiAttackRatio, null);

    /// <summary>
    /// Orders for a set of armies in war. Joint attacks under way come first. Then each army takes the best province it can win alone,
    /// and those left with nothing look for a stack to beat together. A player's front only leans toward its objective.
    /// </summary>
    internal static void WarOrders(Simulation sim, NationState n, IReadOnlyList<ArmyState> armies, double ratio, FrontState? player)
    {
        var s = sim.State;
        var p = MilitaryParams.For(sim.Content);
        var busy = Fronts.Continue(sim, n.Id, armies, ratio);
        var idle = new List<ArmyState>();
        var road = new HashSet<int>();
        if (player is { Objective: > 0 } && armies.Count > 0 && MilitaryModel.Path(sim, n.Id, armies.OrderByDescending(a => a.Units.Count).ThenBy(a => a.Id).First().Location, player.Objective) is { } way)
            road.UnionWith(way);
        var map = sim.Map;
        var memo = new Dictionary<int, bool>();
        bool Enter(int prov)
        {
            if (memo.TryGetValue(prov, out var ok)) return ok;
            return memo[prov] = MilitaryModel.CanEnter(s, n.Id, prov);
        }
        var claimed = new HashSet<int>();
        foreach (var a in armies.Where(a => !busy.Contains(a.Id) && !a.Retreating && !a.AtSea && a.Units.Count > 0).OrderByDescending(a => a.Units.Count).ThenBy(a => a.Id).ToList())
        {
            if (MilitaryActions.InBattle(s, a.Id)) continue;
            // Starved at the end of a long or raided supply line: fall back toward the depot to shorten it.
            if (a.SupplyQuality < p.AiSupplyFallback && a.SupplyRoute.Count > 1 && a.Path.Count == 0)
            {
                int back = a.SupplyRoute.LastOrDefault(x => x > 0 && x != a.Location && Enter(x));
                var walk = back > 0 ? MilitaryModel.Path(sim, n.Id, a.Location, a.SupplyRoute[0] > 0 ? a.SupplyRoute[0] : back) : null;
                if (walk is { Count: > 0 }) { a.Path = walk.Take(3).ToList(); a.Progress = 0; a.Objective = 0; continue; }
            }
            // Mid-way through a crossing (waiting to board or marching to a port): keep going while the target is worth it.
            if (a.Objective != 0 && a.Path.Any(x => x < 0) && StillWorth(sim, n.Id, a.Objective, MilitaryModel.ArmyPower(sim, a), p, ratio)) { claimed.Add(a.Objective); continue; }
            double ours = MilitaryModel.ArmyPower(sim, a);
            // Keep going if the objective is still worth it.
            if (a.Objective != 0 && a.Path.Count > 0 && StillWorth(sim, n.Id, a.Objective, ours, p, ratio)) { claimed.Add(a.Objective); continue; }
            var prev = new Dictionary<int, int> { [a.Location] = 0 };
            var depth = new Dictionary<int, int> { [a.Location] = 0 };
            var q = new Queue<int>();
            q.Enqueue(a.Location);
            int best = 0;
            double bestScore = 0;
            while (q.Count > 0)
            {
                int cur = q.Dequeue();
                int d = depth[cur];
                double score = Score(sim, n.Id, cur, ours, p, ratio) / (1 + d);
                if (score > 0 && road.Contains(cur)) score *= p.AiFrontObjective;
                if (claimed.Contains(cur)) score *= 0.5;
                if (score > bestScore) { bestScore = score; best = cur; }
                if (d >= p.AiSearchDepth) continue;
                foreach (var nb in MilitaryModel.Neighbours(map, cur))
                {
                    if (depth.ContainsKey(nb) || !Enter(nb)) continue;
                    depth[nb] = d + 1;
                    prev[nb] = cur;
                    // Do not walk through a stronger enemy army.
                    if (EnemyPower(sim, n.Id, nb) * ratio > ours) { if (Score(sim, n.Id, nb, ours, p, ratio) <= 0) continue; }
                    q.Enqueue(nb);
                }
            }
            if (best == 0 || best == a.Location)
            {
                // Nothing to do by land: cross the sea to an enemy goal or capital if we have the transports.
                int over = best == a.Location ? 0 : Landing(sim, n, a, ours, claimed, ratio);
                if (over != 0) { claimed.Add(over); continue; }
                a.Objective = best;
                if (best == 0) idle.Add(a);
                continue;
            }
            var path = new List<int>();
            for (int x = best; x != a.Location; x = prev[x]) path.Add(x);
            path.Reverse();
            if (a.Path.Count == 0 || a.Path[0] != path[0]) a.Progress = 0;
            a.Path = path;
            a.Objective = best;
            claimed.Add(best);
        }
        bool planned = (player is null || player.Target == 0) && Fronts.Plan(sim, n.Id, idle, ratio, player);
        if (player is not null && !planned && player.Target == 0)
        {
            player.Phase = idle.Count == armies.Count ? "hold" : "exploit";
            if (idle.Count > 0) Fronts.Hold(sim, player, idle);
        }
    }

    /// <summary>Sends the army across the sea to the best enemy war goal or capital it can beat; returns the target or 0.</summary>
    private static int Landing(Simulation sim, NationState n, ArmyState a, double ours, HashSet<int> claimed, double ratio)
    {
        var s = sim.State;
        var p = MilitaryParams.For(sim.Content);
        if (a.Units.Count < Math.Min(p.AiNavalLandingUnits, MilitaryModel.UnitCount(s, n.Id)) || Naval.FreeCapacity(sim, n.Id) < a.Units.Count) return 0;
        var targets = new SortedSet<int>();
        foreach (var wid in MilitaryModel.WarsOf(s, n.Id))
        {
            var w = MilitaryModel.War(s, wid)!;
            if (w.Side(n.Id) == 1) foreach (var g in w.Goal) targets.Add(g);
            foreach (var e in w.Side(n.Id) == 1 ? w.Defenders : w.Attackers)
                if (s.Nation(e).Capital > 0) targets.Add(s.Nation(e).Capital);
        }
        int best = 0;
        double bestKm = double.MaxValue;
        foreach (int t in targets)
        {
            if (claimed.Contains(t) || Score(sim, n.Id, t, ours, p, ratio) <= 0) continue;
            double km = Politics.PoliticsModel.DistanceKm(sim.Map, a.Location, t);
            if (km > p.AiNavalOverseasReachKm || km >= bestKm) continue;
            bestKm = km;
            best = t;
        }
        if (best == 0) return 0;
        var path = Naval.Route(sim, a, best);
        if (path is null || !path.Any(x => x < 0)) return 0;
        a.Path = path;
        a.Progress = 0;
        a.Objective = best;
        return best;
    }

    private static bool StillWorth(Simulation sim, int nation, int prov, double ours, MilitaryParams p, double ratio) => Score(sim, nation, prov, ours, p, ratio) > 0;

    internal static double EnemyPower(Simulation sim, int nation, int prov)
    {
        var s = sim.State;
        double sum = 0;
        foreach (var x in MilitaryModel.ArmiesIn(s, prov))
            if (!x.Retreating && MilitaryModel.AtWar(s, nation, x.Owner)) sum += MilitaryModel.ArmyPower(sim, x);
        return sum;
    }

    private static double Score(Simulation sim, int nation, int prov, double ours, MilitaryParams p, double ratio)
    {
        var s = sim.State;
        double enemy = EnemyPower(sim, nation, prov);
        if (enemy > 0) return ours >= ratio * enemy ? 3 : 0;
        var pr = s.Province(prov);
        if (pr.Controller != pr.Owner && (pr.Owner == nation || MilitaryModel.CoBelligerents(s, pr.Owner, nation)) && MilitaryModel.AtWar(s, nation, pr.Controller)) return 2;
        if (!MilitaryModel.HostileControl(s, nation, prov)) return 0;
        double v = 1;
        foreach (var wid in MilitaryModel.WarsOf(s, nation))
        {
            var w = MilitaryModel.War(s, wid)!;
            if (w.Goal.Contains(prov) && w.Side(nation) == 1) v += 1;
        }
        if (s.Nation(pr.Owner).Capital == prov) v += 1;
        if (s.Military.Occupations.Any(o => o.Province == prov && (o.Occupier == nation || MilitaryModel.CoBelligerents(s, o.Occupier, nation)))) v += 0.5;
        return v;
    }

    // ---- War and peace ----

    /// <summary>
    /// World tension: a multiplier on the AI's appetite for war that rises when the last decade saw fewer wars than the target
    /// and falls when it saw more, so that wars neither die out nor run away.
    /// </summary>
    public static double Tension(GameState s, MilitaryParams p)
    {
        int year = s.Clock.Date.Year;
        // Years of the window before the campaign began count as having run at the target rate. Counting them as calm made the
        // opening years eight times as warlike as normal (tension at its cap), so every hotspot went to war in early 1999.
        double before = Math.Clamp(10 - (year - s.Military.StartYear + 1), 0, 10);
        double expected = p.AiWarTargetDecade;
        double actual = s.Military.WarYears.Count(y => y > year - 10) + p.AiWarTargetDecade * before / 10;
        // A sudden run of wars cools tempers at once, not only when the whole decade has filled up.
        int recent = p.AiWarTensionRecentYears;
        if (before <= 0) actual = Math.Max(actual, s.Military.WarYears.Count(y => y > year - recent) * 10.0 / recent);
        return Math.Clamp(Math.Pow((expected + 1) / (actual + 1), p.AiWarTensionPower), p.AiWarTensionMin, p.AiWarTensionMax);
    }

    /// <summary>
    /// How freely border conflicts may escalate into war: a world already at war slows escalation as it slows declarations,
    /// down to a floor. Calm never speeds it up.
    /// </summary>
    public static double EscalationTension(GameState s, MilitaryParams p)
        => Math.Clamp(Tension(s, p), Math.Min(1, p.AiConflictEscalateMinTension), 1);

    /// <summary>
    /// The strength a war leader can count on against <paramref name="enemy"/>: its own forces, its allies' (only willing ones on the
    /// offensive) and, on the defensive, its guarantors' and those protectors' own allies at a further discount.
    /// </summary>
    public static double SideStrength(Simulation sim, Forces forces, int leader, bool offensive, int enemy, bool overseas)
    {
        var s = sim.State;
        var p = MilitaryParams.For(sim.Content);
        double sum = forces.Strength(p, leader, overseas);
        var counted = new HashSet<int> { leader, enemy };
        var first = new List<int>();
        foreach (var x in DiplomacyModel.Allies(s, leader))
        {
            if (!s.Nation(x).Exists || DiplomacyModel.Allied(s, x, enemy)) continue;
            if (offensive && !(DiplomacyModel.Opinion(sim, x, leader) >= p.AiCallOffensiveOpinion && DiplomacyModel.Opinion(sim, x, enemy) <= p.AiCallOffensiveTargetOpinion)) continue;
            if (!counted.Add(x)) continue;
            sum += p.AiWarAllyWeight * forces.Strength(p, x, overseas);
            first.Add(x);
        }
        if (offensive) return sum;
        foreach (var t in s.Diplomacy.Treaties.Where(t => t.Kind == "guarantee" && t.B == leader))
        {
            if (!s.Nation(t.A).Exists || !counted.Add(t.A)) continue;
            sum += p.AiWarAllyWeight * forces.Strength(p, t.A, overseas);
            first.Add(t.A);
        }
        // A defender's protectors bring their own allies, at a further discount.
        foreach (var x in first)
            foreach (var y in DiplomacyModel.Allies(s, x))
            {
                if (!s.Nation(y).Exists || DiplomacyModel.Allied(s, y, enemy) || !counted.Add(y)) continue;
                sum += p.AiWarAllyWeight * p.AiWarSecondAllyWeight * forces.Strength(p, y, overseas);
            }
        return sum;
    }

    private static void ConsiderWar(Simulation sim, NationState n, Forces forces, double tension)
    {
        var s = sim.State;
        var p = MilitaryParams.For(sim.Content);
        var m = n.Military;
        if (MilitaryModel.AtWar(s, n.Id) || m.WarExhaustion > p.AiWarExhaustionMax) return;
        if (MilitaryModel.UnitCount(s, n.Id) < p.AiWarMinUnits) return;
        var land = DiplomacyActions.LandSet(sim);
        var pc = PoliticsCatalog.For(sim.Content);
        bool hawk = PoliticsModel.Traits(pc, n.Politics).Any(t => t.Id == "hawk");
        bool dove = PoliticsModel.Traits(pc, n.Politics).Any(t => t.Id == "dove");
        // Overseas wars need transports for a landing force and a target within reach.
        bool canLand = Naval.Capacity(sim, n.Id) >= p.AiWarMinUnits;
        foreach (var o in s.Nations)
        {
            if (!o.Exists || o.Id == n.Id) continue;
            if (Deterrence.Strategy.Protected(s, o.Id, n.Id)) continue;
            bool overseas = !DiplomacyActions.Touching(land, n.Id, o.Id);
            if (overseas && (!canLand || n.Capital <= 0 || o.Capital <= 0
                || Politics.PoliticsModel.DistanceKm(sim.Map, n.Capital, o.Capital) > p.AiNavalOverseasReachKm || Naval.HomeZone(sim, o) == 0)) continue;
            double op = DiplomacyModel.Opinion(sim, n.Id, o.Id);
            // The most justified cause we have. Quiet times (tension above 1) lower the bar, down to weak causes.
            string? cb = null;
            double just = 0;
            // Land claimed by a national focus is a thinner cause than a homeland lost: it does not outrank an old rivalry.
            bool thin = MilitaryModel.OnlyFocusClaim(s, n.Id, o.Id);
            foreach (var c in MilitaryModel.CasusBelli(sim, n.Id, o.Id))
            {
                double j = MilitaryModel.Justification(p, c, op);
                if (j < p.AiWarJustified / Math.Max(1, tension)) continue;
                // A justified cause with something concrete to win beats plain rivalry, however bitter.
                double rank = c is "rival" or "none" || c == "claim" && thin ? j : j + 10;
                if (rank > just) { cb = c; just = rank; }
            }
            if (just > 10) just -= 10;
            if (cb is null || MilitaryModel.WarProblem(sim, n.Id, o.Id, cb) is not null) continue;
            double ours = SideStrength(sim, forces, n.Id, true, o.Id, overseas), theirs = SideStrength(sim, forces, o.Id, false, n.Id, overseas);
            // ...and a smaller edge in strength (never less than parity)
            double ratio = Math.Max(1, p.AiWarPowerRatio / Math.Sqrt(Math.Max(1, tension)));
            if (ours < ratio * Math.Max(theirs, 0.01)) continue;
            double chance = p.AiWarChance * cb switch { "claim" => thin ? Ideas.FocusCatalog.For(sim.Content).Rules.AiClaimWar : p.AiWarClaimFactor, "council" => p.AiWarCouncilFactor, "none" => p.AiWarNoCauseFactor, "rival" => p.AiWarRivalFactor, _ => p.AiWarAimFactor };
            // A justified war can always be declared: a world already at war only slows it, down to a floor. Weak causes need quiet times.
            chance *= just >= p.AiWarJustified ? Math.Max(tension, p.AiWarJustifiedMinTension) : tension;
            if (Deterrence.Strategy.Gap(s, o)) chance *= sim.Content.Defines.GetDouble("deterrence.ai_gap_factor");
            if (Deterrence.Strategy.Umbrella(s, o.Id, n.Id)) chance *= sim.Content.Defines.GetDouble("deterrence.umbrella_factor");
            if (overseas) chance *= p.AiNavalOverseasFactor;
            if (hawk) chance *= p.AiWarHawkFactor;
            if (dove) chance /= p.AiWarHawkFactor;
            chance *= Leaders.War(sim, n, o.Id);
            if (Ideas.Ambitions.AiGoal(sim, n) is "land" or "puppets" or "reclaim") chance *= Ideas.FocusCatalog.For(sim.Content).Rules.AiAmbitionWar;
            // Fear of sanctions and coalitions.
            chance *= Brakes.WarRisk(sim, n.Id, just >= p.AiWarJustified);
            var value = sim.Ai.Foreign(n, o, chance);
            if (!s.Rng.Chance(value.Score)) continue;
            sim.Ai.Record(n.Id, "Conflict", $"War with {o.Name}", $"{cb} cause, relative power and coalition risk", value);
            MilitaryActions.DeclareWar(sim, n.Id, o.Id, cb);
            return;
        }
        ConsiderConflict(sim, n, forces.Land, land, hawk, dove);
    }

    /// <summary>A grievance short of war: a border conflict with a disliked neighbour we can hold our own against.</summary>
    private static void ConsiderConflict(Simulation sim, NationState n, double[] powers, HashSet<(int, int)> land, bool hawk, bool dove)
    {
        var s = sim.State;
        var p = MilitaryParams.For(sim.Content);
        if (Conflicts.InConflict(s, n.Id)) return;
        foreach (var o in s.Nations)
        {
            if (!o.Exists || o.Id == n.Id || !DiplomacyActions.Touching(land, n.Id, o.Id)) continue;
            if (DiplomacyModel.Opinion(sim, n.Id, o.Id) > p.AiConflictOpinion) continue;
            if (powers[n.Id] < p.AiConflictPowerRatio * Math.Max(powers[o.Id], 0.01)) continue;
            if (Conflicts.StartProblem(sim, n.Id, o.Id) is not null) continue;
            double chance = p.AiConflictChance;
            if (Deterrence.Strategy.Umbrella(s, o.Id, n.Id)) chance *= sim.Content.Defines.GetDouble("deterrence.umbrella_factor");
            if (hawk) chance *= p.AiWarHawkFactor;
            if (dove) chance /= p.AiWarHawkFactor;
            var value = sim.Ai.Foreign(n, o, chance);
            if (!s.Rng.Chance(value.Score)) continue;
            sim.Ai.Record(n.Id, "Conflict", $"Dispute with {o.Name}", "Border friction and relative power", value);
            Conflicts.Start(sim, n.Id, o.Id);
            return;
        }
    }

    /// <summary>
    /// Conflict AI, monthly: a side escalates to formal war when its cause is justified, it is winning and it is strong enough;
    /// a side that is losing offers a ceasefire, which the other accepts unless it is clearly winning a young conflict.
    /// </summary>
    private static void ConflictAi(Simulation sim, Forces forces)
    {
        var s = sim.State;
        var p = MilitaryParams.For(sim.Content);
        foreach (var c in s.Military.Conflicts.ToList())
        {
            foreach (int n in new[] { c.A, c.B })
            {
                if (!s.Military.Conflicts.Contains(c)) break;
                if (!Ai(s, s.Nation(n))) continue;
                int other = c.A == n ? c.B : c.A;
                double mine = c.A == n ? c.Score : -c.Score;
                string cb = Conflicts.BestCb(sim, n, other);
                bool justified = MilitaryModel.Justification(p, cb, DiplomacyModel.Opinion(sim, n, other)) >= p.AiWarJustified;
                var escalation = new Utility(mine, p.AiConflictEscalateScore);
                if (justified && !Deterrence.Strategy.Protected(s, other, n) && escalation.Score >= 0
                    && SideStrength(sim, forces, n, true, other, false) >= p.AiWarPowerRatio * Math.Max(SideStrength(sim, forces, other, false, n, false), 0.01)
                    && Conflicts.EscalateProblem(sim, n, c) is null
                    && s.Rng.Chance(p.AiConflictEscalateChance * EscalationTension(s, p) * (Deterrence.Strategy.Umbrella(s, other, n) ? sim.Content.Defines.GetDouble("deterrence.umbrella_factor") : 1)))
                {
                    sim.Ai.Record(n, "Conflict", $"Escalate against {s.Nation(other).Name}", "Advantage above escalation threshold", escalation);
                    Conflicts.Escalate(sim, c, n);
                    break;
                }
                if (s.IsHuman(other))
                {
                    // The player decides: a losing or tired AI asks, and asks again only after a while.
                    var wp = WarAimParams.For(sim.Content);
                    if ((mine <= p.AiConflictCeasefireScore || mine <= 0 && c.Months >= p.AiConflictAcceptMonths) && c.OfferTo == 0 && (c.RefusedDay == 0 || Today(s) - c.RefusedDay >= 3 * wp.CeasefireOfferDays))
                    {
                        c.OfferTo = other;
                        c.OfferUntil = Today(s) + wp.CeasefireOfferDays;
                        MilitaryModel.Touch(s);
                        MilitaryActions.Log(sim, "ceasefire_offered", n, other, $"{s.Nation(n).Name} asks {s.Nation(other).Name} for a ceasefire in the {c.Name}.");
                    }
                    continue;
                }
                if (mine <= p.AiConflictCeasefireScore && Conflicts.CeasefireAccepted(sim, c, other))
                {
                    sim.Ai.Record(n, "Conflict", $"Ceasefire with {s.Nation(other).Name}", "Losses above tolerance", new(-mine, -p.AiConflictCeasefireScore));
                    Conflicts.Ceasefire(sim, c);
                    break;
                }
            }
        }
    }

    private static void Peace(Simulation sim)
    {
        var s = sim.State;
        var p = MilitaryParams.For(sim.Content);
        foreach (var w in s.Military.Wars.OrderBy(w => w.Id).ToList())
        {
            if (!s.Military.Wars.Contains(w)) continue;
            double years = (Today(s) - w.StartDay) / 365.25;
            if (years >= p.WarMaxYears && !s.IsHuman(w.AttackerLeader) && !s.IsHuman(w.DefenderLeader))
            {
                MilitaryActions.MakePeace(sim, w, w.AttackerLeader, new[] { new PeaceTerm { Kind = "white" } });
                continue;
            }
            bool done = false;
            foreach (int leader in new[] { w.AttackerLeader, w.DefenderLeader })
            {
                if (done || s.IsHuman(leader)) continue;
                int other = leader == w.AttackerLeader ? w.DefenderLeader : w.AttackerLeader;
                double ws = MilitaryModel.WarscoreFor(w, leader);
                List<PeaceTerm>? terms = null;
                var settlement = new Utility(ws, p.AiPeaceMinWarscore);
                if (settlement.Score >= 0 && Pressing(sim, w, leader, ws, years)) continue;
                if (settlement.Score >= 0) terms = Demands(sim, w, leader, ws + p.PeaceExhaustionWeight * s.Nation(other).Military.WarExhaustion);
                else if (Math.Abs(ws) < p.WhitePeaceWarscore && (years * 12 >= p.WhitePeaceMonths || s.Nation(leader).Military.WarExhaustion >= p.WhitePeaceExhaustion))
                    terms = new List<PeaceTerm> { new() { Kind = "white" } };
                else if (ws <= -p.AiPeaceMinWarscore && s.Nation(leader).Military.WarExhaustion >= p.WhitePeaceExhaustion)
                    terms = new List<PeaceTerm> { new() { Kind = "white" } };
                if (terms is null || terms.Count == 0) continue;
                if (s.IsHuman(other))
                {
                    if (!s.Military.Offers.Any(o => o.War == w.Id && o.From == leader))
                        s.Military.Offers.Add(new PeaceOffer { Id = s.Military.NextOffer++, War = w.Id, From = leader, To = other, Terms = terms, ExpiresDay = Today(s) + p.PeaceOfferDays });
                    continue;
                }
                if (MilitaryModel.PeaceAcceptance(sim, w, leader, terms).Accept)
                {
                    sim.Ai.Record(leader, "Peace", $"Settle with {s.Nation(other).Name}",
                        settlement.Score >= 0 ? "Enough leverage for terms" : "Exhaustion or stalemate", settlement);
                    MilitaryActions.MakePeace(sim, w, leader, terms);
                    done = true;
                }
            }
            if (done || !s.Military.Wars.Contains(w)) continue;
            foreach (var x in w.Attackers.Skip(1).Concat(w.Defenders.Skip(1)).ToList())
                if (!s.IsHuman(x) && s.Nation(x).Military.WarExhaustion >= p.AiSeparatePeaceExhaustion) MilitaryActions.SeparatePeace(sim, w, x);
        }
    }

    /// <summary>
    /// A winner keeps fighting for its war goal while it has time and strength: an attacker until it holds its goal provinces (or the
    /// enemy capital), a defender until its own land is clear. Settling at the first sign of advantage left wars ending in
    /// reparations before any province changed hands.
    /// </summary>
    public static bool Pressing(Simulation sim, WarState w, int leader, double ws, double years)
    {
        var s = sim.State;
        var p = MilitaryParams.For(sim.Content);
        if (years * 12 >= p.AiPeacePressMonths || ws >= p.AiPeacePressWarscore || s.Nation(leader).Military.WarExhaustion >= p.AiPeacePressExhaustion) return false;
        if (leader == w.AttackerLeader)
        {
            // Holding one of five claimed provinces is not victory: fight on for most of them.
            if (w.Goal.Count == 0) return !MilitaryModel.GoalHeld(s, w);
            return w.Goal.Count(x => w.Attackers.Contains(s.Province(x).Controller)) < p.AiPeacePressGoalShare * w.Goal.Count;
        }
        return s.Provinces.Any(x => x.Owner == leader && x.Controller != leader && w.Attackers.Contains(x.Controller));
    }

    /// <summary>What a winning AI asks for within its budget: the war goal first, then held provinces that border its own land.</summary>
    public static List<PeaceTerm> Demands(Simulation sim, WarState w, int winner, double budget)
    {
        var s = sim.State;
        var p = MilitaryParams.For(sim.Content);
        var cat = MilitaryCatalog.For(sim.Content);
        int loser = winner == w.AttackerLeader ? w.DefenderLeader : w.AttackerLeader;
        var mySide = winner == w.AttackerLeader ? w.Attackers : w.Defenders;
        var terms = new List<PeaceTerm>();
        double cost = 0;
        bool TryAdd(PeaceTerm t)
        {
            double c = MilitaryModel.TermCost(sim, w, winner, t);
            if (cost + c > budget) return false;
            terms.Add(t);
            if (MilitaryModel.TermsProblem(sim, w, winner, terms) is not null) { terms.RemoveAt(terms.Count - 1); return false; }
            cost += c;
            return true;
        }
        string goal = winner == w.AttackerLeader ? cat.Cb(w.Cb)?.Goal ?? "humiliate" : "humiliate";
        if (s.Nation(loser).Strategic.Project == Deterrence.Project.Acquisition) TryAdd(new PeaceTerm { Kind = "end_program" });
        if (goal == "disarm") TryAdd(new PeaceTerm { Kind = "disarm" });
        // What the war was for comes first.
        if (goal is "independence" or "concession" or "orbit_rights") TryAdd(new PeaceTerm { Kind = goal });
        if (goal == "protect" && !TryAdd(new PeaceTerm { Kind = "regime_change" })) TryAdd(new PeaceTerm { Kind = "disarm" });
        // A small neighbour we fully hold can be swallowed; a weak one whose capital we hold can be controlled.
        if (goal is "claim" or "humiliate")
        {
            bool grasping = Leaders.Grasping(sim, s.Nation(winner));
            if (grasping && TryAdd(new PeaceTerm { Kind = "annex" })) return terms;
            // Land we went to war for is worth more than control over a government.
            if (w.Goal.Count == 0 || winner != w.AttackerLeader) TryAdd(new PeaceTerm { Kind = "puppet" });
        }
        // Provinces: held by our side, owned by the loser, touching land we own (or will own), most valuable first.
        var held = s.Provinces.Where(x => x.Owner == loser && mySide.Contains(x.Controller)).Select(x => x.Id).ToList();
        var owned = new HashSet<int>(s.Provinces.Where(x => x.Owner == winner).Select(x => x.Id));
        var goalSet = new HashSet<int>(winner == w.AttackerLeader ? w.Goal : new List<int>());
        bool added = true;
        while (added)
        {
            added = false;
            foreach (var x in held.Where(x => !owned.Contains(x) && MilitaryModel.Neighbours(sim.Map, x).Any(owned.Contains))
                         .OrderByDescending(x => goalSet.Contains(x)).ThenByDescending(x => s.Province(x).Gdp).ThenBy(x => x).ToList())
            {
                if (TryAdd(new PeaceTerm { Kind = "province", Province = x })) { owned.Add(x); added = true; }
            }
        }
        // Security on the border, then profit, then pride.
        if (goal != "protect") TryAdd(new PeaceTerm { Kind = "demilitarize" });
        if (goal != "protect") TryAdd(new PeaceTerm { Kind = "concession" });
        if (Ages.AgeRules.Held(s, loser) > 0) TryAdd(new PeaceTerm { Kind = "orbit_rights" });
        if (goal is "humiliate" or "claim") { TryAdd(new PeaceTerm { Kind = "reparations" }); TryAdd(new PeaceTerm { Kind = "humiliate" }); }
        if (terms.Count == 0 || goal == "concession") TryAdd(new PeaceTerm { Kind = "trade_access" });
        return terms;
    }
}
