using Meridian.Sim.Politics;
using Meridian.Sim.Presentation;
using Meridian.Sim.Trade;

namespace Meridian.Sim.Diplomacy;

/// <summary>The International Council: proposals, votes by interest, vetoes and the effects of passed resolutions.</summary>
public static class Council
{
    private static int Today(GameState s) => s.Clock.Date.DayNumber;

    private static double RivalVote(DiplomacyParams p, string kind)
        => kind switch { "economic" => p.VoteRivalEconomic, "technology" => p.VoteRivalTechnology, _ => p.VoteRival };

    public static bool IsPermanent(GameState s, int nation) => s.Diplomacy.Council.Permanent.Contains(nation);

    /// <summary>Why <paramref name="proposer"/> cannot table this resolution (null = it can).</summary>
    public static string? ProposeProblem(Simulation sim, int proposer, string kind, int target)
    {
        var s = sim.State;
        var p = DiplomacyParams.For(sim.Content);
        var cat = DiplomacyCatalog.For(sim.Content);
        int r = cat.Resolution(kind);
        if (r < 0) return $"Unknown resolution '{kind}'.";
        if (!DiplomacyActions.Valid(s, proposer) || !DiplomacyActions.Valid(s, target)) return "No such nation.";
        var me = s.Nation(proposer).Diplomacy;
        var t = s.Nation(target).Diplomacy;
        if (!me.Recognized) return "Unrecognized nations cannot table resolutions.";
        if (me.Influence < cat.Resolutions[r].Cost) return $"Needs {cat.Resolutions[r].Cost:0} influence.";
        var c = s.Diplomacy.Council;
        if (c.Pending.Any(x => x.Kind == kind && x.Target == target)) return "Already on the agenda.";
        if (c.History.Any(x => x.Kind == kind && x.Target == target && Today(s) - x.DecidedDay < p.CouncilRepeatMonths * 30.44)) return "Voted on recently.";
        switch (kind)
        {
            case "condemn":
            case "sanction":
                if (target == proposer) return "Not against ourselves.";
                if (kind == "sanction" && DiplomacyModel.Sanctioned(s, target)) return "Already under sanctions.";
                break;
            case "lift_sanctions":
                if (!DiplomacyModel.Sanctioned(s, target)) return "Not under sanctions.";
                break;
            case "recognize":
                if (t.Recognized) return "Already recognized.";
                if (t.Parent == proposer) return "Not our own breakaway.";
                break;
            case "add_seat":
                if (IsPermanent(s, target)) return "Already holds a permanent seat.";
                if (!t.Recognized) return "Not recognized.";
                break;
        }
        return null;
    }

    public static CouncilResolution Propose(Simulation sim, int proposer, string kind, int target)
    {
        var s = sim.State;
        var cat = DiplomacyCatalog.For(sim.Content);
        var res = new CouncilResolution { Id = s.Diplomacy.NextId++, Kind = kind, Target = target, Proposer = proposer, ProposedDay = Today(s) };
        s.Diplomacy.Council.Pending.Add(res);
        s.Nation(proposer).Diplomacy.Influence -= cat.Resolutions[cat.Resolution(kind)].Cost;
        DiplomacyActions.Log(sim, "proposal", proposer, target,
            $"{s.Nation(proposer).Name} tables a {cat.Resolutions[cat.Resolution(kind)].Name.ToLowerInvariant()} resolution on {s.Nation(target).Name}.");
        return res;
    }

