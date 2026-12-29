// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.ArtisanAction;
using GamesByMalcs.Melvor2.Components.CategorizedCraftingAction;
using GamesByMalcs.Melvor2.Components.Experience;
using GamesByMalcs.Melvor2.Components.MasteryGuild;
using GamesByMalcs.Melvor2.Entities.Beastcrafting;
using GamesByMalcs.Melvor2.Entities.Crafting;
using GamesByMalcs.Melvor2.Entities.Fletching;
using GamesByMalcs.Melvor2.Entities.Runecrafting;
using GamesByMalcs.Melvor2.Entities.Herblore;
using GamesByMalcs.Melvor2.Components.Toolbelt;
using GamesByMalcs.Melvor2.Data.Recipes;
using MasterPlanner.Core;
using MasterPlanner.GameIntegration;

namespace MasterPlanner;

internal sealed partial class MasteryPlan
{
    private static ProductionChainCalculator.RecipeCandidate RankArtisanCandidate(Game game,
        ICategorizedRecipe<RecipeCategory> recipe, int index, ProductionTarget target)
    {
        var candidate = new ProductionChainCalculator.RecipeCandidate(index, target);
        if (recipe is not ArtisanRecipe artisan || target.SourceSkillId is not { } id ||
            !game.Entities.TryGetObjectById(id, out var entity))
            return candidate;
        var action = entity.Components.Values.OfType<ArtisanActionComponent>().FirstOrDefault();
        var stats = action?.ActiveRecipes.GetValueOrDefault(artisan)?.Stats;
        if (stats is null)
            return candidate;
        var ordinaryValue = stats.Products?.Values.Sum(node =>
            node.Value.Item.SellsFor is { Currency.Id: "MelvorBase:GoldPieces", Quantity: > 0 } price
                ? (double)price.Quantity * node.Value.Quantity * Math.Clamp(node.Value.Chance, 0, 1) : 0);
        var doubling = stats.DoublingChance?.Total?.Value;
        return candidate with
        {
            EffectiveCompletionXp = stats.Experience?.XpToAdd?.Value is > 0 and < double.PositiveInfinity and var xp ? xp : null,
            ExpectedGpPerCraft = doubling is >= 0 and <= 1 ? ordinaryValue * (1 + doubling) : null
        };
    }

    private static (string Id, int Quantity, double? Preservation)[]? ReadStepArtisanSupplies(Game game, string skillId) =>
        game.Entities.TryGetObjectById(skillId, out var entity) ? entity switch
        {
            CraftingEntity skill => EffectiveArtisanRecipeReader.ReadConsumables(skill.Toolbelt),
            FletchingEntity skill => EffectiveArtisanRecipeReader.ReadConsumables(skill.Toolbelt),
            RunecraftingEntity skill => EffectiveArtisanRecipeReader.ReadConsumables(skill.Toolbelt),
            BeastcraftingEntity skill => EffectiveArtisanRecipeReader.ReadConsumables(skill.Toolbelt),
            _ => null
        } : null;

    private static (string Id, int Quantity, double? Preservation)[]? ReadRankedArtisanSupplies(Game game, string? skillId) =>
        skillId switch
        {
            "MelvorBase:Crafting" or "MelvorBase:Fletching" or "MelvorBase:Runecrafting" or "MelvorBase:Beastcrafting" => ReadStepArtisanSupplies(game, skillId),
            "MelvorBase:Smithing" when FindSmithing(game) is { } skill => EffectiveArtisanRecipeReader.ReadSmithingConsumables(skill),
            _ => null
        };

    private static Objective? ReadStepArtisanLevelObjective(ActiveMasteryGuildTask task)
    {
        if (task.Task is not { Goal: null, TriggerGoal: null } definition ||
            task.ConditionGoal is not LevelCondition { Level: 10 or 30 or 60 or 80 or 92 or 99 } level)
            return null;
        if (level.Component.Entity is HerbloreEntity herblore)
        {
            if (!ReferenceEquals(level.Component, herblore.Experience) ||
                !herblore.MasteryGuild.ActiveTasks.TryGetValue(definition, out var assignedHerblore) ||
                !ReferenceEquals(assignedHerblore, task))
                return null;
            var brewing = herblore.Action.Config.Recipes.Where(recipe => !ArtisanRecipeReader.HasQuestRequirements(recipe)).ToArray();
            return brewing.Length == 0 ? null : new($"Reach Herblore Level {level.Level}", Recipes: brewing,
                ShowRecipeChoice: true, StepArtisanLevel: level.Level);
        }
        var settings = level.Component.Entity switch
        {
            CraftingEntity skill => (skill.Action, skill.MasteryGuild, "Crafting"),
            FletchingEntity skill => (skill.Action, skill.MasteryGuild, "Fletching"),
            RunecraftingEntity skill => (skill.Action, skill.MasteryGuild, "Runecrafting"),
            BeastcraftingEntity skill => (skill.Action, skill.MasteryGuild, "Beastcrafting"),
            _ => default
        };
        if (settings.Action is not { } action || !ReferenceEquals(level.Component, action.Experience) ||
            !settings.MasteryGuild!.ActiveTasks.TryGetValue(definition, out var assigned) || !ReferenceEquals(assigned, task))
            return null;
        var recipes = action.Config.Recipes.Where(recipe => !ArtisanRecipeReader.HasQuestRequirements(recipe)).ToArray();
        return recipes.Length == 0 ? null : new($"Reach {settings.Item3} Level {level.Level}", Recipes: recipes,
            ShowRecipeChoice: true, StepArtisanLevel: level.Level);
    }

