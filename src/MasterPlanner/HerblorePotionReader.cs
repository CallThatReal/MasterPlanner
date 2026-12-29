// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using System.Linq;
using System.Collections.Generic;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Core;
using GamesByMalcs.Melvor2.Components.Experience;
using GamesByMalcs.Melvor2.Data.Items;
using GamesByMalcs.Melvor2.Entities.Herblore;
using GamesByMalcs.Melvor2.Components.Actions;
using GamesByMalcs.Melvor2.Components.Toolbelt;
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
        var catalyst = slots.OfType<ActiveToolbeltSlot>().FirstOrDefault(slot =>
            slot.Slot.FitsType.Id == "MelvorBase:HerbloreCatalyst");
        if (catalyst is not null)
            effective = ReadCatalyst(skill, recipe, stats, effective, catalyst);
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

    internal static EffectiveArtisanRecipeStats ReadOptimization(Game game, HerbloreEntity skill, HerbloreRecipe recipe,
        HerbloreActionStats native, EffectiveArtisanRecipeStats effective)
    {
        if (effective.ConsumableTimingLimitation is not null ||
            game.Data.GetDataRegistryOutput<Item>() is not { } items ||
            effective.Herblore is not { RawPreparingInterval: { } prepare, RawHeatingInterval: { } heat, RawStirringInterval: { } stir } ||
            effective.Products is not [{ RawChance: 1 } product] || recipe.Products is not [var basis])
            return effective;

        var toolbelt = skill.Toolbelt;
        var slots = toolbelt.Config.ToolbeltSlots.Select(definition =>
            toolbelt.TryGetActiveSlot(definition, out var slot) ? slot : null).OfType<ActiveToolbeltSlot>()
            .Where(slot => slot.Slot.UnlockRequirements?.AreMet != false).ToArray();
        var potions = new List<ProductionChainCalculator.SmithingStepSupply>();
        var catalysts = new List<HerbloreCatalystOption>();
        var flat = native.FlatProductQuantity?.Total?.Value ?? 0;
        var percent = native.PercentProductQuantity?.Total?.Value ?? 0;
        var ordinaryProduct = effective.HerbloreSupply?.OrdinaryProduct ?? product;
        var ordinaryPercent = percent - OpeningBonus(native.PercentProductQuantity, effective.HerbloreSupply?.Id);
        var ordinaryFlat = flat - OpeningBonus(native.FlatProductQuantity, effective.HerbloreSupply?.Id);
        var ordinaryPrepare = effective.HerbloreSupply?.OrdinaryPreparingInterval ?? prepare;
        var ordinaryHeat = effective.HerbloreCatalyst?.OrdinaryHeatingInterval ?? heat;
        var ordinaryStir = effective.HerbloreCatalyst?.OrdinaryStirringInterval ?? stir;

        foreach (var id in new[]
        {
            "MelvorBase:HerblorePotionP1A", "MelvorBase:HerblorePotionP2A", "MelvorBase:HerblorePotionP2B",
            "MelvorBase:SuperHerblorePotionP1A", "MelvorBase:SuperHerblorePotionP2A", "MelvorBase:SuperHerblorePotionP2B",
            "MelvorBase:SpikemossLeaf", "MelvorBase:GeodeDust", "MelvorBase:Seaweed", "MelvorBase:Soot"
        })
        {
            var isPotion = IsPotion(id);
            if (!items.TryGetObjectById(id, out var item) || !item.Capabilities.TryGet<ToolbeltCapability>(out var gear) ||
                !gear.CanEquipQuantity || gear.Requirements?.AreMet == false ||
                gear.FitsInSlot?.Id != (isPotion ? "MelvorBase:HerblorePotion" : "MelvorBase:HerbloreCatalyst") ||
                toolbelt.TryGetSetBonusesForItem(item, out var sets) && sets.Count > 0 ||
                gear.Bonuses is not { Global.Count: 0, CombatEffect.Count: 0, Component.Count: > 0 } bonuses)
                continue;
            var slot = slots.FirstOrDefault(entry => entry.Slot.FitsType == gear.FitsInSlot &&
                (entry.Equipped is null || (isPotion ? IsPotion(entry.Equipped.Item.Id) :
                    entry.Equipped.Item.Id is "MelvorBase:SpikemossLeaf" or "MelvorBase:GeodeDust" or "MelvorBase:Seaweed" or "MelvorBase:Soot")));
            if (slot is null || (slot.Stats?.PreservationChance?.Total?.Value ?? 0) is not (>= 0 and <= 1 and var preservation))
                continue;
            var quantity = slot.Equipped?.Item.Id == id ? slot.Quantity : 0;
            var values = new Dictionary<string, double>(StringComparer.Ordinal);
            var valid = true;
            foreach (var modifier in bonuses.Component)
            {
                if (modifier.Condition is not null || modifier.Scaling is not null || modifier.FromContext is not null ||
                    modifier.LocalContext is not HerbloreActionModifierContext scope || !ReferenceEquals(scope.Component, skill.Action) ||
                    scope.Item is not null || (isPotion
                        ? modifier.Stat.Name is not ("DoublingChance" or "PercentProductQuantity" or "PercentPreparingInterval")
                        : modifier.Stat.Name is not ("DoublingChance" or "PreservationChance" or "PercentHeatingInterval" or "PercentStirringInterval")))
                { valid = false; break; }
                if (scope.Recipe is not null && scope.Recipe != recipe || scope.Category is not null && scope.Category != recipe.Category)
                    continue;
                values[modifier.Stat.Name] = values.GetValueOrDefault(modifier.Stat.Name) + modifier.Value;
            }
            if (!valid || values.Count == 0)
                continue;

            var doubling = values.GetValueOrDefault("DoublingChance");
            if (isPotion && gear.ConsumesOn is [GainExperienceTrigger experience] && ReferenceEquals(experience.Component, skill.Experience) &&
                experience.Enabled && experience.Chance is null or 1 && experience.Conditions?.AreMet != false)
            {
                var output = Math.Truncate(Math.Max(1, (basis.Quantity + ordinaryFlat) *
                    (1 + ordinaryPercent + values.GetValueOrDefault("PercentProductQuantity"))));
                var interval = Interval(recipe.BasePreparingInterval, native.PercentPreparingInterval, native.FlatPreparingInterval,
                    effective.HerbloreSupply?.Id, values.GetValueOrDefault("PercentPreparingInterval"), ordinaryPrepare);
                if (output is >= 1 and <= int.MaxValue && interval >= 0)
                    potions.Add(new(id, quantity, preservation, 0, doubling)
                        { OrdinaryProduct = ordinaryProduct, BrewingPotion = new((int)output, interval) });
            }
            else if (!isPotion && gear.ConsumesOn is [GainItemTrigger gain] && ReferenceEquals(gain.Component, skill.Action) &&
                gain.Enabled && gain.Item is null && gain.MinQuantity is null && gain.MaxQuantity is null &&
                gain.Chance is > 0 and <= 1 and var chance && gain.Conditions?.AreMet != false)
            {
                var heating = Interval(recipe.BaseHeatingInterval, native.PercentHeatingInterval, native.FlatHeatingInterval,
                    effective.HerbloreCatalyst?.Id, values.GetValueOrDefault("PercentHeatingInterval"), ordinaryHeat);
                var stirring = Interval(recipe.BaseStirringInterval, native.PercentStirringInterval, native.FlatStirringInterval,
                    effective.HerbloreCatalyst?.Id, values.GetValueOrDefault("PercentStirringInterval"), ordinaryStir);
                if (heating >= 0 && stirring >= 0)
                    catalysts.Add(new(new(id, quantity, preservation, chance, doubling,
                        values.GetValueOrDefault("PreservationChance"), ordinaryHeat, ordinaryStir), heating, stirring));
            }
        }
        return effective with { SmithingOptimization = new(potions, null) { Crafting = true, Herblore = true, Catalysts = catalysts } };

        static bool IsPotion(string id) => id.StartsWith("MelvorBase:HerblorePotion", StringComparison.Ordinal) ||
            id.StartsWith("MelvorBase:SuperHerblorePotion", StringComparison.Ordinal);
        static double OpeningBonus(ModifierStatNodes? stat, string? id) => id is null ? 0 :
            stat?.Sources?.Value?.Where(source => source.Source is Item item && item.Id == id).Sum(source => source.Value) ?? 0;
        static double Interval(double basis, ModifierStatNodes? percent, ModifierStatNodes? flat, string? opening, double bonus, double ordinary) =>
            bonus == 0 ? ordinary : Math.Floor(basis * (1 + (percent?.Total?.Value ?? 0) - OpeningBonus(percent, opening) + bonus) +
                (flat?.Total?.Value ?? 0));
    }

    private static EffectiveArtisanRecipeStats ReadCatalyst(HerbloreEntity skill, HerbloreRecipe recipe,
        HerbloreActionStats stats, EffectiveArtisanRecipeStats effective, ActiveToolbeltSlot slot)
    {
        if (slot.Equipped is not { Item: { } item, Toolbelt.ConsumesOn: [GainItemTrigger trigger] } ||
            item.Id is not ("MelvorBase:GeodeDust" or "MelvorBase:SpikemossLeaf" or "MelvorBase:Seaweed" or "MelvorBase:Soot") ||
            !ReferenceEquals(trigger.Component, skill.Action) || !trigger.Enabled || trigger.Item is not null ||
            trigger.MinQuantity is not null || trigger.MaxQuantity is not null || trigger.Conditions?.AreMet == false ||
            trigger.Chance is not (> 0 and <= 1 and var chance) ||
            (slot.Stats?.PreservationChance?.Total?.Value ?? 0) is not (>= 0 and <= 1 and var preservation) ||
            effective.Herblore is not { RawHeatingInterval: { } heating, RawStirringInterval: { } stirring })
            return effective with { ConsumableTimingLimitation = "Equipped Herblore catalyst depletion is unavailable for this setup." };

        double Bonus(ModifierStatNodes? stat) => stat?.Sources?.Value?
            .Where(entry => ReferenceEquals(entry.Source, item)).Sum(entry => entry.Value) ?? 0;

        var heatBonus = Bonus(stats.PercentHeatingInterval);
        var stirBonus = Bonus(stats.PercentStirringInterval);
        var ordinaryHeating = heatBonus == 0 ? heating : Math.Floor(recipe.BaseHeatingInterval *
            (1 + (stats.PercentHeatingInterval?.Total?.Value ?? 0) - heatBonus) + (stats.FlatHeatingInterval?.Total?.Value ?? 0));
        var ordinaryStirring = stirBonus == 0 ? stirring : Math.Floor(recipe.BaseStirringInterval *
            (1 + (stats.PercentStirringInterval?.Total?.Value ?? 0) - stirBonus) + (stats.FlatStirringInterval?.Total?.Value ?? 0));
        return effective with
        {
            HerbloreCatalyst = new(item.Id, slot.Quantity, preservation, chance, Bonus(stats.DoublingChance),
                Bonus(stats.PreservationChance), ordinaryHeating, ordinaryStirring)
        };
    }
}
