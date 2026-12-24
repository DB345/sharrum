using System.Collections.Immutable;
using System.Globalization;
using Meridian.Sim.Affairs;
using Meridian.Sim.Commands;
using Meridian.Sim.Content;
using Meridian.Sim.Core;
using Meridian.Sim.Diplomacy;
using Meridian.Sim.Military;
using Meridian.Sim.Politics;
using Meridian.Sim.Trade;
using Meridian.Sim.World;

namespace Meridian.Sim.Ideas;

/// <summary>A player's guided first year: one shortage to fix, one treaty to sign and one test of strength.</summary>
public sealed class FirstYearState
{
    public bool On { get; set; }
    public int StartDay { get; set; }
    public string Good { get; set; } = "";
    /// <summary>The worst shortage seen before a supplier was signed.</summary>
    public double Short { get; set; }
    public int Seller { get; set; }
    public bool Fixed { get; set; }
    public string Treaty { get; set; } = "";
    public int Partner { get; set; }
    public bool Signed { get; set; }
    /// <summary>peace (end the war we are in), conflict (win a border conflict), sanction (stand up to a nation we cannot fight) or envoy (nobody is hostile: win a friend).</summary>
    public string Test { get; set; } = "";
    public int Foe { get; set; }
    public bool Passed { get; set; }

    public bool Done => Fixed && Signed && Passed;
}

public sealed record FirstYearParams(int Months, double MinShortage, double FixedShare, int WaitMonths, double ForceRatio, double FoeOpinion, double WinScore,
    double Legitimacy, double Influence)
{
    private static readonly WeakCache<ContentDatabase, FirstYearParams> Cache = new();
    public static FirstYearParams For(ContentDatabase content) => Cache.Get(content, c =>
    {
        double D(string k) => c.Defines.GetDouble("first_year." + k);
        int I(string k) => c.Defines.GetInt("first_year." + k);
        return new(I("months"), D("min_shortage"), D("fixed_share"), I("wait_months"), D("force_ratio"), D("foe_opinion"), D("win_score"), D("legitimacy"), D("influence"));
    });
}

/// <summary>
/// Chooses tasks that fit the nation and watches for them to be done. Only players have a guide: it teaches the interface, and AI
/// nations already do all three things. Days without a guide cost nothing.
/// </summary>
public static class FirstYear
{
    public static void Begin(Simulation sim, NationState n)
    {
        n.FirstYear = new FirstYearState { On = true, StartDay = sim.State.Clock.Date.DayNumber };
        Suggest(sim, n);
    }

    /// <summary>Renews suggestions that are missing or no longer possible.</summary>
    public static void Suggest(Simulation sim, NationState n)
    {
        var s = sim.State;
        var g = n.FirstYear;
        var p = FirstYearParams.For(sim.Content);
        var cat = GoodsCatalog.For(sim.Content);
        var world = new AmbitionWorld(sim);
        if (!g.Fixed && n.Trade.Shortage.Length > 0)
        {
            if (g.Good == "")
            {
                var worst = cat.Goods.Where(x => n.Trade.Shortage[x.Index] >= p.MinShortage).OrderByDescending(x => n.Trade.Shortage[x.Index]).ThenBy(x => x.Index)
                    .FirstOrDefault(x => TradeAiSystem.BestSeller(sim, n.Id, x.Index).Nation > 0);
                if (worst is not null) (g.Good, g.Short) = (worst.Id, n.Trade.Shortage[worst.Index]);
            }
            if (g.Good != "")
            {
                int i = cat.IndexOf(g.Good);
                if (n.Trade.AgreementImports[i] <= 0) g.Short = Math.Max(g.Short, n.Trade.Shortage[i]);
                g.Seller = TradeAiSystem.BestSeller(sim, n.Id, i).Nation;
            }
        }
        if (!g.Signed && (g.Partner == 0 || Refused(sim, g.Treaty, n.Id, g.Partner) && !(g.Treaty == "access" && TradeFirst(sim, n.Id, g.Partner)))) (g.Treaty, g.Partner) = SuggestTreaty(sim, world, n);
        if (!g.Passed && (g.Test == "" || g.Test == "conflict" && Conflicts.Between(s, n.Id, g.Foe) is null && Conflicts.StartProblem(sim, n.Id, g.Foe) is not null
            || g.Test == "sanction" && !s.Nation(g.Foe).Exists))
            (g.Test, g.Foe) = SuggestTest(sim, world, p, n);
    }