    private static IEnumerable<ProductionPlanRequest?> CaptureStepArtisanLevel(FiremakingLevelRequest request,
        ArtisanActionComponent action, ToolbeltComponent toolbelt)
    {
        var experience = action.Experience;
        var slots = EffectiveArtisanRecipeReader.ReadConsumableSlots(toolbelt);
        var supplies = new LevelSupplySnapshot(EffectiveArtisanRecipeReader.ReadConsumables(toolbelt));
        request.Supplies = supplies;
        request.CaptureProfileIsCurrent = () => supplies.MatchesProfile(EffectiveArtisanRecipeReader.ReadConsumables(toolbelt));
        var recipes = request.Objective.Recipes!.OfType<ArtisanRecipe>();
        foreach (var recipe in recipes)
        {
            var groups = ArtisanRecipeReader.RequirementGroups(recipe, false)
                .Concat(ArtisanRecipeReader.RequirementGroups(recipe, true)).ToArray();
            double? unlock = 0;
            foreach (var group in groups.Where(group => !group.AreMet))
            {
                var xp = Progression.UnlockXp(group.Conditions.Select(condition => new ProgressionGate(condition.IsOr,
                    condition.IsMet, condition is LevelCondition gate && ReferenceEquals(gate.Component, experience) &&
                    gate.Level > experience.Level && gate.Level <= request.LevelCap ? experience.Table.GetXpForLevel(gate.Level) : null)).ToArray());
                unlock = xp is { } threshold && unlock is { } prior ? Math.Max(threshold, prior) : null;
            }
            var wrapper = action.ActiveRecipes.GetValueOrDefault(recipe);
            if (wrapper?.Stats?.Experience?.XpToAdd?.Value is > 0 and < double.PositiveInfinity and var award &&
                EffectiveArtisanRecipeReader.ReadStepArtisanStats(wrapper, action, slots, levelForecast: true) is
                    { ItemCosts: not null, CurrencyCosts: not null, Products: not null } stats &&
                recipe.Products.FirstOrDefault()?.Item.Id is { } item)
            {
                if (action.Entity is CraftingEntity craft)
                    stats = EffectiveArtisanRecipeReader.ReadCraftingOptimization(request.Game, action, craft.Toolbelt, wrapper, stats);
                else if (action.Entity is BeastcraftingEntity beast)
                    stats = EffectiveArtisanRecipeReader.ReadCraftingOptimization(request.Game, action, beast.Toolbelt, wrapper, stats);
                else if (action.Entity is FletchingEntity fletch)
                    stats = EffectiveArtisanRecipeReader.ReadCraftingOptimization(request.Game, action, fletch.Toolbelt, wrapper, stats);
                else if (action.Entity is RunecraftingEntity rune)
                    stats = EffectiveArtisanRecipeReader.ReadRunecraftingOptimization(request.Game, action, rune.Toolbelt, wrapper, stats);
                stats = supplies.WithCapturedQuantities(stats);
                var supply = stats.SmithingSupply;
                // Budget level inputs at the unassisted preservation rate. The equipped
                // supply still contributes its finite step-speed bonus.
                var ordinary = supply is null || stats.SmithingOptimization?.Crafting == true || action.Entity is BeastcraftingEntity
                    ? stats : stats with
                {
                    RawPreservation = Math.Max(0, stats.RawPreservation.GetValueOrDefault() - supply.MaterialPreservationBonus),
                    RawDoubling = Math.Max(0, stats.RawDoubling.GetValueOrDefault() - supply.DoublingBonus)
                };
                request.Methods.Add(new(recipe.Id, item, award, unlock, ordinary,
                    ArtisanRecipeReader.ReadRequirements(groups)?.UnmetConditions ?? [])
                    { StepArtisan = true, OrdinaryXp = award, SmithingSupply = supply });
            }
            yield return null;
        }

        if (request.Methods.FirstOrDefault() is { } first)
            foreach (var step in ProductionPlanRequestReader.Capture(request.Game, new(first.ItemId, 1) { SourceSkillId = action.Entity.Id },
                model: request.Model,
                additionalAcquisitionItems: request.Methods.SelectMany(method => method.Stats.ItemCosts!).Select(cost => cost.ItemId),
                additionalCurrencies: request.Methods.SelectMany(method => method.Stats.CurrencyCosts!).Select(cost => cost.CurrencyId),
                levelSupplies: (action.Entity.Id, supplies)))
                yield return step;
    }
}
