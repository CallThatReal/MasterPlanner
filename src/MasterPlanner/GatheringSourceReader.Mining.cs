// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2.Data.Items;
using GamesByMalcs.Melvor2.Components.Toolbelt;
using GamesByMalcs.Melvor2.Components.Toolbelt.Conditions;
using GamesByMalcs.Melvor2.Conditions;
using GamesByMalcs.Melvor2.Entities.Mining.Triggers;
using GamesByMalcs.Melvor2.Entities.Mining;
using GamesByMalcs.Melvor2.Modifiers;
using GamesByMalcs.Melvor2.Stats.Nodes;
using MasterPlanner.Core;

namespace MasterPlanner;

internal static partial class GatheringSourceReader
{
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
