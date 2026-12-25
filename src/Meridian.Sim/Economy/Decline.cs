using System.Runtime.CompilerServices;
using Meridian.Sim.Content;
using Meridian.Sim.World;

namespace Meridian.Sim.Economy;

/// <summary>Tunables of national decline (defines.json "decline"). Each pressure is points per unit above its start, up to its cap.</summary>
public sealed class DeclineParams
{
    public readonly record struct Pressure(double From, double Weight, double Max)
    {
        public double At(double value) => Math.Clamp((value - From) * Weight, 0, Max);
    }

    public Pressure Ageing { get; }
    public Pressure Overreach { get; }
    public Pressure Debt { get; }
    public Pressure Industry { get; }
    /// <summary>Manufacturing share of output below which industry counts as lost.</summary>
    public double IndustryNorm { get; }
    public double Adjust { get; }
    public double Enter { get; }
    public double Exit { get; }
    public double Warn { get; }
    public double Wear { get; }
    public double AiDebtCut { get; }

    private static readonly ConditionalWeakTable<ContentDatabase, DeclineParams> Cache = new();
    public static DeclineParams For(ContentDatabase content) => Cache.GetValue(content, c => new DeclineParams(c.Defines));

    private DeclineParams(Defines d)
    {
        Pressure P(string name)
        {
            var v = d.GetDoubleList("decline." + name);
            return new Pressure(v[0], v[1], v[2]);
        }
        Ageing = P("ageing");
        Overreach = P("overreach");
        Debt = P("debt");
        Industry = P("industry");
        IndustryNorm = d.GetDouble("decline.industry_norm");
        Adjust = d.GetDouble("decline.adjust_rate");
        Enter = d.GetDouble("decline.enter");
        Exit = d.GetDouble("decline.exit");
        Warn = d.GetDouble("decline.warn");
        Wear = d.GetDouble("decline.wear");
        AiDebtCut = d.GetDouble("decline.ai_debt_cut");
    }
}

/// <summary>
/// Ways for leaders to fall. Ageing, overreach, debt, lost industries and a government without direction put a nation under strain, which builds and fades over years.
/// Past a limit the nation declines: its infrastructure, industry and skills wear out faster than they are renewed, until strain drops well below
/// the limit again. Ageing is judged against the world, because every nation ages. Undeveloped nations have little to wear out, so decline is mainly a problem of the leaders.
/// </summary>
public static class Decline
{
    /// <summary>Retired people per working-age person in the whole world.</summary>
    public static double WorldAge(GameState s)
    {
        double old = 0, working = 0;
        foreach (var n in s.Nations)
            if (n.Exists) (old, working) = (old + n.Economy.Old, working + n.Economy.Working);
        return working > 0 ? old / working : 0;
    }

    /// <summary>Armed forces, strategic arms and mobilization as a share of GDP.</summary>
    public static double MilitaryBurden(NationEconomy e) => e.Gdp > 0 ? (e.SpendMilitary + e.SpendStrategic + e.SpendMobilization) * 12 / e.Gdp : 0;

    /// <summary>How far manufacturing falls short of a sound share of output, counting factories moved abroad as lost (0 = sound, 1 = none left).</summary>
    public static double LostIndustry(DeclineParams d, NationEconomy e)
        => e.Gdp > 0 ? Math.Clamp(1 - (e.Manufacturing - (e.Automation ? 0 : e.Workforce.Abroad.Sum(f => f.Value))) / (d.IndustryNorm * e.Gdp), 0, 1) : 0;

    /// <summary>The pressures as (label, points) lines; strain moves toward their sum.</summary>
    public static (string Label, double Value)[] Pressures(DeclineParams d, NationEconomy e, double worldAge) =>
    [
        ("Older population than the world's", d.Ageing.At(e.Working > 0 && worldAge > 0 ? e.Old / e.Working / worldAge : 0)),
        ("Military overreach", d.Overreach.At(MilitaryBurden(e))),
        ("Public debt", d.Debt.At(e.DebtRatio)),
        ("Lost industries", d.Industry.At(LostIndustry(d, e))),
        ("No national direction", e.DriveStrain),
    ];

    /// <summary>Yearly share of a development level lost to decline: in full from the level where growth is half as fast, and by the square of the level below it.</summary>
    public static double WearRate(DeclineParams d, EconomyParams p, NationEconomy e, double level)
    {
        if (!e.Declining) return 0;
        double height = Math.Min(1, level / Math.Max(1, p.DriftSlowLevel));
        return d.Wear * height * height;
    }

    public static void Monthly(Simulation sim, NationState n, double worldAge)
    {
        var d = DeclineParams.For(sim.Content);
        var e = n.Economy;
        double target = Pressures(d, e, worldAge).Sum(x => x.Value);
        e.Strain += (target - e.Strain) * d.Adjust;
        bool was = e.Declining;
        e.Declining = was ? e.Strain > d.Exit : e.Strain >= d.Enter;
        if (e.Declining == was || !sim.State.IsHuman(n.Id)) return;
        Cabinet.CabinetSystem.Log(sim, n.Id, "Economy", e.Declining ? "Our nation is in decline" : "The decline is over",
            e.Declining ? $"Infrastructure, industry and skills wear out faster than we renew them. Main causes: {Causes(d, e, worldAge)}." : "We renew more than we lose again.");
    }

    /// <summary>The two largest pressures, in words.</summary>
    public static string Causes(DeclineParams d, NationEconomy e, double worldAge)
        => string.Join(" and ", Pressures(d, e, worldAge).Where(x => x.Value > 0).OrderByDescending(x => x.Value).Take(2).Select(x => x.Label.ToLowerInvariant()));

    /// <summary>Budget limits an AI nation in decline sets itself: the peacetime military share and the cut to its debt target.</summary>
    public static (double Military, double DebtCut) AiReform(Simulation sim, NationState n)
    {
        var d = DeclineParams.For(sim.Content);
        if (!n.Economy.Declining) return (double.PositiveInfinity, 0);
        return (Military.MilitaryModel.AtWar(sim.State, n.Id) ? double.PositiveInfinity : d.Overreach.From, d.AiDebtCut);
    }
}
