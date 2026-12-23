using System.Runtime.CompilerServices;
using Meridian.Sim.Content;
using Meridian.Sim.Map;

namespace Meridian.Sim.Economy;

/// <summary>A [poorest, richest] pair from defines, interpolated by modernization (0..1).</summary>
public readonly record struct Span(double Poor, double Rich)
{
    public double At(double m) => Poor + (Rich - Poor) * m;
}

/// <summary>Every economy tunable, read once per content set from defines.json (population, development, gdp, tiers, budget, finance, stability, ai_economy).</summary>
public sealed class EconomyParams
{
    private static readonly Meridian.Sim.Core.WeakCache<ContentDatabase, EconomyParams> Cache = new();

    public static EconomyParams For(ContentDatabase content)
    {
        return Cache.Get(content, c => new EconomyParams(c.Defines));
    }

    // population
    public double ModernizationLow, ModernizationHigh;
    public Span BirthRate, MortalityYoung, MortalityWorking, MortalityOld, InitialYoung, InitialOld;
    public double BirthCurve, YearsYoung, YearsWorking;
    // development
    public Span InitialBase, InitialIndustryFactor, Drift;
    public double DensitySpread, SpreadMin, SpreadMax, UrbanBonus, DriftCatchup, DriftStability, DriftSlowLevel, DriftSlowExponent;
    public double PaybackYears, LevelEscalation, MinCost;
    public int MaxPurchasesPerMonth;
    public double[] TerrainCost;
    // gdp
    public double OccupiedOutput;
    public double BlockadedOutput;
    public double ContestedOutput;
    public double UnrecognizedOutput;
    public double InsurgentOutput;
    public double Agriculture, Manufacturing, Services, Tech, TechThreshold, TechExponent, InfraWeight;
    public double[] AgriTerrain;
    public double ShockSd, ShockReversion, ShockMin, ShockMax;
    // tiers
    public double MachineCapacity;
    public string[] TierNames;
    public double[] TierMinDevelopment, TierMinGdpPerCapita;
    // budget
    public Span TaxInitial, Efficiency, DevelopmentInitial, ResearchInitial, SocialBase;
    public double TaxMin, TaxMax, SliderMax, SocialSliderMax, EfficiencyStability, Administration, MilitaryInitial, PensionRatio, InitialDebtRatio, InitialTreasuryMonths, TreasuryBufferMonths;
    // finance
    public string[] RatingNames;
    public double[] RatingDebtThresholds, RatingRates;
    public Span PoorNotches;
    public double UnstableNotches, UnstableBelow, Rollover, DefaultInterestShare, DefaultDebtRatio, DefaultHaircut, DefaultNotches;
    public int DefaultExclusionMonths, DefaultNotchMonths;
    // stability
    public double StabMin, StabMax, StabInitial, StabBase, StabAdjust, SocialWeight, SocialMin, SocialMax, NeglectGrace, NeglectStability, NeglectGrowth, NeglectGrowthMax, TaxWeight, TaxPenaltyMin,
        GrowthWeight, GrowthExpectations, GrowthMin, GrowthMax, DefaultPenalty, TransitionalPenalty, ArrearsPenalty;
    public Span TaxNormal;
    public double TaxPensionTolerance, TaxPensionFrom;
    // ai
    public double AiDeficitTarget, AiTaxStep, AiDevStep, AiDevMin, AiDevMax, AiThriftSpread, AiSocialSpread, AiMilitaryMin, AiSocialCrisis, AiSocialAusterity, AiCrisisPromises;
    public Span AiDebtTarget, AiMilitary;

