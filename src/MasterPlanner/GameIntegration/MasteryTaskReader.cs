// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.Actions;
using GamesByMalcs.Melvor2.Components.Actions.Conditions;
using GamesByMalcs.Melvor2.Components.ArtisanAction;
using GamesByMalcs.Melvor2.Components.MasteryGuild;
using GamesByMalcs.Melvor2.Components.Statistics;
using GamesByMalcs.Melvor2.Entities;
using GamesByMalcs.Melvor2.Entities.Bank.Triggers;
using MelvorModLoader;
using MasterPlanner.Core;

namespace MasterPlanner.GameIntegration;

internal static class MasteryTaskReader
{
    public static IReadOnlyList<MasteryTaskSnapshot>? Read(Game? game)
    {
        if (GameAccess.IsComputingOffline || game is not { IsSaveLoaded: true })
            return null;

        var tasks = new List<MasteryTaskSnapshot>();
        foreach (var entity in game.Entities.GetAllObjects())
        foreach (var guild in entity.Components.Values.OfType<MasteryGuildComponent>())
        foreach (var (task, active) in guild.ActiveTasks)
            tasks.Add(ReadTask(entity, task, active));

        return tasks.AsReadOnly();
    }

    private static MasteryTaskSnapshot ReadTask(GameEntity skill, MasteryGuildTask task, ActiveMasteryGuildTask active)
    {
        var category = task.Category ?? active.Category;
        var objectives = new List<MasteryObjectiveSnapshot>();

        if (((object?)task.Goal ?? active.ActiveGoal) is { } counted)
        {
            objectives.Add(new MasteryObjectiveSnapshot(MasteryObjectiveKind.Counted, counted.GetType().Name,
                active.ActiveGoal?.GetLocalDescription(), ReadTargets(counted),
                active.ActiveGoal?.CurrentProgress, active.ActiveGoal?.MaxProgress ?? task.Goal?.MaxProgress, null, null));
        }

        if (((object?)task.ConditionGoal ?? active.ConditionGoal) is { } condition)
        {
            objectives.Add(ReadCondition(task, active, condition));
        }

        if (((object?)task.TriggerGoal ?? active.TriggerGoal) is { } trigger)
        {
            objectives.Add(new MasteryObjectiveSnapshot(MasteryObjectiveKind.Trigger, trigger.GetType().Name,
                (active.TriggerGoal ?? task.TriggerGoal)?.GetLocalDescription(), ReadTargets(trigger), null, null,
                null, active.TriggerGoal is null ? null : active.TriggerGoalMet));
        }

        return new MasteryTaskSnapshot(skill.Id, skill.DisplayName.Text, category?.Id, category?.DisplayName.Text,
            task.Id, task.CustomDescription?.Text, objectives.AsReadOnly(), active.IsComplete, category?.BasePoints);
    }

    private static MasteryObjectiveSnapshot ReadCondition(MasteryGuildTask task, ActiveMasteryGuildTask active, object condition)
    {
        var description = (active.ConditionGoal ?? task.ConditionGoal)?.GetTaskDescription(centered: false, coloured: false);
        var fraction = active.ConditionGoal?.ProgressPercent;
        var liveStatisticCondition = active.ConditionGoal as ItemStatisticCondition;
        if ((liveStatisticCondition ?? condition as ItemStatisticCondition) is not { } itemCondition)
        {
            return new MasteryObjectiveSnapshot(MasteryObjectiveKind.Condition, condition.GetType().Name,
                description, ReadTargets(condition), null, null, fraction, null);
        }

        var item = itemCondition.Item;
        var statistic = itemCondition.Statistic;
        var itemGained = statistic as ItemGainedStatistic;
        var source = itemGained?.Component ?? statistic?.Component;
        double? current = liveStatisticCondition is not null && statistic is not null && item is not null
            ? statistic.GetValue(item)
            : null;
        return new MasteryObjectiveSnapshot(MasteryObjectiveKind.Condition, itemCondition.GetType().Name,
            description, ItemTarget(item?.Id), current, itemCondition.Value, fraction, null,
            new MasteryItemStatistic(statistic?.Id, source?.Entity?.Id, itemGained is not null));
    }

    private static IReadOnlyList<MasteryTarget>? ReadTargets(object objective) => objective switch
    {
        GainItemGoal goal => ItemTarget(goal.Item?.Id),
        GainItemValueGoal goal => ItemTarget(goal.Item?.Id),
        GainItemTrigger trigger => ItemTarget(trigger.Item?.Id),
        ItemsGainedTrigger trigger => ItemTarget(trigger.Item?.Id),
        PreserveItemGoal goal => ItemTarget(goal.Item?.Id),
        ItemOwnedCondition condition => ItemTarget(condition.Item?.Id),
        MaxItemOwnedCondition condition => ItemTarget(condition.Item?.Id),
        CreateRecipeGoal goal => RecipeTargets(goal.Recipe?.Id, goal.Category?.Id, goal.Subcategory?.Id),
        CompleteStepGoal goal => RecipeTargets(goal.Recipe?.Id, goal.Category?.Id, goal.Subcategory?.Id),
        CreateRecipeTrigger trigger => RecipeTargets(trigger.Recipe?.Id, trigger.Category?.Id, trigger.Subcategory?.Id),
        CreateRecipeGoalCategoryGoal goal => Target(MasteryTargetKind.RecipeGoalCategory, goal.GoalCategory?.Id),
        _ => null
    };

    private static IReadOnlyList<MasteryTarget> ItemTarget(string? id) => Target(MasteryTargetKind.Item, id);

    private static IReadOnlyList<MasteryTarget> Target(MasteryTargetKind kind, string? id) =>
        id is null ? Array.Empty<MasteryTarget>() : Array.AsReadOnly(new[] { new MasteryTarget(kind, id) });

    private static IReadOnlyList<MasteryTarget> RecipeTargets(string? recipeId, string? categoryId, string? subcategoryId)
    {
        var targets = new List<MasteryTarget>();
        if (recipeId is not null)
            targets.Add(new MasteryTarget(MasteryTargetKind.Recipe, recipeId));
        if (categoryId is not null)
            targets.Add(new MasteryTarget(MasteryTargetKind.RecipeCategory, categoryId));
        if (subcategoryId is not null)
            targets.Add(new MasteryTarget(MasteryTargetKind.RecipeSubcategory, subcategoryId));
        return targets.AsReadOnly();
    }
}
