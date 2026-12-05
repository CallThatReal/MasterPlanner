// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace MasterPlanner.Core;

public static class WoodcuttingRoutes
{
    public const string StickItemId = "MelvorBase:Stick";
    public sealed record Route(string ActivityId, TimeSpan Duration, long? Cuts = null)
    {
        public IReadOnlyList<LevelStep>? LevelSteps { get; init; }
    }
    public sealed record LevelStep(string ActivityId, double Cuts, double StartXp, double EndXp);
    private sealed record PathStep(LevelStep Step, PathStep? Prior);
    public sealed record LevelMethod(GatheringActivitySnapshot Activity, double? XpPerCut, double? UnlockXp);
    public readonly record struct UnlockCondition(bool IsOr, bool CurrentlyMet, double? WoodcuttingUnlockXp = null);
    private readonly record struct Method(string Id, double Xp, double Seconds, double? UnlockXp);
    private readonly record struct Progress(double Xp, double Seconds, string? FirstActivity, PathStep? Path = null);
    private const int TransitionLimit = 4096;

    public static Route? Gold(IReadOnlyList<GatheringActivitySnapshot> activities, long target, string? selected,
        CancellationToken cancellationToken = default) => Rank(activities, target, selected, sticks: false, cancellationToken);

    public static Route? Sticks(IReadOnlyList<GatheringActivitySnapshot> activities, long target, string? selected,
        CancellationToken cancellationToken = default) => Rank(activities, target, selected, sticks: true, cancellationToken);

