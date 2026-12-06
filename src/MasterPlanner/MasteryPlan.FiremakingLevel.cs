// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.Experience;
using GamesByMalcs.Melvor2.Components.MasteryGuild;
using GamesByMalcs.Melvor2.Entities.Firemaking;
using GamesByMalcs.Melvor2.Entities.Cooking;
using MasterPlanner.Core;
using MasterPlanner.GameIntegration;
using MelvorModLoader;

namespace MasterPlanner;

internal sealed partial class MasteryPlan
{
    private sealed record FiremakingLevelRequest(Game Game, ActiveMasteryGuildTask Task, Objective Objective,
        ExperienceComponent Experience, double Current, double Target, double Cap, int LevelCap,
        CalculationModel Model, string? FixedRecipe, bool UseBankedMaterials)
    {
        public List<ProductionChainCalculator.LevelRecipe> Methods { get; } = [];
        public List<ProductionChainCalculator.CookingLevelRecipe> CookingMethods { get; } = [];
        public ProductionChainCalculator.CookingLevelThreshold[] CookingThresholds { get; set; } = [];
        public bool MissingCookingMethods { get; set; }
        public Func<bool>? CurrentCookingSupplies { get; set; }
        public IEnumerator<ProductionPlanRequest?>? Capture { get; set; }
        public ProductionPlanRequest? Snapshot { get; set; }
    }

    private sealed record FiremakingLevelResult(ProductionChainCalculator.LevelForecast? Forecast, object?[] Inputs, bool Unchanged);
    private FiremakingLevelRequest? _firemakingLevelRequest;
    private OpeningRankingWork<FiremakingLevelRequest, FiremakingLevelResult>? _firemakingLevelWork;
    private object?[]? _lastLevelInputs;

    private static Objective? ReadFiremakingLevelObjective(ActiveMasteryGuildTask task)
    {
        if (task.Task is not { Goal: null, TriggerGoal: null } definition ||
            task.ConditionGoal is not LevelCondition { Component.Entity: FiremakingEntity skill, Level: 10 or 30 or 60 or 80 or 92 or 99 } level ||
            !ReferenceEquals(level.Component, skill.Experience) ||
            !skill.MasteryGuild.ActiveTasks.TryGetValue(definition, out var assigned) || !ReferenceEquals(assigned, task))
            return null;
        return new($"Reach Firemaking Level {level.Level}", Recipes: FiremakingRecipeReader.LevelRecipes(skill.Action).ToArray(),
            ShowRecipeChoice: true, FiremakingLevel: level.Level);
    }

    private void RefreshFiremakingLevel(Game game, ActiveMasteryGuildTask task, Objective objective)
    {
        if (_firemakingLevelRequest is not null || _productionView is not { } view ||
            task.ConditionGoal is not LevelCondition { Component.Entity: FiremakingEntity or CookingEntity } level)
            return;
        SetArtisanOptions(view, objective);
        view.ShowBankedMaterialsOption(_recipeSelection.UseBankedMaterials);
        var experience = (ExperienceComponent)level.Component;
        var table = experience.Table;
        if (table is null || level.Level > experience.LevelCap || !double.IsFinite(experience.Xp) ||
            Math.Min(experience.LevelCap, table.GetLevelFromXp(experience.Xp)) != experience.Level)
        {
            view.ShowLevelForecastUnavailable(objective.CookingLevel.HasValue);
            _window?.ShowContent();
            return;
        }

        var request = new FiremakingLevelRequest(game, task, objective, experience, experience.Xp,
            table.GetXpForLevel(level.Level), table.GetXpForLevel(experience.LevelCap), experience.LevelCap,
            view.Model, _selection is { } selection && !UsesRecommendedRecipe(selection.Id, objective)
                ? objective.Recipes![_selectedRecipe].Id : null, view.UseBankedMaterials);
        request.Capture = level.Component.Entity is CookingEntity cooking ? CaptureCookingLevel(request, cooking).GetEnumerator() :
            CaptureFiremakingLevel(request, (FiremakingEntity)level.Component.Entity).GetEnumerator();
        _firemakingLevelRequest = request;
        view.SetFindingBestMethod(_lastLevelInputs is null);
        _window?.ShowContent();
        PlannerTree.ProcessFrame += PollFiremakingLevel;
    }