    private static bool Refused(Simulation sim, string kind, int from, int to)
        => DiplomacyActions.TreatyProblem(sim, kind, from, to) is not null || !DiplomacyModel.Accepts(sim, kind, from, to);

    /// <summary>A port nation that refuses access as strangers but would sign a trade agreement, which usually changes its mind.</summary>
    private static bool TradeFirst(Simulation sim, int from, int to)
        => DiplomacyActions.TreatyProblem(sim, "access", from, to) is null && !TradeActions.HasAgreement(sim.State.Market, from, to) && TradeActions.Accepts(sim, from, to);

    /// <summary>A way to the sea for a landlocked nation, else the strongest willing neighbour as an ally, else research with the largest willing economy.</summary>
    private static (string Kind, int Partner) SuggestTreaty(Simulation sim, AmbitionWorld world, NationState n)
    {
        var s = sim.State;
        var near = world.LandNeighbours(n.Id).ToList();
        if (!world.Coastal(n.Id))
        {
            int port = near.Where(o => world.Coastal(o) && (!Refused(sim, "access", n.Id, o) || TradeFirst(sim, n.Id, o))).OrderByDescending(o => DiplomacyModel.Opinion(sim, o, n.Id)).ThenBy(o => o).FirstOrDefault();
            if (port > 0) return ("access", port);
        }
        int ally = near.Where(o => !Refused(sim, "alliance", n.Id, o)).OrderByDescending(o => world.Power(o)).ThenBy(o => o).FirstOrDefault();
        if (ally > 0) return ("alliance", ally);
        foreach (var kind in new[] { "research", "non_aggression", "access" })
        {
            var rich = s.Nations.Where(o => o.Exists && o.Id != n.Id).OrderByDescending(o => o.Economy.Gdp).ThenBy(o => o.Id).FirstOrDefault(o => !Refused(sim, kind, n.Id, o.Id));
            if (rich is not null) return (kind, rich.Id);
        }
        return ("", 0);
    }

    /// <summary>End a war we are in; else a hostile neighbour we outmatch and can fight safely; else sanctions on a hostile nation; else an envoy to the largest economy we have none with.</summary>
    private static (string Test, int Foe) SuggestTest(Simulation sim, AmbitionWorld world, FirstYearParams p, NationState n)
    {
        var s = sim.State;
        var war = s.Military.Wars.FirstOrDefault(w => w.AttackerLeader == n.Id || w.DefenderLeader == n.Id);
        if (war is not null) return ("peace", war.AttackerLeader == n.Id ? war.DefenderLeader : war.AttackerLeader);
        double ours = Conflicts.Commitment(sim, n.Id);
        var foe = world.LandNeighbours(n.Id)
            .Select(o => (Id: o, Opinion: DiplomacyModel.Opinion(sim, n.Id, o)))
            .Where(x => x.Opinion <= p.FoeOpinion && Conflicts.StartProblem(sim, n.Id, x.Id) is null && !Deterrence.Strategy.Protected(s, x.Id, n.Id)
                && ours >= p.ForceRatio * Conflicts.Commitment(sim, x.Id) && Conflicts.Commitment(sim, x.Id) > 0)
            .OrderBy(x => x.Opinion).ThenBy(x => x.Id).FirstOrDefault();
        if (foe.Id > 0) return ("conflict", foe.Id);
        var bad = s.Nations.Where(o => Brakes.ImposeProblem(sim, n.Id, o.Id, "embargo") is null)
            .OrderBy(o => DiplomacyModel.Opinion(sim, n.Id, o.Id)).ThenBy(o => o.Id).FirstOrDefault();
        if (bad is not null && DiplomacyModel.Opinion(sim, n.Id, bad.Id) <= p.FoeOpinion) return ("sanction", bad.Id);
        var friend = s.Nations.Where(o => o.Exists && o.Id != n.Id && DiplomacyActions.EnvoyProblem(sim, n.Id, o.Id) is null)
            .OrderByDescending(o => o.Economy.Gdp).ThenBy(o => o.Id).FirstOrDefault();
        return friend is null ? ("", 0) : ("envoy", friend.Id);
    }

