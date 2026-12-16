using Meridian.Sim.Commands;

namespace Meridian.Sim.Trade;

/// <summary>Host zero returns the sector to domestic production.</summary>
[CommandType("trade.relocate")]
public sealed class RelocateCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public IndustrySector Sector { get; set; }
    public int Host { get; set; }

    public string? Validate(Simulation sim)
    {
        if (TradeChecks.Nation(sim, Nation) is string error) return error;
        if (!Enum.IsDefined(Sector)) return "Unknown sector.";
        var n = sim.State.Nation(Nation);
        bool abroad = n.Economy.Workforce.Abroad.Any(f => f.Sector == Sector);
        if (Host == 0) return abroad ? null : "Already domestic.";
        if (abroad) return "Reshore this sector first.";
        return WorkforceSystem.Offers(sim, n).Any(o => o.Host.Id == Host) ? null : "No profitable route to an eligible host.";
    }

    public void Apply(Simulation sim)
    {
        var n = sim.State.Nation(Nation);
        if (Host == 0) WorkforceSystem.Return(sim, n, n.Economy.Workforce.Abroad.Single(f => f.Sector == Sector));
        else WorkforceSystem.Open(sim, n, new Factory(Sector, Host, WorkforceSystem.Offers(sim, n).First(o => o.Host.Id == Host).Value));
    }
}

[CommandType("trade.employment")]
public sealed class EmploymentCommand : IPlayerCommand
{
    public int Nation { get; set; }
    public EmploymentPolicy Policy { get; set; }

    public string? Validate(Simulation sim) => TradeChecks.Nation(sim, Nation) ??
        (!Enum.IsDefined(Policy) ? "Unknown employment policy." : null);

    public void Apply(Simulation sim)
    {
        sim.State.Nation(Nation).Economy.Workforce.Policy = Policy;
        sim.State.EconomyRevision++;
    }
}
