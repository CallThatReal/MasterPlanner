// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;

namespace MasterPlanner.Core;

internal static class MiningTimeline
{
    internal readonly record struct Phase(double Hits, double Breaks, double Prospecting);

    // Roll the bounded prospecting states for short hit-limited phases. Large phases use the
    // same renewal rate as stationary estimates and start the tail at fresh-rock progress.
    public static Phase? Depletion(MiningCycle rock, MiningConsumableLimit consumable, bool conservative,
        bool noPreservation, double? coverage = null)
    {
        var actions = coverage ?? consumable.CoveredActions(conservative || noPreservation);
        var initial = rock.InitialProspecting ?? rock.RawMinimumProspecting;
        var first = GatheringCalculator.HitsPerRock(rock, conservative, initial);
        var fresh = GatheringCalculator.HitsPerRock(rock, conservative);
        if (actions is not (> 0 and < double.PositiveInfinity) || first is null || fresh is null ||
            initial is not { } start || rock.RawMinimumProspecting is not { } minimum || rock.RawBreakChance is not { } chance)
            return null;
        if (consumable.ConsumedOnBreak)
            return new(first.Value + (actions - 1) * fresh.Value, actions, minimum);

        var firstCap = GatheringCalculator.HitsPerRock(rock, true, initial);
        var freshCap = GatheringCalculator.HitsPerRock(rock, true);
        if (actions > 2_000 || firstCap is not (>= 1 and <= 512) || freshCap is not (>= 1 and <= 512))
            return new(actions, actions < first.Value ? 0 : 1 + (actions - first.Value) / fresh.Value, minimum);

        var count = Math.Max((int)firstCap.Value, (int)freshCap.Value);
        var states = new double[count];
        var next = new double[count];
        var unopened = 1d;
        var breaks = 0d;
        var roll = conservative ? 0 : chance;
        var duration = Math.Floor(actions);
        for (var hit = 0; hit < duration; hit++)
        {
            Array.Clear(next);
            var firstRate = hit + 1 >= firstCap.Value ? 1 : roll;
            var newBreaks = unopened * firstRate;
            unopened *= 1 - firstRate;
            for (var progress = 0; progress < (int)freshCap.Value; progress++)
            {
                var rate = progress + 1 >= freshCap.Value ? 1 : roll;
                newBreaks += states[progress] * rate;
                if (progress + 1 < next.Length)
                    next[progress + 1] += states[progress] * (1 - rate);
            }
            breaks += newBreaks;
            next[0] += newBreaks;
            (states, next) = (next, states);
        }
        var expectedProgress = unopened * Math.Min(1, start + duration * chance);
        for (var progress = 0; progress < states.Length; progress++)
            expectedProgress += states[progress] * (minimum + progress * chance);
        return new(duration, breaks, Math.Clamp(expectedProgress, 0, 1));
    }
}
