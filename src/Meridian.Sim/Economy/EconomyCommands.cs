using Meridian.Sim.Commands;

namespace Meridian.Sim.Economy;

internal static class CommandChecks
{
    public static string? Nation(Simulation sim, int nation)
    {
        if (nation < 1 || nation > sim.State.Nations.Count) return $"Nation {nation} does not exist.";
        return sim.State.Nation(nation).Exists ? null : $"{sim.State.Nation(nation).Name} no longer exists.";
    }

    public static string? Share(string name, double v, double min, double max)
        => double.IsFinite(v) && v >= min - 1e-12 && v <= max + 1e-12 ? null : $"{name} must be between {min:P0} and {max:P0} of GDP.";
}

/// <summary>Sets a nation's tax rate and spending (shares of GDP per year).</summary>
[CommandType("econ.set_budget")]
public sealed class SetBudgetCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public double TaxRate { get; set; }
    public double Military { get; set; }
    public double Development { get; set; }
    public double Research { get; set; }
    public double Social { get; set; }

    public string? Validate(Simulation sim)
    {
        var p = EconomyParams.For(sim.Content);
        return CommandChecks.Nation(sim, Nation)
            ?? CommandChecks.Share("Tax rate", TaxRate, p.TaxMin, p.TaxMax)
            ?? CommandChecks.Share("Military spending", Military, 0, p.SliderMax)
            ?? CommandChecks.Share("Development spending", Development, 0, p.SliderMax)
            ?? CommandChecks.Share("Research spending", Research, 0, p.SliderMax)
            ?? CommandChecks.Share("Social spending", Social, 0, p.SocialSliderMax)
            ?? Meridian.Sim.Military.MilitaryModel.DisarmProblem(sim, Nation, Military);
    }

    public void Apply(Simulation sim)
    {
        var e = sim.State.Nation(Nation).Economy;
        e.TaxRate = TaxRate;
        e.Military = Military;
        e.Development = Development;
        e.Research = Research;
        e.Social = Social;
        sim.State.EconomyRevision++;
    }
}

/// <summary>Turns automatic development spending on or off for a nation.</summary>
[CommandType("econ.set_auto_invest")]
public sealed class SetAutoInvestCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public bool Enabled { get; set; }

    public string? Validate(Simulation sim) => CommandChecks.Nation(sim, Nation);

    public void Apply(Simulation sim)
    {
        sim.State.Nation(Nation).Economy.AutoInvest = Enabled;
        sim.State.EconomyRevision++;
    }
}

/// <summary>Pays from the treasury (then the development fund) to raise one development track of an owned province by one level.</summary>
[CommandType("econ.invest")]
public sealed class InvestCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public int Province { get; set; }
    public DevTrack Track { get; set; }

    public string? Validate(Simulation sim)
    {
        var err = CommandChecks.Nation(sim, Nation);
        if (err is not null) return err;
        if (Province < 1 || Province > sim.State.Provinces.Count) return $"Province {Province} does not exist.";
        if (!Enum.IsDefined(Track)) return "Unknown development track.";
        var s = sim.State.Province(Province);
        if (s.Flooded) return "Flooded land cannot be developed.";
        if (s.Owner != Nation) return $"{sim.Map.Province(Province).Name} is not owned by {sim.State.Nation(Nation).Name}.";
        var e = sim.State.Nation(Nation).Economy;
        double cost = EconomyModel.InvestCost(EconomyParams.For(sim.Content), sim.Map.Province(Province), s, e, Track);
        if (e.Treasury + e.DevelopmentFund < cost) return $"Costs {cost:N2} bn but only {e.Treasury + e.DevelopmentFund:N2} bn is available.";
        return null;
    }

    public void Apply(Simulation sim)
    {
        var p = EconomyParams.For(sim.Content);
        var e = sim.State.Nation(Nation).Economy;
        var s = sim.State.Province(Province);
        var def = sim.Map.Province(Province);
        double cost = EconomyModel.InvestCost(p, def, s, e, Track);
        double fromFund = Math.Min(e.DevelopmentFund, cost);
        e.DevelopmentFund -= fromFund;
        Meridian.Sim.Finance.Ledger.Post(e, "Development purchases", -(cost - fromFund));
        EconomyModel.SetLevel(s, Track, EconomyModel.Level(s, Track) + 1);
        Ideas.NationalDrive.Act(sim, Nation, x => x.DecisionBuild);
        double before = s.Gdp;
        var output = EconomyModel.Output(p, def, s, e);
        s.Gdp = output.Total + output.Agriculture * (s.Harvest(e.CropLoss) - 1);
        e.Gdp += s.Gdp - before;
        sim.State.EconomyRevision++;
    }
}
