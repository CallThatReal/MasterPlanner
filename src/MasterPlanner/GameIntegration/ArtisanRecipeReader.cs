// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components;
using GamesByMalcs.Melvor2.Components.Actions.Conditions;
using GamesByMalcs.Melvor2.Components.Equipment.Conditions;
using GamesByMalcs.Melvor2.Components.Statistics;
using GamesByMalcs.Melvor2.Components.Shop;
using GamesByMalcs.Melvor2.Components.Toolbelt.Conditions;
using GamesByMalcs.Melvor2.Components.ArtisanAction;
using GamesByMalcs.Melvor2.Components.CategorizedCraftingAction;
using GamesByMalcs.Melvor2.Components.Experience;
using GamesByMalcs.Melvor2.Components.MasteryGuild;
using GamesByMalcs.Melvor2.Conditions;
using GamesByMalcs.Melvor2.Data.Currencies;
using GamesByMalcs.Melvor2.Data.Items;
using GamesByMalcs.Melvor2.Data.Recipes;
using GamesByMalcs.Melvor2.Entities.Astrology.Conditions;
using GamesByMalcs.Melvor2.Entities.Cooking;
using GamesByMalcs.Melvor2.Entities.Herblore;
using GamesByMalcs.Melvor2.Entities.Quests;
using GamesByMalcs.Melvor2.Entities.Slayer.Statistics;
using MelvorModLoader;
using MasterPlanner.Core;

namespace MasterPlanner.GameIntegration;

internal static class ArtisanRecipeReader
{
    public static IReadOnlyList<ArtisanRecipeSnapshot>? Read(Game? game, bool excludeQuestRoutes = false)
    {
        if (GameAccess.IsComputingOffline || game is not { IsSaveLoaded: true })
            return null;

        var recipes = game.Data.GetDataRegistryOutput<ArtisanRecipe>();
        return recipes is null ? null : Array.AsReadOnly(recipes.GetAllObjects()
            .Where(recipe => !excludeQuestRoutes || !HasQuestRequirements(recipe)).Select(ReadRecipe).ToArray());
    }

    internal static ArtisanRecipeSnapshot ReadRecipe(ArtisanRecipe recipe) =>
        WithCurrentRequirements(recipe, ReadDefinition(recipe));

    internal static ArtisanRecipeSnapshot ReadDefinition(ArtisanRecipe recipe)
    {
        var items = recipe.Ingredients.Items.Select(ReadItem).ToArray();
        var currencies = recipe.Ingredients.Currencies.Select(ReadCurrency).ToArray();
        var products = recipe.Products.Select(ReadProduct).ToArray();

        return new ArtisanRecipeSnapshot(
            recipe.Id, "", Array.AsReadOnly(items), Array.AsReadOnly(currencies),
            Array.AsReadOnly(products), recipe.BaseInterval, recipe.Steps, null, null)
        { IsCookingRecipe = recipe is CookingRecipe };
    }

    internal static ArtisanRecipeSnapshot WithCurrentRequirements(ArtisanRecipe recipe, ArtisanRecipeSnapshot definition) =>
        definition with
        {
            DisplayName = recipe.DisplayName.Text,
            Requirements = ReadRequirements(recipe, display: false),
            DisplayRequirements = ReadRequirements(recipe, display: true)
        };

    internal static RecipeItemIngredient ReadItem(ItemQuantity item) => new(item.Item.Id, item.Quantity);

    internal static RecipeCurrencyIngredient ReadCurrency(CurrencyQuantity currency) =>
        new(currency.Currency.Id, currency.Quantity);

    internal static RecipeProduct ReadProduct(ItemQuantityChance product) =>
        new(product.Item.Id, product.Quantity, product.Chance);

    internal static IEnumerable<ConditionGroup> RequirementGroups(ICategorizedRecipe<RecipeCategory> recipe, bool display)
    {
        var potionGroup = (recipe as HerbloreRecipe)?.PotionGroup;
        ConditionGroup?[] groups = display
            ? [recipe.DisplayRequirements, recipe.Category?.DisplayRequirements, potionGroup?.DisplayRequirements]
            : [recipe.Requirements, recipe.Category?.Requirements, potionGroup?.Requirements];
        return groups.OfType<ConditionGroup>();
    }

    internal static RecipeRequirementGroup? ReadRequirements(ICategorizedRecipe<RecipeCategory> recipe, bool display) =>
        ReadRequirements(RequirementGroups(recipe, display).ToArray());

    internal static bool HasQuestRequirements(ICategorizedRecipe<RecipeCategory> recipe) =>
        HasQuestRequirements(RequirementGroups(recipe, display: false).Concat(RequirementGroups(recipe, display: true)).ToArray());

