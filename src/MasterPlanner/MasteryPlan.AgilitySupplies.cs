// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.MasteryGuild;
using GamesByMalcs.Melvor2.Entities.Agility;
using Godot;
using MelvorModLoader;
using MasterPlanner.Core;

namespace MasterPlanner;

internal sealed partial class MasteryPlan
{
    private sealed record AgilityActivityRequest(Game Game, ActiveMasteryGuildTask Task, int Selection,
        ProductionTarget Progress, GatheringChoice Choice, string Unit);
    private AgilityActivityRequest? _agilityActivityRequest;
    private OpeningRankingWork<AgilityActivityRequest, ProductionChainNode>? _agilityActivityWork;
    private IEnumerator<ProductionPlanRequest?>? _agilityCapture;
    private ProductionPlanRequest? _agilityAcquisition;
    private Action<ProductionPlanRequest?>? _agilityApply;
    private Game? _agilityCaptureGame;

    private void StartAgilityActivity(Game game, ActiveMasteryGuildTask task, ProductionTarget progress,
        GatheringObjectiveTarget target, GatheringActivitySnapshot activity, ProductionInventory inventory,
        GatheringChoice choice, string unit, AgilitySupplyProfile supplies)
    {
        var request = new AgilityActivityRequest(game, task, _selectedRecipe, progress, choice, unit);
        _agilityActivityRequest = request;
        activity = ReadAgilityTrainingPaths(game, activity);
        StartAgilitySupplyCapture(game, [supplies], acquisition =>
            _agilityActivityWork = StartOpeningRanking(request, token => acquisition is not null
                ? ProductionChainCalculator.OptimizeAgilityObjective(acquisition, target, activity, token)
                : ProductionChainCalculator.Calculate(target, activity, inventory, token).Expected));
    }

    private static GatheringActivitySnapshot ReadAgilityTrainingPaths(Game game, GatheringActivitySnapshot activity)
    {
        if (activity.Cycle is not AgilityCycle { Optimization: { } path } cycle ||
            path.Obstacles.All(obstacle => obstacle.Native.Success == 1) ||
            !game.Entities.TryGetObjectById("MelvorBase:Agility", out var entity) || entity is not AgilityEntity skill ||
            AgilityProgressionReader.ReadBasis(skill) is not { } basis)
            return activity;

        // For a Mark objective, allow the selected reward path and trainers that do not produce
        // that reward. Other Mark paths have their own collection state and reward settings.
        var rewardPaths = cycle.ObstacleReward is null ? new HashSet<string>(StringComparer.Ordinal) :
            AgilityCourseReader.MarkPaths(skill, activity.ItemId).Select(entry => entry.Path.Id).ToHashSet(StringComparer.Ordinal);
        var techniques = path.Obstacles.SelectMany(obstacle => obstacle.Bonuses.Select(bonus => bonus.TrackId)
            .Append(obstacle.TechniqueId)).OfType<string>().ToHashSet(StringComparer.Ordinal);
        var trainers = skill.Action.Courses.Values
            .Where(course => course.Course.GivesTechniqueXP && AgilityProgressionReader.IsFree(course.Course))
            .SelectMany(course => course.ActivePaths.Values)
            .Where(candidate => candidate.Path.Id != path.Id && !rewardPaths.Contains(candidate.Path.Id) &&
                candidate.Obstacles.Any(obstacle => obstacle.Obstacle.Technique is { } technique && techniques.Contains(technique.Id)))
            .Select(candidate => AgilityProgressionReader.Read(skill, candidate, basis, includeArenas: false, game).Path)
            .OfType<AgilityProgressionPath>().OrderBy(candidate => candidate.Id, StringComparer.Ordinal).ToArray();
        return activity with { Cycle = cycle with { TechniqueTrainingPaths = trainers } };
    }

