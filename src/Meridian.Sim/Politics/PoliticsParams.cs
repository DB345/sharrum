using System.Runtime.CompilerServices;
using Meridian.Sim.Content;

namespace Meridian.Sim.Politics;

/// <summary>Every politics tunable (defines.json: politics, ai_politics, separatism, migration), read once per content set. Generated names: Ai*, Sep*, Mig* prefixes.</summary>
public sealed class PoliticsParams
{
    private static readonly Meridian.Sim.Core.WeakCache<ContentDatabase, PoliticsParams> Cache = new();

    public static PoliticsParams For(ContentDatabase content)
    {
        return Cache.Get(content, c => new PoliticsParams(c.Defines));
    }

    public double ApprovalBase { get; }
    public double ApprovalGrowthWeight { get; }
    public double ApprovalStabilityWeight { get; }
    public double ApprovalUnemploymentWeight { get; }
    public double[] ApprovalMedia { get; }
    public double ApprovalTaxWeight { get; }
    public double ApprovalNeglectWeight { get; }
    public double ApprovalNeglectMax { get; }
    public double ApprovalAdjust { get; }
    public double[] LegitimacyMedia { get; }
    public double LegitimacyAdjust { get; }
    public double LegitimacyApprovalWeight { get; }
    public double LegitimacyStabilityWeight { get; }
    public double StabilityLegitimacyWeight { get; }
    public double StabilityApprovalWeight { get; }
    public double[] FactionCount { get; }
    public double FactionAdjust { get; }
    public double FactionUnhappyStability { get; }
    public double FactionProtestSatisfaction { get; }
    public double FactionProtestInfluence { get; }
    public double FactionInfluenceAdjust { get; }
    public double ImmigrantNationalistWeight { get; }
    public double[] DemandGapMonths { get; }
    public double DemandMet { get; }
    public double DemandFailed { get; }
    public int DemandEffectMonths { get; }
    public double AgendaRewardLegitimacy { get; }
    public double AgendaRewardApproval { get; }
    public double AgendaRewardStability { get; }
    public double AgendaFailLegitimacy { get; }
    public double AgendaFailApproval { get; }
    public int AgendaYears { get; }
    public double ElectionIncumbentExponent { get; }
    public double ElectionNoiseSd { get; }
    public double ElectionCoalitionShare { get; }
    public int ElectionAlertDays { get; }
    public double[] LeaderAge { get; }
    public double LeaderDeathA { get; }
    public double LeaderDeathB { get; }
    public double AutocratSuccessionStability { get; }
    public double UpheavalPoor { get; }
    public double UpheavalRich { get; }
    public double CoupEliteWeight { get; }
    public double CoupEliteFloor { get; }
    public double BackslideYearly { get; }
    public double BackslideWeaknessWeight { get; }
    public double BackslideLegitimacy { get; }
    public string[] BackslideLeaderTraits { get; }
    public double BackslideLeaderFactor { get; }
    public int BackslideMinMonths { get; }
    public double CoupStabilityWeight { get; }
    public double CoupLegitimacyWeight { get; }
    public double CoupWarExhaustion { get; }
    public int CoupCooldownMonths { get; }
    /// <summary>Months after any change of government before a revolution or collapse can start to build.</summary>
    public int RegimeGraceMonths { get; }
    public double CoupStabilityHit { get; }
    public double CoupLegitimacy { get; }
    public double RevolutionApproval { get; }
    public double RevolutionStability { get; }
    public double RevolutionLegitimacy { get; }
    public int RevolutionMonths { get; }
    public double RevolutionMonthlyRisk { get; }
    public double RevolutionStabilityHit { get; }
    public double ReformStabilityCost { get; }
    public double ReformLegitimacy { get; }
    public double ReformMinStability { get; }
    public int ReformMinMonths { get; }
    public double[] TransitionalSettleYears { get; }
    public double CollapseStability { get; }
    public int CollapseMonths { get; }
    public int PlanYears { get; }
    public double PlanSuccessLegitimacy { get; }
    public double PlanSuccessStability { get; }
    public double PlanFailureLegitimacy { get; }
    public double PlanFailureStability { get; }
    public double PlanDriftBonus { get; }
    public double CouncilSatisfaction { get; }
    public int EventLog { get; }
    public int EventAlertDays { get; }
    public int AiIntervalMonths { get; }
    public double AiAcceptInfluence { get; }
    public double AiAcceptCostCap { get; }
    public double AiMediaFreeModernization { get; }
    public double AiReformDemocracyModernization { get; }
    public double AiReformDemocracyChance { get; }
    public double AiImmigrationNationalist { get; }
    public int AiPlanCount { get; }
    public int AiReformCooldownYears { get; }
    public double SepIdentityCapitalKm { get; }
    public double SepIdentityFar { get; }
    public double SepIdentityOtherRegion { get; }
    public double SepIdentityNoise { get; }
    public double SepIdentityMin { get; }
    public double SepGrowth { get; }
    public double SepDecay { get; }
    public double SepStabilityWeight { get; }
    public double SepLegitimacyWeight { get; }
    public double SepDevelopmentWeight { get; }
    public double SepCoreBonus { get; }
    public double SepTransitionalExtra { get; }
    public double SepUnrestThreshold { get; }
    public double SepRebellionThreshold { get; }
    public int SepRebellionMonths { get; }
    public int SepRebellionMinProvinces { get; }
    public double SepRebellionMaxShare { get; }
    public double SepRebellionMonthlyChance { get; }
    public double SepIndependenceStability { get; }
    public int SepIndependenceCooldownYears { get; }
    public double SepNewNationSeparatism { get; }
    public double MigRate { get; }
    public double MigPushPoverty { get; }
    public double MigPushInstability { get; }
    public double MigPullIncomeExponent { get; }
    public double MigPullStability { get; }
    public double MigDistanceKm { get; }
    public double[] MigPolicyMultiplier { get; }
    public double MigMaxSharePerYear { get; }
    public double MigMinIncomeGap { get; }
    public int MigDestinations { get; }

