// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.Toolbelt.Conditions;
using GamesByMalcs.Melvor2.Conditions;
using GamesByMalcs.Melvor2.Data.DropTables;
using GamesByMalcs.Melvor2.Entities.Quests;
using GamesByMalcs.Melvor2.Entities.Thieving;
using MasterPlanner.GameIntegration;
using MasterPlanner.Core;

namespace MasterPlanner;

internal static partial class ThievingReader
{
    internal static IEnumerable<ThievingRecipe> Eligible(ThievingActionComponent action) =>
        action.Config.Recipes.Where(recipe =>
        {
            var questOnly = Requirements(recipe).OfType<ConditionGroup>().Any(group => group.Conditions.Any(condition =>
                condition is QuestActiveStepCondition or QuestActiveTaskGoalCondition));
            return ThievingRewards.IsOrdinarySource(recipe.Stages, questOnly) ||
                ThievingRewards.IsHeistSource(recipe.Stages, recipe.RecipeType.Id == "MelvorBase:Heist", questOnly);
        });

    internal static bool IsRareItemSource(ThievingRecipe recipe, string itemId) =>
        ThievingRewards.HasRareItem(itemId, (IsHeist(recipe) ? recipe.CompletionDropTable : recipe.RareDropTable)
            .Items.Select(row => (row.Item.Id, row.Weight)));

    internal static bool IsRareItemSource(ThievingActionComponent action, ThievingRecipe recipe, string itemId) =>
        IsRareItemSource(recipe, itemId) || SecondaryTargets(action, recipe, SameAreaChance(action, recipe)).Any(other =>
            other.Stats?.SuccessChance?.Value != 0 &&
            other.Recipe.CommonDropTable.Items.Concat(other.Recipe.RareDropTable.Items)
                .Any(row => row.Item.Id == itemId && row.Weight > 0 && row.MaxQuantity > 0));

    private static double? SameAreaChance(ThievingActionComponent action, ThievingRecipe recipe) =>
        recipe.RecipeType.Id == "MelvorBase:NPC"
            ? FishingBaitReader.Total(action.ActiveRecipes.GetValueOrDefault(recipe)?.Stats?.SameAreaPickpocketChance)
            : 0;

    private static ThievingPickpocketRewards[] SecondaryRewards(ThievingActionComponent action, ThievingRecipe primary, double? chance) =>
        SecondaryTargets(action, primary, chance).Select(other => PickpocketRewards(other.Recipe, other.Stats)).ToArray();

    private static IEnumerable<ActiveThievingRecipe> SecondaryTargets(ThievingActionComponent action, ThievingRecipe primary, double? chance)
    {
        if (chance is not (> 0 and <= 1) || primary.RecipeType.Id != "MelvorBase:NPC" ||
            !action.ActiveLocations.TryGetValue(primary.Category, out var location))
            return [];

        // The native proc iterates this active location and checks these two recipe groups before rolling success.
        return location.Recipes.Where(other => !ReferenceEquals(other.Recipe, primary) &&
                ReferenceEquals(other.Recipe.RecipeType, primary.RecipeType) &&
                other.Recipe.Requirements.AreMet && other.Recipe.DisplayRequirements?.AreMet != false);
    }

    private static ThievingPickpocketRewards PickpocketRewards(ThievingRecipe recipe, ThievingActionStats? stats)
    {
        var currency = stats?.CurrencyReward?.Value;
        var gp = currency?.Currency.Id == "MelvorBase:GoldPieces";
        return new(stats?.SuccessChance?.Value,
            gp ? stats?.CurrencyLootChance?.Value : stats is null ? null : 0,
            gp ? currency!.MinQuantity : 0, gp ? currency!.MaxQuantity : 0,
            stats?.CommonLootChance?.Value, Rows(recipe.CommonDropTable.Items),
            stats?.RareLootChance?.Value, Rows(recipe.RareDropTable.Items),
            stats?.Fortune?.Value, FishingBaitReader.Total(stats?.DoublingChance));
    }

    private static bool IsHeist(ThievingRecipe recipe) => recipe.RecipeType.Id == "MelvorBase:Heist" && recipe.Stages > 1;

