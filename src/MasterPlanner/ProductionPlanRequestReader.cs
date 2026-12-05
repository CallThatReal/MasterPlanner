// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.ArtisanAction;
using GamesByMalcs.Melvor2.Conditions;
using GamesByMalcs.Melvor2.Data.Currencies;
using GamesByMalcs.Melvor2.Data.Items;
using GamesByMalcs.Melvor2.Entities.Bank;
using GamesByMalcs.Melvor2.Entities.Cooking;
using GamesByMalcs.Melvor2.Entities.Farming;
using GamesByMalcs.Melvor2.Entities.Herblore;
using GamesByMalcs.Melvor2.Entities.Ranching;
using GamesByMalcs.Melvor2.Entities.Shop;
using GamesByMalcs.Melvor2.Entities.Thieving;
using MelvorModLoader;
using MasterPlanner.Core;
using MasterPlanner.GameIntegration;

namespace MasterPlanner;

internal static class ProductionPlanRequestReader
{
    private static readonly ConditionalWeakTable<Game, IReadOnlyDictionary<string, List<EquipmentLootReader.Source>>> DirectLoot = new();
    public static ProductionPlanRequest? Read(Game? game, ProductionTarget target, ArtisanRecipe? selectedRecipe = null,
        CalculationModel? model = null, ProductionInventory? inventory = null, bool requireCurrentPassiveAccess = false,
        IEnumerable<ShopPurchaseSnapshot>? upgrades = null, UpgradeRouteSelection? upgradeRoutes = null) =>
        Capture(game, target, selectedRecipe, model, inventory, requireCurrentPassiveAccess, upgrades, upgradeRoutes).LastOrDefault();

