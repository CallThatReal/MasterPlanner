// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.Actions;
using GamesByMalcs.Melvor2.Components.Experience;
using GamesByMalcs.Melvor2.Components.MasteryGuild;
using GamesByMalcs.Melvor2.Components.Statistics;
using GamesByMalcs.Melvor2.Conditions;
using GamesByMalcs.Melvor2.Entities.Woodcutting;
using MasterPlanner.Core;
using MasterPlanner.GameIntegration;
using MelvorModLoader;

namespace MasterPlanner;

internal sealed partial class MasteryPlan
{
    private sealed class WoodcuttingRequest(Game game, ActiveMasteryGuildTask task, GatheringObjective objective,
        WoodcuttingEntity skill, int selected, (double? Current, double? Required) progress)
    {
        public Game Game { get; } = game;
        public ActiveMasteryGuildTask Task { get; } = task;
        public GatheringObjective Objective { get; } = objective;
        public WoodcuttingEntity Skill { get; } = skill;
        public (string? Id, int Quantity)[] Equipment { get; } = ReadWoodcuttingEquipment(skill).ToArray();
        public int Selected { get; } = selected;
        public string? SelectedId => Objective.HasRecommendedGatheringRoute ? Selected == 0 ? null : Objective.Choices[Selected - 1].Id : Objective.Choices[Selected].Id;
        public (double? Current, double? Required) Progress { get; } = progress;
        public IEnumerator<WoodcuttingChoiceSnapshot>? Capture { get; set; }
        public List<WoodcuttingChoiceSnapshot> Choices { get; } = [];
        public List<object?> Inputs { get; } = [selected, progress];
        public double? CurrentXp { get; set; }
        public double? TargetXp { get; set; }
        public int? LevelCap { get; set; }
        public long RemainingReward { get; set; }
        public double? CapXp { get; set; }
        public IEnumerator<ProductionPlanRequest?>? SupplyCapture { get; set; }
        public ProductionPlanRequest? Procurement { get; set; }
        public bool SupplyCaptureStarted { get; set; }
    }

    private sealed record WoodcuttingChoiceSnapshot(GatheringChoice Choice, bool Locked,
        IReadOnlyList<RecipeRequirement> Prerequisites, GatheringActivitySnapshot? Activity,
        double? XpPerCut, double? UnlockXp);

    private WoodcuttingRequest? _woodcuttingRequest;
    private OpeningRankingWork<WoodcuttingRequest, WoodcuttingRoutes.Route>? _woodcuttingWork;
    private static readonly ProductionInventory EmptyWoodcuttingInventory = new(null);

    private static string[] GatheringRouteOptionIds(GatheringObjective objective) =>
        ["", .. objective.Choices.Select(choice => choice.Id)];

    private static Objective? ReadWoodcuttingLevelObjective(ActiveMasteryGuildTask task) =>
        task.Task is { Goal: null, TriggerGoal: null } definition &&
        task.ConditionGoal is LevelCondition { Component.Entity: WoodcuttingEntity skill, Level: > 0 } level &&
        ReferenceEquals(level.Component, skill.Experience) &&
        skill.MasteryGuild.ActiveTasks.TryGetValue(definition, out var assigned) && ReferenceEquals(task, assigned)
            ? WoodcuttingObjective(skill, "level", $"Reach Woodcutting Level {level.Level}", level.Level)
            : null;

    private static Objective? ReadWoodcuttingStickObjective(ActiveMasteryGuildTask task) =>
        task.Task is { Goal: null, TriggerGoal: null } definition &&
        task.ConditionGoal is ItemStatisticCondition
        {
            Item.Id: WoodcuttingRoutes.StickItemId,
            Statistic: ItemGainedStatistic
            {
                Id: "MelvorBase:WoodcuttingItemGained",
                Component.Entity: WoodcuttingEntity skill
            } statistic,
            Value: > 0 and < double.PositiveInfinity
        } && ReferenceEquals(statistic.Component, skill.Action) &&
        skill.MasteryGuild.ActiveTasks.TryGetValue(definition, out var assigned) && ReferenceEquals(task, assigned)
            ? WoodcuttingObjective(skill, "sticks", "Gather Sticks from Woodcutting")
            : null;

