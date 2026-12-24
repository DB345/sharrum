using Meridian.Sim.Core;
using Meridian.Sim.Diplomacy;
using Meridian.Sim.Politics;

namespace Meridian.Sim.Military;

/// <summary>
/// Conflicts below war (Phase 10b): undeclared border clashes and air and drone strikes over a zone of the target's provinces next to
/// the instigator. No allies are called, no warscore is kept and no land changes hands. A conflict ends in a ceasefire, or escalates
/// into a formal war when a side declares one or the losses grow too heavy.
/// </summary>
public static class Conflicts
{
    private static int Today(GameState s) => s.Clock.Date.DayNumber;

    public static ConflictState? Between(GameState s, int a, int b)
        => s.Military.Conflicts.FirstOrDefault(c => (c.A == a && c.B == b) || (c.A == b && c.B == a));

    public static bool InConflict(GameState s, int n) => s.Military.Conflicts.Any(c => c.Involves(n));

    public static bool InCeasefire(GameState s, int a, int b)
    {
        int today = Today(s);
        return s.Military.Ceasefires.Any(t => t.UntilDay > today && ((t.A == a && t.B == b) || (t.A == b && t.B == a)));
    }

    /// <summary>The target's provinces next to the instigator's, richest first, up to the zone size.</summary>
    public static List<int> Zone(Simulation sim, int a, int b)
    {
        var s = sim.State;
        var p = MilitaryParams.For(sim.Content);
        return s.Provinces
            .Where(x => x.Owner == b && MilitaryModel.Neighbours(sim.Map, x.Id).Any(y => s.Province(y).Owner == a))
            .OrderByDescending(x => x.Gdp).ThenBy(x => x.Id)
            .Take(p.ConflictZoneMax).Select(x => x.Id).ToList();
    }

    /// <summary>Why a nation cannot start a conflict with the target (null = it can).</summary>
    public static string? StartProblem(Simulation sim, int a, int b)
    {
        var s = sim.State;
        if (a == b) return "Not with ourselves.";
        if (!DiplomacyActions.Valid(s, a) || !DiplomacyActions.Valid(s, b)) return "No such nation.";
        if (MilitaryModel.AtWar(s, a, b)) return "Already at war with them.";
        if (Between(s, a, b) is not null) return "Already in a conflict with them.";
        if (DiplomacyModel.Allied(s, a, b)) return "They are our ally.";
        if (DiplomacyModel.HasTreaty(s, "non_aggression", a, b)) return "We have a non-aggression pact (cancel it first).";
        if (MilitaryModel.HasTruce(s, a, b)) return "We are under a truce with them.";
        if (InCeasefire(s, a, b)) return "We are under a ceasefire with them.";
        if (MilitaryModel.CoBelligerents(s, a, b)) return "We fight on the same side.";
        if (WarAims.Overlord(s, a) != 0) return "We are a puppet and cannot act alone.";
        if (WarAims.Overlord(s, b) == a) return "They are our puppet.";
        if (Zone(sim, a, b).Count == 0) return "We share no land border with them.";
        return null;
    }

    /// <summary>The cause a nation would declare war with: its most justified casus belli (no cause if nothing else).</summary>
    public static string BestCb(Simulation sim, int n, int target)
    {
        var p = MilitaryParams.For(sim.Content);
        double op = DiplomacyModel.Opinion(sim, n, target);
        string best = "none";
        double just = -1;
        foreach (var c in MilitaryModel.CasusBelli(sim, n, target))
        {
            double j = MilitaryModel.Justification(p, c, op);
            // A justified cause with something concrete to win beats plain rivalry, however bitter.
            if (c is not ("rival" or "none") && j >= p.AiWarJustified) j += 10;
            if (j > just) { best = c; just = j; }
        }
        return best;
    }

    /// <summary>How justified a war on the target would be for this nation, with its best cause.</summary>
    public static double Justification(Simulation sim, int n, int target)
        => MilitaryModel.Justification(MilitaryParams.For(sim.Content), BestCb(sim, n, target), DiplomacyModel.Opinion(sim, n, target));

