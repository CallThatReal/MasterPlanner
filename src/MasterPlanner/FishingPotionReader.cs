// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using System.Linq;
using System.Collections.Generic;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.Toolbelt;
using GamesByMalcs.Melvor2.Data.Items;
using GamesByMalcs.Melvor2.Entities.Fishing;
using GamesByMalcs.Melvor2.Modifiers;
using MasterPlanner.Core;

namespace MasterPlanner;

internal static class FishingPotionReader
{
    private sealed record Equipped(Item Item, long Quantity, double Preservation, double Doubling, double Special, double Minimum);

    private static Equipped? Find(FishingActionComponent action, FishingActionStats stats, out bool unavailable)
    {
        unavailable = false;
        if (action.Entity is not FishingEntity skill) return null;
        Equipped? result = null;
        foreach (var definition in skill.Toolbelt.Config.ToolbeltSlots)
        {
            if (!skill.Toolbelt.TryGetActiveSlot(definition, out var slot) || slot.Quantity <= 0 ||
                slot.Equipped is not { } gear || gear.Toolbelt.ConsumesOn is not { Count: > 0 }) continue;
            var effect = ProductionChainCalculator.FishingPotionEffect(gear.Item.Id);
            if (effect.Item1 == 0) continue;
            var preservation = (slot as ActiveToolbeltSlot)?.Stats?.PreservationChance?.Total?.Value;
            if (result is not null || preservation is not (>= 0 and <= 1) ||
                gear.Toolbelt.ConsumesOn.Count != 1 ||
                gear.Toolbelt.ConsumesOn[0].GetType().Name != "FishRecipeTrigger" ||
                skill.Toolbelt.GetActiveSetBonusesForItem(gear.Item).Count != 0 ||
                !Matches(stats.DoublingChance?.Sources?.Value, gear.Item, effect.Item1) ||
                !Matches(stats.IncreasedSpecialProductChance?.Sources?.Value, gear.Item, effect.Item2) ||
                !Matches(stats.PercentMinInterval?.Sources?.Value, gear.Item, effect.Item3))
            {
                unavailable = true;
                return null;
            }
            result = new(gear.Item, slot.Quantity, preservation.Value, effect.Item1, effect.Item2, effect.Item3);
        }
        return result;
    }

    private static bool Matches(System.Collections.Generic.IReadOnlySet<ModifierEntry>? sources, Item item, double expected) =>
        (sources is not null || expected == 0) &&
        Math.Abs((sources?.Where(entry => ReferenceEquals(entry.Source, item)).Sum(entry => entry.Value) ?? 0) - expected) < 1e-8;

    private static (double Minimum, double Maximum)? DepletedInterval(FishingRecipe recipe, FishingActionStats stats, Equipped potion)
    {
        if (stats.Interval?.Value is not { } live) return null;
        if (potion.Minimum == 0) return (live.Item1, live.Item2);
        if (FishingBaitReader.Total(stats.FlatMinInterval) is not { } minFlat ||
            FishingBaitReader.Total(stats.PercentMinInterval) is not { } minPercent ||
            FishingBaitReader.Total(stats.FlatMaxInterval) is not { } maxFlat ||
            FishingBaitReader.Total(stats.PercentMaxInterval) is not { } maxPercent) return null;
        var min = Math.Floor((recipe.BaseMinInterval + minFlat) * (1 + minPercent));
        var max = Math.Floor((recipe.BaseMaxInterval + maxFlat) * (1 + maxPercent));
        if (Math.Min(min, max) != live.Item1 || Math.Max(min, max) != live.Item2) return null;
        min = Math.Floor((recipe.BaseMinInterval + minFlat) * (1 + minPercent - potion.Minimum));
        return (Math.Min(min, max), Math.Max(min, max));
    }

