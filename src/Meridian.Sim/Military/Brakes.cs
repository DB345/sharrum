using Meridian.Sim.Core;
using Meridian.Sim.Diplomacy;
using Meridian.Sim.Politics;

namespace Meridian.Sim.Military;

/// <summary>
/// Modern brakes on conquest (Phase 11). Annexed provinces stay unrecognized for years, producing less and breeding insurgents;
/// nations sanction aggressors (embargo, asset freeze, banking cutoff) with weight by their share of the world economy, the reserve
/// currency holder weighing most; and nations alarmed by conquests form coalitions whose members join any war the aggressor starts.
/// </summary>
public static class Brakes
{
    public static readonly string[] Kinds = { "embargo", "freeze", "banking" };

    private static int Today(GameState s) => s.Clock.Date.DayNumber;

    public static string KindName(string kind) => kind switch { "embargo" => "Trade embargo", "freeze" => "Asset freeze", "banking" => "Banking cutoff", _ => kind };

    // ---- Economy weights ----

    public static double WorldGdp(GameState s)
    {
        double w = 0;
        foreach (var n in s.Nations) if (n.Exists) w += Math.Max(0, n.Economy.Gdp);
        return Math.Max(w, 1e-9);
    }

    /// <summary>The issuer of the world's reserve currency: the largest economy.</summary>
    public static int ReserveHolder(GameState s)
    {
        int best = 0;
        double g = -1;
        foreach (var n in s.Nations) if (n.Exists && n.Economy.Gdp > g) { g = n.Economy.Gdp; best = n.Id; }
        return best;
    }

    /// <summary>How much a sanction of this kind by this nation weighs: its share of the world economy, doubled for the reserve holder, times the kind's strength.</summary>
    public static double Weight(Simulation sim, int by, string kind, double world, int reserve)
    {
        var p = MilitaryParams.For(sim.Content);
        double share = Math.Max(0, sim.State.Nation(by).Economy.Gdp) / world * (by == reserve ? p.BrakesSanctionReserve : 1);
        return share * kind switch { "embargo" => p.BrakesSanctionEmbargo, "freeze" => p.BrakesSanctionFreeze, _ => p.BrakesSanctionBanking };
    }

    /// <summary>Output factor per nation from sanctions: targets lose up to the cap, sanctioners pay a little for lost business.</summary>
    public static double[] OutputFactors(Simulation sim)
    {
        var s = sim.State;
        var p = MilitaryParams.For(sim.Content);
        var f = new double[s.Nations.Count + 1];
        Array.Fill(f, 1.0);
        if (s.Military.Sanctions.Count == 0) return f;
        double world = WorldGdp(s);
        int reserve = ReserveHolder(s);
        var hit = new double[f.Length];
        var cost = new double[f.Length];
        foreach (var x in s.Military.Sanctions)
        {
            hit[x.Target] += Weight(sim, x.By, x.Kind, world, reserve);
            double by = Math.Max(1e-9, s.Nation(x.By).Economy.Gdp);
            cost[x.By] += p.BrakesSanctionSelfCost * Math.Max(0, s.Nation(x.Target).Economy.Gdp) / by;
        }
        for (int i = 1; i < f.Length; i++)
            f[i] = (1 - Math.Min(p.BrakesSanctionMax, hit[i])) * (1 - Math.Min(p.BrakesSanctionSelfMax, cost[i]));
        return f;
    }

    public static double Penalty(Simulation sim, int target)
    {
        var s = sim.State;
        var p = MilitaryParams.For(sim.Content);
        double world = WorldGdp(s);
        int reserve = ReserveHolder(s);
        double hit = s.Military.Sanctions.Where(x => x.Target == target).Sum(x => Weight(sim, x.By, x.Kind, world, reserve));
        return Math.Min(p.BrakesSanctionMax, hit);
    }

    public static bool Has(GameState s, int by, int target, string kind) => s.Military.Sanctions.Any(x => x.By == by && x.Target == target && x.Kind == kind);

    public static bool UnderSanctions(GameState s, int target) => s.Military.Sanctions.Any(x => x.Target == target);

    // ---- Sanctions ----

