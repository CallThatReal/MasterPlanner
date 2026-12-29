// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using static MasterPlanner.Core.Tests.ProductionModelTests;

namespace MasterPlanner.Core.Tests;

internal static class AstrologyStudyTimingTests
{
    internal static readonly (string Name, Action Run)[] Cases =
    [
        (nameof(AstrologyTimingUsesNextUnearnedThreshold), AstrologyTimingUsesNextUnearnedThreshold),
        (nameof(AstrologyTimingUsesWholeStudies), AstrologyTimingUsesWholeStudies),
        (nameof(AstrologyTimingUsesOnlyTheFirstActiveRemainder), AstrologyTimingUsesOnlyTheFirstActiveRemainder),
        (nameof(AstrologyTimingMatchesNativeTickRounding), AstrologyTimingMatchesNativeTickRounding),
        (nameof(AstrologyTimingReconcilesDeedreeDisplayedInterval), AstrologyTimingReconcilesDeedreeDisplayedInterval),
        (nameof(AstrologyTimingRejectsInvalidStatsAndHandlesReadySlots), AstrologyTimingRejectsInvalidStatsAndHandlesReadySlots),
        (nameof(AstrologyLevelProjectsEligibleUnlocks), AstrologyLevelProjectsEligibleUnlocks),
        (nameof(AstrologyLevelRanksByEffectiveRateAndKeepsNativeTies), AstrologyLevelRanksByEffectiveRateAndKeepsNativeTies),
        (nameof(AstrologyLevelComparesWholeStudyFinishes), AstrologyLevelComparesWholeStudyFinishes),
        (nameof(AstrologyLevelIncludesFinalBoostedStudy), AstrologyLevelIncludesFinalBoostedStudy)
    ];

    private static void AstrologyTimingUsesNextUnearnedThreshold()
    {
        int[] thresholds = [12, 66, 178, 290, 582, 1194, 2374, 3554, 5744, 9076, 14426, 19776,
            27842, 38640, 52268, 65896];
        Equal<int?>(27842, AstrologyStudyTiming.NextMinorThreshold(12, thresholds));
        Equal<int?>(38640, AstrologyStudyTiming.NextMinorThreshold(13, thresholds));
        Equal<int?>(52268, AstrologyStudyTiming.NextMinorThreshold(14, thresholds));
        Equal<int?>(null, AstrologyStudyTiming.NextMinorThreshold(16, thresholds));
    }

    private static void AstrologyTimingUsesWholeStudies()
    {
        Equal<TimeSpan?>(TimeSpan.FromSeconds(36), AstrologyStudyTiming.UntilThreshold(0, 12, 1, 3000, 50, null));
        Equal<TimeSpan?>(TimeSpan.FromSeconds(6), AstrologyStudyTiming.UntilThreshold(9, 12, 1.49, 2000, 50, null));
        Equal<TimeSpan?>(TimeSpan.FromSeconds(4), AstrologyStudyTiming.UntilThreshold(9, 12, 1.5, 2000, 50, null));
    }

    private static void AstrologyTimingUsesOnlyTheFirstActiveRemainder()
    {
        Equal<TimeSpan?>(TimeSpan.FromMilliseconds(3100), AstrologyStudyTiming.UntilThreshold(9, 12, 1.5, 3000, 50, 2));
        Equal<TimeSpan?>(TimeSpan.FromMilliseconds(100), AstrologyStudyTiming.UntilThreshold(11, 12, 1.5, 3000, 50, 2));
    }

    private static void AstrologyTimingMatchesNativeTickRounding()
    {
        Equal<TimeSpan?>(TimeSpan.FromMilliseconds(5500), AstrologyStudyTiming.UntilThreshold(10, 12, 1, 2760, 50, null));
    }

    private static void AstrologyTimingReconcilesDeedreeDisplayedInterval()
    {
        const double tickMilliseconds = 1000d / 60;
        // The screenshot's configured 2760 ms becomes 166 ticks. Use a representative active remainder.
        var estimate = AstrologyStudyTiming.UntilThreshold(19788.40, 27842, 1.47, 2760, tickMilliseconds, 95);
        Equal(15158d, Math.Ceiling(estimate!.Value.TotalSeconds));
        Equal(36.52d, Math.Round(estimate.Value.TotalSeconds - (5478 * 2.76 + 95d / 60), 2));
    }

