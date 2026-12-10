// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.Equipment;
using GamesByMalcs.Melvor2.Components.MasteryGuild;
using GamesByMalcs.Melvor2.Components.Toolbelt;
using GamesByMalcs.Melvor2.Core;
using GamesByMalcs.Melvor2.Data.Items;
using GamesByMalcs.Melvor2.Entities.Astrology;
using GamesByMalcs.Melvor2.Entities.Farming;
using GamesByMalcs.Melvor2.Entities.Shop;
using GamesByMalcs.Melvor2.Stats.Nodes;
using MasterPlanner.Core;
using MasterPlanner.GameIntegration;

namespace MasterPlanner;

internal static class FarmingHerbReader
{
    private const string Herbs = "MelvorBase:Herbs";

    public static FarmingHerbSnapshot? Read(Game game)
    {
        if (!game.Entities.TryGetObjectById("MelvorBase:Farming", out var entity) || entity is not FarmingEntity farming)
            return null;

        var plots = farming.Passive.ActivePlots.Values.Where(plot => plot.IsPurchased && plot.Plot.Category.Id == Herbs).ToArray();
        var recipes = farming.Passive.Config.Recipes.Where(IsOrdinaryHerb).ToArray();
        var patches = plots.Select(plot => ReadPatch(plot, recipes) with
        {
            SelectedCompostItemId = plot.Plot.Category.CanCompost ? plot.SelectedCompost?.Id : null,
            AppliedCompostItemId = plot.CurrentCompost?.Item.Id,
            IsWatered = plot.IsWatered
        }).ToArray();
        var profiles = recipes.Select(recipe => (Recipe: recipe,
                Requirements: ArtisanRecipeReader.ReadRequirements(recipe.Requirements, recipe.DisplayRequirements,
                    recipe.Category.Requirements, recipe.Category.DisplayRequirements))).ToArray();
        var locked = profiles.GroupBy(row => row.Recipe.Product.Item.Id, StringComparer.Ordinal)
            .Where(group => group.All(row => row.Requirements?.AreMet == false))
            .ToDictionary(group => group.Key, group => (IReadOnlyList<RecipeRequirement>)group
                .SelectMany(row => row.Requirements!.GetUnmetConditions()).Distinct().ToArray(), StringComparer.Ordinal);
        var plantings = from plot in plots
                        where plot.Plot.Requirements?.AreMet != false && plot.Plot.DisplayRequirements?.AreMet != false &&
                            !ArtisanRecipeReader.HasQuestRequirements(plot.Plot.Requirements, plot.Plot.DisplayRequirements)
                        from profile in profiles
                        let recipe = profile.Recipe
                        where CanReadConditionalProfile(profile.Requirements) &&
                            !ArtisanRecipeReader.HasQuestRequirements(recipe.Requirements, recipe.DisplayRequirements,
                                recipe.Category.Requirements, recipe.Category.DisplayRequirements)
                        select ReadPlanting(plot, recipe);
        return new(patches, plantings.OfType<FarmingHerbPlanting>().ToArray())
        {
            UnmetPlantingRequirements = locked,
            SeedItems = recipes.Select(recipe => recipe.Ingredients.Items[0].Item.Id).Distinct(StringComparer.Ordinal).ToArray()
        };
    }

    private static bool CanReadConditionalProfile(RecipeRequirementGroup? requirements)
    {
        if (requirements?.AreMet != false)
            return true;
        var unmet = requirements.GetUnmetConditions().ToArray();
        return unmet.Length > 0 && unmet.All(gate => gate.SkillId == "MelvorBase:Farming" &&
            gate.ConjunctiveMinimumLevel is > 0);
    }

    private static bool IsOrdinaryHerb(FarmingRecipe recipe) => recipe.Category?.Id == Herbs &&
        recipe.Id.StartsWith("MelvorBase:", StringComparison.Ordinal) && recipe.Regrows == 0 &&
        recipe.Ingredients.Items is [{ Quantity: > 0 }] && recipe.Ingredients.Currencies.Count == 0;

    private static FarmingHerbPatch ReadPatch(ActiveFarmingPlot plot, FarmingRecipe[] recipes)
    {
        var id = plot.Plot.Id;
        var state = plot.State;
        if (state.CanPlant)
            return new(id, true);
        // A newly growing native crop reports -1 remaining regrows until harvest readiness.
        if (plot.PlantedRecipe is not { Regrows: 0 } crop || !recipes.Contains(crop.Recipe) || state.RegrowsRemaining > 0)
            return new(id, false);
        if (plot.CanHarvest && plot.ReadyToHarvestProduct is { Quantity: > 0 } ready)
            return new(id, false, ready.Item.Id, ready.Quantity) { CanHarvestToRelease = true };
        if (state.Timer is { TicksLeft: >= 0 } timer)
            return new(id, false, crop.Recipe.Product.Item.Id, ReadLot(plot, crop.Recipe, crop.Stats, planted: true),
                TimeSpan.FromMilliseconds(timer.TicksLeft * Constants.TickInterval)) { CanHarvestToRelease = true };
        return new(id, false);
    }

