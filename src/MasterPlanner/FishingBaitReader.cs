// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using System.Linq;
using GamesByMalcs.Melvor2.Data.Items;
using GamesByMalcs.Melvor2.Entities.Fishing;
using GamesByMalcs.Melvor2.Modifiers;
using GamesByMalcs.Melvor2.Stats.Nodes;
using MasterPlanner.Core;

namespace MasterPlanner;

internal static class FishingBaitReader
{
    internal static FishingBaitComponent? FindComponent(FishingActionComponent action) =>
        action.Entity.Components.Values.OfType<FishingBaitComponent>()
            .OrderByDescending(component => component.SelectedBait is not null).FirstOrDefault();

    internal static FishingCycle ApplySelection(FishingActionComponent action, ActiveFishingRecipe wrapper,
        FishingBaitComponent bait, FishingCycle cycle, Item? chosen)
    {
        if (chosen?.Id == bait.SelectedBait?.Id)
            return cycle;

        var unbaited = cycle.Bait is { Stock: > 0 } nativeSupply ? nativeSupply.UnbaitedRates : cycle.Rates;
        if (unbaited is null)
            return Unavailable("Fishing stats without the native bait could not be verified.");

        if (chosen is null)
            return FishingPotionReader.Read(action, wrapper.Recipe, wrapper.Stats, cycle with { Rates = unbaited, Bait = null }, bait, null);
        var stock = bait.Inventory.GetQuantity(chosen);
        if (stock <= 0)
            return FishingPotionReader.Read(action, wrapper.Recipe, wrapper.Stats, cycle with { Rates = unbaited, Bait = null }, bait, null);

        var native = cycle.Bait is { Stock: > 0 } ? bait.SelectedBait : null;
        var rates = ChangeBait(action, wrapper.Recipe, wrapper.Stats, bait, cycle.Rates, native, chosen);
        return rates is not null
            ? FishingPotionReader.Read(action, wrapper.Recipe, wrapper.Stats,
                cycle with { Rates = rates, Bait = new(chosen.Id, stock, 1, unbaited, Total(bait.Stats?.PreservationChance)) }, bait, chosen)
            : Unavailable("Fishing stats for the selected bait could not be verified.");

        FishingCycle Unavailable(string reason) => cycle with { Limitation = reason };
    }

    public static FishingRates? WithoutBait(FishingActionComponent action, FishingRecipe recipe,
        FishingActionStats stats, FishingBaitComponent bait, Item item, FishingRates live) =>
        ChangeBait(action, recipe, stats, bait, live, item, null);

    // These verified modifier identities can change rewards without changing cast XP or timing.
    internal static bool AffectsOnlyRewards(FishingActionComponent action, Item item) => ReadModifier(action, item)?.Stat.Name is
        nameof(FishingActionStats.FlatFishChance) or nameof(FishingActionStats.DoublingChance) or
        nameof(FishingActionStats.JunkToGP) or nameof(FishingActionStats.IncreasedSpecialProductChance);

