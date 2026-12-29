// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;

namespace MasterPlanner.Core;

public sealed record AgilityFiniteCharge(string Id, long Quantity, double Preservation,
    double Interval = 0, double Retry = 0, double Avoidance = 0, double Damage = 0,
    double Difficulty = 0, string? Technique = null, double Trap = 0, double Xp = 0, double Entry = 0);
public sealed record AgilityFinitePhase(IReadOnlyList<AgilityObstacleStep> Obstacles, double? EntryPreservation,
    double XpMultiplier = 1);
public sealed record AgilityFiniteCourse(IReadOnlyList<AgilityFiniteCharge> Charges, ThievingTraining.Food Food,
    bool HasFoodModifiers, IReadOnlyList<AgilityFinitePhase> Phases);
public sealed record AgilitySupplyBalance(IReadOnlyList<double> Doses, double Hp, double FoodStock,
    ThievingTraining.HealingTail Tail, bool Lethal);
public sealed record AgilitySupplyResult(AgilitySupplyBalance Balance, IReadOnlyList<ProductionChainNode> Materials,
    bool Lethal, double OverallXpFactor)
{
    public IReadOnlyList<AgilityTicketPhase> TicketPhases { get; init; } = [];
}

public static class AgilityFiniteForecast
{
    public const string LethalWarning = "Warning: Failed obstacles can deal lethal damage.";