    private static Objective? WoodcuttingObjective(WoodcuttingEntity skill, string unit, string title, int? targetLevel = null)
    {
        var choices = skill.Action.Config.Recipes.Where(recipe => !IsQuestWoodcuttingRecipe(recipe) &&
            (unit != "sticks" || recipe.RandomProductsPerHit.Any(reward => reward.Item.Id == WoodcuttingRoutes.StickItemId) ||
             skill.Action.Trees.GetValueOrDefault(recipe)?.Stats?.OnHitItemChances?.Values.Any(node =>
                 node.Value.Item.Id == WoodcuttingRoutes.StickItemId && node.Value.Chance > 0) == true))
            .Select(recipe => new GatheringChoice(recipe.Id, recipe.DisplayName.Text, recipe.Icon)).ToArray();
        return choices.Length == 0 ? null : new(title, ShowRecipeChoice: true,
            Gathering: new(skill.Id, unit, choices, WoodcuttingLevel: targetLevel));
    }

    private void RefreshWoodcuttingRoutes(Game game, ActiveMasteryGuildTask task, GatheringObjective objective)
    {
        if (_woodcuttingRequest is not null ||
            !game.Entities.TryGetObjectById(objective.SkillId, out var entity) || entity is not WoodcuttingEntity skill)
            return;
        var request = new WoodcuttingRequest(game, task, objective, skill, _selectedRecipe, ReadObjectiveProgress(task));
        if (objective.WoodcuttingLevel is { } targetLevel)
        {
            var experience = skill.Experience;
            var table = experience?.Table;
            request.LevelCap = experience?.LevelCap;
            if (table is not null && targetLevel <= experience!.LevelCap && experience.Xp is >= 0 and < double.PositiveInfinity &&
                Math.Min(experience.LevelCap, table.GetLevelFromXp(experience.Xp)) == experience.Level)
            {
                request.CurrentXp = experience.Xp;
                request.TargetXp = table.GetXpForLevel(targetLevel);
                request.CapXp = table.GetXpForLevel(experience.LevelCap);
            }
            request.Inputs.Add((request.CurrentXp, request.TargetXp, request.LevelCap));
        }
        else
            request.RemainingReward = MasteryCompletion.RemainingQuantity(request.Progress.Current, request.Progress.Required) ?? 0;
        request.Capture = CaptureWoodcuttingChoices(request).GetEnumerator();
        _woodcuttingRequest = request;
        _window?.ShowContent(resultReady: false);
        if (_lastInputs is null && _selectedRecipe == 0 && objective.HasRecommendedGatheringRoute)
        {
            _productionView?.SetRecipeOptions([("Recommended Route", null), .. objective.Choices.Select(choice =>
                (choice.Name, choice.Icon))], _selectedRecipe);
            _productionView?.SetFindingBestMethod(true);
        }
        PlannerTree.ProcessFrame += PollWoodcuttingRoutes;
    }

    private static IEnumerable<WoodcuttingChoiceSnapshot> CaptureWoodcuttingChoices(WoodcuttingRequest request)
    {
        var skill = request.Skill;
        var recipes = skill.Action.Config.Recipes.ToDictionary(recipe => recipe.Id, StringComparer.Ordinal);
        var levelForecast = request.Objective.WoodcuttingLevel.HasValue;
        foreach (var choice in request.Objective.Choices)
        {
            if (!recipes.TryGetValue(choice.Id, out var recipe))
            {
                yield return new(choice, true, [], null, null, null);
                continue;
            }
            var tree = skill.Action.Trees.GetValueOrDefault(recipe);
            var groups = GatheringSourceReader.WoodcuttingRequirements(recipe, tree);
            var locked = groups.Any(group => group?.AreMet == false);
            var activeChoice = request.SelectedId is null || request.SelectedId == choice.Id;
            var snapshot = activeChoice ? GatheringSourceReader.ReadWoodcuttingActivity(skill.Action, recipe, tree,
                includeRewards: !levelForecast, optimizationGame: request.Game) : null;
            var prerequisites = snapshot?.Prerequisites ?? [];
            var xp = levelForecast && activeChoice ? tree?.Stats?.Experience?.XpToAdd?.Value : null;
            var unlock = levelForecast && activeChoice && !ArtisanRecipeReader.HasQuestRequirements(groups)
                ? WoodcuttingUnlockXp(skill, groups) : null;
            yield return new(choice, locked, prerequisites, snapshot, xp, unlock);
        }
    }

