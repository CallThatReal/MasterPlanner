// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using MasterPlanner.Core;

namespace MasterPlanner.Core;

/// <summary>Shortage is measured after stock allocation, before this node's crafts.
/// Unresolved quantity excludes projected crafts, so dependencies can still contain external shortages.</summary>
public sealed record ProductionChainNode(
    ProductionMaterialKind Kind,
    string Id,
    decimal? RequiredQuantity,
    decimal? InventoryUsed,
    decimal ProjectedSurplusUsed,
    decimal? ShortageQuantity,
    decimal? UnresolvedQuantity,
    string? RecipeId,
    long? CraftsRequired,
    IReadOnlyList<ProductionOutputEstimate>? Outputs,
    TimeSpan? ProductionDuration,
    TimeSpan? PreparationDuration,
    TimeSpan? TotalDuration,
    IReadOnlyList<ProductionChainNode>? Ingredients,
    IReadOnlyList<ProductionDataGap> DataGaps)
{
    /// <summary>Remaining inventory and projected surplus before this dependency's allocation.</summary>
    public decimal? AvailableStock { get; init; }
    public decimal? StartingStock { get; init; }
    internal decimal? ExpectedCrafts { get; init; }
    public GatheringActivityEstimate? Gathering { get; init; }
    public FarmingHerbEstimate? FarmingHerbs { get; init; }
    public TimeSpan? ScheduledPreparation { get; init; }
    internal FarmingHerbSchedule.Work? PreparationWork { get; init; }
    public MiningLogEstimate? MiningLogs { get; init; }
    public MiningLogEstimate? Lockpicks { get; init; }
    public bool EquippedConsumable { get; init; }
    public long? AgilityStartingCost { get; init; }
    public bool ManualCookingSupply { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool ManualFishingBait { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool ManualThievingFood { get; init; }
    public long CookingEquipped { get; init; }
    public string? CookingMaterialConfidenceNote { get; init; }
    public BrewingEstimate? Brewing { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public HerbloreConsumablePhase? BrewingSupply { get; init; }
    public ShopPurchaseEstimate? ShopPurchase { get; init; }
    public long? UpgradeBatches { get; init; }
    public string? DependencyPath { get; init; }
    public UpgradeRoute? SelectedRoute { get; init; }
    public IReadOnlyList<UpgradeRoute>? AcquisitionRoutes { get; init; }
    internal bool HasManualRoute { get; init; }
    public string? PassiveAcquisitionSource { get; init; }
    public string? UntimedAcquisitionSource { get; init; }
    public bool IsLocked { get; init; }
    public TimeSpan? UnlockDuration { get; init; }
    public string? UnlockTimingExclusion { get; init; }
    public string? SmithingPotionTiming { get; init; }
    internal double? SmithingPreparationXp { get; init; }
    internal double? MiningPreparationXp { get; init; }
    internal double? WoodcuttingPreparationXp { get; init; }
    internal double? FishingPreparationXp { get; init; }
    internal double? ThievingPreparationXp { get; init; }
    internal double? CookingExpectedSuccesses { get; init; }
    public bool IsAcquisitionBlocked { get; init; }
    public bool UsesBaseStats { get; init; }
    public bool HasConfidenceFallback { get; init; }
    public bool HasProductionConfidenceFallback { get; init; }
    public bool IsGoldFundingShortage { get; init; }
    public IReadOnlyList<RecipeRequirement> Prerequisites { get; init; } = [];
    internal bool HasPreservableCosts { get; init; }
    public bool CanUsePreservation => HasPreservableCosts || Ingredients?.Any(child => child.CanUsePreservation) == true;
    public bool HasProductionEstimate => CraftsRequired > 0 || Gathering?.CyclesRequired > 0 || FarmingHerbs is not null ||
        Ingredients?.Any(child => child.HasProductionEstimate) == true;
}

public sealed record MiningLogEstimate(long Required, long Equipped, long? Bank)
{
    public long EquippedUsed => Math.Min(Required, Equipped);
    public long BankUsed => Math.Min(Required - EquippedUsed, Bank.GetValueOrDefault());
    public long? Shortage => Bank.HasValue || Required == EquippedUsed ? Required - EquippedUsed - BankUsed : null;
    public bool NeedsExternalSupply => Shortage != 0;
    public bool RequiresManualReplenishment => Required > EquippedUsed;
}

public sealed record ProductionChainEstimates(ProductionChainNode Expected, ProductionChainNode Conservative);
