// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.Toolbelt;
using GamesByMalcs.Melvor2.Data.Items;
using GamesByMalcs.Melvor2.Entities.Woodcutting;
using GamesByMalcs.Melvor2.Entities.Woodcutting.Triggers;
using GamesByMalcs.Melvor2.Modifiers;
using MasterPlanner.Core;

namespace MasterPlanner;

internal static partial class GatheringSourceReader
{
    private static WoodcuttingCycle ReadWoodcuttingFinite(WoodcuttingActionComponent? action, WoodcuttingRecipe recipe, WoodcuttingActionStats stats, WoodcuttingCycle opening, Game? optimizationGame)
    {
        if (action?.Entity is not WoodcuttingEntity skill) return opening;
        var supplies = new List<(Item Item, WoodcuttingSupply Supply, double Damage, double Nest, double Cut)>();
        foreach (var definition in skill.Toolbelt.Config.ToolbeltSlots)
        {
            if (!skill.Toolbelt.TryGetActiveSlot(definition, out var slot) || slot.Quantity <= 0 || slot.Equipped is not { } gear ||
                gear.Toolbelt.ConsumesOn is not { Count: > 0 }) continue;
            var effect = ProductionChainCalculator.WoodcuttingEffect(gear.Item.Id);
            // The quest-only Filtered Vial has no action modifiers.
            if (effect.Item1 == 0)
            {
                if (gear.Toolbelt.Bonuses is { } bonuses && (bonuses.Component.Count > 0 || bonuses.Global.Count > 0))
                    return opening with { FiniteSupplyUnavailable = true };
                continue;
            }
            var preservation = (slot as ActiveToolbeltSlot)?.Stats?.PreservationChance?.Total?.Value;
            if (preservation is not (>= 0 and <= 1) ||
                gear.Toolbelt.ConsumesOn is not [DamageTreeTrigger { Enabled: true, Chance: null or 1, MinDamage: null,
                    MaxDamage: null, DoubleDamage: null, Recipe: null, Category: null, Subcategory: null } trigger] ||
                !ReferenceEquals(trigger.Component, action) || trigger.Conditions?.Conditions.Count is > 0 ||
                skill.Toolbelt.GetActiveSetBonusesForItem(gear.Item).Count != 0 ||
                !Matches(stats.DoubleDamageChance?.Sources?.Value, gear.Item, effect.Item1))
                return opening with { FiniteSupplyUnavailable = true };
            supplies.Add((gear.Item, new(gear.Item.Id, slot.Quantity, preservation.Value), effect.Item1, effect.Item2, effect.Item3));
        }
        if (supplies.Count == 0 && optimizationGame is null) return opening;
        if (supplies.Count > 2 || supplies.Select(entry => entry.Item.Id).Distinct().Count() != supplies.Count ||
            opening.RawDoubleDamage is not { } live || live - supplies.Sum(entry => entry.Damage) < -1e-8)
            return opening with { FiniteSupplyUnavailable = true };

        var profiles = new WoodcuttingCycle[1 << supplies.Count];
        double ChangeChance(GatheringReward row, int index, int mask)
        {
            var onHit = row.Cadence == GatheringRewardCadence.OnHit;
            if (!supplies.Any(supply => onHit ? row.ItemId == "MelvorBase:BirdNest" && supply.Nest > 0 : supply.Cut > 0))
                return row.Chance;
            var flat = onHit ? stats.FlatOnHitItemChance : stats.FlatOnCutItemChance;
            var percent = onHit ? stats.PercentOnHitItemChance : stats.PercentOnCutItemChance;
            var sourceRows = flat?.Sources?.Values;
            var totalRows = flat?.Totals?.Values;
            var percentRows = percent?.Totals?.Values;
            var baseRows = (onHit ? recipe.RandomProductsPerHit : recipe.RandomProductsPerCut).ToArray();
            if (sourceRows is null || totalRows is null || percentRows is null || baseRows is null ||
                index >= sourceRows.Count || index >= totalRows.Count || index >= percentRows.Count || index >= baseRows.Length ||
                baseRows[index].Item.Id != row.ItemId)
                return double.NaN;
            var flatTotal = totalRows[index].Value;
            var multiplier = 1 + percentRows[index].Value;
            var baseChance = baseRows[index].Chance;
            if (Math.Abs((baseChance + flatTotal) * multiplier - row.Chance) > 1e-8) return double.NaN;
            for (var i = 0; i < supplies.Count; i++)
            {
                var supply = supplies[i];
                var effect = onHit ? row.ItemId == "MelvorBase:BirdNest" ? supply.Nest : 0 : supply.Cut;
                if (!Matches(sourceRows[index].Value, supply.Item, effect)) return double.NaN;
                if ((mask & (1 << i)) == 0) flatTotal -= effect;
            }
            return (baseChance + flatTotal) * multiplier;
        }

        for (var mask = 0; mask < profiles.Length; mask++)
        {
            var chance = live - supplies.Where((_, i) => (mask & (1 << i)) == 0).Sum(entry => entry.Damage);
            var rewards = opening.Rewards;
            if (rewards is not null && supplies.Any(supply => supply.Nest != 0 || supply.Cut != 0))
            {
                var hitIndex = 0;
                var cutIndex = 0;
                var rows = rewards.Entries.Select(row =>
                {
                    var index = row.Cadence == GatheringRewardCadence.OnHit ? hitIndex++ : cutIndex;
                    if (row.Cadence == GatheringRewardCadence.OnCompletion) cutIndex++;
                    return row.Cadence == GatheringRewardCadence.PrimaryProduct ? row :
                        row with { Chance = ChangeChance(row, index, mask) };
                }).ToArray();
                if (rows.Any(row => row.Chance is not (>= 0 and <= 1))) return opening with { FiniteSupplyUnavailable = true };
                rewards = rewards with { Entries = rows };
            }
            profiles[mask] = opening with { RawDoubleDamage = Math.Clamp(chance, 0, 1), Rewards = rewards };
        }
        var result = opening with { FiniteSupplies = supplies.Count == 0 ? null : new(supplies.Select(entry => entry.Supply).ToArray(), profiles) };
        if (optimizationGame?.Data.GetDataRegistryOutput<Item>() is not { } items) return result;
        var slots = skill.Toolbelt.Config.ToolbeltSlots.Select(definition => skill.Toolbelt.TryGetActiveSlot(definition, out var slot) ? slot : null)
            .OfType<ActiveToolbeltSlot>().Where(slot => slot.Slot.UnlockRequirements?.AreMet != false).ToArray();
        var options = new List<WoodcuttingSupply>();
        foreach (var id in ProductionChainCalculator.WoodcuttingSupplyIds)
        {
            if (!items.TryGetObjectById(id, out var item) || !item.Capabilities.TryGet<ToolbeltCapability>(out var gear) ||
                !gear.CanEquipQuantity || gear.Requirements?.AreMet == false ||
                skill.Toolbelt.TryGetSetBonusesForItem(item, out var sets) && sets.Count > 0 ||
                !MatchesDefinition(id, gear)) continue;
            var slotType = id == ProductionChainCalculator.WoodcuttingStake ? "MelvorBase:WoodcuttingUtility" : "MelvorBase:WoodcuttingPotion";
            var eligible = slots.Where(slot => slot.Slot.FitsType.Id == slotType &&
                (slot.Equipped is null || ProductionChainCalculator.WoodcuttingSupplyIds.Contains(slot.Equipped.Item.Id)));
            var selected = eligible.FirstOrDefault(slot => slot.Equipped?.Item.Id == id) ?? eligible.FirstOrDefault();
            if (selected is null || (selected.Stats?.PreservationChance?.Total?.Value ?? 0) is not (>= 0 and <= 1 and var preservation)) continue;
            options.Add(new(id, selected.Equipped?.Item.Id == id ? Math.Max(0, selected.Quantity) : 0, preservation));
        }
        if (options.Count == 0 || supplies.Any(supply => !options.Any(option => option.ItemId == supply.Item.Id))) return result;
        var multipliers = new List<double>();
        var hitRow = 0;
        var cutRow = 0;
        foreach (var row in opening.Rewards?.Entries ?? [])
        {
            var index = row.Cadence == GatheringRewardCadence.OnHit ? hitRow++ : cutRow;
            if (row.Cadence == GatheringRewardCadence.OnCompletion) cutRow++;
            if (row.Cadence == GatheringRewardCadence.PrimaryProduct ||
                row.Cadence == GatheringRewardCadence.OnHit && row.ItemId != "MelvorBase:BirdNest")
            { multipliers.Add(0); continue; }
            var percent = row.Cadence == GatheringRewardCadence.OnHit ? stats.PercentOnHitItemChance?.Totals?.Values : stats.PercentOnCutItemChance?.Totals?.Values;
            if (percent is null || index >= percent.Count || !double.IsFinite(percent[index].Value) || percent[index].Value < -1) return result;
            multipliers.Add(1 + percent[index].Value);
        }
        return result with { Optimization = new(profiles[0], options.ToArray(), multipliers.ToArray()) };

        bool MatchesDefinition(string id, ToolbeltCapability gear)
        {
            var effect = ProductionChainCalculator.WoodcuttingEffect(id);
            var expected = new List<(string Name, string? Item, double Amount)> { ("DoubleDamageChance", null, effect.Damage) };
            if (effect.Nest != 0) expected.Add(("FlatOnHitItemChance", "MelvorBase:BirdNest", effect.Nest));
            if (effect.Cut != 0) expected.Add(("FlatOnCutItemChance", null, effect.Cut));
            return gear.Bonuses is { Global.Count: 0, CombatEffect.Count: 0 } bonuses && bonuses.Component.Count == expected.Count &&
                expected.All(entry => bonuses.Component.Count(value => value.Stat.Name == entry.Name &&
                    Math.Abs(value.Value - entry.Amount) < 1e-8 && value.Condition is null && value.Scaling is null && value.FromContext is null &&
                    value.LocalContext is WoodcuttingActionModifierContext scope && ReferenceEquals(scope.Component, action) &&
                    scope.Recipe is null && scope.Category is null && scope.Item?.Id == entry.Item) == 1) &&
                gear.FitsInSlot?.Id == (id == ProductionChainCalculator.WoodcuttingStake ? "MelvorBase:WoodcuttingUtility" : "MelvorBase:WoodcuttingPotion") &&
                gear.ConsumesOn is [DamageTreeTrigger { Enabled: true, Chance: null or 1, MinDamage: null, MaxDamage: null,
                    DoubleDamage: null, Recipe: null, Category: null, Subcategory: null } trigger] &&
                ReferenceEquals(trigger.Component, action) && trigger.Conditions?.Conditions.Count is null or 0;
        }

        static bool Matches(IReadOnlySet<ModifierEntry>? sources, Item item, double expected) =>
            (sources is not null || expected == 0) &&
            Math.Abs((sources?.Where(entry => ReferenceEquals(entry.Source, item)).Sum(entry => entry.Value) ?? 0) - expected) < 1e-8;
    }
}
