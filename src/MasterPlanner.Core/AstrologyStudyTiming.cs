// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;

namespace MasterPlanner.Core;

public static class AstrologyStudyTiming
{
    public static int? NextMinorThreshold(int earned, IReadOnlyList<int> thresholds) =>
        earned >= 0 && earned < thresholds.Count ? thresholds[earned] : null;

    public static TimeSpan? UntilThreshold(double knowledge, int threshold, double knowledgePerStudy,
        double intervalMilliseconds, double tickMilliseconds, int? activeTicksLeft)
    {
        if (!double.IsFinite(knowledge) || knowledge < 0 || threshold <= 0)
            return null;
        if (knowledge >= threshold)
            return TimeSpan.Zero;
        if (knowledgePerStudy is not (> 0 and < double.PositiveInfinity) ||
            tickMilliseconds is not (> 0 and < double.PositiveInfinity) ||
            intervalMilliseconds < tickMilliseconds || !double.IsFinite(intervalMilliseconds) ||
            activeTicksLeft < 0)
            return null;

        var studies = Math.Ceiling((threshold - knowledge) / knowledgePerStudy);
        // The native timer rounds the configured interval to the nearest game tick.
        var intervalTicks = Math.Round(intervalMilliseconds / tickMilliseconds);
        var ticks = (studies - 1) * intervalTicks + (activeTicksLeft ?? intervalTicks);
        var milliseconds = ticks * tickMilliseconds;
        return milliseconds >= 0 && milliseconds < TimeSpan.MaxValue.TotalMilliseconds
            ? TimeSpan.FromMilliseconds(milliseconds)
            : null;
    }
}