    public static string? ImposeProblem(Simulation sim, int by, int target, string kind)
    {
        var s = sim.State;
        if (by == target) return "Not on ourselves.";
        if (!DiplomacyActions.Valid(s, by) || !DiplomacyActions.Valid(s, target)) return "No such nation.";
        if (!Kinds.Contains(kind)) return "No such sanction.";
        if (Has(s, by, target, kind)) return "Already in force.";
        if (DiplomacyModel.Allied(s, by, target)) return "They are our ally.";
        if (DiplomacyModel.SharedBlocs(s, by, target).Any()) return "We share a bloc with them.";
        return null;
    }

    public static void Impose(Simulation sim, int by, int target, string kind)
    {
        var s = sim.State;
        var p = MilitaryParams.For(sim.Content);
        s.Military.Sanctions.Add(new SanctionState { By = by, Target = target, Kind = kind, StartDay = Today(s) });
        s.Military.SanctionsImposed++;
        MilitaryActions.AddOrMerge(s, target, by, "sanctioned_us", p.BrakesSanctionOpinion, p.BrakesSanctionDecay);
        if (kind == "freeze")
        {
            // Assets abroad are frozen: part of the treasury, more the bigger the sanctioner.
            var e = s.Nation(target).Economy;
            double w = Weight(sim, by, kind, WorldGdp(s), ReserveHolder(s)) / Math.Max(1e-9, p.BrakesSanctionFreeze);
            if (e.Treasury > 0) Meridian.Sim.Finance.Ledger.Post(e, "Frozen assets", -(e.Treasury * p.BrakesFreezeTreasury * Math.Min(1, w / p.BrakesFreezeShareRef)));
        }
        if (kind == "embargo") Trade.TradeModel.Invalidate(sim);
        s.EconomyRevision++;
        MilitaryModel.Touch(s);
        MilitaryActions.Log(sim, "sanction", by, target, $"{s.Nation(by).Name} imposes a {KindName(kind).ToLowerInvariant()} on {s.Nation(target).Name}.");
    }

    public static void Lift(Simulation sim, int by, int target, string kind)
    {
        var s = sim.State;
        if (s.Military.Sanctions.RemoveAll(x => x.By == by && x.Target == target && x.Kind == kind) == 0) return;
        if (kind == "embargo") Trade.TradeModel.Invalidate(sim);
        s.EconomyRevision++;
        MilitaryModel.Touch(s);
        MilitaryActions.Log(sim, "sanction_lifted", by, target, $"{s.Nation(by).Name} lifts its {KindName(kind).ToLowerInvariant()} on {s.Nation(target).Name}.");
    }

    /// <summary>Nation embargo pairs (A &lt; B), for trade.</summary>
    public static IEnumerable<(int A, int B)> EmbargoPairs(GameState s)
    {
        foreach (var x in s.Military.Sanctions)
            if (x.Kind == "embargo") yield return x.By < x.Target ? (x.By, x.Target) : (x.Target, x.By);
    }

    // ---- Annexation and recognition ----

    /// <summary>Called when provinces change hands in a peace deal: land taken from its cores needs recognition; land returned to its core owner is recognized at once.</summary>
    public static void Annexed(GameState s, int from, int to, IReadOnlyList<int> provinces)
    {
        foreach (var x in provinces)
        {
            s.Military.Annexations.RemoveAll(a => a.Province == x);
            s.Military.Insurgency.Remove(x);
            var pr = s.Province(x);
            pr.Insurgent = false;
            pr.Unrecognized = false;
            if (pr.Cores.Contains(to)) continue;
            s.Military.Annexations.Add(new AnnexationState { Province = x, From = from, To = to, Day = Today(s) });
            pr.Unrecognized = true;
        }
    }

    /// <summary>Unrecognized annexations held by a nation.</summary>
    public static int Unrecognized(GameState s, int nation) => s.Military.Annexations.Count(a => a.To == nation);

