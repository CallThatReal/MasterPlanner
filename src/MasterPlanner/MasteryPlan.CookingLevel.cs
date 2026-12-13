// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2.Components.Experience;
using GamesByMalcs.Melvor2.Components.MasteryGuild;
using GamesByMalcs.Melvor2.Components.Toolbelt;
using GamesByMalcs.Melvor2.Entities.Cooking;
using MasterPlanner.Core;
using MasterPlanner.GameIntegration;

namespace MasterPlanner;

internal sealed partial class MasteryPlan
{
    private static Objective? ReadCookingLevelObjective(ActiveMasteryGuildTask task)
    {
        if (task.Task is not { Goal: null, TriggerGoal: null } definition ||
            task.ConditionGoal is not LevelCondition { Component.Entity: CookingEntity skill, Level: 10 or 30 or 60 or 80 or 92 or 99 } level ||
            !ReferenceEquals(level.Component, skill.Experience) ||
            !skill.MasteryGuild.ActiveTasks.TryGetValue(definition, out var assigned) || !ReferenceEquals(assigned, task))
            return null;
        var recipes = skill.Config.Recipes.Where(recipe => !ArtisanRecipeReader.HasQuestRequirements(recipe)).ToArray();
        return recipes.Length == 0 ? null : new($"Reach Cooking Level {level.Level}", Recipes: recipes,
            ShowRecipeChoice: true, CookingLevel: level.Level);
    }

    private static IEnumerable<ProductionPlanRequest?> CaptureCookingLevel(FiremakingLevelRequest request, CookingEntity skill)
    {
        var experience = request.Experience;
        request.CookingThresholds = Enumerable.Range(experience.Level, request.LevelCap - experience.Level + 1)
            .Select(level => new ProductionChainCalculator.CookingLevelThreshold(level, experience.Table.GetXpForLevel(level))).ToArray();
        var supplySnapshot = new LevelSupplySnapshot(ReadEquipment());
        request.Supplies = supplySnapshot;
        request.CaptureProfileIsCurrent = () => supplySnapshot.MatchesProfile(ReadEquipment());
        foreach (var recipe in request.Objective.Recipes!.OfType<CookingRecipe>())
        {
            var groups = ArtisanRecipeReader.RequirementGroups(recipe, false)
                .Concat(ArtisanRecipeReader.RequirementGroups(recipe, true)).ToArray();
            double? unlock = 0;
            foreach (var group in groups.Where(group => !group.AreMet))
            {
                var threshold = Progression.UnlockXp(group.Conditions.Select(condition => new ProgressionGate(
                    condition.IsOr, condition.IsMet, condition is LevelCondition gate && ReferenceEquals(gate.Component, experience) &&
                        gate.Level > experience.Level && gate.Level <= request.LevelCap ? experience.Table.GetXpForLevel(gate.Level) : null)).ToArray());
                unlock = threshold is { } xp && unlock is { } prior ? Math.Max(xp, prior) : null;
            }
            if (skill.Action.ActiveRecipes.GetValueOrDefault(recipe)?.Stats is { } stats &&
                stats.Experience?.XpToAdd?.Value is > 0 and < double.PositiveInfinity and var award &&
                stats.Proficiency?.Value is >= 0 and < double.PositiveInfinity and var proficiency &&
                stats.Difficulty?.Value is >= 0 and < double.PositiveInfinity and var difficulty &&
                stats.SuccessChance?.Value is > 0 and <= 1 and var chance &&
                Math.Abs(chance - ProductionChainCalculator.CookingSuccess(proficiency, difficulty)) < 1e-7 &&
                stats.Interval?.Value is > 0 and < double.PositiveInfinity and var interval &&
                stats.ItemCost is not null && stats.CurrencyCost is not null)
            {
                var items = stats.ItemCost.Values.Select(node => ArtisanRecipeReader.ReadItem(node.Value)).ToArray();
                var currencies = stats.CurrencyCost.Values.Select(node => ArtisanRecipeReader.ReadCurrency(node.Value)).ToArray();
                var itemId = items.FirstOrDefault()?.ItemId ?? recipe.Products.FirstOrDefault()?.Item.Id;
                if (itemId is not null)
                {
                    var effective = new EffectiveArtisanRecipeStats(items, currencies, [], interval, 1, 0,
                        stats.PreservationChance?.Total?.Value, 0)
                    { Cooking = new(chance, stats.PreservationChanceOnFail?.Total?.Value) };
                    var rules = ArtisanRecipeReader.ReadRequirements(recipe, false)?.UnmetConditions ?? [];
                    var display = ArtisanRecipeReader.ReadRequirements(recipe, true)?.UnmetConditions ?? [];
                    var method = new ProductionChainCalculator.LevelRecipe(recipe.Id, itemId, award, unlock, effective, [.. rules, .. display]);
                    var optional = CookingConsumableReader.Read(request.Game, skill, recipe, stats, out var unreconciled);
                    if (unreconciled)
                    {
                        yield return null;
                        continue;
                    }
                    request.Methods.Add(method);
                    var equippedSupplies = optional.Where(option => option.Equipped > 0).ToArray();
                    request.CookingMethods.Add(new(method, proficiency - equippedSupplies.Sum(item => item.Proficiency), difficulty, equippedSupplies)
                    { OptionalSupplies = optional });
                }
            }
            yield return null;
        }
        var training = request.Methods.Where(method => request.FixedRecipe is null || method.Id == request.FixedRecipe).ToArray();
        if (training.FirstOrDefault() is { } first)
            foreach (var step in ProductionPlanRequestReader.Capture(request.Game, new(first.ItemId, 1), model: request.Model,
                additionalAcquisitionItems: training.SelectMany(method => method.Stats.ItemCosts!).Select(cost => cost.ItemId)
                    .Concat(request.CookingMethods.SelectMany(method => method.OptionalSupplies).Select(supply => supply.Id)).Distinct(),
                additionalCurrencies: training.SelectMany(method => method.Stats.CurrencyCosts!).Select(cost => cost.CurrencyId)))
                yield return step;

        (string Id, int Quantity, double? Preservation)[] ReadEquipment() =>
            skill.Toolbelt.Config.ToolbeltSlots.Select(definition => skill.Toolbelt.TryGetActiveSlot(definition, out var slot) ? slot : null)
                .OfType<ActiveToolbeltSlot>()
                .Where(slot => slot?.Quantity > 0 && slot.Equipped?.Toolbelt is { ConsumesOn.Count: > 0, Bonuses: not null })
                .Select(slot => (slot!.Equipped!.Item.Id, slot.Quantity, slot.Stats?.PreservationChance?.Total?.Value)).ToArray();
    }
}