    private static void AstrologyTimingRejectsInvalidStatsAndHandlesReadySlots()
    {
        Equal<TimeSpan?>(TimeSpan.Zero, AstrologyStudyTiming.UntilThreshold(12, 12, 0, 0, 50, null));
        Equal<TimeSpan?>(null, AstrologyStudyTiming.UntilThreshold(11, 12, 0, 3000, 50, null));
        Equal<TimeSpan?>(null, AstrologyStudyTiming.UntilThreshold(11, 12, 1, double.NaN, 50, null));
        Equal<TimeSpan?>(null, AstrologyStudyTiming.UntilThreshold(0, 12, double.Epsilon, 3000, 50, null));
    }

    private static void AstrologyLevelProjectsEligibleUnlocks()
    {
        var unavailable = Progression.UnlockXp([new(false, false, 8), new(false, false, null)]);
        Equal<double?>(null, unavailable);
        var alternative = Progression.UnlockXp([new(false, false, 9), new(false, false, null), new(true, true, null)]);
        Equal<double?>(9, alternative);
        AstrologyLevelForecast.Method[] methods = [new("opening", 0, 4, 60, 60), new("unlocked", 9, 7, 60, 60)];
        var route = AstrologyLevelForecast.Calculate(methods, 0, 20, 30, 50)!;
        Equal(2, route.Stages.Count);
        Equal(3L, route.Stages[0].Study.Actions);
        Equal(12d, route.Stages[1].Study.StartXp);
        Equal(2L, route.Stages[1].Study.Actions);
        Equal(TimeSpan.FromSeconds(15), route.Duration);
        Equal<AstrologyLevelForecast.Route?>(null, AstrologyLevelForecast.Calculate([methods[1]], 0, 20, 30, 50));
    }

    private static void AstrologyLevelRanksByEffectiveRateAndKeepsNativeTies()
    {
        AstrologyLevelForecast.Method[] methods = [new("first", 0, 5, 60, 60), new("tie", 0, 10, 120, 120),
            new("high XP but slower", 0, 12, 180, 180)];
        foreach (var target in new[] { 10, 30, 60, 80, 92, 99 })
        {
            var route = AstrologyLevelForecast.Calculate(methods, 0, target, 100, 50)!;
            Equal("first", route.Stages[0].Study.ActivityId);
            Equal((long)Math.Ceiling(target / 5d), route.Stages[0].Study.Actions);
        }
    }

    private static void AstrologyLevelComparesWholeStudyFinishes()
    {
        AstrologyLevelForecast.Method[] methods = [new("higher rate", 0, 6, 5, 4), new("one study", 0, 10, 9, 7)];
        var ordinary = AstrologyLevelForecast.Calculate(methods, 0, 10, 100, 1000)!;
        Equal(TimeSpan.FromSeconds(9), ordinary.Duration);
        Equal(1, ordinary.Stages.Count);
        Equal("one study", ordinary.Stages[0].Study.ActivityId);
        var assisted = AstrologyLevelForecast.Calculate(methods, 0, 10, 100, 1000, equippedCharges: 1)!;
        Equal(TimeSpan.FromSeconds(7), assisted.Duration);
        Equal(1, assisted.Stages.Count);
        Equal(true, assisted.Stages[0].Boosted);
    }

    private static void AstrologyLevelIncludesFinalBoostedStudy()
    {
        AstrologyLevelForecast.Method[] methods = [new("plain", 0, 4, 60, 60), new("potion winner", 0, 4, 61, 58)];
        var route = AstrologyLevelForecast.Calculate(methods, 0, 20, 30, 50, equippedCharges: 1, chargePreservation: 0.5)!;
        Equal(2, route.Stages.Count);
        Equal("potion winner", route.Stages[0].Study.ActivityId);
        Equal(2L, route.Stages[0].Study.Actions);
        Equal(true, route.Stages[0].Boosted);
        Equal("plain", route.Stages[1].Study.ActivityId);
        Equal(3L, route.Stages[1].Study.Actions);
        Equal(false, route.Stages[1].Boosted);
        Equal(TimeSpan.FromMilliseconds(14800), route.Duration);
    }
}
