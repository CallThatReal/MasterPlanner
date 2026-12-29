// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Entities.Thieving;
using MelvorModLoader;
using System.Linq;
using GamesByMalcs.Melvor2.Components.MasteryGuild;
using MasterPlanner.Core;

namespace MasterPlanner;

internal sealed partial class MasteryPlan
{
    private sealed class ThievingRequest(Game game, ActiveMasteryGuildTask task, ThievingEntity skill, int? target,
        GatheringObjective? objective, int selected, (double? Current, double? Required) progress)
    {
        public Game Game { get; } = game;
        public ActiveMasteryGuildTask Task { get; } = task;
        public ThievingEntity Skill { get; } = skill;
        public int? Target { get; } = target;
        public GatheringObjective? Objective { get; } = objective;
        public int Selected { get; } = selected;
        public (double? Current, double? Required) Progress { get; } = progress;
        public int Level { get; } = skill.Experience.Level;
        public double Xp { get; } = skill.Experience.Xp;
        public int Cap { get; } = skill.Experience.LevelCap;
        public (string? Id, int Quantity)[] Equipment { get; } = ReadThievingEquipment(skill).ToArray();
        public List<object?> Inputs { get; } = [selected, progress, target, skill.Experience.Xp, skill.Experience.LevelCap];
        public ThievingTraining.Food Food { get; } = ThievingReader.ReadFood(skill);
        public List<ThievingTraining.Method> Methods { get; } = [];
        public Dictionary<string, string> Names { get; } = new(StringComparer.Ordinal);
        public GatheringActivitySnapshot? Activity { get; set; }
        public ProductionPlanRequest? Procurement { get; set; }
        public double[] Thresholds { get; set; } = [];
        public IEnumerator<object?>? Capture { get; set; }
    }

    private sealed record ThievingForecast(ProductionChainNode? Activity, ProductionChainCalculator.ThievingLevelResult? Level);
    private ThievingRequest? _thievingRequest;
    private OpeningRankingWork<ThievingRequest, ThievingForecast>? _thievingWork;

    private static IEnumerable<(string? Id, int Quantity)> ReadThievingEquipment(ThievingEntity skill) =>
        skill.Toolbelt.Config.ToolbeltSlots.Select(definition =>
            skill.Toolbelt.TryGetActiveSlot(definition, out var slot) ? (slot.Equipped?.Item.Id, slot.Quantity) : (null, 0));

    private void StartThievingForecast(Game game, ActiveMasteryGuildTask task, ThievingEntity skill, int? target, GatheringObjective? objective)
    {
        if (_thievingRequest is not null) return;
        var request = new ThievingRequest(game, task, skill, target, objective, _selectedRecipe, ReadObjectiveProgress(task));
        request.Capture = CaptureThieving(request).GetEnumerator();
        _thievingRequest = request;
        _productionView?.SetFindingBestMethod(true);
        _window?.ShowContent(resultReady: false);
        PlannerTree.ProcessFrame += PollThievingForecast;
    }

    private IEnumerable<object?> CaptureThieving(ThievingRequest request)
    {
        var skill = request.Skill;
        if (request.Target is { } target && skill.Experience.Table is { } table)
        {
            if (target <= skill.Experience.LevelCap)
                foreach (var recipe in ThievingReader.Eligible(skill.Action))
                {
                    if (ThievingReader.UnlockLevel(skill, recipe, target) is { } unlock && unlock < target &&
                        ThievingReader.ReadTraining(skill, recipe, unlock, target - 1, gold: false, optimizationGame: request.Game) is { } method)
                    {
                        request.Methods.Add(method);
                        request.Names.Add(recipe.Id, recipe.DisplayName.Text);
                    }
                    yield return null;
                }
            request.Thresholds = Enumerable.Range(1, Math.Max(1, target)).Select(table.GetXpForLevel).Prepend(0d).ToArray();
        }
        else if (request.Objective is { } objective)
        {
            var choice = objective.Choices[request.Selected];
            var activities = ThievingReader.Read(skill, null, choice.Id, optimizationGame: request.Game).ToArray();
            request.Activity = FindGatheringActivity(activities, objective, choice);
            if (_productionView is { } view && objective.Choices.Length > 1) SetGatheringOptions(view, objective, activities);
            yield return null;
        }
        var options = request.Methods.SelectMany(method => method.Optimization?.Options ?? [])
            .Concat((request.Activity?.Cycle as ThievingCycle)?.Training?.Optimization?.Options ?? [])
            .Select(option => option.Supply.Id).Distinct().ToArray();
        if (options.Length == 0) yield break;
        foreach (var snapshot in ProductionPlanRequestReader.Capture(request.Game,
            new(options[0], 1) { SourceSkillId = "MelvorBase:Thieving" }, model: CalculationModel.Expected,
            additionalAcquisitionItems: options.Concat(request.Methods.SelectMany(method => method.Supplies)
                .Where(supply => supply.Required).Select(supply => supply.Id))
                .Concat((request.Activity?.Cycle as ThievingCycle)?.Lockpicks is { } picks ? [picks.ItemId] : [])
                .Concat(request.Food.Id.Length > 0 ? [request.Food.Id] : [])))
        {
            request.Procurement = snapshot ?? request.Procurement;
            yield return null;
        }
    }

