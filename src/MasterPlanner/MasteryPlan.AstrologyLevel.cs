// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.Experience;
using GamesByMalcs.Melvor2.Components.MasteryGuild;
using GamesByMalcs.Melvor2.Components.Toolbelt;
using GamesByMalcs.Melvor2.Conditions;
using GamesByMalcs.Melvor2.Core;
using GamesByMalcs.Melvor2.Entities.Astrology;
using MasterPlanner.Core;
using MasterPlanner.GameIntegration;

namespace MasterPlanner;

internal sealed partial class MasteryPlan
{
    private static Objective? ReadAstrologyLevelObjective(ActiveMasteryGuildTask task)
    {
        if (task.Task is not { Goal: null, TriggerGoal: null } definition ||
            task.ConditionGoal is not LevelCondition { Component.Entity: AstrologyEntity skill } condition ||
            !ReferenceEquals(condition.Component, skill.Experience) ||
            condition.Level is not (10 or 30 or 60 or 80 or 92 or 99) ||
            !skill.MasteryGuild.ActiveTasks.TryGetValue(definition, out var assigned) || !ReferenceEquals(task, assigned))
            return null;
        return new($"Reach Astrology Level {condition.Level}", AstrologyLevel: condition.Level);
    }

    private void RefreshAstrologyLevel(Game game, ActiveMasteryGuildTask task, int targetLevel, ProductionPlanView view)
    {
        if (task.ConditionGoal is not LevelCondition { Component.Entity: AstrologyEntity skill } ||
            skill.Experience.Table is not { } table)
            return;

        var experience = skill.Experience;
        var potion = EffectiveArtisanRecipeReader.ReadConsumableSlots(skill.Toolbelt)
            .FirstOrDefault(slot => slot.Quantity > 0 && slot.Equipped?.Item.Id == "MelvorBase:SuperAstrologyPotionP2B");
        var preservation = (potion as ActiveToolbeltSlot)?.Stats?.PreservationChance?.Total?.Value;
        var potionName = potion?.Equipped?.Item.DisplayName.GetPluralText(1);
        var methods = new List<AstrologyLevelForecast.Method>();
        var names = new Dictionary<string, string>();
        var incomplete = false;
        foreach (var (definition, active) in skill.Action.ActiveConstellations)
        {
            ConditionGroup?[] groups = [definition.Requirements, definition.SecondaryRequirements, definition.DisplayRequirements];
            if (ArtisanRecipeReader.HasQuestRequirements(groups))
                continue;
            var gates = groups.OfType<ConditionGroup>().Where(group => !group.AreMet).Select(group =>
                Progression.UnlockXp(group.Conditions.Select(condition => new ProgressionGate(condition.IsOr, condition.IsMet,
                    condition is LevelCondition level && ReferenceEquals(level.Component, experience) && level.Level <= experience.LevelCap
                        ? table.GetXpForLevel(level.Level) : null)).ToArray())).ToArray();
            if (gates.Any(gate => gate is null))
                continue;
            var unlockXp = gates.Length == 0 ? 0 : gates.Max()!.Value;
            if (active.Stats.Experience?.XpToAdd?.Value is not (> 0 and < double.PositiveInfinity and var xp) ||
                active.Stats.Interval?.Value is not { } effective || StudyTicks(effective) is not { } boostedTicks)
            {
                incomplete = true;
                continue;
            }

            var ordinaryTicks = boostedTicks;
            if (potion?.Equipped?.Item is { } item)
            {
                var percent = active.Stats.PercentInterval;
                if (percent?.Sources?.Value is not { } sources || percent.Total?.Value is not { } total ||
                    active.Stats.FlatInterval?.Total?.Value is not { } flat ||
                    Math.Abs(total - sources.Sum(source => source.Value)) > 1e-8 ||
                    Math.Floor((definition.BaseInterval + flat) * (1 + total)) != effective ||
                    StudyTicks(Math.Floor((definition.BaseInterval + flat) *
                        (1 + total - sources.Where(source => ReferenceEquals(source.Source, item)).Sum(source => source.Value))))
                        is not { } withoutPotion)
                {
                    incomplete = true;
                    continue;
                }
                ordinaryTicks = withoutPotion;
                if (preservation is not (>= 0 and <= 1))
                {
                    boostedTicks = ordinaryTicks;
                    incomplete = true;
                }
            }
            methods.Add(new(definition.Id, unlockXp, xp, ordinaryTicks, boostedTicks));
            names.Add(definition.Id, definition.DisplayName.Text);
        }

        var route = targetLevel <= experience.LevelCap
            ? AstrologyLevelForecast.Calculate(methods, experience.Xp, table.GetXpForLevel(targetLevel),
                table.GetXpForLevel(experience.LevelCap), Constants.TickInterval, potion?.Quantity ?? 0, preservation is >= 0 and <= 1 ? preservation.Value : 0)
            : null;
        var rows = new List<ProductionPlanLabels.LevelRouteRow>();
        if (route is not null)
        {
            var stages = new List<AstrologyLevelForecast.Stage>();
            foreach (var stage in route.Stages)
            {
                if (stages.Count > 0 && stages[^1] is var prior && prior.Study.ActivityId == stage.Study.ActivityId &&
                    prior.Boosted == stage.Boosted)
                    stages[^1] = prior with { Study = prior.Study with { EndXp = stage.Study.EndXp,
                        Actions = prior.Study.Actions + stage.Study.Actions }, Ticks = prior.Ticks + stage.Ticks };
                else
                    stages.Add(stage);
            }
            foreach (var stage in stages)
            {
                var method = names[stage.Study.ActivityId];
                if (stage.Boosted && potionName is not null)
                    method = $"{method} Â· {potionName}";
                rows.Add(new(ProductionPlanLabels.LevelRouteRange(table.GetLevelFromXp(stage.Study.StartXp),
                    Math.Min(targetLevel, table.GetLevelFromXp(stage.Study.EndXp))),
                    method, stage.Study.Actions) { Duration = TimeSpan.FromMilliseconds(stage.Ticks * Constants.TickInterval) });
            }
        }
        view.RenderAstrologyLevelRoute(game, skill.DisplayName.Text, skill.Icon,
            $"Current level {experience.Level:N0} / {targetLevel:N0}", route?.Duration, rows, incomplete);
        _window?.ShowContent();

        static int? StudyTicks(double milliseconds)
        {
            var ticks = Math.Round(milliseconds / Constants.TickInterval);
            return milliseconds >= Constants.TickInterval && ticks is >= 1 and <= int.MaxValue ? (int)ticks : null;
        }
    }
}