    internal static IEnumerable<ProductionPlanRequest?> Capture(Game? game, ProductionTarget target,
        ArtisanRecipe? selectedRecipe = null, CalculationModel? model = null, ProductionInventory? inventory = null,
        bool requireCurrentPassiveAccess = false, IEnumerable<ShopPurchaseSnapshot>? upgrades = null,
        UpgradeRouteSelection? upgradeRoutes = null, IReadOnlyList<ArtisanRecipe>? objectiveRecipes = null,
        IEnumerable<string>? additionalAcquisitionItems = null)
    {
        if (GameAccess.IsComputingOffline || game is not { IsSaveLoaded: true })
            yield break;

        inventory ??= ReadInventory(game);
        yield return null;
        var artisan = game.Data.GetDataRegistryOutput<ArtisanRecipe>();
        var cooking = game.Data.GetDataRegistryOutput<CookingRecipe>();
        var skills = game.Entities.GetAllObjects().SelectMany(entity => entity.Components.Values.OfType<ArtisanActionComponent>()
                .SelectMany(component => component.Config.Recipes.Select(recipe => (recipe.Id, Skill: entity.Id))))
            .Concat(game.Entities.GetAllObjects().OfType<CookingEntity>()
                .SelectMany(entity => entity.Config.Recipes.Select(recipe => (recipe.Id, Skill: entity.Id))))
            .ToLookup(recipe => recipe.Id, recipe => recipe.Skill, StringComparer.Ordinal);
        yield return null;
        var definitions = new List<ArtisanRecipeSnapshot>();
        var overrides = (objectiveRecipes ?? (selectedRecipe is null ? [] : [selectedRecipe]))
            .Where(recipe => recipe is not CookingRecipe && !ArtisanRecipeReader.HasQuestRequirements(recipe)).ToArray();
        var overrideIds = overrides.Select(recipe => recipe.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var recipe in (artisan?.GetAllObjects() ?? []).Concat(cooking?.GetAllObjects() ?? [])
            .Where(recipe => !ArtisanRecipeReader.HasQuestRequirements(recipe) &&
                !overrideIds.Contains(recipe.Id))
            .Concat(overrides).DistinctBy(recipe => recipe.Id))
        {
            var skill = skills[recipe.Id].Distinct(StringComparer.Ordinal).Take(2).ToArray() is [var id] ? id : null;
            definitions.Add(ArtisanRecipeReader.ReadRecipe(recipe) with { SkillId = skill });
            yield return null;
        }

        var recipes = new List<EffectiveArtisanRecipeSnapshot>();
        foreach (var recipe in EffectiveArtisanRecipeReader.Enumerate(game, excludeQuestRoutes: true).Concat(ReadCooking(game)))
        {
            recipes.Add(recipe);
            yield return null;
        }
        var millingProducts = new HashSet<string>(StringComparer.Ordinal);
        foreach (var recipe in ReadMilling(game))
        {
            definitions.Add(recipe.Definition);
            recipes.Add(recipe.Effective);
            millingProducts.UnionWith(recipe.Definition.Products.Select(product => product.ItemId));
            yield return null;
        }
        foreach (var recipe in ReadHerblore(game).Concat(FiremakingRecipeReader.Read(game)))
        {
            definitions.Add(recipe.Definition);
            recipes.Add(recipe.Effective);
            yield return null;
        }
        var gathering = new List<GatheringActivitySnapshot>();
        foreach (var activity in GatheringSourceReader.Read(game)
            .Concat(game.Entities.GetAllObjects().OfType<ThievingEntity>().SelectMany(ThievingReader.ReadAcquisition)))
        {
            gathering.Add(activity);
            yield return null;
        }
        var shop = new List<ShopPurchaseSnapshot>();
        foreach (var purchase in ReadShopPurchases(game).Concat(upgrades ?? []))
        {
            shop.Add(purchase);
            yield return null;
        }
        var untimed = new Dictionary<string, string>(StringComparer.Ordinal);
        if (upgradeRoutes is null && target.ItemUpgradeId is null)
        {
            var loot = DirectLoot.GetValue(game, current => EquipmentLootReader.Read(current, equipmentOnly: false, directSourcesOnly: true));
            yield return null;
            var relevant = definitions.SelectMany(recipe => recipe.ItemIngredients).Select(cost => cost.ItemId)
                .Concat(recipes.SelectMany(recipe => recipe.Stats?.ItemCosts ?? []).Select(cost => cost.ItemId))
                .Concat(shop.SelectMany(purchase => purchase.ItemCosts).Select(cost => cost.ItemId))
                .Concat(additionalAcquisitionItems ?? []).Append(target.ItemId).Distinct(StringComparer.Ordinal);
            foreach (var item in relevant)
            {
                var available = loot.TryGetValue(item, out var sources)
                    ? sources.FirstOrDefault(source => source.Requirements.All(group => group?.AreMet != false)) : null;
                if (available is not null)
                    untimed[item] = $"Combat · {available.Name} ({available.Location})";
                yield return null;
            }
        }
        yield return new ProductionPlanRequest(target, inventory, recipes,
            artisan is null && cooking is null && definitions.Count == 0 ? null : definitions, gathering,
            ReadPassiveSources(game, millingProducts, requireCurrentPassiveAccess), shop, upgradeRoutes, untimed)
        { Model = model };
    }

