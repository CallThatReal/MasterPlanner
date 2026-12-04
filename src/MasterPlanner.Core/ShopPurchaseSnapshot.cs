// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Collections.Generic;
using MasterPlanner.Core;

namespace MasterPlanner.Core;

/// <summary>Quantities and costs for one fixed transaction, either a shop purchase or an item upgrade.</summary>
public sealed record ShopPurchaseSnapshot(string PurchaseId, string Name, string? Section,
    IReadOnlyList<RecipeItemIngredient> Products, IReadOnlyList<RecipeItemIngredient> ItemCosts,
    IReadOnlyList<RecipeCurrencyIngredient> CurrencyCosts, bool IsUnlocked,
    long? RemainingPurchases = null)
{
    public IReadOnlyList<RecipeRequirement> Prerequisites { get; init; } = [];
    public bool IsItemUpgrade { get; init; }
}

public sealed record ShopPurchaseEstimate(string PurchaseId, string Name, string? Section, long? Batches, bool IsPack = false)
{
    public decimal? GoldCost { get; init; }
    public bool IsCombined { get; init; }
}
