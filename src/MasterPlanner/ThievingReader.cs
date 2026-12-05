// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2.Components.Toolbelt.Conditions;
using GamesByMalcs.Melvor2.Conditions;
using GamesByMalcs.Melvor2.Data.DropTables;
using GamesByMalcs.Melvor2.Entities.Quests;
using GamesByMalcs.Melvor2.Entities.Thieving;
using MasterPlanner.GameIntegration;
using MasterPlanner.Core;

namespace MasterPlanner;

internal static class ThievingReader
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

    private static bool IsHeist(ThievingRecipe recipe) => recipe.RecipeType.Id == "MelvorBase:Heist" && recipe.Stages > 1;

    internal static IEnumerable<GatheringActivitySnapshot> ReadAcquisition(ThievingEntity skill)
    {
        foreach (var recipe in Eligible(skill.Action))
        {
            var isHeist = IsHeist(recipe);
            var common = Rows(recipe.CommonDropTable.Items);
            var rare = Rows(recipe.RareDropTable.Items);
            var completion = isHeist ? Rows(recipe.CompletionDropTable.Items) : [];
            var requirements = ArtisanRecipeReader.ReadRequirements(Requirements(recipe));
            skill.Action.ActiveRecipes.TryGetValue(recipe, out var wrapper);
            var stats = wrapper?.Stats;
            var cycle = stats is null ? null : ReadCycle(skill, recipe, stats, null, isHeist, acquisition: true);
            var fortune = stats?.Fortune?.Value;
            var doubling = FishingBaitReader.Total(stats?.DoublingChance);
            foreach (var itemId in common.Concat(rare).Concat(completion).Where(row => row.Maximum > 0)
                .Select(row => row.ItemId).Distinct(StringComparer.Ordinal))
            {
                var yield = cycle is null ? null : new ThievingItemYield(
                    ThievingRewards.ItemQuantity(itemId, stats?.CommonLootChance?.Value, common, fortune, doubling) +
                    ThievingRewards.ItemQuantity(itemId, stats?.RareLootChance?.Value, rare, fortune, doubling),
                    ThievingRewards.ItemQuantity(itemId, 1, completion, fortune, doubling))
                {
                    FirstDrop = new(ReceiptOnSuccess(itemId), ThievingRewards.ItemReceiptChance(itemId, 1, completion, fortune))
                };
                decimal? ReceiptOnSuccess(string id)
                {
                    var commonChance = ThievingRewards.ItemReceiptChance(id, stats?.CommonLootChance?.Value, common, fortune);
                    var rareChance = ThievingRewards.ItemReceiptChance(id, stats?.RareLootChance?.Value, rare, fortune);
                    return commonChance + rareChance - commonChance * rareChance;
                }
                yield return new(recipe.Id, itemId, requirements?.AreMet != false, null, null, null, null,
                    cycle is null ? null : cycle with
                    {
                        ItemYield = yield,
                        ItemYieldWithoutDoubling = new ThievingItemYield(
                            ThievingRewards.ItemQuantity(itemId, stats?.CommonLootChance?.Value, common, fortune, 0) +
                            ThievingRewards.ItemQuantity(itemId, stats?.RareLootChance?.Value, rare, fortune, 0),
                            ThievingRewards.ItemQuantity(itemId, 1, completion, fortune, 0)) { FirstDrop = yield?.FirstDrop },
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

    internal static IEnumerable<GatheringActivitySnapshot> Read(ThievingEntity skill, string? rareItemId, string? selected)
    {
        foreach (var recipe in Eligible(skill.Action))
        {
            var requirements = ArtisanRecipeReader.ReadRequirements(Requirements(recipe));
            skill.Action.ActiveRecipes.TryGetValue(recipe, out var wrapper);
            var cycle = recipe.Id == selected ? ReadObjectiveCycle(skill, recipe, wrapper, rareItemId) : null;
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

    internal static bool IsEquipmentItemSource(ThievingRecipe recipe, string itemId) =>
        IsRareItemSource(recipe, itemId) || IsCommonStageSource(recipe, itemId);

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
        ActiveThievingRecipe? wrapper, string? rareItemId)
    {
        var stats = wrapper?.Stats;
        var isHeist = IsHeist(recipe);
        var completion = isHeist ? Rows(recipe.CompletionDropTable.Items) : [];
        var cycle = stats is not null ? ReadCycle(skill, recipe, stats, rareItemId, isHeist) :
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
        string? rareItemId, bool isHeist, bool acquisition = false)
    {
        var access = recipe.AccessRequirements?.Conditions.OfType<ToolbeltItemEquippedCondition>().ToArray() ?? [];
        var lockpick = access.FirstOrDefault(condition => condition.Item.Id == "MelvorBase:Lockpick");
        // Native chest requirements offer lockpicks or a reusable key in the same tool slot.
        var picks = lockpick is not null && !access.Any(condition => condition != lockpick && condition.IsMet)
            ? new ThievingLockpickSupply(lockpick.Item.Id, skill.Toolbelt.GetEquippedQuantity(lockpick.Item)) : null;
        var currency = stats.CurrencyReward?.Value;
        var success = stats.SuccessChance?.Value;
        var sameArea = FishingBaitReader.Total(stats.SameAreaPickpocketChance);
        return new(success, stats.Interval?.Value, stats.StunInterval?.Value, FishingBaitReader.Total(stats.StunAvoidanceChance),
            FishingBaitReader.Total(stats.DamageAvoidanceChance), recipe.Damage,
            !acquisition && rareItemId is null && currency?.Currency.Id == "MelvorBase:GoldPieces" ? ThievingRewards.GoldPerSuccess(
                stats.CurrencyLootChance?.Value, currency.MinQuantity, currency.MaxQuantity,
                stats.CommonLootChance?.Value, Rows(recipe.CommonDropTable.Items), stats.RareLootChance?.Value,
                Rows(recipe.RareDropTable.Items), stats.Fortune?.Value, FishingBaitReader.Total(stats.DoublingChance)) : null,
            sameArea != 0, recipe.Category.DisplayName.Text,
            rareItemId is null || isHeist ? null : ThievingRewards.RareOdds(rareItemId, success, stats.RareLootChance?.Value,
                Rows(recipe.RareDropTable.Items)), picks);
    }

    private static ThievingLootRow[] Rows(IEnumerable<WeightedItemDrop> drops) => drops.Where(drop => drop.Weight > 0)
        .Select(drop => new ThievingLootRow(drop.Item.Id, drop.Weight, drop.MinQuantity, drop.MaxQuantity,
            drop.Item.SellsFor is { Quantity: > 0, Currency.Id: "MelvorBase:GoldPieces" } value ? value.Quantity : 0)).ToArray();
}
