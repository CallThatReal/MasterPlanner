// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2.Conditions;
using GamesByMalcs.Melvor2.Core;
using GamesByMalcs.Melvor2.Entities.Agility;
using GamesByMalcs.Melvor2.Entities.Quests;
using MasterPlanner.GameIntegration;
using MasterPlanner.Core;

namespace MasterPlanner;

internal static class AgilityCourseReader
{
    internal static int? FundedObstacle(AgilityEntity skill, ActiveAgilityCoursePath? path) =>
        skill.Action.IsStarted && path is { IsActive: true } && ReferenceEquals(skill.Action.CurrentPath, path) &&
        (uint)path.CurrentObstacleIndex < (uint)path.Obstacles.Count ? path.CurrentObstacleIndex : null;

    internal static double? ActiveAttemptRemainder(AgilityEntity skill, int? fundedObstacle) =>
        fundedObstacle.HasValue && skill.Action.ActionTimer is { IsRunning: true, TicksLeft: >= 0 } timer
            ? timer.TicksLeft * Constants.TickInterval : null;

    internal static bool IsQuestCourse(AgilityCourse course) =>
        Requirements(course).OfType<ConditionGroup>().Any(group => group.Conditions.Any(condition =>
            condition is QuestActiveStepCondition or QuestActiveTaskGoalCondition));

    internal static IEnumerable<AgilityCourse> TokenCourses(AgilityEntity skill, string itemId) =>
        skill.Config.Courses.Where(course => course.Location.Id == "MelvorBase:Arenas" && !IsQuestCourse(course) &&
            course.CompletionRewards?.Items.Any(item => item.Item.Id == itemId && item.Quantity > 0) == true);

    internal static IEnumerable<(AgilityCourse Course, AgilityCoursePath Path)> MarkPaths(AgilityEntity skill, string itemId) =>
        from course in skill.Config.Courses
        where !IsQuestCourse(course)
        from path in course.Paths
        where path.RandomObstacleProducts.Any(product => product.Item.Id == itemId && product.Quantity > 0 && product.Chance > 0)
        select (course, path);

    internal static GatheringActivitySnapshot? Read(AgilityEntity skill, string courseId, string? rewardItemId, string? pathId)
    {
        var course = skill.Config.Courses.FirstOrDefault(course => course.Id == courseId);
        if (course is null || IsQuestCourse(course))
            return null;

        var requirements = ArtisanRecipeReader.ReadRequirements(Requirements(course));
        skill.Action.Courses.TryGetValue(course, out var wrapper);
        var definition = pathId is null ? course.Paths.Count == 1 ? course.Paths[0] : null
            : course.Paths.FirstOrDefault(candidate => candidate.Id == pathId);
        var path = definition is not null && wrapper is not null &&
            wrapper.ActivePaths.TryGetValue(definition, out var activePath) ? activePath : null;
        AgilityEntryCost[] costs = course.EntryCost is { } cost
            ? [.. cost.Items.Select(item => new AgilityEntryCost(ProductionMaterialKind.Item, item.Item.Id, item.Quantity)),
                .. cost.Currencies.Select(currency => new AgilityEntryCost(ProductionMaterialKind.Currency,
                    currency.Currency.Id, currency.Quantity))]
            : [];
        var fundedObstacle = costs.Length > 0 ? FundedObstacle(skill, path) : null;
        var cycle = new AgilityCycle(path?.Obstacles.Select(obstacle =>
        {
            var stats = obstacle.Stats;
            var success = stats is null ? (double?)null : obstacle.GetSuccessChance();
            return new AgilityObstacleStep(stats?.Interval?.Value, success,
                FishingBaitReader.Total(stats?.RepeatFailedObstacleChance), FishingBaitReader.Total(stats?.SkipObstacleChance),
                success != 1 && (stats?.Damage?.Value ?? obstacle.Obstacle.Damage) > 0 &&
                    FishingBaitReader.Total(stats?.AvoidDamageChance) != 1,
                obstacle.ShortcutCreated);
        }).ToArray() ?? [], costs, FishingBaitReader.Total(path?.Stats?.EntryCostPreservationChance))
        {
            UseDestinationSkip = true, TickInterval = Constants.TickInterval,
            ActiveObstacleIndex = fundedObstacle,
            ActiveAttemptRemainingMilliseconds = ActiveAttemptRemainder(skill, fundedObstacle)
        };
        if (rewardItemId is not null && pathId is not null)
        {
            var rows = path?.Stats?.ObstacleRewards?.Values.Select(node => node.Value)
                .Where(row => row?.Item.Id == rewardItemId).Take(2).ToArray();
            var reward = rows is [{ } single] ? single : null;
            var baseRows = definition?.RandomObstacleProducts.Where(row => row.Item.Id == rewardItemId).Take(2).ToArray();
            var jumping = skill.Techniques.ActiveTechniques.Values.FirstOrDefault(technique =>
                technique.Technique.Id == "MelvorBase:Jumping");
            cycle = cycle with
            {
                ObstacleReward = new(reward?.Chance, FishingBaitReader.Total(path?.Stats?.DoublingChance),
                    FishingBaitReader.Total(path?.Stats?.KeepObstacleRewardOnFail)),
                Obstacles = path is null ? cycle.Obstacles : cycle.Obstacles.Zip(path.Obstacles, (step, obstacle) => step with
                {
                    MarkQuantity = baseRows is [var baseReward]
                        ? ReadMarkQuantity(obstacle, jumping, path.Stats, rewardItemId, baseReward.Quantity, reward?.Quantity)
                        : null
                }).ToArray()
            };
        }
        else if (rewardItemId is not null)
        {
            // GrantCompletionRewards adds the effective path row as-is. Only obstacle drops roll doubling.
            var baseRows = course.CompletionRewards?.Items.Where(row => row.Item.Id == rewardItemId).Take(2).ToArray();
            var effectiveRows = path?.Stats?.ItemRewards?.Values.Select(node => node.Value)
                .Where(row => row?.Item.Id == rewardItemId).Take(2).ToArray();
            cycle = cycle with
            {
                CompletionReward = new(baseRows is [var baseRow] ? baseRow.Quantity : 0,
                    effectiveRows is [{ } effectiveRow] ? effectiveRow.Quantity : null)
            };
        }
        return new(pathId ?? course.Id, rewardItemId ?? "", requirements?.AreMet != false, null, null, null, null, cycle)
        {
            Identity = new(skill.Id, "Agility", course.DisplayName.Text),
            HasLiveWrapper = path is not null,
            IsObjectiveOnly = true,
            Prerequisites = requirements?.GetUnmetConditions().ToArray() ?? []
        };
    }

