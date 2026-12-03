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

    public static bool CanApplyResult(object request, object? activeRequest, long requestedGp, long? remainingGp) =>
        ReferenceEquals(request, activeRequest) && requestedGp == remainingGp;

    public static Result? FindBest(IEnumerable<Candidate> candidates, ProductionInventory inventory, long remaining,
        CancellationToken cancellationToken, ProductionPlanRequest? acquisition)
    {
        Func<string, decimal, CancellationToken, bool>? canAcquire = null;
        var checks = new Dictionary<(string Trap, decimal Required), bool>();
        Result? best = null;
        foreach (var candidate in candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var activity = candidate.Activity;
            if (activity.Identity?.SkillId is not { } skill || !activity.IsAvailable || activity.IsHidden || !activity.HasLiveWrapper ||
                activity.IsIncidental || activity.Cycle is not HuntingCycle { Limitation: null, RewardLimitation: null, JournalLimitation: null })
                continue;
            var target = new GatheringObjectiveTarget(skill, activity.ActivityId, remaining) { CountGoldValue = true };
            var estimate = ProductionChainCalculator.Calculate(target, activity, inventory, cancellationToken).Expected;
            // Enumeration order is native configuration order. Keep the first exact tie.
            if (estimate.TotalDuration is not { } duration)
                continue;
            if (activity.Cycle is HuntingCycle { TrapItemId: { } trap } && estimate.Ingredients?
                .FirstOrDefault(supply => supply.Id == trap) is { ShortageQuantity: > 0, RequiredQuantity: { } required })
            {
                if (acquisition is null)
                    continue;
                if (!checks.TryGetValue((trap, required), out var accessible))
                {
                    canAcquire ??= ProductionChainCalculator.CreateAcquisitionCheck(acquisition);
                    checks[(trap, required)] = accessible = canAcquire(trap, required, cancellationToken);
                }
                if (!accessible)
                    continue;
            }
            if (best is null || duration < best.Estimate.TotalDuration)
                best = new(candidate, estimate);
        }
        cancellationToken.ThrowIfCancellationRequested();
        return best;
    }
}
