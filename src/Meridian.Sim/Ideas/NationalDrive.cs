using System.Runtime.CompilerServices;
using Meridian.Sim.Content;
using Meridian.Sim.World;

namespace Meridian.Sim.Ideas;

/// <summary>Tunables of the national drive (defines.json "drive").</summary>
public sealed class DriveParams
{
    public double Start { get; }
    public double Adjust { get; }
    public double Enough { get; }
    public double Focus { get; }
    public double Ambition { get; }
    public double Works { get; }
    public double WorksMax { get; }
    public double Investment { get; }
    public double InvestmentMax { get; }
    public double War { get; }
    public double DecisionsMax { get; }
    public double DecisionsFade { get; }
    public double GrowthLoss { get; }
    public double Stability { get; }
    public double Strain { get; }
    public double DecisionTreaty { get; }
    public double DecisionTrade { get; }
    public double DecisionAnswer { get; }
    public double DecisionReform { get; }
    public double DecisionBuild { get; }
    public double DecisionProvince { get; }

    private static readonly ConditionalWeakTable<ContentDatabase, DriveParams> Cache = new();
    public static DriveParams For(ContentDatabase content) => Cache.GetValue(content, c => new DriveParams(c.Defines));

    private DriveParams(Defines d)
    {
        double D(string k) => d.GetDouble("drive." + k);
        Start = D("start"); Adjust = D("adjust_rate"); Enough = D("enough");
        Focus = D("focus"); Ambition = D("ambition"); Works = D("works"); WorksMax = D("works_max");
        Investment = D("investment"); InvestmentMax = D("investment_max"); War = D("war");
        DecisionsMax = D("decisions_max"); DecisionsFade = D("decisions_fade");
        GrowthLoss = D("growth_loss"); Stability = D("stability"); Strain = D("strain");
        DecisionTreaty = D("treaty"); DecisionTrade = D("trade_agreement"); DecisionAnswer = D("answer");
        DecisionReform = D("reform"); DecisionBuild = D("build"); DecisionProvince = D("province_won");
    }
}

public sealed class DriveState
{
    /// <summary>0 (adrift) to 100. Negative: not set yet.</summary>
    public double Value { get; set; } = -1;
    /// <summary>Points from recent decisions. They fade over a few years.</summary>
    public double Decisions { get; set; }
    /// <summary>Development and research budget (share of GDP) when the campaign or the nation began: only more than this counts as building.</summary>
    public double BaseInvestment { get; set; }
}

/// <summary>
/// Whether a nation is going anywhere (docs/DRIVE.md). Drive comes from what a government does: focuses, ambitions, public works, investment, decisions and wars.
/// None of them is required, and building at home is enough. A nation that does nothing stagnates.
/// </summary>
public static class NationalDrive
{
    /// <summary>What drives the nation now, as (label, points). Drive moves toward the sum.</summary>
    public static (string Label, double Value)[] Sources(Simulation sim, NationState n)
    {
        var p = DriveParams.For(sim.Content);
        var s = sim.State;
        var e = n.Economy;
        int works = n.Energy.Construction.Count(b => b.Public) + (s.Industry.Nations.TryGetValue(n.Id, out var i) ? i.Projects.Count(x => x.Public) : 0);
        return
        [
            ("National focus", n.Focus.Current.Length > 0 ? p.Focus : 0),
            ("National ambition", n.Ambitions.Current.Length > 0 ? p.Ambition : 0),
            ("Public plants being built", Math.Min(p.WorksMax, p.Works * works)),
            ("More development and research than at the start", Math.Clamp((e.Development + e.Research - n.Drive.BaseInvestment) * 100 * p.Investment, 0, p.InvestmentMax)),
            ("Recent decisions", n.Drive.Decisions),
            ("War", Military.MilitaryModel.AtWar(s, n.Id) ? p.War : 0),
        ];
    }

    /// <summary>Counts a decision: a treaty, an answer, a reform, a building ordered, land won.</summary>
    public static void Act(Simulation sim, int nation, Func<DriveParams, double> points)
    {
        if (nation <= 0 || nation > sim.State.Nations.Count) return;
        var p = DriveParams.For(sim.Content);
        var d = sim.State.Nation(nation).Drive;
        d.Decisions = Math.Min(p.DecisionsMax, d.Decisions + points(p));
    }

    private static void Begin(DriveParams p, NationState n)
    {
        if (n.Drive.Value < 0) (n.Drive.Value, n.Drive.BaseInvestment) = (p.Start, n.Economy.Development + n.Economy.Research);
    }

    /// <summary>Starts nations that have no drive yet: a new campaign, or a save from before it existed.</summary>
    public static void Initialize(Simulation sim)
    {
        foreach (var n in sim.State.Nations) if (n.Exists && n.Economy.Gdp > 0) Begin(DriveParams.For(sim.Content), n);
    }

    public static void Monthly(Simulation sim)
    {
        var p = DriveParams.For(sim.Content);
        foreach (var n in sim.State.Nations)
        {
            if (!n.Exists) continue;
            var d = n.Drive;
            Begin(p, n);
            d.Value += (Math.Min(100, Sources(sim, n).Sum(x => x.Value)) - d.Value) * p.Adjust;
            d.Decisions *= 1 - p.DecisionsFade;
            bool was = n.Economy.Aimless >= 0.25;
            n.Economy.Aimless = Math.Clamp(1 - d.Value / p.Enough, 0, 1);
            n.Economy.DriveStability = -p.Stability * n.Economy.Aimless;
            n.Economy.DriveGrowthLoss = p.GrowthLoss * n.Economy.Aimless;
            n.Economy.DriveStrain = p.Strain * n.Economy.Aimless;
            bool now = n.Economy.Aimless >= 0.25;
            if (was == now || !sim.State.IsHuman(n.Id)) continue;
            Cabinet.CabinetSystem.Log(sim, n.Id, "Politics", now ? "The nation is stagnating" : "The nation is moving again",
                now ? "The government has no direction, so growth and stability suffer. Set a focus, build, invest or make decisions. We do not have to expand: building at home is enough."
                    : "People see a country that is going somewhere.");
        }
    }
}