    /// <summary>
    /// The aggressors the world reacts to: holders of unrecognized annexations, coalition targets, and attackers in wars without a cause.
    /// </summary>
    public static SortedSet<int> Aggressors(GameState s)
    {
        var set = new SortedSet<int>();
        foreach (var a in s.Military.Annexations) set.Add(a.To);
        foreach (var c in s.Military.Coalitions) set.Add(c.Target);
        foreach (var w in s.Military.Wars) if (w.Cb == "none") set.Add(w.AttackerLeader);
        return set;
    }

    /// <summary>Nations that annexed land, or attacked without a cause, within the last <paramref name="days"/> days.</summary>
    public static SortedSet<int> FreshAggressors(GameState s, int days)
    {
        int since = Today(s) - days;
        var set = new SortedSet<int>();
        foreach (var a in s.Military.Annexations) if (a.Day >= since) set.Add(a.To);
        foreach (var w in s.Military.Wars) if (w.Cb == "none" && w.StartDay >= since) set.Add(w.AttackerLeader);
        return set;
    }

    // ---- Monthly ----

    public static void Monthly(Simulation sim)
    {
        Recognition(sim);
        Insurgency(sim);
        Coalitions(sim);
        var s = sim.State;
        if (s.Military.Sanctions.RemoveAll(x => !s.Nation(x.By).Exists || !s.Nation(x.Target).Exists) > 0) { Trade.TradeModel.Invalidate(sim); s.EconomyRevision++; }
    }

    private static void Recognition(Simulation sim)
    {
        var s = sim.State;
        var p = MilitaryParams.For(sim.Content);
        var w = s.Military;
        if (w.Annexations.Count == 0) return;
        int today = Today(s);
        double world = WorldGdp(s);
        var friendly = new Dictionary<int, double>();
        using var _ = DiplomacyModel.CacheOpinions(s);
        foreach (var a in w.Annexations.ToList())
        {
            var pr = s.Province(a.Province);
            if (pr.Owner != a.To || !s.Nation(a.To).Exists)
            {
                w.Annexations.Remove(a);
                pr.Unrecognized = false;
                continue;
            }
            if (!friendly.TryGetValue(a.To, out double share))
            {
                share = 0;
                foreach (var x in s.Nations)
                    if (x.Exists && x.Id != a.To && x.Id != a.From && DiplomacyModel.Opinion(sim, x.Id, a.To) >= 0) share += Math.Max(0, x.Economy.Gdp);
                share /= world;
                friendly[a.To] = share;
            }
            double g = p.BrakesRecognitionBase + p.BrakesRecognitionOpinion * share;
            if (UnderSanctions(s, a.To) || DiplomacyModel.Sanctioned(s, a.To)) g *= p.BrakesRecognitionSanctioned;
            a.Recognition = Math.Min(1, a.Recognition + g);
            if (a.Recognition >= 1 || today - a.Day > p.BrakesAnnexationYears * 365.25)
            {
                w.Annexations.Remove(a);
                pr.Unrecognized = false;
                w.ProvincesRecognized++;
                if (!w.Annexations.Any(o => o.To == a.To && o.From == a.From))
                    MilitaryActions.Log(sim, "recognized", a.To, a.From, $"The world recognizes {s.Nation(a.To).Name}'s annexations from {s.Nation(a.From).Name}.");
            }
            else pr.Unrecognized = true;
        }
    }

