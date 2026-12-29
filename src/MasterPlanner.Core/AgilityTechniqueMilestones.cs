// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace MasterPlanner.Core;

public static partial class AgilityProgression
{
    internal static AgilityProgressionForecast CompareTechniqueMilestones(
        IReadOnlyList<AgilityProgressionPath> paths, IReadOnlyDictionary<string, int> targets,
        AgilityProgressionForecast incumbent, bool guaranteedOnly, CancellationToken token)
    {
        if (paths.Count == 0 || Initial(paths[0].Tracks, targets) is not { } start)
            return incumbent;

        var best = incumbent;
        var bestSafe = incumbent.ExpectedDuration.HasValue && incumbent.Supplies?.Lethal != true;
        var overall = paths[0].Tracks[0].Id;
        // Fixed-path continuation is useful for one overall target. Technique-only objectives
        // already rank directly by useful technique XP in the adaptive forecast.
        if (targets.Count != 1 || !targets.TryGetValue(overall, out var targetLevel))
            return incumbent;

        var destinations = paths.Where(path => path.ArenaEntry is null && path.Tracks[0].Award > 0 &&
                path.Requirements.SelectMany(group => group).All(gate =>
                    gate.TrackId != overall || gate.MinimumLevel < targetLevel))
            .SelectMany(path => TechniqueGoals(path, start).Select(goals => (Path: path, Goals: goals)))
            .OrderByDescending(entry => IdealOverallRate(entry.Path) /
                (1 + .12 * entry.Goals.Sum(goal => goal.Value - start.Levels[goal.Key])))
            .GroupBy(entry => string.Join(",", entry.Goals.OrderBy(goal => goal.Key, StringComparer.Ordinal).Select(goal => goal.Key + goal.Value)))
            .SelectMany(group => group.Take(2)).Take(8).ToArray();
        var bridgePath = paths.FirstOrDefault(path => path.Id == incumbent.Batches.FirstOrDefault()?.PathId &&
            path.ArenaEntry is null);
        var remainingProbes = 0;
        var cycles = new Dictionary<(string Path, string Levels), AgilityCycle>();
        var transitions = new Dictionary<State, Dictionary<string, State?>>(ReferenceEqualityComparer.Instance);
        foreach (var (path, goals) in destinations)
        {
            token.ThrowIfCancellationRequested();
            remainingProbes = 160;
            var state = start;
            while (remainingProbes > 0 && !Complete(state, targets))
            {
                token.ThrowIfCancellationRequested();
                if (bestSafe && state.Ticks >= best.ExpectedDuration!.Value.Ticks) break;
                if (!Complete(state, goals))
                {
                    var trainer = BestNext(state, goals, paths.Where(candidate => candidate.ArenaEntry is null));
                    if (trainer is null) break;
                    state = trainer.Batch is { } batch && Complete(trainer, goals) && Eligible(path, trainer) &&
                        batch.PathId != path.Id
                        ? trainer with { Batch = batch with { TechniqueMilestone = goals } }
                        : trainer;
                }
                else if (!Eligible(path, state))
                {
                    var bridge = bridgePath is not null && Next(bridgePath, state) is { Supplies.Lethal: not true } safe
                        ? safe : BestNext(state, targets, paths.Where(candidate => candidate.ArenaEntry is null));
                    if (bridge is null) break;
                    state = bridge;
                }
                else
                {
                    if (Next(path, state) is not { } next || next.Supplies?.Lethal == true) break;
                    state = next;
                }
            }
            if (Complete(state, targets) && (!bestSafe || state.Ticks < best.ExpectedDuration!.Value.Ticks))
            {
                best = Result(state, token: token);
                bestSafe = true;
            }
        }
        return best;

        State? Next(AgilityProgressionPath path, State state)
        {
            if (transitions.TryGetValue(state, out var options) && options.TryGetValue(path.Id, out var cached)) return cached;
            if (remainingProbes-- <= 0) return null;
            var projected = Advance(path, state, guaranteedOnly, cycles: cycles);
            if (options is null) transitions.Add(state, options = new(StringComparer.Ordinal));
            options.Add(path.Id, projected);
            return projected;
        }

        State? BestNext(State state, IReadOnlyDictionary<string, int> goals, IEnumerable<AgilityProgressionPath> options) =>
            BestTechniqueTransition(paths[0].Tracks, state, goals, options, Next);
    }

