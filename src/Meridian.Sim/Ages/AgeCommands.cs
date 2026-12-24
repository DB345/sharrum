using Meridian.Sim.Commands;

namespace Meridian.Sim.Ages;

/// <summary>Chooses who decides: ministers, ministers advised by algorithms, or the algorithms.</summary>
[CommandType("age.regime")]
public sealed class SetRegimeCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public int Regime { get; set; }
    public string? Validate(Simulation sim) => AgeRules.RegimeProblem(sim, Nation, Regime);
    public void Apply(Simulation sim) => AgeRules.SetRegime(sim, Nation, Regime);
}

/// <summary>Starts a round of water works: desalination, reservoirs and pipes.</summary>
[CommandType("age.water")]
public sealed class BuildWaterCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public string? Validate(Simulation sim) => AgeRules.WorksProblem(sim, Nation);
    public void Apply(Simulation sim) => AgeRules.BuildWorks(sim, Nation);
}

/// <summary>Claims a free place in orbit, or tries to take one from another nation (<see cref="Target"/>).</summary>
[CommandType("age.orbit")]
public sealed class OrbitCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public string Kind { get; set; } = "";
    public int Target { get; set; }
    public string? Validate(Simulation sim) => Target == 0 ? AgeRules.ClaimProblem(sim, Nation, Kind) : AgeRules.ContestProblem(sim, Nation, Target, Kind);
    public void Apply(Simulation sim)
    {
        if (Target == 0) AgeRules.Claim(sim, Nation, Kind);
        else AgeRules.Contest(sim, Nation, Target, Kind);
    }
}

/// <summary>Buys a province from a friendly nation to resettle people the sea has driven out.</summary>
[CommandType("age.land")]
public sealed class BuyLandCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public int Province { get; set; }
    public string? Validate(Simulation sim) => AgeRules.LandProblem(sim, Nation, Province);
    public void Apply(Simulation sim) => AgeRules.BuyLand(sim, Nation, Province);
}
