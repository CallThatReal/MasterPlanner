// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.Experience;
using GamesByMalcs.Melvor2.Components.MasteryGuild;
using GamesByMalcs.Melvor2.Conditions;
using GamesByMalcs.Melvor2.Data.Items;
using GamesByMalcs.Melvor2.Entities.Fishing;
using MasterPlanner.Core;
using MasterPlanner.GameIntegration;
using MelvorModLoader;

namespace MasterPlanner;

internal sealed partial class MasteryPlan
{
    private sealed class FishingLevelRequest(Game game, ActiveMasteryGuildTask task, GatheringObjective objective,
        FishingEntity skill, int selected, FishingBaitComponent? bait, Item? item, long stock)
    {
        public Game Game { get; } = game;
        public ActiveMasteryGuildTask Task { get; } = task;
        public GatheringObjective Objective { get; } = objective;
        public FishingEntity Skill { get; } = skill;
        public int Selected { get; } = selected;
        public string? SelectedId => Selected == 0 ? null : Objective.Choices[Selected - 1].Id;
        public FishingBaitComponent? Bait { get; } = bait;
        public Item? NativeBait { get; } = bait?.SelectedBait;
        public long NativeStock { get; } = bait?.SelectedBait is { } native ? bait.Inventory.GetQuantity(native) : 0;
        public Item? Item { get; } = item;
        public long Stock { get; } = stock;
        public double Xp { get; } = skill.Experience.Xp;
        public int Level { get; } = skill.Experience.Level;
        public int LevelCap { get; } = skill.Experience.LevelCap;
        public double? Target { get; } = objective.FishingLevel <= skill.Experience.LevelCap &&
            Math.Min(skill.Experience.LevelCap, skill.Experience.Table.GetLevelFromXp(skill.Experience.Xp)) == skill.Experience.Level
            ? skill.Experience.Table.GetXpForLevel(objective.FishingLevel!.Value) : null;
        public double Cap { get; } = skill.Experience.Table.GetXpForLevel(skill.Experience.LevelCap);
        public List<FishingLevelChoice> Choices { get; } = [];
        public List<object?> Inputs { get; } = [selected, item?.Id, stock, skill.Experience.Xp, skill.Experience.LevelCap];
        public IEnumerator<FishingLevelChoice>? Capture { get; set; }
    }

    private sealed record FishingLevelChoice(GatheringChoice Choice, bool Locked, IReadOnlyList<RecipeRequirement> Requirements,
        double? UnlockXp, double? Award, ProductionChainCalculator.FishingLevelStats? Stats);

    private FishingLevelRequest? _fishingLevelRequest;
    private OpeningRankingWork<FishingLevelRequest, ProductionChainCalculator.FishingLevelRoute>? _fishingLevelWork;

    private static Objective? ReadFishingLevelObjective(ActiveMasteryGuildTask task)
    {
        if (task.Task is not { Goal: null, TriggerGoal: null } definition ||
            task.ConditionGoal is not LevelCondition { Component.Entity: FishingEntity skill } condition ||
            !ReferenceEquals(condition.Component, skill.Experience) ||
            !ProductionChainCalculator.IsFishingLevelObjective(condition.Level) ||
            !skill.MasteryGuild.ActiveTasks.TryGetValue(definition, out var assigned) || !ReferenceEquals(task, assigned))
            return null;
        return FishingObjective(skill.Action, "level", $"Reach Fishing Level {condition.Level}", condition.Level);
    }

    private static Objective? FishingObjective(FishingActionComponent action, string unit, string title, int? level = null)
    {
        var choices = action.Config.Recipes.Where(recipe => !GatheringSourceReader.IsQuestFishingRecipe(recipe) &&
                !ArtisanRecipeReader.HasQuestRequirements(FishingLevelRequirements(recipe,
                    action.Recipes.GetValueOrDefault(recipe))))
            .DistinctBy(recipe => recipe.Id, StringComparer.Ordinal)
            .Select(recipe => new GatheringChoice(recipe.Id, recipe.DisplayName.Text, recipe.Icon)).ToArray();
        return choices.Length == 0 ? null : new(title, ShowRecipeChoice: true,
            Gathering: new(action.Entity.Id, unit, choices, FishingLevel: level));
    }

    private static ConditionGroup?[] FishingLevelRequirements(FishingRecipe recipe, ActiveFishingRecipe? wrapper)
    {
        var location = wrapper?.Location ?? recipe.Location;
        return [recipe.Requirements, recipe.DisplayRequirements, location?.Requirements, location?.DisplayRequirements];
    }

