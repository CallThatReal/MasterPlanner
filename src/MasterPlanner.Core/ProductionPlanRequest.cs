// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

using MasterPlanner.Core;

namespace MasterPlanner.Core;

public enum ProductionTargetUnit { Items, CompletedCrafts, CreditedSteps, SingleProductItems, AggregateProductItems }
public enum CalculationModel { Expected, Conservative, NoPreservation, NoPreservationOrDoubling }
public enum UpgradeRouteKind { Recipe, Gathering, Shop, Upgrade, Passive, Combat }

public sealed record UpgradeRoute(UpgradeRouteKind Kind, string Id, string Name, string? Location, bool Locked)
{
    public string Key => $"{Kind}:{Id}";
}

public sealed record UpgradeRouteSelection(Func<string, IReadOnlyList<UpgradeRoute>> CombatSources,
    Func<string, string?> RetainedRoute);

public sealed record SacrificialAnvilValue(decimal RemainingGp, long BaseSellValue);

public sealed record ProductionTarget
{
    public ProductionTarget(string itemId, long quantity)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(itemId);
        ArgumentOutOfRangeException.ThrowIfNegative(quantity);
        ItemId = itemId;
        Quantity = quantity;
    }

    public string ItemId { get; }

    /// <summary>Remaining objective units. Existing stock can cover production inputs.</summary>
    public long Quantity { get; }

    public ProductionTargetUnit Unit { get; init; }

    /// <summary>For skill-specific objectives, only the final production step is restricted.</summary>
    public string? SourceSkillId { get; init; }

    /// <summary>When specified, the final step must use this recipe.</summary>
    public string? SourceRecipeId { get; init; }
    public string? ItemUpgradeId { get; init; }
    public SacrificialAnvilValue? SacrificialAnvil { get; init; }

    public static ProductionTarget? FromItemValue(string itemId, double current, double required, long unitValue,
        string skillId, string recipeId)
    {
        if (!double.IsFinite(current) || !double.IsFinite(required) || current < 0 || required < 0 || unitValue <= 0)
            return null;
        var quantity = Math.Ceiling(Math.Max(0, required - current) / unitValue);
        return quantity < (double)long.MaxValue ? new ProductionTarget(itemId, (long)quantity)
        {
            Unit = ProductionTargetUnit.SingleProductItems, SourceSkillId = skillId, SourceRecipeId = recipeId
        } : null;
    }
}

public sealed class ProductionInventory
{
    private readonly IReadOnlyDictionary<string, long>? _itemBalances;
    private readonly IReadOnlyDictionary<string, long>? _currencyBalances;

    public ProductionInventory(BankSnapshot? bank, IReadOnlyDictionary<string, long>? currencyBalances = null,
        IReadOnlyDictionary<string, long>? itemBalances = null)
    {
        Bank = bank;
        if (itemBalances is not null)
            _itemBalances = new ReadOnlyDictionary<string, long>(
                new Dictionary<string, long>(itemBalances, StringComparer.Ordinal));
        if (currencyBalances is not null)
            _currencyBalances = new ReadOnlyDictionary<string, long>(
                new Dictionary<string, long>(currencyBalances, StringComparer.Ordinal));
    }

    public BankSnapshot? Bank { get; }

    /// <summary>Native balances include explicit zeros for registered items. Missing entries are unknown.</summary>
    public long? GetItemQuantity(string itemId)
    {
        if (_itemBalances is null)
            return Bank?.GetQuantity(itemId);

        return _itemBalances.TryGetValue(itemId, out var quantity) ? quantity : null;
    }

    /// <summary>A supplied wallet is complete. A missing wallet leaves balances unknown.</summary>
    public long? GetCurrencyQuantity(string currencyId) =>
        _currencyBalances is null ? null : _currencyBalances.GetValueOrDefault(currencyId);

    internal bool MatchesCapturedBalances(Func<string, long?> readItem, Func<string, long?> readCurrency, bool useBankedItems)
    {
        // Native planner captures include both positive quantities and explicit zero balances
        // for the dependency closure, including materials used only by losing candidates.
        return (!useBankedItems || _itemBalances is null || _itemBalances.All(entry => readItem(entry.Key) == entry.Value)) &&
            (_currencyBalances is null || _currencyBalances.All(entry => readCurrency(entry.Key) == entry.Value));
    }
}

public sealed record SmithingRankingStock(ProductionInventory Inventory,
    IReadOnlyList<(string Id, int Quantity, double? Preservation)> Equipped)
{
    public bool IsCurrent(IReadOnlyList<(string Id, int Quantity, double? Preservation)> equipped,
        Func<string, long?> readItem, Func<string, long?> readCurrency, bool useBankedItems = true) =>
        Equipped.SequenceEqual(equipped) && Inventory.MatchesCapturedBalances(readItem, readCurrency, useBankedItems);
}

