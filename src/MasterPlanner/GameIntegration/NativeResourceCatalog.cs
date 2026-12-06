// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.ArtisanAction;
using GamesByMalcs.Melvor2.Entities.Cooking;
using GamesByMalcs.Melvor2.Entities.Fishing;
using MasterPlanner.Core;

namespace MasterPlanner.GameIntegration;

// Game-thread only. Cache definition membership and relationships, never effective wrappers or eligibility.
internal sealed class NativeResourceCatalog(object data, object entities, int entityCount, int namespaceCount)
{
    private static readonly ConditionalWeakTable<Game, NativeResourceCatalog> Catalogs = new();
    private readonly object _data = data;
    private readonly object _entities = entities;
    private readonly int _entityCount = entityCount;
    private readonly int _namespaceCount = namespaceCount;
    private readonly Dictionary<Type, (object Registry, int Count, object Rows)> _registries = [];
    private readonly Dictionary<ArtisanRecipe, ArtisanRecipeSnapshot> _recipes = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<object, ShopPurchaseSnapshot> _purchases = new(ReferenceEqualityComparer.Instance);
    private object? _shop;
    private IReadOnlyDictionary<string, List<EquipmentLootReader.Source>>? _directLoot;
    private ILookup<string, string>? _recipeOwners;
    private (object Config, int Count, IReadOnlyDictionary<string, FishingRecipe> Rows)? _fishing;

    internal static NativeResourceCatalog For(Game game)
    {
        if (Catalogs.TryGetValue(game, out var catalog) &&
            ReferenceEquals(catalog._data, game.Data) && ReferenceEquals(catalog._entities, game.Entities) &&
            catalog._entityCount == game.Entities.Count && catalog._namespaceCount == game.Data.Namespaces.Count)
            return catalog;
        Catalogs.Remove(game);
        catalog = new(game.Data, game.Entities, game.Entities.Count, game.Data.Namespaces.Count);
        Catalogs.Add(game, catalog);
        return catalog;
    }

    internal static void Invalidate() => Catalogs.Clear();

    internal IReadOnlyDictionary<string, FishingRecipe> FishingDefinitions(FishingActionComponent action)
    {
        var recipes = action.Config.Recipes;
        if (_fishing is { } cached && ReferenceEquals(cached.Config, action.Config) && cached.Count == recipes.Count)
            return cached.Rows;
        var rows = recipes.DistinctBy(recipe => recipe.Id, StringComparer.Ordinal)
            .ToDictionary(recipe => recipe.Id, StringComparer.Ordinal);
        _fishing = (action.Config, recipes.Count, rows);
        return rows;
    }

    internal IReadOnlyList<T> Definitions<T>(object? registry, int count, Func<IEnumerable<T>> read)
    {
        if (_registries.TryGetValue(typeof(T), out var cached))
        {
            if (ReferenceEquals(cached.Registry, registry) && cached.Count == count)
                return (IReadOnlyList<T>)cached.Rows;
            _registries.Remove(typeof(T));
            _recipes.Clear();
            _purchases.Clear();
            _recipeOwners = null;
            _directLoot = null;
            _fishing = null;
        }
        if (registry is null)
            return [];
        var rows = Array.AsReadOnly(read().ToArray());
        _registries.Add(typeof(T), (registry, count, rows));
        return rows;
    }

    internal ILookup<string, string> RecipeOwners(Game game) => _recipeOwners ??=
        game.Entities.GetAllObjects().SelectMany(entity => entity.Components.Values.OfType<ArtisanActionComponent>()
                .SelectMany(component => component.Config.Recipes.Select(recipe => (recipe.Id, Skill: entity.Id))))
            .Concat(game.Entities.GetAllObjects().OfType<CookingEntity>()
                .SelectMany(entity => entity.Config.Recipes.Select(recipe => (recipe.Id, Skill: entity.Id))))
            .Distinct().ToLookup(recipe => recipe.Id, recipe => recipe.Skill, StringComparer.Ordinal);

    internal ArtisanRecipeSnapshot Definition(ArtisanRecipe recipe)
    {
        if (!_recipes.TryGetValue(recipe, out var definition))
            _recipes.Add(recipe, definition = ArtisanRecipeReader.ReadDefinition(recipe));
        return definition;
    }

    internal ShopPurchaseSnapshot Purchase(object shop, object purchase, Func<ShopPurchaseSnapshot> read)
    {
        if (!ReferenceEquals(_shop, shop))
        {
            _shop = shop;
            _purchases.Clear();
        }
        if (!_purchases.TryGetValue(purchase, out var definition))
            _purchases.Add(purchase, definition = read());
        return definition;
    }

    internal IReadOnlyDictionary<string, List<EquipmentLootReader.Source>> DirectLoot(Game game) =>
        _directLoot ??= EquipmentLootReader.Read(game, equipmentOnly: false, directSourcesOnly: true);
}
