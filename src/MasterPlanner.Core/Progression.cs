// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;

namespace MasterPlanner.Core;

public readonly record struct ProgressionGate(bool IsOr, bool CurrentlyMet, double? MatchingSkillXp);

public readonly record struct TrainingStep<TCount>(string ActivityId, TCount Actions, double StartXp, double EndXp)
{
    public IReadOnlyList<ProductionChainNode> Materials { get; init; } = [];
    public bool Equals(TrainingStep<TCount> other) => ActivityId == other.ActivityId &&
        EqualityComparer<TCount>.Default.Equals(Actions, other.Actions) && StartXp.Equals(other.StartXp) && EndXp.Equals(other.EndXp);
    public override int GetHashCode() => HashCode.Combine(ActivityId, Actions, StartXp, EndXp);
}

public readonly record struct ProgressionCheckpoint<TLedger>(double Xp, TLedger Ledger);

public static class Progression
{
    public static bool IsValid(double current, double target, double cap = double.PositiveInfinity) =>
        double.IsFinite(current) && double.IsFinite(target) && current >= 0 && target > current && cap >= target;

    public static double[] Boundaries(IEnumerable<double?> thresholds, double current, double goal) =>
        thresholds.OfType<double>().Where(xp => xp > current && xp < goal).Distinct().Order().ToArray();

    // Use sorted, unique boundaries. A whole-action crossing can skip several of them.
    public static double? NextBoundary(double[] boundaries, double current, double goal)
    {
        var index = Array.BinarySearch(boundaries, current);
        index = index < 0 ? ~index : index + 1;
        return index < boundaries.Length && boundaries[index] < goal ? boundaries[index] : null;
    }

    public static long ActionsToReach(double current, double target, double award, long exclusiveLimit)
    {
        var rounded = Math.Ceiling((target - current) / award);
        if (!(rounded > 0 && rounded < exclusiveLimit))
            return 0;
        var count = (long)rounded;
        return current + count * award < target ? count + 1 : count;
    }

    internal static double CompleteCrossing(double current, double target, double award, double rounded) =>
        current + rounded * award < target ? rounded + 1 : rounded;

    public static double CarryXp(double current, double award, double actions, double cap = double.PositiveInfinity) =>
        Math.Min(cap, current + actions * award);

    // Native groups are conjunctions of alternative clauses. Only matching-skill XP can satisfy a future gate.
    public static double? UnlockXp(IReadOnlyList<ProgressionGate> group) => UnlockXp(group, static gate => gate);

    internal static double? UnlockXp<T>(IReadOnlyList<T> group, Func<T, ProgressionGate> read)
    {
        var required = 0d;
        for (var index = 0; index < group.Count;)
        {
            var alternative = Threshold(read(group[index++]));
            while (index < group.Count && read(group[index]).IsOr)
                alternative = Math.Min(alternative, Threshold(read(group[index++])));
            required = Math.Max(required, alternative);
        }
        return double.IsFinite(required) ? required : null;

        static double Threshold(ProgressionGate gate) => gate.CurrentlyMet ? 0 :
            gate.MatchingSkillXp is >= 0 and < double.PositiveInfinity
                ? gate.MatchingSkillXp.Value : double.PositiveInfinity;
    }
}

public readonly record struct ProgressionProfile<TStats>(double XpPerAction, TStats Effective);
public readonly record struct ProgressionChange<TStats>(double Xp, ProgressionProfile<TStats> Profile);
public readonly record struct TrainingBlock<TStats>(TrainingStep<long> Step, TStats Effective);

/// <summary>Verified, piecewise-constant action statistics. The skill chooses which blocks to search and how to fund them.</summary>
public sealed class ProgressionMethod<TStats>
{
    private readonly ProgressionChange<TStats>[] _changes;
    private readonly double[] _boundaries;
    private readonly ProgressionProfile<TStats> _initial;
    public string ActivityId { get; }
    public double? UnlockXp { get; }

    public ProgressionMethod(string activityId, double? unlockXp, ProgressionProfile<TStats> initial,
        IEnumerable<ProgressionChange<TStats>>? changes = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(activityId);
        if (unlockXp is { } unlock && (unlock < 0 || !double.IsFinite(unlock)))
            throw new ArgumentOutOfRangeException(nameof(unlockXp));
        _changes = changes?.OrderBy(change => change.Xp).ToArray() ?? [];
        _boundaries = _changes.Select(change => change.Xp).ToArray();
        if (_boundaries.Any(xp => xp <= 0 || !double.IsFinite(xp)) || _boundaries.Distinct().Count() != _boundaries.Length ||
            !Valid(initial) || _changes.Any(change => !Valid(change.Profile)))
            throw new ArgumentException("Expected unique finite change points and positive finite XP awards.", nameof(changes));
        ActivityId = activityId;
        UnlockXp = unlockXp;
        _initial = initial;

        static bool Valid(ProgressionProfile<TStats> profile) =>
            profile.XpPerAction is > 0 and < double.PositiveInfinity;
    }

    public ProgressionProfile<TStats> At(double xp)
    {
        var index = Array.BinarySearch(_boundaries, xp);
        index = index < 0 ? ~index - 1 : index;
        return index < 0 ? _initial : _changes[index].Profile;
    }

    public IEnumerable<double> ChangeBoundaries => _changes.Select(change => change.Xp);

    /// <summary>Keep this action's stats through its finishing award. Use the new stats on the next action.</summary>
    public TrainingBlock<TStats>? NextBlock(double current, double target, double cap, long exclusiveLimit,
        double? earlierBoundary = null, long? availableActions = null, bool assumeUnlocked = false)
    {
        if (!Progression.IsValid(current, target, cap) || !assumeUnlocked && !(UnlockXp <= current))
            return null;
        var profile = At(current);
        var boundary = Progression.NextBoundary(_boundaries, current, target) ?? target;
        if (earlierBoundary is { } other && other > current && other < boundary)
            boundary = other;
        var count = Progression.ActionsToReach(current, boundary, profile.XpPerAction, exclusiveLimit);
        if (availableActions is <= 0)
            return null;
        if (availableActions is > 0 && availableActions < exclusiveLimit)
            count = count == 0 ? availableActions.Value : Math.Min(count, availableActions.Value);
        if (count == 0)
            return null;
        var end = Progression.CarryXp(current, profile.XpPerAction, count, cap);
        return end > current && double.IsFinite(end)
            ? new(new(ActivityId, count, current, end), profile.Effective) : null;
    }
}
