// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.ArtisanAction;
using GamesByMalcs.Melvor2.Components.Experience;
using GamesByMalcs.Melvor2.Components.MasteryGuild;
using GamesByMalcs.Melvor2.Data.Currencies;
using GamesByMalcs.Melvor2.Data.Items;
using GamesByMalcs.Melvor2.Entities.Bank;
using GamesByMalcs.Melvor2.Entities.Smithing;
using MasterPlanner.Core;
using MasterPlanner.GameIntegration;

namespace MasterPlanner;

internal sealed partial class MasteryPlan
{
    private static SacrificialAnvilRewardMode? GetSmithingAnvil(SmithingEntity skill) =>
        skill.Action.Config.RewardModes.OfType<SacrificialAnvilRewardMode>()
            .FirstOrDefault(mode => mode.UnlockRequirements?.AreMet == true);

    private static bool AnvilAllows(SacrificialAnvilRewardMode mode, ArtisanRecipe recipe) =>
        (mode.AllowedCategories is not { Count: > 0 } allowed || allowed.Contains(recipe.Category)) &&
        mode.DisallowedCategories?.Contains(recipe.Category) != true;

    private static SmithingEntity? FindSmithing(Game game) =>
        game.Entities.TryGetObjectById("MelvorBase:Smithing", out var entity) ? entity as SmithingEntity : null;

    private static bool ArtisanStockIsCurrent(Game game, SmithingRankingStock stock, bool useBankedItems, string? skillId)
    {
        var equipped = ReadRankedArtisanSupplies(game, skillId);
        if (equipped is null)
            return false;
        var bank = game.Entities.TryGetObjectById("MelvorBase:Bank", out var entity) ? entity as BankEntity : null;
        var items = useBankedItems ? game.Data.GetDataRegistryOutput<Item>() : null;
        var currencies = game.Data.GetDataRegistryOutput<Currency>();
        return stock.IsCurrent(equipped,
            id => bank is not null && items?.TryGetObjectById(id, out var item) == true ? bank.Inventory.GetQuantity(item) : null,
            id => bank is not null && currencies?.TryGetObjectById(id, out var currency) == true ? bank.Wallet.GetQuantity(currency) : null,
            useBankedItems);
    }

    private static Objective? ReadSmithingLevelObjective(ActiveMasteryGuildTask task)
    {
        if (task.Task is not { Goal: null, TriggerGoal: null } definition ||
            task.ConditionGoal is not LevelCondition { Component.Entity: SmithingEntity skill, Level: 10 or 30 or 60 or 80 or 92 or 99 } level ||
            !ReferenceEquals(level.Component, skill.Experience) ||
            !skill.MasteryGuild.ActiveTasks.TryGetValue(definition, out var assigned) || !ReferenceEquals(assigned, task))
            return null;
        var recipes = skill.Config.Recipes.Where(recipe => !ArtisanRecipeReader.HasQuestRequirements(recipe)).ToArray();
        return recipes.Length == 0 ? null : new($"Reach Smithing Level {level.Level}", Recipes: recipes,
            ShowRecipeChoice: true, SmithingLevel: level.Level);
    }

    private static IEnumerable<ProductionPlanRequest?> CaptureSmithingLevel(FiremakingLevelRequest request, SmithingEntity skill)
    {
        var experience = skill.Experience;
        var anvil = GetSmithingAnvil(skill);
        var expectedMultiplier = anvil is { TotalWeight: > 0, BonusXpWeight: >= 0, BonusXpMultiplier: >= 1 and < double.PositiveInfinity }
            && anvil.BonusXpWeight <= anvil.TotalWeight
            ? 1 + (double)anvil.BonusXpWeight / anvil.TotalWeight * (anvil.BonusXpMultiplier - 1) : 1;
        request.SmithingAnvilAvailable = anvil is not null && expectedMultiplier > 1;
        var equipped = EffectiveArtisanRecipeReader.ReadSmithingConsumables(skill);
        var supplies = new LevelSupplySnapshot(equipped);
        request.Supplies = supplies;
        request.CaptureProfileIsCurrent = () => supplies.MatchesProfile(EffectiveArtisanRecipeReader.ReadSmithingConsumables(skill)) &&
            ReferenceEquals(anvil, GetSmithingAnvil(skill));
        var recipes = request.Objective.Recipes!.OfType<ArtisanRecipe>().ToArray();
        var downstream = recipes.SelectMany(recipe => recipe.Ingredients.Items).Select(item => item.Item.Id)
            .ToHashSet(StringComparer.Ordinal);
        var potion = equipped.Length == 1 ? equipped[0] : default;
        var bonus = potion.Preservation is >= 0 and <= 1 ? potion.Id switch
        {
            "MelvorBase:SmithingPotionP1A" => .05,
            "MelvorBase:SmithingPotionP2A" => .10,
            _ => 0
        } : 0;
        var unknownConsumable = equipped.Length > 0 && bonus == 0;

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
            var wrapper = skill.Action.ActiveRecipes.GetValueOrDefault(recipe);
            var effective = EffectiveArtisanRecipeReader.ReadStats(wrapper?.Stats, smithing: true);
            if (!unknownConsumable && wrapper?.Stats?.Experience?.XpToAdd?.Value is > 0 and < double.PositiveInfinity and var award &&
                effective is { ItemCosts: not null, CurrencyCosts: not null, Products: not null } stats &&
                recipe.Products.FirstOrDefault()?.Item.Id is { } item)
            {
                var requirements = ArtisanRecipeReader.ReadRequirements(groups)?.UnmetConditions ?? [];
                var method = new ProductionChainCalculator.LevelRecipe(recipe.Id, item, award, unlock, stats, requirements)
                    { Smithing = true, OrdinaryXp = award };
                if (potion.Id is { } id && potion.Preservation is { } preservation &&
                    recipe.Steps >= 2 && stats.Steps >= 2 && stats.RawStepSkipping >= bonus)
                    method = method with { SmithingSupply = new(id, potion.Quantity, preservation, bonus) };
                request.Methods.Add(method);
                var preservesInput = stats.Products.Any(product => downstream.Contains(product.ItemId));
                request.SmithingAnvilMethods.Add(anvil is not null && AnvilAllows(anvil, recipe) && !preservesInput
                    ? method with { Xp = award * expectedMultiplier, Sacrificed = true } : method);
            }
            else
                request.MissingCookingMethods = true;
            yield return null;
        }

        request.SmithingAnvilAvailable &= request.SmithingAnvilMethods.Any(method =>
            method.Sacrificed && (request.FixedRecipe is null || request.FixedRecipe == method.Id));
        if (request.Methods.FirstOrDefault() is { } first)
            foreach (var step in ProductionPlanRequestReader.Capture(request.Game, new(first.ItemId, 1), model: request.Model,
                additionalAcquisitionItems: request.Methods.SelectMany(method => method.Stats.ItemCosts!).Select(cost => cost.ItemId),
                additionalCurrencies: request.Methods.SelectMany(method => method.Stats.CurrencyCosts!).Select(cost => cost.CurrencyId),
                levelSupplies: (skill.Id, supplies)))
                yield return step;
    }
}