    private static double? WoodcuttingUnlockXp(WoodcuttingEntity skill, IEnumerable<ConditionGroup?> groups)
    {
        var experience = skill.Experience;
        var table = experience?.Table;
        if (table is null)
            return null;
        var threshold = 0d;
        foreach (var group in groups.OfType<ConditionGroup>().Where(group => !group.AreMet))
        {
            var projected = WoodcuttingRoutes.UnlockXp(group.Conditions.Select(condition =>
                new WoodcuttingRoutes.UnlockCondition(condition.IsOr, condition.IsMet,
                    condition is LevelCondition level && ReferenceEquals(level.Component, experience) &&
                    level.Level > experience!.Level && level.Level <= experience.LevelCap
                        ? table.GetXpForLevel(level.Level) : null)).ToArray());
            if (projected is null || projected <= experience!.Xp)
                return null;
            threshold = Math.Max(threshold, projected.Value);
        }
        return threshold;
    }

    private static IEnumerable<(string? Id, int Quantity)> ReadWoodcuttingEquipment(WoodcuttingEntity skill) =>
        skill.Toolbelt.Config.ToolbeltSlots.Select(definition =>
            skill.Toolbelt.TryGetActiveSlot(definition, out var slot) ? (slot.Equipped?.Item.Id, slot.Quantity) : (null, 0));

    private bool IsCurrentWoodcuttingRequest(WoodcuttingRequest request) =>
        !GameAccess.IsComputingOffline && !_complete && _window is { Visible: true } &&
        request.Game.IsSaveLoaded && ReferenceEquals(request.Game, GameAccess.CurrentGame) &&
        _selection is { } selection && ReferenceEquals(selection.Task, request.Task) &&
        ReferenceEquals(selection.Objective.Gathering, request.Objective) &&
        request.Selected == _selectedRecipe && !request.Task.IsComplete &&
        (_woodcuttingWork is not null || request.Equipment.SequenceEqual(ReadWoodcuttingEquipment(request.Skill))) &&
        ReadObjectiveProgress(request.Task) == request.Progress &&
        (!request.Objective.WoodcuttingLevel.HasValue || request.LevelCap == request.Skill.Experience?.LevelCap &&
            (request.CurrentXp is null || request.CurrentXp == request.Skill.Experience?.Xp));

