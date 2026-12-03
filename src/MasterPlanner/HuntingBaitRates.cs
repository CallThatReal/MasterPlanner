// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;

namespace MasterPlanner;

internal static class HuntingBaitRates
{
    internal sealed record Endpoint(double Base, double Flat, double Percent);

    internal static ((double Minimum, double Maximum) Unbaited, (double Minimum, double Maximum) Baited)? Reconstruct(
        Endpoint minimum, Endpoint maximum, (double Minimum, double Maximum) observed, double activeBait, double bait)
    {
        (double Minimum, double Maximum) Range(double delta)
        {
            var low = Math.Floor((minimum.Base + minimum.Flat) * (1 + (minimum.Percent + delta)));
            var high = Math.Floor((maximum.Base + maximum.Flat) * (1 + (maximum.Percent + delta)));
            return (Math.Min(low, high), Math.Max(low, high));
        }

        var live = Range(0);
        if (live != observed || !Valid(live))
            return null;
        var unbaited = Range(-activeBait);
        var baited = Range(bait - activeBait);
        return Valid(unbaited) && Valid(baited) ? (unbaited, baited) : null;
    }

    private static bool Valid((double Minimum, double Maximum) range) =>
        range.Minimum >= 0 && double.IsFinite(range.Maximum);
}
