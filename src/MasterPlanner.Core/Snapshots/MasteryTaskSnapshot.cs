// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Collections.Generic;

namespace MasterPlanner.Core;

public sealed record MasteryTaskSnapshot(
    string SkillId,
    string SkillName,
    string? CategoryId,
    string? CategoryName,
    string TaskId,
    string? CustomDescription,
    IReadOnlyList<MasteryObjectiveSnapshot> Objectives,
    bool IsComplete,
    int? CategoryBasePoints);

public enum MasteryObjectiveKind { Counted, Condition, Trigger }

public enum MasteryTargetKind { Item, Recipe, RecipeCategory, RecipeSubcategory, RecipeGoalCategory }

public sealed record MasteryTarget(MasteryTargetKind Kind, string Id);

public sealed record MasteryItemStatistic(string? StatisticId, string? SourceEntityId, bool IsItemGained);

public sealed record MasteryObjectiveSnapshot(
    MasteryObjectiveKind Kind,
    string Type,
    string? Description,
    IReadOnlyList<MasteryTarget>? Targets,
    double? CurrentProgress,
    double? RequiredProgress,
    double? ConditionProgressFraction,
    bool? TriggerMet,
    MasteryItemStatistic? ItemStatistic = null);
