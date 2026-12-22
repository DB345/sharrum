using System.Runtime.CompilerServices;
using Meridian.Sim.Content;

namespace Meridian.Sim.Diplomacy;

/// <summary>Every diplomacy tunable (defines.json: diplomacy, ai_diplomacy), read once per content set. AI keys carry the Ai prefix. Generated from defines.</summary>
public sealed class DiplomacyParams
{
    private static readonly Meridian.Sim.Core.WeakCache<ContentDatabase, DiplomacyParams> Cache = new();

    public static DiplomacyParams For(ContentDatabase content)
    {
        return Cache.Get(content, c => new DiplomacyParams(c.Defines));
    }

    public double OpinionMin { get; }
    public double OpinionMax { get; }
    public int HistoryHalfLifeYears { get; }
    public double OpinionAlliance { get; }
    public double OpinionGuaranteeBy { get; }
    public double OpinionGuaranteeOf { get; }
    public double OpinionNonAggression { get; }
    public double OpinionAccess { get; }
    public double OpinionResearch { get; }
    public double OpinionTradeAgreement { get; }
    public double OpinionTradeShareWeight { get; }
    public double OpinionTradeShareMax { get; }
    public double OpinionRival { get; }
    public double OpinionRivaled { get; }
    public double OpinionSharedRival { get; }
    public double OpinionRivalEconomic { get; }
    public double OpinionRivaledEconomic { get; }
    public double OpinionRivalTechnology { get; }
    public double OpinionRivaledTechnology { get; }
    public double OpinionSharedRivalOther { get; }
    public double OpinionSameGovernment { get; }
    public double OpinionRegimeGap { get; }
    public double ImproveRate { get; }
    public double ImproveMax { get; }
    public double ImproveDecay { get; }
    public double ImproveCost { get; }
    public int Envoys { get; }
    public double InsultOpinion { get; }
    public double InsultDecay { get; }
    public double InsultRivalInfluence { get; }
    public int InsultCooldownMonths { get; }
    public double CondemnOpinion { get; }
    public double CondemnDecay { get; }
    public double CondemnLegitimacy { get; }
    public double SanctionOpinion { get; }
    public double SanctionDecay { get; }
    public int SanctionYears { get; }
    public double SanctionOutput { get; }
    public double SanctionLegitimacy { get; }
    public double RecognitionOpinion { get; }
    public double RecognitionDecay { get; }
    public double SecessionOpinion { get; }
    public double SecessionDecay { get; }
    public double ExpelOpinion { get; }
    public double LeaveOpinion { get; }
    public double BlocExitDecay { get; }
    public double UnrecognizedOutput { get; }
    public double RecognitionShare { get; }
    public double InfluenceStart { get; }
    public double InfluenceBase { get; }
    public double InfluenceGdpWeight { get; }
    public double InfluencePermanentSeat { get; }
    public double InfluenceBlocLeader { get; }
    public double InfluenceRivalPower { get; }
    public double InfluenceMax { get; }
    public double CostAlliance { get; }
    public double CostGuarantee { get; }
    public double CostGuaranteeUpkeep { get; }
    public double CostAccess { get; }
    public double CostNonAggression { get; }
    public double CostResearch { get; }
    public double CostJoinBloc { get; }
    public double CostFoundBloc { get; }
    public double CostRival { get; }
    public int NonAggressionYears { get; }
    public int ResearchYears { get; }
    public double ResearchBonus { get; }
    public int ResearchMaxAgreements { get; }
    public int AllianceLimit { get; }
    public int RivalsMax { get; }
    public int RivalChangeYears { get; }
    public int RivalSettleYears { get; }
    public double RivalPowerRatio { get; }
    public double RivalMaxKm { get; }
    public double RivalNearKm { get; }
    public double RivalNeighbourBonus { get; }
    public double RivalDislikeWeight { get; }
    public double RivalClosenessWeight { get; }
    public double RivalEconomicGdpRatio { get; }
    public double RivalEconomicMaxKm { get; }
    public double RivalEconomicShare { get; }
    public double RivalTechGap { get; }
    public double RivalTechPercentile { get; }
    public double RivalMilitaryMaxOpinion { get; }
    public double RivalGreatMaxOpinion { get; }
    public double RivalGrudgeOpinion { get; }
    public double ArmsRaceRatio { get; }
    public double ArmsRaceMilitary { get; }
    public double TechRaceResearch { get; }
    public double EconomicRivalTradePenalty { get; }
    public double VoteRivalEconomic { get; }
    public double VoteRivalTechnology { get; }
    public double GreatPowerShare { get; }
    public double PowerTierBonus { get; }
    public double PowerMilitaryWeight { get; }
    public int CouncilSessionMonths { get; }
    public int CouncilMaxProposals { get; }
    public int CouncilRepeatMonths { get; }
    public double VoteThreshold { get; }
    public double VoteVetoThreshold { get; }
    public double VoteAggression { get; }
    public double VoteOpinionWeight { get; }
    public double VoteRival { get; }
    public double VoteAlly { get; }
    public double VoteBloc { get; }
    public double VoteRegime { get; }
    public double VoteTradeWeight { get; }
    public double VoteProposerWeight { get; }
    public double VoteParent { get; }
    public double VoteBreakaway { get; }
    public double VoteRecognizeBase { get; }
    public double VoteParentOpinionWeight { get; }
    public double VoteSeatDilution { get; }
    public double SanctionVoterOpinion { get; }
    public double CouncilQuorum { get; }
    public int CouncilHistoryMax { get; }
    public double TreatyBreakOpinion { get; }
    public double TreatyBreakDecay { get; }
    public double NewBlocOpinionAlliance { get; }
    public double NewBlocOpinionEconomic { get; }
    public double NewBlocOpinionRegional { get; }
    public double NewBlocResearch { get; }
    public double BlocJoinOpinion { get; }
    public int BlocExpelMonths { get; }
    public string[] BlocNamesAlliance { get; }
    public string[] BlocNamesEconomic { get; }
    public string[] BlocNamesRegional { get; }
    public string[] BlocColors { get; }
    public int OfferDays { get; }
    public int EventLog { get; }
    public int AiIntervalMonths { get; }
    public int AiRivalReviewYears { get; }
    public double AiAcceptBaseAlliance { get; }
    public double AiAcceptBaseGuarantee { get; }
    public double AiAcceptBaseAccess { get; }
    public double AiAcceptBaseNonAggression { get; }
    public double AiAcceptBaseResearch { get; }
    public double AiAcceptOpinionWeight { get; }
    public double AiAcceptSharedRival { get; }
    public double AiAcceptPowerWeight { get; }
    public double AiAcceptDistanceKm { get; }
    public double AiAcceptDistancePenalty { get; }
    public double AiAcceptRegime { get; }
    public double AiAcceptRival { get; }
    public double AiAcceptAllied { get; }
    public double AiAcceptFull { get; }
    public double AiAcceptResearchGap { get; }
    public double AiAllianceOpinion { get; }
    public int AiAlliancesMax { get; }
    public double AiAllianceThreatRatio { get; }
    public int AiNonAggressionMax { get; }
    public double AiGuaranteePowerRatio { get; }
    public double AiGuaranteeOpinion { get; }
    public double AiNapThreatRatio { get; }
    public double AiResearchOpinion { get; }
    public double AiAccessOpinion { get; }
    public double AiImproveTargetOpinion { get; }
    public double AiInsultChance { get; }
    public double AiInsultHawkFactor { get; }
    public double AiJoinOpinion { get; }
    public double AiLeaveOpinion { get; }
    public double AiFoundChance { get; }
    public int AiFoundMinMembers { get; }
    public double AiExpelOpinion { get; }
    public double AiEnvoyTradeWeight { get; }
    public double AiEnvoyMinScore { get; }
    public double AiGuaranteeThreatRatio { get; }
    public double AiResearchTechSimilarity { get; }
    public int AiGuaranteesMax { get; }
    public int AiAccessMax { get; }
    public double AiAccessMinShare { get; }
    public double AiCancelOpinion { get; }
    public double AiInfluenceReserve { get; }
    public double AiProposeCondemnOpinion { get; }
    public int AiProposeAggressionDays { get; }
    public double AiProposeSanctionCondemnations { get; }
    public int AiProposeWindowYears { get; }
    public int AiProposeLiftYears { get; }
    public double AiSeatReformShare { get; }
    public int AiSeatReformYears { get; }
    public int AiRecognizeYears { get; }
    public double AiRecognizeParentOpinion { get; }

