// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.ArtisanAction;
using GamesByMalcs.Melvor2.Components.Toolbelt;
using GamesByMalcs.Melvor2.Entities.Beastcrafting;
using GamesByMalcs.Melvor2.Entities.Smithing;
using GamesByMalcs.Melvor2.Entities.Crafting;
using GamesByMalcs.Melvor2.Entities.Fletching;
using GamesByMalcs.Melvor2.Entities.Runecrafting;
using GamesByMalcs.Melvor2.Data.Items;
using GamesByMalcs.Melvor2.Stats.Nodes;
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

    internal static IEnumerable<EffectiveArtisanRecipeSnapshot> Enumerate(Game game, bool excludeQuestRoutes = false,
        string? levelSkillId = null)
    {
        foreach (var entity in game.Entities.GetAllObjects())
        foreach (var component in entity.Components.Values.OfType<ArtisanActionComponent>())
        {
            var selected = component.SelectedRecipe;
            var running = component.IsStarted ? component.CreatingRecipe : null;
            var smithing = entity as SmithingEntity;
            var toolbelt = entity switch
            {
                CraftingEntity craft => craft.Toolbelt,
                FletchingEntity fletch => fletch.Toolbelt,
                RunecraftingEntity rune => rune.Toolbelt,
                BeastcraftingEntity beast => beast.Toolbelt,
                _ => null
            };
            var artisanSlots = toolbelt is null ? [] : ReadConsumableSlots(toolbelt);
            var equipped = smithing is null ? [] : ReadSmithingConsumables(smithing)
                .Where(potion => SmithingPotion(potion.Id) is not null).ToArray();
            foreach (var (recipe, wrapper) in component.ActiveRecipes)
            {
                if (excludeQuestRoutes && ArtisanRecipeReader.HasQuestRequirements(recipe))
                    continue;
                var stats = toolbelt is not null ? ReadStepArtisanStats(wrapper, component, artisanSlots, entity.Id == levelSkillId) :
                    ReadStats(wrapper.Stats, smithing: smithing is not null);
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
        ReadConsumables(skill.Toolbelt);

    internal static (string Id, int Quantity, double? Preservation)[] ReadConsumables(ToolbeltComponent toolbelt) =>
        ReadConsumableSlots(toolbelt)
            .Select(slot => (slot!.Equipped!.Item.Id, slot.Quantity,
                (slot as ActiveToolbeltSlot)?.Stats?.PreservationChance?.Total?.Value)).ToArray();

    internal static IActiveToolbeltSlot[] ReadConsumableSlots(ToolbeltComponent toolbelt) =>
        toolbelt.Config.ToolbeltSlots.Select(slot => toolbelt.TryGetActiveSlot(slot, out var active) ? active : null)
            .Where(slot => slot is { Quantity: > 0, Equipped.Toolbelt.CanEquipQuantity: true, Equipped.Toolbelt.ConsumesOn.Count: > 0 })
            .OfType<IActiveToolbeltSlot>().ToArray();

    internal static EffectiveArtisanRecipeStats? ReadStepArtisanStats(ActiveArtisanRecipe wrapper, ArtisanActionComponent action,
        IReadOnlyList<IActiveToolbeltSlot> slots, bool levelForecast = false)
    {
        var native = wrapper.Stats;
        var stats = ReadStats(native, smithing: true);
        if (action.Entity is RunecraftingEntity && native is not null && stats is not null)
            return ReadRuneSupply(wrapper.Recipe, action, native, stats, slots, levelForecast);
        var beastcrafting = action.Entity is BeastcraftingEntity;
        EffectiveArtisanRecipeStats? WithDepletionLimitation() => stats is null ? null : stats with
        {
            ConsumableTimingLimitation = "Uses current equipment bonuses. Depletion of this equipped setup is not estimated."
        };
        if (slots.Count > 1 ||
            slots.Any(slot => slot.Equipped?.Toolbelt.ConsumesOn?.Any(trigger => trigger is not PerformStepTrigger) == true) ||
            beastcrafting && slots.Count > 0 && slots is not [{ Equipped.Item.Id: "MelvorBase:BeastcraftingPotionP1A" }])
            return WithDepletionLimitation();
        if (native is null || stats is null || slots is not [ActiveToolbeltSlot slot] ||
            slot.Equipped is not { Item: { } item, Toolbelt.ConsumesOn: [PerformStepTrigger trigger] } ||
            !ReferenceEquals(trigger.Component, action) || !trigger.Enabled || trigger.Conditions?.AreMet == false ||
            stats.Steps is not > 0 || stats.Steps < trigger.MinRecipeSteps ||
            trigger.Recipe is { } recipe && recipe != wrapper.Recipe ||
            trigger.Category is { } category && category != wrapper.Recipe.Category ||
            trigger.Subcategory is { } subcategory && subcategory != wrapper.Recipe.Subcategory)
            return stats;
        if (trigger.Chance is not (null or 1) ||
            slot.Stats?.PreservationChance?.Total?.Value is not (>= 0 and <= 1 and var preservation))
            return beastcrafting ? WithDepletionLimitation() : stats;

        // Attribute only active native modifier sources. Other trigger types and modifiers
        // require a different depletion model.
        double Bonus(ModifierStatNodes? nodes) => nodes?.Sources?.Value?
            .Where(entry => ReferenceEquals(entry.Source, item)).Sum(entry => entry.Value) ?? 0;
        var skip = Bonus(native.SkipStepChance);
        var doubling = Bonus(native.DoublingChance);
        var materialPreservation = Bonus(native.PreservationChance);
        if (skip == 0 && doubling == 0 && materialPreservation == 0)
            return stats;
        if (skip < 0 || doubling < 0 || materialPreservation < 0 ||
            beastcrafting && (doubling != 0 || materialPreservation != 0) ||
            Bonus(native.FlatSteps) != 0 || Bonus(native.FlatInterval) != 0 || Bonus(native.PercentInterval) != 0 ||
            Bonus(native.PercentIngredientCost) != 0 || Bonus(native.Experience?.FlatXPGained) != 0 ||
            Bonus(native.Experience?.PercentXPGained) != 0 ||
            native.FlatProductQuantity?.Sources?.Values.Any(node => node.Value.Any(entry => ReferenceEquals(entry.Source, item))) == true ||
            native.PercentProductQuantity?.Sources?.Values.Any(node => node.Value.Any(entry => ReferenceEquals(entry.Source, item))) == true)
            return beastcrafting ? WithDepletionLimitation() : stats;
        return stats with { SmithingSupply = new(item.Id, slot.Quantity, preservation, skip, doubling, materialPreservation) };
    }

    private static EffectiveArtisanRecipeStats ReadRuneSupply(ArtisanRecipe recipe, ArtisanActionComponent action,
        ArtisanActionStats native, EffectiveArtisanRecipeStats stats, IReadOnlyList<IActiveToolbeltSlot> slots, bool levelForecast)
    {
        bool Applies(CreateRecipeTrigger trigger) => ReferenceEquals(trigger.Component, action) &&
            (trigger.Recipe is null || trigger.Recipe == recipe) &&
            (trigger.Category is null || trigger.Category == recipe.Category) &&
            (trigger.Subcategory is null || trigger.Subcategory == recipe.Subcategory) &&
            trigger.Conditions?.AreMet != false;

        if (slots.Count == 0)
            return stats;
        var limitation = "Uses current Runecrafting bonuses. Depletion of this equipped setup is not estimated.";
        if (levelForecast)
        {
            // The Meteorite Runegrafter can contribute doubling outside its charge-triggering rune recipes.
            var supplyNames = slots.Select(slot => slot.Equipped).Where(equipped => equipped is { Item: { } item } &&
                (equipped.Toolbelt.ConsumesOn?.Any(trigger => trigger is not CreateRecipeTrigger recipeTrigger || Applies(recipeTrigger)) == true ||
                    native.DoublingChance?.Sources?.Value?.Any(source => ReferenceEquals(source.Source, item) && source.Value != 0) == true ||
                    native.FlatProductQuantity?.Sources?.Values.Any(node =>
                        node.Value.Any(source => ReferenceEquals(source.Source, item) && source.Value != 0)) == true))
                .Select(equipped => equipped!.Item.DisplayName.GetPluralText(1)).ToArray();
            if (supplyNames.Length == 0)
                return stats;
            limitation = $"Uses current bonuses from {string.Join(", ", supplyNames)}. Depletion is not estimated.";
        }
        var limited = stats with
        {
            ConsumableTimingLimitation = limitation
        };
        if (slots is not [ActiveToolbeltSlot slot] ||
            slot.Equipped is not { Item.Id: "MelvorBase:RunecraftingPotionP1A", Item: { } item,
                Toolbelt.ConsumesOn: [CreateRecipeTrigger trigger] })
            return limited;
        if (!Applies(trigger))
            return stats;
        if (!trigger.Enabled || trigger.Chance is not (null or 1) ||
            slot.Stats?.PreservationChance?.Total?.Value is not (>= 0 and <= 1 and var preservation) ||
            stats.Products is not [{ RawChance: 1 } effective] || recipe.Products is not [var basis] ||
            native.FlatProductQuantity?.Sources?.Values is not [var sources] ||
            native.FlatProductQuantity.Totals?.Values is not [var flat] ||
            native.PercentProductQuantity?.Totals?.Values is not [{ Value: 0 }] ||
            effective.Quantity != basis.Quantity + Math.Truncate(flat.Value) ||
            !stats.RawDoubling.HasValue)
            return limited;
        var bonus = sources.Value.Where(entry => ReferenceEquals(entry.Source, item)).Sum(entry => entry.Value);
        var ordinary = basis.Quantity + Math.Truncate(flat.Value - bonus);
        if (bonus <= 0 || ordinary < 1 || ordinary >= effective.Quantity)
            return limited;
        return stats with
        {
            RuneSupply = new(item.Id, slot.Quantity, preservation, effective with { Quantity = (int)ordinary }, effective.Quantity)
        };
    }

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