    /// <summary>Insurgents grow in unrecognized annexations held by a government of low legitimacy, and in occupied land whose resistance runs high.</summary>
    private static void Insurgency(Simulation sim)
    {
        var s = sim.State;
        var p = MilitaryParams.For(sim.Content);
        var w = s.Military;
        foreach (var pr in s.Provinces) pr.Insurgent = false;
        var drain = new Dictionary<int, double>();
        foreach (var a in w.Annexations)
        {
            var pr = s.Province(a.Province);
            var holder = s.Nation(a.To);
            double v = w.Insurgency.TryGetValue(a.Province, out var x) ? x : 0;
            double legit = holder.Politics.Legitimacy;
            if (legit < p.BrakesInsurgencyLegitimacy)
                v += p.BrakesInsurgencyGrowth * (1 - a.Recognition) * (1 + p.BrakesInsurgencyIdentity * pr.Identity) * (p.BrakesInsurgencyLegitimacy - legit) / p.BrakesInsurgencyLegitimacy;
            else v -= p.BrakesInsurgencyDecay;
            v -= p.BrakesInsurgencyRepression * MilitaryModel.UnitsOf(s, a.To, a.Province);
            v = Math.Clamp(v, 0, 1);
            bool was = x >= p.BrakesInsurgencySpawn;
            if (v <= 0) { w.Insurgency.Remove(a.Province); continue; }
            w.Insurgency[a.Province] = v;
            if (v < p.BrakesInsurgencySpawn) continue;
            pr.Insurgent = true;
            drain[a.To] = drain.GetValueOrDefault(a.To) + v;
            if (!was) MilitaryActions.Log(sim, "insurgency", a.From, a.To, $"Insurgents take up arms against {holder.Adjective} rule in {sim.Map.Province(a.Province).Name}.");
        }
        foreach (var k in w.Insurgency.Keys.Where(k => !w.Annexations.Any(a => a.Province == k)).ToList()) w.Insurgency.Remove(k);
        foreach (var (prov, r) in w.Resistance)
        {
            var pr = s.Province(prov);
            if (pr.Controller == pr.Owner) continue;
            double v = r / Math.Max(1, p.ResistanceMax);
            if (v < p.BrakesInsurgencySpawn) continue;
            pr.Insurgent = true;
            drain[pr.Controller] = drain.GetValueOrDefault(pr.Controller) + v;
        }
        foreach (var (n, v) in drain)
        {
            var m = s.Nation(n).Military;
            m.Manpower = Math.Max(0, m.Manpower - Math.Min(p.BrakesInsurgencyManpowerMax, v * p.BrakesInsurgencyManpower) * m.ManpowerMax);
            w.InsurgencyMonths++;
        }
    }

    // ---- Coalitions ----

    /// <summary>How alarmed a nation is by the target's conquests (the aggressive-expansion opinion it holds, negative).</summary>
    public static double Aggression(GameState s, int from, int to) => DiplomacyModel.Modifier(s, from, to, "aggression")?.Value ?? 0;

    public static CoalitionState? Against(GameState s, int target) => s.Military.Coalitions.FirstOrDefault(c => c.Target == target);

    public static string? JoinProblem(Simulation sim, int nation, CoalitionState c)
    {
        var s = sim.State;
        if (c.Members.Contains(nation)) return "Already a member.";
        if (nation == c.Target) return "It is against us.";
        if (DiplomacyModel.Allied(s, nation, c.Target)) return "They are our ally.";
        if (DiplomacyModel.SharedBlocs(s, nation, c.Target).Any()) return "We share a bloc with them.";
        if (MilitaryModel.CoBelligerents(s, nation, c.Target)) return "We fight on their side.";
        return null;
    }

    public static void Join(Simulation sim, int nation, CoalitionState c)
    {
        var s = sim.State;
        var p = MilitaryParams.For(sim.Content);
        c.Members.Add(nation);
        c.Members.Sort();
        MilitaryActions.AddOrMerge(s, c.Target, nation, "coalition", p.BrakesCoalitionOpinion, p.BrakesCoalitionDecay);
        MilitaryModel.Touch(s);
        MilitaryActions.Log(sim, "coalition_joined", nation, c.Target, $"{s.Nation(nation).Name} joins the {c.Name}.");
    }

    public static void Leave(Simulation sim, int nation, CoalitionState c)
    {
        var s = sim.State;
        c.Members.Remove(nation);
        MilitaryModel.Touch(s);
        MilitaryActions.Log(sim, "coalition_left", nation, c.Target, $"{s.Nation(nation).Name} leaves the {c.Name}.");
    }

