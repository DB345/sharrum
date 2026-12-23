using System.Runtime.CompilerServices;
using Meridian.Sim.Content;

namespace Meridian.Sim.Corporations;

/// <summary>Corporation tunables (defines.json: corporation, ai_corporation; AI keys carry the Ai prefix). Generated from defines.</summary>
public sealed class CorporationParams
{
    private static readonly Meridian.Sim.Core.WeakCache<ContentDatabase, CorporationParams> Cache = new();

    public static CorporationParams For(ContentDatabase content)
    {
        return Cache.Get(content, c => new CorporationParams(c.Defines));
    }

    public double ForeignCap { get; }
    public double LocalWeight { get; }
    public double ShareRate { get; }
    public double EntryShare { get; }
    public double EntryCost { get; }
    public int MaxPresences { get; }
    public int StartPresences { get; }
    public double OverheadYears { get; }
    public double ProfitNoise { get; }
    public double CrisisChanceYears { get; }
    public double CrisisLoss { get; }
    public double CollapseChance { get; }
    public double CollapseLoss { get; }
    public double InfluenceShare { get; }
    public double InfluenceSize { get; }
    public double InfluenceSizeRef { get; }
    public double InfluenceShareRef { get; }
    public double InfluenceRate { get; }
    public double PoliticalInfluence { get; }
    public double RegulatedInfluence { get; }
    public double LobbyMin { get; }
    public double FundingWeight { get; }
    public double FundingCap { get; }
    public double FundingPerInfluence { get; }
    public double MediaApproval { get; }
    public double RelationDecay { get; }
    public double HomeRelation { get; }
    public double ConcessionYears { get; }
    public double ConcessionMargin { get; }
    public int ConcessionPerCheck { get; }
    public double AggressiveBid { get; }
    public double CautiousBid { get; }
    public double CaptorBid { get; }
    public double ManipRelation { get; }
    public double ManipChance { get; }
    public int ManipMonths { get; }
    public double ManipOutput { get; }
    public double ManipMinShare { get; }
    public double PmcStability { get; }
    public double PmcCost { get; }
    public double PmcSuppress { get; }
    public double ContractorMinWealth { get; }
    public double ContractorMinRelation { get; }
    public int ContractorConcessionMonths { get; }
    public double ContractorConcessionLegitimacyLoss { get; }
    public double ContractorFee { get; }
    public int ContractorMaxUnits { get; }
    public double ContractorExperience { get; }
    public double ContractorReinforce { get; }
    public int ContractorGuardMax { get; }
    public double ClientStability { get; }
    public double ClientLegitimacy { get; }
    public double ClientWealth { get; }
    public double ClientChance { get; }
    public double ClientInstallLegitimacy { get; }
    public double ClientStabilityBoost { get; }
    public int ClientGarrison { get; }
    public double ClientTribute { get; }
    public double ClientOpinion { get; }
    public double ClientHomeOpinion { get; }
    public double ClientRelation { get; }
    public int ClientMinYears { get; }
    public double AiHirePower { get; }
    public int AiHireMonths { get; }
    public int AiHireUnits { get; }
    public double InsurgentRelation { get; }
    public double InsurgentSeparatism { get; }
    public int InsurgentYears { get; }
    public double InsurgentCost { get; }
    public double CartelChanceYears { get; }
    public double CartelMargin { get; }
    public double CartelDefect { get; }
    public double CartelOutput { get; }
    public double CartelMinShare { get; }
    public double RelocateRelation { get; }
    public double MergeRatio { get; }
    public double MergeChanceYears { get; }
    public int MaxPerSector { get; }
    public double BankruptFloor { get; }
    public int BankruptMonths { get; }
    public double FoundChanceYears { get; }
    public int MinPerSector { get; }
    public int MaxCorporations { get; }
    public double FoundWealth { get; }
    public int FoundTopNations { get; }
    public double CaptureInfluence { get; }
    public double CaptureStep { get; }
    public double CaptureLegitimacy { get; }
    public double CaptureStability { get; }
    public double ReleaseInfluence { get; }
    public double ReleaseLegitimacy { get; }
    public double CaptureLobby { get; }
    public double CourtCostGdp { get; }
    public int CourtYears { get; }
    public double CourtRelation { get; }
    public double CourtShare { get; }
    public double CourtOutput { get; }
    public double ContractCostGdp { get; }
    public double ContractRelation { get; }
    public int PatronYears { get; }
    public double PatronOpinion { get; }
    public double PatronDecay { get; }
    public double RegulateRelation { get; }
    public double RegulateStability { get; }
    public double RegulateStabilityMax { get; }
    public double RegulateLegitimacy { get; }
    public double RegulateShare { get; }
    public double NationalizeAssetYears { get; }
    public double NationalizeRelation { get; }
    public double NationalizeAllRelation { get; }
    public double NationalizeClimate { get; }
    public int NationalizeClimateYears { get; }
    public int NationalizeBanYears { get; }
    public double NationalizeOpinion { get; }
    public double NationalizeSanction { get; }
    public double ChampionCostGdp { get; }
    public double ChampionShare { get; }
    public int EventLog { get; }
    public int AiIntervalMonths { get; }
    public double AiExpandWealth { get; }
    public double AiRegulateInfluence { get; }
    public double AiRegulateAnyInfluence { get; }
    public double AiRegulateChance { get; }
    public double AiNationalizeChance { get; }
    public double AiNationalizeRelation { get; }
    public double AiCourtChance { get; }
    public double AiChampionChance { get; }
    public double AiChampionDropChance { get; }
    public double AiContractChance { get; }
    public double AiTreasuryMonths { get; }