    private void PollThievingForecast()
    {
        if (_thievingRequest is not { } request) return;
        try
        {
            if (_complete || GameAccess.IsComputingOffline || _window is not { Visible: true } ||
                !ReferenceEquals(request.Game, GameAccess.CurrentGame) || !request.Game.IsSaveLoaded ||
                _selection is not { } selection || !ReferenceEquals(selection.Task, request.Task) ||
                request.Task.IsComplete || request.Selected != _selectedRecipe ||
                request.Cap != request.Skill.Experience.LevelCap || ReadObjectiveProgress(request.Task) != request.Progress ||
                _thievingWork is null && (!request.Equipment.SequenceEqual(ReadThievingEquipment(request.Skill)) ||
                    request.Target.HasValue && request.Xp != request.Skill.Experience.Xp))
            {
                StopThievingForecast();
                if (!GameAccess.IsComputingOffline && ReferenceEquals(request.Game, GameAccess.CurrentGame))
                    RefreshPlan(request.Game);
                return;
            }
            if (_thievingWork is { } work)
            {
                if (!work.Task.IsCompleted) return;
                var result = work.Task.GetAwaiter().GetResult();
                StopThievingForecast();
                _lastInputs = request.Inputs;
                if (_productionView is not { } view || result is null) return;
                if (request.Target is { } target && result.Level is { } level)
                    RenderThievingLevel(request.Game, request.Skill, target, view, level, request.Names);
                else if (request.Objective is { } objective && result.Activity is { } node)
                {
                    var choice = objective.Choices[request.Selected];
                    var progress = RemainingTarget(choice.Id, request.Progress.Current, request.Progress.Required, objective.SkillId);
                    if (progress is not null)
                        view.Render(request.Game, progress, node, false,
                            objective.Unit == "GP" ? "Includes stolen GP and the base sell value of loot." : null,
                            choice.Icon, false, (ProductionPlanLabels.HuntingAnimalHeading(choice.Name, choice.Location), objective.Unit),
                            request.Activity?.Cycle as ThievingCycle);
                }
                _nextCheck = Godot.Time.GetTicksMsec() + CheckInterval;
                _window?.ShowContent();
                return;
            }
            var start = Stopwatch.GetTimestamp();
            while (request.Capture is { } capture && InRankingCaptureSlice(start))
            {
                if (capture.MoveNext()) continue;
                capture.Dispose();
                request.Capture = null;
            }
            if (request.Capture is not null) return;
            var inventory = request.Procurement?.Inventory ?? ProductionPlanRequestReader.ReadInventory(request.Game);
            request.Inputs.Add(request.Food);
            request.Inputs.AddRange(ProductionChainCalculator.CaptureThievingInputs(request.Methods));
            if (request.Activity is { } captured)
                request.Inputs.AddRange(ProductionChainCalculator.CaptureInputs(new("MelvorBase:Thieving", captured.ActivityId,
                    MasteryCompletion.RemainingQuantity(request.Progress.Current, request.Progress.Required) ?? 0), captured, inventory));
            if (request.Procurement is { } funding)
                request.Inputs.AddRange(ProductionChainCalculator.CaptureInputs(funding));
            if (_lastInputs is { } prior && prior.SequenceEqual(request.Inputs))
            {
                StopThievingForecast();
                return;
            }
            _thievingWork = StartOpeningRanking(request, token =>
            {
                if (request.Target is { } target)
                {
                    if (request.Procurement is { } procurement)
                        return new ThievingForecast(null, ProductionChainCalculator.OptimizeThievingLevel(procurement,
                            request.Methods, request.Level, target, request.Xp, request.Thresholds, request.Food, token));
                    var stages = ThievingTraining.Level(request.Methods, request.Level, target, request.Xp,
                        request.Thresholds, request.Food, token);
                    return new ThievingForecast(null, new(stages, request.Food,
                        stages.Count > 0 ? TimeSpan.FromMilliseconds(stages.Sum(stage => stage.Milliseconds)) : TimeSpan.MaxValue,
                        TimeSpan.Zero, [], 0));
                }
                if (request.Activity is not { } activity || request.Objective is not { } objective ||
                    MasteryCompletion.RemainingQuantity(request.Progress.Current, request.Progress.Required) is not (> 0 and var remaining))
                    return null;
                var goal = new GatheringObjectiveTarget(objective.SkillId, activity.ActivityId, remaining)
                    { CountGoldValue = objective.Unit == "GP" };
                return new ThievingForecast(request.Procurement is { } acquisition
                    ? ProductionChainCalculator.OptimizeThievingObjective(acquisition, goal, activity, token)
                    : ProductionChainCalculator.Calculate(goal, activity, inventory, token).Expected, null);
            });
        }
        catch (Exception ex)
        {
            StopThievingForecast();
            ReportErrorOnce("thieving-forecast", "forecasting Thieving", ex);
            _window?.SetDetails("Thieving estimate unavailable.");
        }
    }

