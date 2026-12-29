// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.Experience;
using GamesByMalcs.Melvor2.Components.MasteryGuild;
using GamesByMalcs.Melvor2.Conditions;
using GamesByMalcs.Melvor2.Entities.Hunting;
using MasterPlanner.Core;
using MasterPlanner.GameIntegration;
using MelvorModLoader;

namespace MasterPlanner;

internal sealed partial class MasteryPlan
{
    private sealed class HuntingLevelRequest(Game game, ActiveMasteryGuildTask task, HuntingEntity skill, int target, bool banked,
        CalculationModel model)
    {
        public double Xp { get; } = skill.Experience.Xp;
        public int Level { get; } = skill.Experience.Level;
        public int Cap { get; } = skill.Experience.LevelCap;
        public bool Banked { get; } = banked;
        public CalculationModel Model { get; } = model;
        public Game Game { get; } = game;
        public ActiveMasteryGuildTask Task { get; } = task;
        public HuntingEntity Skill { get; } = skill;
        public int Target { get; } = target;
        public List<ProductionChainCalculator.HuntingLevelMethod> Methods { get; } = [];
        public IEnumerator<ProductionChainCalculator.HuntingLevelMethod?>? MethodsCapture { get; set; }
        public IEnumerator<ProductionPlanRequest?>? SupplyCapture { get; set; }
        public bool StartedSupplyCapture { get; set; }
        public ProductionPlanRequest? Supplies { get; set; }
    }

    private HuntingLevelRequest? _huntingLevel;
    private OpeningRankingWork<HuntingLevelRequest, ProductionChainCalculator.HuntingLevelPlan>? _huntingLevelWork;

    private static Objective? ReadHuntingLevelObjective(ActiveMasteryGuildTask task)
    {
        if (task.Task is not { Goal: null, TriggerGoal: null } definition ||
            task.ConditionGoal is not LevelCondition { Component.Entity: HuntingEntity skill, Level: 10 or 30 or 60 or 80 or 92 or 99 } goal ||
            !ReferenceEquals(goal.Component, skill.Experience) ||
            !skill.MasteryGuild.ActiveTasks.TryGetValue(definition, out var active) || !ReferenceEquals(active, task))
            return null;
        return new($"Reach Hunting Level {goal.Level}", HuntingLevel: goal.Level);
    }

    private void RefreshHuntingLevel(Game game, ActiveMasteryGuildTask task, int target)
    {
        if (_huntingLevel is not null || _huntingLevelWork is not null ||
            task.ConditionGoal is not LevelCondition { Component.Entity: HuntingEntity skill } ||
            _productionView is not { } view)
            return;
        if (target > skill.Experience.LevelCap)
        {
            _window?.SetDetails("Target level exceeds the current Hunting level cap.");
            return;
        }
        var request = new HuntingLevelRequest(game, task, skill, target, _recipeSelection.UseBankedMaterials, view.Model);
        request.MethodsCapture = CaptureHuntingLevelMethods(request).GetEnumerator();
        _huntingLevel = request;
        if (_lastInputs is null)
            view.SetFindingBestMethod(true);
        _window?.ShowContent(resultReady: false);
        PlannerTree.ProcessFrame += PollHuntingLevel;
    }

    private IEnumerable<ProductionChainCalculator.HuntingLevelMethod?> CaptureHuntingLevelMethods(HuntingLevelRequest request)
    {
        var skill = request.Skill;
        foreach (var activity in GatheringSourceReader.ReadHuntingObjectives(request.Game))
        {
            yield return null;
            var wrapper = skill.Action.Animals.Values.FirstOrDefault(row => row.Animal.Id == activity.ActivityId);
            if (wrapper is null || wrapper.Stats.Experience?.XpToAdd?.Value is not (> 0 and < double.PositiveInfinity and var award))
                continue;
            var animal = wrapper.Animal;
            var location = wrapper.Location?.Location ?? animal.Location;
            ConditionGroup?[] access = [animal.Requirements, animal.DisplayRequirements,
                location?.Requirements, location?.DisplayRequirements];
            foreach (var trap in ReadHuntingTrapChoices(wrapper, out _))
            {
                var requirements = trap.Trapless ? access.Append(animal.TraplessRequirements).ToArray() : access;
                if (ArtisanRecipeReader.HasQuestRequirements(requirements) || Unlock(requirements) is not { } unlock)
                    continue;
                var cycle = ReadHuntingCycle(request.Game, wrapper, activity, trap with { Requirements = null }, goldValue: false);
                if (cycle is null)
                    continue;
                foreach (var useBait in animal.PreferredBait is null ? new[] { false } : new[] { false, true })
                {
                    var stock = animal.PreferredBait is { } bait ? skill.Action.Inventory.GetQuantity(bait) : 0;
                    var variant = HuntingJournalReader.Read(wrapper,
                        HuntingBaitReader.Resolve(wrapper, cycle, useBait, stock, useBait),
                        includeFixedLevel: true, includeLevelAwards: true);
                    if (variant is { Limitation: null, JournalLimitation: null, Journal: not null })
                    {
                        var method = $"{animal.DisplayName.Text} · {(trap.Trapless ? "Trapless" : trap.Label)}";
                        if (useBait)
                            method += $" · {animal.PreferredBait!.DisplayName.GetPluralText(1)}";
                        else if (animal.PreferredBait is not null)
                            method += " · No bait";
                        yield return new(method, unlock, award, activity with { Cycle = variant });
                    }
                    else
                        yield return null;
                }
            }
        }

        double? Unlock(ConditionGroup?[] groups)
        {
            var threshold = 0d;
            foreach (var group in groups.OfType<ConditionGroup>().Where(group => !group.AreMet))
            {
                var xp = Progression.UnlockXp(group.Conditions.Select(condition =>
                    new ProgressionGate(condition.IsOr, condition.IsMet,
                        condition is LevelCondition level && ReferenceEquals(level.Component, skill.Experience) &&
                        level.Level > request.Level && level.Level <= request.Cap
                            ? skill.Experience.Table.GetXpForLevel(level.Level) : null)).ToArray());
                if (xp is null || xp <= request.Xp)
                    return null;
                threshold = Math.Max(threshold, xp.Value);
            }
            return threshold;
        }
    }

