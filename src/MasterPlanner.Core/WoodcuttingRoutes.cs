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
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyList<ProductionChainNode>? Supplies { get; init; }
        internal IReadOnlyDictionary<string, long>? FiniteSpent { get; init; }
    }
    public sealed record LevelStep(string ActivityId, double Cuts, double StartXp, double EndXp);
    private sealed record PathStep(TrainingStep<double> Step, PathStep? Prior);
    public sealed record LevelMethod(GatheringActivitySnapshot Activity, double? XpPerCut, double? UnlockXp);
    public readonly record struct UnlockCondition(bool IsOr, bool CurrentlyMet, double? WoodcuttingUnlockXp = null);
    private readonly record struct Method(string Id, double Xp, double Seconds, double? UnlockXp, GatheringActivitySnapshot Activity);
    private readonly record struct Progress(double Xp, double Seconds, string? FirstActivity, PathStep? Path = null, IReadOnlyDictionary<string, long>? Spent = null);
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
            var candidate = sticks ? StickRoute(activity, target, cancellationToken) : GoldRoute(activity, target, cancellationToken);
            if (candidate is not null && (best is null || candidate.Duration < best.Duration))
                best = candidate;
        }
        return best;
    }

    private static Route? GoldRoute(GatheringActivitySnapshot activity, long target, CancellationToken cancellationToken)
    {
        var estimate = GatheringCalculator.Calculate(activity, target, conservative: false, countGoldValue: true, cancellationToken: cancellationToken);
        return estimate.Duration is { } time ? new(activity.ActivityId, time, estimate.Cycles) { FiniteSpent = estimate.WoodcuttingSupplyDosesUsed } : null;
    }

    private static Route? StickRoute(GatheringActivitySnapshot activity, long target, CancellationToken cancellationToken)
    {
        if (activity.Cycle is WoodcuttingCycle { FiniteSupplyUnavailable: true }) return null;
        if (activity.Cycle is WoodcuttingCycle { Rewards: { } woodRewards } finite &&
            (finite.FiniteSupplies is not null && woodRewards.OvergrowthStacks > 0 || woodRewards.ProjectedOvergrowth > 0))
        {
            var forecastActivity = finite.FiniteSupplies is not null ? activity : activity with
                { Cycle = finite with { FiniteSupplies = new([], [finite]) } };
            var estimate = WoodcuttingTimeline.Forecast(forecastActivity, target, false, false, false, false, false, 0, cancellationToken, sticks: true);
            return estimate.Duration is { } duration ? new(activity.ActivityId, duration) { FiniteSpent = estimate.WoodcuttingSupplyDosesUsed } : null;
        }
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
                        var next = 1d;
                        foreach (var outcome in hit.Outcomes)
                            next += outcome.Chance * AfterHit(hp - outcome.Damage, remaining);
                        current[(hp - 1) * width + remaining] = next;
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
        if (!Progression.IsValid(currentXp, targetXp))
            return null;
        var methods = activities.Select(ReadMethod).OfType<Method>().ToArray();
        if (selected is not null)
        {
            foreach (var method in methods)
                if (method.Id == selected)
                    return Finish(new(currentXp, 0, selected), method, out _);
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

        var unlocks = Progression.Boundaries(methods.Select(method => method.UnlockXp), currentXp, targetXp);
        var pending = new PriorityQueue<Progress, (double Seconds, int Order)>();
        var fastest = new Dictionary<(double Xp, string Doses), double> { [(currentXp, "")] = 0 };
        static (double, string) Key(Progress state) => (state.Xp, state.Spent is { Count: > 0 } spent
            ? string.Join("|", spent.OrderBy(entry => entry.Key).Select(entry => $"{entry.Key}:{entry.Value}")) : "");
        var order = 0;
        pending.Enqueue(start, (0, order++));
        for (var count = 0; count < TransitionLimit && pending.TryDequeue(out var state, out _); count++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (state.Seconds != fastest[Key(state)] || state.Seconds >= best.Duration.TotalSeconds)
                continue;
            var nextUnlock = Progression.NextBoundary(unlocks, state.Xp, targetXp);
            foreach (var method in methods)
            {
                if (!(method.UnlockXp <= state.Xp))
                    continue;
                var depletion = Consider(state, method);
                if (nextUnlock is null && depletion is null)
                    continue;
                var unlockCuts = nextUnlock is { } boundary
                    ? CutsToReach(state.Xp, boundary, method.Xp) : double.PositiveInfinity;
                // A tree may be partway through a cut when a charge expires.
                // Compare switching after the next whole cut, when its XP is earned.
                var depletionCuts = depletion is { } expectedCuts
                    ? Math.Max(1, Math.Ceiling(expectedCuts - 1e-8)) : double.PositiveInfinity;
                var cuts = Math.Min(unlockCuts, depletionCuts);
                var xp = Progression.CarryXp(state.Xp, method.Xp, cuts);
                var forecast = Forecast(state, method, cuts);
                if (forecast is null) continue;
                var seconds = state.Seconds + forecast.Value.Seconds;
                var next = new Progress(xp, seconds, state.FirstActivity ?? method.Id,
                    new(new(method.Id, cuts, state.Xp, xp), state.Path), forecast.Value.Spent);
                if (xp <= state.Xp || xp >= targetXp || seconds >= best.Duration.TotalSeconds ||
                    fastest.TryGetValue(Key(next), out var earlier) && earlier <= seconds)
                    continue;
                fastest[Key(next)] = seconds;
                pending.Enqueue(next, (seconds, order++));
            }
        }
        var steps = new List<LevelStep>();
        for (var path = bestPath; path is not null; path = path.Prior)
            steps.Add(new(path.Step.ActivityId, path.Step.Actions, path.Step.StartXp, path.Step.EndXp));
        steps.Reverse();
        return best with { LevelSteps = steps.AsReadOnly() };

        double? Consider(Progress state, Method method)
        {
            if (Finish(state, method, out var depletion) is { } route && (best is null || route.Duration < best.Duration))
            {
                best = route;
                var cuts = CutsToReach(state.Xp, targetXp, method.Xp);
                bestPath = new(new(method.Id, cuts, state.Xp, Progression.CarryXp(state.Xp, method.Xp, cuts)), state.Path);
            }
            return depletion;
        }

        (double Seconds, IReadOnlyDictionary<string, long>? Spent, double? FirstDepletion)? Forecast(Progress state, Method method, double cuts)
        {
            if (method.Activity.Cycle is not WoodcuttingCycle { FiniteSupplies: not null }) return (cuts * method.Seconds, state.Spent, null);
            if (cuts is not (> 0 and < long.MaxValue)) return null;
            var spent = state.Spent ?? new Dictionary<string, long>();
            var activity = WoodcuttingTimeline.WithRemaining(method.Activity, spent);
            var estimate = GatheringCalculator.Calculate(activity, (decimal)cuts, false, countActions: true, cancellationToken: cancellationToken);
            if (estimate.Duration is not { } time) return null;
            var closing = new Dictionary<string, long>(spent);
            foreach (var entry in estimate.WoodcuttingSupplyDosesUsed ?? new Dictionary<string, long>())
                closing[entry.Key] = closing.GetValueOrDefault(entry.Key) + entry.Value;
            return (time.TotalSeconds, closing, estimate.WoodcuttingFirstDepletionCuts);
        }

        Route? Finish(Progress state, Method method, out double? depletion)
        {
            var cuts = CutsToReach(state.Xp, targetXp, method.Xp);
            var forecast = Forecast(state, method, cuts);
            depletion = forecast?.FirstDepletion;
            if (forecast is null) return null;
            var seconds = state.Seconds + forecast.Value.Seconds;
            return seconds is > 0 && seconds < TimeSpan.MaxValue.TotalSeconds
                ? new(state.FirstActivity ?? method.Id, TimeSpan.FromSeconds(seconds)) { FiniteSpent = forecast.Value.Spent } : null;
        }
    }

    private static double CutsToReach(double current, double target, double award)
    {
        var cuts = Math.Max(1, Math.Ceiling((target - current) / award));
        return Progression.CompleteCrossing(current, target, award, cuts);
    }

    // Native requirement groups are conjunctions of alternatives. Only the matching skill's XP can satisfy a future gate.
    public static double? UnlockXp(IReadOnlyList<UnlockCondition> group) =>
        Progression.UnlockXp(group, static condition => new(condition.IsOr, condition.CurrentlyMet, condition.WoodcuttingUnlockXp));

    private static Method? ReadMethod(LevelMethod entry)
    {
        var activity = entry.Activity;
        if (activity.IsQuestOnly || activity.IsIncidental || !activity.HasLiveWrapper || activity.UsesBaseStats ||
            activity.IsHidden && activity.IsAvailable ||
            entry.XpPerCut is not (> 0 and < double.PositiveInfinity) ||
            activity.RawHitInterval is not (> 0 and < double.PositiveInfinity) ||
            activity.Cycle is not WoodcuttingCycle { FiniteSupplyUnavailable: false } tree ||
            GatheringCalculator.HitsPerTree(tree, conservative: false) is not { } hits)
            return null;
        return new(activity.ActivityId, entry.XpPerCut.Value, activity.RawHitInterval.Value * hits / 1000, entry.UnlockXp, activity);
    }

    private static bool IsLive(GatheringActivitySnapshot activity) =>
        activity is { IsAvailable: true, IsHidden: false, HasLiveWrapper: true, UsesBaseStats: false };
}
