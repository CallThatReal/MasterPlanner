// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using System.Linq;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.Toolbelt;
using GamesByMalcs.Melvor2.Data.Items;
using GamesByMalcs.Melvor2.Entities.Cooking;
using GamesByMalcs.Melvor2.Entities.Cooking.Triggers;
using MasterPlanner.Core;

namespace MasterPlanner;

internal static class CookingConsumableReader
{
    internal static ProductionChainCalculator.CookingSupply[] Read(Game game, CookingEntity skill, CookingRecipe recipe,
        CookingActionStats stats, out bool unreconciled)
    {
        unreconciled = false;
        var items = game.Data.GetDataRegistryOutput<Item>();
        if (items is null || !CookingActionStats.ModifiableStats.TryGetValue("FlatProficiency", out var proficiency))
            return [];
        var slots = skill.Toolbelt.Config.ToolbeltSlots
            .Select(definition => skill.Toolbelt.TryGetActiveSlot(definition, out var slot) ? slot : null)
            .OfType<ActiveToolbeltSlot>().ToArray();
        var supported = slots.Where(slot => slot.Quantity > 0 && slot.Equipped is
            { Toolbelt.ConsumesOn.Count: > 0, Toolbelt.Bonuses: not null }).ToArray();
        foreach (var slot in supported)
        {
            var equipped = slot.Equipped!;
            if (!CookingConsumable(equipped.Item.Id) ||
                !ReadProfile(equipped.Toolbelt, out var bonus) ||
                skill.Toolbelt.GetActiveSetBonusesForItem(equipped.Item).Count != 0 ||
                !Attributed(equipped.Item, bonus) ||
                bonus > 0 && slot.Stats?.PreservationChance?.Total?.Value is not (>= 0 and <= 1))
            {
                unreconciled = true;
                return [];
            }
        }
        return ProductionChainCalculator.CookingPotionIds.Prepend(ProductionChainCalculator.CookingMitts)
            .Select(Candidate).OfType<ProductionChainCalculator.CookingSupply>().ToArray();

        bool Attributed(Item item, double bonus) =>
            stats.FlatProficiency?.Sources?.Value is { } sources &&
            stats.FlatProficiency.Total?.Value is { } total &&
            Math.Abs(total - sources.Sum(entry => entry.Value)) <= 1e-8 &&
            Math.Abs(bonus - sources.Where(entry => ReferenceEquals(entry.Source, item)).Sum(entry => entry.Value)) <= 1e-8;

        bool ReadProfile(ToolbeltCapability capability, out double bonus)
        {
            bonus = 0;
            if (!capability.CanEquipQuantity || capability.Requirements?.AreMet == false ||
                capability.Bonuses is not { Global.Count: 0, CombatEffect.Count: 0, Component.Count: > 0 } values ||
                capability.ConsumesOn is not { Count: > 0 } triggers ||
                triggers.Any(trigger => trigger is not CookRecipeTrigger))
                return false;
            foreach (var value in values.Component)
            {
                if (value.Stat.StatsClassId != proficiency.StatsClassId || value.Stat.Name != proficiency.Name ||
                    value.Condition is not null || value.Scaling is not null || value.FromContext is not null ||
                    value.LocalContext is not CookingActionModifierContext scope || scope.Item is not null ||
                    !double.IsFinite(value.Value) || value.Value <= 0)
                    return false;
                if ((scope.Component is null || ReferenceEquals(scope.Component, skill.Action)) &&
                    (scope.Category is null || scope.Category.Id == recipe.Category?.Id) &&
                    (scope.Recipe is null || scope.Recipe.Id == recipe.Id))
                    bonus += value.Value;
            }
            var matching = triggers.OfType<CookRecipeTrigger>().Where(trigger => trigger.Enabled &&
                ReferenceEquals(trigger.Component, skill.Action) &&
                (trigger.Recipe is null || trigger.Recipe.Id == recipe.Id) &&
                (trigger.Category is null || trigger.Category.Id == recipe.Category?.Id) &&
                (trigger.Subcategory is null || trigger.Subcategory.Id == recipe.Subcategory?.Id)).ToArray();
            return bonus == 0 ? matching.Length == 0 :
                matching is [{ Conditions: null or { Conditions.Count: 0 }, Chance: null or 1 }];
        }

        ProductionChainCalculator.CookingSupply? Candidate(string id)
        {
            if (!items.TryGetObjectById(id, out var item) ||
                !item.Capabilities.TryGet<ToolbeltCapability>(out var capability) ||
                skill.Toolbelt.TryGetSetBonusesForItem(item, out var sets) && sets.Count > 0 ||
                !ReadProfile(capability, out var bonus) || bonus <= 0)
                return null;
            var slot = slots.FirstOrDefault(slot => slot.Equipped?.Item.Id == id) ??
                slots.FirstOrDefault(slot => slot.Slot.FitsType == capability.FitsInSlot &&
                    slot.Slot.UnlockRequirements?.AreMet != false &&
                    (slot.Equipped is null || slot.Equipped is { } occupied &&
                        (occupied.Toolbelt.Bonuses is null ||
                            ProductionChainCalculator.IsCookingPotion(id) && ProductionChainCalculator.IsCookingPotion(occupied.Item.Id)) &&
                        skill.Toolbelt.GetActiveSetBonusesForItem(occupied.Item).Count == 0));
            if (slot is null)
                return null;
            var active = slot.Equipped?.Item.Id == id && slot.Quantity > 0;
            var preservation = active ? slot.Stats?.PreservationChance?.Total?.Value : 0;
            return preservation is >= 0 and <= 1 ?
                new(id, active ? slot.Quantity : 0, bonus, preservation.Value) : null;
        }

        static bool CookingConsumable(string id) =>
            id == ProductionChainCalculator.CookingMitts || ProductionChainCalculator.IsCookingPotion(id);
    }
}
