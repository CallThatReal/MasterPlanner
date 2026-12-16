// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2.Components.Experience;
using GamesByMalcs.Melvor2.Conditions;
using GamesByMalcs.Melvor2.Core;
using GamesByMalcs.Melvor2.Entities.Agility;
using GamesByMalcs.Melvor2.Stats.Nodes;
using MelvorModLoader;
using MasterPlanner.GameIntegration;
using MasterPlanner.Core;

namespace MasterPlanner;

internal static class AgilityProgressionReader
{
    internal const string ArenaTicketId = "MelvorBase:ArenaEntryTicket";
    internal static bool IsOverallCourse(AgilityCourse course, bool includeArenas) =>
        IsFree(course) ? course.GivesTechniqueXP || course.Location.Id is "MelvorBase:NightSprints" or "MelvorBase:UniqueTrails"
            : includeArenas && ReadArenaCost(course) is not null;

    internal static bool IsFree(AgilityCourse course) =>
        course.EntryCost is not { } cost || !cost.Items.Any() && !cost.Currencies.Any();

    private static AgilityEntryCost? ReadArenaCost(AgilityCourse course) =>
        course.Location.Id == "MelvorBase:Arenas" && course.EntryCost is { } cost && !cost.Currencies.Any() &&
        cost.Items.Take(2).ToArray() is [{ Item.Id: ArenaTicketId, Quantity: > 0 } ticket]
            ? new(ProductionMaterialKind.Item, ArenaTicketId, ticket.Quantity) : null;

    internal sealed record ProgressionBasis(ActiveAgilityTechnique[] Techniques, AgilityProgressionTrack[] Tracks);

    internal static ProgressionBasis? ReadBasis(AgilityEntity skill)
    {
        var techniques = skill.Techniques.ActiveTechniques.Values.ToArray();
        if (techniques.Length != 5 || techniques.Select(technique => technique.Technique.Id).Distinct().Count() != techniques.Length ||
            skill.Experience is not { } experience ||
            Track(skill.Id, experience.Xp, experience.Level, experience.LevelCap, experience.Table, []) is not { } overall)
            return null;
        var tracks = new List<AgilityProgressionTrack> { overall };
        foreach (var technique in techniques)
        {
            if (technique.Experience is not { } xp || Track(technique.Technique.Id, xp.Xp, xp.Level, xp.LevelCap, xp.Table,
                ReadGates(technique.Technique.UnlockRequirements, skill)) is not { } track)
                return null;
            tracks.Add(track);
        }
        return new(techniques, tracks.ToArray());
    }

    internal static IReadOnlyList<AgilityProgressionPath> ReadCandidates(AgilityEntity skill, ProgressionBasis basis,
        bool overall, bool includeArenas)
    {
        if (GameAccess.IsComputingOffline)
            return [];
        return skill.Action.Courses.Values
            .Where(course => !overall || IsOverallCourse(course.Course, includeArenas))
            .SelectMany(course => course.ActivePaths.Values)
            .Select(path => Read(skill, path, basis, includeArenas).Path)
            .OfType<AgilityProgressionPath>()
            .OrderBy(path => path.Id, StringComparer.Ordinal)
            .ToArray();
    }

