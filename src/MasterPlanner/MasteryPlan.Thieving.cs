// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2.Components.MasteryGuild;
using MasterPlanner.Core;

namespace MasterPlanner;

internal sealed partial class MasteryPlan
{
    private int RankKoThieving(GatheringObjective objective, ActiveMasteryGuildTask task,
        IReadOnlyList<GatheringActivitySnapshot> activities)
    {
        var candidates = objective.Choices.Select((choice, index) =>
            (Index: index, Activity: FindGatheringActivity(activities, objective, choice)))
            .Where(candidate => candidate.Activity is { IsAvailable: true, IsHidden: false, HasLiveWrapper: true })
            .ToArray();
        if (!candidates.Any(candidate => candidate.Activity!.Cycle is ThievingCycle { HasSameAreaRewards: true }))
            return -1;

        if (objective.RareItemId is not null)
        {
            // Ordinary per-attempt odds and heist completion odds have different denominators.
            if (candidates.Any(candidate => candidate.Index == _selectedRecipe && candidate.Activity!.Cycle is ThievingCycle { Heist: not null }))
                return -1;
            return candidates.Where(candidate => candidate.Activity!.Cycle is ThievingCycle { Heist: null, RareItemOdds.PerAttempt: > 0 })
                .OrderByDescending(candidate => ((ThievingCycle)candidate.Activity!.Cycle!).RareItemOdds!.PerAttempt)
                .Select(candidate => candidate.Index).DefaultIfEmpty(-1).First();
        }

        var (current, required) = ReadObjectiveProgress(task);
        if (MasteryCompletion.RemainingQuantity(current, required) is not (> 0 and var remaining))
            return -1;
        var winner = ProductionChainCalculator.RecommendThievingGold(candidates.Select(candidate => candidate.Activity!), remaining);
        return winner is null ? -1 : candidates.First(candidate => ReferenceEquals(candidate.Activity, winner)).Index;
    }
}
