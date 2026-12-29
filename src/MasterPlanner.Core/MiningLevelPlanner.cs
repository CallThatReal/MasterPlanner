// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace MasterPlanner.Core;

public static partial class ProductionChainCalculator
{
    public sealed record MiningLevelStats(double? Interval, MiningCycle Cycle);
    public sealed record MiningLevelRoute(TimeSpan Duration, IReadOnlyList<TrainingStep<double>> Steps,
        IReadOnlyDictionary<string, MiningLogEstimate> Logs)
    {
        internal IReadOnlyDictionary<string, double> FiniteSpent { get; init; } = new Dictionary<string, double>();
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
        public TimeSpan Preparation { get; init; }
    }
    private sealed record MiningTrainingState(double Xp, double Milliseconds,
        IReadOnlyList<TrainingStep<double>> Steps, IReadOnlyDictionary<string, double> LogHits,
        IReadOnlyDictionary<string, double> ConsumableActions)
    {
        public IReadOnlyDictionary<string, double> FiniteSpent { get; init; } = new Dictionary<string, double>();
        public IReadOnlyDictionary<string, double> Prospecting { get; init; } = new Dictionary<string, double>();
        public double? PendingInterval { get; init; }
    }

    public static bool IsMiningLevelObjective(int level) => level is 10 or 30 or 60 or 80 or 92 or 99;