    private void StartAgilitySupplyCapture(Game game, IEnumerable<AgilitySupplyProfile?> profiles,
        Action<ProductionPlanRequest?> apply)
    {
        PlannerTree.ProcessFrame += PollAgilityFrame;
        var selectedFood = profiles.OfType<AgilitySupplyProfile>().FirstOrDefault()?.Food.Id;
        if (selectedFood is null)
        {
            apply(null);
            return;
        }
        _agilityCapture = CaptureAgilityAcquisition(game, selectedFood, CalculationModel.Expected).GetEnumerator();
        _agilityCaptureGame = game;
        _agilityApply = apply;
        _agilityAcquisition = null;
    }

    private static IEnumerable<ProductionPlanRequest?> CaptureAgilityAcquisition(Game game, string? selectedFood,
        CalculationModel model)
    {
        var ids = ProductionChainCalculator.AgilityConsumableIds;
        var additionalItems = ids.Skip(1);
        if (!string.IsNullOrEmpty(selectedFood))
            additionalItems = additionalItems.Append(selectedFood).Distinct(StringComparer.Ordinal);
        return ProductionPlanRequestReader.Capture(game, new(ids.First(), 1) { SourceSkillId = "MelvorBase:Agility" },
            model: model, additionalAcquisitionItems: additionalItems, requireCurrentPassiveAccess: true);
    }

    private void StopAgilitySupplies()
    {
        PlannerTree.ProcessFrame -= PollAgilityFrame;
        _agilityCapture?.Dispose();
        _agilityCapture = null;
        _agilityCaptureGame = null;
        _agilityAcquisition = null;
        _agilityApply = null;
        _agilityActivityRequest = null;
        if (_agilityActivityWork is not { } work) return;
        _agilityActivityWork = null;
        work.Cancellation.Cancel();
        _ = work.Task.ContinueWith(task =>
        {
            _ = task.Exception;
            work.Cancellation.Dispose();
        }, TaskScheduler.Default);
    }

    private void PollAgilityFrame()
    {
        var game = GameAccess.IsComputingOffline ? null : GameAccess.CurrentGame;
        PollAgilitySupplies(game);
        PollTechniqueForecast(game);
        if (_agilityCapture is null && _agilityActivityWork is null && _techniqueWork is null)
            PlannerTree.ProcessFrame -= PollAgilityFrame;
    }

    private void PollAgilitySupplies(Game? game)
    {
        try
        {
            if (_agilityCapture is { } capture)
            {
                if (game is not { IsSaveLoaded: true } || !ReferenceEquals(game, _agilityCaptureGame) ||
                    GameAccess.IsComputingOffline || _window is not { Visible: true } || _complete)
                {
                    StopTechniqueForecast();
                    return;
                }
                var slice = Stopwatch.GetTimestamp();
                while (InRankingCaptureSlice(slice))
                {
                    if (capture.MoveNext())
                    {
                        _agilityAcquisition = capture.Current ?? _agilityAcquisition;
                        continue;
                    }
                    capture.Dispose();
                    _agilityCapture = null;
                    _agilityCaptureGame = null;
                    var apply = _agilityApply;
                    var acquisition = _agilityAcquisition;
                    _agilityApply = null;
                    _agilityAcquisition = null;
                    apply?.Invoke(acquisition);
                    break;
                }
            }
            if (_agilityActivityWork is not { Task.IsCompleted: true } work) return;
            _agilityActivityRequest = null;
            _agilityActivityWork = null;
            work.Cancellation.Dispose();
            var result = work.Task.GetAwaiter().GetResult();
            var request = work.Request;
            if (game is not { IsSaveLoaded: true } || !ReferenceEquals(game, request.Game) ||
                GameAccess.IsComputingOffline || _window is not { Visible: true } || _complete ||
                _selection is not { } selection || !ReferenceEquals(selection.Task, request.Task) ||
                _selectedRecipe != request.Selection || request.Task.IsComplete)
                return;
            if (result is null) return;
            _productionView?.Render(game, request.Progress, result, false, null, request.Choice.Icon,
                false, (request.Choice.Name, request.Unit));
            _nextCheck = Time.GetTicksMsec() + CheckInterval;
        }
        catch (Exception ex)
        {
            StopTechniqueForecast();
            ReportErrorOnce("agility-supplies", "forecasting Agility supplies", ex.GetBaseException());
        }
    }
}
