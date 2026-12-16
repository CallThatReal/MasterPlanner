// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;

namespace MasterPlanner.Core;

public sealed record AgilityProgressionGate(bool IsOr, bool CurrentlyMet, string? TrackId = null, int MinimumLevel = 0);
public sealed record AgilityProgressionCap(int Cap, string TrackId, int MinimumLevel);
public sealed record AgilityProgressionTrack(string Id, double Experience, int Level, int Cap,
    IReadOnlyList<double> FutureThresholds, double Award, IReadOnlyList<AgilityProgressionGate> Unlock)
{
    public IReadOnlyList<AgilityProgressionCap> ProjectedCaps { get; init; } = [];
    internal int MaximumCap => ProjectedCaps.Aggregate(Cap, (cap, rule) => Math.Max(cap, rule.Cap));
}

public enum AgilityTimingModifier { Retry, Skip, TrapSuccess, Interval }
public sealed record AgilityTechniqueTiming(string TrackId, AgilityTimingModifier Modifier, double Amount);
public sealed record AgilityProgressionObstacle(
    AgilityObstacleStep Native, string? TechniqueId, double Difficulty, double BaseInterval,
    double BaseRetry, double BaseSkip, double? BaseTrapSuccess, double TrapCap, double BaseIntervalPercent,
    IReadOnlyList<AgilityTechniqueTiming> Bonuses, double FlatInterval = 0);
public sealed record AgilityArenaEntryCost(AgilityEntryCost Cost, double? Preservation);
public sealed record AgilityProgressionPath(string Id, IReadOnlyList<AgilityProgressionTrack> Tracks,
    IReadOnlyList<AgilityProgressionObstacle> Obstacles, IReadOnlyList<IReadOnlyList<AgilityProgressionGate>> Requirements)
{
    public AgilityArenaEntryCost? ArenaEntry { get; init; }
    public bool UseDestinationSkip { get; init; }
    public double? TickInterval { get; init; }
    public int? ActiveObstacleIndex { get; init; }
    public double? ActiveAttemptRemainingMilliseconds { get; init; }
}
public sealed record AgilityProgressionBatch(long Completions, TimeSpan ExpectedDuration)
{
    public string? PathId { get; init; }
    public bool GuaranteedSuccess { get; init; }
    public AgilityTicketPhase? TicketPhase { get; init; }
    public double EntryCompletionChance { get; init; }
    public double FreshCompletionMilliseconds { get; init; }
    public IReadOnlyDictionary<string, int>? StartLevels { get; init; }
    public IReadOnlyDictionary<string, int>? EndLevels { get; init; }
    public bool CanDealDamage { get; init; }
}
public sealed record AgilityProgressionForecast(TimeSpan? ExpectedDuration, IReadOnlyList<AgilityProgressionBatch> Batches,
    IReadOnlyDictionary<string, double> Experience, string? Limitation)
{
    public bool GuaranteesObstacleSuccess => ExpectedDuration.HasValue && Batches.Count > 0 &&
        Batches.All(batch => batch.GuaranteedSuccess);
    public AgilityTicketBudget? ArenaTickets { get; init; }
    public long? EstimatedArenaTicketRequirement => ArenaTickets?.Required;
}
public sealed record AgilityAdaptiveForecast(AgilityProgressionForecast Forecast, int EvaluatedTransitions, bool SearchLimited);
public enum AgilitySuccessStatus { Unknown, Guaranteed, RequiresLevels, Unreachable, CappedTraps }
public sealed record AgilitySuccessLevel(string TechniqueId, int Current, int Required);
public sealed record AgilitySuccessRequirements(AgilitySuccessStatus Status, IReadOnlyList<AgilitySuccessLevel> Levels,
    double? TrapCap = null);

public static class AgilityProgression
{
    private sealed record State(Dictionary<string, double> Xp, Dictionary<string, int> Levels,
        long Ticks = 0, State? Previous = null, AgilityProgressionBatch? Batch = null);