    /// <summary>How <paramref name="voter"/> would vote (1 yes, 0 abstain, -1 no), with the reasons.</summary>
    public static (int Vote, List<BreakdownLine> Lines) Vote(Simulation sim, int voter, CouncilResolution r)
    {
        var s = sim.State;
        var p = DiplomacyParams.For(sim.Content);
        var pc = PoliticsCatalog.For(sim.Content);
        var lines = new List<BreakdownLine>();
        if (voter == r.Proposer) return (1, new List<BreakdownLine> { new("We proposed it", 1) });
        if (voter == r.Target) return (-1, new List<BreakdownLine> { new("It is about us", -1) });
        var vn = s.Nation(voter);
        var tn = s.Nation(r.Target);
        double op = DiplomacyModel.Opinion(sim, voter, r.Target);
        double sign = r.Kind is "condemn" or "sanction" ? 1 : -1; // against the target vs for it
        void L(string label, double v) { if (v != 0) lines.Add(new(label, Math.Round(v, 2))); }
        switch (r.Kind)
        {
            case "condemn":
            case "sanction":
            case "lift_sanctions":
                L("Opinion of the target", -sign * p.VoteOpinionWeight * op);
                if (DiplomacyModel.RivalKind(s, voter, r.Target) is { } rk) L("Our " + DiplomacyModel.RivalLabel(rk), sign * RivalVote(p, rk));
                if (DiplomacyModel.Allied(s, voter, r.Target)) L("Our ally", sign * p.VoteAlly);
                if (DiplomacyModel.SharedBlocs(s, voter, r.Target).Any()) L("Bloc solidarity", sign * p.VoteBloc);
                if (Military.Brakes.Aggressors(s).Contains(r.Target)) L("Conquest and aggression", sign * p.VoteAggression);
                if (!DiplomacyModel.Transitional(pc, tn))
                {
                    bool vd = DiplomacyModel.Democracy(pc, vn), td = DiplomacyModel.Democracy(pc, tn);
                    if (vd && !td) L("Democracies frown on it", sign * p.VoteRegime);
                    else if (!vd && !td) L("Fellow non-democracy", -sign * p.VoteRegime);
                }
                if (r.Kind != "condemn")
                {
                    var t = vn.Trade;
                    double total = t.ExportValue + t.ImportValue;
                    double share = total > 0 ? t.Partners.Where(x => x.Nation == r.Target).Sum(x => x.Exports + x.Imports) / total : 0;
                    L("Trade with the target", -sign * p.VoteTradeWeight * share);
                }
                break;
            case "recognize":
                L("Opinion of the new nation", p.VoteOpinionWeight * op);
                int parent = tn.Diplomacy.Parent;
                if (parent == voter) L("It broke away from us", p.VoteBreakaway);
                else if (parent != 0)
                {
                    if (DiplomacyModel.Allied(s, voter, parent)) L("Allied with the nation it left", p.VoteParent);
                    L("Opinion of the nation it left", -p.VoteParentOpinionWeight * DiplomacyModel.Opinion(sim, voter, parent));
                }
                L("Most of the world accepts facts", p.VoteRecognizeBase);
                break;
            case "add_seat":
                L("Opinion of the candidate", p.VoteOpinionWeight * op);
                if (DiplomacyModel.RivalKind(s, voter, r.Target) is { } rk2) L("Our " + DiplomacyModel.RivalLabel(rk2), -RivalVote(p, rk2));
                if (IsPermanent(s, voter) && !DiplomacyModel.Allied(s, voter, r.Target)) L("Would dilute our veto", p.VoteSeatDilution);
                break;
        }
        if (r.Proposer != 0 && DiplomacyActions.Valid(s, r.Proposer)) L("Opinion of the proposer", p.VoteProposerWeight * DiplomacyModel.Opinion(sim, voter, r.Proposer));
        double score = lines.Sum(l => l.Value);
        int vote = score > p.VoteThreshold ? 1 : score < -p.VoteThreshold ? -1 : 0;
        return (vote, lines);
    }

    /// <summary>The vote a nation casts at the session: the player's chosen vote, otherwise its interest.</summary>
    public static int CastVote(Simulation sim, int voter, CouncilResolution r)
    {
        var s = sim.State;
        if (s.IsHuman(voter))
            return voter == r.Proposer ? 1 : s.Nation(voter).Diplomacy.Votes.GetValueOrDefault(r.Id);
        return Vote(sim, voter, r).Vote;
    }

