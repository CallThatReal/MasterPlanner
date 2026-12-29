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
using GamesByMalcs.Melvor2.Data.Items;
using GamesByMalcs.Melvor2.Entities.Astrology;
using MasterPlanner.Core;
using MasterPlanner.GameIntegration;
using MelvorModLoader;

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

    private Action? _stopAstrology;
    private void StopAstrologyForecast() => _stopAstrology?.Invoke();

    private void RefreshAstrologyLevel(Game game, ActiveMasteryGuildTask task, int targetLevel, ProductionPlanView view)
    {
        if (task.ConditionGoal is not LevelCondition { Component.Entity: AstrologyEntity skill } ||
            skill.Experience.Table is not { } table)
            return;

        if (_stopAstrology is not null) return;
        var experience = skill.Experience;
        const string potionId = ProductionChainCalculator.AstrologyIntervalPotion;
        var slot = skill.Toolbelt.Config.ToolbeltSlots.Select(definition =>
            skill.Toolbelt.TryGetActiveSlot(definition, out var active) ? active : null)
            .OfType<ActiveToolbeltSlot>().FirstOrDefault(active =>
                active.Slot.FitsType.Id == "MelvorBase:AstrologyPotion" && active.Slot.UnlockRequirements?.AreMet != false);
        var equipped = slot?.Equipped?.Item.Id == potionId && slot.Quantity > 0 ? slot.Quantity : 0;
        var currentItem = equipped > 0 ? slot?.Equipped?.Item : null;
        var preservation = slot?.Stats?.PreservationChance?.Total?.Value;
        Item? candidate = null;
        double? bonus = null;
        if (slot is not null && game.Data.GetDataRegistryOutput<Item>()?.TryGetObjectById(potionId, out var item) == true &&
            item.Capabilities.TryGet<ToolbeltCapability>(out var gear) && gear.FitsInSlot == slot.Slot.FitsType &&
            gear.CanEquipQuantity && gear.Requirements?.AreMet != false &&
            gear.Bonuses is { Global.Count: 0, CombatEffect.Count: 0 } effects &&
            effects.Component.Where(effect => effect.Stat.Name == "PercentInterval").ToArray() is [var interval] &&
            interval.Value == -.03 && interval.Condition is null && interval.FromContext is null && interval.Scaling is null)
        {
            candidate = item;
            bonus = interval.Value;
        }
        var canOptimize = bonus.HasValue && preservation is >= 0 and <= 1;
        var potionName = (candidate ?? currentItem)?.DisplayName.GetPluralText(1);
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
            if (currentItem is not null || canOptimize)
            {
                var percent = active.Stats.PercentInterval;
                var sources = percent?.Sources?.Value;
                var attributed = currentItem is null ? 0 : sources?.Where(source =>
                    ReferenceEquals(source.Source, currentItem)).Sum(source => source.Value) ?? 0;
                if (percent?.Total?.Value is not { } total ||
                    active.Stats.FlatInterval?.Total?.Value is not { } flat ||
                    currentItem is not null && (sources is null || Math.Abs(total - sources.Sum(source => source.Value)) > 1e-8) ||
                    Math.Floor((definition.BaseInterval + flat) * (1 + total)) != effective ||
                    StudyTicks(Math.Floor((definition.BaseInterval + flat) *
                        (1 + total - attributed)))
                        is not { } withoutPotion)
                {
                    incomplete = true;
                    continue;
                }
                ordinaryTicks = withoutPotion;
                if (currentItem is null && bonus is { } delta)
                    boostedTicks = StudyTicks(Math.Floor((definition.BaseInterval + flat) * (1 + total + delta))) ?? ordinaryTicks;
                if (preservation is not (>= 0 and <= 1))
                {
                    boostedTicks = ordinaryTicks;
                    incomplete = true;
                }
            }
            methods.Add(new(definition.Id, unlockXp, xp, ordinaryTicks, boostedTicks));
            names.Add(definition.Id, definition.DisplayName.Text);
        }

        var current = experience.Xp;
        var levelCap = experience.LevelCap;
        var target = table.GetXpForLevel(Math.Min(targetLevel, levelCap));
        var cap = table.GetXpForLevel(levelCap);
        var tick = Constants.TickInterval;
        var route = targetLevel <= levelCap
            ? AstrologyLevelForecast.Calculate(methods, current, target, cap, tick, equipped, preservation ?? 0)
            : null;
        if (route is null || !canOptimize || incomplete || !methods.Any(method => method.BoostedTicks < method.StudyTicks))
        {
            Render(route);
            return;
        }

        var capture = ProductionPlanRequestReader.Capture(game,
            new(potionId, 1) { SourceSkillId = skill.Id }, model: view.Model).GetEnumerator();
        ProductionPlanRequest? request = null;
        OpeningRankingWork<ProductionPlanRequest, AstrologyLevelForecast.Route>? work = null;
        _stopAstrology = Stop;
        PlannerTree.ProcessFrame += Poll;
        view.SetFindingBestMethod(true);
        _window?.ShowContent(resultReady: false);

        void Poll()
        {
            try
            {
                if (_complete || GameAccess.IsComputingOffline || _window is not { Visible: true } ||
                    !ReferenceEquals(GameAccess.CurrentGame, game) || !game.IsSaveLoaded ||
                    _selection is not { } selection || !ReferenceEquals(selection.Task, task) ||
                    task.IsComplete || levelCap != experience.LevelCap)
                {
                    Stop();
                    return;
                }
                if (work is not null)
                {
                    if (!work.Task.IsCompleted) return;
                    var result = work.Task.GetAwaiter().GetResult();
                    Stop();
                    Render(result ?? route);
                    return;
                }
                if (experience.Xp != current || (slot?.Equipped?.Item.Id == potionId ? slot.Quantity : 0) != equipped)
                {
                    Stop();
                    RefreshPlan(game);
                    return;
                }
                var start = System.Diagnostics.Stopwatch.GetTimestamp();
                while (InRankingCaptureSlice(start))
                {
                    if (!capture.MoveNext())
                    {
                        if (request is null)
                        {
                            Stop();
                            Render(route);
                            return;
                        }
                        work = StartOpeningRanking(request, token => ProductionChainCalculator.OptimizeAstrologyLevel(
                            request, methods, current, target, cap, tick, equipped, preservation!.Value, token));
                        return;
                    }
                    request = capture.Current ?? request;
                }
            }
            catch (Exception ex)
            {
                Stop();
                ReportErrorOnce("astrology-forecast", "forecasting Astrology", ex);
                Render(route);
            }
        }

        void Stop()
        {
            _stopAstrology = null;
            PlannerTree.ProcessFrame -= Poll;
            capture.Dispose();
            if (work is { } pending)
            {
                pending.Cancellation.Cancel();
                _ = pending.Task.ContinueWith(completed =>
                {
                    _ = completed.Exception;
                    pending.Cancellation.Dispose();
                }, System.Threading.Tasks.TaskScheduler.Default);
            }
            view.SetFindingBestMethod(false);
        }

        void Render(AstrologyLevelForecast.Route? route)
        {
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
                        method = $"{method} · {potionName}";
                    rows.Add(new(ProductionPlanLabels.LevelRouteRange(table.GetLevelFromXp(stage.Study.StartXp),
                        Math.Min(targetLevel, table.GetLevelFromXp(stage.Study.EndXp))),
                        method, stage.Study.Actions) { Duration = TimeSpan.FromMilliseconds(stage.Ticks * Constants.TickInterval) });
                }
            }
            if (route?.Materials is { Count: > 0 } supplies)
                rows.Insert(0, new("Preparation", potionName ?? "Supplies", 0)
                { Duration = route.Preparation, ExpansionId = "AstrologyPreparation", Materials = supplies });
            view.RenderAstrologyLevelRoute(game, skill.DisplayName.Text, skill.Icon,
                $"Current level {experience.Level:N0} / {targetLevel:N0}", route?.Duration, rows, route?.Preparation);
            _window?.ShowContent();
        }

        static int? StudyTicks(double milliseconds)
        {
            var ticks = Math.Round(milliseconds / Constants.TickInterval);
            return milliseconds >= Constants.TickInterval && ticks is >= 1 and <= int.MaxValue ? (int)ticks : null;
        }
    }
}
