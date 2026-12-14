using System.Runtime.CompilerServices;
using Meridian.Sim.Content;

namespace Meridian.Sim.EnvironmentModel;

internal sealed class CrisisParams(Defines d)
{
    private static readonly ConditionalWeakTable<ContentDatabase, CrisisParams> Cache = new();
    public static CrisisParams For(Simulation sim) => Cache.GetValue(sim.Content, c => new(c.Defines));

    public double PandemicChance { get; } = d.GetDouble("crises.pandemic_chance");
    public int PandemicMonths { get; } = d.GetInt("crises.pandemic_months");
    public double TradeChance { get; } = d.GetDouble("crises.trade_chance");
    public double TravelChance { get; } = d.GetDouble("crises.travel_chance");
    public double HealthProtection { get; } = d.GetDouble("crises.health_protection");
    public double BiotechProtection { get; } = d.GetDouble("crises.biotech_protection");
    public double VaccineProtection { get; } = d.GetDouble("crises.vaccine_protection");
    public double PandemicLoss { get; } = d.GetDouble("crises.pandemic_loss");
    public double PharmaGain { get; } = d.GetDouble("crises.pharma_gain");
    public double CrashChance { get; } = d.GetDouble("crises.crash_chance");
    public double DebtRisk { get; } = d.GetDouble("crises.debt_risk");
    public double GlobalShare { get; } = d.GetDouble("crises.global_share");
    public int CrashMonths { get; } = d.GetInt("crises.crash_months");
    public double CrashLoss { get; } = d.GetDouble("crises.crash_loss");
    public double WaterChance { get; } = d.GetDouble("crises.water_chance");
    public double WaterWarming { get; } = d.GetDouble("crises.water_warming");
    public int WaterMonths { get; } = d.GetInt("crises.water_months");
    public double WaterLoss { get; } = d.GetDouble("crises.water_loss");
    public int WaterTension { get; } = d.GetInt("crises.water_tension");
    public double WaterAdaptation { get; } = d.GetDouble("crises.water_adaptation");
    public double CollapseThreshold { get; } = d.GetDouble("crises.collapse_threshold");
    public double FlightShare { get; } = d.GetDouble("crises.flight_share");
    public double ClimateFlight { get; } = d.GetDouble("crises.climate_flight");
    public int RefugeeMonths { get; } = d.GetInt("crises.refugee_months");
    public double HostingLimit { get; } = d.GetDouble("crises.hosting_limit");
    public double Unrest { get; } = d.GetDouble("crises.unrest");
    public double ReliefCost { get; } = d.GetDouble("crises.relief_cost");
    public double ReliefReduction { get; } = d.GetDouble("crises.relief_reduction");
    public double AiDebtLimit { get; } = d.GetDouble("crises.ai_debt_limit");
    public int SpreadMonths { get; } = d.GetInt("crises.spread_months");
}
