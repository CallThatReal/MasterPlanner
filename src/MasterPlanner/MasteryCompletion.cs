// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;

namespace MasterPlanner;

internal sealed class MasteryCompletion
{
    private static readonly string[] Messages =
    [
        "Nothing left to plan. A rather inconvenient outcome for a planner.",
        "Estimated time remaining: Surprisingly, zero.",
        "Required materials: A sense of accomplishment.",
        "All requirements satisfied. You may now find something else to obsess over.",
        "Congratulations. This window is now unemployed.",
        "The calculations suggest you've already done the thing."
    ];

    private string? _message;

    public string GetMessage(Random random) => _message ??= Messages[random.Next(Messages.Length)];

    public void Close() => _message = null;

    public static long? RemainingQuantity(double? current, double? required)
    {
        if (current is not >= 0 || required is not >= 0 || !double.IsFinite(current.Value) || !double.IsFinite(required.Value))
            return null;

        var remaining = Math.Ceiling(Math.Max(0, required.Value - current.Value));
        return remaining < (double)long.MaxValue ? (long)remaining : null;
    }


    public static string FormatProgress(double? current, double? required)
    {
        if (current is not >= 0 || required is not >= 0 || !double.IsFinite(current.Value) || !double.IsFinite(required.Value))
            return "Progress unavailable";

        return $"{Quantity(current.Value)} / {Quantity(required.Value)}";

        static string Quantity(double value) => value.ToString(value == Math.Truncate(value) ? "N0" : "G");
    }
}