    /// <summary>AI nations join or leave coalitions by their alarm at the target's conquests; a coalition forms with enough members and dissolves below that.</summary>
    private static void Coalitions(Simulation sim)
    {
        var s = sim.State;
        var p = MilitaryParams.For(sim.Content);
        var w = s.Military;
        w.Coalitions.RemoveAll(c => !s.Nation(c.Target).Exists);
        foreach (var c in w.Coalitions) c.Members.RemoveAll(x => !s.Nation(x).Exists);
        // Alarmed AI nations per target, in stable order.
        var alarmed = new SortedDictionary<int, SortedSet<int>>();
        foreach (var m in s.Diplomacy.Modifiers)
        {
            if (m.Kind != "aggression" || m.Value > p.AiBrakesCoalitionAggression || s.IsHuman(m.From)) continue;
            if (!s.Nation(m.From).Exists || !s.Nation(m.To).Exists) continue;
            if (!alarmed.TryGetValue(m.To, out var set)) alarmed[m.To] = set = new SortedSet<int>();
            set.Add(m.From);
        }
        using var _ = DiplomacyModel.CacheOpinions(s);
        var land = DiplomacyActions.LandSet(sim);
        // Only the region takes part: the target's continent and its land neighbours.
        bool Regional(int x, int t) => DiplomacyActions.Touching(land, x, t) || DiplomacyActions.CountryOf(sim, x).Continent == DiplomacyActions.CountryOf(sim, t).Continent;
        // Members whose alarm has faded leave (the player leaves only by choice).
        foreach (var c in w.Coalitions)
            foreach (var x in c.Members.ToList())
                if (!s.IsHuman(x) && (Aggression(s, x, c.Target) > p.AiBrakesCoalitionLeave || DiplomacyModel.Allied(s, x, c.Target)))
                    Leave(sim, x, c);
        foreach (var (target, set) in alarmed)
        {
            var c = Against(s, target);
            var cand = set.Where(x => Regional(x, target) && DiplomacyModel.Opinion(sim, x, target) <= p.AiBrakesCoalitionTotal).ToList();
            if (c is null)
            {
                var ok = cand.Where(x => JoinProblem(sim, x, new CoalitionState { Target = target }) is null).ToList();
                if (ok.Count < p.BrakesCoalitionMin) continue;
                var tn = s.Nation(target);
                var names = p.BrakesCoalitionNames;
                c = new CoalitionState
                {
                    Id = w.NextCoalition++, Target = target, FormedDay = Today(s),
                    Name = names[(target + w.CoalitionsFormed) % names.Length].Replace("{adj}", tn.Adjective),
                };
                w.Coalitions.Add(c);
                w.CoalitionsFormed++;
                MilitaryActions.Log(sim, "coalition", ok[0], target, $"{ok.Count} nations alarmed by {tn.Name}'s conquests form the {c.Name}.");
                foreach (var x in ok)
                {
                    c.Members.Add(x);
                    MilitaryActions.AddOrMerge(s, target, x, "coalition", p.BrakesCoalitionOpinion, p.BrakesCoalitionDecay);
                }
                c.Members.Sort();
                MilitaryModel.Touch(s);
                continue;
            }
            foreach (var x in cand) if (JoinProblem(sim, x, c) is null) Join(sim, x, c);
        }
        foreach (var c in w.Coalitions.Where(c => c.Members.Count < p.BrakesCoalitionMin).ToList())
        {
            w.Coalitions.Remove(c);
            MilitaryModel.Touch(s);
            MilitaryActions.Log(sim, "coalition_dissolved", c.Members.FirstOrDefault(), c.Target, $"The {c.Name} dissolves.");
        }
    }

    /// <summary>When a coalition's target starts a war, every member it can fight joins the defenders.</summary>
    public static void CoalitionCall(Simulation sim, WarState w)
    {
        var s = sim.State;
        var mp = MilitaryParams.For(sim.Content);
        int aggressor = w.AttackerLeader;
        var c = Against(s, aggressor);
        if (c is null) return;
        foreach (var x in c.Members)
        {
            if (w.Attackers.Count + w.Defenders.Count >= mp.WarMergeMax) break;
            if (w.Involves(x) || !DiplomacyActions.Valid(s, x)) continue;
            if (w.Attackers.Any(a => DiplomacyModel.Allied(s, x, a) || DiplomacyModel.HasTreaty(s, "non_aggression", x, a) || MilitaryModel.HasTruce(s, x, a))) continue;
            if (w.Defenders.Any(d => MilitaryModel.AtWar(s, x, d))) continue;
            w.Defenders.Add(x);
            MilitaryActions.AddOrMerge(s, aggressor, x, "war", mp.WarOpinion / 2, mp.WarOpinionDecay);
            MilitaryModel.Touch(s);
            MilitaryActions.Log(sim, "joined", x, w.DefenderLeader, $"{s.Nation(x).Name} honours the {c.Name} and joins the {w.Name}.");
        }
    }

