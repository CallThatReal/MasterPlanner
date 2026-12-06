// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;

namespace MasterPlanner.Core;

public static class FishingBaitRates
{
    public static double? CastInterval(double? lower, double? upper, bool conservative = false)
    {
        if (lower is not { } minimum || !double.IsFinite(minimum) || minimum < 0 ||
            upper is not { } maximum || !double.IsFinite(maximum) || maximum < minimum)
            return null;
        return conservative ? maximum : minimum + (maximum - minimum) / 2;
    }

    // None is the first choice and has an empty key. A null override follows the native selection.
    public static int Select(IReadOnlyList<string> choices, string? manual, string? native)
    {
        var nativeIndex = 0;
        for (var index = 0; index < choices.Count; index++)
        {
            if (choices[index] == manual)
                return index;
            if (choices[index] == native)
                nativeIndex = index;
        }
        return nativeIndex;
    }

    public static double? ChangeChance(double baseChance, double flat, double increased, double observed,
        double flatChange, double increasedChange)
    {
        var matchesBasePercent = Near(Math.Clamp(baseChance + flat + baseChance * increased, 0, 1), observed);
        var matchesFlatBeforePercent = Near(Math.Clamp((baseChance + flat) * (1 + increased), 0, 1), observed);
        if (!matchesBasePercent && !matchesFlatBeforePercent)
            return null;

        flat += flatChange;
        increased += increasedChange;
        var basePercent = Math.Clamp(baseChance + flat + baseChance * increased, 0, 1);
        var flatBeforePercent = Math.Clamp((baseChance + flat) * (1 + increased), 0, 1);
        if (matchesBasePercent && matchesFlatBeforePercent && !Near(basePercent, flatBeforePercent))
            return null;
        return matchesBasePercent ? basePercent : flatBeforePercent;
    }

    private static bool Near(double a, double b) => Math.Abs(a - b) <= 1e-9;
}