    internal static (AgilityProgressionPath? Path, string? Limitation) Read(AgilityEntity skill, ActiveAgilityCoursePath path,
        ProgressionBasis basis, bool includeArenas)
    {
        if (GameAccess.IsComputingOffline || !ReferenceEquals(path.Component, skill.Action) ||
            AgilityCourseReader.IsQuestCourse(path.Course.Course))
            return (null, "The selected Agility path is unavailable.");
        if (path.Stats?.Experience?.XpToAdd?.Value is not { } overallAward)
            return (null, "The native overall Agility XP award is unavailable.");

        var course = path.Course.Course;
        var arenaCost = includeArenas ? ReadArenaCost(course) : null;
        if (arenaCost is null && !IsFree(course))
            return (null, "Agility progression with paid entry supplies is unavailable.");
        var preservation = arenaCost is null ? null : FishingBaitReader.Total(path.Stats?.EntryCostPreservationChance);
        var techniqueAwards = course.GivesTechniqueXP ? path.GetTechniqueExperience() : [];
        if (course.GivesTechniqueXP && path.Obstacles.Any(obstacle =>
            obstacle.Obstacle.Technique is { } definition && !techniqueAwards.Keys.Any(key => key.Technique.Id == definition.Id)))
            return (null, "A technique used by this path has no native completion award.");
        var tracks = new AgilityProgressionTrack[basis.Tracks.Length];
        tracks[0] = basis.Tracks[0] with { Award = overallAward };
        for (var i = 0; i < basis.Techniques.Length; i++)
        {
            var technique = basis.Techniques[i];
            tracks[i + 1] = basis.Tracks[i + 1] with
            {
                Award = technique.Experience.DisableXpGain ? 0 : techniqueAwards.GetValueOrDefault(technique)
            };
        }
        var obstacles = new List<AgilityProgressionObstacle>();
        foreach (var obstacle in path.Obstacles)
        {
            if (ReadObstacle(obstacle, basis.Techniques) is not { } snapshot)
                return (null, "A native Agility obstacle or technique modifier could not be attributed.");
            obstacles.Add(snapshot);
        }
        var fundedObstacle = arenaCost is not null ? AgilityCourseReader.FundedObstacle(skill, path) : null;
        return (new(path.Path.Id, Array.AsReadOnly(tracks), obstacles.AsReadOnly(),
            [ReadGates(course.Requirements, skill), ReadGates(course.DisplayRequirements, skill)])
        {
            ArenaEntry = arenaCost is null ? null : new(arenaCost, preservation), UseDestinationSkip = true,
            TickInterval = Constants.TickInterval,
            ActiveObstacleIndex = fundedObstacle,
            ActiveAttemptRemainingMilliseconds = AgilityCourseReader.ActiveAttemptRemainder(skill, fundedObstacle)
        }, null);
    }

    private static AgilityProgressionTrack? Track(string id, double xp, int level, int cap, IExperienceTable? table,
        IReadOnlyList<AgilityProgressionGate> unlock)
    {
        if (table is null || level < 1 || cap < level || cap - (long)level > 256 || !double.IsFinite(xp) ||
            Math.Min(cap, table.GetLevelFromXp(xp)) != level)
            return null;
        var thresholds = Enumerable.Range(0, cap - level).Select(index => table.GetXpForLevel(level + index + 1)).ToArray();
        return new(id, xp, level, cap, thresholds, 0, unlock);
    }

    private static IReadOnlyList<AgilityProgressionGate> ReadGates(ConditionGroup? group, AgilityEntity skill) =>
        group?.Conditions.Select(condition => condition switch
        {
            LevelCondition level when ReferenceEquals(level.Component, skill.Experience) =>
                new AgilityProgressionGate(level.IsOr, level.IsMet, skill.Id, level.Level),
            AgilityTechniqueLevelCondition level when ReferenceEquals(level.Component, skill.Techniques) =>
                new AgilityProgressionGate(level.IsOr, level.IsMet, level.Technique.Id, level.Level),
            _ => new AgilityProgressionGate(condition.IsOr, condition.IsMet)
        }).ToArray() ?? [];

