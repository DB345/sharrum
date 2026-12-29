using System.Runtime.CompilerServices;
using Meridian.Sim.Content;

namespace Meridian.Sim.Military;

/// <summary>Every land, naval and air war tunable (defines.json: military, ai_military, naval, ai_naval, air, ai_air), read once per content set. AI keys carry the Ai prefix, naval keys Naval, naval AI keys AiNaval, air keys Air, air AI keys AiAir. Generated from defines.</summary>
public sealed class MilitaryParams
{
    private static readonly Meridian.Sim.Core.WeakCache<ContentDatabase, MilitaryParams> Cache = new();

    public static MilitaryParams For(ContentDatabase content)
    {
        return Cache.Get(content, c => new MilitaryParams(c.Defines));
    }

    public double LandShare { get; }
    public double UnitUpkeep { get; }
    public double CostIndexExponent { get; }
    public double EquipmentCostIndexExponent { get; }
    public double StartSpendingSpread { get; }
    public double CostIndexMin { get; }
    public double CostIndexMax { get; }
    public double CostWorldIncomeExponent { get; }
    public double FundedFloorUnits { get; }
    public double ManpowerShare { get; }
    public int ManpowerRegenYears { get; }
    public int TrainingDays { get; }
    public double ReinforceRate { get; }
    public double MoraleBase { get; }
    public double MoraleRecovery { get; }
    public double UnderfundedMorale { get; }
    public double SupplyBase { get; }
    public double SupplyInfra { get; }
    public double SupplyOwn { get; }
    public double AttritionOver { get; }
    public double AttritionEnemy { get; }
    public double AttritionResistance { get; }
    public double LogisticsQuality { get; }
    public int WidthBase { get; }
    public double DamageStrength { get; }
    public double DamageMorale { get; }
    public int DiceSides { get; }
    public double DiceFactor { get; }
    public int DiceHours { get; }
    public double QualityWeight { get; }
    public double GeneralPip { get; }
    public double OutOfSupplyPenalty { get; }
    public double DamageMax { get; }
    public double DamageBattleHour { get; }
    public double DamageOccupied { get; }
    public double RebuildRate { get; }
    public double RebuildBoost { get; }
    public double RebuildCost { get; }
    public double AiRebuildDamage { get; }
    public double RefugeeOccupied { get; }
    public double RefugeeBattle { get; }
    public double RefugeeBombed { get; }
    public double RefugeeDamage { get; }
    public double RefugeeMax { get; }
    public int RefugeeSearch { get; }
    public double RefugeeReturn { get; }
    public double RefugeeReturnDamage { get; }
    public int RefugeeOpenReach { get; }
    public double RefugeeSettle { get; }
    public double RefugeeCost { get; }
    public double RefugeeRejectOpinion { get; }
    public double RefugeeShelterOpinion { get; }
    public double[] RefugeeHostLimit { get; }
    public int SupplyLineSteps { get; }
    public double SupplyStepLoss { get; }
    public double SupplyRaidLand { get; }
    public double SupplyRaidSea { get; }
    public double SupplyFloor { get; }
    public double SupplyCutAttrition { get; }
    public double SupplyCutCombat { get; }
    public double VetBattleHour { get; }
    public double VetWin { get; }
    public double VetDrillMonth { get; }
    public double VetDrillCap { get; }
    public double VetCombatBonus { get; }
    public double BacklineDamage { get; }
    public double RetreatMorale { get; }
    public double MinUnitStrength { get; }
    public int BattleMaxHours { get; }
    public int BattleScoreMax { get; }
    public double BattleScorePerUnit { get; }
    public double BattleScoreMin { get; }
    public double BattleScoreCap { get; }
    public int ControlDays { get; }
    public double ControlUrban { get; }
    public double ControlInfra { get; }
    public int ControlUnitsRef { get; }
    public double LiberateFactor { get; }
    public double ResistanceBase { get; }
    public double ResistanceNotCore { get; }
    public double ResistanceLegitimacy { get; }
    public double ResistanceIdentity { get; }
    public double ResistanceRepression { get; }
    public int ResistanceRevolt { get; }
    public double ResistanceDecay { get; }
    public int ResistanceMax { get; }
    public double WarscoreTick { get; }
    public int WarscoreTickMax { get; }
    public double WarscoreDefenderTick { get; }
    public double CapitalValue { get; }
    public double ExhaustionMonth { get; }
    public double ExhaustionLosses { get; }
    public double ExhaustionOccupied { get; }
    public double ExhaustionDecay { get; }
    public int ExhaustionMax { get; }
    public double ExhaustionApproval { get; }
    public int WarMaxYears { get; }
    public int TruceYears { get; }
    public int WarMergeMax { get; }
    public int CoreYears { get; }
    public double CoreFadeYears { get; }
    public double CoreFadeSeparatism { get; }
    public double AeClaimed { get; }
    public double PeaceProvinceCost { get; }
    public double PeaceProvinceMin { get; }
    public double PeaceGoalDiscount { get; }
    public double PeaceMaxShare { get; }
    public double CededIdentity { get; }
    public double CededSeparatism { get; }
    public double PeaceCostReparations { get; }
    public double ReparationShare { get; }
    public int ReparationYears { get; }
    public double PeaceCostDisarm { get; }
    public double DisarmCap { get; }
    public int DisarmYears { get; }
    public double PeaceCostLeaveBlocs { get; }
    public double PeaceCostRegimeChange { get; }
    public double PeaceCostHumiliate { get; }
    public int HumiliateLegitimacy { get; }
    public int HumiliateInfluence { get; }
    public double DefeatFallChance { get; }
    public int PeaceOfferDays { get; }
    public double PeaceExhaustionWeight { get; }
    public int WhitePeaceWarscore { get; }
    public int WhitePeaceMonths { get; }
    public double WhitePeaceExhaustion { get; }
    public double AePerShare { get; }
    public double AeNeighbour { get; }
    public double AeContinent { get; }
    public double AeFar { get; }
    public double AeDecay { get; }
    public double AeLegitimacy { get; }
    public double NoCauseDecay { get; }
    public int CallDeclineOpinion { get; }
    public double CallDeclineDecay { get; }
    public int WarOpinion { get; }
    public double WarOpinionDecay { get; }
    public int GeneralSkillMax { get; }
    public double GeneralCost { get; }
    public int GeneralCareerYears { get; }
    public double SpeedMinKm { get; }
    public int PathMaxNodes { get; }
    public int EventLog { get; }
    public int BattleLog { get; }
    public string[] ArmyNames { get; }
    public int AiIntervalMonths { get; }
    public double AiRecruitFill { get; }
    public double AiDisbandOver { get; }
    public int AiStackSize { get; }
    public int AiMinStack { get; }
    public int AiGeneralMinUnits { get; }
    public double AiWarPowerRatio { get; }
    public int AiWarOpinion { get; }
    public double AiWarChance { get; }
    public double AiWarTargetDecade { get; }
    public double AiWarJustified { get; }
    public double AiWarJustifiedMinTension { get; }
    public double AiWarClaimJustification { get; }
    public double AiWarNoCauseJustification { get; }
    public double AiWarTensionMin { get; }
    public double AiWarTensionMax { get; }
    public double AiWarTensionPower { get; }
    public double AiWarHawkFactor { get; }
    public int AiWarMinUnits { get; }
    public int AiWarExhaustionMax { get; }
    public double AiWarAllyWeight { get; }
    public double AiWarSecondAllyWeight { get; }
    public double AiWarNavalWeight { get; }
    public double AiWarNavalOverseasWeight { get; }
    public double AiWarAirWeight { get; }
    public int AiWarNoCauseOpinion { get; }
    public double AiWarNoCauseFactor { get; }
    /// <summary>Rivalry alone, and the causes of <see cref="WarAims"/>, against the base chance of war.</summary>
    public double AiWarRivalFactor { get; }
    public double AiWarAimFactor { get; }
    public double AiWarClaimFactor { get; }
    public double AiPeacePressGoalShare { get; }
    public int AiWarTensionRecentYears { get; }
    public double AiWarCouncilFactor { get; }
    public double AiCallAcceptOpinion { get; }
    public double AiCallOffensiveOpinion { get; }
    public double AiCallOffensiveTargetOpinion { get; }
    public int AiOrderDays { get; }
    public int AiPeaceOrderDays { get; }
    public double AiAttackRatio { get; }
    /// <summary>Joint attacks: how long a plan lasts, the share of the needed strength that must have gathered, the margin sought, the odds a pushing front accepts, and the pull of its objective.</summary>
    public int AiFrontDays { get; }
    public double AiFrontReady { get; }
    public double AiFrontMargin { get; }
    public double AiFrontPushRatio { get; }
    public double AiFrontObjective { get; }
    public int AiSearchDepth { get; }
    public double AiSupplyFallback { get; }
    public double AiDefendBorderShare { get; }
    public int AiPeaceMinWarscore { get; }
    public int AiPeacePressMonths { get; }
    public double AiPeacePressWarscore { get; }
    public double AiPeacePressExhaustion { get; }
    public int AiSeparatePeaceExhaustion { get; }
    public double NavalBudgetShare { get; }
    public double NavalShipUpkeep { get; }
    public double NavalRepairHome { get; }
    public double NavalRepairAway { get; }
    public double NavalBuildDaysFactor { get; }
    public int NavalBattleRounds { get; }
    public double NavalDamage { get; }
    public double NavalDiceSpread { get; }
    public double NavalSubEvasion { get; }
    public double NavalAirWeight { get; }
    public double NavalRetreatRatio { get; }
    public double NavalSinkStrength { get; }
    public double NavalSinkScore { get; }
    public int NavalScoreMax { get; }
    public double NavalBlockadeMinPower { get; }
    public double NavalBlockadeTradeCut { get; }
    public double NavalBlockadeWarscore { get; }
    public int NavalBlockadeWarscoreMax { get; }
    public double NavalBlockadeExhaustion { get; }
    public double NavalCarrierLandBonus { get; }
    public double NavalCarrierLandMax { get; }
    public double NavalAmphibiousPenalty { get; }
    public int NavalAmphibiousDays { get; }
    public double NavalTransitLoss { get; }
    public double NavalTransportSpeedKm { get; }
    public int NavalLandingCandidates { get; }
    public string[] NavalFleetNames { get; }
    public double AiNavalRecruitFill { get; }
    public double AiNavalDisbandOver { get; }
    public int AiNavalOrderDays { get; }
    public int AiNavalFleetSize { get; }
    public double AiNavalAttackRatio { get; }
    public double AiNavalProtectExposure { get; }
    public double AiNavalOverseasReachKm { get; }
    public double AiNavalOverseasFactor { get; }
    public double AiNavalLandingUnits { get; }
    public double AirBudgetShare { get; }
    public double AirWingUpkeep { get; }
    public double AirBuildDaysFactor { get; }
    public int AirWingSize { get; }
    public double AirRepair { get; }
    public double AirRebaseKmDay { get; }
    public int AirRounds { get; }
    public double AirDamage { get; }
    public double AirDiceSpread { get; }
    public double AirAaWeight { get; }
    public double AirAaDamage { get; }
    public double AirDestroyedStrength { get; }
    public double AirShotDownScore { get; }
    public double AirSuperiorityBonus { get; }
    public double AirCasBonus { get; }
    public double AirCasMax { get; }
    public double AirDroneFloor { get; }
    public double AirDroneAttachedAir { get; }
    public double AirDroneExposed { get; }
    public double AirDroneAloneLoss { get; }
    public double AirBombDamage { get; }
    public double AirBombMax { get; }
    public double AirBombRecovery { get; }
    public double AirBombSupply { get; }
    public double AirBombExhaustion { get; }
    public double AirInterdiction { get; }
    public double AirInterdictionMax { get; }
    public double AirInterdictionAttrition { get; }
    public double AirSupplyBonus { get; }
    public double AirSupplyMax { get; }
    public string[] AirWingNames { get; }
    public double AiAirRecruitFill { get; }
    public double AiAirDisbandOver { get; }
    public int AiAirOrderDays { get; }
    public int AiAirFrontRegions { get; }
    public int AiAirDronesPerArmy { get; }
    public double AiAirBombSuperiority { get; }
    public double ConflictCommitment { get; }
    public double ConflictAirWeight { get; }
    public double ConflictDroneWeight { get; }
    public double ConflictCasualties { get; }
    public double ConflictDiceSpread { get; }
    public double ConflictScoreStep { get; }
    public double ConflictExhaustion { get; }
    public int ConflictZoneMax { get; }
    public double ConflictLegitimacy { get; }
    public double ConflictOpinion { get; }
    public double ConflictOpinionDecay { get; }
    public int ConflictMaxMonths { get; }
    public int ConflictCeasefireYears { get; }
    public double ConflictCeasefireScore { get; }
    public double ConflictEscalateLossShare { get; }
    public double ConflictEscalateScoreCarry { get; }
    public double AiConflictOpinion { get; }
    public double AiConflictChance { get; }
    public double AiConflictPowerRatio { get; }
    public double AiConflictEscalateScore { get; }
    public double AiConflictEscalateChance { get; }
    public double AiConflictEscalateMinTension { get; }
    public double AiConflictCeasefireScore { get; }
    public double AiConflictAcceptScore { get; }
    public int AiConflictAcceptMonths { get; }
    public double BrakesRecognitionBase { get; }
    public double BrakesRecognitionOpinion { get; }
    public double BrakesRecognitionSanctioned { get; }
    public int BrakesAnnexationYears { get; }
    public double BrakesSanctionEmbargo { get; }
    public double BrakesSanctionFreeze { get; }
    public double BrakesSanctionBanking { get; }
    public double BrakesSanctionReserve { get; }
    public double BrakesSanctionMax { get; }
    public double BrakesSanctionSelfCost { get; }
    public double BrakesSanctionSelfMax { get; }
    public double BrakesFreezeTreasury { get; }
    public double BrakesFreezeShareRef { get; }
    public double BrakesSanctionOpinion { get; }
    public double BrakesSanctionDecay { get; }
    public int BrakesCoalitionMin { get; }
    public double BrakesCoalitionOpinion { get; }
    public double BrakesCoalitionDecay { get; }
    public double BrakesInsurgencyLegitimacy { get; }
    public double BrakesInsurgencyGrowth { get; }
    public double BrakesInsurgencyDecay { get; }
    public double BrakesInsurgencyIdentity { get; }
    public double BrakesInsurgencyRepression { get; }
    public double BrakesInsurgencySpawn { get; }
    public double BrakesInsurgencyManpower { get; }
    public double BrakesInsurgencyManpowerMax { get; }
    public string[] BrakesCoalitionNames { get; }
    public int AiBrakesIntervalMonths { get; }
    public double AiBrakesSanctionOpinion { get; }
    public double AiBrakesFreezeOpinion { get; }
    public double AiBrakesBankingOpinion { get; }
    public double AiBrakesSanctionChance { get; }
    public double AiBrakesLiftOpinion { get; }
    public int AiBrakesSanctionYears { get; }
    public double AiBrakesSanctionMinShare { get; }
    public double AiBrakesCoalitionAggression { get; }
    public double AiBrakesCoalitionLeave { get; }
    public double AiBrakesCoalitionTotal { get; }
    public double AiBrakesWarRiskOpinion { get; }
    public double AiBrakesWarRisk { get; }
    public double AiBrakesWarRiskFloor { get; }
    public double AiBrakesWarRiskJustified { get; }
    public double AiBrakesWarCoalitionFactor { get; }