    private static IEnumerable<ProductionPlanRequest?> CaptureFiremakingLevel(FiremakingLevelRequest request, FiremakingEntity skill)
    {
        foreach (var recipe in request.Objective.Recipes!.OfType<FiremakingRecipe>())
        {
            var groups = ArtisanRecipeReader.RequirementGroups(recipe, false).Concat(ArtisanRecipeReader.RequirementGroups(recipe, true));
            double? unlock = 0;
            foreach (var group in groups.Where(group => !group.AreMet))
            {
                var xp = WoodcuttingRoutes.UnlockXp(group.Conditions.Select(condition => new WoodcuttingRoutes.UnlockCondition(
                    condition.IsOr, condition.IsMet, condition is LevelCondition gate && ReferenceEquals(gate.Component, request.Experience) &&
                        gate.Level <= request.LevelCap ? request.Experience.Table.GetXpForLevel(gate.Level) : null)).ToArray());
                unlock = xp.HasValue && unlock.HasValue ? Math.Max(unlock.Value, xp.Value) : null;
            }
            if (skill.Action.ActiveRecipes.GetValueOrDefault(recipe)?.Stats is { } stats &&
                stats.Experience?.XpToAdd?.Value is > 0 and < double.PositiveInfinity and var award &&
                stats.Interval?.Value is >= 0 and < double.PositiveInfinity and var interval && stats.ItemCost is not null)
            {
                var inputs = stats.ItemCost.Values.Select(node => ArtisanRecipeReader.ReadItem(node.Value)).ToArray();
                var costs = stats.CurrencyCost?.Values.Select(node => ArtisanRecipeReader.ReadCurrency(node.Value)).ToArray();
                if (costs is not null && inputs.Any(input => input.Quantity > 0))
                {
                    var effective = new EffectiveArtisanRecipeStats(inputs, costs, [], interval, 1, 0, stats.PreservationChance?.Total?.Value, 0);
                    var prerequisites = ArtisanRecipeReader.ReadRequirements(recipe, false)?.UnmetConditions ?? [];
                    var display = ArtisanRecipeReader.ReadRequirements(recipe, true)?.UnmetConditions ?? [];
                    request.Methods.Add(new(recipe.Id, recipe.Ingredients.Items[0].Item.Id, award, unlock, effective,
                        [.. prerequisites, .. display]));
                }
            }
            yield return null;
        }
        if (request.Methods.FirstOrDefault() is { } first)
            foreach (var step in ProductionPlanRequestReader.Capture(request.Game, new(first.ItemId, 1), model: request.Model,
                additionalAcquisitionItems: request.Methods.SelectMany(method => method.Stats.ItemCosts!).Select(cost => cost.ItemId),
                additionalCurrencies: request.Methods.SelectMany(method => method.Stats.CurrencyCosts!).Select(cost => cost.CurrencyId)))
                yield return step;
    }

    private bool CurrentFiremakingLevel(FiremakingLevelRequest request) => !GameAccess.IsComputingOffline && !_complete &&
        request.Game.IsSaveLoaded && ReferenceEquals(request.Game, GameAccess.CurrentGame) && _window is { Visible: true } &&
        _selection is { } selection && ReferenceEquals(selection.Task, request.Task) && !request.Task.IsComplete &&
        (UsesRecommendedRecipe(selection.Id, selection.Objective) ? null : selection.Objective.Recipes![_selectedRecipe].Id) == request.FixedRecipe &&
        request.UseBankedMaterials == _productionView?.UseBankedMaterials &&
        request.Model == _productionView?.Model && request.Current == request.Experience.Xp && request.LevelCap == request.Experience.LevelCap &&
        request.CurrentCookingSupplies?.Invoke() != false;

    private void PollFiremakingLevel()
    {
        if (_firemakingLevelRequest is not { } request)
            return;
        try
        {
            if (!CurrentFiremakingLevel(request))
            {
                StopFiremakingLevel();
                _nextCheck = 0;
                return;
            }
            if (_firemakingLevelWork is { } work)
            {
                if (!work.Task.IsCompleted)
                    return;
                var result = work.Task.GetAwaiter().GetResult();
                StopFiremakingLevel();
                if (result is { Unchanged: false })
                {
                    _lastLevelInputs = result.Inputs;
                    RenderFiremakingLevel(request, result.Forecast);
                }
                else if (result?.Unchanged == true)
                    _productionView?.RefreshOwnedMaterials();
                return;
            }

            var slice = Stopwatch.GetTimestamp();
            while (request.Capture is { } capture && InRankingCaptureSlice(slice))
            {
                if (capture.MoveNext()) request.Snapshot = capture.Current;
                else { capture.Dispose(); request.Capture = null; }
            }
            if (request.Capture is not null)
                return;
            if (request.Snapshot is not { } snapshot)
            {
                StopFiremakingLevel();
                RenderFiremakingLevel(request, null);
                return;
            }
            var methods = request.Methods.ToArray();
            var cooking = request.CookingMethods.ToArray();
            var thresholds = request.CookingThresholds;
            var isCooking = request.Objective.CookingLevel.HasValue;
            var previous = _lastLevelInputs;
            _firemakingLevelWork = StartOpeningRanking(request, token =>
            {
                var inputs = new List<object?> { request.Current, request.Target, request.Cap, request.Model, request.FixedRecipe, request.UseBankedMaterials };
                if (isCooking)
                {
                    inputs.Add(request.MissingCookingMethods);
                    inputs.AddRange(thresholds);
                    foreach (var method in cooking)
                    {
                        inputs.Add((method.ProficiencyWithoutSupplies, method.Difficulty, method.Recipe.Stats.Cooking));
                        inputs.AddRange(method.Supplies);
                    }
                }
                foreach (var method in methods)
                {
                    inputs.Add((method.Id, method.Xp, method.UnlockXp, method.Stats.RawInterval, method.Stats.RawPreservation));
                    inputs.AddRange(method.Stats.ItemCosts!);
                    inputs.AddRange(method.Stats.CurrencyCosts!);
                    inputs.AddRange(method.Prerequisites);
                    if (request.UseBankedMaterials)
                        foreach (var cost in method.Stats.ItemCosts!)
                            inputs.Add(snapshot.Inventory.GetItemQuantity(cost.ItemId));
                    foreach (var cost in method.Stats.CurrencyCosts!)
                        inputs.Add(snapshot.Inventory.GetCurrencyQuantity(cost.CurrencyId));
                }
                inputs.AddRange(ProductionChainCalculator.CaptureInputs(snapshot,
                    methods.SelectMany(method => method.Stats.ItemCosts!).Select(cost => cost.ItemId)
                        .Distinct(StringComparer.Ordinal).Select(item => new ProductionTarget(item, 1)).ToArray(), token));
                var unchanged = previous?.SequenceEqual(inputs) == true;
                var forecast = unchanged ? null : isCooking ? ProductionChainCalculator.ForecastCookingLevel(snapshot, cooking, thresholds,
                    request.Current, request.Target, request.Cap, request.FixedRecipe, token, request.UseBankedMaterials) :
                    ProductionChainCalculator.ForecastLevel(snapshot, methods,
                    request.Current, request.Target, request.Cap, request.FixedRecipe, token, request.UseBankedMaterials);
                return new FiremakingLevelResult(forecast, inputs.ToArray(), unchanged);
            });
        }
        catch (Exception ex)
        {
            StopFiremakingLevel();
            _productionView?.ShowLevelForecastUnavailable(request.Objective.CookingLevel.HasValue);
            _window?.ShowContent();
            ReportErrorOnce("firemaking-level", "forecasting Firemaking levels", ex);
        }
    }