    private void StopThievingForecast()
    {
        if (_thievingRequest is not { } request) return;
        _thievingRequest = null;
        PlannerTree.ProcessFrame -= PollThievingForecast;
        request.Capture?.Dispose();
        if (_thievingWork is { } work)
        {
            _thievingWork = null;
            work.Cancellation.Cancel();
            _ = work.Task.ContinueWith(task =>
            {
                _ = task.Exception;
                work.Cancellation.Dispose();
            }, TaskScheduler.Default);
        }
        _productionView?.SetFindingBestMethod(false);
    }

    private int RankKoThieving(GatheringObjective objective, ActiveMasteryGuildTask task,
        IReadOnlyList<GatheringActivitySnapshot> activities)
    {
        var candidates = objective.Choices.Select((choice, index) =>
            (Index: index, Activity: FindGatheringActivity(activities, objective, choice)))
            .Where(candidate => candidate.Activity is { IsAvailable: true, IsHidden: false, HasLiveWrapper: true })
            .ToArray();
        if (!candidates.Any(candidate => candidate.Activity!.Cycle is ThievingCycle { HasSameAreaRewards: true }))
            return -1;

        if (objective.RareItemId is not null)
        {
            // Ordinary per-attempt odds and heist completion odds have different denominators.
            if (candidates.Any(candidate => candidate.Index == _selectedRecipe && candidate.Activity!.Cycle is ThievingCycle { Heist: not null }))
                return -1;
            return candidates.Where(candidate => candidate.Activity!.Cycle is ThievingCycle { Heist: null, RareItemOdds.PerAttempt: > 0 })
                .OrderByDescending(candidate => ((ThievingCycle)candidate.Activity!.Cycle!).RareItemOdds!.PerAttempt)
                .Select(candidate => candidate.Index).DefaultIfEmpty(-1).First();
        }

        var (current, required) = ReadObjectiveProgress(task);
        if (MasteryCompletion.RemainingQuantity(current, required) is not (> 0 and var remaining))
            return -1;
        var winner = ProductionChainCalculator.RecommendThievingGold(candidates.Select(candidate => candidate.Activity!), remaining);
        return winner is null ? -1 : candidates.First(candidate => ReferenceEquals(candidate.Activity, winner)).Index;
    }
}
