// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using System.Linq;
using System.Collections.Generic;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.Experience;
using GamesByMalcs.Melvor2.Components.Toolbelt;
using GamesByMalcs.Melvor2.Conditions;
using GamesByMalcs.Melvor2.Data.Items;
using GamesByMalcs.Melvor2.Entities.Hunting;
using GamesByMalcs.Melvor2.Entities.Quests;
using GamesByMalcs.Melvor2.Modifiers;
using MasterPlanner.GameIntegration;
using MasterPlanner.Core;

namespace MasterPlanner;

internal static class HuntingRewardReader
{
    internal static bool IsQuestAnimal(HuntingAnimal animal) => IsQuest(animal.Requirements, animal.DisplayRequirements,
        animal.Location?.Requirements, animal.Location?.DisplayRequirements);

    internal static bool IsQuestSpecies(HuntingAnimalSpecies species) => IsQuest(species.Requirements);

    private static bool IsQuest(params ConditionGroup?[] groups) => groups.OfType<ConditionGroup>()
        .Any(group => group.Conditions.Any(condition => condition is QuestActiveStepCondition or QuestActiveTaskGoalCondition));

    internal static HuntingCycle Read(ActiveHuntingAnimal animal, HuntingCycle cycle, Item? desiredTrap, bool trapless,
        out string? scopeIssue, Game? game = null)
    {
        scopeIssue = null;
        if (cycle.Limitation is not null)
            return cycle;
        var stats = animal.Stats;
        if (stats.Products?.Values is not { } products || stats.SurveyingProducts?.Values is not { } findings ||
            cycle.JournalLevel is not > 0)
            return Unavailable("Effective Hunting products, survey rewards or journal level are unavailable.");

        if (ReadDoubling(animal, desiredTrap, trapless, out scopeIssue) is not { } doubling)
            return Unavailable(scopeIssue is not null ? HuntingSetupResolver.UnverifiedBonuses :
                "Hunting reward doubling could not be reconciled with the native trap and failure modifiers.");

        var baseRare = animal.Animal.BaseRareSpeciesChance;
        if (!HuntingSetupReader.TryReadTotal(stats.FlatRareSpeciesChance, out var flat) ||
            !HuntingSetupReader.TryReadTotal(stats.IncreasedRareSpeciesChance, out var increased) ||
            flat is null || increased is null || stats.RareSpeciesChance?.Value is not { } observed)
            return Unavailable("Effective Hunting rare species chance is unavailable.");

        var rawRare = baseRare + flat.Value + baseRare * increased.Value;
        if (!Near(Math.Clamp(rawRare, 0, 1), observed))
            return Unavailable("Hunting rare species chance does not match its native modifier totals.");
        var hasRareSpecies = animal.Animal.RareSpecies?.Items.Any(entry => entry.Weight > 0 &&
            !IsQuestSpecies(entry.Species) && ArtisanRecipeReader.ReadRequirements(entry.Species.Requirements)?.AreMet != false) == true;
        var rates = new HuntingRewardRates(cycle.JournalLevel.Value, doubling.Fresh, hasRareSpecies ? observed : 0);
        var productRows = products.Select(node => Row(node.Value)).ToArray();
        var findingRows = findings.Select(node => Row(node.Value)).ToArray();
        var slots = animal.Component.Entity is HuntingEntity skill
            ? EffectiveArtisanRecipeReader.ReadConsumableSlots(skill.Toolbelt)
                .Where(candidate => candidate.Equipped?.Item.Id is { } id && Effects(id) is not null).ToArray() : [];
        var supplies = new List<HuntingFiniteSupply>();
        var effects = new List<(double Quantity, double Chance, double Reattempt, double Doubling, double Rare)>();
        foreach (var active in slots)
        {
            if (active is not ActiveToolbeltSlot slot || animal.Component.Entity is not HuntingEntity hunting ||
                slot.Equipped is not { Item: { } item, Toolbelt.ConsumesOn: [GainExperienceTrigger trigger] } ||
                !ReferenceEquals(trigger.Component, hunting.Experience) || !trigger.Enabled ||
                trigger.Conditions?.AreMet == false || trigger.Chance is not (null or 1) ||
                trigger.MinQuantity is not null || trigger.MaxQuantity is not null ||
                slot.Stats?.PreservationChance?.Total?.Value is not (>= 0 and <= 1 and var preservation) ||
                Effects(item.Id) is not { } effect)
                return Unavailable("Hunting consumable depletion could not be reconciled with native equipment.");
            if ((effect.Quantity != 0 && !Near(effect.Quantity, stats.PercentProductQuantity?.Sources?.Value?.Where(source => ReferenceEquals(source.Source, item)).Sum(source => source.Value) ?? 0)) ||
                (effect.Chance != 0 && !Near(effect.Chance, stats.FlatTrappingSuccessChance?.Sources?.Value?.Where(source => ReferenceEquals(source.Source, item)).Sum(source => source.Value) ?? 0)) ||
                (effect.Reattempt != 0 && !Near(effect.Reattempt, stats.TrappingReattemptChance?.Sources?.Value?.Where(source => ReferenceEquals(source.Source, item)).Sum(source => source.Value) ?? 0)) ||
                (effect.Doubling != 0 && !Near(effect.Doubling, stats.DoublingChance?.Sources?.Value?.Where(source => ReferenceEquals(source.Source, item)).Sum(source => source.Value) ?? 0)) ||
                (effect.Rare != 0 && !Near(effect.Rare, stats.IncreasedRareSpeciesChance?.Sources?.Value?.Where(source => ReferenceEquals(source.Source, item)).Sum(source => source.Value) ?? 0)))
                return Unavailable("Hunting consumable modifier sources could not be verified.");
            supplies.Add(new(item.Id, slot.Quantity, preservation));
            effects.Add(effect);
        }
        HuntingFiniteProfile? finite = null;
        if (supplies.Count > 0)
        {
            if (supplies.Count > 3 || supplies.Select(supply => supply.ItemId).Distinct().Count() != supplies.Count ||
                cycle.RawFreshTrappingChance is not { } rawChance || cycle.RawTrappingSuccessChance is not { } observedChance ||
                !Near(Math.Clamp(rawChance, 0, 1), observedChance) ||
                !HuntingSetupReader.TryReadTotal(stats.FlatProductQuantity, out var flatQuantity) || flatQuantity is not { } quantityFlat ||
                !HuntingSetupReader.TryReadTotal(stats.PercentProductQuantity, out var percentQuantity) || percentQuantity is not { } quantityPercent)
                return Unavailable("Hunting consumable reward quantities are unavailable.");
            var phases = new List<HuntingFinitePhase>();
            for (var mask = 0; mask < 1 << supplies.Count; mask++)
            {
                var removed = effects.Where((_, index) => (mask & (1 << index)) == 0).ToArray();
                var quantity = quantityPercent - removed.Sum(effect => effect.Quantity);
                if (Rebuild(animal.Animal.Products, productRows, quantity) is not { } ordinary ||
                    Rebuild(animal.Animal.SurveyingProducts, findingRows, quantity) is not { } ordinaryFindings)
                    return Unavailable("Hunting consumable quantities do not match native reward modifiers.");
                phases.Add(new(-removed.Sum(effect => effect.Chance), -removed.Sum(effect => effect.Reattempt),
                    -removed.Sum(effect => effect.Doubling), -baseRare * removed.Sum(effect => effect.Rare), ordinary, ordinaryFindings));
            }
            finite = new(supplies, phases);

            GatheringReward[]? Rebuild(IReadOnlyList<ItemQuantityChance> basis, GatheringReward[] effective, double percent)
            {
                if (basis.Count != effective.Length)
                    return null;
                var result = new GatheringReward[effective.Length];
                for (var index = 0; index < basis.Count; index++)
                {
                    var row = effective[index];
                    var native = basis[index];
                    var boosted = Math.Max(1, Math.Truncate((native.Quantity + quantityFlat) * (1 + quantityPercent)));
                    var ordinaryQuantity = Math.Max(1, Math.Truncate((native.Quantity + quantityFlat) * (1 + percent)));
                    if (row.ItemId != native.Item.Id || row.Quantity != boosted || ordinaryQuantity > int.MaxValue)
                        return null;
                    result[index] = row with { Quantity = (int)ordinaryQuantity };
                }
                return result;
            }
        }
        HuntingOptimizationProfile? optimization = null;
        if (game is not null && animal.Component.Entity is HuntingEntity owner &&
            game.Data.GetDataRegistryOutput<Item>() is { } items &&
            HuntingSetupReader.TryReadTotal(stats.FlatProductQuantity, out var flatTotal) && flatTotal is { } flatQty &&
            HuntingSetupReader.TryReadTotal(stats.PercentProductQuantity, out var percentTotal) && percentTotal is { } percentQty &&
            cycle.RawFreshTrappingChance is { } rawFresh && cycle.RawTrappingSuccessChance is { } fresh &&
            Near(Math.Clamp(rawFresh, 0, 1), fresh))
        {
            var available = owner.Toolbelt.Config.ToolbeltSlots.Select(definition =>
                owner.Toolbelt.TryGetActiveSlot(definition, out var slot) ? slot : null).OfType<ActiveToolbeltSlot>()
                .Where(slot => slot.Slot.UnlockRequirements?.AreMet != false &&
                    (slot.Equipped is null || ProductionChainCalculator.HuntingSupplyIds.Contains(slot.Equipped.Item.Id))).ToArray();
            var options = new List<HuntingFiniteSupply>();
            foreach (var id in ProductionChainCalculator.HuntingSupplyIds)
            {
                if (!items.TryGetObjectById(id, out var item) || !item.Capabilities.TryGet<ToolbeltCapability>(out var gear) ||
                    !gear.CanEquipQuantity || gear.Requirements?.AreMet == false || gear.FitsInSlot?.Id != ProductionChainCalculator.HuntingSlot(id) ||
                    owner.Toolbelt.TryGetSetBonusesForItem(item, out var sets) && sets.Count > 0 ||
                    gear.ConsumesOn is not [GainExperienceTrigger trigger] || !ReferenceEquals(trigger.Component, owner.Experience) ||
                    trigger.Chance is not (null or 1) || trigger.MinQuantity is not null || trigger.MaxQuantity is not null ||
                    trigger.Conditions?.AreMet == false || !trigger.Enabled)
                    continue;
                var slot = available.FirstOrDefault(row => row.Equipped?.Item.Id == id) ??
                    available.FirstOrDefault(row => row.Slot.FitsType.Id == gear.FitsInSlot?.Id);
                if (slot is null || slot.Slot.FitsType.Id != ProductionChainCalculator.HuntingSlot(id) ||
                    (slot.Stats?.PreservationChance?.Total?.Value ?? 0) is not (>= 0 and <= 1 and var preserve))
                    continue;
                var effect = ProductionChainCalculator.HuntingEffect(id);
                var expected = new (string Name, double Value)[]
                {
                    ("PercentProductQuantity", effect.Quantity), ("FlatTrappingSuccessChance", effect.Chance),
                    ("TrappingReattemptChance", effect.Reattempt), ("DoublingChance", effect.Doubling),
                    ("IncreasedRareSpeciesChance", effect.Rare)
                }.Where(entry => entry.Value != 0).ToArray();
                if (gear.Bonuses is not { Global.Count: 0, CombatEffect.Count: 0 } bonuses ||
                    bonuses.Component.Count != expected.Length || !expected.All(entry => bonuses.Component.Count(modifier =>
                        modifier.Stat.Name == entry.Name && Near(modifier.Value, entry.Value) &&
                        modifier.Condition is null && modifier.Scaling is null && modifier.FromContext is null &&
                        modifier.LocalContext is HuntingActionModifierContext scope &&
                        ReferenceEquals(scope.Component, animal.Component) && scope.Item is null && scope.Animal is null &&
                        scope.Location is null && scope.TrapType is null && scope.Tool is null) == 1))
                    continue;
                options.Add(new(id, slot.Equipped?.Item.Id == id ? slot.Quantity : 0, preserve));
            }
            bool Matches(IReadOnlyList<ItemQuantityChance> basis, GatheringReward[] rows) => basis.Count == rows.Length &&
                basis.Zip(rows).All(pair => pair.First.Item.Id == pair.Second.ItemId &&
                    Math.Max(1, Math.Truncate((pair.First.Quantity + flatQty) * (1 + percentQty))) == pair.Second.Quantity);
            if (options.Count > 0 && supplies.All(supply => options.Any(option => option.ItemId == supply.ItemId)) &&
                Matches(animal.Animal.Products, productRows) && Matches(animal.Animal.SurveyingProducts, findingRows))
                optimization = new(options, flatQty, percentQty - effects.Sum(effect => effect.Quantity),
                    animal.Animal.Products.Zip(productRows).Select(pair => pair.Second with { Quantity = pair.First.Quantity }).ToArray(),
                    animal.Animal.SurveyingProducts.Zip(findingRows).Select(pair => pair.Second with { Quantity = pair.First.Quantity }).ToArray());
        }
        return cycle with
        {
            Optimization = optimization,
            FiniteEquipment = finite,
            Rewards = new HuntingRewards(productRows, findingRows, rates with { RawRareChance = rawRare }, doubling.Failure)
            {
                HasRareSpecies = hasRareSpecies, RawRareChance = rawRare, RareBaseChance = baseRare
            }
        };

        HuntingCycle Unavailable(string reason) => HasFiniteEquipment(animal)
            ? cycle with { RewardLimitation = reason, Limitation = reason } : cycle with { RewardLimitation = reason };
        static GatheringReward Row(ItemQuantityChance product) => new(product.Item.Id, GatheringRewardCadence.OnCompletion,
            product.Quantity, product.Chance,
            product.Item.SellsFor is { Quantity: > 0, Currency.Id: "MelvorBase:GoldPieces" } sale ? sale.Quantity : 0);
    }

