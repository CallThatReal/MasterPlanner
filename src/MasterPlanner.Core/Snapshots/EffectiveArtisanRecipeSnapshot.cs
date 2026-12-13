// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Collections.Generic;

namespace MasterPlanner.Core;

public sealed record EffectiveArtisanRecipeSnapshot(
    string EntityId,
    string RecipeId,
    bool IsSelected,
    bool IsRunning,
    EffectiveArtisanRecipeStats? Stats);

public sealed record CookingOutcomeSnapshot(double? RawSuccessChance, double? RawPreservationOnFailure)
{
    public CookingOptimizationProfile? Optimization { get; init; }
}

public sealed record CookingOptimizationProfile(double OrdinaryProficiency, double Difficulty,
    IReadOnlyList<ProductionChainCalculator.CookingSupply> Options);

public sealed record HerbloreBrewingSnapshot(int? BottlesPerBatch, double? RawPreparingInterval,
    double? RawHeatingInterval, double? RawStirringInterval, double? RawBottlingInterval);

public sealed record EffectiveArtisanRecipeStats(
    IReadOnlyList<RecipeItemIngredient>? ItemCosts,
    IReadOnlyList<RecipeCurrencyIngredient>? CurrencyCosts,
    IReadOnlyList<RecipeProduct>? Products,
    double? RawInterval,
    int? Steps,
    double? RawDoubling,
    double? RawPreservation,
    double? RawStepSkipping)
{
    public bool SkipOnEachStep { get; init; }
    public ProductionChainCalculator.SmithingStepSupply? SmithingSupply { get; init; }
    public RuneOutputSupply? RuneSupply { get; init; }
    public string? ConsumableTimingLimitation { get; init; }
    public CookingOutcomeSnapshot? Cooking { get; init; }
    public HerbloreBrewingSnapshot? Herblore { get; init; }
    public HerblorePotionSupply? HerbloreSupply { get; init; }
}

public sealed record HerblorePotionSupply(string Id, int Quantity, double Preservation,
    RecipeProduct OrdinaryProduct, double OrdinaryDoubling, double OrdinaryPreparingInterval);

public sealed record RuneOutputSupply(string Id, long Quantity, double Preservation, RecipeProduct OrdinaryProduct, int BoostedQuantity);
