// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;

namespace MasterPlanner.Core;

public sealed record AgilityObstacleStep(double? Interval, double? Success, double? Retry, double? Skip,
    bool CanDealDamage, bool ShortcutCreated = false, long? MarkQuantity = null)
{
    public double? Difficulty { get; init; }
    public double? MaximumDamage { get; init; }
    public double? DamageAvoidance { get; init; }
}

public sealed record AgilityEntryCost(ProductionMaterialKind Kind, string Id, long Quantity);

public sealed record AgilityCompletionReward(long BaseQuantity, long? EffectiveQuantity);
public sealed record AgilityObstacleReward(double? Chance, double? Doubling, double? RetainOnFailure);

public sealed record AgilityCycle(IReadOnlyList<AgilityObstacleStep> Obstacles, IReadOnlyList<AgilityEntryCost> EntryCosts,
    double? EntryPreservation) : GatheringCycle
{
    public AgilityCompletionReward? CompletionReward { get; init; }
    public AgilityObstacleReward? ObstacleReward { get; init; }
    // Native paths roll the stat of the obstacle about to be skipped.
    public bool UseDestinationSkip { get; init; }
    public double? TickInterval { get; init; }
    public int? ActiveObstacleIndex { get; init; }
    public double? ActiveAttemptRemainingMilliseconds { get; init; }
    public AgilityFiniteCourse? Finite { get; init; }
    public AgilityProgressionPath? Optimization { get; init; }
    public IReadOnlyList<AgilityProgressionPath> TechniqueTrainingPaths { get; init; } = [];
    internal bool MarksSeeded { get; init; }
}

public static class AgilityCourseCalculator
{
    public static int FastestEstimated(IReadOnlyList<GatheringActivitySnapshot?> activities, decimal target, int fallback)
    {
        TimeSpan? best = null;
        for (var index = 0; index < activities.Count; index++)
            if (activities[index] is { IsAvailable: true, IsHidden: false, HasLiveWrapper: true, Cycle: AgilityCycle cycle } activity &&
                Calculate(activity.ActivityId, cycle, target, conservative: false, budgetEntries: false).Duration is { } duration &&
                (best is null || duration < best))
            {
                best = duration;
                fallback = index;
            }
        return fallback;
    }

    public static long? ResolveMarkQuantity(long baseQuantity, long? pathQuantity, long? obstacleQuantity,
        int? jumpingLevel, double? difficulty, double? jumpingBonus, double? appliedJumpingBonus,
        double? pathFlatQuantity, double? pathPercentQuantity)
    {
        // A distinct native obstacle row supplies the effective placement quantity directly.
        if (obstacleQuantity is > 0 && obstacleQuantity != pathQuantity)
            return obstacleQuantity;
        if (jumpingLevel is null || difficulty is not { } threshold || !double.IsFinite(threshold))
            return null;
        var eligible = jumpingLevel.Value >= threshold;
        if (pathQuantity is not > 0 || appliedJumpingBonus is not { } applied || eligible && jumpingBonus is null)
            return null;
        var delta = (eligible ? jumpingBonus!.Value : 0) - applied;
        if (delta == 0)
            return obstacleQuantity ?? pathQuantity;
        if (pathPercentQuantity is not { } percent)
            return null;

        // Reconcile modifier ordering with the native path row before reconstructing a placement.
        // At zero percentage, the flat change can be applied to the effective quantity directly.
        if (percent != 0 && (pathFlatQuantity is not { } flat ||
            Math.Floor((baseQuantity + flat) * (1 + percent)) != pathQuantity))
            return null;
        var quantity = percent == 0 ? pathQuantity.Value + delta :
            Math.Floor((baseQuantity + pathFlatQuantity!.Value + delta) * (1 + percent));
        return quantity is > 0 and < (double)long.MaxValue && quantity == Math.Truncate(quantity) ? (long)quantity : null;
    }