    private static IEnumerable<(ArtisanRecipeSnapshot Definition, EffectiveArtisanRecipeSnapshot Effective)> ReadHerblore(
        Game game)
    {
        foreach (var entity in game.Entities.GetAllObjects())
        foreach (var herblore in entity.Components.Values.OfType<HerbloreActionComponent>())
        {
            var selected = herblore.SelectedRecipe;
            var running = herblore.IsStarted ? herblore.CreatingRecipe : null;
            foreach (var recipe in herblore.Config.Recipes)
            {
                if (ArtisanRecipeReader.HasQuestRequirements(recipe))
                    continue;
                var definition = new ArtisanRecipeSnapshot(recipe.Id, recipe.DisplayName.Text,
                    Array.AsReadOnly(recipe.Ingredients.Items.Select(ArtisanRecipeReader.ReadItem).ToArray()),
                    Array.AsReadOnly(recipe.Ingredients.Currencies.Select(ArtisanRecipeReader.ReadCurrency).ToArray()),
                    Array.AsReadOnly(recipe.Products.Select(ArtisanRecipeReader.ReadProduct).ToArray()),
                    recipe.BaseBottlingInterval, 1,
                    ArtisanRecipeReader.ReadRequirements(recipe, display: false),
                    ArtisanRecipeReader.ReadRequirements(recipe, display: true))
                {
                    SkillId = entity.Id,
                    BaseBrewing = new HerbloreBrewingSnapshot(null, recipe.BasePreparingInterval, recipe.BaseHeatingInterval,
                        recipe.BaseStirringInterval, recipe.BaseBottlingInterval)
                };

                EffectiveArtisanRecipeStats? effective = null;
                herblore.ActiveRecipes.TryGetValue(recipe, out var wrapper);
                if (wrapper?.Stats is { } stats)
                {
                    var items = stats.ItemCost?.Values.Select(node => ArtisanRecipeReader.ReadItem(node.Value)).ToArray();
                    var currencies = stats.CurrencyCost?.Values.Select(node => ArtisanRecipeReader.ReadCurrency(node.Value)).ToArray();
                    var products = stats.Products?.Values.Select(node => ArtisanRecipeReader.ReadProduct(node.Value)).ToArray();
                    effective = new EffectiveArtisanRecipeStats(
                        items is null ? null : Array.AsReadOnly(items),
                        currencies is null ? null : Array.AsReadOnly(currencies),
                        products is null ? null : Array.AsReadOnly(products),
                        null, null, stats.DoublingChance?.Total?.Value, stats.PreservationChance?.Total?.Value, null)
                    {
                        Herblore = new HerbloreBrewingSnapshot(wrapper.MaxBottledCount > 0 ? wrapper.MaxBottledCount : null,
                            stats.PreparingInterval?.Value, stats.HeatingInterval?.Value, stats.StirringInterval?.Value,
                            stats.BottlingInterval?.Value)
                    };
                }

                yield return (definition, new EffectiveArtisanRecipeSnapshot(entity.Id, recipe.Id,
                    wrapper is not null && ReferenceEquals(wrapper, selected),
                    wrapper is not null && ReferenceEquals(wrapper, running), effective));
            }
        }
    }

    private static IReadOnlyDictionary<string, string> ReadPassiveSources(Game game, IReadOnlySet<string> plannedMilling,
        bool requireCurrentAccess)
    {
        var crops = game.Data.GetDataRegistryOutput<FarmingRecipe>()?.GetAllObjects()
            .Where(recipe => IsEligible(recipe.Requirements, recipe.DisplayRequirements,
                recipe.Category?.Requirements, recipe.Category?.DisplayRequirements))
            .Select(recipe => recipe.Product.Item.Id) ?? [];
        var millProducts = requireCurrentAccess ? [] : game.Data.GetDataRegistryOutput<GrainMillRecipe>()?.GetAllObjects()
            .Where(recipe => IsEligible(recipe.Requirements, recipe.DisplayRequirements,
                recipe.Category?.Requirements, recipe.Category?.DisplayRequirements))
            .Select(recipe => recipe.Product.Item.Id).Where(item => !plannedMilling.Contains(item)) ?? [];
        var animalProducts = game.Data.GetDataRegistryOutput<RanchingAnimal>()?.GetAllObjects()
            .Where(animal => IsEligible(animal.Requirements, animal.DisplayRequirements,
                animal.Category?.Requirements, animal.Category?.DisplayRequirements))
            .SelectMany(animal => animal.Products).Select(product => product.Item.Id) ?? [];
        return crops.Select(item => (Item: item, Source: "Farming"))
            .Concat(millProducts.Select(item => (Item: item, Source: "Farming grain mill")))
            .Concat(animalProducts.Select(item => (Item: item, Source: "Ranching")))
            .GroupBy(product => product.Item, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => string.Join(" or ", group.Select(product => product.Source).Distinct()),
                StringComparer.Ordinal);

        bool IsEligible(params ConditionGroup?[] groups) =>
            !ArtisanRecipeReader.HasQuestRequirements(groups) && (!requireCurrentAccess || groups.All(group => group?.AreMet != false));
    }

