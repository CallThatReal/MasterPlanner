// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using System.Collections.Generic;
using GamesByMalcs.Melvor2.Entities.Hunting;
using GamesByMalcs.Melvor2.Modifiers;
using GamesByMalcs.Melvor2.Stats.Nodes;
using MasterPlanner.Core;

namespace MasterPlanner;

internal static class HuntingJournalReader
{
    internal static HuntingCycle Read(ActiveHuntingAnimal animal, HuntingCycle cycle, bool includeFixedLevel = false,
        bool includeLevelAwards = false)
    {
        if (cycle.Limitation is not null || !animal.Animal.LogToJournal)
            return cycle;
        if (animal.JournalEntry?.Experience is not { } xp || animal.Component.Journal?.LevelBonuses is not { } bonuses ||
            !double.IsFinite(xp.Xp) || xp.Xp < 0 || xp.Level < 1 || xp.LevelCap < xp.Level ||
            xp.LevelCap == int.MaxValue || xp.LevelCap - (long)xp.Level > 256 ||
            animal.Animal.BaseJournalTrackingExperience > int.MaxValue || animal.Animal.BaseJournalTrappingExperience > int.MaxValue)
            return Unavailable("Native Hunting journal experience or level bonuses are unavailable.");

        var stats = animal.Stats;
        var context = stats.RuntimeObject?.Value ?? new ContextObject();
        var levels = new List<HuntingJournalTiming>();
        var totals = new Dictionary<ModifierStatNodes, double>();
        var stepDelta = 0;
        var trackMaxDelta = 0d;
        var trapPercentDelta = 0d;
        var chanceDelta = 0d;
        var doublingDelta = 0d;
        var rareDelta = 0d;
        for (var level = xp.Level + 1; level <= xp.LevelCap; level++)
        {
            if (!bonuses.TryGetValue(level, out var templates) && cycle.Rewards is null && !includeLevelAwards)
                continue;
            var affectsTiming = cycle.Rewards is not null || includeLevelAwards;
            foreach (var template in templates ?? [])
            {
                var values = template.CreateModifiers(context);
                if (values.Global.Count != 0 || values.CombatEffect.Count != 0)
                    return Unavailable("A future Hunting journal bonus has an unsupported modifier scope.");
                foreach (var value in values.Component)
                {
                    if (!HuntingActionStats.ModifiableStats.TryGetValue(value.Stat.Name, out var stat) ||
                        stat.StatsClassId != value.Stat.StatsClassId)
                        return Unavailable("A future Hunting journal modifier identity could not be verified.");
                    if (cycle.Rewards is null && stat.Name is ("DoublingChance" or "IncreasedRareSpeciesChance" or "FlatRareSpeciesChance"))
                        continue; // Forecasting retains the existing reward scope.
                    if (value.Condition is not null || value.Scaling is not null || value.FromContext is not null ||
                        !double.IsFinite(value.Value))
                        return Unavailable("A future Hunting journal bonus is conditional or scaled.");
                    affectsTiming = true;
                    switch (stat.Name)
                    {
                        case "FlatTrackingSteps" when value.Value is >= -1_000 and <= 1_000 && value.Value == Math.Truncate(value.Value):
                            stepDelta += (int)value.Value;
                            break;
                        case "FlatMaxTrackingInterval": trackMaxDelta += value.Value; break;
                        case "PercentTrappingInterval": trapPercentDelta += value.Value; break;
                        case "FlatTrappingSuccessChance" when value.Value >= 0: chanceDelta += value.Value; break;
                        case "DoublingChance": doublingDelta += value.Value; break;
                        case "FlatRareSpeciesChance": rareDelta += value.Value; break;
                        case "IncreasedRareSpeciesChance": rareDelta += (cycle.Rewards?.RareBaseChance ?? 0) * value.Value; break;
                        default: return Unavailable("A future Hunting journal timing or supply modifier is unsupported.");
                    }
                }
            }
            if (!affectsTiming)
                continue;
            var threshold = xp.Table.GetXpForLevel(level);
            if (!double.IsFinite(threshold) || threshold <= (levels.Count == 0 ? xp.Xp : levels[^1].Experience) ||
                cycle.TrackingSteps is not { } steps || cycle.RawTrappingSuccessChance is not { } chance ||
                !TryIntervals(trackMaxDelta, trapPercentDelta, out var track, out var trap, out var baited))
                return Unavailable("Future Hunting timing could not be reconciled with the native journal thresholds or intervals.");
            levels.Add(new(threshold, (Math.Max(0, steps.Minimum + stepDelta), Math.Max(0, steps.Maximum + stepDelta)),
                track, trap, baited, Math.Clamp((cycle.RawFreshTrappingChance ?? chance) + chanceDelta, 0, 1))
            {
                RawFreshTrappingChance = (cycle.RawFreshTrappingChance ?? chance) + chanceDelta,
                Level = level,
                Rewards = cycle.Rewards is { } rewards ? new HuntingRewardRates(level, rewards.Current.RawDoubling + doublingDelta,
                    rewards.HasRareSpecies ? Math.Clamp((rewards.RawRareChance ?? rewards.Current.RareChance) + rareDelta, 0, 1) : 0)
                    { RawRareChance = (rewards.RawRareChance ?? rewards.Current.RareChance) + rareDelta } : null
            });
        }
        if (!includeFixedLevel && levels.Count == 0 && cycle.IsDiscovered == true && cycle.Rewards is null)
            return cycle;
        return cycle with { Journal = new(xp.Xp, (int)animal.Animal.BaseJournalTrackingExperience,
            (int)animal.Animal.BaseJournalTrappingExperience, levels.AsReadOnly()) };

        HuntingCycle Unavailable(string reason) => cycle with { JournalLimitation = reason };

        bool TryIntervals(double trackingFlatDelta, double trappingPercentDelta,
            out (double, double) tracking, out (double, double) trapping, out (double, double)? baited)
        {
            tracking = default;
            trapping = default;
            baited = null;
            if (!Range(animal.Animal.BaseMinTrackInterval, animal.Animal.BaseMaxTrackInterval,
                    stats.FlatTrackingInterval, stats.FlatMinTrackingInterval, stats.FlatMaxTrackingInterval,
                    stats.PercentTrackingInterval, stats.PercentMinTrackingInterval, stats.PercentMaxTrackingInterval,
                    0, trackingFlatDelta, 0, cycle.TrackingInterval, totals, out tracking) ||
                !Range(animal.Animal.BaseMinTrapInterval, animal.Animal.BaseMaxTrapInterval,
                    stats.FlatTrappingInterval, stats.FlatMinTrappingInterval, stats.FlatMaxTrappingInterval,
                    stats.PercentTrappingInterval, stats.PercentMinTrappingInterval, stats.PercentMaxTrappingInterval,
                    -cycle.ActiveNativeBaitModifier, 0, trappingPercentDelta, cycle.TrappingInterval, totals, out trapping))
                return false;
            if (cycle.Bait is { } supply)
            {
                if (!Range(animal.Animal.BaseMinTrapInterval, animal.Animal.BaseMaxTrapInterval,
                        stats.FlatTrappingInterval, stats.FlatMinTrappingInterval, stats.FlatMaxTrappingInterval,
                        stats.PercentTrappingInterval, stats.PercentMinTrappingInterval, stats.PercentMaxTrappingInterval,
                        supply.IntervalModifier - cycle.ActiveNativeBaitModifier, 0, trappingPercentDelta, supply.BaitedInterval, totals, out var range))
                    return false;
                baited = range;
            }
            return true;
        }
    }

