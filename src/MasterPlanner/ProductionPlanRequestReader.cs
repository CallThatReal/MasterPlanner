// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using System.Collections.Generic;
using System.Linq;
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
    public static ProductionPlanRequest? Read(Game? game, ProductionTarget target, ArtisanRecipe? selectedRecipe = null,
        CalculationModel? model = null, ProductionInventory? inventory = null, bool requireCurrentPassiveAccess = false,
        IEnumerable<ShopPurchaseSnapshot>? upgrades = null, UpgradeRouteSelection? upgradeRoutes = null) =>
        Capture(game, target, selectedRecipe, model, inventory, requireCurrentPassiveAccess, upgrades, upgradeRoutes).LastOrDefault();

    internal static IEnumerable<ProductionPlanRequest?> Capture(Game? game, ProductionTarget target,
        ArtisanRecipe? selectedRecipe = null, CalculationModel? model = null, ProductionInventory? inventory = null,
        bool requireCurrentPassiveAccess = false, IEnumerable<ShopPurchaseSnapshot>? upgrades = null,
        UpgradeRouteSelection? upgradeRoutes = null, IReadOnlyList<ArtisanRecipe>? objectiveRecipes = null,
        IEnumerable<string>? additionalAcquisitionItems = null, IEnumerable<string>? additionalCurrencies = null,
        IEnumerable<ProductionTarget>? alternativeTargets = null,
        (string SkillId, LevelSupplySnapshot Supplies)? levelSupplies = null, bool huntingPreparation = false)
    {
        if (GameAccess.IsComputingOffline || game is not { IsSaveLoaded: true })
            yield break;

        var artisan = game.Data.GetDataRegistryOutput<ArtisanRecipe>();
        var cooking = game.Data.GetDataRegistryOutput<CookingRecipe>();
        var catalog = NativeResourceCatalog.For(game);
        var artisanDefinitions = catalog.Definitions(artisan, artisan?.Count ?? 0, () => artisan!.GetAllObjects());
        var cookingDefinitions = catalog.Definitions(cooking, cooking?.Count ?? 0, () => cooking!.GetAllObjects());
        var skills = catalog.RecipeOwners(game);
        yield return null;
        var definitions = new List<ArtisanRecipeSnapshot>();
        var nativeDefinitions = new List<ArtisanRecipe>();
        var overrides = (objectiveRecipes ?? (selectedRecipe is null ? [] : [selectedRecipe]))
            .Where(recipe => recipe is not CookingRecipe && !ArtisanRecipeReader.HasQuestRequirements(recipe)).ToArray();
        var overrideIds = overrides.Select(recipe => recipe.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var recipe in artisanDefinitions.Concat<ArtisanRecipe>(cookingDefinitions)
            .Where(recipe => !ArtisanRecipeReader.HasQuestRequirements(recipe) &&
                !overrideIds.Contains(recipe.Id))
            .Concat(overrides).DistinctBy(recipe => recipe.Id))
        {
            var skill = skills[recipe.Id].Take(2).ToArray() is [var id] ? id : null;
            nativeDefinitions.Add(recipe);
            definitions.Add(catalog.Definition(recipe) with { SkillId = skill });
            yield return null;
        }

        var cookingTargets = (alternativeTargets ?? []).Prepend(target)
            .Where(candidate => candidate.SourceSkillId == "MelvorBase:Cooking")
            .Where(candidate => candidate.SourceRecipeId is not null)
            .ToLookup(candidate => candidate.SourceRecipeId!, StringComparer.Ordinal);
        var recipes = new List<EffectiveArtisanRecipeSnapshot>();
        var optimizeSmithing = (alternativeTargets ?? []).Prepend(target).Any(candidate => candidate.SourceSkillId == "MelvorBase:Smithing") ||
            levelSupplies?.SkillId == "MelvorBase:Smithing";
        var optimizeCrafting = (alternativeTargets ?? []).Prepend(target).Any(candidate => candidate.SourceSkillId is "MelvorBase:Crafting" or "MelvorBase:Beastcrafting" or "MelvorBase:Fletching" or "MelvorBase:Runecrafting" or "MelvorBase:Herblore") ||
            levelSupplies?.SkillId is "MelvorBase:Crafting" or "MelvorBase:Beastcrafting" or "MelvorBase:Fletching" or "MelvorBase:Runecrafting" or "MelvorBase:Herblore";
        foreach (var recipe in EffectiveArtisanRecipeReader.Enumerate(game, excludeQuestRoutes: true, levelSkillId: levelSupplies?.SkillId,
                includeSmithingOptimization: optimizeSmithing, includeCraftingOptimization: optimizeCrafting)
            .Concat(ReadCooking(game, cookingTargets, target.SourceSkillId == "MelvorBase:Thieving")))
        {
            recipes.Add(levelSupplies is { } level && recipe.EntityId == level.SkillId && recipe.Stats is { } stats
                ? recipe with { Stats = level.Supplies.WithCapturedQuantities(stats) } : recipe);
            yield return null;
        }
        var millingProducts = new HashSet<string>(StringComparer.Ordinal);
        foreach (var recipe in ReadMilling(game))
        {
            definitions.Add(recipe.Definition);
            recipes.Add(levelSupplies is { } level && recipe.Effective.EntityId == level.SkillId && recipe.Effective.Stats is { } stats
                ? recipe.Effective with { Stats = level.Supplies.WithCapturedQuantities(stats) } : recipe.Effective);
            millingProducts.UnionWith(recipe.Definition.Products.Select(product => product.ItemId));
            yield return null;
        }
        var optimizeFiremaking = (alternativeTargets ?? []).Prepend(target).Any(candidate =>
            candidate.SourceSkillId == "MelvorBase:Firemaking");
        foreach (var recipe in ReadHerblore(game, target.SourceSkillId == "MelvorBase:Herblore" || levelSupplies?.SkillId == "MelvorBase:Herblore").Concat(FiremakingRecipeReader.Read(game, optimizeFiremaking)))
        {
            definitions.Add(recipe.Definition);
            recipes.Add(levelSupplies is { } level && recipe.Effective.EntityId == level.SkillId && recipe.Effective.Stats is { } stats
                ? recipe.Effective with { Stats = level.Supplies.WithCapturedQuantities(stats) } : recipe.Effective);
            yield return null;
        }
        ProductionChainCalculator.ProductionDependencies? recursiveDependencies = null;
        if (levelSupplies is null && target.SourceRecipeId is not null)
            foreach (var step in ProductionChainCalculator.ScanDependencies(
                (alternativeTargets ?? []).Prepend(target), [], [], definitions, recipes, [], [], null))
            {
                recursiveDependencies = step;
                yield return null;
            }
        var recursiveProducts = recursiveDependencies?.Items;
        if (recursiveDependencies?.Recipes is { Count: > 0 } reachable)
        {
            var pendingProfiles = recipes.Where(row => reachable.Contains(row.RecipeId) &&
                    row.Stats is { SmithingOptimization: null } && row.Stats.Cooking?.Optimization is null)
                .Select(row => row.RecipeId).ToHashSet(StringComparer.Ordinal);
            var indices = recipes.Select((recipe, index) => (recipe, index)).Where(entry => pendingProfiles.Contains(entry.recipe.RecipeId))
                .ToLookup(entry => (entry.recipe.EntityId, entry.recipe.RecipeId), entry => entry.index);
            foreach (var effective in EffectiveArtisanRecipeReader.Enumerate(game, excludeQuestRoutes: true,
                    includeSmithingOptimization: true, includeCraftingOptimization: true, recipeIds: pendingProfiles)
                .Concat(ReadCooking(game, cookingTargets, false, pendingProfiles))
                .Concat(ReadHerblore(game, true, pendingProfiles).Select(row => row.Effective)))
            {
                if (effective.Stats is { SmithingOptimization: not null } || effective.Stats?.Cooking?.Optimization is not null)
                    foreach (var index in indices[(effective.EntityId, effective.RecipeId)])
                        recipes[index] = effective;
                yield return null;
            }
        }
        if (!optimizeFiremaking && recursiveDependencies?.Recipes is { Count: > 0 } firemakingRecipes &&
            recipes.Any(row => row.EntityId == "MelvorBase:Firemaking" && firemakingRecipes.Contains(row.RecipeId)))
        {
            var indices = recipes.Select((recipe, index) => (recipe, index))
                .Where(entry => entry.recipe.EntityId == "MelvorBase:Firemaking")
                .ToDictionary(entry => entry.recipe.RecipeId, entry => entry.index, StringComparer.Ordinal);
            foreach (var (definition, effective) in FiremakingRecipeReader.Read(game, optimize: true, recipeIds: firemakingRecipes))
            {
                if ((!definition.IsFiremakingEventAcquisition || firemakingRecipes.Contains(effective.RecipeId)) &&
                    effective.Stats?.SmithingOptimization?.Firemaking is { EventItem: null or "MelvorBase:Firefly" } &&
                    indices.TryGetValue(effective.RecipeId, out var index))
                    recipes[index] = effective;
                yield return null;
            }
        }
        var gathering = new List<GatheringActivitySnapshot>();
        foreach (var activity in GatheringSourceReader.Read(game, includeHuntingSetups: true, huntingPreparation: huntingPreparation,
                runitePilot: target.SourceSkillId == "MelvorBase:Smithing",
                rabbitPilot: target.SourceSkillId == "MelvorBase:Cooking" && cookingTargets.Count > 0, recursiveProducts: recursiveProducts)
            .Concat(game.Entities.GetAllObjects().OfType<ThievingEntity>().SelectMany(skill => ThievingReader.ReadAcquisition(skill, target.SourceSkillId == "MelvorBase:Thieving", game, recursiveProducts))))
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
        var definitionUnavailable = artisan is null && cooking is null && definitions.Count == 0;
        var cookingSupplies = recipes.SelectMany(row => row.Stats?.Cooking?.Optimization?.Options ?? []).Select(option => option.Id)
            .Concat(additionalAcquisitionItems?.Where(id => id == ProductionChainCalculator.CookingMitts ||
                ProductionChainCalculator.IsCookingPotion(id)) ?? []).Distinct().ToArray();
        var recursiveSupplies = gathering.SelectMany(source => source.Cycle switch
        {
            MiningCycle { Optimization: { } profile } => profile.Options.Select(supply => supply.ItemId)
                .Where(ProductionChainCalculator.IsMiningPotion),
            HuntingCycle { Optimization: { } profile } => profile.Options.Select(supply => supply.ItemId),
            WoodcuttingCycle { Optimization: { } profile } => profile.Options.Select(supply => supply.ItemId),
            FishingCycle { Optimization: { } profile } => profile.Options.Select(supply => supply.ItemId),
            ThievingCycle { Training.Optimization: { } profile } => profile.Options.Select(supply => supply.Supply.Id),
            _ => []
        });
        if (target.SourceSkillId == "MelvorBase:Thieving")
            recursiveSupplies = recursiveSupplies.Concat(recipes
                .SelectMany(row => row.Stats?.Cooking?.Optimization?.Options ?? []).Select(supply => supply.Id));
        var smithingSupplies = recipes.SelectMany(row => row.Stats?.SmithingOptimization?.Potions ?? []).Select(option => option.Id)
                .Concat(recipes.SelectMany(row => row.Stats?.SmithingOptimization?.Chisels ?? []).Select(tool => tool.SupplyId))
                .Concat(recipes.Select(row => row.Stats?.SmithingOptimization?.RuneTool).OfType<RuneOutputSupply>().Select(tool => tool.Id))
                .Concat(recipes.SelectMany(row => row.Stats?.SmithingOptimization?.Catalysts ?? []).Select(option => option.Supply.Id))
                .Concat(recipes.SelectMany(row => row.Stats?.SmithingOptimization?.Firemaking?.Options ?? []).Select(option => option.Charge.ItemId))
                .Concat(recipes.Any(row => row.Stats?.SmithingOptimization?.Scarstone is not null) ? [SmithingScarstoneSupply.ItemId] : [])
                .Distinct().ToArray();
        var farmingHerbs = target.SourceSkillId is "MelvorBase:Herblore" or "MelvorBase:Astrology" or "MelvorBase:Mining" or "MelvorBase:Woodcutting" or "MelvorBase:Fishing" or "MelvorBase:Thieving" or "MelvorBase:Agility" ||
            cookingSupplies.Any(ProductionChainCalculator.IsCookingPotion) || smithingSupplies.Any(ProductionChainCalculator.IsSmithingPotion) || optimizeCrafting || optimizeFiremaking
            ? FarmingHerbReader.Read(game) : null;
        // Base outputs alone cannot establish the candidate set. Discover effective outputs before narrowing.
        ProductionChainCalculator.ProductionDependencies? dependencies = null;
        if (!definitionUnavailable && upgrades is null && upgradeRoutes is null &&
            (!requireCurrentPassiveAccess || additionalAcquisitionItems is not null) &&
            (objectiveRecipes is null || alternativeTargets is not null))
        {
            foreach (var step in ProductionChainCalculator.ScanDependencies((alternativeTargets ?? []).Prepend(target),
                (additionalAcquisitionItems ?? []).Concat(cookingSupplies).Concat(smithingSupplies).Concat(recursiveSupplies), additionalCurrencies ?? [],
                definitions, recipes, gathering, shop, farmingHerbs))
            {
                dependencies = step;
                yield return null;
            }
        }
        for (var index = 0; index < nativeDefinitions.Count; index++)
        {
            if (dependencies is null || dependencies.Recipes.Contains(definitions[index].RecipeId))
            {
                definitions[index] = ArtisanRecipeReader.WithCurrentRequirements(nativeDefinitions[index], definitions[index]);
                yield return null;
            }
        }
        if (inventory is null)
        {
            if (dependencies is null)
                inventory = ReadInventory(game);
            else if (game.Entities.TryGetObjectById("MelvorBase:Bank", out var entity) && entity is BankEntity bank)
            {
                var itemBalances = new Dictionary<string, long>(StringComparer.Ordinal);
                var currencyBalances = new Dictionary<string, long>(StringComparer.Ordinal);
                var items = game.Data.GetDataRegistryOutput<Item>();
                var currencies = game.Data.GetDataRegistryOutput<Currency>();
                var compostItems = farmingHerbs?.Patches.Select(patch => patch.SelectedCompostItemId).OfType<string>() ?? [];
                // Arena tickets are budgeted from bank stock without resolving ticket acquisition.
                var balanceOnlyItems = target.SourceSkillId == "MelvorBase:Agility"
                    ? new[] { AgilityProgressionReader.ArenaTicketId } : Array.Empty<string>();
                foreach (var id in dependencies.Items.Concat(farmingHerbs?.SeedItems ?? []).Concat(compostItems)
                    .Concat(balanceOnlyItems).Distinct(StringComparer.Ordinal))
                {
                    if (items?.TryGetObjectById(id, out var item) == true)
                        itemBalances.Add(id, bank.Inventory.GetQuantity(item));
                    yield return null;
                }
                foreach (var id in dependencies.Currencies)
                {
                    if (currencies?.TryGetObjectById(id, out var currency) == true)
                        currencyBalances.Add(id, bank.Wallet.GetQuantity(currency));
                    yield return null;
                }
                inventory = new ProductionInventory(null, currencies is null ? null : currencyBalances,
                    items is null ? null : itemBalances);
            }
            else
                inventory = new ProductionInventory(null);
        }
        var untimed = new Dictionary<string, string>(StringComparer.Ordinal);
        if (upgradeRoutes is null && target.ItemUpgradeId is null)
        {
            var loot = catalog.DirectLoot(game);
            yield return null;
            var relevant = definitions.SelectMany(recipe => recipe.ItemIngredients).Select(cost => cost.ItemId)
                .Concat(recipes.SelectMany(recipe => recipe.Stats?.ItemCosts ?? []).Select(cost => cost.ItemId))
                .Concat(shop.SelectMany(purchase => purchase.ItemCosts).Select(cost => cost.ItemId))
                .Concat(additionalAcquisitionItems ?? []).Concat(farmingHerbs?.Plantings.Select(planting => planting.SeedId) ?? [])
                .Append(target.ItemId)
                .Where(item => dependencies is null || dependencies.Items.Contains(item)).Distinct(StringComparer.Ordinal);
            foreach (var item in relevant)
            {
                var available = loot.TryGetValue(item, out var sources)
                    ? sources.FirstOrDefault(source => source.Requirements.All(group => group?.AreMet != false)) : null;
                if (available is not null)
                    untimed[item] = available.Unit == EquipmentLoot.Unit.DungeonCompletion
                        ? $"Dungeon completion · {available.Location}" : $"Combat · {available.Name} ({available.Location})";
                yield return null;
            }
        }
        var passive = ReadPassiveSources(game, millingProducts, requireCurrentPassiveAccess);
        var fishingTraining = gathering.Select(row => row.FishingTraining).OfType<FishingTrainingMethod>().ToArray();
        if (dependencies is not null)
        {
            definitions.RemoveAll(row => !dependencies.Recipes.Contains(row.RecipeId));
            recipes.RemoveAll(row => !dependencies.Recipes.Contains(row.RecipeId));
            gathering.RemoveAll(row => !dependencies.Items.Contains(row.ItemId));
            shop.RemoveAll(row => !row.Products.Any(product => dependencies.Items.Contains(product.ItemId)));
            passive = passive.Where(row => dependencies.Items.Contains(row.Key)).ToDictionary(StringComparer.Ordinal);
        }
        yield return new ProductionPlanRequest(target, inventory, recipes, definitionUnavailable ? null : definitions,
            gathering, passive, shop, upgradeRoutes, untimed)
        { Model = model, FishingUnlockTraining = fishingTraining, FarmingHerbs = farmingHerbs };
    }

    internal static IEnumerable<(ArtisanRecipeSnapshot Definition, EffectiveArtisanRecipeSnapshot Effective)> ReadHerblore(
        Game game, bool optimize = false, IReadOnlySet<string>? recipeIds = null)
    {
        foreach (var entity in game.Entities.GetAllObjects())
        foreach (var herblore in entity.Components.Values.OfType<HerbloreActionComponent>())
        {
            var selected = herblore.SelectedRecipe;
            var running = herblore.IsStarted ? herblore.CreatingRecipe : null;
            foreach (var recipe in herblore.Config.Recipes)
            {
                if (recipeIds is not null && !recipeIds.Contains(recipe.Id) || ArtisanRecipeReader.HasQuestRequirements(recipe))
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
                    if (entity is HerbloreEntity skill)
                    {
                        effective = HerblorePotionReader.Read(skill, recipe, stats, effective);
                        if (optimize)
                            effective = HerblorePotionReader.ReadOptimization(game, skill, recipe, stats, effective);
                    }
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
        var catalog = NativeResourceCatalog.For(game);
        var farming = game.Data.GetDataRegistryOutput<FarmingRecipe>();
        var milling = requireCurrentAccess ? null : game.Data.GetDataRegistryOutput<GrainMillRecipe>();
        var ranching = game.Data.GetDataRegistryOutput<RanchingAnimal>();
        var crops = catalog.Definitions(farming, farming?.Count ?? 0, () => farming!.GetAllObjects())
            .Where(recipe => IsEligible(recipe.Requirements, recipe.DisplayRequirements,
                recipe.Category?.Requirements, recipe.Category?.DisplayRequirements))
            .Select(recipe => recipe.Product.Item.Id);
        var millProducts = requireCurrentAccess ? [] : catalog.Definitions(milling, milling?.Count ?? 0, () => milling!.GetAllObjects())
            .Where(recipe => IsEligible(recipe.Requirements, recipe.DisplayRequirements,
                recipe.Category?.Requirements, recipe.Category?.DisplayRequirements))
            .Select(recipe => recipe.Product.Item.Id).Where(item => !plannedMilling.Contains(item));
        var animalProducts = catalog.Definitions(ranching, ranching?.Count ?? 0, () => ranching!.GetAllObjects())
            .Where(animal => IsEligible(animal.Requirements, animal.DisplayRequirements,
                animal.Category?.Requirements, animal.Category?.DisplayRequirements))
            .SelectMany(animal => animal.Products).Select(product => product.Item.Id);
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

        var catalog = NativeResourceCatalog.For(game);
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

            var definition = catalog.Purchase(shop, purchase, () => new ShopPurchaseSnapshot(purchase.Id, "", null,
                Array.AsReadOnly(purchase.Provides.Items.Select(ArtisanRecipeReader.ReadItem).ToArray()),
                Array.AsReadOnly(purchase.Costs.Items.Select(ArtisanRecipeReader.ReadItem).ToArray()),
                Array.AsReadOnly(purchase.Costs.Currencies.Select(ArtisanRecipeReader.ReadCurrency).ToArray()), false));
            yield return definition with
            {
                Name = purchase.DisplayName.Text,
                Section = purchase.Subcategory?.DisplayName.Text,
                IsUnlocked = requirements?.AreMet != false,
                RemainingPurchases = remaining,
                Prerequisites = requirements?.UnmetConditions ?? []
            };
        }
    }

    private static IEnumerable<(ArtisanRecipeSnapshot Definition, EffectiveArtisanRecipeSnapshot Effective)> ReadMilling(
        Game game)
    {
        var registry = game.Data.GetDataRegistryOutput<GrainMillRecipe>();
        var definitions = NativeResourceCatalog.For(game).Definitions(registry, registry?.Count ?? 0, () => registry!.GetAllObjects());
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

    internal static long? ReadItemBalance(Game game, string id) =>
        game.Entities.TryGetObjectById("MelvorBase:Bank", out var entity) && entity is BankEntity bank &&
        game.Data.GetDataRegistryOutput<Item>()?.TryGetObjectById(id, out var item) == true
            ? bank.Inventory.GetQuantity(item) : null;

    internal static ProductionInventory ReadInventory(Game game)
    {
        if (!game.Entities.TryGetObjectById("MelvorBase:Bank", out var entity) || entity is not BankEntity bank)
            return new ProductionInventory(null);

        // Use the native quantity lookup on registered items instead of deriving stock from slot flags.
        var itemRegistry = game.Data.GetDataRegistryOutput<Item>();
        var currencyRegistry = game.Data.GetDataRegistryOutput<Currency>();
        var catalog = NativeResourceCatalog.For(game);
        var items = itemRegistry is null ? null : catalog.Definitions(itemRegistry, itemRegistry.Count, itemRegistry.GetAllObjects)
            .ToDictionary(item => item.Id, item => (long)bank.Inventory.GetQuantity(item), StringComparer.Ordinal);
        var currencies = currencyRegistry is null ? null : catalog.Definitions(currencyRegistry, currencyRegistry.Count, currencyRegistry.GetAllObjects)
            .ToDictionary(currency => currency.Id, currency => bank.Wallet.GetQuantity(currency), StringComparer.Ordinal);
        return new ProductionInventory(null, currencyBalances: currencies, itemBalances: items);
    }

    private static IEnumerable<EffectiveArtisanRecipeSnapshot> ReadCooking(Game game, ILookup<string, ProductionTarget> optionalTargets, bool sushiPilot,
        IReadOnlySet<string>? recipeIds = null)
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
                    if ((recipeIds?.Contains(recipe.Id) == true || optionalTargets.Contains(recipe.Id) || sushiPilot &&
                            products?.Any(product => product.ItemId == "MelvorBase:GlowingSushi") == true) && entity is CookingEntity skill && stats.Proficiency?.Value is >= 0 and var proficiency &&
                        stats.Difficulty?.Value is >= 0 and var difficulty &&
                        stats.SuccessChance?.Value is { } chance &&
                        Math.Abs(chance - ProductionChainCalculator.CookingSuccess(proficiency, difficulty)) < 1e-7)
                    {
                        var options = CookingConsumableReader.Read(game, skill, recipe, stats, out var unreconciled);
                        if (options.Length > 0)
                            effective = effective with { Cooking = effective.Cooking! with
                            {
                                Optimization = new(proficiency - options.Where(option => option.Equipped > 0).Sum(option => option.Proficiency),
                                    difficulty, options)
                            } };
                        else if (unreconciled)
                            effective = effective with
                            {
                                ConsumableTimingLimitation = "Uses current Cooking equipment bonuses. Depletion of this equipped setup is not estimated."
                            };
                    }
                }

                yield return new EffectiveArtisanRecipeSnapshot(entity.Id, recipe.Id,
                    ReferenceEquals(wrapper, selected), ReferenceEquals(wrapper, running), effective);
            }
        }
    }

}