    private static AgilityProgressionObstacle? ReadObstacle(ActiveAgilityObstacle obstacle, ActiveAgilityTechnique[] techniques)
    {
        if (obstacle.Stats is not { } stats || stats.ObstacleDifficulty?.Value is not { } difficulty ||
            stats.ObstacleDifficultyRuntimeObject?.Value is not { } context ||
            FishingBaitReader.Total(stats.RepeatFailedObstacleChance) is not { } retry ||
            FishingBaitReader.Total(stats.SkipObstacleChance) is not { } skip ||
            FishingBaitReader.Total(stats.PercentInterval) is not { } intervalPercent ||
            FishingBaitReader.Total(stats.FlatInterval) is not { } flatInterval ||
            retry is not (>= 0 and <= 1) || skip is not (>= 0 and <= 1))
            return null;
        var nativeRetry = retry;
        var nativeSkip = skip;
        var isTrap = obstacle.Obstacle.IsTrap;
        var trap = isTrap ? FishingBaitReader.Total(stats.FlatTrapSuccessChance) : null;
        if (isTrap && trap is null)
            return null;
        var bonuses = new List<AgilityTechniqueTiming>();
        foreach (var technique in techniques)
        {
            obstacle.TechniqueModifiers.TryGetValue(technique, out var active);
            var definition = active ?? technique.Technique.DifficultyMetBonuses?.CreateModifiers(context);
            if (definition is null || definition.Component.Count != 1 || definition.Global.Count != 0 || definition.CombatEffect.Count != 0)
                return null;
            foreach (var contribution in definition.Component)
            {
                if (contribution.Stat.Name == "FlatObstacleRewardQuantity" ||
                    !isTrap && contribution.Stat.Name == "FlatTrapSuccessChance")
                    continue;
                if (contribution.Condition is not null || contribution.Scaling is not null || contribution.FromContext is not null ||
                    !double.IsFinite(contribution.Value) ||
                    !AgilityActionStats.ModifiableStats.TryGetValue(contribution.Stat.Name, out var registered) ||
                    registered.StatsClassId != contribution.Stat.StatsClassId)
                    return null;
                var (modifier, node) = contribution.Stat.Name switch
                {
                    "RepeatFailedObstacleChance" => (AgilityTimingModifier.Retry, stats.RepeatFailedObstacleChance),
                    "SkipObstacleChance" => (AgilityTimingModifier.Skip, stats.SkipObstacleChance),
                    "FlatTrapSuccessChance" => (AgilityTimingModifier.TrapSuccess, stats.FlatTrapSuccessChance),
                    "PercentInterval" => (AgilityTimingModifier.Interval, stats.PercentInterval),
                    _ => (default, null)
                };
                if (node?.Sources?.Value is not { } sources || technique.Experience is not { } xp)
                    return null;
                var applied = sources.Where(entry => ReferenceEquals(entry.BaseValue, contribution) ||
                    ReferenceEquals(entry.Source, technique)).Sum(entry => entry.Value);
                var eligible = technique.Technique.UnlockRequirements?.AreMet != false && xp.Level >= difficulty;
                if (Math.Abs(applied - (eligible ? contribution.Value : 0)) > 1e-8)
                    return null;
                switch (modifier)
                {
                    case AgilityTimingModifier.Retry: retry -= applied; break;
                    case AgilityTimingModifier.Skip: skip -= applied; break;
                    case AgilityTimingModifier.TrapSuccess: trap -= applied; break;
                    case AgilityTimingModifier.Interval: intervalPercent -= applied; break;
                }
                bonuses.Add(new(technique.Technique.Id, modifier, contribution.Value));
            }
        }
        var success = obstacle.GetSuccessChance();
        var native = new AgilityObstacleStep(stats.Interval?.Value, success, nativeRetry, nativeSkip,
            success != 1 && (stats.Damage?.Value ?? obstacle.Obstacle.Damage) > 0 &&
                FishingBaitReader.Total(stats.AvoidDamageChance) != 1, obstacle.ShortcutCreated);
        return new(native, obstacle.Obstacle.Technique?.Id, difficulty, obstacle.Obstacle.BaseInterval,
            retry, skip, obstacle.Component.BaseTrapSuccessChance + trap, obstacle.Component.TrapSuccessChanceCap,
            intervalPercent, bonuses.AsReadOnly(), flatInterval);
    }
}