    private static State? BestTechniqueTransition(IReadOnlyList<AgilityProgressionTrack> tracks, State state,
        IReadOnlyDictionary<string, int> goals, IEnumerable<AgilityProgressionPath> options,
        Func<AgilityProgressionPath, State, State?> transition)
    {
        var thresholds = tracks.Where(track => goals.TryGetValue(track.Id, out var level) && level > state.Levels[track.Id])
            .Select(track => (track.Id, Xp: track.FutureThresholds[goals[track.Id] - track.Level - 1])).ToArray();
        State? bestNext = null;
        double bestRate = 0;
        foreach (var option in options)
        {
            if (!thresholds.Any(goal => option.Tracks.Any(track => track.Id == goal.Id && track.Award > 0)) ||
                transition(option, state) is not { } next || next.Supplies?.Lethal == true)
                continue;
            var gain = thresholds.Sum(goal => (Math.Min(goal.Xp, next.Xp[goal.Id]) -
                Math.Min(goal.Xp, state.Xp[goal.Id])) / Math.Max(1, goal.Xp - state.Xp[goal.Id]));
            var rate = gain / Math.Max(1, next.Ticks - state.Ticks);
            if (rate <= bestRate) continue;
            bestRate = rate;
            bestNext = next;
        }
        return bestNext;
    }

    internal static GatheringCalculator.Estimate? ForecastTechniqueTraining(string id, AgilityCycle course,
        AgilityProgressionPath destination, IReadOnlyList<AgilityProgressionPath> trainers,
        long quantity, CancellationToken token)
    {
        if (destination.Supplies is null || Initial(destination.Tracks, null) is not { } start)
            return null;
        return TechniqueGoals(destination, start)
            .Select(goals => ForecastTechniqueTraining(id, course, destination, trainers, quantity, start, goals, token))
            .OfType<GatheringCalculator.Estimate>().MinBy(estimate => estimate.Duration);
    }

    private static GatheringCalculator.Estimate? ForecastTechniqueTraining(string id, AgilityCycle course,
        AgilityProgressionPath destination, IReadOnlyList<AgilityProgressionPath> trainers, long quantity, State state,
        IReadOnlyDictionary<string, int> goals, CancellationToken token)
    {
        var options = trainers.Where(path => path.Id != destination.Id && path.ArenaEntry is null &&
            SharesTracks(path.Tracks, destination.Tracks)).Prepend(destination).ToArray();
        var lots = course.CompletionReward?.EffectiveQuantity ?? 1;
        if (lots <= 0) return null;
        decimal remaining = quantity;
        var budget = 240;
        var seeded = false;
        var training = new List<AgilityProgressionBatch>();
        var cycles = new Dictionary<(string Path, string Levels), AgilityCycle>();
        var tickets = new List<AgilityTicketPhase>();
        var projectedCycles = 0L;
        while (!Complete(state, goals) && remaining > 0 && budget > 0)
        {
            token.ThrowIfCancellationRequested();
            var next = BestTechniqueTransition(destination.Tracks, state, goals, options, (path, opening) =>
                budget-- > 0 ? Advance(path, opening, false, path == destination && course.ObstacleReward is null
                    ? (long)Math.Ceiling(remaining / lots) : long.MaxValue, cycles) : null);
            if (next?.Batch is not { } batch) return null;
            if (batch.PathId == destination.Id)
            {
                if (course.ObstacleReward is not null)
                {
                    var cycle = AtState(course, destination, state);
                    // A phase change can alter collection probabilities. Keep the incumbent in that case.
                    if (OpeningMask(cycle.Finite!, state.Supplies?.Balance) != OpeningMask(cycle.Finite!, next.Supplies?.Balance) ||
                        AgilityCourseCalculator.Calculate(id, cycle with
                        {
                            Finite = null, Obstacles = cycle.Finite!.Phases[OpeningMask(cycle.Finite, state.Supplies?.Balance)].Obstacles
                        }, 1, false, false).AgilityMarksPerCompletion is not { } marks)
                        return null;
                    remaining -= (batch.Completions - (seeded ? 0 : 1)) * marks;
                    seeded = true;
                    // The reward stopping-time estimate must own the final collection.
                    if (remaining <= 0) return null;
                }
                else
                {
                    remaining -= (decimal)batch.Completions * lots;
                    projectedCycles += batch.Completions;
                }
                AddTickets(batch);
            }
            else
            {
                seeded = false;
            }
            training.Add(batch);
            state = next;
        }

        if (remaining > 0 && !Complete(state, goals)) return null;
        var finish = AtState(course, destination, state) with { MarksSeeded = seeded };
        var estimate = remaining <= 0
            ? new GatheringCalculator.Estimate(0, 0, TimeSpan.Zero, []) { AgilitySupplies = state.Supplies }
            : AgilityFiniteForecast.Calculate(id, finish, remaining, finish.Finite!, false, state.Supplies?.Balance);
        if (estimate.Duration is not { } duration || estimate.AgilitySupplies is not { Lethal: false } ||
            duration.Ticks > long.MaxValue - state.Ticks)
            return null;
        if (remaining > 0) tickets.AddRange(estimate.AgilitySupplies.TicketPhases);
        return estimate with
        {
            Cycles = estimate.Cycles + projectedCycles,
            Duration = TimeSpan.FromTicks(state.Ticks + duration.Ticks),
            AgilityPaidEntries = tickets.Count > 0 ? tickets.Sum(phase =>
                (phase.Completions - (phase.ActiveCompletionChance ?? 0)) * phase.PaymentChance / phase.CompletionChance) : null,
            AgilityEntryBudget = tickets.Count > 0 ? AgilityTicketBudget.Calculate(tickets, token) : null,
            AgilityTraining = training.AsReadOnly()
        };

        void AddTickets(AgilityProgressionBatch batch)
        {
            // The activity material builder applies the native cost to the entry count.
            if (batch.FiniteTicketPhases is { } phases) tickets.AddRange(phases.Select(phase => phase with { Cost = 1 }));
            else if (batch.TicketPhase is { } phase) tickets.Add(phase with { Cost = 1 });
        }
    }