    private void PollWoodcuttingRoutes()
    {
        if (_woodcuttingRequest is not { } request)
            return;
        try
        {
            if (!IsCurrentWoodcuttingRequest(request))
            {
                StopWoodcuttingRoutes();
                if (!GameAccess.IsComputingOffline && ReferenceEquals(request.Game, GameAccess.CurrentGame))
                    RefreshPlan(request.Game);
                return;
            }
            if (_woodcuttingWork is { } work)
            {
                if (!work.Task.IsCompleted)
                    return;
                var result = work.Task.GetAwaiter().GetResult();
                StopWoodcuttingRoutes();
                RenderWoodcuttingRoutes(request, result);
                _lastInputs = request.Inputs;
                return;
            }

            var start = Stopwatch.GetTimestamp();
            while (request.Capture is { } capture && InRankingCaptureSlice(start))
            {
                if (capture.MoveNext())
                {
                    AddWoodcuttingChoice(request, capture.Current);
                    continue;
                }
                capture.Dispose();
                request.Capture = null;
            }
            if (request.Capture is not null)
                return;
            if (!request.SupplyCaptureStarted)
            {
                request.SupplyCaptureStarted = true;
                if (request.Choices.Select(choice => choice.Activity).OfType<GatheringActivitySnapshot>().FirstOrDefault() is { } first &&
                    request.Choices.Any(choice => choice.Activity?.Cycle is WoodcuttingCycle { Optimization: not null }))
                    request.SupplyCapture = ProductionPlanRequestReader.Capture(request.Game,
                        new(first.ItemId, 1) { SourceSkillId = "MelvorBase:Woodcutting" }, model: CalculationModel.Expected,
                        additionalAcquisitionItems: ProductionChainCalculator.WoodcuttingSupplyIds).GetEnumerator();
            }
            while (request.SupplyCapture is { } supplies && InRankingCaptureSlice(start))
            {
                if (supplies.MoveNext()) request.Procurement = supplies.Current ?? request.Procurement;
                else { supplies.Dispose(); request.SupplyCapture = null; }
            }
            if (request.SupplyCapture is not null) return;
            if (request.Procurement is { } procurement)
                request.Inputs.AddRange(ProductionChainCalculator.CaptureInputs(procurement,
                    ProductionChainCalculator.WoodcuttingSupplyIds.Select(id => new ProductionTarget(id, 1)).ToArray()));
            if (_lastInputs is not null && _lastInputs.SequenceEqual(request.Inputs))
            {
                StopWoodcuttingRoutes();
                return;
            }
            StartWoodcuttingForecast(request);
        }
        catch (Exception ex)
        {
            StopWoodcuttingRoutes();
            ReportErrorOnce("woodcutting-routes", "forecasting Woodcutting", ex);
            _window?.SetDetails("Woodcutting estimate unavailable.");
        }
    }

    private static void AddWoodcuttingChoice(WoodcuttingRequest request, WoodcuttingChoiceSnapshot choice)
    {
        request.Choices.Add(choice);
        request.Inputs.Add((choice.Choice.Id, choice.Locked, choice.XpPerCut, choice.UnlockXp));
        if (choice.Activity is { } activity)
            request.Inputs.AddRange(ProductionChainCalculator.CaptureInputs(
                new(request.Objective.SkillId, activity.ActivityId, request.RemainingReward), activity, EmptyWoodcuttingInventory));
    }

    private void StartWoodcuttingForecast(WoodcuttingRequest request)
    {
        var selected = request.SelectedId;
        var relevant = request.Choices.Where(choice => choice.Activity is not null).ToArray();
        if (request.Objective.WoodcuttingLevel.HasValue)
        {
            var methods = relevant.Select(choice => new WoodcuttingRoutes.LevelMethod(choice.Activity!,
                choice.XpPerCut, choice.UnlockXp)).ToArray();
            var current = request.CurrentXp;
            var target = request.TargetXp;
            _woodcuttingWork = StartOpeningRanking(request, token => current is { } xp && target is { } goal
                ? request.Procurement is { } procurement && request.CapXp is { } cap
                    ? ProductionChainCalculator.OptimizeWoodcuttingLevel(procurement, methods, xp, goal, cap, selected, token)
                    : WoodcuttingRoutes.Level(methods, xp, goal, selected, token) : null);
        }
        else
        {
            var candidates = relevant.Select(choice => choice.Activity!).ToArray();
            var remaining = request.RemainingReward;
            var sticks = request.Objective.Unit == "sticks";
            var unit = request.Objective.Unit;
            _woodcuttingWork = StartOpeningRanking(request, token => request.Procurement is { } procurement
                ? ProductionChainCalculator.OptimizeWoodcuttingReward(procurement, candidates, remaining, unit, selected, token)
                : unit is "GP" or "sticks" ? sticks ? WoodcuttingRoutes.Sticks(candidates, remaining, selected, token)
                    : WoodcuttingRoutes.Gold(candidates, remaining, selected, token)
                : candidates.FirstOrDefault(candidate => candidate.ActivityId == selected) is { } activity &&
                    GatheringCalculatorForWoodcutting(activity, remaining, unit, token) is { } route ? route : null);
        }
    }

