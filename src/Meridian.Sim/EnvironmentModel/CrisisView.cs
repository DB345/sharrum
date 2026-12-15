using System.Collections.Immutable;

namespace Meridian.Sim.EnvironmentModel;

public sealed record EmergencyRow(string Name, int Months);
public sealed record CrisisView(bool Relief, double MonthlyCost, double Reduction, double OutputLoss, double CropLoss,
    double Arrivals, double Departures, string? Destination, FlightCause? Cause, string? Dispute, ImmutableArray<EmergencyRow> Active)
{
    public static string Title(Emergency kind) => kind switch
    {
        Emergency.Pandemic => "Pandemic",
        Emergency.FinancialCrash => "Financial crash",
        Emergency.WaterShortage => "Water shortage",
        _ => "Refugee arrivals"
    };

    public static CrisisView? Build(Simulation sim, int player)
    {
        if (player == 0) return null;
        var s = sim.State;
        var n = s.Nation(player);
        var c = n.Crises;
        var p = CrisisParams.For(sim);
        var rows = c.Months.Select(x => new EmergencyRow(Title(x.Key), x.Value)).ToImmutableArray();
        return new(c.Relief, n.Economy.Gdp * p.ReliefCost / 12, p.ReliefReduction,
            n.Economy.CrisisLoss, n.Economy.CropLoss, c.Arrivals, c.Departures,
            c.Destination > 0 ? s.Nation(c.Destination).Name : null, c.Cause,
            c.WaterDispute > 0 ? s.Nation(c.WaterDispute).Name : null, rows);
    }
}
