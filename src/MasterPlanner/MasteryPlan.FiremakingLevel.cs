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
using GamesByMalcs.Melvor2.Entities.Smithing;
using GamesByMalcs.Melvor2.Entities.Crafting;
using GamesByMalcs.Melvor2.Entities.Fletching;
using GamesByMalcs.Melvor2.Entities.Runecrafting;
using GamesByMalcs.Melvor2.Entities.Beastcrafting;
using GamesByMalcs.Melvor2.Entities.Herblore;
using MasterPlanner.Core;
using MasterPlanner.GameIntegration;
using MelvorModLoader;

namespace MasterPlanner;

internal sealed partial class MasteryPlan
{
    private sealed record FiremakingLevelRequest(Game Game, ActiveMasteryGuildTask Task, Objective Objective,
        ExperienceComponent Experience, double Current, double Target, double Cap, int StartLevel, int LevelCap,
        CalculationModel Model, string? FixedRecipe, bool UseBankedMaterials)
    {
        public List<ProductionChainCalculator.LevelRecipe> Methods { get; } = [];
        public List<ProductionChainCalculator.CookingLevelRecipe> CookingMethods { get; } = [];
        public ProductionChainCalculator.CookingLevelThreshold[] CookingThresholds { get; set; } = [];
        public bool SmithingAnvilAvailable { get; set; }
        public bool? SmithingAnvilOverride { get; init; }
        public List<ProductionChainCalculator.LevelRecipe> SmithingAnvilMethods { get; } = [];
        public LevelSupplySnapshot Supplies { get; set; } = new([]);
        public Func<bool>? CaptureProfileIsCurrent { get; set; }
        public IEnumerator<ProductionPlanRequest?>? Capture { get; set; }
        public ProductionPlanRequest? Snapshot { get; set; }
    }

