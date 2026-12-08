// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using System.Linq;
using System.Collections.Generic;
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
        out string? scopeIssue)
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
        var slot = animal.Component.Entity is HuntingEntity skill
            ? EffectiveArtisanRecipeReader.ReadConsumableSlots(skill.Toolbelt)
                .FirstOrDefault(candidate => candidate.Equipped?.Item.Id == "MelvorBase:HuntingPotionP1A") : null;
        var potion = slot is null ? null : ReadPotion(slot);
        if (slot is not null && potion is null)
            return Unavailable("Hunting Potion P1-A depletion could not be reconciled with native reward modifiers.");
        return cycle with
        {
            Rewards = new HuntingRewards(productRows, findingRows, rates, doubling.Failure)
            {
                HasRareSpecies = hasRareSpecies, RawRareChance = rawRare, RareBaseChance = baseRare, Potion = potion
            }
        };

        HuntingPotionSupply? ReadPotion(IActiveToolbeltSlot active)
        {
            if (active is not ActiveToolbeltSlot slot || animal.Component.Entity is not HuntingEntity hunting ||
                slot.Equipped is not { Item: { } item, Toolbelt.ConsumesOn: [GainExperienceTrigger trigger] } ||
                !ReferenceEquals(trigger.Component, hunting.Experience) || !trigger.Enabled ||
                trigger.Conditions?.AreMet == false || trigger.Chance is not (null or 1) ||
                trigger.MinQuantity is not null || trigger.MaxQuantity is not null ||
                slot.Stats?.PreservationChance?.Total?.Value is not (>= 0 and <= 1 and var preservation) ||
                !HuntingSetupReader.TryReadTotal(stats.FlatProductQuantity, out var flatQuantity) || flatQuantity is not { } flat ||
                !HuntingSetupReader.TryReadTotal(stats.PercentProductQuantity, out var percentQuantity) || percentQuantity is not { } percent ||
                stats.PercentProductQuantity?.Sources?.Value is not { } sources)
                return null;
            var contribution = sources.Where(source => ReferenceEquals(source.Source, item)).Sum(source => source.Value);
            if (!Near(contribution, .06) ||
                Depleted(animal.Animal.Products, productRows) is not { } ordinary ||
                Depleted(animal.Animal.SurveyingProducts, findingRows) is not { } ordinaryFindings)
                return null;
            return new(item.Id, slot.Quantity, preservation, ordinary, ordinaryFindings);

            GatheringReward[]? Depleted(IReadOnlyList<ItemQuantityChance> basis, GatheringReward[] effective)
            {
                if (basis.Count != effective.Length)
                    return null;
                var result = new GatheringReward[effective.Length];
                for (var index = 0; index < basis.Count; index++)
                {
                    var row = effective[index];
                    var native = basis[index];
                    var boosted = Math.Max(1, Math.Truncate((native.Quantity + flat) * (1 + percent)));
                    var ordinaryQuantity = Math.Max(1, Math.Truncate((native.Quantity + flat) * (1 + (percent - contribution))));
                    if (row.ItemId != native.Item.Id || row.Quantity != boosted || ordinaryQuantity > int.MaxValue)
                        return null;
                    result[index] = row with { Quantity = (int)ordinaryQuantity };
                }
                return result;
            }
        }

        HuntingCycle Unavailable(string reason) => cycle with { RewardLimitation = reason };
        static GatheringReward Row(ItemQuantityChance product) => new(product.Item.Id, GatheringRewardCadence.OnCompletion,
            product.Quantity, product.Chance,
            product.Item.SellsFor is { Quantity: > 0, Currency.Id: "MelvorBase:GoldPieces" } sale ? sale.Quantity : 0);
    }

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
