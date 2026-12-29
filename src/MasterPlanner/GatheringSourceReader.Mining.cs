// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2.Data.Items;
using GamesByMalcs.Melvor2.Components.Toolbelt;
using GamesByMalcs.Melvor2.Components.Toolbelt.Conditions;
using GamesByMalcs.Melvor2.Core;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.Experience;
using GamesByMalcs.Melvor2.Conditions;
using GamesByMalcs.Melvor2.Entities.Mining.Triggers;
using GamesByMalcs.Melvor2.Entities.Mining;
using GamesByMalcs.Melvor2.Modifiers;
using GamesByMalcs.Melvor2.Stats.Nodes;
using MasterPlanner.Core;

namespace MasterPlanner;

internal static partial class GatheringSourceReader
{
    private static bool IsFiniteMiningSupply(string id) => id is
        "MelvorBase:MiningPotionP1A" or "MelvorBase:MiningPotionP2A" or "MelvorBase:MiningPotionP2B" or
        "MelvorBase:SuperMiningPotionP1A" or "MelvorBase:SuperMiningPotionP2A" or "MelvorBase:SuperMiningPotionP2B" or
        "MelvorBase:ThornbackSpikedNails" or "MelvorBase:AncientStoneSplint";

    private static MiningOptimizationProfile? ReadMiningOptimization(Game game, MiningEntity skill, MiningActionComponent action,
        MiningRecipe recipe, MiningActionStats stats, IReadOnlyList<(Item Item, MiningFiniteSupply Supply)> equipped,
        MiningFiniteProfile? finite, IReadOnlyList<GatheringReward> rewards, string? limitation)
    {
        if (game.Data.GetDataRegistryOutput<Item>() is not { } items || stats.PercentIncreaseRockBreakChance?.Total?.Value is not { } breakModifier ||
            stats.FlatInterval?.Total?.Value is not { } flat || stats.PercentInterval?.Total?.Value is not { } percent ||
            stats.Interval?.Value is not > 0 || stats.ProductQuantity?.Value is not > 0 || stats.Experience?.XpToAdd?.Value is not > 0 ||
            stats.DoublingChance?.Total?.Value is not (>= 0 and <= 1) || stats.MinimumProspecting?.Value is not (>= 0 and <= 1)) return null;
        var category = recipe.Category?.Id ?? "";
        var removed = equipped.Select(entry => ProductionChainCalculator.MiningEffect(entry.Item.Id, category)).ToArray();
        breakModifier -= removed.Sum(effect => effect.Chance);
        flat -= removed.Sum(effect => effect.Interval);
        var interval = Math.Floor((recipe.BaseInterval + flat) * (1 + percent));
        if (interval < Constants.TickInterval) return null;
        interval = Math.Round(interval / Constants.TickInterval) * Constants.TickInterval;
        var ordinary = finite?.Profiles[0] ?? new MiningDepletedStats(interval, stats.Experience!.XpToAdd!.Value,
            stats.ProductQuantity!.Value, stats.DoublingChance!.Total!.Value, new(stats.RockBreakChance?.Value, stats.MinimumProspecting?.Value,
                stats.ShatterChance?.Total?.Value, stats.AdditionalProductQuantityChance?.Total?.Value)
                { Rewards = new(GoldValue(recipe.Product.Item), rewards, limitation) });
        if (ordinary.Cycle.RawBreakChance is not { } chance || Math.Abs(chance - Math.Clamp(recipe.BaseProductChance * (1 + breakModifier), 0, 1)) > 1e-8 ||
            ordinary.Interval != interval || finite is null && Math.Abs(stats.Interval!.Value - Math.Floor((recipe.BaseInterval + flat) * (1 + percent))) > 1e-8)
            return null;
        var geodeMultiplier = 1d;
        var baseDrops = recipe.RandomProductsPerHit;
        for (var index = 0; baseDrops is not null && index < baseDrops.Count; index++)
            if (baseDrops[index].Item.Id == "MelvorBase:Geode")
            {
                var totals = stats.PercentOnHitItemChance?.Totals?.Values;
                var flats = stats.FlatOnHitItemChance?.Totals?.Values;
                if (totals is null || index >= totals.Count || flats is null || index >= flats.Count ||
                    index >= rewards.Count || rewards[index].ItemId != "MelvorBase:Geode") return null;
                geodeMultiplier = 1 + totals[index].Value;
                if (Math.Abs(rewards[index].Chance - (baseDrops[index].Chance + flats[index].Value) * geodeMultiplier) > 1e-8) return null;
                break;
            }
        var slots = skill.Toolbelt.Config.ToolbeltSlots.Select(definition => skill.Toolbelt.TryGetActiveSlot(definition, out var slot) ? slot : null)
            .OfType<ActiveToolbeltSlot>().Where(slot => slot.Slot.UnlockRequirements?.AreMet != false).ToArray();
        var utilitySlots = slots.Where(slot => slot.Slot.FitsType.Id == "MelvorBase:MiningUtility" &&
            (slot.Equipped is null || IsFiniteMiningSupply(slot.Equipped.Item.Id))).ToArray();
        var options = new List<MiningFiniteSupply>();
        foreach (var id in ProductionChainCalculator.MiningPotionIds.Concat([ProductionChainCalculator.MiningNails, ProductionChainCalculator.MiningSplint]))
        {
            if (!items.TryGetObjectById(id, out var item) || !item.Capabilities.TryGet<ToolbeltCapability>(out var gear) ||
                !gear.CanEquipQuantity || gear.Requirements?.AreMet == false ||
                skill.Toolbelt.TryGetSetBonusesForItem(item, out var sets) && sets.Count > 0 ||
                !MatchesDefinition(id, gear)) continue;
            var potion = ProductionChainCalculator.IsMiningPotion(id);
            var eligibleSlots = potion ? slots.Where(slot => slot.Slot.FitsType.Id == "MelvorBase:MiningPotion" &&
                (slot.Equipped is null || ProductionChainCalculator.IsMiningPotion(slot.Equipped.Item.Id))) : utilitySlots;
            var selected = eligibleSlots.FirstOrDefault(slot => slot.Equipped?.Item.Id == id) ?? eligibleSlots.FirstOrDefault();
            if (selected is null || (selected.Stats?.PreservationChance?.Total?.Value ?? 0) is not (>= 0 and <= 1 and var preservation)) continue;
            options.Add(new(id, selected.Equipped?.Item.Id == id ? Math.Max(0, selected.Quantity) : 0, preservation, id == ProductionChainCalculator.MiningNails));
        }
        if (equipped.Any(entry => options.All(option => option.ItemId != entry.Item.Id))) return null;
        return options.Count == 0 ? null : new(category, ordinary, recipe.BaseProductChance, breakModifier, recipe.BaseInterval,
            flat, percent, geodeMultiplier, Constants.TickInterval, utilitySlots.Length, options.ToArray());

        bool MatchesDefinition(string id, ToolbeltCapability gear)
        {
            var expected = new List<(string Name, string? Category, string? Item, double Amount)>();
            foreach (var scope in new[] { "MelvorBase:Ore", "MelvorBase:Essence", "MelvorBase:Gem" })
            {
                var effect = ProductionChainCalculator.MiningEffect(id, scope);
                if (effect.Chance != 0) expected.Add(("PercentIncreaseRockBreakChance", scope, null, effect.Chance));
                if (effect.Quantity != 0) expected.Add(("FlatProductQuantity", scope, null, effect.Quantity));
            }
            var any = ProductionChainCalculator.MiningEffect(id, null);
            if (any.Prospecting != 0) expected.Add(("FlatMinimumProspecting", null, null, any.Prospecting));
            if (any.Interval != 0) expected.Add(("FlatInterval", null, null, any.Interval));
            if (any.Geode != 0) expected.Add(("FlatOnHitItemChance", null, "MelvorBase:Geode", any.Geode));
            if (gear.Bonuses is not { Global.Count: 0, CombatEffect.Count: 0 } bonuses || bonuses.Component.Count != expected.Count ||
                expected.Any(entry => bonuses.Component.Count(value => value.Stat.Name == entry.Name && Math.Abs(value.Value - entry.Amount) < 1e-8 &&
                    value.Condition is null && value.Scaling is null && value.FromContext is null &&
                    value.LocalContext is MiningActionModifierContext scope && ReferenceEquals(scope.Component, action) &&
                    scope.Recipe is null && scope.Category?.Id == entry.Category && scope.Item?.Id == entry.Item) != 1)) return false;
            if (id == ProductionChainCalculator.MiningNails)
                return gear.FitsInSlot?.Id == "MelvorBase:MiningUtility" && gear.ConsumesOn is [GainExperienceTrigger xp] && xp.Enabled &&
                    ReferenceEquals(xp.Component, skill.Experience) && xp.MinQuantity is null && xp.MaxQuantity is null &&
                    xp.Chance is null or 1 && xp.Conditions?.Conditions.Count is null or 0;
            var categories = any.Eligible ? new string?[] { null } : new[] { "MelvorBase:Ore", "MelvorBase:Essence", "MelvorBase:Gem" }
                .Where(scope => ProductionChainCalculator.MiningEffect(id, scope).Eligible).ToArray();
            return gear.FitsInSlot?.Id == (ProductionChainCalculator.IsMiningPotion(id) ? "MelvorBase:MiningPotion" : "MelvorBase:MiningUtility") &&
                gear.ConsumesOn is { } triggers && triggers.Count == categories.Length && categories.All(scope => triggers.Count(trigger =>
                    trigger is MineRockTrigger mine && mine.Enabled && ReferenceEquals(mine.Component, action) && mine.Category?.Id == scope &&
                    mine.Recipe is null && mine.Subcategory is null && mine.WasBroken is null && mine.WasEarly is null &&
                    mine.Chance is null or 1 && mine.Conditions?.Conditions.Count is null or 0) == 1);
        }
    }