    public static void Monthly(Simulation sim)
    {
        foreach (var n in sim.State.Nations)
            if (n.FirstYear.On && n.Exists && sim.State.IsHuman(n.Id)) Suggest(sim, n);
    }

    public static void Daily(Simulation sim)
    {
        var s = sim.State;
        var p = FirstYearParams.For(sim.Content);
        foreach (var n in s.Nations)
        {
            var g = n.FirstYear;
            if (!g.On || !n.Exists || !s.IsHuman(n.Id)) continue;
            int age = s.Clock.Date.DayNumber - g.StartDay;
            if (!g.Fixed && Fixed(sim, p, n, age)) { g.Fixed = true; Reward(p, n); }
            if (!g.Signed && s.Diplomacy.Treaties.Any(t => t.Involves(n.Id) && t.Since > g.StartDay)) { g.Signed = true; Reward(p, n); }
            if (!g.Passed && Passed(sim, p, n)) { g.Passed = true; Reward(p, n); }
            if (g.Done || age > p.Months * 30) g.On = false;
        }
    }

    private static bool Fixed(Simulation sim, FirstYearParams p, NationState n, int age)
    {
        var g = n.FirstYear;
        if (g.Good == "") return age > p.WaitMonths * 31; // nothing was ever short
        int i = GoodsCatalog.For(sim.Content).IndexOf(g.Good);
        return n.Trade.AgreementImports[i] > 0 && n.Trade.Shortage[i] <= p.FixedShare * g.Short;
    }

    private static bool Passed(Simulation sim, FirstYearParams p, NationState n)
    {
        var s = sim.State;
        var g = n.FirstYear;
        switch (g.Test)
        {
            case "peace": return !MilitaryModel.AtWar(s, n.Id, g.Foe);
            case "sanction": return Brakes.Kinds.Any(k => Brakes.Has(s, n.Id, g.Foe, k));
            case "envoy": return s.Diplomacy.Envoys.Any(e => e.From == n.Id);
            case "conflict":
                if (MilitaryModel.AtWar(s, n.Id, g.Foe)) { g.Test = "peace"; return false; } // it grew into a war
                return s.Military.ConflictHistory.Any(h => h.EndDay >= g.StartDay && (h.A == n.Id && h.B == g.Foe && h.Score >= p.WinScore || h.B == n.Id && h.A == g.Foe && h.Score <= -p.WinScore));
            default: return false;
        }
    }

    private static void Reward(FirstYearParams p, NationState n)
    {
        n.Politics.Legitimacy = PoliticsModel.Clamp100(n.Politics.Legitimacy + p.Legitimacy);
        n.Diplomacy.Influence += p.Influence;
    }