    private sealed record FiremakingLevelResult(ProductionChainCalculator.LevelForecast? Forecast, object?[] Inputs, bool Unchanged, bool UsesAnvil = false);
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
            task.ConditionGoal is not LevelCondition { Component.Entity: FiremakingEntity or CookingEntity or SmithingEntity or CraftingEntity or FletchingEntity or RunecraftingEntity or BeastcraftingEntity or HerbloreEntity } level)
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
            table.GetXpForLevel(level.Level), table.GetXpForLevel(experience.LevelCap), experience.Level, experience.LevelCap,
            view.Model, _selection is { } selection && !UsesRecommendedRecipe(selection.Id, objective)
                ? objective.Recipes![_selectedRecipe].Id : null, view.UseBankedMaterials) { SmithingAnvilOverride = _sacrificialAnvilOverride };
        request.Capture = (level.Component.Entity switch
        {
            CookingEntity cooking => CaptureCookingLevel(request, cooking),
            SmithingEntity smithing => CaptureSmithingLevel(request, smithing),
            CraftingEntity crafting => CaptureStepArtisanLevel(request, crafting.Action, crafting.Toolbelt),
            FletchingEntity fletching => CaptureStepArtisanLevel(request, fletching.Action, fletching.Toolbelt),
            RunecraftingEntity rune => CaptureStepArtisanLevel(request, rune.Action, rune.Toolbelt),
            BeastcraftingEntity beast => CaptureStepArtisanLevel(request, beast.Action, beast.Toolbelt),
            HerbloreEntity herblore => CaptureHerbloreLevel(request, herblore),
            FiremakingEntity firemaking => CaptureFiremakingLevel(request, firemaking),
            _ => throw new InvalidOperationException("Unknown artisan level objective.")
        }).GetEnumerator();
        _firemakingLevelRequest = request;
        view.SetFindingBestMethod(_lastLevelInputs is null);
        _window?.ShowContent(resultReady: false);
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
                    var effective = FiremakingRecipeReader.ReadSupplies(skill, recipe, stats,
                        new EffectiveArtisanRecipeStats(inputs, costs, [], interval, 1, 0, stats.PreservationChance?.Total?.Value, 0), request.Game);
                    var prerequisites = ArtisanRecipeReader.ReadRequirements(recipe, false)?.UnmetConditions ?? [];
                    var display = ArtisanRecipeReader.ReadRequirements(recipe, true)?.UnmetConditions ?? [];
                    request.Methods.Add(new(recipe.Id, recipe.Ingredients.Items[0].Item.Id, award, unlock, effective,
                        [.. prerequisites, .. display]) { OrdinaryXp = award });
                }
            }
            yield return null;
        }
        if (request.Methods.FirstOrDefault() is { } first)
            foreach (var step in ProductionPlanRequestReader.Capture(request.Game, new(first.ItemId, 1) { SourceSkillId = "MelvorBase:Firemaking" }, model: request.Model,
                additionalAcquisitionItems: request.Methods.SelectMany(method => method.Stats.ItemCosts!).Select(cost => cost.ItemId),
                additionalCurrencies: request.Methods.SelectMany(method => method.Stats.CurrencyCosts!).Select(cost => cost.CurrencyId)))
                yield return step;
    }

    private bool CurrentFiremakingLevel(FiremakingLevelRequest request) => !GameAccess.IsComputingOffline && !_complete &&
        request.Game.IsSaveLoaded && ReferenceEquals(request.Game, GameAccess.CurrentGame) && _window is { Visible: true } &&
        _selection is { } selection && ReferenceEquals(selection.Task, request.Task) && !request.Task.IsComplete &&
        (UsesRecommendedRecipe(selection.Id, selection.Objective) ? null : selection.Objective.Recipes![_selectedRecipe].Id) == request.FixedRecipe &&
        request.UseBankedMaterials == _productionView?.UseBankedMaterials &&
        request.Model == _productionView?.Model && request.LevelCap == request.Experience.LevelCap &&
        request.Experience.Xp is var xp && xp >= request.Current && xp < request.Target &&
        request.SmithingAnvilOverride == _sacrificialAnvilOverride;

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
                // Progress, bank balances and equipped supplies can change while Core
                // runs. Publish the captured forecast, then refresh on the usual cycle.
                var result = work.Task.GetAwaiter().GetResult();
                StopFiremakingLevel();
                _nextCheck = Godot.Time.GetTicksMsec() + CheckInterval;
                if (result is { Unchanged: false })
                {
                    _lastLevelInputs = result.Inputs;
                    RenderFiremakingLevel(request, result.Forecast, result.UsesAnvil);
                }
                else if (result?.Unchanged == true)
                    _productionView?.RefreshOwnedMaterials();
                return;
            }

            // Level and loadout changes can alter native stats between capture slices.
            // XP within the same level and doses spent without a stat change are safe.
            if (request.StartLevel != request.Experience.Level || request.CaptureProfileIsCurrent?.Invoke() == false)
            {
                StopFiremakingLevel();
                _nextCheck = 0;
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
                var inputs = new List<object?> { request.Current, request.Target, request.Cap, request.StartLevel, request.Model,
                    request.FixedRecipe, request.UseBankedMaterials };
                request.Supplies.AddCacheInputs(inputs);
                if (isCooking)
                {
                    inputs.AddRange(thresholds);
                    foreach (var method in cooking)
                    {
                        inputs.Add((method.ProficiencyWithoutSupplies, method.Difficulty, method.Recipe.Stats.Cooking));
                        inputs.AddRange(method.Supplies);
                        inputs.AddRange(method.OptionalSupplies);
                    }
                }
                foreach (var method in methods)
                {
                    inputs.Add((method.Id, method.Xp, method.UnlockXp, method.Stats.RawInterval, method.Stats.RawPreservation));
                    if (method.Stats.FiremakingSupply is { } firemaking)
                    {
                        inputs.AddRange(firemaking.Charges);
                        foreach (var phase in firemaking.Phases)
                            inputs.Add((phase.Interval, phase.Preservation, phase.Doubling));
                    }
                    if (method.Stats.SmithingOptimization?.Firemaking is { } firemakingOptions)
                    {
                        inputs.Add((firemakingOptions.BaseInterval, firemakingOptions.Tick, firemakingOptions.Flat,
                            firemakingOptions.Percent, firemakingOptions.Preservation, firemakingOptions.Doubling));
                        inputs.AddRange(firemakingOptions.Options);
                    }
                    if (method.TracksPreparationXp)
                    {
                        inputs.Add((method.Stats.Steps, method.Stats.RawStepSkipping, method.Stats.RawDoubling, method.SmithingSupply,
                            method.Stats.RuneSupply, method.Stats.SmithingScarstone, method.Stats.ConsumableTimingLimitation));
                        if (method.Stats.SmithingOptimization is { } smithingProfile)
                        {
                            inputs.AddRange(smithingProfile.Potions);
                            inputs.Add(smithingProfile.Scarstone);
                            inputs.AddRange(smithingProfile.Chisels);
                            foreach (var tool in smithingProfile.Chisels) inputs.Add(snapshot.Inventory.GetItemQuantity(tool.SupplyId));
                            foreach (var potion in smithingProfile.Potions)
                                inputs.Add(snapshot.Inventory.GetItemQuantity(potion.Id));
                            if (smithingProfile.Scarstone is not null)
                                inputs.Add(snapshot.Inventory.GetItemQuantity(SmithingScarstoneSupply.ItemId));
                        }
                        inputs.AddRange(method.Stats.Products ?? []);
                    }
                    inputs.AddRange(method.Stats.ItemCosts!);
                    inputs.AddRange(method.Stats.CurrencyCosts!);
                    inputs.AddRange(method.Prerequisites);
                    inputs.Add(method.Stats.Herblore);
                    inputs.Add(method.Stats.HerbloreSupply);
                    inputs.Add(method.Stats.HerbloreCatalyst);
                    inputs.AddRange(method.ProducedGates);
                    if (request.UseBankedMaterials)
                        foreach (var cost in method.Stats.ItemCosts!)
                            inputs.Add(snapshot.Inventory.GetItemQuantity(cost.ItemId));
                    foreach (var cost in method.Stats.CurrencyCosts!)
                        inputs.Add(snapshot.Inventory.GetCurrencyQuantity(cost.CurrencyId));
                }
                inputs.AddRange(ProductionChainCalculator.CaptureInputs(snapshot,
                    methods.SelectMany(method => method.Stats.ItemCosts!).Select(cost => cost.ItemId)
                        .Concat(methods.SelectMany(method => method.Stats.SmithingOptimization?.Potions ?? []).Select(option => option.Id))
                        .Concat(methods.SelectMany(method => method.Stats.SmithingOptimization?.Chisels ?? []).Select(tool => tool.SupplyId))
                        .Concat(methods.SelectMany(method => method.Stats.SmithingOptimization?.Firemaking?.Options ?? [])
                            .Select(option => option.Charge.ItemId))
                        .Distinct(StringComparer.Ordinal).Select(item => new ProductionTarget(item, 1)).ToArray(), token));
                var smithing = request.Objective.SmithingLevel.HasValue;
                if (smithing)
                {
                    inputs.Add((request.SmithingAnvilAvailable, request.SmithingAnvilOverride));
                    inputs.AddRange(request.SmithingAnvilMethods.Select(method => (method.Id, method.Xp, method.Sacrificed, method.SmithingSupply)));
                }
                var unchanged = previous?.SequenceEqual(inputs) == true;
                var forecast = unchanged ? null : isCooking ? ProductionChainCalculator.ForecastCookingLevel(snapshot, cooking, thresholds,
                    request.Current, request.Target, request.Cap, request.FixedRecipe, token, request.UseBankedMaterials) :
                    ProductionChainCalculator.ForecastLevel(snapshot, methods,
                    request.Current, request.Target, request.Cap, request.FixedRecipe, token, request.UseBankedMaterials);
                var usesAnvil = false;
                if (smithing && !unchanged && request.SmithingAnvilAvailable && request.SmithingAnvilOverride != false)
                {
                    var alternative = ProductionChainCalculator.ForecastLevel(snapshot, request.SmithingAnvilMethods,
                        request.Current, request.Target, request.Cap, request.FixedRecipe, token, request.UseBankedMaterials);
                    if (request.SmithingAnvilOverride == true || alternative?.Plan.TotalDuration is { } time &&
                        (forecast?.Plan.TotalDuration is null || time < forecast.Plan.TotalDuration))
                    {
                        forecast = alternative;
                        usesAnvil = true;
                    }
                }
                return new FiremakingLevelResult(forecast, inputs.ToArray(), unchanged, usesAnvil);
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

    private void RenderFiremakingLevel(FiremakingLevelRequest request, ProductionChainCalculator.LevelForecast? forecast,
        bool usesAnvil = false)
    {
        if (_productionView is not { } view || forecast is null)
        {
            _productionView?.ShowLevelForecastUnavailable(request.Objective.CookingLevel.HasValue);
            _window?.ShowContent();
            return;
        }
        var level = request.StartLevel;
        var table = request.Experience.Table;
        double? fraction = null;
        if (forecast.BankedXp is { } xp)
        {
            var attained = Math.Min(request.LevelCap, table.GetLevelFromXp(xp));
            fraction = attained == request.LevelCap ? attained : ProductionPlanLabels.FractionalLevel(attained, xp,
                table.GetXpForLevel(attained), table.GetXpForLevel(attained + 1));
        }
        var recipe = request.Objective.Recipes!.FirstOrDefault(option => option.Id == forecast.Plan.RecipeId);
        var targetLevel = (request.Objective.StepArtisanLevel ?? request.Objective.SmithingLevel ?? request.Objective.CookingLevel ?? request.Objective.FiremakingLevel)!.Value;
        var cooking = request.Objective.CookingLevel.HasValue;
        var rows = ProductionPlanLabels.LevelRouteRows(forecast.Steps.Select(step =>
            (step.RecipeId, (cooking || request.Experience.Entity is CraftingEntity) && step.Actions == 0 ? "Preparation" : request.Objective.Recipes!.First(option => option.Id == step.RecipeId).DisplayName.Text,
                (double)step.Actions, step.StartXp, step.EndXp)).ToArray(),
            request.Methods.Select(method => method.UnlockXp).OfType<double>().ToArray(),
            table.GetLevelFromXp, level, targetLevel, forecast.Steps.Select(step => step.Materials).ToArray());
        var smithing = request.Objective.SmithingLevel.HasValue;
        var crafting = request.Experience.Entity is CraftingEntity;
        var selected = forecast.Steps.Select(step => step.RecipeId).ToHashSet(StringComparer.Ordinal);
        var methods = usesAnvil ? request.SmithingAnvilMethods : request.Methods;
        var notes = new List<string>();
        foreach (var limitation in methods.Where(method => !smithing && !crafting && selected.Contains(method.Id) && method.Stats.ConsumableTimingLimitation is not null)
            .GroupBy(method => method.Stats.ConsumableTimingLimitation))
        {
            var names = limitation.Select(method => request.Objective.Recipes!.First(recipe => recipe.Id == method.Id).DisplayName.Text);
            notes.Add($"{string.Join(", ", names)}. {limitation.Key}");
        }
        view.SetSacrificialAnvil(smithing && request.SmithingAnvilAvailable, eligible: request.SmithingAnvilAvailable, selected: usesAnvil);
        view.Render(request.Game, new(forecast.Plan.Id, 1), forecast.Plan, false, notes.Count == 0 ? null : string.Join("\n", notes),
            recipe is null ? null : ProductionPlanView.GetRecipeIcon(recipe), false,
            levelProgress: new(smithing ? "Smithing" : cooking ? "Cooking" : request.Objective.StepArtisanLevel.HasValue ? request.Experience.Entity.DisplayName.Text : "Firemaking", level, targetLevel, fraction,
                ProductionPlanLabels.BankedProgressFraction(request.Current, request.Target, forecast.BankedXp), rows));
        SetArtisanOptions(view, request.Objective);
        _window?.ShowContent();
    }
}
