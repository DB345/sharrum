using Meridian.Sim.Commands;
using Meridian.Sim.World;

namespace Meridian.Sim.Politics;

/// <summary>Shared checks and actions for the politics commands (also used by the AI).</summary>
public static class PoliticsCommands
{
    public static string? Nation(Simulation sim, int nation)
    {
        if (nation < 1 || nation > sim.State.Nations.Count) return $"Nation {nation} does not exist.";
        var n = sim.State.Nation(nation);
        return n.Exists ? null : $"{n.Name} no longer exists.";
    }

    /// <summary>A theocracy's clerical council must be content to allow major changes.</summary>
    public static string? Council(Simulation sim, NationState n)
    {
        var cat = PoliticsCatalog.For(sim.Content);
        var p = PoliticsParams.For(sim.Content);
        var g = cat.Governments[n.Politics.Government];
        if (g.Council < 0) return null;
        var f = n.Politics.Factions.FirstOrDefault(x => x.Faction == g.Council);
        if (f is null || f.Satisfaction >= p.CouncilSatisfaction) return null;
        return $"The {cat.Factions[g.Council].Name.ToLowerInvariant()} council refuses (satisfaction {f.Satisfaction:0}, needs {p.CouncilSatisfaction:0}).";
    }

    /// <summary>Why a reform to <paramref name="government"/> cannot happen now (null = it can).</summary>
    public static string? ReformBlocked(Simulation sim, NationState n, int government)
    {
        var cat = PoliticsCatalog.For(sim.Content);
        var p = PoliticsParams.For(sim.Content);
        var np = n.Politics;
        if (government < 0 || government >= cat.Governments.Count) return "Unknown government.";
        var g = cat.Governments[government];
        if (government == np.Government) return $"Already a {g.Name.ToLowerInvariant()}.";
        if (g.Id == "transitional") return "A transitional administration cannot be chosen.";
        if (cat.Governments[np.Government].Id == "transitional") return "Wait for the transitional administration to hand over.";
        if (n.Economy.Stability < p.ReformMinStability) return $"Too unstable to reform (needs stability {p.ReformMinStability:0.0}).";
        if (np.MonthsSinceChange < p.ReformMinMonths) return $"The government changed too recently ({np.MonthsSinceChange} of {p.ReformMinMonths} months).";
        return Council(sim, n);
    }

    /// <summary>Changes the form of government peacefully, at a cost in stability and legitimacy.</summary>
    public static void Reform(Simulation sim, NationState n, int government)
    {
        var cat = PoliticsCatalog.For(sim.Content);
        var p = PoliticsParams.For(sim.Content);
        var g = cat.Governments[government];
        int lf = n.Politics.Leader.Faction;
        PoliticsActions.ChangeGovernment(sim, n, government, lf, "reform", $"{n.Name} becomes a {g.Name.ToLowerInvariant()}.", sim.State.Rng);
        n.Economy.Stability = Math.Clamp(n.Economy.Stability + p.ReformStabilityCost, -3, 3);
        n.Politics.Legitimacy = PoliticsModel.Clamp100(cat.Governments[government].LegitimacyTarget + p.ReformLegitimacy);
        n.Politics.LastReformYear = sim.State.Clock.Date.Year;
        sim.State.Politics.Reforms++;
        sim.State.EconomyRevision++;
    }
}

/// <summary>Sets media control: 0 free press, 1 guided, 2 state-controlled (more approval, less legitimacy).</summary>
[CommandType("politics.set_media")]
public sealed class SetMediaCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public int Level { get; set; }

    public string? Validate(Simulation sim)
        => PoliticsCommands.Nation(sim, Nation) ?? (Level is < 0 or > 2 ? "Media control is 0, 1 or 2." : null);

    public void Apply(Simulation sim) { sim.State.Nation(Nation).Politics.MediaControl = Level; sim.State.EconomyRevision++; }
}