    internal static GatheringCalculator.Estimate Calculate(string id, AgilityCycle course, decimal target, bool conservative,
        bool budgetEntries = true)
    {
        if (!conservative && course.Finite is { } finite)
            return AgilityFiniteForecast.Calculate(id, course, target, finite, budgetEntries);
        var gaps = new List<ProductionDataGap>();
        GatheringCalculator.Estimate Unavailable(string reason) =>
            new(null, null, null, [.. gaps, new(id, reason)]);

        if (course.Obstacles.Any(step => step.CanDealDamage))
            gaps.Add(new(id, "Failed obstacles can deal damage. Food and survival are not estimated."));
        if (course.Obstacles.Any(step => step.ShortcutCreated))
            return Unavailable("Timing with constructed shortcuts is unavailable.");
        if (conservative && course.ObstacleReward is not null)
            return Unavailable("A guaranteed Agility Mark yield is unavailable.");
        var perCompletion = 1m;
        if (course.CompletionReward is { } reward)
        {
            if (reward.BaseQuantity <= 0 || reward.EffectiveQuantity is not > 0)
                return Unavailable("Effective Arena token quantity is unavailable.");
            perCompletion = reward.EffectiveQuantity.Value;
        }
        var lots = Math.Ceiling(target / perCompletion);
        var completions = course.CompletionReward is null ? lots : DiscreteRewardStoppingTime.FixedLots(lots, 1m, 0m);
        if (course.Obstacles.Count == 0 || completions is < 1 or > long.MaxValue)
            return Unavailable("The Agility course path or completion target is unavailable.");
        if (course.Obstacles.Any(step => step.Interval is not >= 0 || !double.IsFinite(step.Interval.Value) ||
            course.TickInterval is { } tick && (step.Interval < tick || step.Interval / tick > int.MaxValue) ||
            !Probability(step.Success) || !conservative && (!Probability(step.Retry) || !Probability(step.Skip))))
            return Unavailable("Effective obstacle intervals, success, retry or skip chances are unavailable.");
        if (conservative && course.Obstacles.Any(step => step.Success != 1))
            return Unavailable("Guaranteed Agility completion time is unavailable.");

        // Fold repeated attempts at each obstacle into a single transition, then work backward to the entry.
        // One entry ends at completion or a restart. Dividing by its completion probability includes all restarts.
        double nextTime = 0, skippedTime = 0, nextCompletion = 1, skippedCompletion = 1;
        double? activeTime = null, activeCompletion = null;
        var times = course.ObstacleReward is null ? null : new double[course.Obstacles.Count + 2];
        var chances = times is null ? null : new double[times.Length];
        if (chances is not null)
            chances[^1] = chances[^2] = 1;
        for (var i = course.Obstacles.Count - 1; i >= 0; i--)
        {
            var step = course.Obstacles[i];
            var success = step.Success!.Value;
            var retry = conservative ? 0 : step.Retry!.Value;
            var skip = conservative ? 0 : SkipChance(course, i);
            var interval = course.TickInterval is { } tick ? Math.Round(step.Interval!.Value / tick) * tick : step.Interval!.Value;
            var exit = success + (1 - success) * (1 - retry);
            if (exit == 0)
            {
                // This obstacle can be bypassed, but once reached it can never complete or restart.
                (nextTime, skippedTime) = (double.PositiveInfinity, nextTime);
                (nextCompletion, skippedCompletion) = (0, nextCompletion);
                if (times is not null)
                    times[i] = nextTime;
                if (course.ActiveObstacleIndex == i)
                {
                    activeTime = nextTime;
                    activeCompletion = 0;
                }
                continue;
            }
            var advance = success / exit;
            var tryNext = advance * (1 - skip);
            var bypassNext = advance * skip;
            (nextTime, skippedTime) = (interval / exit +
                (tryNext == 0 ? 0 : tryNext * nextTime) + (bypassNext == 0 ? 0 : bypassNext * skippedTime), nextTime);
            (nextCompletion, skippedCompletion) = (Math.Clamp(tryNext * nextCompletion + bypassNext * skippedCompletion, 0, 1), nextCompletion);
            if (course.ActiveObstacleIndex == i)
            {
                activeTime = course.ActiveAttemptRemainingMilliseconds is >= 0 and var remaining && double.IsFinite(remaining)
                    ? Math.Max(0, nextTime - interval) + remaining : nextTime;
                activeCompletion = nextCompletion;
            }
            if (times is not null && chances is not null)
            {
                times[i] = nextTime;
                chances[i] = nextCompletion;
            }
        }

        if (nextCompletion <= 0 || !double.IsFinite(nextTime))
            return Unavailable("The effective obstacle chances do not support a finite completion estimate.");
        var freshCompletionTime = nextTime / nextCompletion;
        var totalFreshCompletions = (double)completions - (activeCompletion ?? 0);
        var duration = freshCompletionTime * totalFreshCompletions + (activeTime ?? 0);
        var entries = totalFreshCompletions / nextCompletion;
        var output = completions * perCompletion;
        decimal? marksPerCompletion = null;
        if (course.ObstacleReward is { } mark)
        {
            if (course.Obstacles.Any(step => step.MarkQuantity is not > 0) || !Probability(mark.Chance) || !Probability(mark.Doubling) ||
                !Probability(mark.RetainOnFailure))
                return Unavailable("Effective Agility Mark drop, doubling or retention statistics are unavailable.");

            var (collectChance, meanQuantity, tailTime, tailEntries) =
                PendingReward(course, times!, chances!, mark.RetainOnFailure!.Value);
            if (collectChance <= 0 || mark.Chance == 0)
                return Unavailable("This path cannot collect Agility Marks with the effective chances.");
            var batch = (decimal)(meanQuantity / collectChance) * (1 + (decimal)mark.Doubling!.Value);
            var collections = Math.Max(1, Math.Ceiling(Math.Round(target / batch, 12)));
            // The first completion seeds rewards. Each subsequent completion-to-completion episode may
            // collect a reward, including on an attempt that later fails. Omit the final post-collection tail.
            var episodes = (double)collections / (mark.Chance!.Value * collectChance);
            var seed = course.MarksSeeded ? 0 : 1;
            duration = (seed + episodes - tailTime / collectChance) * (nextTime / nextCompletion);
            entries = (seed + episodes - tailEntries / collectChance) / nextCompletion;
            marksPerCompletion = batch * (decimal)(mark.Chance.Value * collectChance);
            output = collections * batch;
        }
        var ticks = Math.Ceiling(duration * TimeSpan.TicksPerMillisecond);
        if (!double.IsFinite(ticks) || ticks >= (double)long.MaxValue)
            return Unavailable("The Agility forecast exceeds the supported duration.");

        AgilityTicketBudget? entryBudget = null;
        double? paidEntries = null;
        if (course.EntryCosts.Count > 0)
        {
            if (Probability(course.EntryPreservation))
            {
                var payChance = 1 - course.EntryPreservation!.Value;
                paidEntries = entries * payChance;
                if (budgetEntries)
                    entryBudget = course.ObstacleReward is null
                        ? AgilityTicketBudget.Calculate([new((long)completions, 1, nextCompletion, payChance, activeCompletion)])
                        : new(null);
            }
            else
                gaps.Add(new(id, "Effective entry preservation is unavailable. Full base cost is needed to start."));
        }

        return new(course.ObstacleReward is null ? (long)completions : null, output, TimeSpan.FromTicks((long)ticks), gaps.AsReadOnly())
        {
            AgilityMarksPerCompletion = marksPerCompletion,
            AgilityPaidEntries = paidEntries,
            AgilityEntryBudget = entryBudget,
            AgilityCompletionChance = nextCompletion,
            AgilityActiveCompletionChance = activeCompletion,
            AgilityFreshCompletionMilliseconds = freshCompletionTime
        };
    }

