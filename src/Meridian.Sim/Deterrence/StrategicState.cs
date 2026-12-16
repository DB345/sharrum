using Meridian.Sim.Commands;
using Meridian.Sim.Politics;

namespace Meridian.Sim.Deterrence;

public enum Tier { None, Minimal, Regional, Strategic }
public enum Project { None, Acquisition, Defense }
public enum Policy { Expand, Defense, Cancel, Repair, Treaty }

/// <summary>Game status only. Deadlines are exclusive simulation day numbers.</summary>
public sealed class StrategicState
{
    public Tier Tier { get; set; }
    public Tier Defense { get; set; }
    public Project Project { get; set; }
    public int Months { get; set; }
    public bool UpkeepPaid { get; set; }
    public Project FundedProject { get; set; }
    public int Arrears { get; set; }
    public int TreatyUntil { get; set; }
    public bool Unstable { get; set; }
    public int LooseEvents { get; set; }
    public int LastEventUntil { get; set; }
    public int Completed { get; set; }
    public int Treaties { get; set; }
}

[CommandType("deterrence.policy")]
public sealed class PolicyCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public Policy Action { get; set; }
    public string? Validate(Simulation sim) => PoliticsCommands.Nation(sim, Nation) ??
        Strategy.Problem(sim, sim.State.Nation(Nation), Action);
    public void Apply(Simulation sim) => Strategy.Apply(sim, sim.State.Nation(Nation), Action);
}