/// <summary>Sets immigration policy: 0 open, 1 restricted, 2 closed.</summary>
[CommandType("politics.set_immigration")]
public sealed class SetImmigrationCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public int Level { get; set; }

    public string? Validate(Simulation sim)
        => PoliticsCommands.Nation(sim, Nation) ?? (Level is < 0 or > 2 ? "Immigration policy is 0, 1 or 2." : null);

    public void Apply(Simulation sim) { sim.State.Nation(Nation).Politics.ImmigrationPolicy = Level; sim.State.EconomyRevision++; }
}

/// <summary>Switches the economic model (free market, mixed, state-directed); costs some stability and legitimacy.</summary>
[CommandType("politics.set_economic_model")]
public sealed class SetEconomicModelCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public string Model { get; set; } = "";

    public string? Validate(Simulation sim)
    {
        var err = PoliticsCommands.Nation(sim, Nation);
        if (err is not null) return err;
        var cat = PoliticsCatalog.For(sim.Content);
        int m = cat.EconomicModel(Model);
        if (m < 0) return $"Unknown economic model '{Model}'.";
        var n = sim.State.Nation(Nation);
        if (n.Politics.EconomicModel == m) return "That is already the economic model.";
        return PoliticsCommands.Council(sim, n);
    }

    public void Apply(Simulation sim)
    {
        var cat = PoliticsCatalog.For(sim.Content);
        var p = PoliticsParams.For(sim.Content);
        var n = sim.State.Nation(Nation);
        n.Politics.EconomicModel = cat.EconomicModel(Model);
        n.Economy.Stability = Math.Clamp(n.Economy.Stability + p.ReformStabilityCost / 2, -3, 3);
        n.Politics.Legitimacy = PoliticsModel.Clamp100(n.Politics.Legitimacy + p.ReformLegitimacy / 2);
        PoliticsSystem.ApplyEffects(sim, n);
        sim.State.EconomyRevision++;
    }
}

/// <summary>Reforms the form of government (e.g. an autocracy holding elections).</summary>
[CommandType("politics.reform")]
public sealed class ReformCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public string Government { get; set; } = "";

    public string? Validate(Simulation sim)
        => PoliticsCommands.Nation(sim, Nation)
           ?? PoliticsCommands.ReformBlocked(sim, sim.State.Nation(Nation), PoliticsCatalog.For(sim.Content).Government(Government));

    public void Apply(Simulation sim)
        => PoliticsCommands.Reform(sim, sim.State.Nation(Nation), PoliticsCatalog.For(sim.Content).Government(Government));
}

/// <summary>Chooses the targets of the current five-year plan (one-party states, within its first year).</summary>
[CommandType("politics.set_plan")]
public sealed class SetPlanCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public List<string> Targets { get; set; } = new();

    public string? Validate(Simulation sim)
    {
        var err = PoliticsCommands.Nation(sim, Nation);
        if (err is not null) return err;
        var cat = PoliticsCatalog.For(sim.Content);
        var p = PoliticsParams.For(sim.Content);
        var n = sim.State.Nation(Nation);
        if (!cat.Governments[n.Politics.Government].Plans) return "Only one-party states run five-year plans.";
        if (Targets.Count != p.AiPlanCount || Targets.Distinct().Count() != Targets.Count) return $"Choose {p.AiPlanCount} different targets.";
        foreach (var t in Targets) if (cat.PlanTarget(t) < 0) return $"Unknown plan target '{t}'.";
        int started = n.Politics.PlanEndDay - p.PlanYears * 365;
        if (PoliticsActions.Today(sim.State) - started > 365) return "The plan can only be changed in its first year.";
        return null;
    }

    public void Apply(Simulation sim)
    {
        var cat = PoliticsCatalog.For(sim.Content);
        var n = sim.State.Nation(Nation);
        int end = n.Politics.PlanEndDay;
        PoliticsSystem.StartPlan(sim, n, Targets.Select(cat.PlanTarget));
        if (end > 0) n.Politics.PlanEndDay = end; // the plan keeps its deadline
        sim.State.EconomyRevision++;
    }
}