    private MilitaryParams(Defines d)
    {
        LandShare = d.GetDouble("military.land_share");
        UnitUpkeep = d.GetDouble("military.unit_upkeep");
        CostIndexExponent = d.GetDouble("military.cost_index_exponent");
        EquipmentCostIndexExponent = d.GetDouble("military.equipment_cost_index_exponent");
        StartSpendingSpread = d.GetDouble("military.start_spending_spread");
        CostIndexMin = d.GetDouble("military.cost_index_min");
        CostIndexMax = d.GetDouble("military.cost_index_max");
        CostWorldIncomeExponent = d.GetDouble("military.cost_world_income_exponent");
        FundedFloorUnits = d.GetDouble("military.funded_floor_units");
        ManpowerShare = d.GetDouble("military.manpower_share");
        ManpowerRegenYears = d.GetInt("military.manpower_regen_years");
        TrainingDays = d.GetInt("military.training_days");
        ReinforceRate = d.GetDouble("military.reinforce_rate");
        MoraleBase = d.GetDouble("military.morale_base");
        MoraleRecovery = d.GetDouble("military.morale_recovery");
        UnderfundedMorale = d.GetDouble("military.underfunded_morale");
        SupplyBase = d.GetDouble("military.supply_base");
        SupplyInfra = d.GetDouble("military.supply_infra");
        SupplyOwn = d.GetDouble("military.supply_own");
        AttritionOver = d.GetDouble("military.attrition_over");
        AttritionEnemy = d.GetDouble("military.attrition_enemy");
        AttritionResistance = d.GetDouble("military.attrition_resistance");
        LogisticsQuality = d.GetDouble("military.logistics_quality");
        WidthBase = d.GetInt("military.width_base");
        DamageStrength = d.GetDouble("military.damage_strength");
        DamageMorale = d.GetDouble("military.damage_morale");
        DiceSides = d.GetInt("military.dice_sides");
        DiceFactor = d.GetDouble("military.dice_factor");
        DiceHours = d.GetInt("military.dice_hours");
        QualityWeight = d.GetDouble("military.quality_weight");
        GeneralPip = d.GetDouble("military.general_pip");
        OutOfSupplyPenalty = d.GetDouble("military.out_of_supply_penalty");
        DamageMax = d.GetDouble("military.damage_max");
        DamageBattleHour = d.GetDouble("military.damage_battle_hour");
        DamageOccupied = d.GetDouble("military.damage_occupied");
        RebuildRate = d.GetDouble("military.rebuild_rate");
        RebuildBoost = d.GetDouble("military.rebuild_boost");
        RebuildCost = d.GetDouble("military.rebuild_cost");
        AiRebuildDamage = d.GetDouble("military.ai_rebuild_damage");
        RefugeeOccupied = d.GetDouble("military.refugee_occupied");
        RefugeeBattle = d.GetDouble("military.refugee_battle");
        RefugeeBombed = d.GetDouble("military.refugee_bombed");
        RefugeeDamage = d.GetDouble("military.refugee_damage");
        RefugeeMax = d.GetDouble("military.refugee_max");
        RefugeeSearch = d.GetInt("military.refugee_search");
        RefugeeReturn = d.GetDouble("military.refugee_return");
        RefugeeReturnDamage = d.GetDouble("military.refugee_return_damage");
        RefugeeOpenReach = d.GetInt("military.refugee_open_reach");
        RefugeeSettle = d.GetDouble("military.refugee_settle");
        RefugeeCost = d.GetDouble("military.refugee_cost");
        RefugeeRejectOpinion = d.GetDouble("military.refugee_reject_opinion");
        RefugeeShelterOpinion = d.GetDouble("military.refugee_shelter_opinion");
        RefugeeHostLimit = d.GetDoubleList("military.refugee_host_limit").ToArray();
        SupplyLineSteps = d.GetInt("military.supply_line_steps");
        SupplyStepLoss = d.GetDouble("military.supply_step_loss");
        SupplyRaidLand = d.GetDouble("military.supply_raid_land");
        SupplyRaidSea = d.GetDouble("military.supply_raid_sea");
        SupplyFloor = d.GetDouble("military.supply_floor");
        SupplyCutAttrition = d.GetDouble("military.supply_cut_attrition");
        SupplyCutCombat = d.GetDouble("military.supply_cut_combat");
        VetBattleHour = d.GetDouble("military.vet_battle_hour");
        VetWin = d.GetDouble("military.vet_win");
        VetDrillMonth = d.GetDouble("military.vet_drill_month");
        VetDrillCap = d.GetDouble("military.vet_drill_cap");
        VetCombatBonus = d.GetDouble("military.vet_combat_bonus");
        BacklineDamage = d.GetDouble("military.backline_damage");
        RetreatMorale = d.GetDouble("military.retreat_morale");
        MinUnitStrength = d.GetDouble("military.min_unit_strength");
        BattleMaxHours = d.GetInt("military.battle_max_hours");
        BattleScoreMax = d.GetInt("military.battle_score_max");
        BattleScorePerUnit = d.GetDouble("military.battle_score_per_unit");
        BattleScoreMin = d.GetDouble("military.battle_score_min");
        BattleScoreCap = d.GetDouble("military.battle_score_cap");
        ControlDays = d.GetInt("military.control_days");
        ControlUrban = d.GetDouble("military.control_urban");
        ControlInfra = d.GetDouble("military.control_infra");
        ControlUnitsRef = d.GetInt("military.control_units_ref");
        LiberateFactor = d.GetDouble("military.liberate_factor");
        ResistanceBase = d.GetDouble("military.resistance_base");
        ResistanceNotCore = d.GetDouble("military.resistance_not_core");
        ResistanceLegitimacy = d.GetDouble("military.resistance_legitimacy");
        ResistanceIdentity = d.GetDouble("military.resistance_identity");
        ResistanceRepression = d.GetDouble("military.resistance_repression");
        ResistanceRevolt = d.GetInt("military.resistance_revolt");
        ResistanceDecay = d.GetDouble("military.resistance_decay");
        ResistanceMax = d.GetInt("military.resistance_max");
        WarscoreTick = d.GetDouble("military.warscore_tick");
        WarscoreTickMax = d.GetInt("military.warscore_tick_max");
        WarscoreDefenderTick = d.GetDouble("military.warscore_defender_tick");
        CapitalValue = d.GetDouble("military.capital_value");
        ExhaustionMonth = d.GetDouble("military.exhaustion_month");
        ExhaustionLosses = d.GetDouble("military.exhaustion_losses");
        ExhaustionOccupied = d.GetDouble("military.exhaustion_occupied");
        ExhaustionDecay = d.GetDouble("military.exhaustion_decay");
        ExhaustionMax = d.GetInt("military.exhaustion_max");
        ExhaustionApproval = d.GetDouble("military.exhaustion_approval");
        WarMaxYears = d.GetInt("military.war_max_years");
        TruceYears = d.GetInt("military.truce_years");
        WarMergeMax = d.GetInt("military.war_merge_max");
        CoreYears = d.GetInt("military.core_years");
        CoreFadeYears = d.GetDouble("military.core_fade_years");
        CoreFadeSeparatism = d.GetDouble("military.core_fade_separatism");
        AeClaimed = d.GetDouble("military.ae_claimed");
        PeaceProvinceCost = d.GetDouble("military.peace_province_cost");
        PeaceProvinceMin = d.GetDouble("military.peace_province_min");
        PeaceGoalDiscount = d.GetDouble("military.peace_goal_discount");
        PeaceMaxShare = d.GetDouble("military.peace_max_share");
        CededIdentity = d.GetDouble("military.ceded_identity");
        CededSeparatism = d.GetDouble("military.ceded_separatism");
        PeaceCostReparations = d.GetDouble("military.peace_cost_reparations");
        ReparationShare = d.GetDouble("military.reparation_share");
        ReparationYears = d.GetInt("military.reparation_years");
        PeaceCostDisarm = d.GetDouble("military.peace_cost_disarm");
        DisarmCap = d.GetDouble("military.disarm_cap");
        DisarmYears = d.GetInt("military.disarm_years");
        PeaceCostLeaveBlocs = d.GetDouble("military.peace_cost_leave_blocs");
        PeaceCostRegimeChange = d.GetDouble("military.peace_cost_regime_change");
        PeaceCostHumiliate = d.GetDouble("military.peace_cost_humiliate");
        HumiliateLegitimacy = d.GetInt("military.humiliate_legitimacy");
        HumiliateInfluence = d.GetInt("military.humiliate_influence");
        DefeatFallChance = d.GetDouble("military.defeat_fall_chance");
        PeaceOfferDays = d.GetInt("military.peace_offer_days");
        PeaceExhaustionWeight = d.GetDouble("military.peace_exhaustion_weight");
        WhitePeaceWarscore = d.GetInt("military.white_peace_warscore");
        WhitePeaceMonths = d.GetInt("military.white_peace_months");
        WhitePeaceExhaustion = d.GetDouble("military.white_peace_exhaustion");
        AePerShare = d.GetDouble("military.ae_per_share");
        AeNeighbour = d.GetDouble("military.ae_neighbour");
        AeContinent = d.GetDouble("military.ae_continent");
        AeFar = d.GetDouble("military.ae_far");
        AeDecay = d.GetDouble("military.ae_decay");
        AeLegitimacy = d.GetDouble("military.ae_legitimacy");
        NoCauseDecay = d.GetDouble("military.no_cause_decay");
        CallDeclineOpinion = d.GetInt("military.call_decline_opinion");
        CallDeclineDecay = d.GetDouble("military.call_decline_decay");
        WarOpinion = d.GetInt("military.war_opinion");
        WarOpinionDecay = d.GetDouble("military.war_opinion_decay");
        GeneralSkillMax = d.GetInt("military.general_skill_max");
        GeneralCost = d.GetDouble("military.general_cost");
        GeneralCareerYears = d.GetInt("military.general_career_years");
        SpeedMinKm = d.GetDouble("military.speed_min_km");
        PathMaxNodes = d.GetInt("military.path_max_nodes");
        EventLog = d.GetInt("military.event_log");
        BattleLog = d.GetInt("military.battle_log");
        ArmyNames = d.GetStringList("military.army_names").ToArray();
        AiIntervalMonths = d.GetInt("ai_military.interval_months");
        AiRecruitFill = d.GetDouble("ai_military.recruit_fill");
        AiDisbandOver = d.GetDouble("ai_military.disband_over");
        AiStackSize = d.GetInt("ai_military.stack_size");
        AiMinStack = d.GetInt("ai_military.min_stack");
        AiGeneralMinUnits = d.GetInt("ai_military.general_min_units");
        AiWarPowerRatio = d.GetDouble("ai_military.war_power_ratio");
        AiWarOpinion = d.GetInt("ai_military.war_opinion");
        AiWarChance = d.GetDouble("ai_military.war_chance");
        AiWarTargetDecade = d.GetDouble("ai_military.war_target_decade");
        AiWarJustified = d.GetDouble("ai_military.war_justified");
        AiWarJustifiedMinTension = d.GetDouble("ai_military.war_justified_min_tension");
        AiWarClaimJustification = d.GetDouble("ai_military.war_claim_justification");
        AiWarNoCauseJustification = d.GetDouble("ai_military.war_no_cause_justification");
        AiWarTensionMin = d.GetDouble("ai_military.war_tension_min");
        AiWarTensionMax = d.GetDouble("ai_military.war_tension_max");
        AiWarTensionPower = d.GetDouble("ai_military.war_tension_power");
        AiWarHawkFactor = d.GetDouble("ai_military.war_hawk_factor");
        AiWarMinUnits = d.GetInt("ai_military.war_min_units");
        AiWarExhaustionMax = d.GetInt("ai_military.war_exhaustion_max");
        AiWarAllyWeight = d.GetDouble("ai_military.war_ally_weight");
        AiWarSecondAllyWeight = d.GetDouble("ai_military.war_second_ally_weight");
        AiWarNavalWeight = d.GetDouble("ai_military.war_naval_weight");
        AiWarNavalOverseasWeight = d.GetDouble("ai_military.war_naval_overseas_weight");
        AiWarAirWeight = d.GetDouble("ai_military.war_air_weight");
        AiWarNoCauseOpinion = d.GetInt("ai_military.war_no_cause_opinion");
        AiWarNoCauseFactor = d.GetDouble("ai_military.war_no_cause_factor");
        AiWarRivalFactor = d.GetDouble("ai_military.war_rival_factor");
        AiWarAimFactor = d.GetDouble("ai_military.war_aim_factor");
        AiWarClaimFactor = d.GetDouble("ai_military.war_claim_factor");
        AiPeacePressGoalShare = d.GetDouble("ai_military.peace_press_goal_share");
        AiWarTensionRecentYears = d.GetInt("ai_military.war_tension_recent_years");
        AiWarCouncilFactor = d.GetDouble("ai_military.war_council_factor");
        AiCallAcceptOpinion = d.GetDouble("ai_military.call_accept_opinion");
        AiCallOffensiveOpinion = d.GetDouble("ai_military.call_offensive_opinion");
        AiCallOffensiveTargetOpinion = d.GetDouble("ai_military.call_offensive_target_opinion");
        AiOrderDays = d.GetInt("ai_military.order_days");
        AiPeaceOrderDays = d.GetInt("ai_military.peace_order_days");
        AiAttackRatio = d.GetDouble("ai_military.attack_ratio");
        AiFrontDays = d.GetInt("ai_military.front_days");
        AiFrontReady = d.GetDouble("ai_military.front_ready");
        AiFrontMargin = d.GetDouble("ai_military.front_margin");
        AiFrontPushRatio = d.GetDouble("ai_military.front_push_ratio");
        AiFrontObjective = d.GetDouble("ai_military.front_objective");
        AiSearchDepth = d.GetInt("ai_military.search_depth");
        AiSupplyFallback = d.GetDouble("ai_military.supply_fallback");
        AiDefendBorderShare = d.GetDouble("ai_military.defend_border_share");
        AiPeaceMinWarscore = d.GetInt("ai_military.peace_min_warscore");
        AiPeacePressMonths = d.GetInt("ai_military.peace_press_months");
        AiPeacePressWarscore = d.GetDouble("ai_military.peace_press_warscore");
        AiPeacePressExhaustion = d.GetDouble("ai_military.peace_press_exhaustion");
        AiSeparatePeaceExhaustion = d.GetInt("ai_military.separate_peace_exhaustion");
        NavalBudgetShare = d.GetDouble("naval.budget_share");
        NavalShipUpkeep = d.GetDouble("naval.ship_upkeep");
        NavalRepairHome = d.GetDouble("naval.repair_home");
        NavalRepairAway = d.GetDouble("naval.repair_away");
        NavalBuildDaysFactor = d.GetDouble("naval.build_days_factor");
        NavalBattleRounds = d.GetInt("naval.battle_rounds");
        NavalDamage = d.GetDouble("naval.damage");
        NavalDiceSpread = d.GetDouble("naval.dice_spread");
        NavalSubEvasion = d.GetDouble("naval.sub_evasion");
        NavalAirWeight = d.GetDouble("naval.air_weight");
        NavalRetreatRatio = d.GetDouble("naval.retreat_ratio");
        NavalSinkStrength = d.GetDouble("naval.sink_strength");
        NavalSinkScore = d.GetDouble("naval.sink_score");
        NavalScoreMax = d.GetInt("naval.score_max");
        NavalBlockadeMinPower = d.GetDouble("naval.blockade_min_power");
        NavalBlockadeTradeCut = d.GetDouble("naval.blockade_trade_cut");
        NavalBlockadeWarscore = d.GetDouble("naval.blockade_warscore");
        NavalBlockadeWarscoreMax = d.GetInt("naval.blockade_warscore_max");
        NavalBlockadeExhaustion = d.GetDouble("naval.blockade_exhaustion");
        NavalCarrierLandBonus = d.GetDouble("naval.carrier_land_bonus");
        NavalCarrierLandMax = d.GetDouble("naval.carrier_land_max");
        NavalAmphibiousPenalty = d.GetDouble("naval.amphibious_penalty");
        NavalAmphibiousDays = d.GetInt("naval.amphibious_days");
        NavalTransitLoss = d.GetDouble("naval.transit_loss");
        NavalTransportSpeedKm = d.GetDouble("naval.transport_speed_km");
        NavalLandingCandidates = d.GetInt("naval.landing_candidates");
        NavalFleetNames = d.GetStringList("naval.fleet_names").ToArray();
        AiNavalRecruitFill = d.GetDouble("ai_naval.recruit_fill");
        AiNavalDisbandOver = d.GetDouble("ai_naval.disband_over");
        AiNavalOrderDays = d.GetInt("ai_naval.order_days");
        AiNavalFleetSize = d.GetInt("ai_naval.fleet_size");
        AiNavalAttackRatio = d.GetDouble("ai_naval.attack_ratio");
        AiNavalProtectExposure = d.GetDouble("ai_naval.protect_exposure");
        AiNavalOverseasReachKm = d.GetDouble("ai_naval.overseas_reach_km");
        AiNavalOverseasFactor = d.GetDouble("ai_naval.overseas_factor");
        AiNavalLandingUnits = d.GetDouble("ai_naval.landing_units");
        AirBudgetShare = d.GetDouble("air.budget_share");
        AirWingUpkeep = d.GetDouble("air.wing_upkeep");
        AirBuildDaysFactor = d.GetDouble("air.build_days_factor");
        AirWingSize = d.GetInt("air.wing_size");
        AirRepair = d.GetDouble("air.repair");
        AirRebaseKmDay = d.GetDouble("air.rebase_km_day");
        AirRounds = d.GetInt("air.rounds");
        AirDamage = d.GetDouble("air.damage");
        AirDiceSpread = d.GetDouble("air.dice_spread");
        AirAaWeight = d.GetDouble("air.aa_weight");
        AirAaDamage = d.GetDouble("air.aa_damage");
        AirDestroyedStrength = d.GetDouble("air.destroyed_strength");
        AirShotDownScore = d.GetDouble("air.shot_down_score");
        AirSuperiorityBonus = d.GetDouble("air.superiority_bonus");
        AirCasBonus = d.GetDouble("air.cas_bonus");
        AirCasMax = d.GetDouble("air.cas_max");
        AirDroneFloor = d.GetDouble("air.drone_floor");
        AirDroneAttachedAir = d.GetDouble("air.drone_attached_air");
        AirDroneExposed = d.GetDouble("air.drone_exposed");
        AirDroneAloneLoss = d.GetDouble("air.drone_alone_loss");
        AirBombDamage = d.GetDouble("air.bomb_damage");
        AirBombMax = d.GetDouble("air.bomb_max");
        AirBombRecovery = d.GetDouble("air.bomb_recovery");
        AirBombSupply = d.GetDouble("air.bomb_supply");
        AirBombExhaustion = d.GetDouble("air.bomb_exhaustion");
        AirInterdiction = d.GetDouble("air.interdiction");
        AirInterdictionMax = d.GetDouble("air.interdiction_max");
        AirInterdictionAttrition = d.GetDouble("air.interdiction_attrition");
        AirSupplyBonus = d.GetDouble("air.supply_bonus");
        AirSupplyMax = d.GetDouble("air.supply_max");
        AirWingNames = d.GetStringList("air.wing_names").ToArray();
        AiAirRecruitFill = d.GetDouble("ai_air.recruit_fill");
        AiAirDisbandOver = d.GetDouble("ai_air.disband_over");
        AiAirOrderDays = d.GetInt("ai_air.order_days");
        AiAirFrontRegions = d.GetInt("ai_air.front_regions");
        AiAirDronesPerArmy = d.GetInt("ai_air.drones_per_army");
        AiAirBombSuperiority = d.GetDouble("ai_air.bomb_superiority");
        ConflictCommitment = d.GetDouble("conflict.commitment");
        ConflictAirWeight = d.GetDouble("conflict.air_weight");
        ConflictDroneWeight = d.GetDouble("conflict.drone_weight");
        ConflictCasualties = d.GetDouble("conflict.casualties");
        ConflictDiceSpread = d.GetDouble("conflict.dice_spread");
        ConflictScoreStep = d.GetDouble("conflict.score_step");
        ConflictExhaustion = d.GetDouble("conflict.exhaustion");
        ConflictZoneMax = d.GetInt("conflict.zone_max");
        ConflictLegitimacy = d.GetDouble("conflict.legitimacy");
        ConflictOpinion = d.GetDouble("conflict.opinion");
        ConflictOpinionDecay = d.GetDouble("conflict.opinion_decay");
        ConflictMaxMonths = d.GetInt("conflict.max_months");
        ConflictCeasefireYears = d.GetInt("conflict.ceasefire_years");
        ConflictCeasefireScore = d.GetDouble("conflict.ceasefire_score");
        ConflictEscalateLossShare = d.GetDouble("conflict.escalate_loss_share");
        ConflictEscalateScoreCarry = d.GetDouble("conflict.escalate_score_carry");
        AiConflictOpinion = d.GetDouble("ai_conflict.opinion");
        AiConflictChance = d.GetDouble("ai_conflict.chance");
        AiConflictPowerRatio = d.GetDouble("ai_conflict.power_ratio");
        AiConflictEscalateScore = d.GetDouble("ai_conflict.escalate_score");
        AiConflictEscalateChance = d.GetDouble("ai_conflict.escalate_chance");
        AiConflictEscalateMinTension = d.GetDouble("ai_conflict.escalate_min_tension");
        AiConflictCeasefireScore = d.GetDouble("ai_conflict.ceasefire_score");
        AiConflictAcceptScore = d.GetDouble("ai_conflict.accept_score");
        AiConflictAcceptMonths = d.GetInt("ai_conflict.accept_months");
        BrakesRecognitionBase = d.GetDouble("brakes.recognition_base");
        BrakesRecognitionOpinion = d.GetDouble("brakes.recognition_opinion");
        BrakesRecognitionSanctioned = d.GetDouble("brakes.recognition_sanctioned");
        BrakesAnnexationYears = d.GetInt("brakes.annexation_years");
        BrakesSanctionEmbargo = d.GetDouble("brakes.sanction_embargo");
        BrakesSanctionFreeze = d.GetDouble("brakes.sanction_freeze");
        BrakesSanctionBanking = d.GetDouble("brakes.sanction_banking");
        BrakesSanctionReserve = d.GetDouble("brakes.sanction_reserve");
        BrakesSanctionMax = d.GetDouble("brakes.sanction_max");
        BrakesSanctionSelfCost = d.GetDouble("brakes.sanction_self_cost");
        BrakesSanctionSelfMax = d.GetDouble("brakes.sanction_self_max");
        BrakesFreezeTreasury = d.GetDouble("brakes.freeze_treasury");
        BrakesFreezeShareRef = d.GetDouble("brakes.freeze_share_ref");
        BrakesSanctionOpinion = d.GetDouble("brakes.sanction_opinion");
        BrakesSanctionDecay = d.GetDouble("brakes.sanction_decay");
        BrakesCoalitionMin = d.GetInt("brakes.coalition_min");
        BrakesCoalitionOpinion = d.GetDouble("brakes.coalition_opinion");
        BrakesCoalitionDecay = d.GetDouble("brakes.coalition_decay");
        BrakesInsurgencyLegitimacy = d.GetDouble("brakes.insurgency_legitimacy");
        BrakesInsurgencyGrowth = d.GetDouble("brakes.insurgency_growth");
        BrakesInsurgencyDecay = d.GetDouble("brakes.insurgency_decay");
        BrakesInsurgencyIdentity = d.GetDouble("brakes.insurgency_identity");
        BrakesInsurgencyRepression = d.GetDouble("brakes.insurgency_repression");
        BrakesInsurgencySpawn = d.GetDouble("brakes.insurgency_spawn");
        BrakesInsurgencyManpower = d.GetDouble("brakes.insurgency_manpower");
        BrakesInsurgencyManpowerMax = d.GetDouble("brakes.insurgency_manpower_max");
        BrakesCoalitionNames = d.GetStringList("brakes.coalition_names").ToArray();
        AiBrakesIntervalMonths = d.GetInt("ai_brakes.interval_months");
        AiBrakesSanctionOpinion = d.GetDouble("ai_brakes.sanction_opinion");
        AiBrakesFreezeOpinion = d.GetDouble("ai_brakes.freeze_opinion");
        AiBrakesBankingOpinion = d.GetDouble("ai_brakes.banking_opinion");
        AiBrakesSanctionChance = d.GetDouble("ai_brakes.sanction_chance");
        AiBrakesLiftOpinion = d.GetDouble("ai_brakes.lift_opinion");
        AiBrakesSanctionYears = d.GetInt("ai_brakes.sanction_years");
        AiBrakesSanctionMinShare = d.GetDouble("ai_brakes.sanction_min_share");
        AiBrakesCoalitionAggression = d.GetDouble("ai_brakes.coalition_aggression");
        AiBrakesCoalitionLeave = d.GetDouble("ai_brakes.coalition_leave");
        AiBrakesCoalitionTotal = d.GetDouble("ai_brakes.coalition_total");
        AiBrakesWarRiskOpinion = d.GetDouble("ai_brakes.war_risk_opinion");
        AiBrakesWarRisk = d.GetDouble("ai_brakes.war_risk");
        AiBrakesWarRiskFloor = d.GetDouble("ai_brakes.war_risk_floor");
        AiBrakesWarRiskJustified = d.GetDouble("ai_brakes.war_risk_justified");
        AiBrakesWarCoalitionFactor = d.GetDouble("ai_brakes.war_coalition_factor");
    }
}