    private PoliticsParams(Defines d)
    {
        ApprovalBase = d.GetDouble("politics.approval_base");
        ApprovalGrowthWeight = d.GetDouble("politics.approval_growth_weight");
        ApprovalStabilityWeight = d.GetDouble("politics.approval_stability_weight");
        ApprovalUnemploymentWeight = d.GetDouble("politics.approval_unemployment_weight");
        ApprovalMedia = d.GetDoubleList("politics.approval_media").ToArray();
        ApprovalTaxWeight = d.GetDouble("politics.approval_tax_weight");
        ApprovalNeglectWeight = d.GetDouble("politics.approval_neglect_weight");
        ApprovalNeglectMax = d.GetDouble("politics.approval_neglect_max");
        ApprovalAdjust = d.GetDouble("politics.approval_adjust");
        LegitimacyMedia = d.GetDoubleList("politics.legitimacy_media").ToArray();
        LegitimacyAdjust = d.GetDouble("politics.legitimacy_adjust");
        LegitimacyApprovalWeight = d.GetDouble("politics.legitimacy_approval_weight");
        LegitimacyStabilityWeight = d.GetDouble("politics.legitimacy_stability_weight");
        StabilityLegitimacyWeight = d.GetDouble("politics.stability_legitimacy_weight");
        StabilityApprovalWeight = d.GetDouble("politics.stability_approval_weight");
        FactionCount = d.GetDoubleList("politics.faction_count").ToArray();
        FactionAdjust = d.GetDouble("politics.faction_adjust");
        FactionUnhappyStability = d.GetDouble("politics.faction_unhappy_stability");
        FactionProtestSatisfaction = d.GetDouble("politics.faction_protest_satisfaction");
        FactionProtestInfluence = d.GetDouble("politics.faction_protest_influence");
        FactionInfluenceAdjust = d.GetDouble("politics.faction_influence_adjust");
        ImmigrantNationalistWeight = d.GetDouble("politics.immigrant_nationalist_weight");
        DemandGapMonths = d.GetDoubleList("politics.demand_gap_months").ToArray();
        DemandMet = d.GetDouble("politics.demand_met");
        DemandFailed = d.GetDouble("politics.demand_failed");
        DemandEffectMonths = d.GetInt("politics.demand_effect_months");
        AgendaRewardLegitimacy = d.GetDouble("politics.agenda_reward_legitimacy");
        AgendaRewardApproval = d.GetDouble("politics.agenda_reward_approval");
        AgendaRewardStability = d.GetDouble("politics.agenda_reward_stability");
        AgendaFailLegitimacy = d.GetDouble("politics.agenda_fail_legitimacy");
        AgendaFailApproval = d.GetDouble("politics.agenda_fail_approval");
        AgendaYears = d.GetInt("politics.agenda_years");
        ElectionIncumbentExponent = d.GetDouble("politics.election_incumbent_exponent");
        ElectionNoiseSd = d.GetDouble("politics.election_noise_sd");
        ElectionCoalitionShare = d.GetDouble("politics.election_coalition_share");
        ElectionAlertDays = d.GetInt("politics.election_alert_days");
        LeaderAge = d.GetDoubleList("politics.leader_age").ToArray();
        LeaderDeathA = d.GetDouble("politics.leader_death_a");
        LeaderDeathB = d.GetDouble("politics.leader_death_b");
        AutocratSuccessionStability = d.GetDouble("politics.autocrat_succession_stability");
        UpheavalPoor = d.GetDouble("politics.upheaval_poor");
        UpheavalRich = d.GetDouble("politics.upheaval_rich");
        CoupEliteWeight = d.GetDouble("politics.coup_elite_weight");
        CoupEliteFloor = d.GetDouble("politics.coup_elite_floor");
        BackslideYearly = d.GetDouble("politics.backslide_yearly");
        BackslideWeaknessWeight = d.GetDouble("politics.backslide_weakness_weight");
        BackslideLegitimacy = d.GetDouble("politics.backslide_legitimacy");
        BackslideLeaderTraits = d.GetStringList("politics.backslide_leader_traits").ToArray();
        BackslideLeaderFactor = d.GetDouble("politics.backslide_leader_factor");
        BackslideMinMonths = d.GetInt("politics.backslide_min_months");
        CoupStabilityWeight = d.GetDouble("politics.coup_stability_weight");
        CoupLegitimacyWeight = d.GetDouble("politics.coup_legitimacy_weight");
        CoupWarExhaustion = d.GetDouble("politics.coup_war_exhaustion");
        CoupCooldownMonths = d.GetInt("politics.coup_cooldown_months");
        RegimeGraceMonths = d.GetInt("politics.regime_grace_months");
        CoupStabilityHit = d.GetDouble("politics.coup_stability_hit");
        CoupLegitimacy = d.GetDouble("politics.coup_legitimacy");
        RevolutionApproval = d.GetDouble("politics.revolution_approval");
        RevolutionStability = d.GetDouble("politics.revolution_stability");
        RevolutionLegitimacy = d.GetDouble("politics.revolution_legitimacy");
        RevolutionMonths = d.GetInt("politics.revolution_months");
        RevolutionMonthlyRisk = d.GetDouble("politics.revolution_monthly_risk");
        RevolutionStabilityHit = d.GetDouble("politics.revolution_stability_hit");
        ReformStabilityCost = d.GetDouble("politics.reform_stability_cost");
        ReformLegitimacy = d.GetDouble("politics.reform_legitimacy");
        ReformMinStability = d.GetDouble("politics.reform_min_stability");
        ReformMinMonths = d.GetInt("politics.reform_min_months");
        TransitionalSettleYears = d.GetDoubleList("politics.transitional_settle_years").ToArray();
        CollapseStability = d.GetDouble("politics.collapse_stability");
        CollapseMonths = d.GetInt("politics.collapse_months");
        PlanYears = d.GetInt("politics.plan_years");
        PlanSuccessLegitimacy = d.GetDouble("politics.plan_success_legitimacy");
        PlanSuccessStability = d.GetDouble("politics.plan_success_stability");
        PlanFailureLegitimacy = d.GetDouble("politics.plan_failure_legitimacy");
        PlanFailureStability = d.GetDouble("politics.plan_failure_stability");
        PlanDriftBonus = d.GetDouble("politics.plan_drift_bonus");
        CouncilSatisfaction = d.GetDouble("politics.council_satisfaction");
        EventLog = d.GetInt("politics.event_log");
        EventAlertDays = d.GetInt("politics.event_alert_days");
        AiIntervalMonths = d.GetInt("ai_politics.interval_months");
        AiAcceptInfluence = d.GetDouble("ai_politics.accept_influence");
        AiAcceptCostCap = d.GetDouble("ai_politics.accept_cost_cap");
        AiMediaFreeModernization = d.GetDouble("ai_politics.media_free_modernization");
        AiReformDemocracyModernization = d.GetDouble("ai_politics.reform_democracy_modernization");
        AiReformDemocracyChance = d.GetDouble("ai_politics.reform_democracy_chance");
        AiImmigrationNationalist = d.GetDouble("ai_politics.immigration_nationalist");
        AiPlanCount = d.GetInt("ai_politics.plan_count");
        AiReformCooldownYears = d.GetInt("ai_politics.reform_cooldown_years");
        SepIdentityCapitalKm = d.GetDouble("separatism.identity_capital_km");
        SepIdentityFar = d.GetDouble("separatism.identity_far");
        SepIdentityOtherRegion = d.GetDouble("separatism.identity_other_region");
        SepIdentityNoise = d.GetDouble("separatism.identity_noise");
        SepIdentityMin = d.GetDouble("separatism.identity_min");
        SepGrowth = d.GetDouble("separatism.growth");
        SepDecay = d.GetDouble("separatism.decay");
        SepStabilityWeight = d.GetDouble("separatism.stability_weight");
        SepLegitimacyWeight = d.GetDouble("separatism.legitimacy_weight");
        SepDevelopmentWeight = d.GetDouble("separatism.development_weight");
        SepCoreBonus = d.GetDouble("separatism.core_bonus");
        SepTransitionalExtra = d.GetDouble("separatism.transitional_extra");
        SepUnrestThreshold = d.GetDouble("separatism.unrest_threshold");
        SepRebellionThreshold = d.GetDouble("separatism.rebellion_threshold");
        SepRebellionMonths = d.GetInt("separatism.rebellion_months");
        SepRebellionMinProvinces = d.GetInt("separatism.rebellion_min_provinces");
        SepRebellionMaxShare = d.GetDouble("separatism.rebellion_max_share");
        SepRebellionMonthlyChance = d.GetDouble("separatism.rebellion_monthly_chance");
        SepIndependenceStability = d.GetDouble("separatism.independence_stability");
        SepIndependenceCooldownYears = d.GetInt("separatism.independence_cooldown_years");
        SepNewNationSeparatism = d.GetDouble("separatism.new_nation_separatism");
        MigRate = d.GetDouble("migration.rate");
        MigPushPoverty = d.GetDouble("migration.push_poverty");
        MigPushInstability = d.GetDouble("migration.push_instability");
        MigPullIncomeExponent = d.GetDouble("migration.pull_income_exponent");
        MigPullStability = d.GetDouble("migration.pull_stability");
        MigDistanceKm = d.GetDouble("migration.distance_km");
        MigPolicyMultiplier = d.GetDoubleList("migration.policy_multiplier").ToArray();
        MigMaxSharePerYear = d.GetDouble("migration.max_share_per_year");
        MigMinIncomeGap = d.GetDouble("migration.min_income_gap");
        MigDestinations = d.GetInt("migration.destinations");
    }
}
