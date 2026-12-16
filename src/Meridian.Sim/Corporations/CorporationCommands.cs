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

/// <summary>Hires a security corporation's contractors: an army at the capital, paid monthly.</summary>
[CommandType("corporation.hire_contractors")]
public sealed class HireContractorsCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public int Corp { get; set; }
    public int Units { get; set; } = 3;
    public bool ByConcession { get; set; }
    public string? Validate(Simulation sim) => PoliticsCommands.Nation(sim, Nation) ?? Contractors.HireProblem(sim, Nation, Corp, Units, ByConcession);
    public void Apply(Simulation sim) => Contractors.Hire(sim, Nation, Corp, Units, ByConcession);
}

/// <summary>Ends a contractor contract: the contractors leave.</summary>
[CommandType("corporation.end_contractors")]
public sealed class EndContractorsCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public int Corp { get; set; }
    public string? Validate(Simulation sim) => PoliticsCommands.Nation(sim, Nation) ?? Contractors.EndProblem(sim, Nation, Corp);
    public void Apply(Simulation sim) => Contractors.End(sim, Nation, Corp);
}

/// <summary>Scripted scenario for screenshots and playtests: the richest security corporation takes the nation over as a client state.</summary>
[CommandType("scenario.corporate_client")]
public sealed class CorporateClientScenarioCommand : ICommand
{
    public int Nation { get; set; }
    public string? Validate(Simulation sim) => Meridian.Sim.Corporations.Corp.Alive(sim.State, Nation) ? null : "No such nation.";
    public void Apply(Simulation sim)
    {
        var s = sim.State;
        var c = s.Corporations.Corporations.Where(x => Contractors.Security(sim, x)).OrderByDescending(x => x.Wealth).ThenBy(x => x.Id).FirstOrDefault();
        if (c is null) return;
        s.Corporations.Captures.RemoveAll(k => k.Nation == Nation);
        var k = new CaptureState { Nation = Nation, Corp = c.Id, SinceDay = Meridian.Sim.Corporations.Corp.Today(s) };
        s.Corporations.Captures.Add(k);
        Contractors.Install(sim, CorporationParams.For(sim.Content), k, c, s.Nation(Nation));
    }
}
