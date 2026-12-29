using Meridian.Sim.Finance;
using Meridian.Sim.Core;
using Meridian.Sim.Diplomacy;
using Meridian.Sim.Economy;
using Meridian.Sim.Naming;
using Meridian.Sim.Politics;
using Meridian.Sim.World;

namespace Meridian.Sim.Military;

/// <summary>Things that change armies and wars: recruiting, generals, moving, declaring war, calls to arms, peace and conquest.</summary>
public static class MilitaryActions
{
    private static int Today(GameState s) => s.Clock.Date.DayNumber;

    public static void Log(Simulation sim, string kind, int a, int b, string text)
    {
        var p = MilitaryParams.For(sim.Content);
        var w = sim.State.Military;
        w.Events.Add(new WarEvent { Day = Today(sim.State), Kind = kind, A = a, B = b, Text = text });
        if (w.Events.Count > p.EventLog) w.Events.RemoveRange(0, w.Events.Count - p.EventLog);
    }

    public static string Ordinal(int n)
    {
        string suf = (n % 100) is 11 or 12 or 13 ? "th" : (n % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" };
        return n + suf;
    }

    // ---- Armies ----

    public static ArmyState NewArmy(Simulation sim, int owner, int location)
    {
        var p = MilitaryParams.For(sim.Content);
        var s = sim.State;
        var nm = s.Nation(owner).Military;
        int num = nm.NextArmyNumber++;
        var pattern = p.ArmyNames[(num - 1) / 10 % p.ArmyNames.Length];
        var a = new ArmyState
        {
            Id = s.Military.NextArmy++, Owner = owner, Location = location, ArrivedDay = Today(s),
            Name = pattern.Replace("{ord}", Ordinal(num)).Replace("{adj}", s.Nation(owner).Adjective),
        };
        s.Military.Armies.Add(a);
        MilitaryModel.Touch(s);
        return a;
    }

    public static UnitState NewUnit(Simulation sim, NationState n, int type)
    {
        var cat = MilitaryCatalog.For(sim.Content);
        var p = MilitaryParams.For(sim.Content);
        return new UnitState { Id = sim.State.Military.NextUnit++, Type = type, Strength = 1, Morale = MilitaryModel.MaxMorale(p, cat.Units[type], n, null) };
    }

    public static void RemoveArmy(Simulation sim, ArmyState a)
    {
        var s = sim.State;
        s.Military.Armies.Remove(a);
        foreach (var b in s.Military.Battles) { b.Attackers.Remove(a.Id); b.Defenders.Remove(a.Id); }
        MilitaryModel.Touch(s);
    }

    /// <summary>A standing army of ours at the capital to receive new units, or a new one.</summary>
    public static ArmyState Garrison(Simulation sim, NationState n)
    {
        var s = sim.State;
        int cap = n.Capital > 0 && s.Province(n.Capital).Owner == n.Id ? n.Capital : s.Provinces.FirstOrDefault(x => x.Owner == n.Id)?.Id ?? n.Capital;
        var a = s.Military.Armies.FirstOrDefault(x => x.Owner == n.Id && x.Contractor == 0 && x.Location == cap && x.Path.Count == 0 && !x.Retreating && !InBattle(s, x.Id));
        return a ?? NewArmy(sim, n.Id, cap);
    }

    public static bool InBattle(GameState s, int army) => s.Military.Battles.Any(b => b.Attackers.Contains(army) || b.Defenders.Contains(army));

    public static string? RecruitProblem(Simulation sim, int nation, int type, int count)
    {
        var cat = MilitaryCatalog.For(sim.Content);
        var p = MilitaryParams.For(sim.Content);
        var s = sim.State;
        if (!DiplomacyActions.Valid(s, nation)) return "No such nation.";
        if (type < 0 || type >= cat.Units.Count) return "No such unit type.";
        if (count < 1 || count > 50) return "Recruit between 1 and 50 units at a time.";
        var n = s.Nation(nation);
        var t = cat.Units[type];
        if (n.Military.Manpower < t.Manpower * count) return $"Not enough manpower ({n.Military.Manpower / 1000:0}k of {t.Manpower * count / 1000:0}k).";
        double cost = MilitaryModel.RecruitCost(p, t, MilitaryModel.CostIndex(p, s, n)) * count;
        if (n.Economy.Treasury < cost) return $"Not enough money ({cost:0.0} bn needed).";
        return null;
    }

    public static void Recruit(Simulation sim, int nation, int type, int count, double? costIndex = null)
    {
        var cat = MilitaryCatalog.For(sim.Content);
        var p = MilitaryParams.For(sim.Content);
        var s = sim.State;
        var n = s.Nation(nation);
        var t = cat.Units[type];
        double ci = costIndex ?? MilitaryModel.CostIndex(p, s, n);
        Meridian.Sim.Finance.Ledger.Post(n.Economy, "Recruitment", -(MilitaryModel.RecruitCost(p, t, ci) * count));
        n.Military.Manpower = Math.Max(0, n.Military.Manpower - t.Manpower * count);
        for (int i = 0; i < count; i++) n.Military.Training.Add(new RecruitState { Type = type, ReadyDay = Today(s) + p.TrainingDays });
        s.EconomyRevision++;
    }

    /// <summary>Units that finished training join the garrison at the capital.</summary>
    public static void FinishTraining(Simulation sim, NationState n)
    {
        int today = Today(sim.State);
        if (n.Military.Training.Count == 0 || n.Military.Training[0].ReadyDay > today) return;
        var ready = n.Military.Training.Where(r => r.ReadyDay <= today).ToList();
        n.Military.Training.RemoveAll(r => r.ReadyDay <= today);
        var a = Garrison(sim, n);
        foreach (var r in ready) a.Units.Add(NewUnit(sim, n, r.Type));
        MilitaryModel.Touch(sim.State);
    }

    public static void DisbandArmy(Simulation sim, ArmyState a)
    {
        var cat = MilitaryCatalog.For(sim.Content);
        var n = sim.State.Nation(a.Owner);
        foreach (var u in a.Units) n.Military.Manpower = Math.Min(n.Military.ManpowerMax, n.Military.Manpower + u.Strength * cat.Units[u.Type].Manpower);
        RemoveArmy(sim, a);
    }

    public static ArmyState? Split(Simulation sim, ArmyState a)
    {
        if (a.Units.Count < 2) return null;
        var b = NewArmy(sim, a.Owner, a.Location);
        b.ArrivedDay = a.ArrivedDay;
        int half = a.Units.Count / 2;
        // Give the new army every other unit so both keep a mix of types.
        var moved = a.Units.Where((u, i) => i % 2 == 1).Take(half).ToList();
        foreach (var u in moved) { a.Units.Remove(u); b.Units.Add(u); }
        MilitaryModel.Touch(sim.State);
        return b;
    }

    public static void Merge(Simulation sim, ArmyState into, ArmyState from)
    {
        into.Units.AddRange(from.Units);
        if (into.General == 0) into.General = from.General;
        from.Units.Clear();
        from.General = 0;
        RemoveArmy(sim, from);
    }

    public static string? MoveProblem(Simulation sim, ArmyState a, int province)
    {
        var s = sim.State;
        if (province < 1 || province > s.Provinces.Count) return "No such province.";
        if (a.Retreating) return "The army is retreating.";
        if (InBattle(s, a.Id)) return "The army is in battle.";
        if (a.Units.Count == 0) return "The army has no units.";
        if (a.AtSea) return "The army is at sea.";
        if (!MilitaryModel.CanEnter(s, a.Owner, province)) return "We have no access there.";
        if (province != a.Location && Naval.Route(sim, a, province) is null)
            return Naval.FreeCapacity(sim, a.Owner) < a.Units.Count ? $"No land route there, and too few transports to carry {a.Units.Count} units by sea." : "No route there.";
        return null;
    }

    /// <summary>Orders an army to a province, by land or, with transports, across the sea.</summary>
    public static void Move(Simulation sim, ArmyState a, int province)
    {
        if (a.AtSea) return;
        var path = province == a.Location ? new List<int>() : Naval.Route(sim, a, province);
        if (path is null) return;
        if (a.Path.Count == 0 || path.Count == 0 || a.Path[0] != path.FirstOrDefault()) a.Progress = 0;
        a.Path = path;
    }

    /// <summary>Sends a beaten army to the nearest safe province; an army with nowhere to go is destroyed.</summary>
    public static void Retreat(Simulation sim, ArmyState a)
    {
        var s = sim.State;
        var prev = new Dictionary<int, int> { [a.Location] = 0 };
        var q = new Queue<(int P, int D)>();
        q.Enqueue((a.Location, 0));
        int found = 0;
        while (q.Count > 0 && found == 0)
        {
            var (cur, d) = q.Dequeue();
            if (d >= 20) break;
            foreach (var nb in MilitaryModel.Neighbours(sim.Map, cur).OrderBy(x => x))
            {
                if (prev.ContainsKey(nb) || !MilitaryModel.CanEnter(s, a.Owner, nb)) continue;
                prev[nb] = cur;
                bool hostileArmy = MilitaryModel.ArmiesIn(s, nb).Any(x => MilitaryModel.AtWar(s, x.Owner, a.Owner));
                if (!hostileArmy && !MilitaryModel.HostileControl(s, a.Owner, nb)) { found = nb; break; }
                if (!hostileArmy) q.Enqueue((nb, d + 1));
            }
        }
        if (found == 0)
        {
            Log(sim, "destroyed", a.Owner, 0, $"{s.Nation(a.Owner).Adjective} {a.Name} is surrounded and destroyed.");
            var n = s.Nation(a.Owner);
            var cat = MilitaryCatalog.For(sim.Content);
            foreach (var u in a.Units) n.Military.LossesThisMonth += u.Strength * cat.Units[u.Type].Manpower;
            RemoveArmy(sim, a);
            return;
        }
        var path = new List<int>();
        for (int x = found; x != a.Location; x = prev[x]) path.Add(x);
        path.Reverse();
        a.Path = path;
        a.Progress = 0;
        a.Retreating = true;
        a.Objective = 0;
    }

    // ---- Generals ----

    public static string? HireProblem(Simulation sim, int nation)
    {
        var p = MilitaryParams.For(sim.Content);
        var s = sim.State;
        if (!DiplomacyActions.Valid(s, nation)) return "No such nation.";
        return s.Nation(nation).Economy.Treasury < p.GeneralCost ? $"Not enough money ({p.GeneralCost:0.0} bn needed)." : null;
    }

    public static GeneralState HireGeneral(Simulation sim, int nation, Rng rng)
    {
        var p = MilitaryParams.For(sim.Content);
        var cat = MilitaryCatalog.For(sim.Content);
        var s = sim.State;
        var n = s.Nation(nation);
        int Skill() => Math.Min(rng.NextInt(0, p.GeneralSkillMax + 1), rng.NextInt(0, p.GeneralSkillMax + 1));
        var g = new GeneralState
        {
            Id = s.Military.NextGeneral++, Owner = nation, HiredDay = Today(s),
            Name = PoliticsActions.PersonName(NamingData.Load(sim.Content), n.Politics.Culture, rng),
            Attack = Skill(), Defense = Skill(), Trait = rng.NextInt(0, cat.Traits.Count),
        };
        s.Military.Generals.Add(g);
        Meridian.Sim.Finance.Ledger.Post(n.Economy, "Generals", -(p.GeneralCost));
        return g;
    }

    public static void Assign(GameState s, ArmyState a, int general)
    {
        foreach (var x in s.Military.Armies) if (x.General == general && general != 0) x.General = 0;
        a.General = general;
    }

    // ---- War ----

    public static string WarName(GameState s, int attacker, int defender)
    {
        string baseName = $"{s.Nation(attacker).Adjective}–{s.Nation(defender).Adjective} War";
        int same = s.Military.History.Count(h => h.Name.EndsWith(baseName, StringComparison.Ordinal)) + s.Military.Wars.Count(w => w.Name.EndsWith(baseName, StringComparison.Ordinal));
        return same == 0 ? baseName : $"{Ordinal(same + 1)} {baseName}";
    }

    public static WarState DeclareWar(Simulation sim, int attacker, int defender, string cb)
    {
        var s = sim.State;
        var p = MilitaryParams.For(sim.Content);
        var def = MilitaryCatalog.For(sim.Content).Cb(cb)!;
        // A target already at war: we join the war against it rather than start a second one.
        var joined = JoinableWar(sim, attacker, defender);
        if (joined is not null)
        {
            var mine = joined.Side(defender) == 1 ? joined.Defenders : joined.Attackers;
            mine.Add(attacker);
            MilitaryModel.Touch(s);
            WarCosts(sim, def, attacker, defender, cb);
            Log(sim, "joined", attacker, defender, $"{s.Nation(attacker).Name} joins the {joined.Name} against {s.Nation(defender).Name} ({def.Name}).");
            return joined;
        }
        var w = new WarState
        {
            Id = s.Military.NextWar++, Name = WarName(s, attacker, defender), Attackers = { attacker }, Defenders = { defender }, Cb = cb, StartDay = Today(s),
            Goal = WarAims.Goal(sim, attacker, defender, cb),
        };
        s.Military.Wars.Add(w);
        s.Military.WarYears.Add(s.Clock.Date.Year);
        MilitaryModel.Touch(s);

        WarCosts(sim, def, attacker, defender, cb);
        Log(sim, "war", attacker, defender, $"{s.Nation(attacker).Name} declares war on {s.Nation(defender).Name} ({def.Name}).");

        CallToArms(sim, w, defensive: true);
        Brakes.CoalitionCall(sim, w);
        CallToArms(sim, w, defensive: false);
        MergeWars(sim);
        return s.Military.Wars.Contains(w) ? w : s.Military.Wars.First(x => x.Involves(attacker) && x.Involves(defender));
    }

    /// <summary>What declaring war costs the attacker: legitimacy and world opinion for a weak cause, the target's hatred, and any access treaty.</summary>
    private static void WarCosts(Simulation sim, CasusBelliDef def, int attacker, int defender, string cb)
    {
        var s = sim.State;
        var p = MilitaryParams.For(sim.Content);
        var an = s.Nation(attacker);
        if (def.Legitimacy != 0) an.Politics.Legitimacy = PoliticsModel.Clamp100(an.Politics.Legitimacy + def.Legitimacy);
        if (def.WorldOpinion != 0)
            foreach (var x in s.Nations.Where(x => x.Exists && x.Id != attacker)) AddOrMerge(s, x.Id, attacker, "unjust_war", def.WorldOpinion, p.NoCauseDecay);
        AddOrMerge(s, defender, attacker, "war", p.WarOpinion, p.WarOpinionDecay);
        // Leaving a broken guarantee or alliance with the target is impossible (checked), but an access treaty ends.
        foreach (var t in s.Diplomacy.Treaties.Where(t => t.Kind == "access" && (t.A == attacker && t.B == defender || t.A == defender && t.B == attacker)).ToList())
            s.Diplomacy.Treaties.Remove(t);
        DiplomacyModel.Touch(s);
    }

    /// <summary>
    /// The oldest war the target fights that we could join on the side against it: not too big, and with nobody on the target's side
    /// we are allied to, at peace with by treaty or under a truce with.
    /// </summary>
    public static WarState? JoinableWar(Simulation sim, int nation, int target)
    {
        var s = sim.State;
        var p = MilitaryParams.For(sim.Content);
        foreach (var w in s.Military.Wars)
        {
            int side = w.Side(target);
            if (side == 0 || w.Involves(nation) || w.Attackers.Count + w.Defenders.Count >= p.WarMergeMax) continue;
            var foes = side == 1 ? w.Attackers : w.Defenders;
            var friends = side == 1 ? w.Defenders : w.Attackers;
            if (foes.Any(f => f != target && (DiplomacyModel.Allied(s, nation, f) || DiplomacyModel.HasTreaty(s, "non_aggression", nation, f) || MilitaryModel.HasTruce(s, nation, f)))) continue;
            if (friends.Any(f => MilitaryModel.AtWar(s, nation, f))) continue;
            return w;
        }
        return null;
    }

    /// <summary>
    /// Wars that share an actual participant can merge. Bloc membership alone is insufficient. They merge only if nobody would end up on both sides and no one would fight an ally,
    /// and up to the size limit. The older war absorbs the newer one; warscore is averaged, weighted by participants.
    /// </summary>
    public static void MergeWars(Simulation sim)
    {
        var s = sim.State;
        var p = MilitaryParams.For(sim.Content);
        bool merged = true;
        while (merged)
        {
            merged = false;
            var wars = s.Military.Wars;
            for (int i = 0; i < wars.Count && !merged; i++)
                for (int j = i + 1; j < wars.Count && !merged; j++)
                    foreach (bool flip in new[] { false, true })
                    {
                        var a = wars[i];
                        var b = wars[j];
                        var bAtt = flip ? b.Defenders : b.Attackers;
                        var bDef = flip ? b.Attackers : b.Defenders;
                        if (!a.Attackers.Any(bAtt.Contains) && !a.Defenders.Any(bDef.Contains)) continue;
                        var att = new SortedSet<int>(a.Attackers.Concat(bAtt));
                        var def = new SortedSet<int>(a.Defenders.Concat(bDef));
                        if (att.Overlaps(def) || att.Count + def.Count > p.WarMergeMax) continue;
                        if (att.Any(x => def.Any(y => DiplomacyModel.Allied(s, x, y)))) continue;
                        Merge(sim, a, b, flip);
                        merged = true;
                        break;
                    }
        }
    }


    private static void Merge(Simulation sim, WarState a, WarState b, bool flip)
    {
        var s = sim.State;
        double sign = flip ? -1 : 1;
        int wa = a.Attackers.Count + a.Defenders.Count, wb = b.Attackers.Count + b.Defenders.Count;
        double Avg(double x, double y) => (x * wa + sign * y * wb) / (wa + wb);
        a.BattleScore = Avg(a.BattleScore, b.BattleScore);
        a.TickScore = Avg(a.TickScore, b.TickScore);
        a.BlockadeScore = Avg(a.BlockadeScore, b.BlockadeScore);
        a.Warscore = Avg(a.Warscore, b.Warscore);
        a.Battles += b.Battles;
        a.AttackerLosses += flip ? b.DefenderLosses : b.AttackerLosses;
        a.DefenderLosses += flip ? b.AttackerLosses : b.DefenderLosses;
        if (b.Edge.Length == WarAnalysis.Count) a.Edge = a.Edge.Length == 0 ? b.Edge.Select(x => x * sign).ToArray() : a.Edge.Zip(b.Edge, (x, y) => x + sign * y).ToArray();
        foreach (var x in flip ? b.Defenders : b.Attackers) if (!a.Attackers.Contains(x)) a.Attackers.Add(x);
        foreach (var x in flip ? b.Attackers : b.Defenders) if (!a.Defenders.Contains(x)) a.Defenders.Add(x);
        // the newer war's goal stays only if its attacker now attacks
        if (!flip) foreach (var g in b.Goal) if (!a.Goal.Contains(g)) a.Goal.Add(g);
        foreach (var bt in s.Military.Battles) if (bt.War == b.Id) bt.War = a.Id;
        s.Military.Offers.RemoveAll(o => o.War == b.Id);
        s.Military.History.Add(new WarRecord
        {
            Name = b.Name, Attacker = b.AttackerLeader, Defender = b.DefenderLeader, Cb = b.Cb, StartDay = b.StartDay, EndDay = Today(s),
            Outcome = "merged", Terms = $"merged into the {a.Name}",
        });
        s.Military.Wars.Remove(b);
        // one conflict now, not two: world tension and the war counts see a single war
        s.Military.WarYears.Remove(GameDate.FromDayNumber(b.StartDay).Year);
        MilitaryModel.Touch(s);
        Log(sim, "merged", a.AttackerLeader, a.DefenderLeader, $"The {b.Name} merges into the {a.Name}.");
    }

    /// <summary>Allies of the war leader are called in. Defenders' allies and guarantors usually come; attackers' allies only if they share the grudge.</summary>
    public static void CallToArms(Simulation sim, WarState w, bool defensive)
    {
        var s = sim.State;
        var ap = MilitaryParams.For(sim.Content);
        int leader = defensive ? w.DefenderLeader : w.AttackerLeader;
        int enemy = defensive ? w.AttackerLeader : w.DefenderLeader;
        var called = new SortedSet<int>(DiplomacyModel.Allies(s, leader));
        // A puppet and its overlord defend each other.
        var bound = new HashSet<int>();
        if (defensive) foreach (var t in s.Military.Settlements.Where(t => t.Kind == "puppet" && (t.From == leader || t.To == leader))) bound.Add(t.From == leader ? t.To : t.From);
        called.UnionWith(bound);
        if (defensive) foreach (var t in s.Diplomacy.Treaties.Where(t => t.Kind == "guarantee" && t.B == leader)) called.Add(t.A);
        foreach (int x in called)
        {
            if (!DiplomacyActions.Valid(s, x) || w.Involves(x)) continue;
            if (DiplomacyModel.Allied(s, x, enemy) || DiplomacyModel.HasTreaty(s, "non_aggression", x, enemy) || MilitaryModel.HasTruce(s, x, enemy)) continue;
            bool guarantor = s.Diplomacy.Treaties.Any(t => t.Kind == "guarantee" && t.A == x && t.B == leader);
            bool accept;
            if (s.IsHuman(x)) accept = defensive; // the player honours defensive calls automatically
            else if (defensive) accept = guarantor || bound.Contains(x) || DiplomacyModel.Opinion(sim, x, leader) >= ap.AiCallAcceptOpinion;
            else accept = DiplomacyModel.Opinion(sim, x, leader) >= ap.AiCallOffensiveOpinion && DiplomacyModel.Opinion(sim, x, enemy) <= ap.AiCallOffensiveTargetOpinion;
            if (accept)
            {
                (defensive ? w.Defenders : w.Attackers).Add(x);
                MilitaryModel.Touch(s);
                AddOrMerge(s, enemy, x, "war", ap.WarOpinion / 2, ap.WarOpinionDecay);
                Log(sim, "joined", x, leader, $"{s.Nation(x).Name} joins the {w.Name} on the side of {s.Nation(leader).Name}.");
            }
            else if (defensive)
            {
                AddOrMerge(s, leader, x, "declined_call", ap.CallDeclineOpinion, ap.CallDeclineDecay);
                if (DiplomacyModel.HasTreaty(s, "alliance", x, leader)) DiplomacyActions.Cancel(sim, "alliance", x, leader);
                Log(sim, "declined", x, leader, $"{s.Nation(x).Name} refuses {s.Nation(leader).Name}'s call to arms.");
            }
        }
    }

    /// <summary>Adds to an opinion modifier of the same kind between the pair, or creates one.</summary>
    public static void AddOrMerge(GameState s, int from, int to, string kind, double value, double decay)
    {
        if (from == to || from <= 0 || to <= 0 || value == 0) return;
        var m = s.Diplomacy.Modifiers.FirstOrDefault(x => x.From == from && x.To == to && x.Kind == kind);
        if (m is null) DiplomacyActions.AddModifier(s, from, to, kind, value, decay);
        else { m.Value += value; m.Decay = Math.Max(m.Decay, decay); DiplomacyModel.Touch(s); }
    }

    /// <summary>A participant other than a leader leaves the war with a white peace.</summary>
    public static void SeparatePeace(Simulation sim, WarState w, int nation)
    {
        var s = sim.State;
        var p = MilitaryParams.For(sim.Content);
        var mine = w.Attackers.Contains(nation) ? w.Attackers : w.Defenders;
        var others = mine == w.Attackers ? w.Defenders : w.Attackers;
        mine.Remove(nation);
        foreach (var o in others)
        {
            ReturnControl(sim, nation, o);
            AddTruce(s, nation, o, p.TruceYears);
        }
        foreach (var b in s.Military.Battles.Where(b => b.War == w.Id).ToList())
        {
            b.Attackers.RemoveAll(id => MilitaryModel.Army(s, id)?.Owner == nation);
            b.Defenders.RemoveAll(id => MilitaryModel.Army(s, id)?.Owner == nation);
        }
        MilitaryModel.Touch(s);
        Log(sim, "separate_peace", nation, others.FirstOrDefault(), $"{s.Nation(nation).Name} makes a separate peace and leaves the {w.Name}.");
        EjectArmies(sim);
    }

    private static void AddTruce(GameState s, int a, int b, int years)
    {
        s.Military.Truces.RemoveAll(t => t.A == a && t.B == b || t.A == b && t.B == a);
        s.Military.Truces.Add(new TruceState { A = Math.Min(a, b), B = Math.Max(a, b), UntilDay = Today(s) + (int)(years * 365.25) });
    }

    /// <summary>Provinces of a held by b (and of b held by a) go back to their owners.</summary>
    private static void ReturnControl(Simulation sim, int a, int b)
    {
        var s = sim.State;
        foreach (var pr in s.Provinces)
        {
            if ((pr.Owner == a && pr.Controller == b) || (pr.Owner == b && pr.Controller == a))
            {
                pr.Controller = pr.Owner;
                s.Military.Occupations.RemoveAll(o => o.Province == pr.Id);
                s.Military.Resistance.Remove(pr.Id);
            }
        }
        s.Military.Occupations.RemoveAll(o => (o.Occupier == a && s.Province(o.Province).Owner == b) || (o.Occupier == b && s.Province(o.Province).Owner == a));
    }

    public static void EndWar(Simulation sim, WarState w, string outcome, string terms, int ceded)
    {
        var s = sim.State;
        var p = MilitaryParams.For(sim.Content);
        s.Military.History.Add(new WarRecord
        {
            Name = w.Name, Attacker = w.AttackerLeader, Defender = w.DefenderLeader, Cb = w.Cb, StartDay = w.StartDay, EndDay = Today(s),
            Outcome = outcome, Terms = terms, ProvincesCeded = ceded,
            Battles = w.Battles, AttackerLosses = w.AttackerLosses, DefenderLosses = w.DefenderLosses, Edge = w.Edge,
        });
        if (outcome != "merged" && w.Attackers.Concat(w.Defenders).Any(s.IsHuman))
            Log(sim, "after_action", w.AttackerLeader, w.DefenderLeader, $"After the {w.Name}: {WarAnalysis.Verdict(s.Military.History[^1])}");
        s.Military.Wars.Remove(w);
        s.Military.Battles.RemoveAll(b => b.War == w.Id);
        s.Military.Offers.RemoveAll(o => o.War == w.Id);
        MilitaryModel.Touch(s);
        foreach (var a in w.Attackers)
            foreach (var d in w.Defenders)
            {
                ReturnControl(sim, a, d);
                AddTruce(s, a, d, p.TruceYears);
            }
        MilitaryModel.Touch(s);
        EjectArmies(sim);
    }

    /// <summary>Armies standing where they may no longer be go home to their capital.</summary>
    public static void EjectArmies(Simulation sim)
    {
        var s = sim.State;
        foreach (var a in s.Military.Armies.ToList())
        {
            if (MilitaryModel.CanEnter(s, a.Owner, a.Location)) continue;
            var n = s.Nation(a.Owner);
            int home = n.Capital > 0 && s.Province(n.Capital).Owner == a.Owner ? n.Capital : s.Provinces.FirstOrDefault(x => x.Owner == a.Owner)?.Id ?? 0;
            if (home == 0) { RemoveArmy(sim, a); continue; }
            a.Location = home;
            a.Path.Clear();
            a.Progress = 0;
            a.Retreating = false;
            a.AtSea = false;
            a.SeaRoute.Clear();
            a.Objective = 0;
            a.ArrivedDay = Today(s);
            MilitaryModel.Touch(s);
        }
        // Paths through land we can no longer enter stop at the border.
        foreach (var a in s.Military.Armies)
        {
            int i = a.Path.FindIndex(x => !MilitaryModel.CanEnter(s, a.Owner, Math.Abs(x)));
            if (i == 0 && a.AtSea) continue; // already sailing: it turns back on arrival
            if (i >= 0) a.Path.RemoveRange(i, a.Path.Count - i);
        }
    }

    // ---- Peace ----

    public static string Describe(Simulation sim, IReadOnlyList<PeaceTerm> terms)
    {
        var cat = MilitaryCatalog.For(sim.Content);
        if (terms.Count == 1 && terms[0].Kind == "white") return "white peace";
        var parts = new List<string>();
        int provinces = terms.Count(t => t.Kind == "province");
        if (provinces > 0 && provinces == sim.State.Provinces.Count(x => x.Owner == sim.State.Province(terms.First(t => t.Kind == "province").Province).Owner)) return "full annexation";
        if (provinces > 0) parts.Add(provinces == 1 ? $"cede {sim.Map.Province(terms.First(t => t.Kind == "province").Province).Name}" : $"cede {provinces} provinces");
        foreach (var t in terms.Where(t => t.Kind != "province"))
            parts.Add((cat.PeaceTerms.FirstOrDefault(x => x.Id == t.Kind)?.Name ?? t.Kind).ToLowerInvariant());
        return string.Join(", ", parts);
    }

    /// <summary>Applies agreed terms from the winning leader and ends the war.</summary>
    public static void MakePeace(Simulation sim, WarState w, int from, IReadOnlyList<PeaceTerm> terms)
    {
        var s = sim.State;
        var p = MilitaryParams.For(sim.Content);
        var dp = DiplomacyParams.For(sim.Content);
        // A pending offer can outlive a temporary gap.
        if (MilitaryModel.TermsProblem(sim, w, from, terms) != null) return;
        if (terms.Any(t => t.Kind == "annex"))
        {
            int all = from == w.AttackerLeader ? w.DefenderLeader : w.AttackerLeader;
            terms = s.Provinces.Where(x => x.Owner == all).Select(x => new PeaceTerm { Kind = "province", Province = x.Id }).ToList();
        }
        string text = Describe(sim, terms);
        if (terms.Count == 1 && terms[0].Kind == "white")
        {
            Log(sim, "peace", w.AttackerLeader, w.DefenderLeader, $"The {w.Name} ends in a white peace.");
            EndWar(sim, w, "white", text, 0);
            return;
        }
        int winner = from;
        int loser = from == w.AttackerLeader ? w.DefenderLeader : w.AttackerLeader;
        var wn = s.Nation(winner);
        var ln = s.Nation(loser);
        var provinces = terms.Where(t => t.Kind == "province").Select(t => t.Province).Distinct().OrderBy(x => x).ToList();
        foreach (var t in terms)
        {
            switch (t.Kind)
            {
                case "reparations":
                    s.Military.Reparations.Add(new ReparationState { From = loser, To = winner, Share = p.ReparationShare, UntilDay = Today(s) + (int)(p.ReparationYears * 365.25) });
                    break;
                case "disarm":
                    ln.Military.DisarmedUntil = Today(s) + (int)(p.DisarmYears * 365.25);
                    ln.Economy.Military = Math.Min(ln.Economy.Military, p.DisarmCap);
                    break;
                case "leave_blocs":
                    foreach (var b in DiplomacyModel.BlocsOf(s, loser).Where(b => b.MutualDefense).ToList()) DiplomacyActions.Leave(sim, b, loser);
                    break;
                case "end_program": Deterrence.Strategy.Halt(sim, ln); break;
                case "regime_change":
                    if (ln.Politics.Government != wn.Politics.Government)
                        PoliticsActions.ChangeGovernment(sim, ln, wn.Politics.Government, -1, "regime_change",
                            $"{wn.Name} imposes a new {PoliticsModel.GovernmentName(PoliticsCatalog.For(sim.Content), wn).ToLowerInvariant()} on {ln.Name}.", s.Rng);
                    break;
                case "humiliate":
                    ln.Politics.Legitimacy = PoliticsModel.Clamp100(ln.Politics.Legitimacy + p.HumiliateLegitimacy);
                    wn.Diplomacy.Influence = Math.Min(dp.InfluenceMax, wn.Diplomacy.Influence + p.HumiliateInfluence);
                    break;
            }
        }
        if (provinces.Count > 0) Cede(sim, loser, winner, provinces);
        bool gone = !s.Provinces.Any(x => x.Owner == loser);
        if (gone) WarAims.AnnexationPrice(sim, winner, provinces);
        else foreach (var t in terms.Where(t => WarAims.Kinds.Contains(t.Kind))) WarAims.Apply(sim, w, winner, loser, t.Kind);
        WarAims.Mood(sim, winner, loser);
        Log(sim, "peace", winner, loser, $"The {w.Name} ends: {ln.Name} agrees to {text}.");
        // A lost war can bring the government down (never the player's: the player is the government).
        if (!provinces.Contains(ln.Capital) && !s.IsHuman(loser) && !terms.Any(t => t.Kind == "regime_change") && s.Rng.Chance(p.DefeatFallChance))
        {
            var pc = PoliticsCatalog.For(sim.Content);
            PoliticsActions.ChangeGovernment(sim, ln, pc.Government("transitional"), -1, "defeat",
                $"{ln.Name}: the government falls after defeat in the {w.Name}.", s.Rng);
        }
        EndWar(sim, w, winner == w.AttackerLeader ? "attacker" : "defender", text, provinces.Count);
        if (provinces.Contains(ln.Capital) && !s.Provinces.Any(pr => pr.Owner == loser))
        {
            foreach (var other in s.Military.Wars.Where(x => x.Involves(loser)).ToList())
                if (other.Attackers.Count == 1 && other.AttackerLeader == loser || other.Defenders.Count == 1 && other.DefenderLeader == loser)
                    EndWar(sim, other, "white", "Belligerent annexed", 0);
                else SeparatePeace(sim, other, loser);
            foreach (var b in DiplomacyModel.BlocsOf(s, loser).ToList()) DiplomacyActions.Leave(sim, b, loser);
            s.Diplomacy.Treaties.RemoveAll(t => t.A == loser || t.B == loser);
            foreach (var a in s.Military.Armies.Where(a => a.Owner == loser).ToList()) RemoveArmy(sim, a);
            s.Military.Fleets.RemoveAll(f => f.Owner == loser);
            s.Military.AirWings.RemoveAll(f => f.Owner == loser);
            s.Military.Reparations.RemoveAll(r => r.From == loser || r.To == loser);
            s.Military.Settlements.RemoveAll(r => r.From == loser || r.To == loser);
            ln.Military.Training.Clear();
            ln.Military.Shipyard.Clear();
            ln.Military.Hangar.Clear();
            ln.Exists = false;
            DiplomacyModel.Touch(s);
            MilitaryModel.Touch(s);
        }
    }

    /// <summary>Transfers provinces after a war, with aggressive expansion for the taker; <paramref name="agreed"/> is a sale, which nobody resents.</summary>
    public static void Cede(Simulation sim, int from, int to, IReadOnlyList<int> provinces, bool agreed = false)
    {
        var s = sim.State;
        var p = MilitaryParams.For(sim.Content);
        var ep = EconomyParams.For(sim.Content);
        var fn = s.Nation(from);
        var tn = s.Nation(to);
        Ideas.NationalDrive.Act(sim, to, x => x.DecisionProvince * provinces.Count);
        double fromGdp = Math.Max(1e-9, fn.Economy.Gdp);
        double moved = provinces.Sum(x => Math.Max(0, s.Province(x).Gdp));
        bool annexed = provinces.Count == s.Provinces.Count(x => x.Owner == from);
        double share = annexed ? 1 : Math.Clamp(moved / fromGdp, 0, 0.95);
        // Land carries its part of the national debt, by output, as it does in a secession: the loser is not left with a whole country's debt.
        double all = s.Provinces.Where(x => x.Owner == from).Sum(x => Math.Max(0, x.Gdp));
        double debt = Math.Max(0, fn.Economy.Debt) * (annexed ? 1 : all > 0 ? Math.Min(1, moved / all) : 0);
        Ledger.Debt(fn.Economy, "Ceded land", -debt);
        Ledger.Debt(tn.Economy, "Ceded land", debt);
        // Land the taker could claim is resented less than plain theft.
        double claimed = provinces.Where(x => s.Province(x).Cores.Contains(to) || tn.Focus.Claims.Any(c => c.Province == x)).Sum(x => Math.Max(0, s.Province(x).Gdp));
        double resent = moved > 0 ? 1 - (1 - p.AeClaimed) * claimed / moved : 1;
        foreach (var x in provinces)
        {
            var pr = s.Province(x);
            pr.Owner = pr.Controller = to;
            pr.Identity = Math.Max(pr.Identity, p.CededIdentity);
            pr.Separatism = Math.Max(pr.Separatism, p.CededSeparatism);
            pr.RebellionMonths = 0;
            s.Military.Occupations.RemoveAll(o => o.Province == x);
            s.Military.Resistance.Remove(x);
            s.Military.CoreClaims.RemoveAll(c => c.Province == x);
            if (!pr.Cores.Contains(to)) s.Military.CoreClaims.Add(new CoreClaim { Province = x, Nation = to, Day = Today(s) });
        }
        s.Military.ProvincesCeded += provinces.Count;
        if (!agreed) Brakes.Annexed(s, from, to, provinces);

        // Power plants and energy baselines follow the land, by GDP share.
        var fe = fn.Energy;
        var te = tn.Energy;
        for (int i = 0; i < fe.Capacity.Length && i < te.Capacity.Length; i++) { double m = fe.Capacity[i] * share; fe.Capacity[i] -= m; te.Capacity[i] += m; }
        double Move(double v) => v * share;
        double h = Move(fe.HydroPotential); fe.HydroPotential -= h; te.HydroPotential += h;
        double d9 = Move(fe.Demand1999); fe.Demand1999 -= d9; te.Demand1999 += d9;
        double g9 = Move(fe.Gdp1999); fe.Gdp1999 -= g9; te.Gdp1999 += g9;
        double dm = Move(fe.Demand); fe.Demand -= dm; te.Demand += dm;

        var owned = WorldSetup.ProvincesByOwner(s);
        if (provinces.Contains(fn.Capital) && owned[from].Count > 0)
            fn.Capital = owned[from].OrderByDescending(x => s.Province(x).Gdp).ThenBy(x => x).First();
        EconomySystem.Aggregate(ep, sim.Map, s, fn, owned[from]);
        EconomySystem.Aggregate(ep, sim.Map, s, tn, owned[to]);

        // Aggressive expansion: the world resents conquest, most of all the loser's neighbours.
        var land = DiplomacyActions.LandSet(sim);
        string continent = DiplomacyActions.CountryOf(sim, from).Continent;
        foreach (var x in s.Nations)
        {
            if (agreed || !x.Exists || x.Id == to) continue;
            double f = x.Id == from || DiplomacyActions.Touching(land, x.Id, from) ? p.AeNeighbour
                : DiplomacyActions.CountryOf(sim, x.Id).Continent == continent ? p.AeContinent : p.AeFar;
            AddOrMerge(s, x.Id, to, "aggression", -p.AePerShare * share * f * resent, p.AeDecay);
        }
        if (!agreed) tn.Politics.Legitimacy = PoliticsModel.Clamp100(tn.Politics.Legitimacy - p.AeLegitimacy * share * resent);
        Trade.TradeModel.Invalidate(sim);
        s.EconomyRevision++;
        MilitaryModel.Touch(s);
    }
}