    public static MiningLevelRoute? ForecastMiningLevel(IReadOnlyList<ProgressionMethod<MiningLevelStats>> methods,
        ProductionInventory inventory, double current, double target, double cap, string? selected = null,
        CancellationToken token = default)
    {
        if (!double.IsFinite(cap) || !Progression.IsValid(current, target, cap))
            return null;
        var start = new MiningTrainingState(current, 0, [], new Dictionary<string, double>(), new Dictionary<string, double>());
        var knownLogs = methods.Select(method => method.At(current).Effective.Cycle.SightingsLogs)
            .OfType<MiningSightingsLogs>().DistinctBy(log => log.ItemId).ToDictionary(log => log.ItemId);
        var boundaries = Progression.Boundaries(methods.Select(method => method.UnlockXp)
            .Concat(methods.SelectMany(method => method.ChangeBoundaries).Select(xp => (double?)xp)), current, target);
        MiningTrainingState? best = null;
        if (selected is not null)
        {
            if (methods.FirstOrDefault(method => method.ActivityId == selected) is { } fixedMethod)
                best = Finish(start, fixedMethod, assumeUnlocked: true);
        }
        else
        {
            foreach (var method in methods)
                Consider(Finish(start, method));
            // Preserve a complete ordinary route through the unlocks before the bounded search
            // spends probes on alternative prefixes and funded log routes.
            for (var baseline = start; baseline.Xp < target;)
            {
                token.ThrowIfCancellationRequested();
                var boundary = Progression.NextBoundary(boundaries, baseline.Xp, target) ?? target;
                MiningTrainingState? fastestBlock = null;
                var rate = 0d;
                foreach (var method in methods.Where(method => method.At(baseline.Xp).Effective.Cycle.SightingsLogs is null))
                {
                    if (Advance(baseline, method, boundary, assumeUnlocked: false) is not { } next)
                        continue;
                    var candidateRate = (next.Xp - baseline.Xp) / (next.Milliseconds - baseline.Milliseconds);
                    if (candidateRate > rate)
                    {
                        rate = candidateRate;
                        fastestBlock = next;
                    }
                }
                if (fastestBlock is null)
                    break;
                baseline = fastestBlock;
                if (baseline.Xp >= target)
                    Consider(baseline);
                else
                    foreach (var method in methods)
                        Consider(Finish(baseline, method));
            }
            var queue = new PriorityQueue<MiningTrainingState, (double Milliseconds, int Order)>();
            var order = 0;
            queue.Enqueue(start, (0, order++));
            const int probeLimit = 4096;
            var probes = 0;
            while (probes < probeLimit && queue.TryDequeue(out var state, out _))
            {
                token.ThrowIfCancellationRequested();
                if (state.Milliseconds >= (best?.Milliseconds ?? double.PositiveInfinity))
                    continue;
                var nextUnlock = Progression.NextBoundary(boundaries, state.Xp, target);
                var boundary = nextUnlock ?? target;
                foreach (var method in methods)
                {
                    if (!(method.UnlockXp <= state.Xp) || probes >= probeLimit)
                        continue;
                    var cycle = method.At(state.Xp).Effective.Cycle;
                    var hasDepletion = cycle.FiniteSupplies is { } finite
                        ? finite.Supplies.Any(supply => supply.Preservation < 1 && supply.Equipped > state.FiniteSpent.GetValueOrDefault(supply.ItemId))
                        : cycle.Consumable is { Depleted: not null } effect &&
                            effect.CoveredActions(false) > state.ConsumableActions.GetValueOrDefault(effect.ItemId);
                    if (hasDepletion && ++probes <= probeLimit)
                        TryContinue(Advance(state, method, boundary, assumeUnlocked: false, stopAtDepletion: true));
                    if ((nextUnlock is not null || cycle.SightingsLogs is not null) && ++probes <= probeLimit)
                        TryContinue(Advance(state, method, boundary, assumeUnlocked: false) ?? FundedLogPrefix(state, method, boundary));
                }
            }

            void TryContinue(MiningTrainingState? next)
            {
                if (next is null || next.Milliseconds >= (best?.Milliseconds ?? double.PositiveInfinity))
                    return;
                if (next.Xp >= target)
                {
                    Consider(next);
                    return;
                }
                foreach (var finish in methods)
                {
                    if (++probes > probeLimit)
                        break;
                    Consider(Finish(next, finish));
                }
                queue.Enqueue(next, (next.Milliseconds, order++));
            }
        }
        if (best is not { } route || route.Milliseconds * TimeSpan.TicksPerMillisecond >= long.MaxValue)
            return null;
        var supplies = route.LogHits.ToDictionary(entry => entry.Key, entry => Supply(knownLogs[entry.Key], entry.Value));
        return new(TimeSpan.FromTicks((long)Math.Ceiling(route.Milliseconds * TimeSpan.TicksPerMillisecond)),
            route.Steps, supplies) { FiniteSpent = route.FiniteSpent };

        void Consider(MiningTrainingState? candidate)
        {
            if (candidate is not null && (best is null || candidate.Milliseconds < best.Milliseconds))
                best = candidate;
        }

        MiningTrainingState? FundedLogPrefix(MiningTrainingState state, ProgressionMethod<MiningLevelStats> method, double boundary)
        {
            var profile = method.At(state.Xp);
            if (profile.Effective.Cycle.SightingsLogs is not { } logs ||
                logs.Equipped == 0 && inventory.GetItemQuantity(logs.ItemId) is not > 0)
                return null;
            var upper = Progression.ActionsToReach(state.Xp, boundary, profile.XpPerAction, long.MaxValue) - 1;
            long lower = 1;
            MiningTrainingState? prefix = null;
            while (lower <= upper)
            {
                token.ThrowIfCancellationRequested();
                var middle = lower + (upper - lower) / 2;
                var checkpoint = state.Xp + middle * profile.XpPerAction;
                if (checkpoint > state.Xp && Advance(state, method, checkpoint, assumeUnlocked: false) is { } funded)
                {
                    prefix = funded;
                    lower = middle + 1;
                }
                else
                    upper = middle - 1;
            }
            return prefix;
        }
        MiningTrainingState? Finish(MiningTrainingState state, ProgressionMethod<MiningLevelStats> method,
            bool assumeUnlocked = false)
        {
            while (state.Xp < target)
            {
                token.ThrowIfCancellationRequested();
                var next = Progression.NextBoundary(method.ChangeBoundaries.ToArray(), state.Xp, target) ?? target;
                if (Advance(state, method, next, assumeUnlocked) is not { } advanced)
                    return null;
                state = advanced;
            }
            return state;
        }

        MiningTrainingState? Advance(MiningTrainingState state, ProgressionMethod<MiningLevelStats> method,
            double boundary, bool assumeUnlocked, bool stopAtDepletion = false)
        {
            if (!assumeUnlocked && !(method.UnlockXp <= state.Xp))
                return null;
            var profile = method.At(state.Xp);
            var rock = profile.Effective.Cycle;
            var interval = profile.Effective.Interval;
            if (state.Steps.Any(step => step.ActivityId == method.ActivityId))
                rock = rock with { InitialProspecting = null };
            if (interval is not (> 0 and < double.PositiveInfinity) ||
                Train(rock, profile.XpPerAction, state.Xp, boundary) is not { } native)
                return null;

            var (breaks, totalHits, end) = native;
            var milliseconds = totalHits * interval.Value;
            var consumableActions = state.ConsumableActions;
            var finiteSpent = state.FiniteSpent;
            var prospecting = state.Prospecting;
            double? pendingInterval = null;
            if (rock.FiniteSupplies is { } finite)
            {
                var sameRock = state.Steps.LastOrDefault().ActivityId == method.ActivityId;
                var startProgress = prospecting.TryGetValue(method.ActivityId, out var carried) ? carried : rock.InitialProspecting;
                var forecast = MiningTimeline.Forecast(finite, boundary - state.Xp, startProgress,
                    sameRock ? state.PendingInterval : null,
                    (stats, remaining) => Train(stats.Cycle, stats.BreakXp, 0, remaining) is { } goal
                        ? new(goal.Hits, goal.Breaks, goal.EndXp, stats.Cycle.RawMinimumProspecting) : null,
                    stats => stats.Cycle.RawShatterChance is >= 0 and <= 1 and var shatter
                        ? (0, stats.BreakXp * (1 + shatter)) : null, false, false, token, finiteSpent,
                    logs: rock.SightingsLogs, logHitsBefore: rock.SightingsLogs is { } log ? state.LogHits.GetValueOrDefault(log.ItemId) : 0,
                    stopAtDepletion: stopAtDepletion);
                if (forecast is null) return null;
                breaks = forecast.Breaks;
                totalHits = forecast.Hits;
                milliseconds = forecast.Milliseconds;
                end = state.Xp + forecast.Credit;
                var spent = new Dictionary<string, double>(finiteSpent);
                foreach (var entry in forecast.Spent) spent[entry.Key] = spent.GetValueOrDefault(entry.Key) + entry.Value;
                finiteSpent = spent;
                prospecting = new Dictionary<string, double>(prospecting) { [method.ActivityId] = forecast.Prospecting };
                pendingInterval = forecast.PendingInterval;
            }
            else if (rock.Consumable is { } consumable)
            {
                var used = consumableActions.GetValueOrDefault(consumable.ItemId);
                var needed = consumable.ConsumedOnBreak ? breaks : totalHits;
                if (consumable.Depleted is { } ordinary)
                {
                    var remaining = Math.Max(0, consumable.CoveredActions(false) - used);
                    if (stopAtDepletion && (remaining < 1 || needed <= remaining))
                        return null;
                    if (needed > remaining)
                    {
                        var phase = remaining >= 1 ? MiningTimeline.Depletion(rock, consumable, false, false, remaining) :
                            new MiningTimeline.Phase(0, 0, rock.InitialProspecting ?? ordinary.Cycle.RawMinimumProspecting ?? 0);
                        if (phase is not { } boosted || rock.RawShatterChance is not { } shatter)
                            return null;
                        var intermediate = state.Xp + profile.XpPerAction * (1 + shatter) * boosted.Breaks;
                        if (!stopAtDepletion && intermediate < boundary)
                        {
                            var tail = ordinary.Cycle with { InitialProspecting = boosted.Prospecting };
                            if (Train(tail, ordinary.BreakXp, intermediate, boundary) is not { } unassisted)
                                return null;
                            breaks = boosted.Breaks + unassisted.Breaks;
                            totalHits = boosted.Hits + unassisted.Hits;
                            milliseconds = boosted.Hits * interval.Value + unassisted.Hits * ordinary.Interval;
                            end = unassisted.EndXp;
                        }
                        else
                        {
                            breaks = boosted.Breaks;
                            totalHits = boosted.Hits;
                            milliseconds = boosted.Hits * interval.Value;
                            end = intermediate;
                        }
                        needed = remaining;
                    }
                }
                else
                {
                    var firstWorst = GatheringCalculator.HitsPerRock(rock, true, rock.InitialProspecting);
                    var freshWorst = GatheringCalculator.HitsPerRock(rock, true);
                    var maximumBreaks = Progression.ActionsToReach(state.Xp, boundary, profile.XpPerAction, long.MaxValue);
                    var worstHits = firstWorst + (maximumBreaks - 1) * freshWorst;
                    if (worstHits is null || used + worstHits > consumable.GuaranteedHits)
                        return null;
                }
                consumableActions = new Dictionary<string, double>(consumableActions) { [consumable.ItemId] = used + needed };
            }
            if (totalHits is not (> 0 and < (double)long.MaxValue) || milliseconds is not (> 0 and < double.PositiveInfinity))
                return null;
            var logHits = state.LogHits;
            ProductionChainNode[] materials = [];
            if (rock.SightingsLogs is { } logs)
            {
                if (logs.Preservation is not (>= 0 and <= 1))
                    return null;
                var accumulated = logHits.GetValueOrDefault(logs.ItemId) + totalHits;
                if (accumulated >= (double)long.MaxValue || !assumeUnlocked && Supply(logs, accumulated).NeedsExternalSupply)
                    return null;
                var prior = Supply(logs, logHits.GetValueOrDefault(logs.ItemId));
                var full = Supply(logs, accumulated);
                var stage = new MiningLogEstimate(full.Required - prior.Required,
                    Math.Max(0, logs.Equipped - prior.EquippedUsed), prior.Bank - prior.BankUsed);
                materials = [MiningLogNode(logs.ItemId, stage) with { StartingStock = prior.Bank + logs.Equipped }];
                logHits = new Dictionary<string, double>(logHits) { [logs.ItemId] = accumulated };
            }
            end = Math.Min(cap, end);
            if (stopAtDepletion && end <= state.Xp)
                return null;
            var step = new TrainingStep<double>(method.ActivityId, breaks, state.Xp, end) { Materials = materials };
            return new(end, state.Milliseconds + milliseconds, [.. state.Steps, step], logHits, consumableActions)
            { FiniteSpent = finiteSpent, Prospecting = prospecting, PendingInterval = pendingInterval };
        }

        (double Breaks, double Hits, double EndXp)? Train(MiningCycle rock, double award, double xp, double boundary)
        {
            var hits = GatheringCalculator.HitsPerRock(rock, false);
            var first = GatheringCalculator.HitsPerRock(rock, false, rock.InitialProspecting);
            if (rock.RawShatterChance is not (>= 0 and <= 1) || hits is not (> 0 and < double.PositiveInfinity) ||
                first is not (> 0 and < double.PositiveInfinity))
                return null;
            var lots = Progression.ActionsToReach(xp, boundary, award, long.MaxValue);
            if (lots == 0)
                return null;
            var breaks = DiscreteRewardStoppingTime.FixedLots((double)lots, 1, rock.RawShatterChance.Value);
            var totalHits = first.Value + (breaks - 1) * hits.Value;
            return (breaks, totalHits, Math.Max(boundary, xp + award * (1 + rock.RawShatterChance.Value) * breaks));
        }
        MiningLogEstimate Supply(MiningSightingsLogs logs, double hits)
        {
            var required = (long)Math.Ceiling((Math.Ceiling(hits) - 1) * (1 - logs.Preservation!.Value)) + 1;
            return new(required, logs.Equipped, inventory.GetItemQuantity(logs.ItemId));
        }
    }
}
