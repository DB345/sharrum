using Meridian.Sim.Commands;

namespace Meridian.Sim.Energy;

internal static class EnergyChecks
{
    public static string? Nation(Simulation sim, int nation)
    {
        if (nation < 1 || nation > sim.State.Nations.Count) return $"Nation {nation} does not exist.";
        var n = sim.State.Nation(nation);
        if (!n.Exists) return $"{n.Name} no longer exists.";
        return n.Energy.Demand1999 > 0 ? null : $"{n.Name} has no power grid.";
    }

    public static string? Plant(Simulation sim, string id, out int index)
    {
        index = EnergyCatalog.For(sim.Content).IndexOf(id);
        return index < 0 ? $"Unknown power plant type '{id}'." : null;
    }
}

/// <summary>Builds power plants with public money: the cost is paid monthly through the budget while they are built.</summary>
[CommandType("energy.build")]
public sealed class BuildPlantCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public string Plant { get; set; } = "";
    public double Gw { get; set; }

    public string? Validate(Simulation sim)
    {
        var err = EnergyChecks.Nation(sim, Nation) ?? EnergyChecks.Plant(sim, Plant, out _);
        if (err is not null) return err;
        if (!double.IsFinite(Gw) || Gw <= 0 || Gw > 1000) return "Choose between 0 and 1,000 GW.";
        var cat = EnergyCatalog.For(sim.Content);
        return EnergyModel.BuildProblem(cat, sim.State.Nation(Nation), cat.Plants[cat.IndexOf(Plant)], Gw);
    }

    public void Apply(Simulation sim) => EnergyActions.Build(sim, Nation, EnergyCatalog.For(sim.Content).IndexOf(Plant), Gw, isPublic: true);
}

/// <summary>Sets the national stance on a plant type: 0 bans new builds (and retires the fleet early), 1 is neutral, up to 2 favours it.</summary>
[CommandType("energy.set_policy")]
public sealed class SetPlantPolicyCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public string Plant { get; set; } = "";
    public double Weight { get; set; } = 1;

    public string? Validate(Simulation sim)
        => EnergyChecks.Nation(sim, Nation) ?? EnergyChecks.Plant(sim, Plant, out _)
           ?? (double.IsFinite(Weight) && Weight >= 0 && Weight <= 2 ? null : "The weight must be between 0 (ban) and 2 (strongly favour).");

    public void Apply(Simulation sim)
    {
        sim.State.Nation(Nation).Energy.Policy[EnergyCatalog.For(sim.Content).IndexOf(Plant)] = Weight;
        sim.State.EconomyRevision++;
    }
}

/// <summary>Sets the share of the electricity bill the state pays.</summary>
[CommandType("energy.set_subsidy")]
public sealed class SetEnergySubsidyCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public double Subsidy { get; set; }

    public string? Validate(Simulation sim)
    {
        var err = EnergyChecks.Nation(sim, Nation);
        if (err is not null) return err;
        double max = EnergyParams.For(sim.Content).SubsidyMax;
        return double.IsFinite(Subsidy) && Subsidy >= 0 && Subsidy <= max + 1e-9 ? null : $"The subsidy must be between 0 and {max:P0}.";
    }

    public void Apply(Simulation sim)
    {
        sim.State.Nation(Nation).Energy.Subsidy = Subsidy;
        sim.State.EconomyRevision++;
    }
}

/// <summary>Builds or expands a power link to a neighbour (land border, or a shared sea with transmission technology). Each side pays half.</summary>
[CommandType("energy.build_link")]
public sealed class BuildPowerLinkCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public int Target { get; set; }
    public double Gw { get; set; }

    public string? Validate(Simulation sim)
    {
        var err = EnergyChecks.Nation(sim, Nation) ?? EnergyChecks.Nation(sim, Target);
        if (err is not null) return err;
        if (!double.IsFinite(Gw) || Gw <= 0 || Gw > 200) return "Choose between 0 and 200 GW.";
        if (EnergyActions.LinkProblem(sim, Nation, Target, out bool sea) is { } problem) return problem;
        return EnergyActions.CanPayLink(sim, sim.State.Nation(Nation), sim.State.Nation(Target), sea, Gw) ? null : $"{sim.State.Nation(Target).Name} cannot pay its half. Choose a smaller link.";
    }

    public void Apply(Simulation sim) => EnergyActions.BuildLink(sim, Nation, Target, Gw);
}
