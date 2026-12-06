// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Threading;
using static MasterPlanner.Core.DiscreteRewardStoppingTime;

namespace MasterPlanner.Core.Tests;

internal static class StoppingTimeTests
{
    internal static (string Name, Action Run)[] Cases =>
    [
        (nameof(FishingStoppingTimeFirstArrivalAndLots), FishingStoppingTimeFirstArrivalAndLots),
        (nameof(FishingStoppingTimeMatchesExhaustiveFinitePhases), FishingStoppingTimeMatchesExhaustiveFinitePhases),
        (nameof(FishingStoppingTimeBoundsContainExactEstimates), FishingStoppingTimeBoundsContainExactEstimates),
        (nameof(FishingStoppingTimeFailsClosed), FishingStoppingTimeFailsClosed)
    ];

    private static void FishingStoppingTimeFirstArrivalAndLots()
    {
        Near(2, Estimate(1, [new(0, .5), new(3, .5)])!.Value.Ordinary.Midpoint);
        var fixedLot = Estimate(4, [new(3, .5)])!.Value;
        Near(4, fixedLot.Ordinary.Midpoint);
        Near(6, (double)fixedLot.DependableOutput);
        Near(1.5, Estimate(2, [new(1, .5), new(2, .5)])!.Value.Ordinary.Midpoint);
        var early = Estimate(1, [new(1, .25)], [new(1, .5)], 2)!.Value;
        Near(1.5, early.Boosted.Midpoint);
        Near(1, early.Ordinary.Midpoint);
        Near(2, early.ReservedBoostedAttempts);
        Near(0, Estimate(2, [], [new(1, 1)], 2)!.Value.Ordinary.Midpoint);
    }

    private static void FishingStoppingTimeMatchesExhaustiveFinitePhases()
    {
        Payout[] boosted = [new(0, .25), new(1, .50), new(3, .25)];
        for (var target = 1; target <= 9; target++)
        for (var capacity = 1; capacity <= 5; capacity++)
        {
            var exact = Estimate(target, [new(2, .5)], boosted, capacity)!.Value;
            var oracle = Enumerate(target, capacity);
            Near(oracle.Boosted, exact.Boosted.Midpoint);
            Near(oracle.Ordinary, exact.Ordinary.Midpoint);
        }
        (double Boosted, double Ordinary) Enumerate(int remaining, int bait)
        {
            if (remaining <= 0) return (0, 0);
            if (bait == 0) return (0, 2 * Math.Ceiling(remaining / 2d));
            var expected = (Boosted: 1d, Ordinary: 0d);
            foreach (var outcome in boosted)
            {
                var child = Enumerate(remaining - (int)outcome.Units, bait - 1);
                expected.Boosted += child.Boosted * outcome.Probability;
                expected.Ordinary += child.Ordinary * outcome.Probability;
            }
            return expected;
        }
    }

    private static void FishingStoppingTimeBoundsContainExactEstimates()
    {
        Payout[] tail = [new(1, .35), new(4, .30), new(7, .1)];
        Payout[] head = [new(1, .4), new(10, .40)];
        for (var target = 1; target <= 90; target++)
        foreach (var coverage in new[] { 0, 1, 7, 25 })
        {
            var exact = Estimate(target, tail, head, coverage)!.Value;
            var bound = Estimate(target, tail, head, coverage, workLimit: 0)!.Value;
            Contains(bound.Boosted, exact.Boosted.Midpoint);
            Contains(bound.Ordinary, exact.Ordinary.Midpoint);
        }
        var bulk = Estimate(10_000_000, tail)!.Value.Ordinary;
        Near(6 / 2.25, bulk.Upper - bulk.Lower);
    }

    private static void FishingStoppingTimeFailsClosed()
    {
        if (Estimate(1, [new(1, double.NaN)]) is not null ||
            Estimate(1, [new(0, 1)]) is not null ||
            Estimate(1, [], [new(1, .5)], 10) is not null)
            throw new InvalidOperationException("Invalid or non-completing reward distribution was accepted.");
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        try { Estimate(100, [new(2, .5)], token: cancellation.Token); }
        catch (OperationCanceledException) { return; }
        throw new InvalidOperationException("Cancellation was ignored.");
    }

    private static void Contains(Bounds bound, double value)
    {
        if (value < bound.Lower - 1e-8 || value > bound.Upper + 1e-8)
            throw new InvalidOperationException($"Value {value} escaped {bound}.");
    }

    private static void Near(double expect, double actual)
    {
        if (Math.Abs(expect - actual) > 1e-8)
            throw new InvalidOperationException($"Expected {expect}, got {actual}.");
    }
}
