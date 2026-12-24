using Meridian.Sim.Commands;

namespace Meridian.Sim.Technology;

internal static class TechChecks
{
    public static string? Nation(Simulation sim, int nation)
    {
        if (nation < 1 || nation > sim.State.Nations.Count) return $"Nation {nation} does not exist.";
        return sim.State.Nation(nation).Exists ? null : $"{sim.State.Nation(nation).Name} no longer exists.";
    }

    public static string? Tech(Simulation sim, string id, out int index)
    {
        index = TechCatalog.For(sim.Content).IndexOf(id);
        return index < 0 ? $"Unknown technology '{id}'." : null;
    }

    public static string? Project(Simulation sim, string id, out int index)
    {
        index = TechCatalog.For(sim.Content).ProjectIndex(id);
        return index < 0 ? $"Unknown world project '{id}'." : null;
    }
}

/// <summary>Splits research points between the branches (weights are normalised; at least one must be positive).</summary>
[CommandType("tech.set_focus")]
public sealed class SetResearchFocusCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public double[] Focus { get; set; } = Array.Empty<double>();

    public string? Validate(Simulation sim)
    {
        var err = TechChecks.Nation(sim, Nation);
        if (err is not null) return err;
        int branches = TechCatalog.For(sim.Content).Branches.Count;
        if (Focus.Length != branches) return $"Give a weight for each of the {branches} branches.";
        if (Focus.Any(f => !double.IsFinite(f) || f < 0)) return "Weights must be zero or more.";
        return Focus.Sum() > 0 ? null : "At least one branch needs a positive weight.";
    }

    public void Apply(Simulation sim)
    {
        var nt = sim.State.Nation(Nation).Tech;
        double sum = Focus.Sum();
        for (int b = 0; b < Focus.Length; b++) nt.Focus[b] = Focus[b] / sum;
        sim.State.EconomyRevision++;
    }
}

/// <summary>Chooses what a branch researches next ("" in Tech with a branch id in Branch returns it to the cheapest available).</summary>
[CommandType("tech.set_target")]
public sealed class SetResearchTargetCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public string Tech { get; set; } = "";
    /// <summary>Branch id, used only when Tech is empty.</summary>
    public string Branch { get; set; } = "";

    public string? Validate(Simulation sim)
    {
        var err = TechChecks.Nation(sim, Nation);
        if (err is not null) return err;
        var cat = TechCatalog.For(sim.Content);
        if (Tech.Length == 0)
            return cat.Branches.Any(b => b.Id == Branch) ? null : $"Unknown branch '{Branch}'.";
        err = TechChecks.Tech(sim, Tech, out var t);
        if (err is not null) return err;
        var nt = sim.State.Nation(Nation).Tech;
        var def = cat.Techs[t];
        if (nt.Known[t]) return $"{def.Name} is already known.";
        if (!TechModel.Available(def, nt))
            return $"{def.Name} needs {string.Join(", ", def.Requires.Where(r => !nt.Known[r]).Select(r => cat.Techs[r].Name))} first.";
        return null;
    }

    public void Apply(Simulation sim)
    {
        var cat = TechCatalog.For(sim.Content);
        var nt = sim.State.Nation(Nation).Tech;
        if (Tech.Length == 0) nt.Target[cat.Branches.First(b => b.Id == Branch).Index] = -1;
        else
        {
            int t = cat.IndexOf(Tech);
            nt.Target[cat.Techs[t].Branch] = t;
        }
        sim.State.EconomyRevision++;
    }
}

