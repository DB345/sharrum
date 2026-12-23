using System.Runtime.CompilerServices;
using Meridian.Sim.Content;

namespace Meridian.Sim.Energy;

/// <summary>Every electricity tunable (defines.json: energy, ai_energy), read once per content set.</summary>
public sealed class EnergyParams
{
    private static readonly Meridian.Sim.Core.WeakCache<ContentDatabase, EnergyParams> Cache = new();

    public static EnergyParams For(ContentDatabase content)
    {
        return Cache.Get(content, c => new EnergyParams(c.Defines));
    }

    public static readonly string[] Sectors = { "agriculture", "resources", "manufacturing", "services", "tech" };

    public double PriceCap, DispatchPriceResponse, TwhPerGwYear, DiscountRate, PeakFactor, TargetMargin, ScarcityPremium, PeakBlackout;
    public double DemandIncomeElasticity, DemandEfficiency, Electrification, PriceElasticity;
    public double[] SectorCostShare, BlackoutSensitivity;
    public double TechCostSharePerPowerDemand, FactorMin, FactorMax;
    public double BlackoutStability, PriceStability, PriceStabilityThreshold, SubsidyStability, SubsidyMax;
    public double PrivateInvestShare, BuildSpread, FirmRunCf, GrowthMin, GrowthMax;
    public int PlanningYears, BannedRetireYears, LinkBuildYears, PowerAlertDays;
    public double VreBaseCap, VrePenalty, VreCurtailment, HydroPotentialMultiple, HydroGwPerKm2;
    public double MixCoalDeposits, MixGasDeposits, MixOilDeposits, MixCoal, MixGas, MixOil, MixHydroTerrain, MixHydro, MixNuclearRich, MixNuclearMinModernization;
    public double LinkCostLand, LinkCostSea, LinkUtilization, ExportMargin, StartLinkShare, StartLinkMinModernization, SeaLinkTransmission;

    public int AiInterval, AiLinksMax;
    public double AiSubsidyPoor, AiSubsidyOilState, AiSubsidyRich, AiSubsidySpread, AiOilStateShare;
    public double AiPublicBuildMinMargin, AiPublicBuildTreasuryMonths, AiGreenSpread, AiGreenPerTransition, AiOilRetirement, AiLinkMinPriceGap, AiLinkSizeShare, AiLinkTreasuryShare;

    private EnergyParams(Defines d)
    {
        double D(string k) => d.GetDouble("energy." + k);
        double A(string k) => d.GetDouble("ai_energy." + k);
        double[] BySector(string k) => Sectors.Select(s => D(k + "." + s)).ToArray();
        TwhPerGwYear = D("twh_per_gw_year");
        PriceCap = D("price_cap");
        DispatchPriceResponse = D("dispatch_price_response");
        DiscountRate = D("discount_rate");
        PeakFactor = D("peak_factor");
        TargetMargin = D("target_margin");
        ScarcityPremium = D("scarcity_premium");
        PeakBlackout = D("peak_blackout");
        DemandIncomeElasticity = D("demand_income_elasticity");
        DemandEfficiency = D("demand_efficiency");
        Electrification = D("electrification");
        PriceElasticity = D("price_elasticity");
        SectorCostShare = BySector("sector_cost_share");
        BlackoutSensitivity = BySector("blackout_sensitivity");
        TechCostSharePerPowerDemand = D("tech_cost_share_per_power_demand");
        var fr = d.GetDoubleList("energy.factor_range");
        FactorMin = fr[0];
        FactorMax = fr[1];
        BlackoutStability = D("blackout_stability");
        PriceStability = D("price_stability");
        PriceStabilityThreshold = D("price_stability_threshold");
        SubsidyStability = D("subsidy_stability");
        SubsidyMax = D("subsidy_max");
        PrivateInvestShare = D("private_invest_share");
        BuildSpread = D("build_spread");
        FirmRunCf = D("firm_run_cf");
        PlanningYears = d.GetInt("energy.planning_years");
        var gr = d.GetDoubleList("energy.growth_range");
        GrowthMin = gr[0];
        GrowthMax = gr[1];
        VreBaseCap = D("vre_base_cap");
        VrePenalty = D("vre_penalty");
        VreCurtailment = D("vre_curtailment");
        BannedRetireYears = d.GetInt("energy.banned_retire_years");
        HydroPotentialMultiple = D("hydro_potential_multiple");
        HydroGwPerKm2 = D("hydro_gw_per_km2");
        MixCoalDeposits = D("mix_weights.coal_deposits");
        MixGasDeposits = D("mix_weights.gas_deposits");
        MixOilDeposits = D("mix_weights.oil_deposits");
        MixCoal = D("mix_weights.coal");
        MixGas = D("mix_weights.gas");
        MixOil = D("mix_weights.oil");
        MixHydroTerrain = D("mix_weights.hydro_terrain");
        MixHydro = D("mix_weights.hydro");
        MixNuclearRich = D("mix_weights.nuclear_rich");
        MixNuclearMinModernization = D("mix_weights.nuclear_min_modernization");
        LinkCostLand = D("link_cost_land");
        LinkCostSea = D("link_cost_sea");
        LinkBuildYears = d.GetInt("energy.link_build_years");
        LinkUtilization = D("link_utilization");
        ExportMargin = D("export_margin");
        StartLinkShare = D("start_link_share");
        StartLinkMinModernization = D("start_link_min_modernization");
        SeaLinkTransmission = D("sea_link_transmission");
        PowerAlertDays = d.GetInt("energy.power_alert_days");

        AiInterval = d.GetInt("ai_energy.interval_months");
        AiSubsidyPoor = A("subsidy_poor");
        AiSubsidyOilState = A("subsidy_oil_state");
        AiSubsidyRich = A("subsidy_rich");
        AiSubsidySpread = A("subsidy_spread");
        AiOilStateShare = A("oil_state_share");
        AiPublicBuildMinMargin = A("public_build_min_margin");
        AiPublicBuildTreasuryMonths = A("public_build_treasury_months");
        AiGreenSpread = A("green_spread");
        AiOilRetirement = A("oil_retirement");
        AiGreenPerTransition = A("green_per_transition");
        AiLinkMinPriceGap = A("link_min_price_gap");
        AiLinkSizeShare = A("link_size_share");
        AiLinkTreasuryShare = A("link_treasury_share");
        AiLinksMax = d.GetInt("ai_energy.links_max");
    }
}