    private void StopFiremakingLevel()
    {
        if (_firemakingLevelRequest is not { } request)
            return;
        _firemakingLevelRequest = null;
        PlannerTree.ProcessFrame -= PollFiremakingLevel;
        request.Capture?.Dispose();
        if (_firemakingLevelWork is { } work)
        {
            _firemakingLevelWork = null;
            work.Cancellation.Cancel();
            _ = work.Task.ContinueWith(task => { _ = task.Exception; work.Cancellation.Dispose(); },
                System.Threading.Tasks.TaskScheduler.Default);
        }
        _productionView?.SetFindingBestMethod(false);
    }

    private void RenderFiremakingLevel(FiremakingLevelRequest request, ProductionChainCalculator.LevelForecast? forecast)
    {
        if (_productionView is not { } view || forecast is null)
        {
            _productionView?.ShowLevelForecastUnavailable(request.Objective.CookingLevel.HasValue);
            _window?.ShowContent();
            return;
        }
        var level = request.Experience.Level;
        var table = request.Experience.Table;
        double? fraction = null;
        if (forecast.BankedXp is { } xp)
        {
            var attained = Math.Min(request.LevelCap, table.GetLevelFromXp(xp));
            fraction = attained == request.LevelCap ? attained : ProductionPlanLabels.FractionalLevel(attained, xp,
                table.GetXpForLevel(attained), table.GetXpForLevel(attained + 1));
        }
        var recipe = request.Objective.Recipes!.FirstOrDefault(option => option.Id == forecast.Plan.RecipeId);
        var targetLevel = (request.Objective.CookingLevel ?? request.Objective.FiremakingLevel)!.Value;
        var cooking = request.Objective.CookingLevel.HasValue;
        var rows = request.FixedRecipe is null ? ProductionPlanLabels.LevelRouteRows(forecast.Steps.Select(step =>
            (step.RecipeId, request.Objective.Recipes!.First(option => option.Id == step.RecipeId).DisplayName.Text,
                (double)step.Actions, step.StartXp, step.EndXp)).ToArray(),
            request.Methods.Select(method => method.UnlockXp).OfType<double>().ToArray(),
            table.GetLevelFromXp, level, targetLevel) : [];
        var fixedNote = request.FixedRecipe is not null && recipe is not null && forecast.Steps is [var fixedStep]
            ? $"{recipe.DisplayName.Text} × {fixedStep.Actions:N0}" : null;
        if (cooking)
            fixedNote = string.Join("\n", new[] { fixedNote,
                request.CookingMethods.Any(method => method.Supplies.Count > 0) ? "Equipment timing assumes one dose per eligible attempt." : null,
                request.MissingCookingMethods ? "Some recipes could not be estimated with the current equipment or statistics." : null }
                .OfType<string>()).Trim();
        view.Render(request.Game, new(forecast.Plan.Id, 1), forecast.Plan, false, string.IsNullOrEmpty(fixedNote) ? null : fixedNote,
            recipe is null ? null : ProductionPlanView.GetRecipeIcon(recipe), false,
            levelProgress: new(cooking ? "Cooking" : "Firemaking", level, targetLevel, fraction,
                ProductionPlanLabels.BankedProgressFraction(request.Current, request.Target, forecast.BankedXp), rows));
        SetArtisanOptions(view, request.Objective);
        _window?.ShowContent();
    }
}
