// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.MasteryGuild;
using GamesByMalcs.Melvor2.Conditions;
using GamesByMalcs.Melvor2.Components.Experience;
using GamesByMalcs.Melvor2.Entities.Thieving;
using MasterPlanner.Core;

namespace MasterPlanner;

internal sealed partial class MasteryPlan
{
    private static Objective? ReadThievingLevelObjective(ActiveMasteryGuildTask task)
    {
        if (task.Task is not { Goal: null, TriggerGoal: null } definition ||
            task.ConditionGoal is not LevelCondition { Component.Entity: ThievingEntity skill } condition ||
            !ReferenceEquals(condition.Component, skill.Experience) ||
            condition.Level is not (10 or 30 or 60 or 80 or 92 or 99) ||
            !skill.MasteryGuild.ActiveTasks.TryGetValue(definition, out var assigned) || !ReferenceEquals(task, assigned))
            return null;
        return new($"Reach Thieving Level {condition.Level}", ThievingLevel: condition.Level);
    }

    private void RefreshThievingLevel(Game game, ActiveMasteryGuildTask task, int target, ProductionPlanView view)
    {
        if (task.ConditionGoal is not LevelCondition { Component.Entity: ThievingEntity skill } ||
            skill.Experience.Table is not { } table)
            return;
        var level = skill.Experience.Level;
        var methods = new List<ThievingTraining.Method>();
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        if (target <= skill.Experience.LevelCap)
            foreach (var recipe in ThievingReader.Eligible(skill.Action))
            {
                if (ThievingReader.UnlockLevel(skill, recipe, target) is not { } unlock || unlock >= target ||
                    ThievingReader.ReadTraining(skill, recipe, unlock, target - 1, gold: false) is not { } method)
                    continue;
                methods.Add(method);
                names.Add(recipe.Id, recipe.DisplayName.Text);
            }

        var food = ThievingReader.ReadFood(skill);
        var stages = ThievingTraining.Level(methods, level, target, skill.Experience.Xp,
            Enumerable.Range(1, Math.Max(1, target)).Select(table.GetXpForLevel).Prepend(0d).ToArray(),
            food);
        var grouped = new List<(string Id, int First, int Last, double XP, double Successes, double Attempts, double Time, IReadOnlyList<ProductionChainNode> Materials, IReadOnlyList<string> Depleted)>();
        foreach (var stage in stages)
        {
            var successes = stage.Attempts * stage.Rates.Success;
            var xp = successes * stage.Rates.Xp;
            if (grouped.Count > 0 && grouped[^1] is var previous && previous.Id == stage.Method.Id && previous.Depleted.Count == 0)
                grouped[^1] = (previous.Id, previous.First, stage.EndLevel, previous.XP + xp,
                    previous.Successes + successes, previous.Attempts + stage.Attempts, previous.Time + stage.Milliseconds, [.. previous.Materials, .. stage.Materials], stage.Depleted);
            else
                grouped.Add((stage.Method.Id, stage.Level, stage.EndLevel, xp, successes, stage.Attempts, stage.Milliseconds, stage.Materials, stage.Depleted));
        }
        var rows = grouped.Select(stage => new ProductionPlanLabels.LevelRouteRow(
            ProductionPlanLabels.LevelRouteRange(stage.First, stage.Last),
            $"{names[stage.Id]}\n{stage.XP * 3_600_000 / stage.Time:N0} XP/h · {stage.Successes / stage.Attempts:P1} success · " +
                $"{(stage.Attempts - stage.Successes) * 3_600_000 / stage.Time:N0} failures/h", stage.Attempts)
            {
                Duration = TimeSpan.FromMilliseconds(stage.Time), ExpansionId = stage.Id,
                Materials = stage.Materials,
                Detail = stage.Depleted.Count == 0 ? null :
                    $"{string.Join(", ", stage.Depleted.Select(ItemName))} runs out. The route is reevaluated."
            }).ToArray();
        view.RenderThievingLevelRoute(game, skill, target, rows, stages.Sum(stage => stage.Milliseconds),
            food, stages.Sum(stage => stage.FoodUsed), stages.Any(stage => stage.Depleted.Contains(food.Id)),
            stages.Any(stage => stage.Lethal));
        _window?.ShowContent();

        string ItemName(string id) =>
            game.Data.GetDataRegistryOutput<GamesByMalcs.Melvor2.Data.Items.Item>()?.TryGetObjectById(id, out var item) == true
                ? item.DisplayName.GetPluralText(1) : id;
    }
}
