// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Threading;

namespace MasterPlanner.Core;

internal static class MiningTimeline
{
    internal readonly record struct Phase(double Hits, double Breaks, double Prospecting);
    internal readonly record struct Goal(double Hits, double Breaks, double Credit, double? Prospecting);
    internal sealed record FiniteResult(double Hits, double Breaks, double Credit, double Milliseconds,
        double Prospecting, double? PendingInterval, IReadOnlyDictionary<string, double> Spent, double AuxiliaryCredit,
        double? FirstDepletionMilliseconds);

    // Each mask describes the native stats with exactly those supplies still active.
    // The shared ledger carries expected debits, while each phase has its own hit/break cadence.
    internal static FiniteResult? Forecast(MiningFiniteProfile profile, double target, double? initialProgress,
        double? pendingInterval, Func<MiningDepletedStats, double, Goal?> finish,
        Func<MiningDepletedStats, (double Hit, double Break)?> creditRates, bool conservative, bool noPreservation,
        CancellationToken token, IReadOnlyDictionary<string, double>? spentBefore = null,
        Func<MiningDepletedStats, Phase, double>? auxiliaryCredit = null, MiningSightingsLogs? logs = null,
        double logHitsBefore = 0, bool stopAtDepletion = false)
    {
        var supplies = profile.Supplies;
        if (supplies.Count is < 1 or > 3 || profile.Profiles.Count != 1 << supplies.Count ||
            target is not (> 0 and < double.PositiveInfinity))
            return null;
        var remaining = new double[supplies.Count];
        var spent = new Dictionary<string, double>(StringComparer.Ordinal);
        var mask = 0;
        for (var i = 0; i < supplies.Count; i++)
        {
            var supply = supplies[i];
            if (supply.Preservation is not (>= 0 and <= 1))
                return null;
            remaining[i] = Math.Max(0, supply.Equipped - (spentBefore?.GetValueOrDefault(supply.ItemId) ?? 0));
            if (remaining[i] > 0) mask |= 1 << i;
        }
        var hits = 0d;
        var breaks = 0d;
        var credit = 0d;
        var milliseconds = 0d;
        var auxiliary = 0d;
        double? firstDepletion = null;
        var progress = initialProgress ?? profile.Profiles[mask].Cycle.RawMinimumProspecting ?? 0;
        var logSpend = conservative || noPreservation ? 1 : 1 - logs?.Preservation;
        var logBoundary = logs is { Equipped: > 0 } && logSpend is > 0
            ? Math.Floor((logs.Equipped - 1) / logSpend.Value) + 1 - logHitsBefore : double.PositiveInfinity;
        for (var phaseIndex = 0; phaseIndex <= supplies.Count; phaseIndex++)
        {
            token.ThrowIfCancellationRequested();
            var stats = profile.Profiles[mask];
            var rock = stats.Cycle with { InitialProspecting = progress };
            stats = stats with { Cycle = rock };
            if (stats.Interval is not (> 0 and < double.PositiveInfinity)) return null;
            var goal = finish(stats, target - credit);
            Phase? depletion = null;
            var depletionIndex = -1;
            for (var i = 0; i < supplies.Count; i++)
            {
                if ((mask & (1 << i)) == 0) continue;
                var supply = supplies[i];
                var spendRate = conservative || noPreservation ? 1 : 1 - supply.Preservation;
                if (spendRate == 0) continue;
                var actions = remaining[i] / spendRate;
                var effect = new MiningConsumableLimit(supply.ItemId, supply.Equipped, 1) { ConsumedOnBreak = supply.OnXp };
                var boundary = Depletion(rock, effect, conservative, noPreservation, actions, fractional: true);
                if (boundary is null) return null;
                if (depletion is null || boundary.Value.Hits < depletion.Value.Hits)
                {
                    depletion = boundary;
                    depletionIndex = i;
                }
            }
            var finished = goal is { } terminal && (depletion is null || terminal.Hits <= depletion.Value.Hits);
            Phase step;
            double award;
            if (finished)
            {
                var terminalGoal = goal!.Value;
                step = new(terminalGoal.Hits, terminalGoal.Breaks, terminalGoal.Prospecting ?? progress);
                award = terminalGoal.Credit;
            }
            else if (depletion is { } prefix && creditRates(stats) is { } rates)
            {
                step = prefix;
                award = prefix.Hits * rates.Hit + prefix.Breaks * rates.Break;
            }
            else return null;
            if (!double.IsFinite(step.Hits) || step.Hits <= 0 || !double.IsFinite(award) || award < 0)
                return null;
            hits += step.Hits;
            breaks += step.Breaks;
            credit += award;
            auxiliary += auxiliaryCredit?.Invoke(stats, step) ?? 0;
            milliseconds += step.Hits * stats.Interval + Math.Min(1, step.Hits) * ((pendingInterval ?? stats.Interval) - stats.Interval);
            progress = step.Prospecting;
            pendingInterval = stats.Interval; // The native timer has restarted before any depletion callback.
            // A manual refill restarts the timer from current stats if the equipped log ends here.
            if (Math.Abs(hits - logBoundary) < 1e-8) pendingInterval = null;
            for (var i = 0; i < supplies.Count; i++)
            {
                if ((mask & (1 << i)) == 0) continue;
                var supply = supplies[i];
                var rate = conservative || noPreservation ? 1 : 1 - supply.Preservation;
                var used = Math.Min(remaining[i], (supply.OnXp ? step.Breaks : step.Hits) * rate);
                if (!finished && i == depletionIndex) used = remaining[i];
                remaining[i] -= used;
                spent[supply.ItemId] = spent.GetValueOrDefault(supply.ItemId) + used;
                if (remaining[i] <= 1e-8) mask &= ~(1 << i);
            }
            if (finished || credit >= target)
                return stopAtDepletion ? null :
                    new(hits, breaks, credit, milliseconds, progress, pendingInterval, spent, auxiliary, firstDepletion);
            firstDepletion ??= milliseconds;
            if (stopAtDepletion)
                return new(hits, breaks, credit, milliseconds, progress, pendingInterval, spent, auxiliary, firstDepletion);
        }
        return null;
    }