    internal static IEnumerable<GatheringActivitySnapshot> ReadAcquisition(ThievingEntity skill, bool preparationXp = false,
        Game? optimizationGame = null, IReadOnlySet<string>? recursiveProducts = null)
    {
        var finiteBoost = HasFiniteBoost(skill) || HasModifierFood(skill) || preparationXp;
        foreach (var recipe in Eligible(skill.Action))
        {
            var isHeist = IsHeist(recipe);
            var completion = isHeist ? Rows(recipe.CompletionDropTable.Items) : [];
            var requirements = ArtisanRecipeReader.ReadRequirements(Requirements(recipe));
            skill.Action.ActiveRecipes.TryGetValue(recipe, out var wrapper);
            var stats = wrapper?.Stats;
            var primary = PickpocketRewards(recipe, stats);
            var proc = SameAreaChance(skill.Action, recipe);
            var secondary = SecondaryRewards(skill.Action, recipe, proc);
            var cycle = stats is null ? null : ReadCycle(skill, recipe, stats, null, isHeist, primary, proc, secondary,
                acquisition: true);
            foreach (var itemId in primary.Items.Concat(completion.Where(row => row.Maximum > 0).Select(row => row.ItemId))
                .Concat(secondary.Where(reward => reward.Success != 0).SelectMany(reward => reward.Items)).Distinct(StringComparer.Ordinal))
            {
                var optimize = recursiveProducts?.Contains(itemId) == true ? optimizationGame : null;
                var firstDrop = new ThievingItemReceipt(
                    ThievingRewards.WithSecondaryReceipt(primary.Receipt(itemId), proc, secondary, itemId),
                    ThievingRewards.ItemReceiptChance(itemId, 1, completion, primary.Fortune));
                ThievingItemYield Yield(bool doubling) => new(
                    ThievingRewards.WithSecondaryValue(primary.Quantity(itemId, doubling), proc, secondary,
                        reward => reward.Quantity(itemId, doubling)),
                    ThievingRewards.ItemQuantity(itemId, 1, completion, primary.Fortune, doubling ? primary.Doubling : 0))
                    { FirstDrop = firstDrop };

                yield return new(recipe.Id, itemId, requirements?.AreMet != false, null, null, null, null,
                    cycle is null ? null : cycle with
                    {
                        ItemYield = Yield(true),
                        ItemYieldWithoutDoubling = Yield(false),
                        Training = finiteBoost || optimize is not null
                            ? ReadTraining(skill, recipe, stats!, skill.Experience.Level, skill.Experience.Level, null,
                                cycle.Lockpicks, itemId, optimizationGame: optimize) : null,
                        TrainingWithoutDoubling = finiteBoost || optimize is not null
                            ? ReadTraining(skill, recipe, stats!, skill.Experience.Level, skill.Experience.Level, null,
                                cycle.Lockpicks, itemId, doubling: false, optimizationGame: optimize) : null,
                        Heist = isHeist ? new(stats?.MaxStages?.Value, 0, FishingBaitReader.Total(stats?.SkipStageChance), null) : null
                    })
                {
                    Identity = new(skill.Id, "Thieving", recipe.DisplayName.Text),
                    IsIncidental = true,
                    HasLiveWrapper = wrapper is not null,
                    Prerequisites = requirements?.GetUnmetConditions().ToArray() ?? []
                };
            }
        }
    }

    internal static IEnumerable<GatheringActivitySnapshot> Read(ThievingEntity skill, string? rareItemId, string? selected, bool evaluateAll = false, Game? optimizationGame = null)
    {
        foreach (var recipe in Eligible(skill.Action))
        {
            var requirements = ArtisanRecipeReader.ReadRequirements(Requirements(recipe));
            skill.Action.ActiveRecipes.TryGetValue(recipe, out var wrapper);
            var cycle = evaluateAll || recipe.Id == selected ? ReadObjectiveCycle(skill, recipe, wrapper, rareItemId, optimizationGame) : null;
            yield return new(recipe.Id, rareItemId ?? "", requirements?.AreMet != false, null, null, null, null,
                cycle)
            {
                Identity = new(skill.Id, "Thieving", recipe.DisplayName.Text),
                IsObjectiveOnly = true,
                HasLiveWrapper = wrapper is not null,
                Prerequisites = requirements?.GetUnmetConditions().ToArray() ?? []
            };
        }
    }

    internal sealed record EquipmentOdds(ThievingCycle Cycle, bool IsCommonStage, ThievingStageOdds? StageOdds);

    internal static bool IsEquipmentItemSource(ThievingActionComponent action, ThievingRecipe recipe, string itemId) =>
        IsRareItemSource(action, recipe, itemId) || IsCommonStageSource(recipe, itemId);

    private static bool IsCommonStageSource(ThievingRecipe recipe, string itemId) =>
        IsHeist(recipe) && recipe.CommonDropTable.Items.Any(row =>
            row.Item.Id == itemId && row.Weight > 0 && row.MaxQuantity > 0);

    internal static RecipeRequirementGroup? ReadSourceRequirements(ThievingRecipe recipe) =>
        ArtisanRecipeReader.ReadRequirements(Requirements(recipe));

    internal static EquipmentOdds ReadEquipmentOdds(ThievingEntity skill, ThievingRecipe recipe, string itemId)
    {
        skill.Action.ActiveRecipes.TryGetValue(recipe, out var wrapper);
        var cycle = ReadObjectiveCycle(skill, recipe, wrapper, itemId);
        var commonStage = IsCommonStageSource(recipe, itemId) && !IsRareItemSource(recipe, itemId);
        var odds = commonStage ? ThievingRewards.CommonStageItemOdds(itemId, cycle.Success,
            wrapper?.Stats?.CommonLootChance?.Value, Rows(recipe.CommonDropTable.Items)) : null;
        return new(cycle, commonStage, odds);
    }