    private void RefreshFishingLevel(Game game, ActiveMasteryGuildTask task, GatheringObjective objective)
    {
        if (_fishingLevelRequest is not null ||
            !game.Entities.TryGetObjectById(objective.SkillId, out var entity) ||
            entity is not FishingEntity { Experience.Table: not null } skill || _productionView is not { } view)
            return;
        var bait = FishingBaitReader.FindComponent(skill.Action);
        var item = SetFishingBaitChoices(view, bait);
        var request = new FishingLevelRequest(game, task, objective, skill, _selectedRecipe, bait, item,
            item is null ? 0 : bait!.Inventory.GetQuantity(item));
        request.Capture = CaptureFishingLevel(request).GetEnumerator();
        _fishingLevelRequest = request;
        _window?.ShowContent();
        if (_lastInputs is null && request.Selected == 0)
        {
            _productionView?.SetRecipeOptions([("Recommended Route", null), .. objective.Choices.Select(choice =>
                (choice.Name, choice.Icon))], 0);
            _productionView?.SetFindingBestMethod(true);
        }
        PlannerTree.ProcessFrame += PollFishingLevel;
    }

    private static IEnumerable<FishingLevelChoice> CaptureFishingLevel(FishingLevelRequest request)
    {
        var action = request.Skill.Action;
        var recipes = NativeResourceCatalog.For(request.Game).FishingDefinitions(action);
        var rewardOnlyBait = RewardOnly(request.Item, request.Stock) && RewardOnly(request.NativeBait, request.NativeStock);
        bool RewardOnly(Item? item, long stock) => stock <= 0 || item is null || FishingBaitReader.AffectsOnlyRewards(action, item);
        foreach (var choice in request.Objective.Choices)
        {
            if (!recipes.TryGetValue(choice.Id, out var recipe))
            {
                yield return new(choice, true, [], null, null, null);
                continue;
            }
            var wrapper = action.Recipes.GetValueOrDefault(recipe);
            var groups = FishingLevelRequirements(recipe, wrapper);
            var quest = GatheringSourceReader.IsQuestFishingRecipe(recipe) || ArtisanRecipeReader.HasQuestRequirements(groups);
            var locked = quest || groups.Any(group => group?.AreMet == false);
            var active = !quest && (request.SelectedId is null || request.SelectedId == choice.Id);
            var requirements = locked ? ArtisanRecipeReader.ReadRequirements(groups)?.UnmetConditions ?? [] : [];
            var unlock = active ? FishingUnlockXp(request, groups) : null;
            var interval = active ? wrapper?.Stats?.Interval?.Value : null;
            var milliseconds = FishingBaitRates.CastInterval(interval?.Item1, interval?.Item2);
            var xp = active ? wrapper?.Stats?.Experience?.XpToAdd?.Value : null;
            ProductionChainCalculator.FishingLevelStats? stats = rewardOnlyBait && milliseconds is > 0
                ? request.Item is not null && request.Stock > 0 ? new(milliseconds, request.Item.Id, milliseconds) : new(milliseconds)
                : null;
            yield return new(choice, locked, requirements, unlock, xp, stats);
        }
    }

    private static double? FishingUnlockXp(FishingLevelRequest request, ConditionGroup?[] groups)
    {
        var experience = request.Skill.Experience;
        var threshold = 0d;
        foreach (var group in groups.OfType<ConditionGroup>().Where(group => !group.AreMet))
        {
            var projected = Progression.UnlockXp(group.Conditions.Select(condition =>
                new ProgressionGate(condition.IsOr, condition.IsMet,
                    condition is LevelCondition level && ReferenceEquals(level.Component, experience) &&
                    level.Level > request.Level && level.Level <= request.LevelCap
                        ? experience.Table.GetXpForLevel(level.Level) : null)).ToArray());
            if (projected is null || projected <= request.Xp)
                return null;
            threshold = Math.Max(threshold, projected.Value);
        }
        return threshold;
    }

    private bool IsCurrentFishingLevel(FishingLevelRequest request)
    {
        var samePlan = !GameAccess.IsComputingOffline && !_complete && _window is { Visible: true } &&
            request.Game.IsSaveLoaded && ReferenceEquals(request.Game, GameAccess.CurrentGame) &&
            _selection is { } selection && ReferenceEquals(selection.Task, request.Task) &&
            ReferenceEquals(selection.Objective.Gathering, request.Objective) &&
            request.Selected == _selectedRecipe && !request.Task.IsComplete &&
            request.LevelCap == request.Skill.Experience.LevelCap &&
            ReferenceEquals(request.NativeBait, request.Bait?.SelectedBait);
        // Level changes and native bait depletion can alter stats between slices.
        // Once captured, XP and stock changes belong to the next refresh.
        (int Level, long NativeBait)? liveProfile = samePlan && request.Capture is not null
            ? (request.Skill.Experience.Level, request.NativeBait is { } native
                ? request.Bait!.Inventory.GetQuantity(native) : 0)
            : null;
        return FishingLevelCaptureProfile.CanContinue(samePlan, (request.Level, request.NativeStock), liveProfile);
    }

