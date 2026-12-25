using Meridian.Sim.Cabinet;
using Meridian.Sim.Commands;
using Meridian.Sim.Corporations;
using Meridian.Sim.Diplomacy;

namespace Meridian.Sim.Industry;

/// <summary>Shared checks for industrial orders: commands, the AI and the presentation quote the same terms.</summary>
public static class IndustryActions
{
    public sealed record Quote(string Industry, int Size, double Capacity, double Cost, double Instalment, int Months, string? Problem);

    public static Quote? Price(Simulation sim, int nation, string industry, int size, int corporation)
    {
        var cat = IndustryCatalog.For(sim.Content);
        var s = sim.State;
        int i = cat.IndexOf(industry);
        if (i < 0 || !cat.Present) return null;
        if (!s.Industry.Nations.TryGetValue(nation, out var ni)) return new(industry, size, 0, 0, 0, 0, "No industrial base.");
        if (size < 0 || size >= cat.Rules.ProjectSteps.Length) return new(industry, size, 0, 0, 0, 0, "Unknown project size.");
        var d = cat.Industries[i];
        var (capacity, cost) = IndustryModel.ProjectTerms(cat.Rules, d, ni.Lines[i], size, ni.Policy);
        double instalment = cost / d.BuildMonths;
        var e = s.Nation(nation).Economy;
        string? problem = !DiplomacyActions.Valid(s, nation) ? "No active government." :
            ni.Projects.Count(p => p.Corporation == corporation || corporation == 0 && p.Public) >= cat.Rules.ProjectLimit ? "Construction queue full." :
            capacity <= 0 ? "No demand for this industry." : null;
        if (problem == null && corporation == 0)
            problem = e.DefaultMonthsLeft > 0 ? "No credit while in default." : e.Treasury < instalment ? "Treasury cannot cover the first instalment." : null;
        if (problem == null && corporation != 0)
        {
            var c = Corp.Get(s, corporation);
            problem = c == null ? "Unknown corporation." : c.Home != nation ? "Only domestic corporations build at home." :
                Corp.Banned(s, nation, corporation) ? "Corporation is banned." : c.Wealth < cost * 0.25 ? "Corporation cannot finance the plant." : null;
        }
        return new(industry, size, capacity, cost, corporation == 0 ? instalment : 0, d.BuildMonths, problem);
    }

    public static IndustryProject Start(Simulation sim, int nation, string industry, int size, int corporation)
    {
        var cat = IndustryCatalog.For(sim.Content);
        var q = Price(sim, nation, industry, size, corporation)!;
        var s = sim.State;
        var ni = s.Industry.Nations[nation];
        var project = new IndustryProject
        {
            Id = s.Industry.NextProject++, Industry = cat.IndexOf(industry), Capacity = q.Capacity, Cost = q.Cost,
            MonthsLeft = q.Months, Public = corporation == 0, Corporation = corporation,
        };
        ni.Projects.Add(project);
        s.Industry.Revision++;
        s.EconomyRevision++;
        CabinetSystem.Log(sim, nation, "Industry", "Plant ordered", $"{cat.Industries[project.Industry].Name}: ${q.Cost:N2}bn over {q.Months} months.");
        return project;
    }
}

/// <summary>Orders a new plant. Public plants are paid in monthly instalments from the treasury; a domestic corporation can build at its own cost.</summary>
[CommandType("industry.invest")]
public sealed class IndustryInvestCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public string Industry { get; set; } = "";
    /// <summary>Index into rules.projectSteps (0 = small).</summary>
    public int Size { get; set; }
    public int Corporation { get; set; }
    public string? Validate(Simulation sim)
    {
        var q = IndustryActions.Price(sim, Nation, Industry, Size, Corporation);
        return q == null ? "Unknown industry." : q.Problem;
    }
    public void Apply(Simulation sim) => IndustryActions.Start(sim, Nation, Industry, Size, Corporation);
}

/// <summary>Stops a public project. Instalments already paid are not returned.</summary>
[CommandType("industry.cancel")]
public sealed class IndustryCancelCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public int Project { get; set; }
    public string? Validate(Simulation sim)
        => sim.State.Industry.Nations.TryGetValue(Nation, out var ni) && ni.Projects.Any(p => p.Id == Project && p.Public) ? null : "No such public project.";
    public void Apply(Simulation sim)
    {
        var ni = sim.State.Industry.Nations[Nation];
        ni.Projects.RemoveAll(p => p.Id == Project);
        sim.State.Industry.Revision++;
        sim.State.EconomyRevision++;
    }
}

/// <summary>Sets the industrial policy: market (no subsidies), targeted (subsidies pull private capital into strategic industries) or state-led (cheaper public plants, less private capital).</summary>
[CommandType("industry.policy")]
public sealed class IndustryPolicyCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public IndustrialPolicy Policy { get; set; }
    public string? Validate(Simulation sim)
        => !sim.State.Industry.Nations.ContainsKey(Nation) ? "No industrial base." :
           !Enum.IsDefined(Policy) ? "Unknown policy." :
           sim.State.Industry.Nations[Nation].Policy == Policy ? "Policy already in force." : null;
    public void Apply(Simulation sim)
    {
        sim.State.Industry.Nations[Nation].Policy = Policy;
        sim.State.Industry.Revision++;
        sim.State.EconomyRevision++;
    }
}

/// <summary>Pays to keep a troubled industry open, or stops paying.</summary>
[CommandType("industry.rescue")]
public sealed class IndustryRescueCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public string Industry { get; set; } = "";
    public bool On { get; set; }
    public string? Validate(Simulation sim)
    {
        var cat = IndustryCatalog.For(sim.Content);
        int i = cat.IndexOf(Industry);
        if (i < 0) return "Unknown industry.";
        if (!sim.State.Industry.Nations.TryGetValue(Nation, out var ni)) return "No industrial base.";
        var l = ni.Lines[i];
        if (l.Rescue == On) return On ? "We already pay to keep it open." : "We are not paying for this industry.";
        if (!On) return null;
        if (l.Distress <= cat.Rules.RescueEnds) return "It does not need help.";
        var e = sim.State.Nation(Nation).Economy;
        return e.DefaultMonthsLeft > 0 ? "No credit while in default." : e.Treasury < IndustryModel.RescueCost(cat.Rules, cat.Industries[i], l) ? "The treasury cannot cover the first month." : null;
    }
    public void Apply(Simulation sim)
    {
        sim.State.Industry.Nations[Nation].Lines[IndustryCatalog.For(sim.Content).IndexOf(Industry)].Rescue = On;
        sim.State.Industry.Revision++;
        sim.State.EconomyRevision++;
    }
}