    private static bool Range(double baseMin, double baseMax, ModifierStatNodes? flat, ModifierStatNodes? flatMin,
        ModifierStatNodes? flatMax, ModifierStatNodes? percent, ModifierStatNodes? percentMin, ModifierStatNodes? percentMax,
        double setupPercent, double futureMaxFlat, double futurePercent, (double, double)? observed,
        Dictionary<ModifierStatNodes, double> totals, out (double, double) forecast)
    {
        forecast = default;
        if (!Read(flat, out var f) || !Read(flatMin, out var fmin) || !Read(flatMax, out var fmax) ||
            !Read(percent, out var p) || !Read(percentMin, out var pmin) || !Read(percentMax, out var pmax))
            return false;
        (double, double) Compose(double addedFlat, double addedPercent)
        {
            var min = Math.Floor((baseMin + (f + fmin)) * (1 + (p + pmin + setupPercent + addedPercent)));
            var max = Math.Floor((baseMax + (f + fmax + addedFlat)) * (1 + (p + pmax + setupPercent + addedPercent)));
            return (Math.Min(min, max), Math.Max(min, max));
        }
        forecast = Compose(futureMaxFlat, futurePercent);
        return observed == Compose(0, 0) && forecast.Item1 >= 0 && double.IsFinite(forecast.Item2);

        bool Read(ModifierStatNodes? node, out double value)
        {
            if (node is not null && totals.TryGetValue(node, out value))
                return true;
            var ok = HuntingSetupReader.TryReadTotal(node, out var total);
            value = total ?? double.NaN;
            if (!ok || !double.IsFinite(value))
                return false;
            if (node is not null)
                totals[node] = value;
            return true;
        }
    }
}