    internal static IEnumerable<ShopPurchaseSnapshot> ReadShopPurchases(Game game, IReadOnlySet<string>? itemFilter = null)
    {
        var shop = game.Entities.GetAllObjects().OfType<ShopEntity>().FirstOrDefault()?.Shop;
        if (shop is null)
            yield break;

        foreach (var purchase in shop.Purchases.Where(purchase => purchase.Provides.Items.Count > 0 &&
                     (itemFilter is null || purchase.Provides.Items.Any(item => itemFilter.Contains(item.Item.Id)))))
        {
            if (ArtisanRecipeReader.HasQuestRequirements(purchase.Requirements, purchase.DisplayRequirements,
                    purchase.Category?.Requirements, purchase.Category?.DisplayRequirements))
                continue;
            var requirements = ArtisanRecipeReader.ReadRequirements(purchase.Requirements, purchase.DisplayRequirements,
                purchase.Category?.Requirements, purchase.Category?.DisplayRequirements);
            var remaining = purchase.DefaultBuyLimit > 0
                ? Math.Max(0L, (long)purchase.DefaultBuyLimit - shop.GetUpgradesPurchased(purchase))
                : (long?)null;
            if (shop.IsPurchased(purchase))
                remaining = 0;

            yield return new ShopPurchaseSnapshot(purchase.Id, purchase.DisplayName.Text, purchase.Subcategory?.DisplayName.Text,
                Array.AsReadOnly(purchase.Provides.Items.Select(ArtisanRecipeReader.ReadItem).ToArray()),
                Array.AsReadOnly(purchase.Costs.Items.Select(ArtisanRecipeReader.ReadItem).ToArray()),
                Array.AsReadOnly(purchase.Costs.Currencies.Select(ArtisanRecipeReader.ReadCurrency).ToArray()),
                requirements?.AreMet != false, RemainingPurchases: remaining)
            { Prerequisites = requirements?.UnmetConditions ?? [] };
        }
    }

    private static IEnumerable<(ArtisanRecipeSnapshot Definition, EffectiveArtisanRecipeSnapshot Effective)> ReadMilling(
        Game game)
    {
        var definitions = game.Data.GetDataRegistryOutput<GrainMillRecipe>()?.GetAllObjects() ?? [];
        foreach (var entity in game.Entities.GetAllObjects())
        foreach (var mill in entity.Components.Values.OfType<FarmingGrainMillComponent>())
        foreach (var recipe in definitions.Concat(mill.ActiveRecipes.Keys).DistinctBy(recipe => recipe.Id))
        {
            const string source = "Farming grain mill";
            mill.ActiveRecipes.TryGetValue(recipe, out var wrapper);
            if (ArtisanRecipeReader.HasQuestRequirements(mill.Data?.Requirements,
                    recipe.Requirements, recipe.DisplayRequirements, wrapper?.Requirements, wrapper?.DisplayRequirements,
                    recipe.Category?.Requirements, recipe.Category?.DisplayRequirements))
                continue;
            var requirements = ArtisanRecipeReader.ReadRequirements(mill.Data?.Requirements, recipe.Requirements,
                wrapper?.Requirements, recipe.Category?.Requirements);
            var displayRequirements = ArtisanRecipeReader.ReadRequirements(recipe.DisplayRequirements,
                wrapper?.DisplayRequirements, recipe.Category?.DisplayRequirements);
            var definition = new ArtisanRecipeSnapshot(recipe.Id, recipe.DisplayName.Text,
                Array.AsReadOnly(recipe.Ingredients.Items.Select(ArtisanRecipeReader.ReadItem).ToArray()),
                Array.AsReadOnly(recipe.Ingredients.Currencies.Select(ArtisanRecipeReader.ReadCurrency).ToArray()),
                [new(recipe.Product.Item.Id, recipe.Product.Quantity, 1)], 0, 1,
                mill.Data is null && requirements?.AreMet != false ? new RecipeRequirementGroup(false, []) : requirements, displayRequirements)
            { PassiveAcquisitionSource = source, SkillId = entity.Id };

            EffectiveArtisanRecipeStats? effective = null;
            if (wrapper?.Stats is { } stats)
            {
                var itemCosts = stats.ItemCost?.Values.Select(node => ArtisanRecipeReader.ReadItem(node.Value)).ToArray();
                var currencyCosts = stats.CurrencyCost?.Values.Select(node => ArtisanRecipeReader.ReadCurrency(node.Value)).ToArray();
                effective = new EffectiveArtisanRecipeStats(
                    itemCosts is null ? null : Array.AsReadOnly(itemCosts),
                    currencyCosts is null ? null : Array.AsReadOnly(currencyCosts),
                    stats.Product?.Value is { } product ? [new(product.Item.Id, product.Quantity, 1)] : null,
                    null, 1, stats.DoublingChance?.Total?.Value, stats.PreservationChance?.Total?.Value, 0);
            }

            yield return (definition, new EffectiveArtisanRecipeSnapshot(entity.Id, recipe.Id, false, false, effective));
        }
    }