    private void PollFishingLevel()
    {
        if (_fishingLevelRequest is not { } request)
            return;
        try
        {
            if (!IsCurrentFishingLevel(request))
            {
                StopFishingLevel();
                if (!GameAccess.IsComputingOffline && ReferenceEquals(request.Game, GameAccess.CurrentGame))
                    RefreshPlan(request.Game);
                return;
            }
            if (_fishingLevelWork is { } work)
            {
                if (!work.Task.IsCompleted)
                    return;
                var result = work.Task.GetAwaiter().GetResult();
                StopFishingLevel();
                RenderFishingLevel(request, result);
                _lastInputs = request.Inputs;
                _nextCheck = Godot.Time.GetTicksMsec() + CheckInterval;
                return;
            }
            var start = Stopwatch.GetTimestamp();
            while (request.Capture is { } capture && InRankingCaptureSlice(start))
            {
                if (capture.MoveNext())
                {
                    request.Choices.Add(capture.Current);
                    request.Inputs.Add((capture.Current.Choice.Id, capture.Current.Locked, capture.Current.UnlockXp,
                        capture.Current.Award, capture.Current.Stats));
                    request.Inputs.AddRange(capture.Current.Requirements);
                    continue;
                }
                capture.Dispose();
                request.Capture = null;
            }
            if (request.Capture is not null)
                return;
            if (_lastInputs?.SequenceEqual(request.Inputs) == true)
            {
                StopFishingLevel();
                return;
            }
            var selected = request.SelectedId;
            var methods = request.Choices.Where(choice => choice.Award is > 0 and < double.PositiveInfinity && choice.Stats is not null)
                .Select(choice => new ProgressionMethod<ProductionChainCalculator.FishingLevelStats>(
                    choice.Choice.Id, choice.UnlockXp, new(choice.Award!.Value, choice.Stats!))).ToArray();
            var inventory = new ProductionInventory(null, itemBalances: request.Item is { } item
                ? new Dictionary<string, long> { [item.Id] = request.Stock } : null);
            var (current, target, cap) = (request.Xp, request.Target, request.Cap);
            _fishingLevelWork = StartOpeningRanking(request, token => target is { } goal
                ? ProductionChainCalculator.ForecastFishingLevel(methods, inventory, current, goal, cap, selected, token) : null);
        }
        catch (Exception ex)
        {
            StopFishingLevel();
            ReportErrorOnce("fishing-level", "forecasting Fishing levels", ex);
            _window?.SetDetails("Fishing level estimate unavailable.");
        }
    }

    private void StopFishingLevel()
    {
        if (_fishingLevelRequest is not { } request)
            return;
        _fishingLevelRequest = null;
        PlannerTree.ProcessFrame -= PollFishingLevel;
        request.Capture?.Dispose();
        if (_fishingLevelWork is { } work)
        {
            _fishingLevelWork = null;
            work.Cancellation.Cancel();
            _ = work.Task.ContinueWith(task =>
            {
                _ = task.Exception;
                work.Cancellation.Dispose();
            }, TaskScheduler.Default);
        }
        _productionView?.SetFindingBestMethod(false);
    }

    private void RenderFishingLevel(FishingLevelRequest request, ProductionChainCalculator.FishingLevelRoute? result)
    {
        if (_productionView is not { } view)
            return;
        var goal = request.Objective.FishingLevel!.Value;
        var activityId = request.SelectedId ?? (result is { Steps.Count: > 0 } ? result.Steps[0].ActivityId : null);
        var activity = request.Choices.FirstOrDefault(choice => choice.Choice.Id == activityId);
        var route = result is not null ? ProductionPlanLabels.LevelRouteRows(
            result.Steps.Select(step => (step.ActivityId, request.Choices.First(choice => choice.Choice.Id == step.ActivityId).Choice.Name,
                (double)step.Actions, step.StartXp, step.EndXp)).ToArray(),
            request.Choices.Select(choice => choice.UnlockXp).OfType<double>().ToArray(),
            request.Skill.Experience.Table.GetLevelFromXp, request.Level, goal, result.Steps.Select(step => step.Materials).ToArray()) : null;
        var baitNote = request.Item is { } bait && result?.BaitUsed.GetValueOrDefault(bait.Id) is > 0 and var used
            ? $"Uses {used:N0} {bait.DisplayName.GetPluralText(used == 1 ? 1 : 2)}." : null;
        var partial = request.Choices.Any(choice => (choice.UnlockXp < request.Target || !choice.Locked) &&
            (choice.Stats is null || choice.Award is not (> 0 and < double.PositiveInfinity)));
        view.RenderFishingLevelRoute(request.Game, request.Skill.DisplayName.Text, request.Skill.Icon,
            $"Current level {request.Level:N0} / {goal:N0}",
            [("Recommended Route", null), .. request.Choices.Select(choice =>
                (choice.Locked ? $"{choice.Choice.Name} (Locked)" : choice.Choice.Name, choice.Choice.Icon))],
            request.Selected, activity?.Choice.Name, activity?.Choice.Icon, result?.Duration, result?.Steps.Sum(step => step.Actions),
            activity?.Locked == true, activity?.Requirements ?? [], route, route is null ? baitNote : null, partial);
        _window?.SetDetails("");
        _window?.ShowContent();
    }
}