    // Roll the bounded prospecting states for short hit-limited phases. Large phases use the
    // same renewal rate as stationary estimates and start the tail at fresh-rock progress.
    public static Phase? Depletion(MiningCycle rock, MiningConsumableLimit consumable, bool conservative,
        bool noPreservation, double? coverage = null, bool fractional = false)
    {
        var actions = coverage ?? consumable.CoveredActions(conservative || noPreservation);
        var initial = rock.InitialProspecting ?? rock.RawMinimumProspecting;
        var first = GatheringCalculator.HitsPerRock(rock, conservative, initial);
        var fresh = GatheringCalculator.HitsPerRock(rock, conservative);
        if (actions is not (> 0 and < double.PositiveInfinity) || first is null || fresh is null ||
            initial is not { } start || rock.RawMinimumProspecting is not { } minimum || rock.RawBreakChance is not { } chance)
            return null;
        if (consumable.ConsumedOnBreak)
            return new(actions < 1 ? first.Value * actions : first.Value + (actions - 1) * fresh.Value, actions, minimum);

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
        // Fractional expected coverage is a bounded interpolation of the next hit.
        var fraction = fractional ? actions - duration : 0;
        if (fraction > 0)
        {
            var firstRate = duration + 1 >= firstCap.Value ? 1 : roll;
            var nextBreaks = unopened * firstRate;
            var nextProgress = unopened * (firstRate * minimum + (1 - firstRate) * Math.Min(1, start + (duration + 1) * chance));
            for (var i = 0; i < states.Length; i++)
            {
                var rate = i + 1 >= freshCap.Value ? 1 : roll;
                nextBreaks += states[i] * rate;
                nextProgress += states[i] * (rate * minimum + (1 - rate) * Math.Min(1, minimum + (i + 1) * chance));
            }
            breaks += fraction * nextBreaks;
            expectedProgress += fraction * (nextProgress - expectedProgress);
        }
        return new(duration + fraction, breaks, Math.Clamp(expectedProgress, 0, 1));
    }
}
