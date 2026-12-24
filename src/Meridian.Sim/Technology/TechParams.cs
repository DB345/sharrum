using System.Runtime.CompilerServices;
using Meridian.Sim.Content;

namespace Meridian.Sim.Technology;

/// <summary>Every technology tunable (defines.json: tech, ai_tech), read once per content set.</summary>
public sealed class TechParams
{
    private static readonly Meridian.Sim.Core.WeakCache<ContentDatabase, TechParams> Cache = new();

    public static TechParams For(ContentDatabase content)
    {
        return Cache.Get(content, c => new TechParams(c.Defines));
    }

    public double RpScale, RpSizeExponent, HcReference, HcExponent, HcFactorMin, HcFactorMax;
    public double BaseCost, CostGrowth, AheadRate, BehindMax, BehindYears, CatchupMax, StartLagYears, EraShare;
    public double LicenseMarkup, LicenseMinPrice;
    public int TechAlertDays, EraAlertDays, ProjectAlertDays;

    public int AiInterval, AiProjectStartMinTier, AiProjectJoinMinTier, AiProjectMax;
    public double ProjectLeadBonus, ProjectLeadInfluence, ProjectPushFactor, AiPushMaxDebt, AiPushRival, AiPushNear;
    public double AiBiasSpread, AiMilitaryBias, AiNeedWeight, AiFocusMin, AiResearchSpread;
    public double AiLicenseMinBehindYears, AiLicenseTreasuryMonths, AiLicenseMaxPriceShare, AiGiftGenerosityMin, AiGiftWealthRatio;
    public double AiProjectTreasuryMonths, AiProjectStartMinGdpShare;

    private TechParams(Defines d)
    {
        double D(string k) => d.GetDouble("tech." + k);
        double A(string k) => d.GetDouble("ai_tech." + k);
        RpScale = D("rp_scale");
        RpSizeExponent = D("rp_size_exponent");
        HcReference = D("hc_reference");
        HcExponent = D("hc_exponent");
        var hc = d.GetDoubleList("tech.hc_factor_range");
        HcFactorMin = hc[0];
        HcFactorMax = hc[1];
        BaseCost = D("base_cost");
        CostGrowth = D("cost_growth");
        AheadRate = D("ahead_rate");
        BehindMax = D("behind_max");
        BehindYears = D("behind_years");
        CatchupMax = D("catchup_max");
        StartLagYears = D("start_lag_years");
        EraShare = D("era_share");
        LicenseMarkup = D("license_markup");
        LicenseMinPrice = D("license_min_price");
        TechAlertDays = d.GetInt("tech.tech_alert_days");
        EraAlertDays = d.GetInt("tech.era_alert_days");
        ProjectAlertDays = d.GetInt("tech.project_alert_days");

        AiInterval = d.GetInt("ai_tech.interval_months");
        AiBiasSpread = A("bias_spread");
        AiMilitaryBias = A("military_bias");
        AiNeedWeight = A("need_weight");
        AiFocusMin = A("focus_min");
        AiResearchSpread = A("research_spread");
        AiLicenseMinBehindYears = A("license_min_behind_years");
        AiLicenseTreasuryMonths = A("license_treasury_months");
        AiLicenseMaxPriceShare = A("license_max_price_share");
        AiGiftGenerosityMin = A("gift_generosity_min");
        AiGiftWealthRatio = A("gift_wealth_ratio");
        AiProjectStartMinTier = d.GetInt("ai_tech.project_start_min_tier");
        AiProjectJoinMinTier = d.GetInt("ai_tech.project_join_min_tier");
        AiProjectTreasuryMonths = A("project_treasury_months");
        AiProjectMax = d.GetInt("ai_tech.project_max");
        ProjectLeadBonus = d.GetDouble("ai_tech.project_lead_bonus"); ProjectLeadInfluence = d.GetDouble("ai_tech.project_lead_influence"); ProjectPushFactor = d.GetDouble("ai_tech.project_push_factor");
        AiPushMaxDebt = d.GetDouble("ai_tech.project_push_max_debt"); AiPushRival = d.GetDouble("ai_tech.project_push_rival"); AiPushNear = d.GetDouble("ai_tech.project_push_near");
        AiProjectStartMinGdpShare = A("project_start_min_gdp_share");
    }
}