    private static IEnumerable<IReadOnlyDictionary<string, int>> TechniqueGoals(AgilityProgressionPath path, State start)
    {
        var assisted = Goals(path);
        if (assisted.Count > 0) yield return assisted;
        if (path.Supplies is not { } profile || profile.FoodModifiers?.Difficulty is not < 0 &&
            !profile.Charges.Any(charge => charge.Difficulty < 0 || charge.Trap > 0))
            yield break;
        var permanent = Goals(ConfigureSupplies(path, profile with { Charges = [], FoodModifiers = null }));
        if (permanent.Count > 0 && (permanent.Count != assisted.Count ||
            permanent.Any(goal => !assisted.TryGetValue(goal.Key, out var level) || level != goal.Value)))
            yield return permanent;

        Dictionary<string, int> Goals(AgilityProgressionPath candidate)
        {
            var success = SuccessRequirements(candidate, start.Levels);
            return success.Status == AgilitySuccessStatus.RequiresLevels
                ? success.Levels.Where(level => level.Required > level.Current)
                    .ToDictionary(level => level.TechniqueId, level => level.Required, StringComparer.Ordinal)
                : new(StringComparer.Ordinal);
        }
    }

    private static AgilityCycle AtState(AgilityCycle cycle, AgilityProgressionPath path, State state)
    {
        var unlocked = UnlockedTracks(path, state);
        var preservation = path.ArenaEntry?.Preservation ?? cycle.EntryPreservation;
        var finite = BuildFinite(path.Obstacles, state.Levels, unlocked, path.Supplies!, preservation);
        return cycle with
        {
            Obstacles = finite.Phases[^1].Obstacles, Finite = finite, EntryPreservation = preservation,
            ActiveObstacleIndex = state.Previous is null ? cycle.ActiveObstacleIndex : null,
            ActiveAttemptRemainingMilliseconds = state.Previous is null ? cycle.ActiveAttemptRemainingMilliseconds : null
        };
    }

    private static int OpeningMask(AgilityFiniteCourse course, AgilitySupplyBalance? balance)
    {
        if (balance is null) return course.Phases.Count - 1;
        var mask = course.HasFoodModifiers && balance.FoodStock > 1e-8 ? 1 << course.Charges.Count : 0;
        for (var index = 0; index < balance.Doses.Count; index++)
            if (balance.Doses[index] > 1e-8) mask |= 1 << index;
        return mask;
    }

    private static double IdealOverallRate(AgilityProgressionPath path) =>
        path.Tracks[0].Award / Math.Max(1, path.Obstacles.Sum(obstacle => obstacle.Native.Interval ?? double.PositiveInfinity));
}