    public static ImmutableArray<GuideTask> Tasks(Simulation sim, NationState n)
    {
        var g = n.FirstYear;
        if (!g.On && !g.Done) return []; // never started, ended or out of time: it can start again
        var s = sim.State;
        var p = FirstYearParams.For(sim.Content);
        string Pct(double v) => (v * 100).ToString("0", CultureInfo.InvariantCulture) + " %";
        string Name(int id) => id > 0 ? s.Nation(id).Name : "";
        string reward = $"Reward: +{p.Legitimacy:0} legitimacy and +{p.Influence:0} influence.";

        string shortage = "No shortage yet. Let time run: the first market report comes at the start of next month.";
        if (g.Good != "")
        {
            var good = GoodsCatalog.For(sim.Content).Goods[GoodsCatalog.For(sim.Content).IndexOf(g.Good)];
            shortage = $"We are {Pct(n.Trade.Shortage[good.Index])} short of {good.Name.ToLowerInvariant()}, and output that needs it is falling. " +
                (g.Seller > 0 ? $"Open Trade (X) and sign an agreement with {Name(g.Seller)}. Partners are served first. " : "Open Trade (X) and look for a nation that sells it. ") +
                $"Bring the shortage down to {Pct(p.FixedShare * g.Short)}.";
        }
        string treaty = g.Treaty == "access" && TradeFirst(sim, n.Id, g.Partner) && !DiplomacyModel.Accepts(sim, "access", n.Id, g.Partner)
            ? $"We need a way to the sea, but {Name(g.Partner)} does not know us yet. First sign a trade agreement with it in Trade (X). Then propose military access in Diplomacy (H)."
            : g.Partner > 0
            ? $"Open Diplomacy (H), choose {Name(g.Partner)} and propose {(g.Treaty == "alliance" ? "an" : "a")} {DiplomacyActions.Label(g.Treaty)}. " +
              (g.Treaty == "access" ? "With a trade agreement as well, it gives us a secure way to the sea." : g.Treaty == "alliance" ? "It is willing, and its army will help defend us." : "It is willing. Any other treaty counts too.")
            : "Open Diplomacy (H) and sign any treaty. Send an envoy first to a nation that refuses.";
        var clash = g.Test == "conflict" ? Conflicts.Between(s, n.Id, g.Foe) : null;
        double score = clash is null ? 0 : clash.A == n.Id ? clash.Score : -clash.Score;
        (string Title, string Text) test = g.Test switch
        {
            "peace" => ($"End the war with {Name(g.Foe)}", s.Military.Offers.Any(o => o.To == n.Id && o.From == g.Foe)
                ? $"{Name(g.Foe)} has offered peace. Open Army (G), Wars, and answer it."
                : $"The war drains money and men. Hold the border and watch Army (G), Wars. Accept a white peace when {Name(g.Foe)} offers one."),
            "conflict" => ($"Win a border clash with {Name(g.Foe)}", clash is null
                ? $"{Name(g.Foe)} is hostile, and we can send {Ratio(sim, n.Id, g.Foe)} times its force. Open Army (G), Declare war, choose {Name(g.Foe)} and start a border conflict. No land changes hands."
                : score < p.WinScore ? $"The score is {score:+0;-0;0}. Let the fighting go on until it reaches +{p.WinScore:0}."
                : $"The score is {score:+0;-0;0}. We are winning: offer a ceasefire in Army (G), Wars, before it grows into a war."),
            "sanction" => ($"Stand up to {Name(g.Foe)}", $"No hostile neighbour is a fair fight for us, so use economic power. Open Army (G), Declare war, choose {Name(g.Foe)} and impose any sanction."),
            "envoy" => ($"Win over {Name(g.Foe)}", $"Nobody is hostile to us, so use the calm. Open Diplomacy (H), choose {Name(g.Foe)} and send an envoy. Opinion rises a little every month."),
            _ => ("Test our strength", "The world is calm. This task appears when a rival does."),
        };
        var trade = new GuideTask("shortage", g.Good == "" ? "Fix a shortage" : $"Fix the {GoodsCatalog.For(sim.Content).Goods[GoodsCatalog.For(sim.Content).IndexOf(g.Good)].Name.ToLowerInvariant()} shortage", shortage + " " + reward, g.Fixed);
        var sign = new GuideTask("treaty", "Sign a treaty", treaty + " " + reward, g.Signed);
        var strength = new GuideTask("test", test.Title, test.Text + " " + reward, g.Passed);
        return [sign, trade, strength]; // in the order they can be done: the first market report comes after a month
    }

    private static string Ratio(Simulation sim, int us, int them)
        => Math.Min(10, Conflicts.Commitment(sim, us) / Math.Max(1e-9, Conflicts.Commitment(sim, them))).ToString("0.0", CultureInfo.InvariantCulture);
}

/// <summary>Starts the guided first year, or ends it.</summary>
[CommandType("ideas.first_year")]
public sealed class FirstYearCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public bool On { get; set; } = true;
    public string? Validate(Simulation sim) => PoliticsCommands.Nation(sim, Nation)
        ?? (sim.State.Nation(Nation).FirstYear.On == On ? "Nothing would change." : null);
    public void Apply(Simulation sim)
    {
        var n = sim.State.Nation(Nation);
        if (On) FirstYear.Begin(sim, n); else n.FirstYear.On = false;
    }
}

public sealed record GuideTask(string Id, string Title, string Text, bool Done);