    public static AgilityProgressionForecast Forecast(AgilityProgressionPath path, IReadOnlyDictionary<string, int> targets,
        bool guaranteedOnly = false, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (Initial(path.Tracks, targets) is not { } state)
            return Result(null, "The native Agility experience tracks or target are unavailable.");
        if (!Eligible(path, state))
            return Result(state, "The selected Agility path has unmet prerequisites.");
        if (!MatchesNative(path, state))
            return Result(state, "The selected path's current effective obstacle statistics could not be reconciled.");
        while (!Complete(state, targets))
        {
            token.ThrowIfCancellationRequested();
            if (Advance(path, state, guaranteedOnly) is not { } next)
                return Result(state, "This path cannot reach the selected level with the available experience awards and timing.");
            state = next;
        }
        return Result(state, token: token);
    }

    public static AgilityAdaptiveForecast ForecastAdaptive(IReadOnlyList<AgilityProgressionPath> paths,
        IReadOnlyDictionary<string, int> targets, int beamWidth = 8, int transitionBudget = 8_192,
        bool guaranteedOnly = false, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        const int maximumPaths = 128;
        var evaluated = 0;
        var limited = false;
        AgilityAdaptiveForecast Finish(State? state, string? limitation = null) =>
            new(Result(state, limitation, token), evaluated, limited);

        if (paths.Count > maximumPaths || beamWidth is < 1 or > 32 || transitionBudget is < 1 or > 32_768 ||
            paths.Any(path => path.Tracks.Count > 6 || path.Obstacles.Count > 64))
            return Finish(null, "The adaptive Agility search configuration exceeds its supported bounds.");
        // A bad candidate must not prevent good paths from supplying the common XP snapshot.
        var reconciled = paths.OrderBy(path => path.Id, StringComparer.Ordinal)
            .Select(path =>
            {
                token.ThrowIfCancellationRequested();
                return (Path: path, Initial: Initial(path.Tracks, targets));
            })
            .Where(entry => entry.Initial is { } state && MatchesNative(entry.Path, state)).ToArray();
        if (reconciled.Length == 0)
            return Finish(null, "No Agility path could be reconciled with the current native statistics and target.");
        var basis = reconciled[0].Path.Tracks;
        var start = reconciled[0].Initial!;
        if (Complete(start, targets))
            return Finish(start);
        var candidates = reconciled.Where(entry => SharesTracks(entry.Path.Tracks, basis))
            .Select(entry => entry.Path).DistinctBy(path => path.Id, StringComparer.Ordinal).ToArray();
        var estimates = targets.Select(target =>
        {
            var track = basis.Single(track => track.Id == target.Key);
            return (target.Key, Threshold: target.Value > track.Level ? track.FutureThresholds[target.Value - track.Level - 1] : 0,
                Rate: candidates.Max(path => path.Tracks.Single(candidate => candidate.Id == target.Key).Award));
        }).ToArray();
        // Sum deficits for ranking so all-technique searches reward secondary gains even when they improve
        // a track other than the furthest behind. It is a heuristic, not a lower bound or pruning rule.
        var fastest = candidates.Min(path => path.Obstacles.Min(obstacle => obstacle.Native.Interval!.Value));
        double Priority(State state) => state.Ticks + fastest * TimeSpan.TicksPerMillisecond * estimates.Sum(target =>
            target.Rate > 0 ? Math.Max(0, target.Threshold - state.Xp[target.Key]) / target.Rate : 0);

        // Seed an incumbent with a cheap rollout. For long multi-technique targets this can finish
        // before the wider search has enough budget to reach its final threshold layer.
        State? best = null;
        var seedBudget = transitionBudget / 3;
        var seed = start;
        while (seedBudget - evaluated >= candidates.Length)
        {
            token.ThrowIfCancellationRequested();
            State? chosen = null;
            double bestRate = -1;
            foreach (var path in candidates)
            {
                evaluated++;
                if (Advance(path, seed, guaranteedOnly) is not { } projected)
                    continue;
                var usefulProgress = estimates.Sum(target => target.Threshold > 0
                    ? (Math.Min(target.Threshold, projected.Xp[target.Key]) - Math.Min(target.Threshold, seed.Xp[target.Key])) /
                        target.Threshold : 0);
                var rate = usefulProgress / Math.Max(1, projected.Ticks - seed.Ticks);
                if (rate > bestRate || rate == bestRate && projected.Ticks < chosen!.Ticks)
                {
                    chosen = projected;
                    bestRate = rate;
                }
            }
            if (chosen is null)
            {
                if (ReferenceEquals(seed, start))
                    return Finish(start, "No reconciled Agility route can reach the target with the available awards and prerequisites.");
                break;
            }
            seed = chosen;
            if (Complete(seed, targets))
            {
                best = seed;
                break;
            }
        }

        if (best is null)
        {
            // Keep a bounded single-path fallback from the opening state as well as the
            // greedy prefix. The prefix can spend its lookahead on a different XP track.
            var fallbackBudget = Math.Min(transitionBudget, evaluated + seedBudget);
            var preferredId = seed.Batch?.PathId;
            if (!ReferenceEquals(seed, start))
                TryFallback(seed, fallbackBudget, preferredId);
            if (best is null)
                TryFallback(start, fallbackBudget, null);

            void TryFallback(State from, int budget, string? preferred)
            {
                var unfinished = targets.Where(target => from.Levels[target.Key] < target.Value).ToArray();
                var unlocked = UnlockedTracks(reconciled[0].Path, from);
                foreach (var path in candidates.OrderBy(path => path.Id != preferred))
                {
                    if (evaluated >= budget)
                        break;
                    if (!Eligible(path, from) || !unfinished.All(target => unlocked.Contains(target.Key) &&
                        path.Tracks.Any(track => track.Id == target.Key && track.Award > 0)))
                        continue;
                    var state = from;
                    while (evaluated < budget && !Complete(state, targets))
                    {
                        token.ThrowIfCancellationRequested();
                        evaluated++;
                        if (Advance(path, state, guaranteedOnly) is not { } projected)
                            break;
                        state = projected;
                    }
                    if (Complete(state, targets))
                    {
                        best = state;
                        break;
                    }
                }
            }
        }

        State[] frontier = [start];
        var visited = new Dictionary<string, long>(StringComparer.Ordinal);
        while (frontier.Length > 0 && evaluated < transitionBudget)
        {
            token.ThrowIfCancellationRequested();
            var next = new Dictionary<string, State>(StringComparer.Ordinal);
            foreach (var state in frontier)
            {
                foreach (var path in candidates)
                {
                    if (evaluated == transitionBudget)
                        break;
                    evaluated++;
                    if (Advance(path, state, guaranteedOnly) is not { } projected || projected.Ticks >= (best?.Ticks ?? long.MaxValue))
                        continue;
                    if (Complete(projected, targets))
                    {
                        best = projected;
                        continue;
                    }
                    var key = string.Join(",", basis.Select(track => projected.Xp[track.Id].ToString("R", CultureInfo.InvariantCulture)));
                    if (visited.TryGetValue(key, out var earlier) && earlier <= projected.Ticks ||
                        next.TryGetValue(key, out var competing) && competing.Ticks <= projected.Ticks)
                        continue;
                    next[key] = projected;
                }
            }
            if (next.Count > beamWidth)
                limited = true;
            if (evaluated == transitionBudget)
                limited = true;
            frontier = next.OrderBy(entry => Priority(entry.Value)).ThenBy(entry => entry.Value.Ticks)
                .ThenBy(entry => entry.Key, StringComparer.Ordinal).Take(beamWidth).Select(entry =>
                {
                    visited[entry.Key] = entry.Value.Ticks;
                    return entry.Value;
                }).ToArray();
        }
        limited |= evaluated == transitionBudget;
        return best is not null ? Finish(best) : Finish(start, limited
            ? "No completed route was found within the adaptive Agility search bounds."
            : "No reconciled Agility route can reach the target with the available awards and prerequisites.");
    }