    private void PollHuntingLevel()
    {
        if (_huntingLevel is not { } request)
            return;
        try
        {
            if (GameAccess.IsComputingOffline || _complete || _window is not { Visible: true } ||
                !ReferenceEquals(GameAccess.CurrentGame, request.Game) || !request.Game.IsSaveLoaded ||
                _selection is not { } selection || !ReferenceEquals(selection.Task, request.Task) ||
                request.Task.IsComplete || request.Cap != request.Skill.Experience.LevelCap ||
                request.Banked != _recipeSelection.UseBankedMaterials || request.Model != _productionView?.Model)
            {
                StopHuntingLevel();
                return;
            }
            if (_huntingLevelWork is { } work)
            {
                if (!work.Task.IsCompleted)
                    return;
                var result = work.Task.GetAwaiter().GetResult();
                StopHuntingLevel();
                if (result is null)
                {
                    _window?.SetDetails("Hunting level forecast unavailable for the current methods and supplies.");
                    return;
                }
                var table = request.Skill.Experience.Table;
                var rows = ProductionPlanLabels.LevelRouteRows(result.Stages.Select(stage =>
                    (stage.Name, stage.Name, (double)stage.Captures, stage.StartXp, stage.EndXp)).ToArray(),
                    request.Methods.Select(method => method.UnlockXp).Distinct().ToArray(), table.GetLevelFromXp,
                    request.Level, request.Target, result.Stages.Select(stage => stage.Materials).ToArray());
                var level = Math.Min(request.Target, table.GetLevelFromXp(result.BankedXp));
                var bankedLevel = level == request.Target ? level : ProductionPlanLabels.FractionalLevel(level, result.BankedXp,
                    table.GetXpForLevel(level), table.GetXpForLevel(level + 1));
                var fraction = (result.BankedXp - request.Xp) / (table.GetXpForLevel(request.Target) - request.Xp);
                var view = _productionView!;
                view.ShowBankedMaterialsOption(request.Banked);
                view.Render(request.Game, new ProductionTarget(request.Skill.Id, 1), result.Plan, false, null,
                    request.Skill.Icon, false, levelProgress: new("Hunting", request.Level, request.Target,
                        bankedLevel, Math.Clamp(fraction, 0, 1), rows));
                _window?.ShowContent();
                _lastInputs = [request.Xp, request.Target, request.Banked];
                return;
            }

            var start = Stopwatch.GetTimestamp();
            while (request.MethodsCapture is { } methods && InRankingCaptureSlice(start))
            {
                if (methods.MoveNext())
                {
                    if (methods.Current is { } method)
                        request.Methods.Add(method);
                    continue;
                }
                methods.Dispose();
                request.MethodsCapture = null;
            }
            if (request.MethodsCapture is not null)
                return;
            if (!request.StartedSupplyCapture)
            {
                request.StartedSupplyCapture = true;
                var supplies = request.Methods.Select(method => method.Activity.Cycle).OfType<HuntingCycle>()
                    .SelectMany(cycle => new[] { cycle.TrapItemId, cycle.Bait?.ItemId }.Concat(cycle.Optimization?.Options.Select(option => option.ItemId) ?? [])).OfType<string>().Distinct().ToArray();
                if (supplies is [var first, ..])
                    request.SupplyCapture = ProductionPlanRequestReader.Capture(request.Game, new(first, 1),
                        model: request.Model, requireCurrentPassiveAccess: true,
                        additionalAcquisitionItems: supplies.Skip(1), huntingPreparation: true).GetEnumerator();
            }
            while (request.SupplyCapture is { } capture && InRankingCaptureSlice(start))
            {
                if (capture.MoveNext())
                {
                    request.Supplies = capture.Current ?? request.Supplies;
                    continue;
                }
                capture.Dispose();
                request.SupplyCapture = null;
            }
            if (request.SupplyCapture is not null)
                return;
            var inputs = request.Supplies ?? new ProductionPlanRequest(new(request.Skill.Id, 1), new ProductionInventory(null), []);
            var target = request.Skill.Experience.Table.GetXpForLevel(request.Target);
            _huntingLevelWork = StartOpeningRanking(request, token =>
                ProductionChainCalculator.ForecastHuntingLevel(inputs, request.Methods, request.Xp, target, request.Banked, token));
        }
        catch (Exception ex)
        {
            StopHuntingLevel();
            ReportErrorOnce("hunting-level", "forecasting Hunting levels", ex);
            _window?.SetDetails("Hunting level forecast unavailable.");
        }
    }

    private void StopHuntingLevel()
    {
        var request = _huntingLevel;
        _huntingLevel = null;
        if (request is not null)
        {
            PlannerTree.ProcessFrame -= PollHuntingLevel;
            request.MethodsCapture?.Dispose();
            request.SupplyCapture?.Dispose();
        }
        if (_huntingLevelWork is { } work)
        {
            _huntingLevelWork = null;
            work.Cancellation.Cancel();
            _ = work.Task.ContinueWith(task =>
            {
                _ = task.Exception;
                work.Cancellation.Dispose();
            }, System.Threading.Tasks.TaskScheduler.Default);
        }
        if (request is not null)
            _productionView?.SetFindingBestMethod(false);
    }
}
