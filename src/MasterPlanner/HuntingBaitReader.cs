// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using System.Linq;
using GamesByMalcs.Melvor2.Entities.Hunting;
using GamesByMalcs.Melvor2.Modifiers;
using MasterPlanner.Core;

namespace MasterPlanner;

internal static class HuntingBaitReader
{
    internal static HuntingCycle Resolve(ActiveHuntingAnimal animal, HuntingCycle cycle, bool useBait, long? stock,
        bool requireBait = false)
    {
        if (cycle.Limitation is not null || animal.Animal.PreferredBait is not { } preferred)
            return cycle;
        cycle = cycle with { SelectedBaitItemId = useBait ? preferred.Id : null };
        // The native capture flag can still describe the last attempt after stock has
        // reached zero and the inventory callback has removed the active bonus.
        var activeMayUseBait = stock != 0 && (animal.BaitConsumed || animal.UseBait);
        if (!activeMayUseBait && !requireBait && (!useBait || stock == 0))
            return cycle;
        if (!HuntingActionStats.ModifiableStats.TryGetValue("PercentTrappingInterval", out var stat) ||
            animal.Animal.BaitModifierTemplate is not { } template)
            return Unavailable("The preferred bait's native interval modifier definition is unreadable.");

        var stats = animal.Stats;
        var context = stats.RuntimeObject?.Value ?? new ContextObject();
        var definition = template.CreateModifiers(context);
        if (definition.Global.Count != 0 || definition.CombatEffect.Count != 0 || definition.Component.Count != 1)
            return Unavailable("This Hunting bait changes statistics beyond the supported trapping interval modifier.");
        var modifier = definition.Component[0];
        if (modifier.Stat.StatsClassId != stat.StatsClassId || modifier.Stat.Name != stat.Name ||
            modifier.Condition is not null || modifier.Scaling is not null || modifier.FromContext is not null ||
            modifier.LocalContext is not HuntingActionModifierContext scope ||
            scope.Item is not null || scope.Animal is not null || scope.Location is not null ||
            scope.Tool is not null || scope.TrapType is not null || !double.IsFinite(modifier.Value))
            return Unavailable("This Hunting bait's trapping interval contribution cannot be isolated.");

        var sourceNode = stats.PercentTrappingInterval?.Sources?.Value;
        var applied = animal.BaitBonuses;
        var matches = sourceNode?.Where(entry => ReferenceEquals(entry.Source, preferred) ||
            applied?.Component.Any(value => ReferenceEquals(value, entry.BaseValue)) == true).ToArray();
        var activeBait = 0d;
        if (matches is { Length: > 0 })
        {
            activeBait = matches.Sum(entry => entry.Value);
            if (Math.Abs(activeBait - modifier.Value) > 1e-9)
                return Unavailable("The native active bait contribution differs from its trapping interval definition.");
        }
        else if (activeMayUseBait && (animal.BaitConsumed || sourceNode is null ||
            sourceNode.Any(entry => Math.Abs(entry.Value - modifier.Value) <= 1e-9 &&
                entry.BaseValue is ComponentModifierValue { LocalContext: HuntingActionModifierContext sourceScope } &&
                sourceScope.RuntimeObject is not null)))
        {
            return Unavailable("The native active bait contribution cannot be distinguished from other trapping interval modifiers.");
        }

        if (!HuntingSetupReader.TryReadTotal(stats.FlatTrappingInterval, out var flat) || flat is null ||
            !HuntingSetupReader.TryReadTotal(stats.FlatMinTrappingInterval, out var flatMin) || flatMin is null ||
            !HuntingSetupReader.TryReadTotal(stats.FlatMaxTrappingInterval, out var flatMax) || flatMax is null ||
            !HuntingSetupReader.TryReadTotal(stats.PercentTrappingInterval, out var percent) || percent is null ||
            !HuntingSetupReader.TryReadTotal(stats.PercentMinTrappingInterval, out var percentMin) || percentMin is null ||
            !HuntingSetupReader.TryReadTotal(stats.PercentMaxTrappingInterval, out var percentMax) || percentMax is null ||
            stats.TrappingInterval?.Value is not { } observed)
            return Unavailable("Native trapping interval endpoints or modifier totals are unreadable or inconsistent.");

        var minimum = new HuntingBaitRates.Endpoint(animal.Animal.BaseMinTrapInterval, flat.Value + flatMin.Value, percent.Value + percentMin.Value);
        var maximum = new HuntingBaitRates.Endpoint(animal.Animal.BaseMaxTrapInterval, flat.Value + flatMax.Value, percent.Value + percentMax.Value);
        if (HuntingBaitRates.Reconstruct(minimum, maximum, observed, activeBait, modifier.Value) is not { } ranges)
            return Unavailable("Reconstructed trapping intervals do not match the live native range.");
        return cycle with
        {
            TrappingInterval = ranges.Unbaited,
            Bait = useBait ? new(preferred.Id, ranges.Baited, modifier.Value) : null,
            ActiveNativeBaitModifier = activeBait
        };

        HuntingCycle Unavailable(string reason) => cycle with { Limitation = reason };
    }
}
