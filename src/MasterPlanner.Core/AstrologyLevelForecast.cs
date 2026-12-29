// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace MasterPlanner.Core;

public static class AstrologyLevelForecast
{
    public readonly record struct Method(string Id, double UnlockXp, double XpPerStudy, int StudyTicks, int BoostedTicks);
    public readonly record struct Stage(TrainingStep<long> Study, bool Boosted, long Ticks);
    public sealed record Route(TimeSpan Duration, IReadOnlyList<Stage> Stages)
    {
        public TimeSpan Preparation { get; init; }
        public IReadOnlyList<ProductionChainNode> Materials { get; init; } = [];
    }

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
        var checkpoints = new List<(double Xp, long Coverage, double Ticks)>();
        double totalTicks = 0;
        while (current < target)
        {
            checkpoints.Add((current, coverage, totalTicks));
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

        // A higher rate can take longer if it needs an extra whole study.
        // Keep the completed rate-led route as the incumbent and compare a fixed
        // finishing method from each of its unlock and depletion checkpoints.
        IReadOnlyList<Stage> bestStages = stages.AsReadOnly();
        for (var index = 0; index < checkpoints.Count; index++)
        {
            var (xp, remaining, prefixTicks) = checkpoints[index];
            foreach (var method in candidates)
            {
                if (method.UnlockXp > xp)
                    continue;
                var count = Progression.ActionsToReach(xp, target, method.XpPerStudy, long.MaxValue);
                if (count <= 0 || Progression.CarryXp(xp, method.XpPerStudy, count, cap) < target)
                    continue;
                var assistedCount = Math.Min(count, remaining);
                var ordinaryCount = count - assistedCount;
                var assistedTicks = (double)assistedCount * method.BoostedTicks;
                var ordinaryTicks = (double)ordinaryCount * method.StudyTicks;
                var ticks = prefixTicks + assistedTicks + ordinaryTicks;
                if (ticks >= totalTicks || assistedTicks >= long.MaxValue || ordinaryTicks >= long.MaxValue)
                    continue;

                var alternative = stages.GetRange(0, index);
                if (assistedCount > 0)
                {
                    var end = Progression.CarryXp(xp, method.XpPerStudy, assistedCount, cap);
                    alternative.Add(new(new(method.Id, assistedCount, xp, end),
                        method.BoostedTicks < method.StudyTicks, assistedCount * method.BoostedTicks));
                }
                if (ordinaryCount > 0)
                {
                    var start = assistedCount == 0 ? xp : alternative[^1].Study.EndXp;
                    alternative.Add(new(new(method.Id, ordinaryCount, start,
                        Progression.CarryXp(start, method.XpPerStudy, ordinaryCount, cap)), false, ordinaryCount * method.StudyTicks));
                }
                totalTicks = ticks;
                bestStages = alternative.AsReadOnly();
            }
        }

        var milliseconds = totalTicks * tickMilliseconds;
        return milliseconds < TimeSpan.MaxValue.TotalMilliseconds
            ? new(TimeSpan.FromMilliseconds(milliseconds), bestStages)
            : null;
    }
}

public static partial class ProductionChainCalculator
{
    public const string AstrologyIntervalPotion = "MelvorBase:SuperAstrologyPotionP2B";

    public static AstrologyLevelForecast.Route? OptimizeAstrologyLevel(ProductionPlanRequest request,
        IReadOnlyList<AstrologyLevelForecast.Method> methods, double current, double target, double cap,
        double tickMilliseconds, int equipped, double preservation, CancellationToken token = default)
    {
        AstrologyLevelForecast.Route? Forecast(long quantity) =>
            AstrologyLevelForecast.Calculate(methods, current, target, cap, tickMilliseconds, quantity, preservation);
        var best = Forecast(0);
        if (best is null || Forecast(int.MaxValue) is not { } full || full.Duration >= best.Duration)
            return best;

        var supply = new CookingSupply(AstrologyIntervalPotion, equipped, .03, preservation);
        CookingSupply[] available = [supply];
        var scenario = new Scenario(request, GetCatalog(request), false, cancellationToken: token, huntingScratch: NewHuntingScratch());
        var work = OptionalSearchLimit.Adaptive(token);
        var horizon = full.Stages.Sum(stage => (double)stage.Study.Actions);
        CookingSupply[]? bestOwned = null;

        // Price the equipped configuration even if the bank balance is unavailable.
        if (equipped > 0 && Forecast(equipped) is { } worn && worn.Duration < best.Duration)
        {
            bestOwned = available;
            best = worn with { Materials = CookingSupplyRows(available, available, [], request.Inventory).ToArray() };
        }

        scenario.OptionalCookingWork = work;
        work.Resume();
        try
        {
            foreach (var setup in CookingCoverage(available, request.Inventory, horizon,
                (option, limit) => scenario.CookingBankProduction(option.Id, limit, .025),
                bestOwned: () => bestOwned, maximumSlots: 1, batchSizes: scenario.CookingProcurementBatchSizes))
            {
                token.ThrowIfCancellationRequested();
                if (Forecast(setup[0].Equipped) is not { } candidate || candidate.Duration >= best.Duration ||
                    !scenario.CanProcureCooking(setup, available, out var procurement) ||
                    procurement && !work.TryBeginCandidate(true, .03))
                    continue;
                var funded = scenario.CookingProcurement(Allocations.Empty, setup, available, .025);
                var total = AddTime(candidate.Duration, funded.Preparation);
                if (procurement) work.EndCandidate(total.HasValue, total < best.Duration);
                if (total is not { } duration || duration >= best.Duration)
                    continue;
                if (!procurement) bestOwned = setup;
                best = candidate with { Duration = duration, Preparation = funded.Preparation!.Value,
                    Materials = CookingSupplyRows(setup, available, funded.Costs, request.Inventory).ToArray() };
            }
        }
        catch (OptionalSearchLimit.Exhausted) { }
        finally { work.Pause(); }
        return best;
    }
}
