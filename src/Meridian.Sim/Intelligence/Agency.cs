using Meridian.Sim.Commands;
using Meridian.Sim.Politics;

namespace Meridian.Sim.Intelligence;

public sealed class Agency
{
    public int Focus { get; set; }
    public SortedDictionary<int, int> Networks { get; set; } = new();
    public SortedDictionary<int, int> Claims { get; set; } = new();
    public bool Defense { get; set; }
    public int GapUntil { get; set; }
    public string Report { get; set; } = "";
    public Movement? Group { get; set; }
    public int Operations { get; set; }
    public int Incidents { get; set; }
    public int AidPackages { get; set; }
    /// <summary>Target of the last covert operation (0 = none yet); the map flashes it.</summary>
    public int LastTarget { get; set; }
}

public sealed class Movement
{
    public int Province { get; set; }
    public string Kind { get; set; } = "";
    public int Units { get; set; }
    public int Funding { get; set; }
}

public enum Mission
{
    Network, StandDown, Counterintelligence, Fight, Negotiate, HirePmc,
    Fund, Arms, Volunteers, StealTech, Industry, NuclearCommand, Election,
    Separatists, Insurgents, Claim, Assassinate, Discredit, CorporateSecrets, Propaganda, Coup, DelayProgram
}

[CommandType("intelligence.order")]
public sealed class IntelligenceCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public int Target { get; set; }
    public Mission Action { get; set; }
    public string? Validate(Simulation sim)
    {
        var problem = PoliticsCommands.Nation(sim, Nation) ?? PoliticsCommands.Nation(sim, Target);
        if (problem != null) return problem;
        if (Nation == Target || !Enum.IsDefined(Action)) return "Invalid intelligence order.";
        return new Desk(sim, Nation, Target).Problem(Action);
    }
    public void Apply(Simulation sim) => new Desk(sim, Nation, Target).Execute(Action);
}