    private static WoodcuttingRoutes.Route? GatheringCalculatorForWoodcutting(GatheringActivitySnapshot activity, long remaining,
        string unit, System.Threading.CancellationToken token)
    {
        var plan = ProductionChainCalculator.Calculate(new("MelvorBase:Woodcutting", activity.ActivityId, remaining)
            { CountWoodcuttingDamage = unit == "damage" }, activity, EmptyWoodcuttingInventory, token).Expected;
        return plan.TotalDuration is { } duration ? new(activity.ActivityId, duration, plan.Gathering?.CyclesRequired) : null;
    }

    private void StopWoodcuttingRoutes()
    {
        if (_woodcuttingRequest is not { } request)
            return;
        _woodcuttingRequest = null;
        PlannerTree.ProcessFrame -= PollWoodcuttingRoutes;
        request.Capture?.Dispose();
        request.SupplyCapture?.Dispose();
        if (_woodcuttingWork is { } work)
        {
            _woodcuttingWork = null;
            work.Cancellation.Cancel();
            _ = work.Task.ContinueWith(task =>
            {
                _ = task.Exception;
                work.Cancellation.Dispose();
            }, TaskScheduler.Default);
        }
        _productionView?.SetFindingBestMethod(false);
    }

    private void RenderWoodcuttingRoutes(WoodcuttingRequest request, WoodcuttingRoutes.Route? result)
    {
        if (_productionView is not { } view)
            return;
        var activity = request.Choices.FirstOrDefault(choice => choice.Choice.Id == (request.SelectedId ?? result?.ActivityId));
        var level = request.Objective.WoodcuttingLevel;
        var unit = request.Objective.Unit;
        var reward = unit switch { "sticks" => request.RemainingReward == 1 ? "Stick" : "Sticks", "damage" => "damage", "cuts" => "cuts", _ => "GP" };
        var progress = level is not null
            ? $"Current level {request.Progress.Current:N0} / {level:N0}"
            : $"Remaining {request.RemainingReward:N0} {reward}";
        var route = level is { } target && result?.LevelSteps is { } steps
            ? ProductionPlanLabels.LevelRouteRows(steps.Select(step =>
                (step.ActivityId, step.Cuts == 0 ? "Preparation" : request.Choices.First(choice => choice.Choice.Id == step.ActivityId).Choice.Name,
                    step.Cuts, step.StartXp, step.EndXp)).ToArray(),
                request.Choices.Select(choice => choice.UnlockXp).OfType<double>().ToArray(),
                request.Skill.Experience.Table.GetLevelFromXp, request.Skill.Experience.Level, target, steps.Select((_, index) => index == 0 ? result.Supplies ?? [] : (IReadOnlyList<ProductionChainNode>)[]).ToArray())
            : null;
        view.RenderWoodcuttingRoute(request.Game, request.Skill.DisplayName.Text, request.Skill.Icon, progress,
            request.Objective.HasRecommendedGatheringRoute
                ? [("Recommended Route", null), .. request.Choices.Select(choice =>
                    (choice.Locked ? $"{choice.Choice.Name} (Locked)" : choice.Choice.Name, choice.Choice.Icon))]
                : request.Choices.Count > 1 ? request.Choices.Select(choice =>
                    (choice.Locked ? $"{choice.Choice.Name} (Locked)" : choice.Choice.Name, choice.Choice.Icon)).ToArray() : [],
            request.Selected, activity?.Choice.Name, activity?.Choice.Icon, result?.Duration, result?.Cuts,
            activity?.Locked == true && !(result?.LevelSteps is { Count: > 0 } projected &&
                (projected[0].Cuts == 0 || activity.UnlockXp <= projected[0].StartXp)),
            activity?.Prerequisites ?? [], unit, route, route is null ? result?.Supplies : null, request.Objective.HasRecommendedGatheringRoute);
        _window?.SetDetails("");
        _window?.ShowContent();
    }
}