    private static FishingRates? ChangeBait(FishingActionComponent action, FishingRecipe recipe,
        FishingActionStats stats, FishingBaitComponent bait, FishingRates live, Item? native, Item? chosen)
    {
        var remove = native is null ? null : ReadModifier(action, native);
        var add = chosen is null ? null : ReadModifier(action, chosen);
        if (native is not null && remove is null || chosen is not null && add is null)
            return null;

        var result = live;
        foreach (var statName in new[] { remove?.Stat.Name, add?.Stat.Name }.OfType<string>().Distinct(StringComparer.Ordinal))
        {
            var node = statName switch
            {
                nameof(FishingActionStats.FlatFishChance) => stats.FlatFishChance,
                nameof(FishingActionStats.DoublingChance) => stats.DoublingChance,
                nameof(FishingActionStats.JunkToGP) => stats.JunkToGP,
                nameof(FishingActionStats.IncreasedSpecialProductChance) => stats.IncreasedSpecialProductChance,
                _ => null
            };
            if (node?.Sources?.Value is not { } sources || Total(node) is not { } total ||
                !Near(total, sources.Sum(entry => entry.Value)))
                return null;

            var nativeDefinition = remove?.Stat.Name == statName ? remove : null;
            var applied = sources.Where(entry =>
                (bait.SelectedBait is not null && ReferenceEquals(entry.Source, bait.SelectedBait)) ||
                ReferenceEquals(entry.Source, bait) ||
                (nativeDefinition is not null && ReferenceEquals(entry.BaseValue, nativeDefinition))).Sum(entry => entry.Value);
            if (!Near(applied, nativeDefinition?.Value ?? 0))
                return null;

            var change = (add?.Stat.Name == statName ? add.Value : 0) - applied;
            var adjusted = total + change;
            if (Near(adjusted, 0))
                adjusted = 0;
            switch (statName)
            {
                case nameof(FishingActionStats.DoublingChance):
                    if (adjusted is not (>= 0 and <= 1) || live.RawDoubling is not { } doubling || !Near(doubling, total))
                        return null;
                    result = result with { RawDoubling = adjusted };
                    break;
                case nameof(FishingActionStats.JunkToGP):
                    if (adjusted < 0 || live.RawJunkConversion is not { } conversion || !Near(conversion, total))
                        return null;
                    result = result with { RawJunkConversion = adjusted };
                    break;
                case nameof(FishingActionStats.FlatFishChance):
                    if (live.RawFishChance is not { } fish || live.RawJunkChance is not { } junk ||
                        !Near(fish + junk, 1) || Total(stats.IncreasedFishChance) is not { } increased ||
                        FishingBaitRates.ChangeFishChance(recipe.FishChance, total, increased, fish, change) is not { } probability)
                        return null;
                    result = result with { RawFishChance = probability, RawJunkChance = 1 - probability };
                    break;
                case nameof(FishingActionStats.IncreasedSpecialProductChance):
                    if (live.SpecialRewards is not { } effective || Total(stats.FlatSpecialProductChance) is not { } flat ||
                        effective.Count != recipe.SpecialProducts.Count)
                        return null;
                    var rows = effective.ToArray();
                    for (var index = 0; index < rows.Length; index++)
                    {
                        var row = rows[index];
                        var definitions = recipe.SpecialProducts.Where(product => product.Item.Id == row.ItemId).ToArray();
                        if (definitions.Length != 1 || effective.Count(product => product.ItemId == row.ItemId) != 1 ||
                            FishingBaitRates.ChangeSpecialChance(definitions[0].Chance, flat, total, row.Chance, change) is not { } chance)
                            return null;
                        rows[index] = row with { Chance = chance };
                    }
                    result = result with { SpecialRewards = Array.AsReadOnly(rows) };
                    break;
            }
        }

        return result;
    }

    internal static ComponentModifierValue? ReadModifier(FishingActionComponent action, Item item)
    {
        if (!item.Capabilities.TryGet<FishingBaitCapability>(out var capability) ||
            capability.Bonuses is not { Global.Count: 0, CombatEffect.Count: 0, Component.Count: 1 } bonuses)
            return null;
        var modifier = bonuses.Component[0];
        if (!FishingActionStats.ModifiableStats.TryGetValue(modifier.Stat.Name, out var registered) ||
            registered.StatsClassId != modifier.Stat.StatsClassId ||
            modifier.Condition is not null || modifier.FromContext is not null || modifier.Scaling is not null ||
            !double.IsFinite(modifier.Value) ||
            modifier.LocalContext is not FishingActionModifierContext scope || !ReferenceEquals(scope.Component, action) ||
            scope.Recipe is not null || scope.Location is not null || scope.Item is not null)
            return null;
        return modifier;
    }

    internal static double? Total(ModifierStatNodes? node) =>
        node?.Total?.Value is { } value && double.IsFinite(value) ? value :
        node?.Sources?.Value?.Count == 0 ? 0 : null;

    private static bool Near(double a, double b) => Math.Abs(a - b) <= 1e-9;
}