    private EconomyParams(Defines d)
    {
        Span S(string key)
        {
            var l = d.GetDoubleList(key);
            if (l.Count != 2) throw new InvalidDataException($"Define '{key}' must be [poorest, richest].");
            return new Span(l[0], l[1]);
        }
        double[] ByTerrain(string key) => Enum.GetValues<Terrain>().Select(t => d.GetDouble($"{key}.{t.ToString().ToLowerInvariant()}")).ToArray();

        var mg = d.GetDoubleList("population.modernization_gdppc");
        ModernizationLow = Math.Log10(mg[0]);
        ModernizationHigh = Math.Log10(mg[1]);
        BirthRate = S("population.birth_rate");
        BirthCurve = d.GetDouble("population.birth_curve");
        MortalityYoung = S("population.mortality_young");
        MortalityWorking = S("population.mortality_working");
        MortalityOld = S("population.mortality_old");
        YearsYoung = d.GetDouble("population.years_young");
        YearsWorking = d.GetDouble("population.years_working");
        InitialYoung = S("population.initial_young_share");
        InitialOld = S("population.initial_old_share");

        InitialBase = S("development.initial_base");
        InitialIndustryFactor = S("development.initial_industry_factor");
        DensitySpread = d.GetDouble("development.density_spread");
        SpreadMin = d.GetDouble("development.spread_min");
        SpreadMax = d.GetDouble("development.spread_max");
        UrbanBonus = d.GetDouble("development.urban_bonus");
        Drift = S("development.drift");
        DriftCatchup = d.GetDouble("development.drift_catchup");
        DriftStability = d.GetDouble("development.drift_stability");
        DriftSlowLevel = d.GetDouble("development.drift_slow_level");
        DriftSlowExponent = d.GetDouble("development.drift_slow_exponent");
        PaybackYears = d.GetDouble("development.payback_years");
        LevelEscalation = d.GetDouble("development.level_escalation");
        MinCost = d.GetDouble("development.min_cost");
        MaxPurchasesPerMonth = d.GetInt("development.max_purchases_per_month");
        TerrainCost = ByTerrain("development.terrain_cost");

        Agriculture = d.GetDouble("gdp.agriculture");
        OccupiedOutput = d.GetDouble("gdp.occupied_output");
        BlockadedOutput = d.GetDouble("gdp.blockaded_output");
        ContestedOutput = d.GetDouble("gdp.contested_output");
        UnrecognizedOutput = d.GetDouble("gdp.unrecognized_output");
        InsurgentOutput = d.GetDouble("gdp.insurgent_output");
        Manufacturing = d.GetDouble("gdp.manufacturing");
        Services = d.GetDouble("gdp.services");
        Tech = d.GetDouble("gdp.tech");
        TechThreshold = d.GetDouble("gdp.tech_threshold");
        TechExponent = d.GetDouble("gdp.tech_exponent");
        InfraWeight = d.GetDouble("gdp.infra_weight");
        AgriTerrain = ByTerrain("gdp.agri_terrain");
        ShockSd = d.GetDouble("gdp.shock_sd");
        ShockReversion = d.GetDouble("gdp.shock_reversion");
        ShockMin = d.GetDouble("gdp.shock_min");
        ShockMax = d.GetDouble("gdp.shock_max");

        MachineCapacity = d.GetDouble("workforce.machine_capacity");
        TierNames = d.GetStringList("tiers.names").ToArray();
        TierMinDevelopment = d.GetDoubleList("tiers.min_development").ToArray();
        TierMinGdpPerCapita = d.GetDoubleList("tiers.min_gdp_per_capita").ToArray();

        TaxInitial = S("budget.tax_initial");
        TaxMin = d.GetDouble("budget.tax_min");
        TaxMax = d.GetDouble("budget.tax_max");
        SliderMax = d.GetDouble("budget.slider_max");
        SocialSliderMax = d.GetDouble("budget.social_slider_max");
        Efficiency = S("budget.efficiency");
        EfficiencyStability = d.GetDouble("budget.efficiency_stability");
        Administration = d.GetDouble("budget.administration");
        MilitaryInitial = d.GetDouble("budget.military_initial");
        DevelopmentInitial = S("budget.development_initial");
        ResearchInitial = S("budget.research_initial");
        SocialBase = S("budget.social_base");
        PensionRatio = d.GetDouble("budget.pension_ratio");
        InitialDebtRatio = d.GetDouble("budget.initial_debt_ratio");
        InitialTreasuryMonths = d.GetDouble("budget.initial_treasury_months");
        TreasuryBufferMonths = d.GetDouble("budget.treasury_buffer_months");

        RatingNames = d.GetStringList("finance.rating_names").ToArray();
        RatingDebtThresholds = d.GetDoubleList("finance.rating_debt_thresholds").ToArray();
        RatingRates = d.GetDoubleList("finance.rating_rates").ToArray();
        if (RatingRates.Length != RatingNames.Length || RatingDebtThresholds.Length != RatingNames.Length - 1)
            throw new InvalidDataException("finance: rating_rates must match rating_names, and rating_debt_thresholds must have one fewer entry.");
        PoorNotches = S("finance.poor_notches");
        UnstableNotches = d.GetDouble("finance.unstable_notches");
        UnstableBelow = d.GetDouble("finance.unstable_below");
        Rollover = d.GetDouble("finance.rollover");
        DefaultInterestShare = d.GetDouble("finance.default_interest_share");
        DefaultDebtRatio = d.GetDouble("finance.default_debt_ratio");
        DefaultHaircut = d.GetDouble("finance.default_haircut");
        DefaultExclusionMonths = d.GetInt("finance.default_exclusion_months");
        DefaultNotches = d.GetDouble("finance.default_notches");
        DefaultNotchMonths = d.GetInt("finance.default_notch_months");

        StabMin = d.GetDouble("stability.min");
        StabMax = d.GetDouble("stability.max");
        StabInitial = d.GetDouble("stability.initial");
        StabBase = d.GetDouble("stability.base");
        StabAdjust = d.GetDouble("stability.adjust_rate");
        SocialWeight = d.GetDouble("stability.social_weight");
        SocialMin = d.GetDouble("stability.social_min");
        SocialMax = d.GetDouble("stability.social_max");
        NeglectGrace = d.GetDouble("stability.neglect_grace");
        NeglectStability = d.GetDouble("stability.neglect_stability");
        NeglectGrowth = d.GetDouble("stability.neglect_growth");
        NeglectGrowthMax = d.GetDouble("stability.neglect_growth_max");
        TaxNormal = S("stability.tax_normal");
        TaxPensionTolerance = d.GetDouble("stability.tax_pension_tolerance");
        TaxPensionFrom = d.GetDouble("stability.tax_pension_from");
        TaxWeight = d.GetDouble("stability.tax_weight");
        TaxPenaltyMin = d.GetDouble("stability.tax_min");
        GrowthWeight = d.GetDouble("stability.growth_weight");
        GrowthExpectations = d.GetDouble("stability.growth_expectations");
        GrowthMin = d.GetDouble("stability.growth_min");
        GrowthMax = d.GetDouble("stability.growth_max");
        DefaultPenalty = d.GetDouble("stability.default_penalty");
        TransitionalPenalty = d.GetDouble("stability.transitional");
        ArrearsPenalty = d.GetDouble("stability.arrears_penalty");

        AiDeficitTarget = d.GetDouble("ai_economy.deficit_target");
        AiDebtTarget = S("ai_economy.debt_target");
        AiTaxStep = d.GetDouble("ai_economy.tax_step");
        AiDevStep = d.GetDouble("ai_economy.dev_step");
        AiDevMin = d.GetDouble("ai_economy.dev_min");
        AiDevMax = d.GetDouble("ai_economy.dev_max");
        AiThriftSpread = d.GetDouble("ai_economy.thrift_spread");
        AiSocialSpread = d.GetDouble("ai_economy.social_spread");
        AiMilitary = S("ai_economy.military");
        AiMilitaryMin = d.GetDouble("ai_economy.military_min");
        AiSocialCrisis = d.GetDouble("ai_economy.social_crisis");
        AiSocialAusterity = d.GetDouble("ai_economy.social_austerity");
        AiCrisisPromises = d.GetDouble("ai_economy.crisis_promises");
    }
}