    private static ThievingCycle ReadObjectiveCycle(ThievingEntity skill, ThievingRecipe recipe,
        ActiveThievingRecipe? wrapper, string? rareItemId, Game? optimizationGame = null)
    {
        var stats = wrapper?.Stats;
        var isHeist = IsHeist(recipe);
        var completion = isHeist ? Rows(recipe.CompletionDropTable.Items) : [];
        var proc = SameAreaChance(skill.Action, recipe);
        var secondary = SecondaryRewards(skill.Action, recipe, proc);
        var cycle = stats is not null ? ReadCycle(skill, recipe, stats, rareItemId, isHeist,
            PickpocketRewards(recipe, stats), proc, secondary, optimizationGame: optimizationGame) :
            new ThievingCycle(null, null, null, null, null, recipe.Damage, null, false,
                recipe.Category.DisplayName.Text, null, null);
        if (isHeist)
            cycle = cycle with
            {
                Heist = new(stats?.MaxStages?.Value,
                    wrapper is not null && ReferenceEquals(skill.Action.CurrentRecipe, wrapper) && !wrapper.IsComplete
                        ? wrapper.CurrentStage : 0,
                    FishingBaitReader.Total(stats?.SkipStageChance),
                    rareItemId is null ? ThievingRewards.CompletionGold(completion, stats?.Fortune?.Value,
                        FishingBaitReader.Total(stats?.DoublingChance)) : null),
                CompletionItemOdds = rareItemId is not null ? ThievingRewards.CompletionItemChance(rareItemId, completion) : null
            };
        return cycle;
    }

    private static ConditionGroup?[] Requirements(ThievingRecipe recipe) =>
        [recipe.Requirements, recipe.AccessRequirements, recipe.DisplayRequirements, recipe.Category?.Requirements,
            recipe.Category?.DisplayRequirements];

    private static ThievingCycle ReadCycle(ThievingEntity skill, ThievingRecipe recipe, ThievingActionStats stats,
        string? rareItemId, bool isHeist, ThievingPickpocketRewards primary, double? proc,
        IReadOnlyList<ThievingPickpocketRewards> secondary, bool acquisition = false, Game? optimizationGame = null)
    {
        var access = recipe.AccessRequirements?.Conditions.OfType<ToolbeltItemEquippedCondition>().ToArray() ?? [];
        var lockpick = access.FirstOrDefault(condition => condition.Item.Id == "MelvorBase:Lockpick");
        // Native chest requirements offer lockpicks or a reusable key in the same tool slot.
        var picks = lockpick is not null && !access.Any(condition => condition != lockpick && condition.IsMet)
            ? LockpickSupply(skill, lockpick.Item) : null;
        var success = stats.SuccessChance?.Value;
        var gold = !acquisition && rareItemId is null
            ? secondary.Count > 0 ? ThievingRewards.WithSecondaryValue(primary.Gold, proc, secondary, reward => reward.Gold)
                : stats.CurrencyReward?.Value?.Currency.Id == "MelvorBase:GoldPieces" ? primary.Gold : null
            : null;
        ThievingOdds? odds = null;
        if (!isHeist && rareItemId is { } item)
        {
            if (secondary.Any(reward => reward.Success != 0 && reward.Items.Contains(item, StringComparer.Ordinal)))
                odds = ThievingRewards.AttemptOdds(
                    ThievingRewards.WithSecondaryReceipt(primary.Receipt(item), proc, secondary, item), success);
            else
                odds = ThievingRewards.RareOdds(item, success, primary.RareChance, primary.Rare);
        }

        return new(success, RoundTicks(stats.Interval?.Value), RoundTicks(stats.StunInterval?.Value), FishingBaitReader.Total(stats.StunAvoidanceChance),
            FishingBaitReader.Total(stats.DamageAvoidanceChance), recipe.Damage, gold,
            proc is not (>= 0 and <= 1), recipe.Category.DisplayName.Text, odds, picks)
            {
                HasSameAreaRewards = secondary.Count > 0,
                Training = !acquisition && rareItemId is null && (optimizationGame is not null || HasFiniteBoost(skill) || HasModifierFood(skill))
                    ? ReadTraining(skill, recipe, stats, skill.Experience.Level, skill.Experience.Level, gold, picks, optimizationGame: optimizationGame)
                    : null
            };
    }

    private static ThievingLootRow[] Rows(IEnumerable<WeightedItemDrop> drops) => drops.Where(drop => drop.Weight > 0)
        .Select(drop => new ThievingLootRow(drop.Item.Id, drop.Weight, drop.MinQuantity, drop.MaxQuantity,
            drop.Item.SellsFor is { Quantity: > 0, Currency.Id: "MelvorBase:GoldPieces" } value ? value.Quantity : 0)).ToArray();
}