    public static ConflictState Start(Simulation sim, int a, int b)
    {
        var s = sim.State;
        var p = MilitaryParams.For(sim.Content);
        string baseName = $"{s.Nation(a).Adjective}–{s.Nation(b).Adjective} Border Conflict";
        int same = s.Military.ConflictHistory.Count(h => h.Name.EndsWith(baseName, StringComparison.Ordinal)) + s.Military.Conflicts.Count(c => c.Name.EndsWith(baseName, StringComparison.Ordinal));
        var c = new ConflictState
        {
            Id = s.Military.NextConflict++, Name = same == 0 ? baseName : $"{MilitaryActions.Ordinal(same + 1)} {baseName}",
            A = a, B = b, Cb = BestCb(sim, a, b), Zone = Zone(sim, a, b), StartDay = Today(s),
        };
        s.Military.Conflicts.Add(c);
        s.Military.ConflictYears.Add(s.Clock.Date.Year);
        var an = s.Nation(a);
        an.Politics.Legitimacy = PoliticsModel.Clamp100(an.Politics.Legitimacy + p.ConflictLegitimacy);
        MilitaryActions.AddOrMerge(s, b, a, "conflict", p.ConflictOpinion, p.ConflictOpinionDecay);
        foreach (var z in c.Zone) s.Province(z).Contested = true;
        MilitaryModel.Touch(s);
        MilitaryActions.Log(sim, "conflict", a, b, $"Fighting breaks out on the border: {an.Name} strikes at {s.Nation(b).Name} ({c.Name}).");
        return c;
    }

    /// <summary>The power a nation commits to a border conflict: a share of its land forces and of its air force, drones counting extra.</summary>
    public static double Commitment(Simulation sim, int n)
    {
        var p = MilitaryParams.For(sim.Content);
        var cat = MilitaryCatalog.For(sim.Content);
        double air = 0;
        foreach (var w in sim.State.Military.AirWings)
            if (w.Owner == n) air += Air.AirPower(sim, w) * (cat.Air[w.Type].Role == "drone" ? p.ConflictDroneWeight : 1);
        return p.ConflictCommitment * (MilitaryModel.NationPower(sim, n) + p.ConflictAirWeight * air);
    }

    /// <summary>Monthly: every conflict is fought out; heavy losses escalate it, a clear result or a long stalemate ends it in a ceasefire.</summary>
    public static void Monthly(Simulation sim)
    {
        var s = sim.State;
        var p = MilitaryParams.For(sim.Content);
        foreach (var pr in s.Provinces) pr.Contested = false;
        s.Military.Ceasefires.RemoveAll(t => t.UntilDay <= Today(s));
        foreach (var c in s.Military.Conflicts.ToList())
        {
            if (!DiplomacyActions.Valid(s, c.A) || !DiplomacyActions.Valid(s, c.B)) { End(sim, c, "ended"); continue; }
            // a formal war between them, declared some other way, swallows the conflict
            if (MilitaryModel.AtWar(s, c.A, c.B)) { End(sim, c, "escalated"); continue; }
            c.Zone = Zone(sim, c.A, c.B);
            if (c.Zone.Count == 0) { End(sim, c, "ended"); continue; }
            c.Months++;
            double ra = Commitment(sim, c.A) * (1 + p.ConflictDiceSpread * (2 * s.Rng.NextDouble() - 1));
            double rb = Commitment(sim, c.B) * (1 + p.ConflictDiceSpread * (2 * s.Rng.NextDouble() - 1));
            Lose(s, c.B, ra * p.ConflictCasualties);
            Lose(s, c.A, rb * p.ConflictCasualties);
            c.LossesB += ra * p.ConflictCasualties;
            c.LossesA += rb * p.ConflictCasualties;
            foreach (int n in new[] { c.A, c.B }) s.Nation(n).Military.WarExhaustion += p.ConflictExhaustion;
            if (ra + rb > 0) c.Score = Math.Clamp(c.Score + p.ConflictScoreStep * (ra - rb) / (ra + rb), -100, 100);
            foreach (var z in c.Zone) s.Province(z).Contested = true;

            var na = s.Nation(c.A).Military;
            var nb = s.Nation(c.B).Military;
            if (c.LossesA > p.ConflictEscalateLossShare * na.ManpowerMax || c.LossesB > p.ConflictEscalateLossShare * nb.ManpowerMax)
            {
                // Heavy losses force a decision: the side with the more justified cause goes to war, if its cause is justified at all
                // and the world is not already too full of wars; otherwise exhaustion forces a ceasefire.
                double ja = Justification(sim, c.A, c.B), jb = Justification(sim, c.B, c.A);
                if (Deterrence.Strategy.Protected(s, c.B, c.A)) ja = 0;
                if (Deterrence.Strategy.Protected(s, c.A, c.B)) jb = 0;
                double restraint = MilitaryAiSystem.EscalationTension(s, p);
                if (Math.Max(ja, jb) >= p.AiWarJustified && (restraint >= 1 || s.Rng.Chance(restraint))) Escalate(sim, c, ja >= jb ? c.A : c.B);
                else Ceasefire(sim, c);
            }
            else if (Math.Abs(c.Score) >= p.ConflictCeasefireScore || c.Months >= p.ConflictMaxMonths)
                Ceasefire(sim, c);
        }
        MilitaryModel.Touch(s);
    }