    /// <summary>
    /// What fear of sanctions and coalitions does to an AI's appetite for war: the share of the world economy that dislikes us or
    /// already sanctions us, less for a justified war, and a coalition against us halves it.
    /// </summary>
    public static double WarRisk(Simulation sim, int nation, bool justified)
    {
        var s = sim.State;
        var p = MilitaryParams.For(sim.Content);
        double world = WorldGdp(s), hostile = 0;
        foreach (var x in s.Nations)
        {
            if (!x.Exists || x.Id == nation) continue;
            if (UnderSanctionsBy(s, x.Id, nation) || DiplomacyModel.Opinion(sim, x.Id, nation) <= p.AiBrakesWarRiskOpinion) hostile += Math.Max(0, x.Economy.Gdp);
        }
        double risk = p.AiBrakesWarRisk * hostile / world * (justified ? p.AiBrakesWarRiskJustified : 1);
        double f = Math.Max(p.AiBrakesWarRiskFloor, 1 - risk);
        if (Against(s, nation) is not null) f *= p.AiBrakesWarCoalitionFactor;
        return f;
    }

    // ---- AI ----

    /// <summary>
    /// Sanctions AI, every few months per nation: sanctions an aggressor it dislikes enough, escalating from embargo to asset freeze to
    /// banking cutoff as its opinion sours, and lifts them once the target is no longer an aggressor and relations recover or years have passed.
    /// </summary>
    public static void Ai(Simulation sim)
    {
        var s = sim.State;
        var p = MilitaryParams.For(sim.Content);
        int month = s.Clock.Date.Year * 12 + s.Clock.Date.Month;
        var aggressors = Aggressors(s);
        double world = WorldGdp(s);
        using var _ = DiplomacyModel.CacheOpinions(s);
        foreach (var n in s.Nations)
        {
            if (!n.Exists || s.IsHuman(n.Id) || (n.Id + month) % p.AiBrakesIntervalMonths != 0) continue;
            // Lift first.
            foreach (var x in s.Military.Sanctions.Where(x => x.By == n.Id).ToList())
            {
                bool friendly = DiplomacyModel.Allied(s, n.Id, x.Target) || DiplomacyModel.SharedBlocs(s, n.Id, x.Target).Any();
                bool stale = Today(s) - x.StartDay > p.AiBrakesSanctionYears * 365.25;
                if (friendly || (!aggressors.Contains(x.Target) && (stale || DiplomacyModel.Opinion(sim, n.Id, x.Target) > p.AiBrakesLiftOpinion))) Lift(sim, n.Id, x.Target, x.Kind);
            }
            if (Math.Max(0, n.Economy.Gdp) / world < p.AiBrakesSanctionMinShare) continue;
            foreach (int t in aggressors)
            {
                if (t == n.Id) continue;
                double op = DiplomacyModel.Opinion(sim, n.Id, t);
                string? kind = !Has(s, n.Id, t, "embargo") ? "embargo"
                    : !Has(s, n.Id, t, "freeze") && op <= p.AiBrakesFreezeOpinion ? "freeze"
                    : !Has(s, n.Id, t, "banking") && op <= p.AiBrakesBankingOpinion ? "banking" : null;
                var pressure = new Utility(-op, -p.AiBrakesSanctionOpinion);
                if (kind is null || pressure.Score < 0 || ImposeProblem(sim, n.Id, t, kind) is not null || !s.Rng.Chance(p.AiBrakesSanctionChance)) continue;
                Impose(sim, n.Id, t, kind);
                sim.Ai.Record(n.Id, "Sanctions", $"{kind} against {s.Nation(t).Name}", "Hostility above sanctions threshold", pressure);
                break;
            }
        }
    }

    private static bool UnderSanctionsBy(GameState s, int by, int target) => s.Military.Sanctions.Any(x => x.By == by && x.Target == target);
}