    /// <summary>Whether a permanent member voting no uses its veto: the player always does; the AI only when strongly opposed.</summary>
    public static bool Vetoes(Simulation sim, int voter, CouncilResolution r)
    {
        var s = sim.State;
        if (s.IsHuman(voter)) return true;
        if (voter == r.Target) return true;
        return Involved(s, voter, r.Target) && Vote(sim, voter, r).Lines.Sum(l => l.Value) < -DiplomacyParams.For(sim.Content).VoteVetoThreshold;
    }

    /// <summary>
    /// Whether a permanent member has a stake in the target: an ally, a bloc partner, a guarantor or a co-belligerent.
    /// Only then does the AI spend its veto; an uninvolved great power votes no or abstains, as on the real Security Council.
    /// </summary>
    public static bool Involved(GameState s, int voter, int target)
    {
        if (DiplomacyModel.Allied(s, voter, target) || DiplomacyModel.SharedBlocs(s, voter, target).Any()) return true;
        if (DiplomacyModel.HasTreaty(s, "guarantee", voter, target) || DiplomacyModel.HasTreaty(s, "guarantee", target, voter)) return true;
        foreach (var w in s.Military.Wars)
            if ((w.Attackers.Contains(voter) && w.Attackers.Contains(target)) || (w.Defenders.Contains(voter) && w.Defenders.Contains(target))) return true;
        return false;
    }

    /// <summary>Holds a session: decides up to council_max_proposals pending resolutions, oldest first.</summary>
    public static void Session(Simulation sim)
    {
        var s = sim.State;
        var p = DiplomacyParams.For(sim.Content);
        var cat = DiplomacyCatalog.For(sim.Content);
        var c = s.Diplomacy.Council;
        c.Pending.RemoveAll(r => !DiplomacyActions.Valid(s, r.Target));
        var batch = c.Pending.OrderBy(r => r.ProposedDay).ThenBy(r => r.Id).Take(p.CouncilMaxProposals).ToList();
        var voters = s.Nations.Where(n => n.Exists && n.Diplomacy.Recognized).Select(n => n.Id).ToList();
        foreach (var r in batch)
        {
            c.Pending.Remove(r);
            var def = cat.Resolutions[cat.Resolution(r.Kind)];
            foreach (var v in voters)
            {
                int vote = CastVote(sim, v, r);
                if (vote > 0) { r.Yes++; r.YesVoters.Add(v); }
                else if (vote < 0) { r.No++; if (def.Vetoable && IsPermanent(s, v) && Vetoes(sim, v, r)) r.Vetoes.Add(v); }
                else r.Abstain++;
            }
            r.DecidedDay = Today(s);
            bool majority = r.Yes + r.No > 0 && r.Yes >= def.Majority * (r.Yes + r.No) && r.Yes >= p.CouncilQuorum * voters.Count;
            r.Status = r.Vetoes.Count > 0 ? "vetoed" : majority ? "passed" : "failed";
            string tname = s.Nation(r.Target).Name;
            string vetoers = string.Join(", ", r.Vetoes.Select(x => s.Nation(x).Name));
            DiplomacyActions.Log(sim, "council_" + r.Status, r.Proposer, r.Target, r.Status switch
            {
                "passed" => $"The {cat.CouncilName} passes {def.Name.ToLowerInvariant()} on {tname} ({r.Yes}–{r.No}, {r.Abstain} abstain).",
                "vetoed" => $"{vetoers} {(r.Vetoes.Count == 1 ? "vetoes" : "veto")} {def.Name.ToLowerInvariant()} on {tname} ({r.Yes}–{r.No}).",
                _ => $"The {cat.CouncilName} rejects {def.Name.ToLowerInvariant()} on {tname} ({r.Yes}–{r.No}, {r.Abstain} abstain).",
            });
            if (r.Status == "passed") { s.Diplomacy.ResolutionsPassed++; Apply(sim, r); }
            else if (r.Status == "vetoed") s.Diplomacy.Vetoes++;
            else s.Diplomacy.ResolutionsFailed++;
            foreach (var n in s.Nations) n.Diplomacy.Votes.Remove(r.Id);
            c.History.Add(r);
        }
        if (c.History.Count > p.CouncilHistoryMax) c.History.RemoveRange(0, c.History.Count - p.CouncilHistoryMax);
        DiplomacyModel.Touch(s);
    }

