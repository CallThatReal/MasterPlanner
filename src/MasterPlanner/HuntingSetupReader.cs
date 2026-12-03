// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using System.Linq;
using GamesByMalcs.Melvor2.Data.Items;
using GamesByMalcs.Melvor2.Entities.Hunting;
using GamesByMalcs.Melvor2.Modifiers;
using GamesByMalcs.Melvor2.Stats.Nodes;
using MasterPlanner.Core;

namespace MasterPlanner;

internal static class HuntingSetupReader
{
    internal static HuntingCycle Resolve(ActiveHuntingAnimal animal, HuntingCycle cycle, Item? trap, bool trapless,
        out string? scopeIssue)
    {
        scopeIssue = null;
        if (cycle.TrapItemId == trap?.Id && cycle.TraplessEnabled == trapless)
            return cycle;

        var selected = cycle with { TrapItemId = trap?.Id, TraplessEnabled = trapless };
        if (!trapless && (trap is null || !animal.CompatibleTraps.Contains(trap)))
            return selected with { Limitation = "The planner trap is incompatible with this animal." };

        var nativeTrap = animal.TraplessEnabled ? null : animal.SelectedTrap;
        if (nativeTrap is not null && !animal.CompatibleTraps.Contains(nativeTrap))
            return selected with { Limitation = "The native selected trap is incompatible with this animal." };
        if (!HuntingActionStats.ModifiableStats.TryGetValue("FlatTrappingSuccessChance", out var flat) ||
            !HuntingActionStats.ModifiableStats.TryGetValue("PreservationChance", out var preservation) ||
            !HuntingActionStats.ModifiableStats.TryGetValue("DoublingChance", out var doubling))
            return selected with { Limitation = "The registered Hunting trap modifier identities are unavailable." };

        var stats = animal.Stats;
        scopeIssue = FindUnverifiedScope(stats, animal.Animal.TrapType?.Id, nativeTrap?.Id, trap?.Id);
        if (scopeIssue is not null)
            return selected with { Limitation = HuntingSetupResolver.UnverifiedBonuses };
        var context = stats.RuntimeObject?.Value ?? new ContextObject();
        var (native, nativeError) = ReadSetup(nativeTrap, animal.TraplessEnabled);
        if (native is null)
            return selected with { Limitation = nativeError };
        var (desired, desiredError) = ReadSetup(trap, trapless);
        if (desired is null)
            return selected with { Limitation = desiredError };

        ModifierValues? applied = null;
        if (animal.TraplessEnabled)
            applied = animal.TraplessBonuses;
        else if (nativeTrap is not null)
            animal.SelectedTrapBonuses.TryGetValue(nativeTrap, out applied);
        if (!Attributed(stats.FlatTrappingSuccessChance, applied, nativeTrap, native.FlatChance,
                animal.TrapFailCount * native.FailureBonus) ||
            !Attributed(stats.PreservationChance, applied, nativeTrap, native.Preservation, 0))
            return selected with { Limitation = "The applied native trap or Trapless bonuses could not be isolated from the modifier sources." };
        if (animal.TrapFailCount > 0 && nativeTrap is null && !animal.TraplessEnabled)
            return selected with { Limitation = "The active failure streak has no attributable native trap." };

        if (!TryReadTotal(stats.FlatTrappingSuccessChance, out var nativeFlat) ||
            !TryReadTotal(stats.IncreasedTrappingSuccessChance, out var nativeIncreased) ||
            !TryReadTotal(stats.PreservationChance, out var nativePreservation))
            return selected with { Limitation = "Native Hunting modifier source totals disagree with the live flat chance, increased chance or preservation." };
        return HuntingSetupResolver.Substitute(cycle, new HuntingSetupResolver.NativeStats(
            animal.Animal.BaseTrapSuccessChance, nativeFlat, nativeIncreased, nativePreservation,
            stats.TrappingSuccessChance?.Value, animal.TrapFailCount), native, desired);

        (HuntingSetupResolver.Setup? Setup, string? Error) ReadSetup(Item? item, bool isTrapless)
        {
            HuntingTrapModifierTemplate? permanent = null;
            HuntingTrapModifierTemplate? failure = null;
            if (isTrapless)
                permanent = animal.Animal.TraplessBonuses;
            else if (item is not null)
            {
                if (!item.Capabilities.TryGet<HuntingTrapCapability>(out var capability) ||
                    capability.TrapType?.Id != animal.Animal.TrapType?.Id)
                    return (null, "The trap's native compatibility or modifier definition is unreadable.");
                permanent = capability.TrapBonuses;
                failure = capability.FailBonuses;
            }

            if (!ReadModifiers(permanent?.CreateModifiers(context), allowPreservation: true, out var flatBonus, out var preserveBonus))
                return (null, "This Hunting setup has permanent modifiers the planner cannot substitute.");
            if (!ReadModifiers(failure?.CreateModifiers(context), allowPreservation: false, out var failBonus, out _) ||
                failBonus is < 0 or > 1)
                return (null, "This trap has failure modifiers the planner cannot substitute.");
            return (new(item?.Id, isTrapless, flatBonus, preserveBonus, failBonus), null);
        }

        bool ReadModifiers(ModifierValues? values, bool allowPreservation, out double chance, out double preserve)
        {
            chance = 0;
            preserve = 0;
            if (values is null)
                return true;
            if (values.Global.Count != 0 || values.CombatEffect.Count != 0)
                return false;
            foreach (var value in values.Component)
            {
                if (SameStat(value, doubling.StatsClassId, doubling.Name))
                    continue; // Reward doubling is outside the current planner model.
                if (value.Condition is not null || value.Scaling is not null ||
                    value.FromContext is not null || !double.IsFinite(value.Value) ||
                    value.LocalContext is not HuntingActionModifierContext scope ||
                    scope.Item is not null || scope.Animal is not null || scope.Location is not null ||
                    scope.Tool is not null || scope.TrapType is not null)
                    return false;
                if (SameStat(value, flat.StatsClassId, flat.Name))
                    chance += value.Value;
                else if (allowPreservation && SameStat(value, preservation.StatsClassId, preservation.Name))
                    preserve += value.Value;
                else
                    return false;
            }
            return double.IsFinite(chance) && double.IsFinite(preserve);
        }
    }

