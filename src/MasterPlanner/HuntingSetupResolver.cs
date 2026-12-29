// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using System.Collections.Generic;
using MasterPlanner.Core;

namespace MasterPlanner;

internal static class HuntingSetupResolver
{
    internal const string UnverifiedBonuses = "Unable to verify bonuses for this setup.";
    internal const string TraplessChoice = "trapless";

    internal static string? UnverifiedScope(string? scopedFamily, string? scopedItem,
        string? animalFamily, string? nativeItem, string? desiredItem)
    {
        // The family belongs to the animal and remains active in Trapless mode.
        if (scopedFamily is not null && scopedFamily != animalFamily)
            return $"trap family {scopedFamily} does not match the animal's designated family";
        if (scopedItem is not null && (scopedItem != nativeItem || scopedItem != desiredItem))
            return $"item {scopedItem} cannot be carried from {nativeItem ?? "no physical trap"} to {desiredItem ?? "no physical trap"}";
        return null;
    }

    internal sealed record Setup(string? TrapId, bool Trapless, double FlatChance, double Preservation, double FailureBonus);
    internal sealed record NativeStats(double BaseChance, double? FlatChance, double? IncreasedChance,
        double? Preservation, double? EffectiveChance, int Failures);

    internal static int Select(IReadOnlyList<string> choices, string? manual, string? nativeTrap,
        bool nativeTrapless = false, bool traplessEligible = false)
    {
        var native = nativeTrapless ? (traplessEligible ? TraplessChoice : null) : nativeTrap;
        for (var i = 0; i < choices.Count; i++)
            if (choices[i] == manual)
                return i;
        for (var i = 0; i < choices.Count; i++)
            if (choices[i] == native)
                return i;
        for (var i = 0; i < choices.Count; i++)
            if (choices[i].AsSpan(choices[i].IndexOf(':') + 1).StartsWith("Basic", StringComparison.Ordinal))
                return i;
        return choices.Count == 0 ? -1 : 0;
    }

    internal static HuntingCycle Substitute(HuntingCycle cycle, NativeStats stats, Setup native, Setup desired)
    {
        var result = cycle with { TrapItemId = desired.TrapId, TraplessEnabled = desired.Trapless };
        if (stats.FlatChance is not { } flat || stats.IncreasedChance is not { } increased ||
            !double.IsFinite(flat) || !double.IsFinite(increased))
            return result with { Limitation = "Native flat or increased trapping chance totals are unreadable." };
        if (stats.Preservation is not (>= 0 and <= 1))
            return result with { Limitation = "Native trap preservation is missing or outside the supported range." };
        if (stats.EffectiveChance is not (>= 0 and <= 1) || stats.BaseChance is not (>= 0 and <= 1))
            return result with { Limitation = "The native effective or base trapping success chance is missing or invalid." };

        const double tolerance = 1e-9;
        var baselineFlat = flat - native.FlatChance - stats.Failures * native.FailureBonus;
        var baselinePreservation = stats.Preservation.Value - native.Preservation;
        double Chance(double flatBonus) => Math.Clamp(stats.BaseChance + flatBonus + stats.BaseChance * increased, 0, 1);
        // Reapply the observed setup before substituting. All deltas are applied upstream of the clamp.
        var nativeChance = Chance(baselineFlat + native.FlatChance + stats.Failures * native.FailureBonus);
        var nativeFreshChance = Chance(baselineFlat + native.FlatChance);
        var nativePreservation = baselinePreservation + native.Preservation;
        if (Math.Abs(nativeChance - stats.EffectiveChance.Value) > tolerance ||
            cycle is { Limitation: null, RawTrappingSuccessChance: { } fresh } && Math.Abs(nativeFreshChance - fresh) > tolerance ||
            cycle.RawTrapPreservation is { } preservation && Math.Abs(nativePreservation - preservation) > tolerance)
            return result with { Limitation = "Reconstructed Hunting statistics do not match the native setup." };

        return result with
        {
            RawFreshTrappingChance = stats.BaseChance + baselineFlat + desired.FlatChance + stats.BaseChance * increased,
            RawTrappingSuccessChance = Chance(baselineFlat + desired.FlatChance),
            RawTrapPreservation = desired.Trapless ? 0 : Math.Clamp(baselinePreservation + desired.Preservation, 0, 1),
            RawConsecutiveFailureBonus = desired.FailureBonus,
            ConsecutiveFailureBonusLimitation = null,
            Limitation = null
        };
    }
}
