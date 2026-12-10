// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using System.Linq;
using GamesByMalcs.Melvor2.Entities.Herblore;
using GamesByMalcs.Melvor2.Stats.Nodes;
using MasterPlanner.Core;
using MasterPlanner.GameIntegration;

namespace MasterPlanner;

internal static class HerblorePotionReader
{
    public static EffectiveArtisanRecipeStats Read(HerbloreEntity skill, HerbloreRecipe recipe,
        HerbloreActionStats stats, EffectiveArtisanRecipeStats effective)
    {
        var slots = EffectiveArtisanRecipeReader.ReadConsumableSlots(skill.Toolbelt);
        var supplies = slots
            .Where(slot => slot.Equipped?.Item.Id is "MelvorBase:HerblorePotionP1A" or "MelvorBase:HerblorePotionP2A" or
                "MelvorBase:HerblorePotionP2B" or "MelvorBase:SuperHerblorePotionP1A" or
                "MelvorBase:SuperHerblorePotionP2A" or "MelvorBase:SuperHerblorePotionP2B").ToArray();
        var dust = slots.FirstOrDefault(slot => slot.Equipped?.Item.Id == "MelvorBase:GeodeDust")?.Equipped?.Item;
        if (dust is not null)
        {
            var sources = stats.DoublingChance?.Sources?.Value;
            var total = effective.RawDoubling;
            effective = effective with
            {
                RawDoubling = sources is not null && total is { } chance &&
                    Math.Abs(chance - sources.Sum(entry => entry.Value)) < 1e-8
                    ? Math.Clamp(chance - sources.Where(entry => ReferenceEquals(entry.Source, dust)).Sum(entry => entry.Value), 0, 1)
                    : null,
                ConsumableTimingLimitation = "Geode Dust bonuses are excluded from the forecast."
            };
        }
        if (supplies is not [GamesByMalcs.Melvor2.Components.Toolbelt.ActiveToolbeltSlot slot] ||
            slot.Equipped?.Item is not { } item ||
            slot.Stats?.PreservationChance?.Total?.Value is not (>= 0 and <= 1 and var preserve) ||
            effective.Products is not [{ RawChance: 1 } product] || recipe.Products is not [var ordinary] ||
            effective.RawDoubling is not (>= 0 and <= 1 and var doubling) ||
            effective.Herblore?.RawPreparingInterval is not (>= 0 and < double.PositiveInfinity and var preparing) ||
            ReadProduct(stats.FlatProductQuantity, out var flat, out var potionFlat) == false ||
            ReadProduct(stats.PercentProductQuantity, out var percent, out var potionPercent) == false)
            return supplies.Length == 0 ? effective : effective with
            { ConsumableTimingLimitation = "Equipped Herblore potion depletion is unavailable for this setup." };

        var unboosted = Math.Truncate(Math.Max(1, (ordinary.Quantity + flat - potionFlat) * (1 + percent - potionPercent)));
        var boost = Bonus(stats.DoublingChance);
        var prepareBoost = Bonus(stats.PercentPreparingInterval);
        var ordinaryPreparing = Math.Floor(recipe.BasePreparingInterval *
            (1 + (stats.PercentPreparingInterval?.Total?.Value ?? 0) - prepareBoost) + (stats.FlatPreparingInterval?.Total?.Value ?? 0));
        var currentPreparing = Math.Floor(recipe.BasePreparingInterval *
            (1 + (stats.PercentPreparingInterval?.Total?.Value ?? 0)) + (stats.FlatPreparingInterval?.Total?.Value ?? 0));
        if (Math.Truncate(Math.Max(1, (ordinary.Quantity + flat) * (1 + percent))) != product.Quantity ||
            unboosted is < 1 or > int.MaxValue || boost > doubling || ordinaryPreparing < 0 ||
            prepareBoost != 0 && currentPreparing != preparing)
            return effective with { ConsumableTimingLimitation = "Equipped Herblore potion depletion is unavailable for this setup." };
        if (unboosted == product.Quantity && boost == 0 && prepareBoost == 0)
            return effective;
        return effective with { HerbloreSupply = new(item.Id, slot.Quantity, preserve,
            product with { Quantity = (int)unboosted }, doubling - boost, prepareBoost == 0 ? preparing : ordinaryPreparing) };

        double Bonus(ModifierStatNodes? stat) => stat?.Sources?.Value?
            .Where(entry => ReferenceEquals(entry.Source, item)).Sum(entry => entry.Value) ?? 0;

        bool ReadProduct(ModifierStatNodes? stat, out double total, out double contribution)
        {
            total = 0;
            contribution = 0;
            if (stat?.Total?.Value is not { } value || stat.Sources?.Value is not { } sources)
                return false;
            total = value;
            contribution = sources.Where(entry => ReferenceEquals(entry.Source, item)).Sum(entry => entry.Value);
            return double.IsFinite(total) && double.IsFinite(contribution) && Math.Abs(total - sources.Sum(entry => entry.Value)) < 1e-8;
        }
    }
}