    internal static GatheringCalculator.Estimate Calculate(string id, AgilityCycle course, decimal target,
        AgilityFiniteCourse finite, bool budgetEntries, AgilitySupplyBalance? opening = null)
    {
        var original = course with { Finite = null };
        var incumbent = AgilityCourseCalculator.Calculate(id, original, target, false, budgetEntries);
        if (incumbent.Duration is null || finite.Charges.Count > 3 ||
            finite.Phases.Count != 1 << (finite.Charges.Count + (finite.HasFoodModifiers ? 1 : 0)))
            return incumbent;
        var food = finite.Food;
        var stock = opening?.FoodStock ?? food.Stock;
        var hp = opening?.Hp ?? food.Health;
        var tail = opening?.Tail ?? default;
        var doses = opening?.Doses.ToArray() ?? finite.Charges.Select(charge => (double)charge.Quantity).ToArray();
        var lethal = opening?.Lethal ?? false;
        if (incumbent.Cycles is > 0 and var completions &&
            finite.Phases.All(phase => phase.Obstacles.All(step => step.Success == 1 && step.Skip is 0 or 1)) &&
            DeterministicCourse(course, incumbent, finite, completions, doses, hp, stock, tail, lethal, budgetEntries) is { } exact)
            return exact;
        var time = 0d;
        var admissions = 0d;
        var xp = 0d;
        var remaining = (double)(incumbent.Cycles ?? target);
        var total = remaining;
        var first = true;
        var mark = course.ObstacleReward is not null;
        var phases = new List<AgilityTicketPhase>();
        var everChanged = false;
        for (var iteration = 0; remaining > 1e-8 && iteration <= finite.Charges.Count + 2; iteration++)
        {
            var mask = finite.HasFoodModifiers && stock > 1e-8 ? 1 << finite.Charges.Count : 0;
            for (var i = 0; i < doses.Length; i++)
                if (doses[i] > 1e-8) mask |= 1 << i;
            var phase = finite.Phases[mask];
            var active = original with { Obstacles = phase.Obstacles, EntryPreservation = phase.EntryPreservation,
                ActiveObstacleIndex = first ? course.ActiveObstacleIndex : null,
                ActiveAttemptRemainingMilliseconds = first ? course.ActiveAttemptRemainingMilliseconds : null };
            var estimate = AgilityCourseCalculator.Calculate(id, active, mark ? target : 1, false, false);
            if (estimate.Duration is null || estimate.AgilityCompletionChance <= 0 ||
                ReadRates(active, estimate.AgilityCompletionChance) is not { } rate)
                return incumbent;
            // Marks retain the existing placement, retention, and final-collection
            // estimator. Use its equivalent completion time to price exposure.
            var exposure = mark ? estimate.Duration.Value.TotalMilliseconds /
                estimate.AgilityFreshCompletionMilliseconds / total : 1;
            if (exposure is not (> 0 and < double.PositiveInfinity))
                return incumbent;
            var attempts = rate.Attempts * exposure;
            var damage = rate.Damage * exposure;
            var segment = remaining;
            for (var i = 0; i < doses.Length; i++)
            {
                var spend = attempts * (1 - finite.Charges[i].Preservation);
                if (doses[i] > 1e-8 && spend > 0)
                    segment = Math.Min(segment, doses[i] / spend);
            }
            if (finite.HasFoodModifiers && stock > 1e-8 && damage > 0 && food.Threshold > 0 && food.Preservation < 1)
            {
                // Find the damage at which the selected food ceases to affect stats.
                var fullHp = hp;
                var fullStock = stock;
                ThievingTraining.AdvanceExpectedFood(food, segment * damage, ref fullHp, ref fullStock);
                if (fullStock <= 1e-8)
                {
                    var lower = 0d;
                    var upper = segment;
                    for (var probe = 0; probe < 32; probe++)
                    {
                        var middle = (lower + upper) / 2;
                        var probeHp = hp;
                        var probeStock = stock;
                        ThievingTraining.AdvanceExpectedFood(food, middle * damage, ref probeHp, ref probeStock);
                        if (probeStock <= 1e-8) upper = middle;
                        else lower = middle;
                    }
                    segment = upper;
                }
            }
            if (!(segment > 0)) return incumbent;
            var fresh = estimate.AgilityFreshCompletionMilliseconds;
            time += segment * exposure * fresh;
            if (first && active.ActiveObstacleIndex.HasValue && !mark)
                time += estimate.Duration.Value.TotalMilliseconds - fresh;
            if (course.EntryCosts.Count > 0 && estimate.AgilityCompletionChance is > 0 and var chance &&
                phase.EntryPreservation is >= 0 and <= 1 and var preservation)
            {
                var funded = first ? estimate.AgilityActiveCompletionChance ?? 0 : 0;
                admissions += Math.Max(0, segment * exposure - funded) / chance * (1 - preservation);
                var budgetCount = Math.Ceiling(segment * exposure);
                if (budgetCount < long.MaxValue)
                    phases.Add(new((long)budgetCount, 1, chance, 1 - preservation, funded > 0 ? funded : null));
            }
            for (var i = 0; i < doses.Length; i++)
                if (doses[i] > 0)
                    doses[i] = Math.Max(0, doses[i] - segment * attempts * (1 - finite.Charges[i].Preservation));
            if (damage > 0)
            {
                var floor = stock > 0 && food.Threshold > 0 ? Math.Min(hp, food.Threshold + 1) : hp;
                lethal |= rate.MaxHit >= floor;
                if (food.Id.Length == 0)
                {
                    tail.Advance(null, damage * segment, ref hp, ref stock);
                    hp = Math.Max(0, hp - damage * segment);
                }
                else
                    tail.Advance(food, damage * segment, ref hp, ref stock);
                // Without food even sublethal hits can exhaust remaining HP.
                lethal |= hp <= 0 || stock <= 1e-8 && remaining > segment && rate.MaxHit >= hp;
            }
            xp += segment * phase.XpMultiplier;
            remaining -= segment;
            everChanged |= remaining > 1e-8;
            first = false;
        }
        if (remaining > 1e-8 || time is not (>= 0 and < long.MaxValue / (double)TimeSpan.TicksPerMillisecond))
            return incumbent;
        var balance = new AgilitySupplyBalance(doses, hp, stock, tail, lethal);
        var materials = Materials(finite, balance);
        var gaps = incumbent.Gaps.Where(gap => gap.Reason !=
            "Failed obstacles can deal damage. Food and survival are not estimated.").ToArray();
        return incumbent with
        {
            Duration = TimeSpan.FromTicks((long)Math.Ceiling(time * TimeSpan.TicksPerMillisecond)),
            Gaps = gaps, IsApproximate = everChanged || incumbent.IsApproximate,
            AgilityPaidEntries = course.EntryCosts.Count == 0 ? null : admissions,
            AgilityEntryBudget = budgetEntries && phases.Count > 0 && !mark ? AgilityTicketBudget.Calculate(phases) : incumbent.AgilityEntryBudget,
            AgilitySupplies = new(balance, materials, lethal, xp / total) { TicketPhases = phases }
        };
    }