    private static MiningFiniteProfile? ReadMiningFiniteProfile(MiningRecipe recipe, MiningActionStats stats,
        IReadOnlyList<(Item Item, MiningFiniteSupply Supply)> supplies, IReadOnlyList<GatheringReward> rewards, string? limitation)
    {
        if (supplies.Count is < 1 or > 3 || supplies.Select(entry => entry.Item.Id).Distinct().Count() != supplies.Count ||
            stats.ProductQuantity?.Value is not > 0 || stats.Experience?.XpToAdd?.Value is not > 0 ||
            stats.DoublingChance?.Total?.Value is not (>= 0 and <= 1)) return null;
        var effects = supplies.Select(entry =>
        {
            var effect = ProductionChainCalculator.MiningEffect(entry.Item.Id, recipe.Category?.Id);
            return (entry.Item, effect.Chance, effect.Quantity, effect.Prospecting, effect.Interval, effect.Geode);
        }).ToArray();
        var breakTotal = stats.PercentIncreaseRockBreakChance?.Total?.Value;
        var flatInterval = stats.FlatInterval?.Total?.Value;
        var percentInterval = stats.PercentInterval?.Total?.Value;
        var flatQuantity = stats.FlatProductQuantity?.Total?.Value;
        var prospecting = stats.FlatMinimumProspecting?.Total?.Value;
        if (breakTotal is null || flatInterval is null || percentInterval is null || flatQuantity is null || prospecting is null ||
            !Matches(stats.RockBreakChance?.Value, Math.Clamp(recipe.BaseProductChance * (1 + breakTotal.Value), 0, 1)) ||
            !Matches(stats.Interval?.Value, Math.Floor((recipe.BaseInterval + flatInterval.Value) * (1 + percentInterval.Value))) ||
            !Matches(stats.ProductQuantity?.Value, recipe.Product.Quantity + Math.Truncate(flatQuantity.Value)) ||
            !Matches(stats.MinimumProspecting?.Value, prospecting.Value)) return null;

        var geodeIndex = -1;
        var baseDrops = recipe.RandomProductsPerHit;
        for (var i = 0; baseDrops is not null && i < baseDrops.Count; i++)
            if (baseDrops[i].Item.Id == "MelvorBase:Geode") { geodeIndex = i; break; }
        var flatRows = stats.FlatOnHitItemChance?.Totals?.Values;
        var percentRows = stats.PercentOnHitItemChance?.Totals?.Values;
        var sourceRows = stats.FlatOnHitItemChance?.Sources?.Values;
        double? geodeFlat = geodeIndex >= 0 && flatRows is not null && geodeIndex < flatRows.Count ? flatRows[geodeIndex].Value : null;
        double? geodePercent = geodeIndex >= 0 && percentRows is not null && geodeIndex < percentRows.Count ? percentRows[geodeIndex].Value : null;
        foreach (var effect in effects)
        {
            if (!SourceMatches(stats.PercentIncreaseRockBreakChance?.Sources?.Value, effect.Item, effect.Chance) ||
                !SourceMatches(stats.FlatProductQuantity?.Sources?.Value, effect.Item, effect.Quantity) ||
                !SourceMatches(stats.FlatMinimumProspecting?.Sources?.Value, effect.Item, effect.Prospecting) ||
                !SourceMatches(stats.FlatInterval?.Sources?.Value, effect.Item, effect.Interval)) return null;
            if (geodeIndex >= 0 && effect.Geode != 0 && (geodeFlat is null || geodePercent is null || geodeIndex >= rewards.Count ||
                !SourceMatches(sourceRows is not null && geodeIndex < sourceRows.Count ? sourceRows[geodeIndex].Value : null, effect.Item, effect.Geode) ||
                rewards[geodeIndex].ItemId != "MelvorBase:Geode" ||
                !Matches(rewards[geodeIndex].Chance, (baseDrops![geodeIndex].Chance + geodeFlat.Value) * (1 + geodePercent.Value)))) return null;
        }

        var profiles = new MiningDepletedStats[1 << supplies.Count];
        for (var mask = 0; mask < profiles.Length; mask++)
        {
            var removed = effects.Where((_, index) => (mask & (1 << index)) == 0).ToArray();
            var interval = Math.Floor((recipe.BaseInterval + flatInterval.Value - removed.Sum(x => x.Interval)) * (1 + percentInterval.Value));
            if (interval < Constants.TickInterval) return null;
            interval = Math.Round(interval / Constants.TickInterval) * Constants.TickInterval;
            var minimum = prospecting.Value - removed.Sum(x => x.Prospecting);
            var chance = Math.Clamp(recipe.BaseProductChance * (1 + breakTotal.Value - removed.Sum(x => x.Chance)), 0, 1);
            var quantity = recipe.Product.Quantity + Math.Truncate(flatQuantity.Value - removed.Sum(x => x.Quantity));
            if (minimum is not (>= 0 and <= 1) || quantity is not (> 0 and <= int.MaxValue)) return null;
            IReadOnlyList<GatheringReward> phaseRewards = rewards;
            if (geodeIndex >= 0 && removed.Sum(x => x.Geode) is > 0 and var reduction)
            {
                var entries = rewards.ToArray();
                var geodeChance = (baseDrops![geodeIndex].Chance + geodeFlat!.Value - reduction) * (1 + geodePercent!.Value);
                if (geodeChance is not (>= 0 and <= 1)) return null;
                entries[geodeIndex] = entries[geodeIndex] with { Chance = geodeChance };
                phaseRewards = entries;
            }
            profiles[mask] = new(interval, stats.Experience!.XpToAdd!.Value, (int)quantity, stats.DoublingChance!.Total!.Value,
                new(chance, minimum, stats.ShatterChance?.Total?.Value, stats.AdditionalProductQuantityChance?.Total?.Value)
                { Rewards = new(GoldValue(recipe.Product.Item), phaseRewards, limitation) });
        }
        return new(supplies.Select(entry => entry.Supply).ToArray(), profiles);

        static bool Matches(double? live, double expected) => live is { } value && Math.Abs(value - expected) < 1e-8;
        static bool SourceMatches(IReadOnlySet<ModifierEntry>? sources, Item item, double expected) =>
            (sources is not null || expected == 0) && Math.Abs((sources?.Where(entry => ReferenceEquals(entry.Source, item)).Sum(entry => entry.Value) ?? 0) - expected) < 1e-8;
    }
    internal static ToolbeltItemEquippedCondition? MiningLogGate(MiningActionComponent action, MiningRecipe recipe,
        IEnumerable<ConditionGroup?> groups)
    {
        if (action.Entity is not MiningEntity skill)
            return null;
        foreach (var group in groups.OfType<ConditionGroup>())
        for (var index = 0; index < group.Conditions.Count; index++)
        {
            if (group.Conditions[index] is not ToolbeltItemEquippedCondition { Quantity: 1 } gate || gate.IsOr ||
                index + 1 < group.Conditions.Count && group.Conditions[index + 1].IsOr ||
                !ReferenceEquals(gate.Component, skill.Toolbelt) ||
                gate.Item.Id is not ("MelvorBase:StarfallSightingsLog" or "MelvorBase:GoldenStarfallSightingsLog" or "MelvorBase:MeteoriteSightingsLog") ||
                !gate.Item.Capabilities.TryGet<ToolbeltCapability>(out var capability) || !capability.CanEquipQuantity ||
                capability.ConsumesOn is not [MineRockTrigger trigger] || !ReferenceEquals(trigger.Component, action) ||
                trigger.Recipe != recipe || trigger.Category is not null || trigger.Subcategory is not null ||
                trigger.WasBroken is not null || trigger.WasEarly is not null ||
                trigger.Chance is not (null or 1) || trigger.Conditions?.Conditions.Count is > 0)
                continue;
            return gate;
        }
        return null;
    }