    internal static ProductionChainCalculator.FishingLevelPotion? ReadTiming(FishingActionComponent action,
        FishingRecipe recipe, FishingActionStats stats, out bool unavailable)
    {
        var potion = Find(action, stats, out unavailable);
        if (potion is null) return null;
        if (DepletedInterval(recipe, stats, potion) is not { } tail ||
            FishingBaitRates.CastInterval(tail.Minimum, tail.Maximum) is not { } ordinary)
        {
            unavailable = true;
            return null;
        }
        return new(potion.Item.Id, potion.Quantity, potion.Preservation, ordinary);
    }

    internal static FishingCycle Read(FishingActionComponent action, FishingRecipe recipe, FishingActionStats stats,
        FishingCycle cycle, FishingBaitComponent? bait, Item? chosen)
    {
        var potion = Find(action, stats, out var unavailable);
        FishingCycle Missing() => cycle with { Limitation = "Fishing stats without the equipped potion could not be verified." };
        if (unavailable) return Missing();
        if (potion is null) return cycle;
        if (DepletedInterval(recipe, stats, potion) is not { } tail) return Missing();
        var native = bait?.SelectedBait is { } item && bait.Inventory.GetQuantity(item) > 0 ? item : null;
        double Special(Item? selected) =>
            selected is not null && FishingBaitReader.ReadModifier(action, selected) is { } modifier &&
            modifier.Stat.Name == nameof(FishingActionStats.IncreasedSpecialProductChance) ? modifier.Value : 0;
        FishingRates? Remove(FishingRates rates, Item? selected)
        {
            if (rates.RawDoubling is not { } doubling || doubling + 1e-8 < potion.Doubling) return null;
            var rows = rates.SpecialRewards;
            if (potion.Special != 0)
            {
                if (rows is null || FishingBaitReader.Total(stats.FlatSpecialProductChance) is not { } flat ||
                    FishingBaitReader.Total(stats.IncreasedSpecialProductChance) is not { } increased) return null;
                var adjusted = increased - Special(native) + Special(selected);
                var changed = rows.Select(row =>
                {
                    var definition = recipe.SpecialProducts.Where(product => product.Item.Id == row.ItemId).ToArray();
                    return definition.Length == 1 && FishingBaitRates.ChangeSpecialChance(definition[0].Chance, flat,
                        adjusted, row.Chance, -potion.Special) is { } chance ? row with { Chance = chance } : null;
                }).ToArray();
                if (changed.Any(row => row is null)) return null;
                rows = changed.Select(row => row!).ToArray();
            }
            return rates with { RawDoubling = Math.Max(0, doubling - potion.Doubling),
                RawMinimumInterval = tail.Minimum, RawMaximumInterval = tail.Maximum, SpecialRewards = rows };
        }
        if (Remove(cycle.Rates, chosen) is not { } depleted ||
            Remove(cycle.Bait?.UnbaitedRates ?? cycle.Rates, null) is not { } ordinary) return Missing();
        return cycle with { Potion = new(potion.Item.Id, potion.Quantity, potion.Preservation, depleted, ordinary) };
    }
    internal static FishingCycle CaptureOptimization(Game game, FishingActionComponent action, FishingRecipe recipe,
        FishingActionStats stats, FishingCycle cycle, FishingBaitComponent? bait)
    {
        if (cycle.Limitation is not null || action.Entity is not FishingEntity skill ||
            game.Data.GetDataRegistryOutput<Item>() is not { } items) return cycle;
        var equipped = Find(action, stats, out var unavailable);
        if (unavailable || cycle.Bait is { UnbaitedRates: null }) return cycle;
        var ordinary = cycle.Potion?.UnbaitedDepletedRates ?? cycle.Bait?.UnbaitedRates ?? cycle.Rates;
        if (ordinary.SpecialRewards is null && recipe.SpecialProducts.Count == 0)
            ordinary = ordinary with { SpecialRewards = [] };
        if (ordinary.RawDoubling is not (>= 0 and <= 1) || ordinary.SpecialRewards is not { } rewards ||
            ordinary.RawJunkConversion is not { } conversion ||
            FishingBaitReader.Total(stats.FlatFishChance) is not { } fishFlat ||
            FishingBaitReader.Total(stats.IncreasedFishChance) is not { } fishIncreased ||
            FishingBaitReader.Total(stats.FlatSpecialProductChance) is not { } specialFlat ||
            FishingBaitReader.Total(stats.IncreasedSpecialProductChance) is not { } specialIncreased ||
            FishingBaitReader.Total(stats.FlatMinInterval) is not { } minFlat ||
            FishingBaitReader.Total(stats.PercentMinInterval) is not { } minPercent ||
            FishingBaitReader.Total(stats.FlatMaxInterval) is not { } maxFlat ||
            FishingBaitReader.Total(stats.PercentMaxInterval) is not { } maxPercent) return cycle;
        var native = cycle.Bait is { } && bait?.SelectedBait is { } selected ? FishingBaitReader.ReadModifier(action, selected) : null;
        if (cycle.Bait is not null && native is null) return cycle;
        if (native?.Stat.Name == nameof(FishingActionStats.FlatFishChance)) fishFlat -= native.Value;
        if (native?.Stat.Name == nameof(FishingActionStats.IncreasedSpecialProductChance)) specialIncreased -= native.Value;
        specialIncreased -= equipped?.Special ?? 0;
        minPercent -= equipped?.Minimum ?? 0;
        var specialBases = new List<double>();
        foreach (var row in rewards)
        {
            var definitions = recipe.SpecialProducts.Where(product => product.Item.Id == row.ItemId).ToArray();
            if (definitions.Length != 1) return cycle;
            specialBases.Add(definitions[0].Chance);
        }
        var options = new List<FishingSupplyOption>();
        var slots = skill.Toolbelt.Config.ToolbeltSlots.Select(definition =>
            skill.Toolbelt.TryGetActiveSlot(definition, out var slot) ? slot : null).OfType<ActiveToolbeltSlot>()
            .Where(slot => slot.Slot.UnlockRequirements?.AreMet != false && slot.Slot.FitsType.Id == "MelvorBase:FishingPotion" &&
                (slot.Equipped is null || ProductionChainCalculator.FishingPotionIds.Contains(slot.Equipped.Item.Id))).ToArray();
        foreach (var id in ProductionChainCalculator.FishingPotionIds)
        {
            if (!items.TryGetObjectById(id, out var item) || !item.Capabilities.TryGet<ToolbeltCapability>(out var gear) ||
                !gear.CanEquipQuantity || gear.Requirements?.AreMet == false || gear.FitsInSlot?.Id != "MelvorBase:FishingPotion" ||
                skill.Toolbelt.TryGetSetBonusesForItem(item, out var sets) && sets.Count > 0 ||
                gear.ConsumesOn is not { Count: 1 } || gear.ConsumesOn[0].GetType().Name != "FishRecipeTrigger") continue;
            var effect = ProductionChainCalculator.FishingPotionEffect(id);
            var expected = new List<(string Name, double Value)> { (nameof(FishingActionStats.DoublingChance), effect.Doubling) };
            if (effect.Special != 0) expected.Add((nameof(FishingActionStats.IncreasedSpecialProductChance), effect.Special));
            if (effect.Minimum != 0) expected.Add((nameof(FishingActionStats.PercentMinInterval), effect.Minimum));
            if (gear.Bonuses is not { Global.Count: 0, CombatEffect.Count: 0 } bonuses ||
                bonuses.Component.Count != expected.Count || !expected.All(entry => bonuses.Component.Count(modifier =>
                    modifier.Stat.Name == entry.Name && Math.Abs(modifier.Value - entry.Value) < 1e-8 &&
                    modifier.Condition is null && modifier.Scaling is null && modifier.FromContext is null &&
                    modifier.LocalContext is FishingActionModifierContext scope && ReferenceEquals(scope.Component, action) &&
                    scope.Recipe is null && scope.Location is null && scope.Item is null) == 1)) continue;
            var slot = slots.FirstOrDefault(row => row.Equipped?.Item.Id == id) ?? slots.FirstOrDefault();
            if (slot is null || (slot.Stats?.PreservationChance?.Total?.Value ?? 0) is not (>= 0 and <= 1 and var preservation)) continue;
            options.Add(new(id, true, slot.Equipped?.Item.Id == id ? Math.Max(0, slot.Quantity) : 0,
                preservation, effect.Doubling, effect.Special, effect.Minimum));
        }
        if (equipped is not null && !options.Any(option => option.ItemId == equipped.Item.Id)) return cycle;
        if (bait is not null && FishingBaitReader.Total(bait.Stats?.PreservationChance) is >= 0 and <= 1 and var baitPreservation)
        {
            foreach (var item in bait.BaitItems)
            {
                if (FishingBaitReader.ReadModifier(action, item) is not { } modifier) continue;
                var option = modifier.Stat.Name switch
                {
                    nameof(FishingActionStats.FlatFishChance) when Math.Abs(modifier.Value - .03) < 1e-8 => new FishingSupplyOption(item.Id, false, 0, baitPreservation, FlatFish: modifier.Value),
                    nameof(FishingActionStats.DoublingChance) when Math.Abs(modifier.Value - .08) < 1e-8 => new FishingSupplyOption(item.Id, false, 0, baitPreservation, Doubling: modifier.Value),
                    nameof(FishingActionStats.IncreasedSpecialProductChance) when Math.Abs(modifier.Value - .20) < 1e-8 => new FishingSupplyOption(item.Id, false, 0, baitPreservation, Special: modifier.Value),
                    nameof(FishingActionStats.JunkToGP) when Math.Abs(modifier.Value - 13.8) < 1e-8 => new FishingSupplyOption(item.Id, false, 0, baitPreservation, JunkConversion: modifier.Value),
                    _ => null
                };
                if (option is not null) options.Add(option);
            }
        }
        if (cycle.Bait is { } activeBait && !options.Any(option => option.ItemId == activeBait.ItemId)) return cycle;
        if (options.Count == 0) return cycle;
        var profile = new FishingOptimizationProfile(ordinary, options.ToArray(), recipe.FishChance, fishFlat, fishIncreased,
            specialFlat, specialIncreased, specialBases.ToArray(), recipe.BaseMinInterval, minFlat, minPercent,
            recipe.BaseMaxInterval, maxFlat, maxPercent);
        var reconstructed = profile.Rates(null, null);
        var live = profile.Rates(options.FirstOrDefault(option => option.ItemId == equipped?.Item.Id),
            options.FirstOrDefault(option => option.ItemId == cycle.Bait?.ItemId));
        return MatchesRates(reconstructed, ordinary) && MatchesRates(live, cycle.Rates)
            ? cycle with { Optimization = profile } : cycle;

        static bool MatchesRates(FishingRates actual, FishingRates expected) =>
            Near(actual.RawFishChance, expected.RawFishChance) && Near(actual.RawJunkChance, expected.RawJunkChance) &&
            Near(actual.RawDoubling, expected.RawDoubling) && Near(actual.RawJunkConversion, expected.RawJunkConversion) &&
            Near(actual.RawMinimumInterval, expected.RawMinimumInterval) && Near(actual.RawMaximumInterval, expected.RawMaximumInterval) &&
            actual.SpecialRewards!.Count == (expected.SpecialRewards?.Count ?? 0) &&
            actual.SpecialRewards.Zip(expected.SpecialRewards ?? []).All(pair => Near(pair.First.Chance, pair.Second.Chance));
        static bool Near(double? a, double? b) => a is { } left && b is { } right && Math.Abs(left - right) < 1e-8;
    }

}