    private static bool SameStat(ComponentModifierValue value, string classId, string name) =>
        value.Stat.StatsClassId == classId && value.Stat.Name == name;

    internal static bool TryReadTotal(ModifierStatNodes? node, out double? total)
    {
        var sources = node?.Sources?.Value;
        total = HuntingFailureBonusResolver.ReadTotal(node?.Total?.Value, sources?.Count);
        return total is null || sources is null || Math.Abs(total.Value - sources.Sum(entry => entry.Value)) <= 1e-9;
    }

    internal static string? DescribeUnverifiedScope(ComponentModifierValue value, string? animalFamily,
        string? nativeItem, string? desiredItem) =>
        value.LocalContext is HuntingActionModifierContext scope &&
        HuntingSetupResolver.UnverifiedScope(scope.TrapType?.Id, scope.Item?.Id, animalFamily, nativeItem, desiredItem) is { } issue
            ? $"{value.Stat.Name}: {issue}."
            : null;

    private static string? FindUnverifiedScope(HuntingActionStats stats, string? animalFamily,
        string? nativeItem, string? desiredItem)
    {
        ModifierStatNodes?[] nodes =
        [
            stats.FlatSurveyInterval, stats.PercentSurveyInterval, stats.FlatTrackingSuccessChance, stats.IncreasedTrackingSuccessChance,
            stats.FlatTrackingSteps, stats.FlatMinTrackingSteps, stats.FlatMaxTrackingSteps, stats.SkipTrackingStepChance,
            stats.FlatTrackingInterval, stats.FlatMinTrackingInterval, stats.FlatMaxTrackingInterval,
            stats.PercentTrackingInterval, stats.PercentMinTrackingInterval, stats.PercentMaxTrackingInterval,
            stats.FlatTrappingInterval, stats.FlatMinTrappingInterval, stats.FlatMaxTrappingInterval,
            stats.PercentTrappingInterval, stats.PercentMinTrappingInterval, stats.PercentMaxTrappingInterval,
            stats.FlatTrappingSuccessChance, stats.IncreasedTrappingSuccessChance, stats.PreservationChance, stats.TrappingReattemptChance
        ];
        return nodes.SelectMany(node => node?.Sources?.Value?.Select(entry => entry.BaseValue).OfType<ComponentModifierValue>() ?? [])
            .Select(value => DescribeUnverifiedScope(value, animalFamily, nativeItem, desiredItem))
            .FirstOrDefault(issue => issue is not null);
    }

    private static bool Attributed(ModifierStatNodes? node, ModifierValues? applied, Item? trap, double permanent, double streak)
    {
        if (permanent == 0)
            return true;
        if (node?.Sources?.Value is not { } sources)
            return false;

        var permanentTotal = sources.Where(entry => applied?.Component.Any(value => ReferenceEquals(value, entry.BaseValue)) == true)
            .Sum(entry => entry.Value);
        if (Math.Abs(permanentTotal - permanent) <= 1e-9)
            return true;
        return trap is not null && Math.Abs(sources.Where(entry => ReferenceEquals(entry.Source, trap)).Sum(entry => entry.Value)
            - (permanent + streak)) <= 1e-9;
    }
}