    public static AgilitySuccessRequirements SuccessRequirements(AgilityProgressionPath path, IReadOnlyDictionary<string, int>? opening = null)
    {
        if (Initial(path.Tracks, null) is not { } current || !MatchesNative(path, current))
            return new(AgilitySuccessStatus.Unknown, []);
        opening ??= current.Levels;
        if (ReconstructSuccess(opening).All(success => success == 1))
            return new(AgilitySuccessStatus.Guaranteed, []);

        // Raise levels only through caps and unlocks that can be satisfied with the same snapshot.
        var levels = new Dictionary<string, int>(opening, StringComparer.Ordinal);
        bool advanced;
        do
        {
            advanced = false;
            foreach (var track in path.Tracks)
            {
                var cap = CurrentCap(track, levels);
                if (levels[track.Id] < cap && Meets(track.Unlock, levels))
                {
                    levels[track.Id] = cap;
                    advanced = true;
                }
            }
        } while (advanced);
        var trapCaps = path.Obstacles.Where(obstacle => obstacle.BaseTrapSuccess is not null && obstacle.TrapCap < 1)
            .Select(obstacle => obstacle.TrapCap).ToArray();
        double? trapCap = trapCaps.Length == 0 ? null : trapCaps.Max();
        // For capped courses, preserve each obstacle's best attainable chance rather than
        // requiring every obstacle to reach 100% before producing any level rows.
        var targets = trapCap.HasValue ? ReconstructSuccess(levels) : null;
        if (trapCap is null && !MeetsSuccessTarget(levels))
            return new(AgilitySuccessStatus.Unreachable, []);

        var relevant = path.Obstacles.SelectMany(obstacle => obstacle.BaseTrapSuccess is not null
            ? obstacle.Bonuses.Where(bonus => bonus.Modifier == AgilityTimingModifier.TrapSuccess).Select(bonus => bonus.TrackId)
            : obstacle.TechniqueId is { } id ? [id] : []).ToHashSet(StringComparer.Ordinal);
        var requirements = new List<AgilitySuccessLevel>();
        foreach (var track in path.Tracks.Where(track => relevant.Contains(track.Id)))
        {
            var low = 1;
            var high = levels[track.Id];
            while (low < high)
            {
                var middle = low + (high - low) / 2;
                levels[track.Id] = middle;
                if (MeetsSuccessTarget(levels))
                    high = middle;
                else
                    low = middle + 1;
            }
            levels[track.Id] = low;
            if (low > 1)
                requirements.Add(new(track.Id, opening[track.Id], low));
        }
        return new(trapCap.HasValue ? AgilitySuccessStatus.CappedTraps : AgilitySuccessStatus.RequiresLevels,
            requirements.AsReadOnly(), trapCap);

        double?[] ReconstructSuccess(IReadOnlyDictionary<string, int> simulated)
        {
            var unlocked = path.Tracks.Where(track => Meets(track.Unlock, simulated))
                .Select(track => track.Id).ToHashSet(StringComparer.Ordinal);
            return path.Obstacles.Select(obstacle => Reconstruct(obstacle, simulated, unlocked).Success).ToArray();
        }

        bool MeetsSuccessTarget(IReadOnlyDictionary<string, int> simulated) =>
            ReconstructSuccess(simulated).Select((chance, index) => chance == (targets?[index] ?? 1)).All(met => met);
    }