    private static GatheringCalculator.Estimate? DeterministicCourse(AgilityCycle course, GatheringCalculator.Estimate incumbent,
        AgilityFiniteCourse finite, long completions, double[] doses, double hp, double stock,
        ThievingTraining.HealingTail tail, bool lethal, bool budgetEntries)
    {
        var remaining = completions;
        var index = course.ActiveObstacleIndex ?? 0;
        var time = 0d;
        var xp = 0d;
        var first = true;
        var paid = 0d;
        var tickets = new List<AgilityTicketPhase>();
        double Interval(AgilityObstacleStep obstacle) => course.TickInterval is > 0 and var tick
            ? Math.Round(obstacle.Interval!.Value / tick) * tick : obstacle.Interval!.Value;
        int CurrentMask()
        {
            var mask = finite.HasFoodModifiers && stock > 0 ? 1 << finite.Charges.Count : 0;
            for (var i = 0; i < doses.Length; i++)
                if (doses[i] > 1e-8) mask |= 1 << i;
            return mask;
        }

        void Admit(long entries, AgilityFinitePhase phase)
        {
            if (entries > 0 && course.EntryCosts.Count > 0 && phase.EntryPreservation is >= 0 and <= 1 and var preservation)
            {
                tickets.Add(new(entries, 1, 1, 1 - preservation));
                paid += entries * (1 - preservation);
            }
        }

        void Spend(double attempts)
        {
            for (var i = 0; i < doses.Length; i++)
                doses[i] = Math.Max(0, doses[i] - attempts * (1 - finite.Charges[i].Preservation));
        }

        while (remaining > 0)
        {
            var phase = finite.Phases[CurrentMask()];
            var steps = phase.Obstacles;
            if (steps.Any(step => step.Interval is not >= 0)) return null;
            if (index == 0 && (!first || course.ActiveObstacleIndex is null))
            {
                var completionTime = 0d;
                var attempts = 0;
                for (var obstacle = 0; obstacle < steps.Count; obstacle++)
                {
                    completionTime += Interval(steps[obstacle]);
                    attempts++;
                    while (obstacle + 1 < steps.Count &&
                        (course.UseDestinationSkip ? steps[obstacle + 1] : steps[obstacle]).Skip == 1)
                        obstacle++;
                }
                var fullRuns = remaining;
                for (var i = 0; i < doses.Length; i++)
                {
                    var spend = attempts * (1 - finite.Charges[i].Preservation);
                    if (doses[i] > 1e-8 && spend > 0)
                        fullRuns = (long)Math.Min(fullRuns, Math.Max(0, Math.Ceiling(doses[i] / spend) - 1));
                }
                if (fullRuns > 0)
                {
                    Admit(fullRuns, phase);
                    time += fullRuns * completionTime;
                    xp += fullRuns * phase.XpMultiplier;
                    Spend((double)fullRuns * attempts);
                    remaining -= fullRuns;
                    first = false;
                    continue;
                }
                Admit(1, phase);
            }
            time += first && course.ActiveAttemptRemainingMilliseconds is { } remainder ? remainder : Interval(steps[index]);
            first = false;
            Spend(1);
            var after = finite.Phases[CurrentMask()];
            while (index + 1 < steps.Count &&
                (course.UseDestinationSkip ? after.Obstacles[index + 1] : after.Obstacles[index]).Skip == 1)
                index++;
            if (++index >= steps.Count)
            {
                xp += after.XpMultiplier;
                index = 0;
                remaining--;
            }
        }
        if (time is not (>= 0 and < long.MaxValue / (double)TimeSpan.TicksPerMillisecond))
            return null;
        var balance = new AgilitySupplyBalance(doses, hp, stock, tail, lethal);
        return incumbent with
        {
            Duration = TimeSpan.FromTicks((long)Math.Ceiling(time * TimeSpan.TicksPerMillisecond)),
            Gaps = incumbent.Gaps.Where(gap => gap.Reason !=
                "Failed obstacles can deal damage. Food and survival are not estimated.").ToArray(),
            AgilityPaidEntries = course.EntryCosts.Count == 0 ? null : paid,
            AgilityEntryBudget = budgetEntries && tickets.Count > 0 ? AgilityTicketBudget.Calculate(tickets) : incumbent.AgilityEntryBudget,
            AgilitySupplies = new(balance, Materials(finite, balance), lethal, xp / completions) { TicketPhases = tickets }
        };
    }

