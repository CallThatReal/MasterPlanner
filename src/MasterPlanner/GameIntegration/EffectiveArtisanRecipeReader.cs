// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.ArtisanAction;
using GamesByMalcs.Melvor2.Components.Toolbelt;
using GamesByMalcs.Melvor2.Entities.Smithing;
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
            var smithing = entity as SmithingEntity;
            var equipped = smithing is null ? [] : ReadSmithingConsumables(smithing)
                .Where(potion => SmithingPotion(potion.Id) is not null).ToArray();
            foreach (var (recipe, wrapper) in component.ActiveRecipes)
            {
                if (excludeQuestRoutes && ArtisanRecipeReader.HasQuestRequirements(recipe))
                    continue;
                var stats = ReadStats(wrapper.Stats, smithing: smithing is not null);
                if (stats is not null && equipped is [var potion] && potion.Preservation is >= 0 and <= 1 and var preservation &&
                    SmithingPotion(potion.Id) is { } effect && recipe.Steps >= effect.MinimumSteps)
                    stats = stats with { SmithingSupply = new(potion.Id, potion.Quantity, preservation, effect.Skip,
                        recipe.Category?.Id == "MelvorBase:Smelting" ? effect.SmeltingDoubling : 0, effect.MaterialPreservation) };
                yield return new EffectiveArtisanRecipeSnapshot(
                    entity.Id, recipe.Id, ReferenceEquals(wrapper, selected), ReferenceEquals(wrapper, running), stats);
            }
        }

    }

    internal static (string Id, int Quantity, double? Preservation)[] ReadSmithingConsumables(SmithingEntity skill) =>
        skill.Toolbelt.Config.ToolbeltSlots.Select(slot => skill.Toolbelt.TryGetActiveSlot(slot, out var active) ? active : null)
            .Where(slot => slot is { Quantity: > 0, Equipped.Toolbelt.CanEquipQuantity: true, Equipped.Toolbelt.ConsumesOn.Count: > 0 })
            .Select(slot => (slot!.Equipped!.Item.Id, slot.Quantity,
                (slot as ActiveToolbeltSlot)?.Stats?.PreservationChance?.Total?.Value)).ToArray();

    private static (int MinimumSteps, double Skip, double SmeltingDoubling, double MaterialPreservation)? SmithingPotion(string id) =>
        id switch
        {
            "MelvorBase:SmithingPotionP1A" => (2, .05, 0, 0),
            "MelvorBase:SmithingPotionP2A" => (2, .10, 0, 0),
            "MelvorBase:SmithingPotionP2B" => (1, .05, .10, 0),
            "MelvorBase:SuperSmithingPotionP1A" => (1, .10, .10, 0),
            "MelvorBase:SuperSmithingPotionP2A" => (1, .15, .10, 0),
            "MelvorBase:SuperSmithingPotionP2B" => (1, .10, .10, .10),
            _ => null
        };

    internal static EffectiveArtisanRecipeStats? ReadStats(ArtisanActionStats? stats, bool smithing = false)
    {
        if (stats is null)
            return null;

        var itemCosts = stats.ItemCost?.Values.Select(node => ArtisanRecipeReader.ReadItem(node.Value)).ToArray();
        var currencyCosts = stats.CurrencyCost?.Values.Select(node => ArtisanRecipeReader.ReadCurrency(node.Value)).ToArray();
        var products = stats.Products?.Values.Select(node =>
        {
            var product = ArtisanRecipeReader.ReadProduct(node.Value);
            // Native artisan rewards treat a chance above one as guaranteed.
            return smithing && product.RawChance is > 1 and < double.PositiveInfinity
                ? product with { RawChance = 1 } : product;
        }).ToArray();
        return new EffectiveArtisanRecipeStats(
            itemCosts is null ? null : Array.AsReadOnly(itemCosts),
            currencyCosts is null ? null : Array.AsReadOnly(currencyCosts),
            products is null ? null : Array.AsReadOnly(products),
            stats.Interval?.Value, stats.Steps?.Value, stats.DoublingChance?.Total?.Value,
            stats.PreservationChance?.Total?.Value, stats.SkipStepChance?.Total?.Value) { SkipOnEachStep = smithing };
    }
}
