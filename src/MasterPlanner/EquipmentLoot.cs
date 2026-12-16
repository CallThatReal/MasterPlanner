// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using System.Collections.Generic;

namespace MasterPlanner;

internal static class EquipmentLoot
{
    internal enum SourceControl { Hidden, StaticRow, Dropdown }
    internal static SourceControl Presentation(int count) => count switch
    {
        0 => SourceControl.Hidden,
        1 => SourceControl.StaticRow,
        _ => SourceControl.Dropdown
    };
    internal enum Unit { Kill, ChestOpening, Thieving, Craft, DungeonCompletion }

    internal static string DependencyKey(string objectiveId, string path) => $"{objectiveId}/upgrade/{path}";


    internal static void RenderAcquisition(Unit unit, Action clear, Action craft, Action loot)
    {
        clear();
        if (unit == Unit.Craft)
            craft();
        else
            loot();
    }
    internal readonly record struct Roll(double Activation, long MatchingWeight, long TotalWeight, bool QuantityVerified);
    internal readonly record struct Choice(string Id, Unit Unit, decimal? Probability, bool Unlocked);

    internal static decimal? Probability(bool guaranteed, IEnumerable<Roll> rolls)
    {
        if (guaranteed)
            return 1;

        decimal? single = null;
        var ambiguous = false;
        foreach (var roll in rolls)
        {
            if (roll.MatchingWeight == 0 || roll.Activation == 0)
                continue;
            if (roll is not { Activation: > 0 and <= 1, MatchingWeight: > 0 } ||
                roll.MatchingWeight > roll.TotalWeight || !roll.QuantityVerified)
            {
                ambiguous = true;
                continue;
            }
            var chance = (decimal)roll.Activation * roll.MatchingWeight / roll.TotalWeight;
            if (chance == 1)
                return 1;
            // Without confirmed joint roll semantics, multiple contributing tables have no combined base odds.
            ambiguous |= single is not null;
            single = chance;
        }
        return ambiguous ? null : single;
    }

    internal static bool IsUnlocked(bool sourceRequirementsMet, bool openingRequirementsMet, bool isChest, long? chestStock) =>
        openingRequirementsMet && (sourceRequirementsMet || isChest && chestStock > 0);

    internal static int Select(IReadOnlyList<Choice> choices, string? retainedId)
    {
        var fallback = -1;
        var best = -1;
        var craft = -1;
        for (var index = 0; index < choices.Count; index++)
        {
            var choice = choices[index];
            if (choice.Id == retainedId)
                return index;
            if (!choice.Unlocked)
                continue;
            if (fallback < 0)
                fallback = index;
            if (choice.Unit == Unit.Craft && craft < 0)
                craft = index;
            if (choice.Unit is Unit.Kill or Unit.ChestOpening && choice.Probability.HasValue && (best < 0 ||
                choice.Unit == choices[best].Unit && choice.Probability > choices[best].Probability))
                best = index;
        }
        if (craft >= 0)
            return craft;
        if (fallback >= 0 && choices[fallback].Unit == Unit.Thieving)
            return fallback;
        return best >= 0 ? best : fallback >= 0 ? fallback : choices.Count == 0 ? -1 : 0;
    }
}