    internal static bool HasFiniteEquipment(ActiveHuntingAnimal animal) =>
        animal.Component.Entity is HuntingEntity skill && EffectiveArtisanRecipeReader.ReadConsumableSlots(skill.Toolbelt)
            .Any(slot => slot.Equipped?.Item.Id is { } id && Effects(id) is not null);

    private static (double Quantity, double Chance, double Reattempt, double Doubling, double Rare)? Effects(string id) =>
        ProductionChainCalculator.HuntingSupplyIds.Contains(id) ? ProductionChainCalculator.HuntingEffect(id) : null;

    private static (double Fresh, double Failure)? ReadDoubling(ActiveHuntingAnimal animal, Item? desiredTrap, bool trapless,
        out string? scopeIssue)
    {
        scopeIssue = null;
        var stats = animal.Stats;
        var nativeTrap = animal.TraplessEnabled ? null : animal.SelectedTrap;
        if (!HuntingActionStats.ModifiableStats.TryGetValue(nameof(HuntingActionStats.DoublingChance), out var identity) ||
            !HuntingSetupReader.TryReadTotal(stats.DoublingChance, out var total) || total is not { } raw || !double.IsFinite(raw) ||
            ReadSetup(nativeTrap, animal.TraplessEnabled) is not { } native || ReadSetup(desiredTrap, trapless) is not { } chosen)
            return null;

        ModifierValues? applied = animal.TraplessEnabled ? animal.TraplessBonuses : null;
        if (nativeTrap is not null)
            animal.SelectedTrapBonuses.TryGetValue(nativeTrap, out applied);
        var sources = stats.DoublingChance?.Sources?.Value;
        var expected = native.Fresh + animal.TrapFailCount * native.Failure;
        if (sources is null && (expected != 0 || nativeTrap?.Id != desiredTrap?.Id || animal.TraplessEnabled != trapless))
            return null;
        if (sources is not null)
        {
            var attributable = sources.Where(entry =>
                (nativeTrap is not null && ReferenceEquals(entry.Source, nativeTrap)) ||
                applied?.Component.Any(modifier => ReferenceEquals(modifier, entry.BaseValue)) == true).ToArray();
            var attributableTotal = attributable.Sum(entry => entry.Value);
            // Verify the fresh and streak contributions separately, including when they cancel.
            var streak = animal.TrapFailCount * native.Failure;
            var hasFresh = native.Fresh == 0 || attributable.Any(entry =>
                applied?.Component.Any(modifier => ReferenceEquals(modifier, entry.BaseValue)) == true ||
                entry.BaseValue is ComponentModifierValue modifier && Near(modifier.Value, native.Fresh));
            if (!Near(attributableTotal, expected) || !hasFresh ||
                streak != 0 && !attributable.Any(entry => entry.BaseValue is ComponentModifierValue modifier &&
                    (Near(modifier.Value, native.Failure) || Near(entry.Value, streak))))
                return null;
            if (nativeTrap?.Id != desiredTrap?.Id || animal.TraplessEnabled != trapless)
            {
                scopeIssue = sources.Except(attributable).Select(entry => entry.BaseValue).OfType<ComponentModifierValue>()
                    .Select(value => HuntingSetupReader.DescribeUnverifiedScope(value, animal.Animal.TrapType?.Id,
                        nativeTrap?.Id, desiredTrap?.Id)).FirstOrDefault(issue => issue is not null);
                if (scopeIssue is not null)
                    return null;
            }
        }
        return (raw - expected + chosen.Fresh, chosen.Failure);

        (double Fresh, double Failure)? ReadSetup(Item? item, bool useTrapless)
        {
            var permanent = useTrapless ? animal.Animal.TraplessBonuses : null;
            HuntingTrapModifierTemplate? failure = null;
            if (item is not null && !useTrapless)
            {
                if (!item.Capabilities.TryGet<HuntingTrapCapability>(out var capability))
                    return null;
                permanent = capability.TrapBonuses;
                failure = capability.FailBonuses;
            }
            var fresh = ReadTemplate(permanent);
            var streak = ReadTemplate(failure);
            return fresh is { } start && streak is { } delta ? (start, delta) : null;
        }

        double? ReadTemplate(HuntingTrapModifierTemplate? template)
        {
            if (template is null)
                return 0;
            var modifiers = template.CreateModifiers(stats.RuntimeObject?.Value ?? new ContextObject());
            if (modifiers.Global.Count != 0 || modifiers.CombatEffect.Count != 0)
                return null;
            double amount = 0;
            foreach (var value in modifiers.Component.Where(value =>
                         value.Stat.Name == identity.Name && value.Stat.StatsClassId == identity.StatsClassId))
            {
                if (value.Condition is not null || value.FromContext is not null || value.Scaling is not null ||
                    !double.IsFinite(value.Value) || value.LocalContext is not HuntingActionModifierContext scope ||
                    scope.Item is not null || scope.TrapType is not null || scope.Animal is not null ||
                    scope.Location is not null || scope.Tool is not null)
                    return null;
                amount += value.Value;
            }
            return amount;
        }
    }

    private static bool Near(double a, double b) => Math.Abs(a - b) <= 1e-9;
}