    internal static bool HasQuestRequirements(params ConditionGroup?[] groups) => groups.OfType<ConditionGroup>()
        .Any(group => group.Conditions.Any(condition => condition is QuestActiveStepCondition or QuestActiveTaskGoalCondition));

    internal static RecipeRequirementGroup? ReadRequirements(params ConditionGroup?[] groups)
    {
        var native = groups.OfType<ConditionGroup>().ToArray();
        if (native.Length == 0)
            return null;

        var snapshots = native.Select(group => new RecipeRequirementGroup(group.AreMet,
            Array.AsReadOnly(group.Conditions.Select((condition, index) => ReadRequirement(condition,
                (index == 0 || !condition.IsOr) && (index + 1 == group.Conditions.Count || !group.Conditions[index + 1].IsOr)))
                .ToArray()))).ToArray();
        return new RecipeRequirementGroup(snapshots.All(group => group.AreMet),
            Array.AsReadOnly(snapshots.SelectMany(group => group.Conditions).ToArray()))
        {
            UnmetConditions = Array.AsReadOnly(snapshots.SelectMany(group => group.GetUnmetConditions()).ToArray())
        };
    }

    private static RecipeRequirement ReadRequirement(Condition condition, bool conjunctive) => new(
        condition.GetDescription(centered: false, coloured: false), condition.IsOr, condition.IsMet, condition switch
        {
            LevelCondition level => level.Component?.Entity.Id,
            MasteryGuildRankCondition rank => rank.Component?.Entity.Id,
            MajorNodeUnlockedCondition node => node.Component?.Entity.Id,
            MajorNodeUnlockCountCondition count => count.Component?.Entity.Id,
            SlayerMasterStatisticCondition slayer => slayer.Statistic?.Component?.Entity.Id,
            _ => null
        })
    {
        ConjunctiveMinimumLevel = conjunctive && condition is LevelCondition minimum ? minimum.Level : null,
        FishingUnlockXp = conjunctive && condition is LevelCondition
            { Component: ExperienceComponent { Entity.Id: "MelvorBase:Fishing" } experience } gate &&
            gate.Level > experience.Level && gate.Level <= experience.LevelCap
            ? experience.Table?.GetXpForLevel(gate.Level) : null,
        ConditionIdentity = ReadIdentity(condition)
    };

    private static RecipeConditionIdentity? ReadIdentity(Condition condition)
    {
        // Only identify condition types whose complete native operands are available.
        // Leaving an unfamiliar condition unidentified keeps its entire clause visible.
        return condition switch
        {
            QuestCompleteCondition { Quest.Id: { } id } value => Key(value.Component, id),
            QuestActiveStepCondition { Quest.Id: { } id } value =>
                Key(value.Component, id, value.GoalIdIncomplete, step: value.Step, task: value.Task),
            QuestActiveTaskGoalCondition { Quest.Id: { } id, GoalId: not null } value =>
                Key(value.Component, id, value.GoalId, step: value.Step, task: value.Task),
            LevelCondition value => Key(value.Component, number: value.Level),
            ShopPurchaseCondition { ShopPurchase.Id: { } id } value => Key(value.Component, id, number: value.Amount),
            MasteryGuildRankCondition { Rank.Id: { } id } value => Key(value.Component, id),
            MajorNodeUnlockedCondition { MajorNode.Id: { } id } value => Key(value.Component, id),
            MajorNodeUnlockCountCondition { Constellation.Id: { } id } value => Key(value.Component, id, number: value.Count),
            SlayerMasterStatisticCondition { Statistic.Id: { } id, Master.Id: { } master } value =>
                Key(value.Statistic.Component, id, master, value.Value),
            ItemStatisticCondition { Statistic.Id: { } id, Item.Id: { } item } value =>
                Key(value.Statistic.Component, id, item, value.Value),
            ToolbeltItemEquippedCondition { Item.Id: { } id } value => Key(value.Component, id, number: value.Quantity),
            ToolbeltItemNotEquippedCondition { Item.Id: { } id } value => Key(value.Component, id),
            ItemEquippedCondition { Item.Id: { } id } value => Key(value.Component, id, number: value.Quantity),
            ItemOwnedCondition { Item.Id: { } id } value => Key(value.Component, id, number: value.Quantity, step: value.InitialQuantity),
            MaxItemOwnedCondition { Item.Id: { } id } value => Key(value.Component, id, number: value.Quantity, step: value.InitialQuantity),
            _ => null
        };

        RecipeConditionIdentity? Key(IGameComponent? component, string? target = null, string? detail = null,
            double? number = null, int? step = null, int? task = null) =>
            component is { Entity.Id: { } entity, Id: { } id }
                ? new(condition.GetType().FullName!, entity, id, target, detail, number, step, task) : null;
    }
}