public sealed class ProductionPlanRequest
{
    public ProductionPlanRequest(ProductionTarget target, ProductionInventory inventory,
        IEnumerable<EffectiveArtisanRecipeSnapshot>? recipes, IEnumerable<ArtisanRecipeSnapshot>? recipeDefinitions = null,
        IEnumerable<GatheringActivitySnapshot>? gatheringActivities = null,
        IReadOnlyDictionary<string, string>? passiveSources = null,
        IEnumerable<ShopPurchaseSnapshot>? shopPurchases = null, UpgradeRouteSelection? upgradeRoutes = null,
        IReadOnlyDictionary<string, string>? accessibleUntimedSources = null)
    {
        Target = target;
        Inventory = inventory;
        Recipes = recipes is null ? null : Array.AsReadOnly(recipes.ToArray());
        RecipeDefinitions = recipeDefinitions is null ? null : Array.AsReadOnly(recipeDefinitions.ToArray());
        GatheringSources = gatheringActivities?.Where(activity => !activity.IsObjectiveOnly && !activity.IsQuestOnly).OrderBy(activity => activity.IsIncidental)
            .ThenBy(activity => activity.ActivityId, StringComparer.Ordinal)
            .ThenBy(activity => activity.Identity?.SkillId, StringComparer.Ordinal)
            .ToLookup(activity => activity.ItemId, StringComparer.Ordinal);
        PassiveSources = new ReadOnlyDictionary<string, string>(passiveSources is null
            ? new Dictionary<string, string>(StringComparer.Ordinal)
            : new Dictionary<string, string>(passiveSources, StringComparer.Ordinal));
        ShopPurchases = (shopPurchases ?? []).OrderBy(purchase => purchase.PurchaseId, StringComparer.Ordinal)
            .SelectMany(purchase => purchase.Products.Where(product => product.Quantity > 0)
                .Select(product => product.ItemId).Distinct(StringComparer.Ordinal)
                .Select(itemId => (ItemId: itemId, Purchase: purchase)))
            .ToLookup(entry => entry.ItemId, entry => entry.Purchase, StringComparer.Ordinal);
        UpgradeRoutes = upgradeRoutes;
        AccessibleUntimedSources = new ReadOnlyDictionary<string, string>(accessibleUntimedSources is null
            ? new Dictionary<string, string>(StringComparer.Ordinal)
            : new Dictionary<string, string>(accessibleUntimedSources, StringComparer.Ordinal));
    }

    public ProductionTarget Target { get; }
    public ProductionInventory Inventory { get; }

    /// <summary>Assume full effective ingredient consumption while retaining other expected modifiers.</summary>
    public bool NoPreservation { get; init; }
    /// <summary>The player's model. Internal acquisition checks can use null for the mean forecast.</summary>
    public CalculationModel? Model { get; init; }
    public IReadOnlyList<FishingTrainingMethod> FishingUnlockTraining { get; init; } = [];
    public FarmingHerbSnapshot? FarmingHerbs { get; init; }
    internal Action<int, int, int>? CookingOptimizationMeasured { get; init; }
    internal Action<int, int>? CookingGatheringMeasured { get; init; }
    internal Action<int, int>? CookingHuntingMemoMeasured { get; init; }
    internal Action<int>? CookingPreparationReused { get; init; }
    internal bool UsesFullInputCosts => NoPreservation || Model is CalculationModel.NoPreservation or CalculationModel.NoPreservationOrDoubling;
    internal bool ExcludesDoubling => Model == CalculationModel.NoPreservationOrDoubling;

    /// <summary>Effective costs, outputs and modifiers retain the raw units of the capture.</summary>
    public IReadOnlyList<EffectiveArtisanRecipeSnapshot>? Recipes { get; }

    /// <summary>Definitions supply availability and identify recipes without effective stats.</summary>
    public IReadOnlyList<ArtisanRecipeSnapshot>? RecipeDefinitions { get; }

    /// <summary>Sources indexed by item ID, with dedicated activities ordered before incidental rewards.</summary>
    public ILookup<string, GatheringActivitySnapshot>? GatheringSources { get; }

    public IReadOnlyDictionary<string, string> PassiveSources { get; }
    public IReadOnlyDictionary<string, string> AccessibleUntimedSources { get; }

    public ILookup<string, ShopPurchaseSnapshot> ShopPurchases { get; }
    internal UpgradeRouteSelection? UpgradeRoutes { get; }
}