    internal static bool MiningGroupsMet(IEnumerable<ConditionGroup?> groups, ToolbeltItemEquippedCondition? logGate) =>
        groups.OfType<ConditionGroup>().All(group => group.AreMet || logGate is not null &&
            group.Conditions.Contains(logGate) && Progression.UnlockXp(group.Conditions.Select(condition =>
                new ProgressionGate(condition.IsOr, condition.IsMet || ReferenceEquals(condition, logGate), null)).ToArray()) == 0);

    private static MiningDepletedStats? ReadMiningPotionTail(MiningActionComponent action, MiningRecipe recipe,
        MiningActionStats stats, Item potion, int? quantity, IReadOnlyList<GatheringReward> rewards, string? limitation)
    {
        if (potion.Id != "MelvorBase:MiningPotionP2B")
            return ReadMiningDepleted(action, recipe, stats, potion, limitation);

        // The installed P2-B has one modifier in each of two disjoint categories. Validate the
        // active source and recompute only that stat. Unrelated reward tables are already effective.
        var chance = stats.RockBreakChance?.Value;
        var interval = stats.Interval?.Value;
        var xp = stats.Experience?.XpToAdd?.Value;
        var doubling = stats.DoublingChance?.Total?.Value;
        if (quantity is not > 0 || interval is not > 0 || xp is not > 0 || doubling is not (>= 0 and <= 1))
            return null;
        if (recipe.Category?.Id == "MelvorBase:Ore")
        {
            var nodes = stats.PercentIncreaseRockBreakChance;
            if (!HasSource(nodes, .25) || nodes.Total?.Value is not { } total ||
                chance is not { } effective || Math.Abs(effective - Math.Clamp(recipe.BaseProductChance * (1 + total), 0, 1)) > 1e-8)
                return null;
            chance = Math.Clamp(recipe.BaseProductChance * (1 + total - .25), 0, 1);
        }
        else if (recipe.Category?.Id == "MelvorBase:Essence")
        {
            var nodes = stats.FlatProductQuantity;
            if (!HasSource(nodes, 1) || nodes.Total?.Value is not { } total ||
                quantity != recipe.Product.Quantity + Math.Truncate(total))
                return null;
            quantity = recipe.Product.Quantity + (int)Math.Truncate(total - 1);
        }
        else
            return null;
        return new(interval.Value, xp.Value, quantity.Value, doubling.Value,
            new(chance, stats.MinimumProspecting?.Value, stats.ShatterChance?.Total?.Value,
                stats.AdditionalProductQuantityChance?.Total?.Value)
            { Rewards = new(GoldValue(recipe.Product.Item), rewards, limitation) });

        bool HasSource(ModifierStatNodes nodes, double expected) => nodes.Sources?.Value is { } entries &&
            Math.Abs(entries.Where(entry => ReferenceEquals(entry.Source, potion)).Sum(entry => entry.Value) - expected) < 1e-8;
    }
    private static MiningDepletedStats? ReadMiningDepleted(MiningActionComponent action, MiningRecipe recipe,
        MiningActionStats stats, Item consumable, string? limitation)
    {
        var interval = Math.Floor((recipe.BaseInterval + Without(stats.FlatInterval)) * (1 + Without(stats.PercentInterval)));
        var breakChance = Math.Clamp(recipe.BaseProductChance * (1 + Without(stats.PercentIncreaseRockBreakChance)), 0, 1);
        var prospecting = Without(stats.FlatMinimumProspecting);
        var shatter = Without(stats.ShatterChance);
        var extra = Without(stats.AdditionalProductQuantityChance);
        var doubling = Without(stats.DoublingChance);
        var quantity = recipe.Product.Quantity + Math.Truncate(Without(stats.FlatProductQuantity));
        var xp = ((stats.Experience?.BaseXp?.Value ?? double.NaN) + Without(stats.Experience?.FlatXPGained)) *
            (1 + Without(stats.Experience?.PercentXPGained));
        if (interval is not (> 0 and < double.PositiveInfinity) || xp is not (> 0 and < double.PositiveInfinity) ||
            quantity is not (> 0 and <= int.MaxValue) || !Probability(breakChance) || !Probability(prospecting) ||
            !Probability(shatter) || !Probability(extra) || !Probability(doubling) ||
            !Matches(stats.Interval?.Value, Math.Floor((recipe.BaseInterval + Total(stats.FlatInterval)) * (1 + Total(stats.PercentInterval)))) ||
            !Matches(stats.RockBreakChance?.Value, Math.Clamp(recipe.BaseProductChance * (1 + Total(stats.PercentIncreaseRockBreakChance)), 0, 1)) ||
            !Matches(stats.MinimumProspecting?.Value, Total(stats.FlatMinimumProspecting)) ||
            !Matches(stats.ProductQuantity?.Value, recipe.Product.Quantity + Math.Truncate(Total(stats.FlatProductQuantity))) ||
            !Matches(stats.Experience?.XpToAdd?.Value, ((stats.Experience?.BaseXp?.Value ?? double.NaN) + Total(stats.Experience?.FlatXPGained)) *
                (1 + Total(stats.Experience?.PercentXPGained))))
            return null;

        var rewards = new List<GatheringReward>();
        var baseDrops = recipe.RandomProductsPerHit;
        var effective = stats.OnHitItemChances?.Values;
        var flat = stats.FlatOnHitItemChance;
        var percent = stats.PercentOnHitItemChance;
        if (baseDrops is null || effective is null || baseDrops.Count != effective.Count)
            return null;
        for (var index = 0; index < baseDrops.Count; index++)
        {
            var drop = baseDrops[index];
            var live = effective[index].Value;
            var flatLive = At(flat, index);
            var percentLive = At(percent, index);
            if (drop.Item != live.Item || drop.Quantity != live.Quantity ||
                !Matches(live.Chance, (drop.Chance + flatLive) * (1 + percentLive)))
                return null;
            var chance = (drop.Chance + At(flat, index, true)) * (1 + At(percent, index, true));
            if (!Probability(chance))
                return null;
            rewards.Add(new(drop.Item.Id, GatheringRewardCadence.OnHit, drop.Quantity, chance, GoldValue(drop.Item)));
        }
        var stone = Without(stats.StoneItemChance);
        var essence = Without(stats.EssenceItemChance);
        var bar = recipe.BarItem is not null ? Without(stats.BarItemChance) : 0;
        if (!Probability(stone) || !Probability(essence) || !Probability(bar))
            return null;
        foreach (var item in action.StoneItems)
            rewards.Add(new(item.Id, GatheringRewardCadence.OnHit, 1, stone, GoldValue(item)));
        foreach (var item in action.EssenceItems)
            rewards.Add(new(item.Id, GatheringRewardCadence.OnHit, 1, essence, GoldValue(item)));
        if (recipe.BarItem is { } barItem)
            rewards.Add(new(barItem.Id, GatheringRewardCadence.OnCompletion, 1, bar, GoldValue(barItem)));

        return new(interval, xp, (int)quantity, doubling, new(breakChance, prospecting, shatter, extra)
        {
            Rewards = new(GoldValue(recipe.Product.Item), rewards.ToArray(), limitation)
        });

        static double Total(ModifierStatNodes? nodes) => nodes?.Total?.Value ?? double.NaN;
        double Without(ModifierStatNodes? nodes) => Subtract(Total(nodes), nodes?.Sources?.Value);
        double At(ModifierStatsNodes? nodes, int index, bool remove = false)
        {
            if (nodes?.Totals?.Values is not { } totals || index >= totals.Count)
                return double.NaN;
            var total = totals[index].Value;
            var sources = nodes.Sources?.Values;
            return !remove ? total : Subtract(total, sources is not null && index < sources.Count ? sources[index].Value : null);
        }
        double Subtract(double total, IReadOnlySet<ModifierEntry>? sources)
        {
            if (sources is null || !Matches(total, sources.Sum(entry => entry.Value)))
                return double.NaN;
            return total - sources.Where(entry => ReferenceEquals(entry.Source, consumable)).Sum(entry => entry.Value);
        }
        static bool Probability(double value) => value is >= 0 and <= 1;
        static bool Matches(double? effective, double calculated) => effective is { } actual && Math.Abs(actual - calculated) < 1e-8;
    }
}
