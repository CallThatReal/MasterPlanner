// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2.Components.Experience;
using GamesByMalcs.Melvor2.Components.MasteryGuild;
using GamesByMalcs.Melvor2.Entities.Cooking;
using GamesByMalcs.Melvor2.Entities.Cooking.Triggers;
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
        var equipped = ReadEquipment();
        var supplySnapshot = new LevelSupplySnapshot(SupplyBalances(equipped));
        request.Supplies = supplySnapshot;
        request.CaptureProfileIsCurrent = () => supplySnapshot.MatchesProfile(SupplyBalances(ReadEquipment()));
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
            var supplies = new List<ProductionChainCalculator.CookingSupply>();
            var verified = true;
            foreach (var (item, quantity, triggers) in equipped)
            {
                var enabled = triggers.Where(trigger => trigger.Enabled).ToArray();
                var relevant = enabled.OfType<CookRecipeTrigger>().Where(trigger => ReferenceEquals(trigger.Component, skill.Action) &&
                    (trigger.Recipe is null || trigger.Recipe.Id == recipe.Id) &&
                    (trigger.Category is null || trigger.Category.Id == recipe.Category?.Id) &&
                    (trigger.Subcategory is null || trigger.Subcategory.Id == recipe.Subcategory?.Id)).ToArray();
                if (enabled.Length == 0)
                    continue;
                var bonus = item.Id switch
                {
                    "MelvorBase:RabbitOvenMitts" => 30,
                    "MelvorBase:CookingPotionP1A" => 15,
                    _ => 0
                };
                if (bonus == 0 || enabled.Any(trigger => trigger is not CookRecipeTrigger) ||
                    relevant.Length > 1 || relevant.Any(trigger => trigger.Conditions is not null || trigger.Chance is not (null or 1)))
                {
                    verified = false;
                    break;
                }
                if (relevant.Length == 1)
                    supplies.Add(new(item.Id, quantity, bonus));
            }
            if (verified && skill.Action.ActiveRecipes.GetValueOrDefault(recipe)?.Stats is { } stats &&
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
                    request.Methods.Add(method);
                    request.CookingMethods.Add(new(method, proficiency - supplies.Sum(item => item.Proficiency), difficulty, supplies.ToArray()));
                }
            }
            else if (request.FixedRecipe is null ? unlock is not null : request.FixedRecipe == recipe.Id)
                request.MissingCookingMethods = true;
            yield return null;
        }
        var training = request.Methods.Where(method => request.FixedRecipe is null || method.Id == request.FixedRecipe).ToArray();
        if (training.FirstOrDefault() is { } first)
            foreach (var step in ProductionPlanRequestReader.Capture(request.Game, new(first.ItemId, 1), model: request.Model,
                additionalAcquisitionItems: training.SelectMany(method => method.Stats.ItemCosts!).Select(cost => cost.ItemId),
                additionalCurrencies: training.SelectMany(method => method.Stats.CurrencyCosts!).Select(cost => cost.CurrencyId)))
                yield return step;

        (GamesByMalcs.Melvor2.Data.Items.Item Item, int Quantity, GamesByMalcs.Melvor2.Triggers.Trigger[] Triggers)[] ReadEquipment() =>
            skill.Toolbelt.Config.ToolbeltSlots.Select(definition => skill.Toolbelt.TryGetActiveSlot(definition, out var slot) ? slot : null)
                .Where(slot => slot?.Quantity > 0 && slot.Equipped?.Toolbelt.ConsumesOn is { Count: > 0 })
                .Select(slot => (slot!.Equipped!.Item, slot.Quantity, slot.Equipped.Toolbelt.ConsumesOn!.ToArray())).ToArray();

        static (string Id, int Quantity, double? Preservation)[] SupplyBalances(
            IEnumerable<(GamesByMalcs.Melvor2.Data.Items.Item Item, int Quantity, GamesByMalcs.Melvor2.Triggers.Trigger[] Triggers)> equipment) =>
            equipment.Select(row => (row.Item.Id, row.Quantity, (double?)null)).ToArray();
    }
}
