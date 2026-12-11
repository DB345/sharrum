using System.Runtime.CompilerServices;
using Meridian.Sim.Content;
using Meridian.Sim.Economy;

namespace Meridian.Sim.Trade;

/// <summary>Every trade tunable (defines.json: trade, ai_trade), read once per content set.</summary>
public sealed class TradeParams
{
    private static readonly ConditionalWeakTable<ContentDatabase, TradeParams> Cache = new();

    public static TradeParams For(ContentDatabase content)
    {
        lock (Cache) return Cache.GetValue(content, c => new TradeParams(c.Defines));
    }

    public double PriceFloor, PriceCeiling, PriceAdjust;
    public double ExpandThreshold, ExpandRate, OpenRate, RetireRate, RetireMax, CapacityFactorMin, CapacityFactorMax, DiscoveryRate;
    public double AdaptThreshold, AdaptRate, AdaptRecoverBelow, AdaptRecoverRate;
    public double OpenMarketPremium, AgreementPremium, TransportPer1000Km, GravityKm;
    public double LandCostFactor, StraitCostFactor, PortCostKm, SeaEntryFactor;
    public int AllocationRounds, PartnersKept;
    public Span MaxAgreements;
    public double RoyaltyRate, ShortagePenaltyMax, ShortageAlert;
    public double ExpandStep, ExpandMinShare, ExpandCostYears;
    public double TransitionMidpoint, TransitionWidth, TransitionLagPoor, CalibrationFloor, StartSpareCapacity;

    public int AiInterval, AiRivalsMax;
    public double AiImportShareTrigger, AiShortageTrigger, AiMaxRivalShare, AiMaxPartnerShare;
    public double AcceptBase, AcceptValueWeight, RivalPenalty, FullPenalty, AiDropRatio, AiExpandTrigger, AiExpandTreasuryMonths;
    public double RivalGdpRatio, RivalMaxKm;

    private TradeParams(Defines d)
    {
        double D(string k) => d.GetDouble("trade." + k);
        double A(string k) => d.GetDouble("ai_trade." + k);
        PriceFloor = D("price_floor");
        PriceCeiling = D("price_ceiling");
        PriceAdjust = D("price_adjust");
        ExpandThreshold = D("expand_threshold");
        ExpandRate = D("expand_rate");
        OpenRate = D("open_rate");
        RetireRate = D("retire_rate");
        RetireMax = D("retire_max");
        CapacityFactorMin = D("capacity_factor_min");
        CapacityFactorMax = D("capacity_factor_max");
        DiscoveryRate = D("discovery_rate");
        AdaptThreshold = D("adapt_threshold");
        AdaptRate = D("adapt_rate");
        AdaptRecoverBelow = D("adapt_recover_below");
        AdaptRecoverRate = D("adapt_recover_rate");
        OpenMarketPremium = D("open_market_premium");
        AgreementPremium = D("agreement_premium");
        TransportPer1000Km = D("transport_cost_per_1000km");
        GravityKm = D("gravity_km");
        LandCostFactor = D("land_cost_factor");
        StraitCostFactor = D("strait_cost_factor");
        PortCostKm = D("port_cost_km");
        SeaEntryFactor = D("sea_entry_factor");
        AllocationRounds = d.GetInt("trade.allocation_rounds");
        PartnersKept = d.GetInt("trade.partners_kept");
        var ma = d.GetDoubleList("trade.max_agreements");
        MaxAgreements = new Span(ma[0], ma[1]);
        RoyaltyRate = D("royalty_rate");
        ShortagePenaltyMax = D("shortage_penalty_max");
        ShortageAlert = D("shortage_alert");
        ExpandStep = D("expand_step");
        ExpandMinShare = D("expand_min_share");
        ExpandCostYears = D("expand_cost_years");
        TransitionMidpoint = D("transition_midpoint");
        TransitionWidth = D("transition_width");
        TransitionLagPoor = D("transition_lag_poor");
        CalibrationFloor = D("calibration_floor");
        StartSpareCapacity = D("start_spare_capacity");

        AiInterval = Math.Max(1, d.GetInt("ai_trade.interval_months"));
        AiImportShareTrigger = A("import_share_trigger");
        AiShortageTrigger = A("shortage_trigger");
        AiMaxRivalShare = A("max_rival_share");
        AiMaxPartnerShare = A("max_partner_share");
        AcceptBase = A("accept_base");
        AcceptValueWeight = A("accept_value_weight");
        RivalPenalty = A("rival_penalty");
        FullPenalty = A("full_penalty");
        AiDropRatio = A("drop_ratio");
        AiExpandTrigger = A("expand_trigger");
        AiExpandTreasuryMonths = A("expand_treasury_months");
        AiRivalsMax = d.GetInt("ai_trade.rivals_max");
        RivalGdpRatio = A("rival_gdp_ratio");
        RivalMaxKm = A("rival_max_km");
    }
}