    private CorporationParams(Defines d)
    {
        ForeignCap = d.GetDouble("corporation.foreign_cap");
        LocalWeight = d.GetDouble("corporation.local_weight");
        ShareRate = d.GetDouble("corporation.share_rate");
        EntryShare = d.GetDouble("corporation.entry_share");
        EntryCost = d.GetDouble("corporation.entry_cost");
        MaxPresences = d.GetInt("corporation.max_presences");
        StartPresences = d.GetInt("corporation.start_presences");
        OverheadYears = d.GetDouble("corporation.overhead_years");
        ProfitNoise = d.GetDouble("corporation.profit_noise");
        CrisisChanceYears = d.GetDouble("corporation.crisis_chance_years");
        CrisisLoss = d.GetDouble("corporation.crisis_loss");
        CollapseChance = d.GetDouble("corporation.collapse_chance");
        CollapseLoss = d.GetDouble("corporation.collapse_loss");
        InfluenceShare = d.GetDouble("corporation.influence_share");
        InfluenceSize = d.GetDouble("corporation.influence_size");
        InfluenceSizeRef = d.GetDouble("corporation.influence_size_ref");
        InfluenceShareRef = d.GetDouble("corporation.influence_share_ref");
        InfluenceRate = d.GetDouble("corporation.influence_rate");
        PoliticalInfluence = d.GetDouble("corporation.political_influence");
        RegulatedInfluence = d.GetDouble("corporation.regulated_influence");
        LobbyMin = d.GetDouble("corporation.lobby_min");
        FundingWeight = d.GetDouble("corporation.funding_weight");
        FundingCap = d.GetDouble("corporation.funding_cap");
        FundingPerInfluence = d.GetDouble("corporation.funding_per_influence");
        MediaApproval = d.GetDouble("corporation.media_approval");
        RelationDecay = d.GetDouble("corporation.relation_decay");
        HomeRelation = d.GetDouble("corporation.home_relation");
        ConcessionYears = d.GetDouble("corporation.concession_years");
        ConcessionMargin = d.GetDouble("corporation.concession_margin");
        ConcessionPerCheck = d.GetInt("corporation.concession_per_check");
        AggressiveBid = d.GetDouble("corporation.aggressive_bid");
        CautiousBid = d.GetDouble("corporation.cautious_bid");
        CaptorBid = d.GetDouble("corporation.captor_bid");
        ManipRelation = d.GetDouble("corporation.manip_relation");
        ManipChance = d.GetDouble("corporation.manip_chance");
        ManipMonths = d.GetInt("corporation.manip_months");
        ManipOutput = d.GetDouble("corporation.manip_output");
        ManipMinShare = d.GetDouble("corporation.manip_min_share");
        PmcStability = d.GetDouble("corporation.pmc_stability");
        PmcCost = d.GetDouble("corporation.pmc_cost");
        PmcSuppress = d.GetDouble("corporation.pmc_suppress");
        ContractorMinWealth = d.GetDouble("corporation.contractor_min_wealth");
        ContractorMinRelation = d.GetDouble("corporation.contractor_min_relation");
        ContractorConcessionMonths = d.GetInt("corporation.contractor_concession_months");
        ContractorConcessionLegitimacyLoss = d.GetDouble("corporation.contractor_concession_legitimacy_loss");
        ContractorFee = d.GetDouble("corporation.contractor_fee");
        ContractorMaxUnits = d.GetInt("corporation.contractor_max_units");
        ContractorExperience = d.GetDouble("corporation.contractor_experience");
        ContractorReinforce = d.GetDouble("corporation.contractor_reinforce");
        ContractorGuardMax = d.GetInt("corporation.contractor_guard_max");
        ClientStability = d.GetDouble("corporation.client_stability");
        ClientLegitimacy = d.GetDouble("corporation.client_legitimacy");
        ClientWealth = d.GetDouble("corporation.client_wealth");
        ClientChance = d.GetDouble("corporation.client_chance");
        ClientInstallLegitimacy = d.GetDouble("corporation.client_install_legitimacy");
        ClientStabilityBoost = d.GetDouble("corporation.client_stability_boost");
        ClientGarrison = d.GetInt("corporation.client_garrison");
        ClientTribute = d.GetDouble("corporation.client_tribute");
        ClientOpinion = d.GetDouble("corporation.client_opinion");
        ClientHomeOpinion = d.GetDouble("corporation.client_home_opinion");
        ClientRelation = d.GetDouble("corporation.client_relation");
        ClientMinYears = d.GetInt("corporation.client_min_years");
        AiHirePower = d.GetDouble("corporation.ai_hire_power");
        AiHireMonths = d.GetInt("corporation.ai_hire_months");
        AiHireUnits = d.GetInt("corporation.ai_hire_units");
        InsurgentRelation = d.GetDouble("corporation.insurgent_relation");
        InsurgentSeparatism = d.GetDouble("corporation.insurgent_separatism");
        InsurgentYears = d.GetInt("corporation.insurgent_years");
        InsurgentCost = d.GetDouble("corporation.insurgent_cost");
        CartelChanceYears = d.GetDouble("corporation.cartel_chance_years");
        CartelMargin = d.GetDouble("corporation.cartel_margin");
        CartelDefect = d.GetDouble("corporation.cartel_defect");
        CartelOutput = d.GetDouble("corporation.cartel_output");
        CartelMinShare = d.GetDouble("corporation.cartel_min_share");
        RelocateRelation = d.GetDouble("corporation.relocate_relation");
        MergeRatio = d.GetDouble("corporation.merge_ratio");
        MergeChanceYears = d.GetDouble("corporation.merge_chance_years");
        MaxPerSector = d.GetInt("corporation.max_per_sector");
        BankruptFloor = d.GetDouble("corporation.bankrupt_floor");
        BankruptMonths = d.GetInt("corporation.bankrupt_months");
        FoundChanceYears = d.GetDouble("corporation.found_chance_years");
        MinPerSector = d.GetInt("corporation.min_per_sector");
        MaxCorporations = d.GetInt("corporation.max_corporations");
        FoundWealth = d.GetDouble("corporation.found_wealth");
        FoundTopNations = d.GetInt("corporation.found_top_nations");
        CaptureInfluence = d.GetDouble("corporation.capture_influence");
        CaptureStep = d.GetDouble("corporation.capture_step");
        CaptureLegitimacy = d.GetDouble("corporation.capture_legitimacy");
        CaptureStability = d.GetDouble("corporation.capture_stability");
        ReleaseInfluence = d.GetDouble("corporation.release_influence");
        ReleaseLegitimacy = d.GetDouble("corporation.release_legitimacy");
        CaptureLobby = d.GetDouble("corporation.capture_lobby");
        CourtCostGdp = d.GetDouble("corporation.court_cost_gdp");
        CourtYears = d.GetInt("corporation.court_years");
        CourtRelation = d.GetDouble("corporation.court_relation");
        CourtShare = d.GetDouble("corporation.court_share");
        CourtOutput = d.GetDouble("corporation.court_output");
        ContractCostGdp = d.GetDouble("corporation.contract_cost_gdp");
        ContractRelation = d.GetDouble("corporation.contract_relation");
        PatronYears = d.GetInt("corporation.patron_years");
        PatronOpinion = d.GetDouble("corporation.patron_opinion");
        PatronDecay = d.GetDouble("corporation.patron_decay");
        RegulateRelation = d.GetDouble("corporation.regulate_relation");
        RegulateStability = d.GetDouble("corporation.regulate_stability");
        RegulateStabilityMax = d.GetDouble("corporation.regulate_stability_max");
        RegulateLegitimacy = d.GetDouble("corporation.regulate_legitimacy");
        RegulateShare = d.GetDouble("corporation.regulate_share");
        NationalizeAssetYears = d.GetDouble("corporation.nationalize_asset_years");
        NationalizeRelation = d.GetDouble("corporation.nationalize_relation");
        NationalizeAllRelation = d.GetDouble("corporation.nationalize_all_relation");
        NationalizeClimate = d.GetDouble("corporation.nationalize_climate");
        NationalizeClimateYears = d.GetInt("corporation.nationalize_climate_years");
        NationalizeBanYears = d.GetInt("corporation.nationalize_ban_years");
        NationalizeOpinion = d.GetDouble("corporation.nationalize_opinion");
        NationalizeSanction = d.GetDouble("corporation.nationalize_sanction");
        ChampionCostGdp = d.GetDouble("corporation.champion_cost_gdp");
        ChampionShare = d.GetDouble("corporation.champion_share");
        EventLog = d.GetInt("corporation.event_log");
        AiIntervalMonths = d.GetInt("ai_corporation.interval_months");
        AiExpandWealth = d.GetDouble("ai_corporation.expand_wealth");
        AiRegulateInfluence = d.GetDouble("ai_corporation.regulate_influence");
        AiRegulateAnyInfluence = d.GetDouble("ai_corporation.regulate_any_influence");
        AiRegulateChance = d.GetDouble("ai_corporation.regulate_chance");
        AiNationalizeChance = d.GetDouble("ai_corporation.nationalize_chance");
        AiNationalizeRelation = d.GetDouble("ai_corporation.nationalize_relation");
        AiCourtChance = d.GetDouble("ai_corporation.court_chance");
        AiChampionChance = d.GetDouble("ai_corporation.champion_chance");
        AiChampionDropChance = d.GetDouble("ai_corporation.champion_drop_chance");
        AiContractChance = d.GetDouble("ai_corporation.contract_chance");
        AiTreasuryMonths = d.GetDouble("ai_corporation.treasury_months");
    }
}
