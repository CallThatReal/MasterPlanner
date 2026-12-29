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
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public FiremakingSupplySnapshot? FiremakingSupply { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public double? FiremakingXp { get; init; }
    public bool SkipOnEachStep { get; init; }
    public ProductionChainCalculator.SmithingStepSupply? SmithingSupply { get; init; }
    public SmithingScarstoneSupply? SmithingScarstone { get; init; }
    public SmithingOptimizationProfile? SmithingOptimization { get; init; }
    public RuneOutputSupply? RuneSupply { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public RuneOutputSupply? RuneToolSupply { get; init; }
    public string? ConsumableTimingLimitation { get; init; }
    public CookingOutcomeSnapshot? Cooking { get; init; }
    public HerbloreBrewingSnapshot? Herblore { get; init; }
    public HerblorePotionSupply? HerbloreSupply { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public HerbloreCatalystSupply? HerbloreCatalyst { get; init; }
}

public sealed record SmithingScarstoneSupply(long Quantity, double Preservation, double OrdinaryInterval,
    double AssistedInterval, double DoublingBonus, double OrdinaryXp, double AssistedXp)
{
    public const string ItemId = "MelvorBase:ResonatingScarstone";
    public string SupplyId { get; init; } = ItemId;
    public bool ConsumesOnRecipe { get; init; } = true;
    internal double EffectivePreservation => ConsumesOnRecipe ? Preservation : 1;
}

public sealed record SmithingOptimizationProfile(IReadOnlyList<ProductionChainCalculator.SmithingStepSupply> Potions,
    SmithingScarstoneSupply? Scarstone)
{
    public IReadOnlyList<SmithingScarstoneSupply> Chisels { get; init; } = [];
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public FiremakingOptimizationSnapshot? Firemaking { get; init; }
    public bool Crafting { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Runecrafting { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public RuneOutputSupply? RuneTool { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Herblore { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<HerbloreCatalystOption>? Catalysts { get; init; }
}

public sealed record HerblorePotionSupply(string Id, int Quantity, double Preservation,
    RecipeProduct OrdinaryProduct, double OrdinaryDoubling, double OrdinaryPreparingInterval);

public sealed record HerbloreCatalystSupply(string Id, int Quantity, double Preservation, double TriggerChance,
    double DoublingBonus, double IngredientPreservationBonus, double OrdinaryHeatingInterval, double OrdinaryStirringInterval);

public sealed record HerblorePotionOption(int BoostedQuantity, double PreparingInterval);
public sealed record HerbloreCatalystOption(HerbloreCatalystSupply Supply, double HeatingInterval, double StirringInterval);

public sealed record RuneOutputSupply(string Id, long Quantity, double Preservation, RecipeProduct OrdinaryProduct, int BoostedQuantity)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<RecipeProduct>? OrdinaryProducts { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<RecipeProduct>? BoostedProducts { get; init; }
    public double DoublingBonus { get; init; }
    public bool ConsumesOnRecipe { get; init; } = true;
}