    private static long? ReadMarkQuantity(ActiveAgilityObstacle obstacle, ActiveAgilityTechnique? jumping,
        AgilityActionStats? pathStats, string itemId, long baseQuantity, long? pathQuantity)
    {
        var stats = obstacle.Stats;
        var rows = stats?.ObstacleRewards?.Values.Select(node => node.Value)
            .Where(row => row?.Item.Id == itemId).Take(2).ToArray();
        if (rows is { Length: > 1 })
            return null;
        var nativeQuantity = rows is [{ } reward] ? (long?)reward.Quantity : null;
        var difficulty = stats?.ObstacleDifficulty?.Value;
        var level = jumping?.Experience?.Level;
        double? bonus = null;
        var flat = FishingBaitReader.Total(pathStats?.FlatObstacleRewardQuantity);
        var sources = pathStats?.FlatObstacleRewardQuantity?.Sources?.Value;
        double? applied = flat == 0 && sources is null ? 0 : null;
        if (jumping is not null && (nativeQuantity is null || nativeQuantity == pathQuantity))
        {
            obstacle.TechniqueModifiers.TryGetValue(jumping, out var activeModifiers);
            var modifiers = activeModifiers ?? (stats?.ObstacleDifficultyRuntimeObject?.Value is { } context
                ? jumping.Technique.DifficultyMetBonuses?.CreateModifiers(context) : null);
            var contributions = modifiers?.Component.Where(value => value.Stat.Name == "FlatObstacleRewardQuantity").ToArray();
            if (contributions is [{ Condition: null, Scaling: null, FromContext: null } contribution])
            {
                bonus = contribution.Value;
                if (sources is not null)
                    applied = sources.Where(entry => ReferenceEquals(entry.Source, jumping) ||
                        ReferenceEquals(entry.BaseValue, contribution)).Sum(entry => entry.Value);
            }
        }
        return AgilityCourseCalculator.ResolveMarkQuantity(baseQuantity, pathQuantity, nativeQuantity, level, difficulty,
            bonus, applied, flat,
            FishingBaitReader.Total(pathStats?.PercentObstacleRewardQuantity));
    }

    private static ConditionGroup?[] Requirements(AgilityCourse course) => [course.Requirements, course.DisplayRequirements];
}