    private static Route? Rank(IReadOnlyList<GatheringActivitySnapshot> activities, long target, string? selected,
        bool sticks, CancellationToken cancellationToken)
    {
        if (target <= 0)
            return null;
        Route? best = null;
        foreach (var activity in activities)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (activity.IsQuestOnly || activity.IsIncidental || activity.Cycle is not WoodcuttingCycle ||
                activity.IsHidden && activity.IsAvailable ||
                (selected is null ? !IsLive(activity) : activity.ActivityId != selected))
                continue;
            var candidate = sticks ? StickRoute(activity, target, cancellationToken) : GoldRoute(activity, target);
            if (candidate is not null && (best is null || candidate.Duration < best.Duration))
                best = candidate;
        }
        return best;
    }

    private static Route? GoldRoute(GatheringActivitySnapshot activity, long target)
    {
        var estimate = GatheringCalculator.Calculate(activity, target, conservative: false, countGoldValue: true);
        return estimate.Duration is { } time ? new(activity.ActivityId, time, estimate.Cycles) : null;
    }

    private static Route? StickRoute(GatheringActivitySnapshot activity, long target, CancellationToken cancellationToken)
    {
        if (activity.ExpectedYieldLimitation is not null ||
            activity.RawHitInterval is not (> 0 and < double.PositiveInfinity) ||
            activity.Cycle is not WoodcuttingCycle { Rewards: { } rewards, Health: { } health } wood ||
            rewards.Entries.Where(row => row.ItemId == StickItemId && row.Cadence == GatheringRewardCadence.OnHit &&
                row.Chance != 0).ToArray() is not [var stick] ||
            stick.Chance is not (> 0 and <= 1) || stick.Quantity <= 0 ||
            GatheringCalculator.WoodcuttingRewardHitModel(wood) is not { } hit)
            return null;
        var doubling = stick.EligibleForDoubling ? activity.RawDoubling : 0;
        var stacks = Math.Max(0, rewards.OvergrowthStacks);
        var bonus = stacks == 0 ? 0 : stick.OvergrowthQuantity;
        if (doubling is not (>= 0 and <= 1) || bonus is not >= 0 || bonus >= stick.Quantity)
            return null;
        var ordinaryQuantity = stick.Quantity - bonus.Value;
        var doubleChance = doubling.Value;
        var dropChance = stick.Chance;
        var expectedHits = OrdinaryHits(target);
        if (bonus > 0)
        {
            const int StateLimit = 2_000_000;
            if ((target + 1d) * health * stacks <= StateLimit)
                expectedHits = FiniteBoostedHits((int)target);
            else
            {
                // For very large forecasts, amortize the boosted reward over its available cuts.
                var boostedHits = stacks * hit.Hits;
                var boostedRate = dropChance * stick.Quantity * (1 + doubleChance);
                var remainder = target - boostedHits * boostedRate;
                expectedHits = remainder <= 0 ? Math.Max(1, target / boostedRate)
                    : boostedHits + OrdinaryHits(remainder >= target ? target : (long)Math.Ceiling(remainder));
            }
        }
        var seconds = expectedHits * activity.RawHitInterval.Value / 1000;
        return seconds is > 0 && seconds < TimeSpan.MaxValue.TotalSeconds
            ? new(activity.ActivityId, TimeSpan.FromSeconds(seconds)) : null;

        double OrdinaryHits(long remaining)
        {
            // Expected successful drops to reach n units of ordinaryQuantity, with each drop worth one or two units.
            var units = (remaining - 1) / ordinaryQuantity + 1;
            var meanUnits = 1 + doubleChance;
            var alternating = Math.Pow(doubleChance, units) * (units % 2 == 0 ? 1 : -1);
            return (units / meanUnits + doubleChance * (1 - alternating) / (meanUnits * meanUnits)) / dropChance;
        }

        double FiniteBoostedHits(int required)
        {
            var width = required + 1;
            var fullHealth = (health - 1) * width;
            var depleted = new double[health * width];
            var current = new double[depleted.Length];
            for (var remainder = 1; remainder <= required; remainder++)
            {
                if ((remainder & 4095) == 0)
                    cancellationToken.ThrowIfCancellationRequested();
                depleted[fullHealth + remainder] = OrdinaryHits(remainder);
            }
            var miss = 1 - dropChance;
            var single = dropChance * (1 - doubleChance);
            var doubled = dropChance * doubleChance;
            var doubleQuantity = 2L * stick.Quantity;
            for (var stack = 0; stack < stacks; stack++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                for (var hp = 1; hp <= health; hp++)
                {
                    for (var remaining = 1; remaining <= required; remaining++)
                    {
                        if ((remaining & 4095) == 0)
                            cancellationToken.ThrowIfCancellationRequested();
                        var ordinaryHit = AfterHit(hp - 1, remaining);
                        var boostedHit = hit.Chance == 0 ? ordinaryHit : AfterHit(hp - hit.Damage, remaining);
                        current[(hp - 1) * width + remaining] =
                            1 + (1 - hit.Chance) * ordinaryHit + hit.Chance * boostedHit;
                    }
                }
                (depleted, current) = (current, depleted);
            }
            return depleted[fullHealth + required];

            double AfterHit(int hp, int remaining)
            {
                // The current hit still has the stack's reward. A cut spends it even on a missed drop.
                var next = hp <= 0 ? depleted : current;
                var offset = hp <= 0 ? fullHealth : (hp - 1) * width;
                return miss * next[offset + remaining] +
                    (remaining > stick.Quantity ? single * next[offset + remaining - stick.Quantity] : 0) +
                    (remaining > doubleQuantity ? doubled * next[offset + remaining - (int)doubleQuantity] : 0);
            }
        }
    }

    public static Route? Level(IReadOnlyList<LevelMethod> activities, double currentXp, double targetXp,
        string? selected, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!double.IsFinite(currentXp) || !double.IsFinite(targetXp) || currentXp < 0 || targetXp <= currentXp)
            return null;
        var methods = activities.Select(ReadMethod).OfType<Method>().ToArray();
        if (selected is not null)
        {
            foreach (var method in methods)
                if (method.Id == selected)
                    return Finish(new(currentXp, 0, selected), method);
            return null;
        }

        // Compare every fixed method before searching, so the bounded search always has a completed fallback.
        Route? best = null;
        PathStep? bestPath = null;
        var start = new Progress(currentXp, 0, null);
        var available = methods.Where(method => method.UnlockXp <= currentXp).ToArray();
        foreach (var method in available)
            Consider(start, method);
        if (best is null)
            return null;

        var unlocks = methods.Select(method => method.UnlockXp).OfType<double>()
            .Where(xp => xp > currentXp && xp < targetXp).Distinct().Order().ToArray();
        var pending = new PriorityQueue<Progress, (double Seconds, int Order)>();
        var fastest = new Dictionary<double, double> { [currentXp] = 0 };
        var order = 0;
        pending.Enqueue(start, (0, order++));
        for (var count = 0; count < TransitionLimit && pending.TryDequeue(out var state, out _); count++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (state.Seconds != fastest[state.Xp] || state.Seconds >= best.Duration.TotalSeconds)
                continue;
            var nextUnlock = unlocks.FirstOrDefault(xp => xp > state.Xp);
            foreach (var method in methods)
            {
                if (!(method.UnlockXp <= state.Xp))
                    continue;
                Consider(state, method);
                if (nextUnlock == 0)
                    continue;
                var cuts = CutsToReach(state.Xp, nextUnlock, method.Xp);
                var xp = state.Xp + cuts * method.Xp;
                var seconds = state.Seconds + cuts * method.Seconds;
                if (xp < nextUnlock || xp >= targetXp || seconds >= best.Duration.TotalSeconds ||
                    fastest.TryGetValue(xp, out var earlier) && earlier <= seconds)
                    continue;
                fastest[xp] = seconds;
                pending.Enqueue(new(xp, seconds, state.FirstActivity ?? method.Id,
                    new(new(method.Id, cuts, state.Xp, xp), state.Path)), (seconds, order++));
            }
        }
        var steps = new List<LevelStep>();
        for (var path = bestPath; path is not null; path = path.Prior)
            steps.Add(path.Step);
        steps.Reverse();
        return best with { LevelSteps = steps.AsReadOnly() };

        void Consider(Progress state, Method method)
        {
            if (Finish(state, method) is { } route && (best is null || route.Duration < best.Duration))
            {
                best = route;
                var cuts = CutsToReach(state.Xp, targetXp, method.Xp);
                bestPath = new(new(method.Id, cuts, state.Xp, state.Xp + cuts * method.Xp), state.Path);
            }
        }

        Route? Finish(Progress state, Method method)
        {
            var cuts = CutsToReach(state.Xp, targetXp, method.Xp);
            var seconds = state.Seconds + cuts * method.Seconds;
            return seconds is > 0 && seconds < TimeSpan.MaxValue.TotalSeconds
                ? new(state.FirstActivity ?? method.Id, TimeSpan.FromSeconds(seconds)) : null;
        }
    }

    private static double CutsToReach(double current, double target, double award)
    {
        var cuts = Math.Max(1, Math.Ceiling((target - current) / award));
        return current + cuts * award < target ? cuts + 1 : cuts;
    }

    // Native requirement groups are conjunctions of alternatives. Only the matching skill's XP can satisfy a future gate.
    public static double? UnlockXp(IReadOnlyList<UnlockCondition> group)
    {
        var required = 0d;
        for (var index = 0; index < group.Count;)
        {
            var alternative = Threshold(group[index++]);
            while (index < group.Count && group[index].IsOr)
                alternative = Math.Min(alternative, Threshold(group[index++]));
            required = Math.Max(required, alternative);
        }
        return double.IsFinite(required) ? required : null;

        static double Threshold(UnlockCondition condition) => condition.CurrentlyMet ? 0 :
            condition.WoodcuttingUnlockXp is >= 0 and < double.PositiveInfinity
                ? condition.WoodcuttingUnlockXp.Value : double.PositiveInfinity;
    }

    private static Method? ReadMethod(LevelMethod entry)
    {
        var activity = entry.Activity;
        if (activity.IsQuestOnly || activity.IsIncidental || !activity.HasLiveWrapper || activity.UsesBaseStats ||
            activity.IsHidden && activity.IsAvailable ||
            entry.XpPerCut is not (> 0 and < double.PositiveInfinity) ||
            activity.RawHitInterval is not (> 0 and < double.PositiveInfinity) ||
            activity.Cycle is not WoodcuttingCycle tree ||
            GatheringCalculator.HitsPerTree(tree, conservative: false) is not { } hits)
            return null;
        return new(activity.ActivityId, entry.XpPerCut.Value, activity.RawHitInterval.Value * hits / 1000, entry.UnlockXp);
    }

    private static bool IsLive(GatheringActivitySnapshot activity) =>
        activity is { IsAvailable: true, IsHidden: false, HasLiveWrapper: true, UsesBaseStats: false };
}