    public static void Apply(Simulation sim, CouncilResolution r)
    {
        var s = sim.State;
        var p = DiplomacyParams.For(sim.Content);
        var t = s.Nation(r.Target);
        switch (r.Kind)
        {
            case "condemn":
                // Condemning a coup or a suspended democracy undermines the regime at home; condemning a conqueror does not
                // (aggressors tend to rally opinion at home), and its weight is the path to sanctions.
                int today = Today(s);
                bool regime = s.Politics.Events.Any(e => e.Nation == r.Target && e.Kind is "coup" or "backslide" && today - e.Day <= 365);
                if (regime || !Military.Brakes.Aggressors(s).Contains(r.Target))
                    t.Politics.Legitimacy = Math.Clamp(t.Politics.Legitimacy + p.CondemnLegitimacy, 0, 100);
                // The target resents whoever tabled it; the yes votes themselves leave no lasting grudge either way
                // (a vote at the council is not a bilateral quarrel), so a condemnation does not spread hostility.
                if (r.Proposer != 0 && r.Proposer != r.Target && DiplomacyActions.Valid(s, r.Proposer))
                    DiplomacyActions.AddModifier(s, r.Target, r.Proposer, "condemned_us", p.CondemnOpinion, p.CondemnDecay);
                break;
            case "sanction":
                t.Politics.Legitimacy = Math.Clamp(t.Politics.Legitimacy + p.SanctionLegitimacy, 0, 100);
                s.Diplomacy.Council.Sanctions.Add(new CouncilSanction
                {
                    Target = r.Target, Since = Today(s), Until = Today(s) + (int)(p.SanctionYears * 365.25), By = r.YesVoters.ToList(),
                });
                foreach (var v in r.YesVoters)
                {
                    DiplomacyActions.AddModifier(s, v, r.Target, "sanctioned", p.SanctionVoterOpinion, p.SanctionDecay);
                    DiplomacyActions.AddModifier(s, r.Target, v, "sanctioned_us", p.SanctionOpinion, p.SanctionDecay);
                }
                s.EconomyRevision++;
                break;
            case "lift_sanctions":
                s.Diplomacy.Council.Sanctions.RemoveAll(x => x.Target == r.Target);
                s.EconomyRevision++;
                break;
            case "recognize":
                foreach (var v in r.YesVoters)
                    if (!t.Diplomacy.RecognizedBy.Contains(v) && v != r.Target)
                    {
                        t.Diplomacy.RecognizedBy.Add(v);
                        DiplomacyActions.AddModifier(s, r.Target, v, "recognized_us", p.RecognitionOpinion, p.RecognitionDecay);
                    }
                t.Diplomacy.RecognizedBy.Sort();
                DiplomacyActions.SetRecognized(sim, r.Target, "by the " + DiplomacyCatalog.For(sim.Content).CouncilName);
                break;
            case "add_seat":
                if (!s.Diplomacy.Council.Permanent.Contains(r.Target)) s.Diplomacy.Council.Permanent.Add(r.Target);
                break;
        }
    }

    /// <summary>Condemnations of <paramref name="target"/> passed within the last <paramref name="years"/> years.</summary>
    public static int RecentCondemnations(GameState s, int target, int years)
        => s.Diplomacy.Council.History.Count(r => r.Kind == "condemn" && r.Status == "passed" && r.Target == target && s.Clock.Date.DayNumber - r.DecidedDay < years * 365.25);
}
