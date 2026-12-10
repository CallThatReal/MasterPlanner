// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;

namespace MasterPlanner.Core;

public static class AstrologyLevelForecast
{
    public readonly record struct Method(string Id, double UnlockXp, double XpPerStudy, int StudyTicks, int BoostedTicks);
    public readonly record struct Stage(TrainingStep<long> Study, bool Boosted, long Ticks);
    public sealed record Route(TimeSpan Duration, IReadOnlyList<Stage> Stages);

    public static Route? Calculate(IReadOnlyList<Method> methods, double current, double target, double cap,
        double tickMilliseconds, long equippedCharges = 0, double chargePreservation = 0)
    {
        if (!Progression.IsValid(current, target, cap) || tickMilliseconds is not (> 0 and < double.PositiveInfinity) ||
            equippedCharges < 0 || chargePreservation is not (>= 0 and <= 1))
            return null;
        var candidates = methods.Where(method => method.UnlockXp is >= 0 and < double.PositiveInfinity &&
            method.XpPerStudy is > 0 and < double.PositiveInfinity && method.StudyTicks > 0 && method.BoostedTicks > 0).ToArray();
        var unlocks = Progression.Boundaries(candidates.Select(method => (double?)method.UnlockXp), current, target);
        var expectedCoverage = Math.Ceiling(DiscreteRewardStoppingTime.ExpectedActionsBeforeDepletion(equippedCharges, chargePreservation));
        var coverage = equippedCharges == 0 ? 0 : expectedCoverage >= long.MaxValue ? long.MaxValue : (long)expectedCoverage;
        var stages = new List<Stage>();
        double totalTicks = 0;
        while (current < target)
        {
            var assisted = coverage > 0;
            var best = candidates.Where(method => method.UnlockXp <= current)
                .DefaultIfEmpty().MaxBy(method => method.XpPerStudy / (assisted ? method.BoostedTicks : method.StudyTicks));
            if (best.Id is null)
                return null;
            var interval = assisted ? best.BoostedTicks : best.StudyTicks;
            var boundary = Progression.NextBoundary(unlocks, current, target) ?? target;
            var count = Progression.ActionsToReach(current, boundary, best.XpPerStudy, long.MaxValue / interval);
            if (count <= 0)
                return null;
            if (assisted)
                count = Math.Min(count, coverage);
            var end = Progression.CarryXp(current, best.XpPerStudy, count, cap);
            if (end <= current)
                return null;
            var elapsed = count * interval;
            var boosted = assisted && interval < best.StudyTicks;
            stages.Add(new(new(best.Id, count, current, end), boosted, elapsed));
            totalTicks += elapsed;
            current = end;
            if (assisted && coverage != long.MaxValue)
                coverage -= count;
        }

        var milliseconds = totalTicks * tickMilliseconds;
        return milliseconds < TimeSpan.MaxValue.TotalMilliseconds
            ? new(TimeSpan.FromMilliseconds(milliseconds), stages.AsReadOnly())
            : null;
    }
}
