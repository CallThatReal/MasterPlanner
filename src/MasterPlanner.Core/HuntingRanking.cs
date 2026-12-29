// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace MasterPlanner.Core;

public static class HuntingRanking
{
    public sealed record Candidate(int AnimalIndex, string TrapKey, bool UseBait, GatheringActivitySnapshot Activity);
    public sealed record Result(Candidate Setup, ProductionChainNode Estimate);

    public static bool CanApplyResult(object request, object? activeRequest, long requested, long? remaining) =>
        ReferenceEquals(request, activeRequest) && remaining is > 0 && remaining <= requested;

    public static Result? FindBest(IEnumerable<Candidate> candidates, ProductionInventory inventory, long remaining,
        CancellationToken cancellationToken, ProductionPlanRequest? acquisition, bool countGoldValue = true)
    {
        var captured = candidates.ToArray();
        return ProductionChainCalculator.OptimizeHuntingRanking(captured, inventory, remaining, cancellationToken, acquisition, countGoldValue);
    }

    internal static Result? FindBestCore(IEnumerable<Candidate> candidates, ProductionInventory inventory, long remaining,
        CancellationToken cancellationToken, ProductionPlanRequest? acquisition, bool countGoldValue,
        Func<Candidate, GatheringObjectiveTarget, ProductionChainNode>? calculate = null)
    {
        Result? best = null;
        var huntingScratch = acquisition is null ? null : ProductionChainCalculator.NewHuntingScratch();
        foreach (var candidate in candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var activity = candidate.Activity;
            if (activity.Identity?.SkillId is not { } skill || !activity.IsAvailable || activity.IsHidden || !activity.HasLiveWrapper ||
                activity.IsIncidental || activity.Cycle is not HuntingCycle { Limitation: null, JournalLimitation: null } hunt ||
                countGoldValue && hunt.RewardLimitation is not null)
                continue;
            var target = new GatheringObjectiveTarget(skill, activity.ActivityId, remaining)
                { CountGoldValue = countGoldValue, BudgetSelectedHuntingBait = candidate.UseBait };
            var estimate = calculate is null ? ProductionChainCalculator.CalculatePreparedHuntingCore(target, activity, inventory, acquisition,
                cancellationToken, huntingScratch) : calculate(candidate, target);
            if (estimate.TotalDuration is not { } duration || estimate.IsAcquisitionBlocked)
                continue;
            // Enumeration order is native configuration order. Keep the first exact tie.
            var partial = estimate.Gathering?.HuntingPreparationPartial == true;
            var incumbentPartial = best?.Estimate.Gathering?.HuntingPreparationPartial == true;
            if (best is null || !partial && incumbentPartial ||
                partial == incumbentPartial && duration < best.Estimate.TotalDuration)
                best = new(candidate, estimate);
        }
        cancellationToken.ThrowIfCancellationRequested();
        return best;
    }
}
