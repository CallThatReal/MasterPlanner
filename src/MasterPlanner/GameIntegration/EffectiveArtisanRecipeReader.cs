// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.ArtisanAction;
using MelvorModLoader;
using MasterPlanner.Core;

namespace MasterPlanner.GameIntegration;

internal static class EffectiveArtisanRecipeReader
{
    public static IReadOnlyList<EffectiveArtisanRecipeSnapshot>? Read(Game? game)
    {
        if (GameAccess.IsComputingOffline || game is not { IsSaveLoaded: true })
            return null;

        return Array.AsReadOnly(Enumerate(game).ToArray());
    }

    internal static IEnumerable<EffectiveArtisanRecipeSnapshot> Enumerate(Game game, bool excludeQuestRoutes = false)
    {
        foreach (var entity in game.Entities.GetAllObjects())
        foreach (var component in entity.Components.Values.OfType<ArtisanActionComponent>())
        {
            var selected = component.SelectedRecipe;
            var running = component.IsStarted ? component.CreatingRecipe : null;
            foreach (var (recipe, wrapper) in component.ActiveRecipes)
            {
                if (excludeQuestRoutes && ArtisanRecipeReader.HasQuestRequirements(recipe))
                    continue;
                yield return new EffectiveArtisanRecipeSnapshot(
                    entity.Id, recipe.Id, ReferenceEquals(wrapper, selected), ReferenceEquals(wrapper, running),
                    ReadStats(wrapper.Stats));
            }
        }

    }

    private static EffectiveArtisanRecipeStats? ReadStats(ArtisanActionStats? stats)
    {
        if (stats is null)
            return null;

        var itemCosts = stats.ItemCost?.Values.Select(node => ArtisanRecipeReader.ReadItem(node.Value)).ToArray();
        var currencyCosts = stats.CurrencyCost?.Values.Select(node => ArtisanRecipeReader.ReadCurrency(node.Value)).ToArray();
        var products = stats.Products?.Values.Select(node => ArtisanRecipeReader.ReadProduct(node.Value)).ToArray();
        return new EffectiveArtisanRecipeStats(
            itemCosts is null ? null : Array.AsReadOnly(itemCosts),
            currencyCosts is null ? null : Array.AsReadOnly(currencyCosts),
            products is null ? null : Array.AsReadOnly(products),
            stats.Interval?.Value, stats.Steps?.Value, stats.DoublingChance?.Total?.Value,
            stats.PreservationChance?.Total?.Value, stats.SkipStepChance?.Total?.Value);
    }
}