    private static void Lose(GameState s, int n, double men)
    {
        var m = s.Nation(n).Military;
        m.Manpower = Math.Max(0, m.Manpower - men);
        m.LossesThisMonth += men;
        m.LossesTotal += men;
    }

    /// <summary>Why a side cannot escalate the conflict into a formal war (null = it can).</summary>
    public static string? EscalateProblem(Simulation sim, int n, ConflictState c)
    {
        if (!c.Involves(n)) return "Not our conflict.";
        int other = c.A == n ? c.B : c.A;
        var s = sim.State;
        // the conflict itself is no obstacle; the usual rules for declaring war are
        if (DiplomacyModel.Allied(s, n, other)) return "They are our ally.";
        if (DiplomacyModel.HasTreaty(s, "non_aggression", n, other)) return "We have a non-aggression pact (cancel it first).";
        if (WarAims.Overlord(s, n) != 0) return "We are a puppet and cannot declare war.";
        if (MilitaryModel.HasTruce(s, n, other)) return "We are under a truce with them.";
        return null;
    }

    /// <summary>A side declares formal war: the conflict ends and the war carries part of its score.</summary>
    public static WarState Escalate(Simulation sim, ConflictState c, int by)
    {
        var s = sim.State;
        var p = MilitaryParams.For(sim.Content);
        int other = c.A == by ? c.B : c.A;
        double ours = c.A == by ? c.Score : -c.Score;
        string cb = BestCb(sim, by, other);
        End(sim, c, "escalated");
        var w = MilitaryActions.DeclareWar(sim, by, other, cb);
        w.BattleScore = Math.Clamp(w.BattleScore + w.Side(by) * p.ConflictEscalateScoreCarry * ours, -100, 100);
        MilitaryActions.Log(sim, "escalated", by, other, $"The {c.Name} escalates: {s.Nation(by).Name} declares war on {s.Nation(other).Name}.");
        return w;
    }

    /// <summary>
    /// Whether a side accepts a ceasefire offered by the other. The AI accepts unless it is clearly winning a young conflict;
    /// the player is asked through the command, so an offer to the player is never accepted here.
    /// </summary>
    public static bool CeasefireAccepted(Simulation sim, ConflictState c, int by)
    {
        var s = sim.State;
        var p = MilitaryParams.For(sim.Content);
        if (s.IsHuman(by)) return false;
        double mine = c.A == by ? c.Score : -c.Score;
        return mine <= p.AiConflictAcceptScore || c.Months >= p.AiConflictAcceptMonths;
    }

    public static void Ceasefire(Simulation sim, ConflictState c)
    {
        var s = sim.State;
        var p = MilitaryParams.For(sim.Content);
        End(sim, c, "ceasefire");
        s.Military.Ceasefires.Add(new TruceState { A = c.A, B = c.B, UntilDay = Today(s) + p.ConflictCeasefireYears * 365 });
        MilitaryActions.Log(sim, "ceasefire", c.A, c.B, $"A ceasefire ends the {c.Name}.");
    }

    private static void End(Simulation sim, ConflictState c, string outcome)
    {
        var s = sim.State;
        s.Military.ConflictHistory.Add(new ConflictRecord
        {
            Name = c.Name, A = c.A, B = c.B, StartDay = c.StartDay, EndDay = Today(s), Outcome = outcome, Score = Math.Round(c.Score, 1),
        });
        s.Military.Conflicts.Remove(c);
        foreach (var z in c.Zone) if (!s.Military.Conflicts.Any(o => o.Zone.Contains(z))) s.Province(z).Contested = false;
        MilitaryModel.Touch(s);
    }
}