    private static double SkipChance(AgilityCycle course, int index) =>
        course.UseDestinationSkip ? index + 1 < course.Obstacles.Count ? course.Obstacles[index + 1].Skip!.Value : 0
            : course.Obstacles[index].Skip!.Value;

    private static (double Chance, double Quantity, double TailTime, double TailEntries) PendingReward(
        AgilityCycle course, double[] time, double[] finish, double retain)
    {
        var steps = course.Obstacles;
        var count = steps.Count;
        var suffix = new (double Collect, double Restart, double Time, double Entries)[count + 2];
        var fullTime = time[0] / finish[0];
        double total = 0, quantity = 0, tailTime = 0, tailEntries = 0;
        for (var placement = 0; placement < count; placement++)
        {
            for (var i = placement; i >= 0; i--)
            {
                var step = steps[i];
                var success = step.Success!.Value;
                var retry = step.Retry!.Value;
                var keepFailure = (1 - success) * retain;
                var exit = 1 - keepFailure * retry;
                if (exit <= 0)
                {
                    suffix[i] = default;
                    continue;
                }
                var next = Pass(i + 1);
                var skip = Pass(i + 2);
                var skipChance = SkipChance(course, i);
                var a = success * (1 - skipChance) / exit;
                var b = success * skipChance / exit;
                suffix[i] = (a * next.Collect + b * skip.Collect,
                    (keepFailure * (1 - retry)) / exit + a * next.Restart + b * skip.Restart,
                    (a == 0 ? 0 : a * next.Time) + (b == 0 ? 0 : b * skip.Time),
                    a * next.Entries + b * skip.Entries);

                (double Collect, double Restart, double Time, double Entries) Pass(int destination)
                {
                    if (destination <= placement)
                        return suffix[destination];
                    var restarts = 1 - finish[destination];
                    var timeFraction = fullTime > 0 ? time[destination] / fullTime + restarts : 0;
                    return (1, 0, timeFraction, restarts);
                }
            }
            var first = suffix[0];
            if (first.Collect == 0 || first.Restart >= 1)
                continue;
            var scale = 1 / ((1 - first.Restart) * count);
            var collection = first.Collect * scale;
            total += collection;
            quantity += collection * steps[placement].MarkQuantity!.Value;
            tailTime += first.Time * scale;
            tailEntries += first.Entries * scale;
        }
        return (total, quantity, tailTime, tailEntries);
    }

    private static bool Probability(double? value) => value is >= 0 and <= 1;
}