    private static State? Initial(IReadOnlyList<AgilityProgressionTrack> tracks, IReadOnlyDictionary<string, int>? targets)
    {
        var xp = new Dictionary<string, double>(StringComparer.Ordinal);
        var levels = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var track in tracks)
        {
            if (track.Level < 1 || track.Cap < track.Level || track.FutureThresholds.Count != track.MaximumCap - track.Level ||
                !Nonnegative(track.Experience) || !Nonnegative(track.Award) || !xp.TryAdd(track.Id, track.Experience))
                return null;
            var previous = track.Experience;
            foreach (var threshold in track.FutureThresholds)
            {
                if (!double.IsFinite(threshold) || threshold <= previous)
                    return null;
                previous = threshold;
            }
            levels.Add(track.Id, track.Level);
        }
        if (targets is not null && (targets.Count == 0 || targets.Any(target => target.Value < 1 ||
            !tracks.Any(track => track.Id == target.Key && target.Value <= track.MaximumCap))) ||
            tracks.Any(track => track.ProjectedCaps.Any(rule => rule.MinimumLevel < 1 || !levels.ContainsKey(rule.TrackId))))
            return null;
        return new(xp, levels);
    }

    private static State? Advance(AgilityProgressionPath path, State state, bool guaranteedOnly)
    {
        var arena = path.ArenaEntry;
        if (!Eligible(path, state) || arena is not null && arena.Cost.Quantity <= 0)
            return null;
        var unlocked = UnlockedTracks(path, state);
        var awards = path.Tracks.Where(track => track.Award > 0 && unlocked.Contains(track.Id) &&
            state.Levels[track.Id] < CurrentCap(track, state.Levels)).ToArray();
        long count = long.MaxValue;
        foreach (var track in awards)
        {
            var next = track.FutureThresholds[state.Levels[track.Id] - track.Level];
            var runs = Math.Ceiling((next - state.Xp[track.Id]) / track.Award);
            if (runs is >= 1 and < (double)long.MaxValue)
                count = Math.Min(count, (long)runs);
        }
        if (count == long.MaxValue)
            return null;

        var cycle = new AgilityCycle(path.Obstacles.Select(obstacle => Reconstruct(obstacle, state.Levels, unlocked)).ToArray(),
            arena is null ? [] : [arena.Cost], arena?.Preservation)
        {
            UseDestinationSkip = path.UseDestinationSkip, TickInterval = path.TickInterval,
            ActiveObstacleIndex = state.Previous is null ? path.ActiveObstacleIndex : null,
            ActiveAttemptRemainingMilliseconds = state.Previous is null ? path.ActiveAttemptRemainingMilliseconds : null
        };
        var guaranteed = cycle.Obstacles.All(obstacle => obstacle.Success == 1);
        if (guaranteedOnly && !guaranteed)
            return null;
        var estimate = AgilityCourseCalculator.Calculate(path.Id, cycle, count, conservative: false, budgetEntries: false);
        AgilityTicketPhase? admission = null;
        if (arena is not null)
            admission = new(count, arena.Cost.Quantity, estimate.AgilityCompletionChance, 1 - (arena.Preservation ?? double.NaN),
                estimate.AgilityActiveCompletionChance);
        if (estimate.Duration is not { } duration || duration.Ticks > long.MaxValue - state.Ticks)
            return null;

        var xp = new Dictionary<string, double>(state.Xp, StringComparer.Ordinal);
        var levels = new Dictionary<string, int>(state.Levels, StringComparer.Ordinal);
        foreach (var track in awards)
        {
            xp[track.Id] += count * track.Award;
            if (!double.IsFinite(xp[track.Id]))
                return null;
        }
        bool advanced, changed = false;
        do
        {
            advanced = false;
            foreach (var track in path.Tracks)
            {
                var cap = CurrentCap(track, levels);
                while (levels[track.Id] < cap && xp[track.Id] >= track.FutureThresholds[levels[track.Id] - track.Level])
                {
                    levels[track.Id]++;
                    advanced = changed = true;
                }
            }
        } while (advanced);
        return changed ? new(xp, levels, state.Ticks + duration.Ticks, state, new(count, duration)
        {
            PathId = path.Id, GuaranteedSuccess = guaranteed, TicketPhase = admission,
            EntryCompletionChance = estimate.AgilityCompletionChance,
            FreshCompletionMilliseconds = estimate.AgilityFreshCompletionMilliseconds,
            StartLevels = state.Levels,
            EndLevels = levels,
            CanDealDamage = cycle.Obstacles.Any(obstacle => obstacle.CanDealDamage && obstacle.Success != 1)
        }) : null;
    }

    private static int CurrentCap(AgilityProgressionTrack track, IReadOnlyDictionary<string, int> levels) =>
        track.ProjectedCaps.Aggregate(track.Cap, (cap, rule) =>
            levels[rule.TrackId] >= rule.MinimumLevel ? Math.Max(cap, rule.Cap) : cap);

    private static bool SharesTracks(IReadOnlyList<AgilityProgressionTrack> candidate, IReadOnlyList<AgilityProgressionTrack> baseline) =>
        candidate.Count == baseline.Count && baseline.All(track => candidate.Any(other => other.Id == track.Id &&
            other.Experience == track.Experience && other.Level == track.Level && other.Cap == track.Cap &&
            other.FutureThresholds.SequenceEqual(track.FutureThresholds) && other.Unlock.SequenceEqual(track.Unlock) &&
            other.ProjectedCaps.SequenceEqual(track.ProjectedCaps)));

    private static bool Complete(State state, IReadOnlyDictionary<string, int> targets) =>
        targets.All(target => state.Levels[target.Key] >= target.Value);

    private static AgilityProgressionForecast Result(State? state, string? limitation = null, CancellationToken token = default)
    {
        var batches = new List<AgilityProgressionBatch>();
        for (var node = state; node?.Batch is { } batch; node = node.Previous)
            batches.Add(batch);
        batches.Reverse();
        var timed = state is not null && limitation is null;
        return new(timed ? TimeSpan.FromTicks(state!.Ticks) : null, batches.AsReadOnly(),
            state?.Xp ?? new Dictionary<string, double>(StringComparer.Ordinal), limitation)
        {
            ArenaTickets = timed && batches.Any(batch => batch.TicketPhase.HasValue)
                ? AgilityTicketBudget.Calculate(batches.Where(batch => batch.TicketPhase.HasValue).Select(batch => batch.TicketPhase!.Value), token)
                : null
        };
    }

    private static bool Eligible(AgilityProgressionPath path, State state) =>
        path.Requirements.All(group => Meets(group, state.Levels));

    private static HashSet<string> UnlockedTracks(AgilityProgressionPath path, State state) => path.Tracks
        .Where(track => Meets(track.Unlock, state.Levels)).Select(track => track.Id).ToHashSet(StringComparer.Ordinal);

    private static bool MatchesNative(AgilityProgressionPath path, State state)
    {
        var unlocked = UnlockedTracks(path, state);
        return path.Obstacles.Count > 0 && !path.Obstacles.Any(obstacle => obstacle.Native.ShortcutCreated ||
            !Nonnegative(obstacle.Difficulty) || !Nonnegative(obstacle.BaseInterval) ||
            obstacle.BaseTrapSuccess is not null && obstacle.TrapCap is not (>= 0 and <= 1) ||
            obstacle.TechniqueId is { } id && !state.Levels.ContainsKey(id) ||
            obstacle.Bonuses.Any(bonus => !state.Levels.ContainsKey(bonus.TrackId)) ||
            !MatchesNative(obstacle.Native, Reconstruct(obstacle, state.Levels, unlocked)));
    }

    private static AgilityObstacleStep Reconstruct(AgilityProgressionObstacle obstacle,
        IReadOnlyDictionary<string, int> levels, IReadOnlySet<string> unlocked)
    {
        var retry = obstacle.BaseRetry;
        var skip = obstacle.BaseSkip;
        var trap = obstacle.BaseTrapSuccess;
        var percent = obstacle.BaseIntervalPercent;
        foreach (var bonus in obstacle.Bonuses)
        {
            if (!unlocked.Contains(bonus.TrackId) || levels[bonus.TrackId] < obstacle.Difficulty)
                continue;
            switch (bonus.Modifier)
            {
                case AgilityTimingModifier.Retry: retry += bonus.Amount; break;
                case AgilityTimingModifier.Skip: skip += bonus.Amount; break;
                case AgilityTimingModifier.TrapSuccess: trap += bonus.Amount; break;
                case AgilityTimingModifier.Interval: percent += bonus.Amount; break;
            }
        }
        var success = trap is { } trapSuccess ? Math.Clamp(trapSuccess, 0, obstacle.TrapCap)
            : obstacle.TechniqueId is { } technique
                ? Math.Pow(.95, Math.Max(0, obstacle.Difficulty - levels[technique] + 1) / 2)
                : .6;
        return obstacle.Native with
        {
            Interval = Math.Floor((obstacle.BaseInterval + obstacle.FlatInterval) * (1 + percent)), Success = success,
            Retry = Math.Clamp(retry, 0, 1), Skip = Math.Clamp(skip, 0, 1)
        };
    }

    private static bool Meets(IReadOnlyList<AgilityProgressionGate> group, IReadOnlyDictionary<string, int> levels)
    {
        for (var i = 0; i < group.Count;)
        {
            var met = IsMet(group[i++]);
            while (i < group.Count && group[i].IsOr)
                met |= IsMet(group[i++]);
            if (!met)
                return false;
        }
        return true;

        bool IsMet(AgilityProgressionGate gate) => gate.TrackId is { } id
            ? levels.TryGetValue(id, out var level) && level >= gate.MinimumLevel : gate.CurrentlyMet;
    }

    private static bool Nonnegative(double value) => double.IsFinite(value) && value >= 0;

    private static bool MatchesNative(AgilityObstacleStep native, AgilityObstacleStep reconstructed) =>
        native.Interval is >= 0 && Near(native.Interval, reconstructed.Interval) &&
        (native.Success == 1) == (reconstructed.Success == 1) && Near(native.Success, reconstructed.Success) &&
        Near(native.Retry, reconstructed.Retry) && Near(native.Skip, reconstructed.Skip);

    private static bool Near(double? native, double? reconstructed) =>
        native is { } left && reconstructed is { } right && double.IsFinite(left) && Math.Abs(left - right) <= 1e-8;
}