    internal static ProductionInventory ReadInventory(Game game)
    {
        if (!game.Entities.TryGetObjectById("MelvorBase:Bank", out var entity) || entity is not BankEntity bank)
            return new ProductionInventory(null);

        // Use the native quantity lookup on registered items instead of deriving stock from slot flags.
        var items = game.Data.GetDataRegistryOutput<Item>()?.GetAllObjects().ToDictionary(item => item.Id,
            item => (long)bank.Inventory.GetQuantity(item), StringComparer.Ordinal);
        var currencies = game.Data.GetDataRegistryOutput<Currency>()?.GetAllObjects().ToDictionary(currency => currency.Id,
            currency => bank.Wallet.GetQuantity(currency), StringComparer.Ordinal);
        return new ProductionInventory(null, currencyBalances: currencies, itemBalances: items);
    }

    private static IEnumerable<EffectiveArtisanRecipeSnapshot> ReadCooking(Game game)
    {
        foreach (var entity in game.Entities.GetAllObjects())
        foreach (var cooking in entity.Components.Values.OfType<CookingActionComponent>())
        {
            var selected = cooking.SelectedRecipe;
            var running = cooking.IsStarted ? cooking.CreatingRecipe : null;
            foreach (var (recipe, wrapper) in cooking.ActiveRecipes)
            {
                if (ArtisanRecipeReader.HasQuestRequirements(recipe))
                    continue;
                var stats = wrapper.Stats;
                EffectiveArtisanRecipeStats? effective = null;
                if (stats is not null)
                {
                    var items = stats.ItemCost?.Values.Select(node => ArtisanRecipeReader.ReadItem(node.Value)).ToArray();
                    var currencies = stats.CurrencyCost?.Values.Select(node => ArtisanRecipeReader.ReadCurrency(node.Value)).ToArray();
                    var products = stats.Products?.Values.Select(node => ArtisanRecipeReader.ReadProduct(node.Value)).ToArray();
                    effective = new EffectiveArtisanRecipeStats(
                        items is null ? null : Array.AsReadOnly(items),
                        currencies is null ? null : Array.AsReadOnly(currencies),
                        products is null ? null : Array.AsReadOnly(products),
                        stats.Interval?.Value, 1, stats.DoublingChance?.Total?.Value,
                        stats.PreservationChance?.Total?.Value, 0)
                    {
                        Cooking = new CookingOutcomeSnapshot(stats.SuccessChance?.Value, stats.PreservationChanceOnFail?.Total?.Value)
                    };
                }

                yield return new EffectiveArtisanRecipeSnapshot(entity.Id, recipe.Id,
                    ReferenceEquals(wrapper, selected), ReferenceEquals(wrapper, running), effective);
            }
        }
    }

}