    private static FarmingHerbPlanting? ReadPlanting(ActiveFarmingPlot plot, FarmingRecipe recipe)
    {
        var category = plot.Plot.Category;
        var selected = category.CanCompost ? plot.SelectedCompost : null;
        var compost = selected?.Capabilities.TryGet<CompostCapability>(out var capability) == true
            ? capability?.CompostModifierTemplate?.CreateModifiers(plot.Plot) : null;
        var water = category.CanWater ? category.WateringModifierTemplate?.CreateModifiers(plot.Plot) : null;
        if (selected is not null && compost is null || category.CanWater && water is null)
            return null;
        var modifiers = (compost?.Component ?? []).Concat(water?.Component ?? []).ToArray();
        if (modifiers.Any(modifier => modifier.Stat.Name != "PercentXPGained" &&
            (modifier.Condition is not null || modifier.Scaling is not null || modifier.FromContext is not null ||
             !double.IsFinite(modifier.Value) || modifier.Stat.Name is not ("FlatDiseaseProtection" or "FlatPestProtection" or
                 "FlatProductQuantity" or "PercentProductQuantity" or "FlatInterval" or "PercentInterval"))))
            return null;
        double Bonus(string name) => modifiers.Where(modifier => modifier.Stat.Name == name).Sum(modifier => modifier.Value);

        var stats = plot.CreateStats(recipe);
        try
        {
            if (stats.Regrows?.Value != 0 ||
                ReadLot(plot, recipe, stats, planted: false, Bonus) is not (> 0 and var lot) ||
                ReadModifier(stats.FlatInterval, plot, planted: false, beneficialWhenPositive: false) is not { } flat ||
                ReadModifier(stats.PercentInterval, plot, planted: false, beneficialWhenPositive: false) is not { } percent ||
                ReadModifier(stats.PercentIngredientCost, plot, planted: false, beneficialWhenPositive: false) is not { } costModifier)
                return null;
            var seed = recipe.Ingredients.Items[0];
            var cost = FarmingHerbSchedule.FullSeedCost(seed.Quantity, costModifier);
            var growth = FarmingHerbSchedule.GrowthDuration(recipe.BaseInterval, flat + Bonus("FlatInterval"),
                percent + Bonus("PercentInterval"), Constants.TickInterval);
            return cost > 0 && growth is { } duration
                ? new(plot.Plot.Id, recipe.Product.Item.Id, seed.Item.Id, cost, lot, duration)
                { CompostItemId = selected?.Id, Watered = water is not null } : null;
        }
        finally
        {
            stats.Destroy();
        }
    }

    private static int ReadLot(ActiveFarmingPlot plot, FarmingRecipe recipe, FarmingActionStats? stats, bool planted,
        Func<string, double>? bonus = null)
    {
        if (stats?.DiseaseValue?.Value is not { } disease || stats.PestValue?.Value is not { } pest ||
            ReadModifier(stats.FlatProductQuantity, plot, planted) is not { } flat ||
            ReadModifier(stats.PercentProductQuantity, plot, planted) is not { } percent ||
            ReadModifier(stats.FlatDiseaseProtection, plot, planted) is not { } diseaseProtection ||
            ReadModifier(stats.FlatPestProtection, plot, planted) is not { } pestProtection)
            return 0;
        return FarmingHerbSchedule.UndoubledLot(recipe.Product.Quantity, flat + (bonus?.Invoke("FlatProductQuantity") ?? 0),
            percent + (bonus?.Invoke("PercentProductQuantity") ?? 0), disease, pest,
            diseaseProtection + (bonus?.Invoke("FlatDiseaseProtection") ?? 0), pestProtection + (bonus?.Invoke("FlatPestProtection") ?? 0));
    }

    private static double? ReadModifier(ModifierStatNodes? stat, ActiveFarmingPlot plot, bool planted,
        bool beneficialWhenPositive = true)
    {
        if (stat?.Sources?.Value is not { } sources || stat.Total?.Value is not { } total ||
            !double.IsFinite(total) || Math.Abs(total - sources.Sum(source => source.Value)) > 1e-8)
            return null;
        return sources.Where(source => planted || !(source.Source is FarmingPlot ||
                source.Source is Item applied && applied.Capabilities.Contains<CompostCapability>()))
            .Where(source => (beneficialWhenPositive ? source.Value <= 0 : source.Value >= 0) ||
            source.Source switch
            {
                FarmingPlot patch => planted && ReferenceEquals(patch, plot.Plot) &&
                    plot.WateringBonuses?.Component.Any(value => ReferenceEquals(value, source.BaseValue)) == true,
                FarmingRecipe => false,
                Item item when item.Capabilities.Contains<CompostCapability>() =>
                    planted && ReferenceEquals(item, plot.CurrentCompost?.Item) &&
                    plot.CurrentCompost?.Item2.Component.Any(value => ReferenceEquals(value, source.BaseValue)) == true,
                Item item => !item.Capabilities.TryGet<ToolbeltCapability>(out var tool) || tool is null ||
                    !tool.CanEquipQuantity && tool.ConsumesOn?.Count is null or 0,
                MasteryGuildBonus or ShopPurchase or AstrologyConstellation or AstrologyStarNode or EquipmentSetBonus => true,
                _ => false
            }).Sum(source => source.Value);
    }
}
