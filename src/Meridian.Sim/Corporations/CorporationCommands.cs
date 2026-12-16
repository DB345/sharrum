using Meridian.Sim.Commands;
using Meridian.Sim.Politics;

namespace Meridian.Sim.Corporations;

/// <summary>Tax breaks for a corporation: it invests here and lobbies abroad for us.</summary>
[CommandType("corporation.court")]
public sealed class CourtCorporationCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public int Corp { get; set; }
    public string? Validate(Simulation sim) => PoliticsCommands.Nation(sim, Nation) ?? Meridian.Sim.Corporations.Corp.CourtProblem(sim, Nation, Corp);
    public void Apply(Simulation sim) => Meridian.Sim.Corporations.Corp.Court(sim, Nation, Corp);
}

/// <summary>Regulates a corporation here (On = false lifts it).</summary>
[CommandType("corporation.regulate")]
public sealed class RegulateCorporationCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public int Corp { get; set; }
    public bool On { get; set; } = true;
    public string? Validate(Simulation sim) => PoliticsCommands.Nation(sim, Nation) ?? Meridian.Sim.Corporations.Corp.RegulateProblem(sim, Nation, Corp, On);
    public void Apply(Simulation sim) => Meridian.Sim.Corporations.Corp.Regulate(sim, Nation, Corp, On);
}

/// <summary>Seizes a corporation's local business and concessions.</summary>
[CommandType("corporation.nationalize")]
public sealed class NationalizeCorporationCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public int Corp { get; set; }
    public string? Validate(Simulation sim) => PoliticsCommands.Nation(sim, Nation) ?? Meridian.Sim.Corporations.Corp.NationalizeProblem(sim, Nation, Corp);
    public void Apply(Simulation sim) => Meridian.Sim.Corporations.Corp.Nationalize(sim, Nation, Corp);
}

/// <summary>Awards a corporation a government contract.</summary>
[CommandType("corporation.contract")]
public sealed class ContractCorporationCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public int Corp { get; set; }
    public string? Validate(Simulation sim) => PoliticsCommands.Nation(sim, Nation) ?? Meridian.Sim.Corporations.Corp.ContractProblem(sim, Nation, Corp);
    public void Apply(Simulation sim) => Meridian.Sim.Corporations.Corp.Contract(sim, Nation, Corp);
}

/// <summary>Makes a home corporation our national champion (Corp 0 drops it).</summary>
[CommandType("corporation.champion")]
public sealed class ChampionCorporationCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public int Corp { get; set; }
    public string? Validate(Simulation sim) => PoliticsCommands.Nation(sim, Nation) ?? Meridian.Sim.Corporations.Corp.ChampionProblem(sim, Nation, Corp);
    public void Apply(Simulation sim) => Meridian.Sim.Corporations.Corp.SetChampion(sim, Nation, Corp);
}

/// <summary>Awards a deposit's concession to a bidding corporation.</summary>
[CommandType("corporation.award_concession")]
public sealed class AwardConcessionCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public int Province { get; set; }
    public int Good { get; set; }
    public int Corp { get; set; }
    public string? Validate(Simulation sim) => PoliticsCommands.Nation(sim, Nation) ?? Meridian.Sim.Corporations.Corp.AwardProblem(sim, Nation, Province, Good, Corp);
    public void Apply(Simulation sim) => Meridian.Sim.Corporations.Corp.Award(sim, Nation, Province, Good, Corp);
}
