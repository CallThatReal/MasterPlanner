// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using System.Collections.Generic;

namespace MasterPlanner;

internal static class HuntingFailureBonusResolver
{
    public static double? ReadTotal(double? total, int? sourceCount) =>
        total ?? (sourceCount == 0 ? 0d : null);

    public static (double? Value, string? Reason) FreshChance(
        double? activeChance, double baseChance, double? flatTotal, int failures, double failureBonus, double? increasedTotal = 0)
    {
        if (activeChance is not (>= 0 and <= 1))
            return (null, "Effective trapping success chance during the failure streak is missing or invalid.");
        if (failureBonus == 0)
            return (activeChance, null);

        const double tolerance = 1e-9;
        var streakBonus = failures * failureBonus;
        if (flatTotal is { } flat && increasedTotal is { } increased)
        {
            // Resolve accepted only an attributable flat bonus with no increased-chance interaction.
            // Subtract from the modifier total before clamping, including when the active chance is capped.
            var unclamped = baseChance + flat + baseChance * increased;
            if (!double.IsFinite(unclamped) || Math.Abs(Math.Clamp(unclamped, 0, 1) - activeChance.Value) > tolerance)
                return (null, "Trapping success chance during the failure streak does not match its native modifier totals.");
            return (Math.Clamp(unclamped - streakBonus, 0, 1), null);
        }

        if (activeChance.Value > tolerance && activeChance.Value < 1 - tolerance)
            return (Math.Clamp(activeChance.Value - streakBonus, 0, 1), null);
        return (null, "The flat trapping success chance total is unreadable, so the capped chance cannot be reversed.");
    }

    public static (double? Value, string? Reason) Resolve(
        IEnumerable<((string ClassId, string Name) Stat, double Value, bool Conditional)> modifiers,
        (string ClassId, string Name) flatChance, (string ClassId, string Name) increasedChance,
        double? increasedTotal, int? increasedSourceCount)
    {
        var increment = 0d;
        foreach (var modifier in modifiers)
        {
            if (modifier.Stat != flatChance && modifier.Stat != increasedChance)
                continue;
            if (modifier.Conditional)
                return (null, "The selected trap has a conditional or scaled failure chance modifier.");
            if (modifier.Stat == increasedChance && modifier.Value != 0)
                return (null, "The selected trap changes increased trapping success chance after a failure.");
            increment += modifier.Value;
        }

        if (!double.IsFinite(increment) || increment < 0 || increment > 1)
            return (null, "The selected trap's flat failure bonus is outside the supported probability range.");
        if (increment == 0)
            return (0, null);

        return ReadTotal(increasedTotal, increasedSourceCount) switch
        {
            double total when double.IsFinite(total) => (increment, null),
            null => (null, "Increased trapping success chance and its modifier sources are unreadable."),
            _ => (null, "The interaction between increased trapping success chance and the flat failure bonus is unverified.")
        };
    }
}