    internal static IReadOnlyList<ProductionChainNode> Materials(AgilityFiniteCourse finite, AgilitySupplyBalance balance)
    {
        var rows = new List<ProductionChainNode>();
        for (var i = 0; i < finite.Charges.Count; i++)
        {
            var charge = finite.Charges[i];
            var spent = Math.Ceiling(Math.Max(0, charge.Quantity - balance.Doses[i]));
            if (spent > 0)
                rows.Add(Row(charge.Id, (decimal)spent, charge.Quantity) with { EquippedConsumable = true });
        }
        var food = finite.Food;
        var used = Math.Ceiling(Math.Max(0, food.Stock - balance.FoodStock));
        var additional = balance.Tail.Requirement(food.Id.Length == 0 ? null : food, null);
        if (food.Id.Length > 0 && (used > 0 || additional is not null))
            rows.Add(Row(food.Id, additional is { AdditionalServings: null } ? null :
                (decimal)used + (additional?.AdditionalServings ?? 0), food.Stock));
        return rows;

        static ProductionChainNode Row(string id, decimal? required, long stock)
        {
            decimal? used = required.HasValue ? Math.Min(stock, required.Value) : null;
            return new(ProductionMaterialKind.Item, id, required, used, 0, required - used, required - used,
                null, null, null, null, null, null, [], []) { AvailableStock = stock };
        }
    }

    private static (double Attempts, double Damage, double MaxHit)? ReadRates(AgilityCycle course, double completion)
    {
        if (completion <= 0) return null;
        var attempts = 0d;
        var damage = 0d;
        var previousAttempts = 0d;
        var previousDamage = 0d;
        var max = 0d;
        for (var i = course.Obstacles.Count - 1; i >= 0; i--)
        {
            var step = course.Obstacles[i];
            if (step.Success is not { } success || step.Retry is not { } retry || step.Skip is not { } skip)
                return null;
            if (course.UseDestinationSkip) skip = i + 1 < course.Obstacles.Count ? course.Obstacles[i + 1].Skip!.Value : 0;
            var exit = success + (1 - success) * (1 - retry);
            if (exit <= 0) return null;
            var hit = Math.Max(0, step.MaximumDamage ?? 0);
            var expected = (1 - success) * (1 - (step.DamageAvoidance ?? 0)) * hit / 2;
            if (expected > 0) max = Math.Max(max, hit);
            (attempts, previousAttempts) = ((1 + success * ((1 - skip) * attempts + skip * previousAttempts)) / exit, attempts);
            (damage, previousDamage) = ((expected + success * ((1 - skip) * damage + skip * previousDamage)) / exit, damage);
        }
        return (attempts / completion, damage / completion, max);
    }
}