    private DiplomacyParams(Defines d)
    {
        OpinionMin = d.GetDouble("diplomacy.opinion_min");
        OpinionMax = d.GetDouble("diplomacy.opinion_max");
        HistoryHalfLifeYears = d.GetInt("diplomacy.history_half_life_years");
        OpinionAlliance = d.GetDouble("diplomacy.opinion_alliance");
        OpinionGuaranteeBy = d.GetDouble("diplomacy.opinion_guarantee_by");
        OpinionGuaranteeOf = d.GetDouble("diplomacy.opinion_guarantee_of");
        OpinionNonAggression = d.GetDouble("diplomacy.opinion_non_aggression");
        OpinionAccess = d.GetDouble("diplomacy.opinion_access");
        OpinionResearch = d.GetDouble("diplomacy.opinion_research");
        OpinionTradeAgreement = d.GetDouble("diplomacy.opinion_trade_agreement");
        OpinionTradeShareWeight = d.GetDouble("diplomacy.opinion_trade_share_weight");
        OpinionTradeShareMax = d.GetDouble("diplomacy.opinion_trade_share_max");
        OpinionRival = d.GetDouble("diplomacy.opinion_rival");
        OpinionRivaled = d.GetDouble("diplomacy.opinion_rivaled");
        OpinionSharedRival = d.GetDouble("diplomacy.opinion_shared_rival");
        OpinionRivalEconomic = d.GetDouble("diplomacy.opinion_rival_economic");
        OpinionRivaledEconomic = d.GetDouble("diplomacy.opinion_rivaled_economic");
        OpinionRivalTechnology = d.GetDouble("diplomacy.opinion_rival_technology");
        OpinionRivaledTechnology = d.GetDouble("diplomacy.opinion_rivaled_technology");
        OpinionSharedRivalOther = d.GetDouble("diplomacy.opinion_shared_rival_other");
        OpinionSameGovernment = d.GetDouble("diplomacy.opinion_same_government");
        OpinionRegimeGap = d.GetDouble("diplomacy.opinion_regime_gap");
        ImproveRate = d.GetDouble("diplomacy.improve_rate");
        ImproveMax = d.GetDouble("diplomacy.improve_max");
        ImproveDecay = d.GetDouble("diplomacy.improve_decay");
        ImproveCost = d.GetDouble("diplomacy.improve_cost");
        Envoys = d.GetInt("diplomacy.envoys");
        InsultOpinion = d.GetDouble("diplomacy.insult_opinion");
        InsultDecay = d.GetDouble("diplomacy.insult_decay");
        InsultRivalInfluence = d.GetDouble("diplomacy.insult_rival_influence");
        InsultCooldownMonths = d.GetInt("diplomacy.insult_cooldown_months");
        CondemnOpinion = d.GetDouble("diplomacy.condemn_opinion");
        CondemnDecay = d.GetDouble("diplomacy.condemn_decay");
        CondemnLegitimacy = d.GetDouble("diplomacy.condemn_legitimacy");
        SanctionOpinion = d.GetDouble("diplomacy.sanction_opinion");
        SanctionDecay = d.GetDouble("diplomacy.sanction_decay");
        SanctionYears = d.GetInt("diplomacy.sanction_years");
        SanctionOutput = d.GetDouble("diplomacy.sanction_output");
        SanctionLegitimacy = d.GetDouble("diplomacy.sanction_legitimacy");
        RecognitionOpinion = d.GetDouble("diplomacy.recognition_opinion");
        RecognitionDecay = d.GetDouble("diplomacy.recognition_decay");
        SecessionOpinion = d.GetDouble("diplomacy.secession_opinion");
        SecessionDecay = d.GetDouble("diplomacy.secession_decay");
        ExpelOpinion = d.GetDouble("diplomacy.expel_opinion");
        LeaveOpinion = d.GetDouble("diplomacy.leave_opinion");
        BlocExitDecay = d.GetDouble("diplomacy.bloc_exit_decay");
        UnrecognizedOutput = d.GetDouble("diplomacy.unrecognized_output");
        RecognitionShare = d.GetDouble("diplomacy.recognition_share");
        InfluenceStart = d.GetDouble("diplomacy.influence_start");
        InfluenceBase = d.GetDouble("diplomacy.influence_base");
        InfluenceGdpWeight = d.GetDouble("diplomacy.influence_gdp_weight");
        InfluencePermanentSeat = d.GetDouble("diplomacy.influence_permanent_seat");
        InfluenceBlocLeader = d.GetDouble("diplomacy.influence_bloc_leader");
        InfluenceRivalPower = d.GetDouble("diplomacy.influence_rival_power");
        InfluenceMax = d.GetDouble("diplomacy.influence_max");
        CostAlliance = d.GetDouble("diplomacy.cost_alliance");
        CostGuarantee = d.GetDouble("diplomacy.cost_guarantee");
        CostGuaranteeUpkeep = d.GetDouble("diplomacy.cost_guarantee_upkeep");
        CostAccess = d.GetDouble("diplomacy.cost_access");
        CostNonAggression = d.GetDouble("diplomacy.cost_non_aggression");
        CostResearch = d.GetDouble("diplomacy.cost_research");
        CostJoinBloc = d.GetDouble("diplomacy.cost_join_bloc");
        CostFoundBloc = d.GetDouble("diplomacy.cost_found_bloc");
        CostRival = d.GetDouble("diplomacy.cost_rival");
        NonAggressionYears = d.GetInt("diplomacy.non_aggression_years");
        ResearchYears = d.GetInt("diplomacy.research_years");
        ResearchBonus = d.GetDouble("diplomacy.research_bonus");
        ResearchMaxAgreements = d.GetInt("diplomacy.research_max_agreements");
        AllianceLimit = d.GetInt("diplomacy.alliance_limit");
        RivalsMax = d.GetInt("diplomacy.rivals_max");
        RivalChangeYears = d.GetInt("diplomacy.rival_change_years");
        RivalSettleYears = d.GetInt("diplomacy.rival_settle_years");
        RivalPowerRatio = d.GetDouble("diplomacy.rival_power_ratio");
        RivalMaxKm = d.GetDouble("diplomacy.rival_max_km");
        RivalNearKm = d.GetDouble("diplomacy.rival_near_km");
        RivalNeighbourBonus = d.GetDouble("diplomacy.rival_neighbour_bonus");
        RivalDislikeWeight = d.GetDouble("diplomacy.rival_dislike_weight");
        RivalClosenessWeight = d.GetDouble("diplomacy.rival_closeness_weight");
        RivalEconomicGdpRatio = d.GetDouble("diplomacy.rival_economic_gdp_ratio");
        RivalEconomicMaxKm = d.GetDouble("diplomacy.rival_economic_max_km");
        RivalEconomicShare = d.GetDouble("diplomacy.rival_economic_share");
        RivalTechGap = d.GetDouble("diplomacy.rival_tech_gap");
        RivalTechPercentile = d.GetDouble("diplomacy.rival_tech_percentile");
        RivalMilitaryMaxOpinion = d.GetDouble("diplomacy.rival_military_max_opinion");
        RivalGreatMaxOpinion = d.GetDouble("diplomacy.rival_great_max_opinion");
        RivalGrudgeOpinion = d.GetDouble("diplomacy.rival_grudge_opinion");
        ArmsRaceRatio = d.GetDouble("diplomacy.arms_race_ratio");
        ArmsRaceMilitary = d.GetDouble("diplomacy.arms_race_military");
        TechRaceResearch = d.GetDouble("diplomacy.tech_race_research");
        EconomicRivalTradePenalty = d.GetDouble("diplomacy.economic_rival_trade_penalty");
        VoteRivalEconomic = d.GetDouble("diplomacy.vote_rival_economic");
        VoteRivalTechnology = d.GetDouble("diplomacy.vote_rival_technology");
        GreatPowerShare = d.GetDouble("diplomacy.great_power_share");
        PowerTierBonus = d.GetDouble("deterrence.power_bonus");
        PowerMilitaryWeight = d.GetDouble("diplomacy.power_military_weight");
        CouncilSessionMonths = d.GetInt("diplomacy.council_session_months");
        CouncilMaxProposals = d.GetInt("diplomacy.council_max_proposals");
        CouncilRepeatMonths = d.GetInt("diplomacy.council_repeat_months");
        VoteThreshold = d.GetDouble("diplomacy.vote_threshold");
        VoteVetoThreshold = d.GetDouble("diplomacy.vote_veto_threshold");
        VoteAggression = d.GetDouble("diplomacy.vote_aggression");
        VoteOpinionWeight = d.GetDouble("diplomacy.vote_opinion_weight");
        VoteRival = d.GetDouble("diplomacy.vote_rival");
        VoteAlly = d.GetDouble("diplomacy.vote_ally");
        VoteBloc = d.GetDouble("diplomacy.vote_bloc");
        VoteRegime = d.GetDouble("diplomacy.vote_regime");
        VoteTradeWeight = d.GetDouble("diplomacy.vote_trade_weight");
        VoteProposerWeight = d.GetDouble("diplomacy.vote_proposer_weight");
        VoteParent = d.GetDouble("diplomacy.vote_parent");
        VoteBreakaway = d.GetDouble("diplomacy.vote_breakaway");
        VoteRecognizeBase = d.GetDouble("diplomacy.vote_recognize_base");
        VoteParentOpinionWeight = d.GetDouble("diplomacy.vote_parent_opinion_weight");
        VoteSeatDilution = d.GetDouble("diplomacy.vote_seat_dilution");
        SanctionVoterOpinion = d.GetDouble("diplomacy.sanction_voter_opinion");
        CouncilQuorum = d.GetDouble("diplomacy.council_quorum");
        CouncilHistoryMax = d.GetInt("diplomacy.council_history_max");
        TreatyBreakOpinion = d.GetDouble("diplomacy.treaty_break_opinion");
        TreatyBreakDecay = d.GetDouble("diplomacy.treaty_break_decay");
        NewBlocOpinionAlliance = d.GetDouble("diplomacy.new_bloc_opinion_alliance");
        NewBlocOpinionEconomic = d.GetDouble("diplomacy.new_bloc_opinion_economic");
        NewBlocOpinionRegional = d.GetDouble("diplomacy.new_bloc_opinion_regional");
        NewBlocResearch = d.GetDouble("diplomacy.new_bloc_research");
        BlocJoinOpinion = d.GetDouble("diplomacy.bloc_join_opinion");
        BlocExpelMonths = d.GetInt("diplomacy.bloc_expel_months");
        BlocNamesAlliance = d.GetStringList("diplomacy.bloc_names_alliance").ToArray();
        BlocNamesEconomic = d.GetStringList("diplomacy.bloc_names_economic").ToArray();
        BlocNamesRegional = d.GetStringList("diplomacy.bloc_names_regional").ToArray();
        BlocColors = d.GetStringList("diplomacy.bloc_colors").ToArray();
        OfferDays = d.GetInt("diplomacy.offer_days");
        EventLog = d.GetInt("diplomacy.event_log");
        AiIntervalMonths = d.GetInt("ai_diplomacy.interval_months");
        AiRivalReviewYears = d.GetInt("ai_diplomacy.rival_review_years");
        AiAcceptBaseAlliance = d.GetDouble("ai_diplomacy.accept_base_alliance");
        AiAcceptBaseGuarantee = d.GetDouble("ai_diplomacy.accept_base_guarantee");
        AiAcceptBaseAccess = d.GetDouble("ai_diplomacy.accept_base_access");
        AiAcceptBaseNonAggression = d.GetDouble("ai_diplomacy.accept_base_non_aggression");
        AiAcceptBaseResearch = d.GetDouble("ai_diplomacy.accept_base_research");
        AiAcceptOpinionWeight = d.GetDouble("ai_diplomacy.accept_opinion_weight");
        AiAcceptSharedRival = d.GetDouble("ai_diplomacy.accept_shared_rival");
        AiAcceptPowerWeight = d.GetDouble("ai_diplomacy.accept_power_weight");
        AiAcceptDistanceKm = d.GetDouble("ai_diplomacy.accept_distance_km");
        AiAcceptDistancePenalty = d.GetDouble("ai_diplomacy.accept_distance_penalty");
        AiAcceptRegime = d.GetDouble("ai_diplomacy.accept_regime");
        AiAcceptRival = d.GetDouble("ai_diplomacy.accept_rival");
        AiAcceptAllied = d.GetDouble("ai_diplomacy.accept_allied");
        AiAcceptFull = d.GetDouble("ai_diplomacy.accept_full");
        AiAcceptResearchGap = d.GetDouble("ai_diplomacy.accept_research_gap");
        AiAllianceOpinion = d.GetDouble("ai_diplomacy.alliance_opinion");
        AiAlliancesMax = d.GetInt("ai_diplomacy.alliances_max");
        AiAllianceThreatRatio = d.GetDouble("ai_diplomacy.alliance_threat_ratio");
        AiNonAggressionMax = d.GetInt("ai_diplomacy.non_aggression_max");
        AiGuaranteePowerRatio = d.GetDouble("ai_diplomacy.guarantee_power_ratio");
        AiGuaranteeOpinion = d.GetDouble("ai_diplomacy.guarantee_opinion");
        AiNapThreatRatio = d.GetDouble("ai_diplomacy.nap_threat_ratio");
        AiResearchOpinion = d.GetDouble("ai_diplomacy.research_opinion");
        AiAccessOpinion = d.GetDouble("ai_diplomacy.access_opinion");
        AiImproveTargetOpinion = d.GetDouble("ai_diplomacy.improve_target_opinion");
        AiInsultChance = d.GetDouble("ai_diplomacy.insult_chance");
        AiInsultHawkFactor = d.GetDouble("ai_diplomacy.insult_hawk_factor");
        AiJoinOpinion = d.GetDouble("ai_diplomacy.join_opinion");
        AiLeaveOpinion = d.GetDouble("ai_diplomacy.leave_opinion");
        AiFoundChance = d.GetDouble("ai_diplomacy.found_chance");
        AiFoundMinMembers = d.GetInt("ai_diplomacy.found_min_members");
        AiExpelOpinion = d.GetDouble("ai_diplomacy.expel_opinion");
        AiEnvoyTradeWeight = d.GetDouble("ai_diplomacy.envoy_trade_weight");
        AiEnvoyMinScore = d.GetDouble("ai_diplomacy.envoy_min_score");
        AiGuaranteeThreatRatio = d.GetDouble("ai_diplomacy.guarantee_threat_ratio");
        AiResearchTechSimilarity = d.GetDouble("ai_diplomacy.research_tech_similarity");
        AiGuaranteesMax = d.GetInt("ai_diplomacy.guarantees_max");
        AiAccessMax = d.GetInt("ai_diplomacy.access_max");
        AiAccessMinShare = d.GetDouble("ai_diplomacy.access_min_share");
        AiCancelOpinion = d.GetDouble("ai_diplomacy.cancel_opinion");
        AiInfluenceReserve = d.GetDouble("ai_diplomacy.influence_reserve");
        AiProposeCondemnOpinion = d.GetDouble("ai_diplomacy.propose_condemn_opinion");
        AiProposeAggressionDays = d.GetInt("ai_diplomacy.propose_aggression_days");
        AiProposeSanctionCondemnations = d.GetDouble("ai_diplomacy.propose_sanction_condemnations");
        AiProposeWindowYears = d.GetInt("ai_diplomacy.propose_window_years");
        AiProposeLiftYears = d.GetInt("ai_diplomacy.propose_lift_years");
        AiSeatReformShare = d.GetDouble("ai_diplomacy.seat_reform_share");
        AiSeatReformYears = d.GetInt("ai_diplomacy.seat_reform_years");
        AiRecognizeYears = d.GetInt("ai_diplomacy.recognize_years");
        AiRecognizeParentOpinion = d.GetDouble("ai_diplomacy.recognize_parent_opinion");
    }
}