/// <summary>Buys a technology licence from the largest non-rival nation that knows it (civilian techs only).</summary>
[CommandType("tech.license")]
public sealed class LicenseTechCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public string Tech { get; set; } = "";

    public string? Validate(Simulation sim)
    {
        var err = TechChecks.Nation(sim, Nation) ?? TechChecks.Tech(sim, Tech, out _);
        if (err is not null) return err;
        var cat = TechCatalog.For(sim.Content);
        int t = cat.IndexOf(Tech);
        var def = cat.Techs[t];
        var nt = sim.State.Nation(Nation).Tech;
        if (nt.Known[t]) return $"{def.Name} is already known.";
        if (def.Military) return "Military technology is not for sale.";
        if (!TechModel.Available(def, nt)) return $"{def.Name} needs its prerequisites first.";
        var (seller, price) = TechActions.LicenseQuote(sim, Nation, t);
        if (seller == 0) return $"No nation willing to sell knows {def.Name}.";
        var e = sim.State.Nation(Nation).Economy;
        return e.Treasury < price ? $"The licence costs {price:N2} bn but the treasury holds {e.Treasury:N2} bn." : null;
    }

    public void Apply(Simulation sim) => TechActions.License(sim, Nation, TechCatalog.For(sim.Content).IndexOf(Tech));
}

/// <summary>Gives a known technology to another nation, free.</summary>
[CommandType("tech.gift")]
public sealed class GiftTechCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public int Target { get; set; }
    public string Tech { get; set; } = "";

    public string? Validate(Simulation sim)
    {
        var err = TechChecks.Nation(sim, Nation) ?? TechChecks.Nation(sim, Target) ?? TechChecks.Tech(sim, Tech, out _);
        if (err is not null) return err;
        return TechActions.GiftProblem(sim, Nation, Target, TechCatalog.For(sim.Content).IndexOf(Tech));
    }

    public void Apply(Simulation sim) => TechActions.Gift(sim, Nation, Target, TechCatalog.For(sim.Content).IndexOf(Tech));
}

/// <summary>Starts a world project (needs its unlocking tech); the starter pays in from next month.</summary>
[CommandType("project.start")]
public sealed class StartProjectCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public string Project { get; set; } = "";

    public string? Validate(Simulation sim)
        => TechChecks.Nation(sim, Nation) ?? TechChecks.Project(sim, Project, out var p) ?? TechActions.StartProblem(sim, Nation, p);

    public void Apply(Simulation sim) => TechActions.Start(sim, Nation, TechCatalog.For(sim.Content).ProjectIndex(Project));
}

/// <summary>Joins a world project under way and shares its cost and benefit.</summary>
[CommandType("project.join")]
public sealed class JoinProjectCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public string Project { get; set; } = "";

    public string? Validate(Simulation sim)
        => TechChecks.Nation(sim, Nation) ?? TechChecks.Project(sim, Project, out var p) ?? TechActions.JoinProblem(sim, Nation, p);

    public void Apply(Simulation sim) => TechActions.Join(sim, Nation, TechCatalog.For(sim.Content).ProjectIndex(Project));
}

/// <summary>Leaves a world project under way; money already paid is lost and no benefit is received.</summary>
[CommandType("project.leave")]
public sealed class LeaveProjectCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public string Project { get; set; } = "";

    public string? Validate(Simulation sim)
    {
        var err = TechChecks.Nation(sim, Nation) ?? TechChecks.Project(sim, Project, out _);
        if (err is not null) return err;
        var inst = TechActions.Instance(sim.State, TechCatalog.For(sim.Content).ProjectIndex(Project));
        if (inst is null || !inst.Members.Contains(Nation)) return "We are not part of this project.";
        return inst.Completed ? "The project is complete." : null;
    }

    public void Apply(Simulation sim) => TechActions.Leave(sim, Nation, TechCatalog.For(sim.Content).ProjectIndex(Project));
}

/// <summary>Pays extra into a world project to lead it, or stops doing so. The member that has paid the most leads it when it is finished.</summary>
[CommandType("project.push")]
public sealed class PushProjectCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public string Project { get; set; } = "";
    public bool Enabled { get; set; }

    public string? Validate(Simulation sim)
        => TechChecks.Nation(sim, Nation) ?? TechChecks.Project(sim, Project, out var p) ?? TechActions.PushProblem(sim, Nation, p);

    public void Apply(Simulation sim) => TechActions.Push(sim, Nation, TechCatalog.For(sim.Content).ProjectIndex(Project), Enabled);
}
