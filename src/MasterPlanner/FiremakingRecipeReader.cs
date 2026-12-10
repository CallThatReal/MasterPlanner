// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Core;
using GamesByMalcs.Melvor2.Entities.Firemaking;
using MasterPlanner.Core;
using MasterPlanner.GameIntegration;

namespace MasterPlanner;

internal static class FiremakingRecipeReader
{
    public static IEnumerable<FiremakingRecipe> OrdinaryRecipes(FiremakingActionComponent action) =>
        action.Config.Recipes.Where(recipe => recipe.Category?.Id == "MelvorBase:Logs" &&
            recipe.Ingredients.Items.Count == 1 && recipe.Ingredients.Currencies.Count == 0 && recipe.CurrencyReward is null &&
            !ArtisanRecipeReader.HasQuestRequirements(recipe));

    internal static IEnumerable<FiremakingRecipe> LevelRecipes(FiremakingActionComponent action) =>
        action.Config.Recipes.Where(recipe => (recipe.Category?.Id is "MelvorBase:Logs" or "MelvorBase:Lanterns" or "MelvorBase:Prayer") &&
            recipe.BaseExperience > 0 && recipe.Ingredients.Items.Count == 1 && recipe.Ingredients.Currencies.Count == 0 &&
            !ArtisanRecipeReader.HasQuestRequirements(recipe));

    public static IEnumerable<(ArtisanRecipeSnapshot Definition, EffectiveArtisanRecipeSnapshot Effective)> Read(Game game)
    {
        foreach (var skill in game.Entities.GetAllObjects().OfType<FiremakingEntity>())
        {
            var action = skill.Action;
            var selected = action.SelectedRecipe;
            var running = action.IsStarted ? action.CreatingRecipe : null;
            foreach (var recipe in OrdinaryRecipes(action))
            {
                var definition = new ArtisanRecipeSnapshot(recipe.Id, recipe.DisplayName.Text,
                    Array.AsReadOnly(recipe.Ingredients.Items.Select(ArtisanRecipeReader.ReadItem).ToArray()),
                    Array.AsReadOnly(recipe.Ingredients.Currencies.Select(ArtisanRecipeReader.ReadCurrency).ToArray()),
                    Array.AsReadOnly(recipe.Products.Select(ArtisanRecipeReader.ReadProduct).ToArray()),
                    recipe.BaseInterval, 1, ArtisanRecipeReader.ReadRequirements(recipe, display: false),
                    ArtisanRecipeReader.ReadRequirements(recipe, display: true)) { SkillId = skill.Id };

                action.ActiveRecipes.TryGetValue(recipe, out var wrapper);
                EffectiveArtisanRecipeStats? effective = null;
                if (wrapper?.Stats is { } stats)
                {
                    var items = stats.ItemCost?.Values.Select(node => ArtisanRecipeReader.ReadItem(node.Value)).ToArray();
                    var currencies = stats.CurrencyCost?.Values.Select(node => ArtisanRecipeReader.ReadCurrency(node.Value)).ToArray();
                    // Read effective quantity and chance from the native recipe without attributing modifiers.
                    var products = stats.ProductChances?.Values.Select(node => ArtisanRecipeReader.ReadProduct(node.Value)).ToArray();
                    effective = new EffectiveArtisanRecipeStats(
                        items is null ? null : Array.AsReadOnly(items),
                        currencies is null ? null : Array.AsReadOnly(currencies),
                        products is null ? null : Array.AsReadOnly(products),
                        stats.Interval?.Value, 1, stats.DoublingChance?.Total?.Value, stats.PreservationChance?.Total?.Value, 0);
                }

                yield return (definition, new EffectiveArtisanRecipeSnapshot(skill.Id, recipe.Id,
                    wrapper is not null && ReferenceEquals(wrapper, selected),
                    wrapper is not null && ReferenceEquals(wrapper, running), effective));
                foreach (var reward in action.Config.Events)
                {
                    if (reward.Reward.Item.Id is not ("MelvorBase:MeteoriteSightingsLog" or "MelvorBase:StarfallSightingsLog" or
                        "MelvorBase:GoldenStarfallSightingsLog" or "MelvorBase:Firefly") ||
                        reward.Category is { } category && !ReferenceEquals(category, recipe.Category))
                        continue;

                    var id = $"{recipe.Id}/event/{reward.Id}";
                    var basis = FiremakingEventYield.Read(recipe.BaseInterval, Constants.TickInterval, reward.Reward.Quantity, reward.Chance);
                    if (basis is not { } basePayout)
                        continue;
                    var eventDefinition = definition with
                    {
                        RecipeId = id,
                        Products = [new(reward.Reward.Item.Id, basePayout.Quantity, reward.Chance)],
                        RawBaseInterval = (int)Math.Round(basePayout.Milliseconds),
                        Requirements = ArtisanRecipeReader.ReadRequirements(
                            [.. ArtisanRecipeReader.RequirementGroups(recipe, display: false), reward.Requirements]),
                        IsFiremakingEventAcquisition = true
                    };
                    var eventStats = effective is { RawInterval: { } interval } &&
                        FiremakingEventYield.Read(interval, Constants.TickInterval, reward.Reward.Quantity, reward.Chance) is { } payout
                        ? effective with
                        {
                            Products = [new(reward.Reward.Item.Id, payout.Quantity, reward.Chance)],
                            RawInterval = payout.Milliseconds,
                            RawDoubling = 0
                        }
                        : null;
                    yield return (eventDefinition, new(skill.Id, id, false, false, eventStats));
                }
            }
        }
    }
}
