// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using MasterPlanner.Core;

namespace MasterPlanner.Core;

public abstract record GatheringCycle;

public sealed record WoodcuttingCycle(int? Health, double? RawDoubleDamage, double? RawInstantCut, double? RawWeakSpot)
    : GatheringCycle
{
    public WoodcuttingRewards? Rewards { get; init; }
    public WoodcuttingOvergrowthGeneration? OvergrowthGeneration { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public WoodcuttingFiniteProfile? FiniteSupplies { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool FiniteSupplyUnavailable { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public double? CutXp { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public WoodcuttingOptimizationProfile? Optimization { get; init; }
}

public sealed record WoodcuttingOptimizationProfile(WoodcuttingCycle Ordinary, IReadOnlyList<WoodcuttingSupply> Options, IReadOnlyList<double> RewardMultipliers);

public sealed record WoodcuttingSupply(string ItemId, long Equipped, double Preservation);
public sealed record WoodcuttingFiniteProfile(IReadOnlyList<WoodcuttingSupply> Supplies, IReadOnlyList<WoodcuttingCycle> Profiles);

public sealed record WoodcuttingRewards(int OvergrowthStacks, IReadOnlyList<GatheringReward> Entries,
    bool HasCompleteRewardTable = true)
{
    public decimal ProjectedOvergrowth { get; init; }
}

public sealed record WoodcuttingOvergrowthGeneration(double Chance, IReadOnlyList<string> Recipients);

public enum GatheringRewardCadence { PrimaryProduct, OnHit, OnCompletion }

public sealed record GatheringReward(string ItemId, GatheringRewardCadence Cadence, int Quantity,
    double Chance, decimal BaseSellValueGp, int? OvergrowthQuantity = 0)
{
    public bool EligibleForDoubling { get; init; } = true;
    public int? NewOvergrowthQuantity { get; init; }
}

public sealed record MiningCycle(double? RawBreakChance, double? RawMinimumProspecting,
    double? RawShatterChance, double? RawExtraProductChance) : GatheringCycle
{
    public MiningRewards? Rewards { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public double? BreakXp { get; init; }
    public MiningSightingsLogs? SightingsLogs { get; init; }
    public double? InitialProspecting { get; init; }
    public string? RewardItemId { get; init; }
    public MiningConsumableLimit? Consumable { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public MiningFiniteProfile? FiniteSupplies { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public MiningOptimizationProfile? Optimization { get; init; }
}

public sealed record MiningRewards(decimal PrimarySellValueGp, IReadOnlyList<GatheringReward> Entries, string? Limitation = null);
public sealed record MiningSightingsLogs(string ItemId, long Equipped, double? Preservation = 0);
public sealed record MiningConsumableLimit(string ItemId, long Equipped, long GuaranteedHits)
{
    public bool ConsumedOnBreak { get; init; }
    public int MaximumSpendPerHit { get; init; } = 1;
    public double? Preservation { get; init; }
    public MiningDepletedStats? Depleted { get; init; }

    internal double CoveredActions(bool noPreservation)
    {
        var preservation = noPreservation ? 0 : Preservation ?? 0;
        return DiscreteRewardStoppingTime.ExpectedActionsBeforeDepletion(Equipped, preservation);
    }
}
public sealed record MiningDepletedStats(double Interval, double BreakXp, int Quantity, double Doubling, MiningCycle Cycle);

public sealed record MiningFiniteSupply(string ItemId, long Equipped, double Preservation, bool OnXp);

public sealed record MiningFiniteProfile(IReadOnlyList<MiningFiniteSupply> Supplies, IReadOnlyList<MiningDepletedStats> Profiles)
{
    public bool Equals(MiningFiniteProfile? other) => other is not null &&
        (ReferenceEquals(Supplies, other.Supplies) || Supplies.SequenceEqual(other.Supplies)) &&
        (ReferenceEquals(Profiles, other.Profiles) || Profiles.SequenceEqual(other.Profiles));

    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var supply in Supplies) hash.Add(supply);
        foreach (var profile in Profiles) hash.Add(profile);
        return hash.ToHashCode();
    }
}

public sealed record HuntingCycle(
    double? RawSurveyInterval,
    (double Minimum, double Maximum)? TrackingInterval,
    (int Minimum, int Maximum)? TrackingSteps,
    double? RawSurveySuccessChance,
    (double Minimum, double Maximum)? TrappingInterval,
    double? RawTrappingSuccessChance,
    double? RawRewardChance,
    string? TrapItemId,
    string? Limitation = null) : GatheringCycle
{
    public bool? IsDiscovered { get; init; }
    public int? JournalLevel { get; init; }
    public double? RawSkipTrackingStepChance { get; init; }
    public double? RawTrappingReattemptChance { get; init; }
    public double? RawConsecutiveFailureBonus { get; init; } = 0;
    public string? ConsecutiveFailureBonusLimitation { get; init; }
    public double? RawTrapPreservation { get; init; } = 0;
    public bool TraplessEnabled { get; init; }
    public HuntingBaitSupply? Bait { get; init; }
    public string? SelectedBaitItemId { get; init; }
    public HuntingJournalForecast? Journal { get; init; }
    public string? JournalLimitation { get; init; }
    public double ActiveNativeBaitModifier { get; init; }
    public double? RawFreshTrappingChance { get; init; }
    public HuntingFiniteProfile? FiniteEquipment { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public HuntingOptimizationProfile? Optimization { get; init; }
    public double? PreparationAward { get; init; }
    internal bool CreditPreparation { get; init; }
    public HuntingRewards? Rewards { get; init; }
    public string? RewardLimitation { get; init; }
}

public sealed record HuntingOptimizationProfile(IReadOnlyList<HuntingFiniteSupply> Options,
    double QuantityFlat, double OrdinaryQuantityPercent, IReadOnlyList<GatheringReward> BaseProducts,
    IReadOnlyList<GatheringReward> BaseFindings);

public sealed record HuntingFiniteSupply(string ItemId, long Equipped, double Preservation);
public sealed record HuntingFinitePhase(double ChanceDelta, double ReattemptDelta, double DoublingDelta, double RareDelta,
    IReadOnlyList<GatheringReward> Products, IReadOnlyList<GatheringReward> Findings);
public sealed record HuntingFiniteProfile(IReadOnlyList<HuntingFiniteSupply> Supplies, IReadOnlyList<HuntingFinitePhase> Profiles);

public sealed record HuntingRewardRates(int Level, double RawDoubling, double RareChance)
{
    public double? RawRareChance { get; init; }
}

public sealed record HuntingRewards(IReadOnlyList<GatheringReward> Products, IReadOnlyList<GatheringReward> Findings,
    HuntingRewardRates Current, double FailureDoubling)
{
    public double? RawRareChance { get; init; }
    public double RareBaseChance { get; init; }
    public bool HasRareSpecies { get; init; }
    public HuntingPotionSupply? Potion { get; init; }
}

public sealed record HuntingPotionSupply(string ItemId, long Equipped, double Preservation,
    IReadOnlyList<GatheringReward> DepletedProducts, IReadOnlyList<GatheringReward> DepletedFindings);

public sealed record HuntingBaitSupply(string ItemId, (double Minimum, double Maximum) BaitedInterval, double IntervalModifier = 0);

public sealed record HuntingJournalForecast(double Experience, int TrackingExperience, int CaptureExperience,
    IReadOnlyList<HuntingJournalTiming> FutureLevels);

public sealed record HuntingJournalTiming(double Experience, (int Minimum, int Maximum) Steps,
    (double Minimum, double Maximum) TrackingInterval, (double Minimum, double Maximum) TrappingInterval,
    (double Minimum, double Maximum)? BaitedInterval, double TrappingChance)
{
    public int Level { get; init; }
    public double? RawFreshTrappingChance { get; init; }
    public HuntingRewardRates? Rewards { get; init; }
}

public sealed record HuntingTrapAcquisition(IReadOnlyList<RecipeRequirement> Prerequisites)
{
    public static HuntingTrapAcquisition? FromRoutes(
        IEnumerable<(bool IsOpen, IReadOnlyList<RecipeRequirement> Prerequisites)> routes)
    {
        IReadOnlyList<RecipeRequirement>? firstSpecificRoute = null;
        foreach (var route in routes)
        {
            if (route.IsOpen)
                return null;
            if (route.Prerequisites.Count > 0)
                firstSpecificRoute ??= route.Prerequisites;
        }
        return new(firstSpecificRoute ?? []);
    }
}

public sealed record FishingCatch(string ItemId, int Weight, int MinimumQuantity, int MaximumQuantity,
    decimal BaseSellValueGp = 0);

public sealed record FishingRates(double? RawMinimumInterval, double? RawMaximumInterval, double? RawFishChance,
    double? RawDoubling, double? RawJunkChance = null, double? RawJunkRerollChance = null)
{
    public IReadOnlyList<GatheringReward>? SpecialRewards { get; init; }
    public double? RawSecondSpecialChance { get; init; }
    public double? RawJunkConversion { get; init; }
}

public sealed record FishingBaitSupply(string ItemId, long Stock, int? MaximumUnitsPerCast = null, FishingRates? UnbaitedRates = null,
    double? Preservation = null)
{
    internal long GuaranteedCasts(long stock) => stock / MaximumUnitsPerCast.GetValueOrDefault(1);

    internal long ExpectedCasts(long stock)
    {
        var funded = GuaranteedCasts(stock);
        if (funded == 0 || Preservation is not (> 0 and <= 1 and var preservation))
            return funded;
        var coverage = DiscreteRewardStoppingTime.ExpectedActionsBeforeDepletion(funded, preservation);
        return coverage >= long.MaxValue ? long.MaxValue : (long)Math.Floor(coverage);
    }
}

public sealed record FishingPotionSupply(string ItemId, long Equipped, double Preservation,
    FishingRates DepletedRates, FishingRates UnbaitedDepletedRates);

public sealed record FishingCycle(FishingRates Rates, IReadOnlyList<FishingCatch> Catches, string? Limitation = null) : GatheringCycle
{
    public string? PriorityItemId { get; init; }
    public FishingBaitSupply? Bait { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public FishingPotionSupply? Potion { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public FishingOptimizationProfile? Optimization { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public double? XpPerCast { get; init; }
    public decimal? JunkSellValueGp { get; init; }
}

public sealed record GatheringSourceIdentity(string? SkillId, string SkillName, string ActivityName);

public sealed record GatheringActivitySnapshot(
    string ActivityId,
    string ItemId,
    bool IsAvailable,
    double? RawHitInterval,
    int? EffectiveYield,
    int? DoublableYield,
    double? RawDoubling,
    GatheringCycle? Cycle,
    string? ExpectedYieldLimitation = null)
{
    public GatheringSourceIdentity? Identity { get; init; }
    public bool HasLiveWrapper { get; init; } = true;
    public bool IsQuestOnly { get; init; }
    public bool IsHidden { get; init; }
    public bool IsIncidental { get; init; }
    public bool IsObjectiveOnly { get; init; }
    public bool IsAlternateHuntingSetup { get; init; }
    internal HuntingProgressionForecaster.Scratch? HuntingScratch { get; init; }
    public bool UsesBaseStats { get; init; }
    public IReadOnlyList<RecipeRequirement> Prerequisites { get; init; } = [];
    public HuntingTrapAcquisition? TrapAcquisition { get; init; }
    public string? TimingLimitation { get; init; }
    public FishingTrainingMethod? FishingTraining { get; init; }
}

public sealed record FishingTrainingMethod(string ActivityId, double CurrentXp, double CapXp, double UnlockXp,
    double XpPerCast, double MillisecondsPerCast)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ProductionChainCalculator.FishingLevelPotion? Potion { get; init; }
}

public sealed record MiningRewardPhases(string ItemId, TimeSpan Equipped, TimeSpan AfterDepletion);

public sealed record HuntingAcquisitionSetup(bool Trapless, string? TrapId, string? BaitId);

public sealed record GatheringActivityEstimate(string ActivityId, long? CyclesRequired)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool ThievingLethalRisk { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ThievingTraining.HealingRequirement? ThievingHealing { get; init; }
    public bool HasHuntingPreparation { get; init; }
    public bool HuntingPreparationPartial { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public HuntingAcquisitionSetup? HuntingSetup { get; init; }
    public GatheringSourceIdentity? Identity { get; init; }
    public MiningRewardPhases? MiningPhases { get; init; }
    public bool UsesHuntingBait { get; init; }
    public bool IsApproximate { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public AgilitySupplyResult? AgilitySupplies { get; init; }
    public bool AgilityLethalRisk { get; init; }
    public IReadOnlyList<AgilityProgressionBatch>? AgilityTraining { get; init; }
    public double? AgilityPaidEntries { get; init; }
    public AgilityTicketBudget? AgilityTicketBudget { get; init; }
}

public sealed record GatheringObjectiveTarget(string SkillId, string ActivityId, long Remaining)
{
    public bool RequireFailureFreeCapture { get; init; }
    public string? RequiredHuntingBaitId { get; init; }
    public bool BudgetSelectedHuntingBait { get; init; }
    public bool CountWoodcuttingDamage { get; init; }
    public bool CountGoldValue { get; init; }
    public bool AcquisitionOnly { get; init; }
}
