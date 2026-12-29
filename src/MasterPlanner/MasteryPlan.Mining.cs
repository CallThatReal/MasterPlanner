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
using GamesByMalcs.Melvor2.Components.Toolbelt.Conditions;
using GamesByMalcs.Melvor2.Conditions;
using GamesByMalcs.Melvor2.Data.Items;
using GamesByMalcs.Melvor2.Data.Currencies;
using GamesByMalcs.Melvor2.Entities.Bank;
using GamesByMalcs.Melvor2.Entities.Mining;
using MasterPlanner.Core;
using MasterPlanner.GameIntegration;
using MelvorModLoader;

namespace MasterPlanner;

internal sealed partial class MasteryPlan
{
    private sealed class MiningRequest(Game game, ActiveMasteryGuildTask task, GatheringObjective objective,
        MiningEntity skill, int selected, (double? Current, double? Required) progress)
    {
        public Game Game { get; } = game;
        public ActiveMasteryGuildTask Task { get; } = task;
        public GatheringObjective Objective { get; } = objective;
        public MiningEntity Skill { get; } = skill;
        public int Selected { get; } = selected;
        public string? SelectedId => Objective.Unit == "breaks" ? Objective.Choices[0].Id : Selected == 0 ? null : Objective.Choices[Selected - 1].Id;
        public (double? Current, double? Required) Progress { get; } = progress;
        public long Remaining { get; } = MasteryCompletion.RemainingQuantity(progress.Current, progress.Required) ?? 0;
        public double Xp { get; } = skill.Experience.Xp;
        public int Level { get; } = skill.Experience.Level;
        public int Cap { get; } = skill.Experience.LevelCap;
        public (string? Id, int Quantity)[] Equipment { get; } = ReadMiningEquipment(skill).ToArray();
        public MiningRock? RunningRock { get; } = skill.Action.CurrentRock;
        public double? Prospecting { get; } = skill.Action.CurrentRock?.Progress;
        public List<MiningChoice> Choices { get; } = [];
        public Dictionary<string, long> Balances { get; } = new(StringComparer.Ordinal);
        public List<object?> Inputs { get; } = [selected, progress, objective.MiningLevel.HasValue ? skill.Experience.Xp : null, skill.Experience.LevelCap];
        public IEnumerator<MiningChoice>? Capture { get; set; }
        public IEnumerator<ProductionPlanRequest?>? SupplyCapture { get; set; }
        public ProductionPlanRequest? Procurement { get; set; }
        public bool SupplyCaptureStarted { get; set; }
    }

    private sealed record MiningChoice(GatheringChoice Choice, GatheringActivitySnapshot? Activity, bool Locked,
        IReadOnlyList<RecipeRequirement> Requirements, double? UnlockXp, double? BreakXp);
    private sealed record MiningResult(string? ChoiceId, ProductionChainNode? Reward,
        ProductionChainCalculator.MiningLevelRoute? Level, bool Partial, IReadOnlyList<string>? Untimed = null,
        ProductionChainCalculator.MiningGoldRoute? Mixed = null, GatheringActivitySnapshot? EffectiveActivity = null);
    private MiningRequest? _miningRequest;
    private OpeningRankingWork<MiningRequest, MiningResult>? _miningWork;

    private static Objective? ReadMiningLevelObjective(ActiveMasteryGuildTask task) =>
        task.Task is { Goal: null, TriggerGoal: null } &&
        task.ConditionGoal is LevelCondition { Component.Entity: MiningEntity skill } condition &&
        ReferenceEquals(condition.Component, skill.Experience) &&
        ProductionChainCalculator.IsMiningLevelObjective(condition.Level) &&
        skill.MasteryGuild.ActiveTasks.TryGetValue(task.Task, out var assigned) && ReferenceEquals(assigned, task)
            ? MiningObjective(skill, "level", $"Reach Mining Level {condition.Level}", condition.Level) : null;

    private static Objective? ReadMiningGeodeObjective(ActiveMasteryGuildTask task)
    {
        if (task.Task.TriggerGoal is not null)
            return null;
        var route = task switch
        {
            { Task.Goal: null, ConditionGoal: ItemStatisticCondition
                { Item: { } item, Statistic: ItemGainedStatistic
                    { Id: "MelvorBase:MiningItemGained", Component: MiningActionComponent action },
                    Value: > 0 and < double.PositiveInfinity } } => (action, item),
            { Task.ConditionGoal: null, Task.Goal: GainItemGoal
                { Item: { } item, Component: MiningActionComponent action } goal, ActiveGoal: not null }
                when goal.Conditions?.Conditions.Count is null or 0 => (action, item),
            _ => default
        };
        if (route is not ({ Entity: MiningEntity skill }, { Id: "MelvorBase:Geode" or "MelvorBase:ScorchedGeode" } geode) ||
            !ReferenceEquals(route.Item1, skill.Action) ||
            !skill.MasteryGuild.ActiveTasks.TryGetValue(task.Task, out var assigned) || !ReferenceEquals(assigned, task))
            return null;
        return MiningObjective(skill, "items", $"Gather {geode.DisplayName.GetPluralText(2)} from Mining", rewardItem: geode.Id);
    }

    private static Objective? MiningObjective(MiningEntity skill, string unit, string title, int? level = null,
        string? rewardItem = null)
    {
        var choices = skill.Action.Config.Recipes.Where(recipe => !GatheringSourceReader.IsQuestMiningRecipe(recipe) &&
            (skill.Action.Rocks.GetValueOrDefault(recipe) is not { IsHidden: true } hidden ||
                GatheringSourceReader.MiningRequirements(recipe, hidden).Any(group => group?.AreMet == false)) &&
            (rewardItem is null || recipe.RandomProductsPerHit.Any(drop => drop.Item.Id == rewardItem && drop.Chance > 0) ||
                skill.Action.Rocks.GetValueOrDefault(recipe)?.Stats?.OnHitItemChances?.Values.Any(node =>
                    node.Value.Item.Id == rewardItem && node.Value.Chance > 0) == true))
            .DistinctBy(recipe => recipe.Id, StringComparer.Ordinal)
            .Select(recipe => new GatheringChoice(recipe.Id, recipe.DisplayName.Text, recipe.Icon)).ToArray();
        return choices.Length > 0 ? new(title, ShowRecipeChoice: true,
            Gathering: new(skill.Id, unit, choices, MiningLevel: level, MiningRewardItem: rewardItem)) : null;
    }

    private static IEnumerable<(string? Id, int Quantity)> ReadMiningEquipment(MiningEntity skill) =>
        skill.Toolbelt.Config.ToolbeltSlots.Select(definition =>
            skill.Toolbelt.TryGetActiveSlot(definition, out var slot) ? (slot.Equipped?.Item.Id, slot.Quantity) : (null, 0));

    private void RefreshMiningRoutes(Game game, ActiveMasteryGuildTask task, GatheringObjective objective)
    {
        if (_miningRequest is not null || !game.Entities.TryGetObjectById(objective.SkillId, out var entity) ||
            entity is not MiningEntity { Experience.Table: not null } skill)
            return;
        var request = new MiningRequest(game, task, objective, skill, _selectedRecipe, ReadObjectiveProgress(task));
        request.Capture = CaptureMiningChoices(request).GetEnumerator();
        _miningRequest = request;
        _window?.ShowContent(resultReady: false);
        if (_lastInputs is null)
        {
            _productionView?.SetRecipeOptions(objective.Unit == "breaks" ? [] : [("Recommended Route", null), .. objective.Choices.Select(choice =>
                (choice.Name, choice.Icon))], request.Selected);
            _productionView?.SetFindingBestMethod(request.SelectedId is null);
        }
        PlannerTree.ProcessFrame += PollMiningRoutes;
    }

    private static IEnumerable<MiningChoice> CaptureMiningChoices(MiningRequest request)
    {
        var action = request.Skill.Action;
        var recipes = action.Config.Recipes.ToDictionary(recipe => recipe.Id, StringComparer.Ordinal);
        request.Game.Entities.TryGetObjectById("MelvorBase:Bank", out var entity);
        var bank = entity as BankEntity;
        var items = request.Game.Data.GetDataRegistryOutput<Item>();
        foreach (var choice in request.Objective.Choices)
        {
            if (!recipes.TryGetValue(choice.Id, out var recipe))
            {
                yield return new(choice, null, true, [], null, null);
                continue;
            }
            var rock = action.Rocks.GetValueOrDefault(recipe);
            var groups = GatheringSourceReader.MiningRequirements(recipe, rock);
            var logGate = GatheringSourceReader.MiningLogGate(action, recipe, groups);
            var locked = !GatheringSourceReader.MiningGroupsMet(groups, logGate) || rock?.IsHidden == true;
            var unlock = request.Objective.MiningLevel.HasValue ? MiningUnlockXp(request, groups, logGate) : null;
            if (rock?.IsHidden == true && unlock == 0)
                unlock = null;
            var activity = request.SelectedId is null || request.SelectedId == choice.Id
                ? GatheringSourceReader.ReadMiningActivity(action, recipe, rock, retainProgress: true, optimizationGame: request.Game) : null;
            if (activity?.Cycle is MiningCycle cycle)
            {
                if (cycle.SightingsLogs is { } logs && bank is not null &&
                    !request.Balances.ContainsKey(logs.ItemId) && items?.TryGetObjectById(logs.ItemId, out var item) == true)
                    request.Balances.Add(logs.ItemId, bank.Inventory.GetQuantity(item));
                if (request.Objective.MiningRewardItem is { } reward)
                    activity = activity with { ItemId = reward, Cycle = cycle with { RewardItemId = reward } };
            }
            yield return new(choice, activity, locked, activity?.Prerequisites ?? [], unlock,
                request.Objective.MiningLevel.HasValue ? rock?.Stats?.Experience?.XpToAdd?.Value : null);
        }
    }

    private static double? MiningUnlockXp(MiningRequest request, IEnumerable<ConditionGroup?> groups, ToolbeltItemEquippedCondition? logGate)
    {
        var threshold = 0d;
        foreach (var group in groups.OfType<ConditionGroup>().Where(group => !group.AreMet))
        {
            var xp = Progression.UnlockXp(group.Conditions.Select(condition => new ProgressionGate(condition.IsOr, condition.IsMet || ReferenceEquals(condition, logGate),
                condition is LevelCondition level && ReferenceEquals(level.Component, request.Skill.Experience) &&
                    level.Level > request.Level && level.Level <= request.Cap
                    ? request.Skill.Experience.Table.GetXpForLevel(level.Level) : null)).ToArray());
            if (xp is null || xp > 0 && xp <= request.Xp)
                return null;
            threshold = Math.Max(threshold, xp.Value);
        }
        return threshold;
    }

    private bool IsCurrentMiningRequest(MiningRequest request) =>
        !GameAccess.IsComputingOffline && !_complete && _window is { Visible: true } &&
        request.Game.IsSaveLoaded && ReferenceEquals(request.Game, GameAccess.CurrentGame) &&
        _selection is { } selection && ReferenceEquals(selection.Task, request.Task) &&
        ReferenceEquals(selection.Objective.Gathering, request.Objective) && request.Selected == _selectedRecipe &&
        !request.Task.IsComplete && ReadObjectiveProgress(request.Task) == request.Progress &&
        (!request.Objective.MiningLevel.HasValue || request.Xp == request.Skill.Experience.Xp &&
            request.Cap == request.Skill.Experience.LevelCap) &&
        ReferenceEquals(request.RunningRock, request.Skill.Action.CurrentRock) &&
        request.Prospecting == request.Skill.Action.CurrentRock?.Progress &&
        request.Equipment.SequenceEqual(ReadMiningEquipment(request.Skill));

    private static bool MiningStockIsCurrent(MiningRequest request)
    {
        if (request.Balances.Count == 0 && request.Procurement is null)
            return true;
        var items = request.Game.Data.GetDataRegistryOutput<Item>();
        var currencies = request.Game.Data.GetDataRegistryOutput<Currency>();
        if (!request.Game.Entities.TryGetObjectById("MelvorBase:Bank", out var entity) || entity is not BankEntity bank) return false;
        if (request.Procurement is { } procurement)
            return new SmithingRankingStock(procurement.Inventory, []).IsCurrent([], ItemBalance, CurrencyBalance);
        return request.Balances.All(entry => ItemBalance(entry.Key) == entry.Value);

        long? ItemBalance(string id) => items?.TryGetObjectById(id, out var item) == true ? bank.Inventory.GetQuantity(item) : null;
        long? CurrencyBalance(string id) => currencies?.TryGetObjectById(id, out var currency) == true ? bank.Wallet.GetQuantity(currency) : null;
    }

    private void PollMiningRoutes()
    {
        if (_miningRequest is not { } request)
            return;
        try
        {
            if (!IsCurrentMiningRequest(request))
            {
                StopMiningRoutes();
                if (!GameAccess.IsComputingOffline && ReferenceEquals(request.Game, GameAccess.CurrentGame))
                    RefreshPlan(request.Game);
                return;
            }
            if (_miningWork is { } work)
            {
                if (!work.Task.IsCompleted)
                    return;
                if (!MiningStockIsCurrent(request))
                {
                    StopMiningRoutes();
                    RefreshPlan(request.Game);
                    return;
                }
                var result = work.Task.GetAwaiter().GetResult();
                StopMiningRoutes();
                RenderMiningRoutes(request, result);
                _lastInputs = request.Inputs;
                return;
            }
            var start = Stopwatch.GetTimestamp();
            while (request.Capture is { } capture && InRankingCaptureSlice(start))
            {
                if (capture.MoveNext())
                    request.Choices.Add(capture.Current);
                else
                {
                    capture.Dispose();
                    request.Capture = null;
                }
            }
            if (request.Capture is not null)
                return;
            if (!request.SupplyCaptureStarted)
            {
                request.SupplyCaptureStarted = true;
                if (request.Choices.Select(choice => choice.Activity).OfType<GatheringActivitySnapshot>().FirstOrDefault() is { } first &&
                    request.Choices.Any(choice => choice.Activity?.Cycle is MiningCycle { Optimization: not null }))
                    request.SupplyCapture = ProductionPlanRequestReader.Capture(request.Game, new(first.ItemId, 1) { SourceSkillId = "MelvorBase:Mining" },
                        model: CalculationModel.Expected, additionalAcquisitionItems: ProductionChainCalculator.MiningPotionIds.Concat(
                            [ProductionChainCalculator.MiningNails, ProductionChainCalculator.MiningSplint]).Concat(ProductionChainCalculator.MiningLogIds)).GetEnumerator();
            }
            while (request.SupplyCapture is { } supplies && InRankingCaptureSlice(start))
            {
                if (supplies.MoveNext()) request.Procurement = supplies.Current ?? request.Procurement;
                else { supplies.Dispose(); request.SupplyCapture = null; }
            }
            if (request.SupplyCapture is not null) return;
            var inventory = request.Procurement?.Inventory ?? new ProductionInventory(null, itemBalances: request.Balances);
            foreach (var choice in request.Choices)
            {
                request.Inputs.Add((choice.Choice.Id, choice.Locked, choice.UnlockXp, choice.BreakXp));
                if (choice.Activity is { } activity)
                    request.Inputs.AddRange(ProductionChainCalculator.CaptureInputs(Target(request, activity), activity, inventory));
            }
            if (request.Procurement is { } procurement)
                request.Inputs.AddRange(ProductionChainCalculator.CaptureInputs(procurement,
                    ProductionChainCalculator.MiningPotionIds.Concat([ProductionChainCalculator.MiningNails, ProductionChainCalculator.MiningSplint])
                        .Select(id => new ProductionTarget(id, 1)).ToArray()));
            if (_lastInputs?.SequenceEqual(request.Inputs) == true)
            {
                StopMiningRoutes();
                return;
            }
            StartMiningWork(request, inventory);
        }
        catch (Exception ex)
        {
            StopMiningRoutes();
            ReportErrorOnce("mining-routes", "forecasting Mining", ex);
            _window?.SetDetails("Mining estimate unavailable.");
        }
    }

    private static GatheringObjectiveTarget Target(MiningRequest request, GatheringActivitySnapshot activity) =>
        new(request.Objective.SkillId, activity.ActivityId, request.Remaining) { CountGoldValue = request.Objective.Unit == "GP" };

    private void StartMiningWork(MiningRequest request, ProductionInventory inventory)
    {
        var chosen = request.SelectedId;
        if (request.Objective.MiningLevel is { } level)
        {
            var table = request.Skill.Experience.Table;
            var target = level <= request.Cap && Math.Min(request.Cap, table.GetLevelFromXp(request.Xp)) == request.Level
                ? table.GetXpForLevel(level) : double.NaN;
            var cap = table.GetXpForLevel(request.Cap);
            var methods = request.Choices.Where(choice => choice.BreakXp is > 0 and < double.PositiveInfinity &&
                choice.Activity?.Cycle is MiningCycle).Select(choice =>
                new ProgressionMethod<ProductionChainCalculator.MiningLevelStats>(choice.Choice.Id, choice.UnlockXp,
                    new(choice.BreakXp!.Value, new(choice.Activity!.RawHitInterval, (MiningCycle)choice.Activity.Cycle!)))).ToArray();
            var incomplete = request.Choices.Any(choice => (!choice.Locked || choice.UnlockXp < target) &&
                (choice.Activity?.Cycle is not MiningCycle || choice.Activity.Cycle is MiningCycle { Consumable: { Depleted: null } } || choice.BreakXp is not (> 0 and < double.PositiveInfinity)));
            var xp = request.Xp;
            _miningWork = StartOpeningRanking(request, token =>
            {
                var route = request.Procurement is { } procurement ? ProductionChainCalculator.OptimizeMiningLevel(procurement,
                    request.Choices.Where(choice => choice.BreakXp is > 0 && choice.Activity?.Cycle is MiningCycle)
                        .Select(choice => new ProductionChainCalculator.MiningOptimizationMethod(choice.Activity!, choice.UnlockXp, choice.BreakXp!.Value)).ToArray(),
                    xp, target, cap, chosen, token) : ProductionChainCalculator.ForecastMiningLevel(methods, inventory, xp, target, cap, chosen, token);
                return new MiningResult(chosen ?? route?.Steps.FirstOrDefault().ActivityId, null, route, incomplete);
            });
            return;
        }
        var candidates = request.Choices.Select(choice => choice.Activity).OfType<GatheringActivitySnapshot>().ToArray();
        var gold = request.Objective.Unit == "GP";
        var remaining = request.Remaining;
        var skillId = request.Objective.SkillId;
        _miningWork = StartOpeningRanking(request, token =>
        {
            if (request.Procurement is { } procurement)
            {
                var optimized = ProductionChainCalculator.OptimizeMiningReward(procurement, candidates, remaining, gold, chosen, token);
                return new MiningResult(chosen ?? optimized.Activity?.ActivityId, optimized.Plan, null, optimized.Untimed.Count > 0,
                    optimized.Untimed, optimized.Mixed, optimized.Activity);
            }
            var ranking = chosen is null ? ProductionChainCalculator.RankMiningReward(candidates, remaining, inventory, gold, token) : default;
            var winner = chosen is not null ? candidates.FirstOrDefault(activity => activity.ActivityId == chosen) : ranking.Winner;
            var estimate = winner is null ? null : ProductionChainCalculator.Calculate(
                new(skillId, winner.ActivityId, remaining) { CountGoldValue = gold }, winner, inventory, token).Expected;
            if (estimate is not null && ranking.Mixed is { } mixed)
                estimate = ProductionChainCalculator.PresentMixedMiningGold(estimate, mixed);
            return new MiningResult(chosen ?? winner?.ActivityId, estimate, null, ranking.Untimed is { Count: > 0 },
                ranking.Untimed, ranking.Mixed);
        });
    }

    private void StopMiningRoutes()
    {
        if (_miningRequest is not { } request)
            return;
        _miningRequest = null;
        PlannerTree.ProcessFrame -= PollMiningRoutes;
        request.Capture?.Dispose();
        request.SupplyCapture?.Dispose();
        if (_miningWork is { } work)
        {
            _miningWork = null;
            work.Cancellation.Cancel();
            _ = work.Task.ContinueWith(task =>
            {
                _ = task.Exception;
                work.Cancellation.Dispose();
            }, TaskScheduler.Default);
        }
        _productionView?.SetFindingBestMethod(false);
    }

    private void RenderMiningRoutes(MiningRequest request, MiningResult? result)
    {
        if (_productionView is not { } view)
            return;
        var activity = request.Choices.FirstOrDefault(option => option.Choice.Id == result?.ChoiceId);
        (string, Godot.Texture2D?)[] options = request.Objective.Unit == "breaks" ? [] : [("Recommended Route", null), .. request.Choices.Select(choice =>
            (choice.Locked ? $"{choice.Choice.Name} (Locked)" : choice.Choice.Name, choice.Choice.Icon))];
        view.SetRecipeOptions(options, request.Selected);
        if (request.Objective.MiningLevel is { } level)
        {
            var steps = result?.Level?.Steps;
            var route = steps is not null ? ProductionPlanLabels.LevelRouteRows(
                steps.Select(step => (step.ActivityId, step.Actions == 0 ? "Preparation" : request.Choices.First(choice => choice.Choice.Id == step.ActivityId).Choice.Name,
                    step.Actions, step.StartXp, step.EndXp)).ToArray(),
                request.Choices.Select(choice => choice.UnlockXp).OfType<double>().ToArray(),
                request.Skill.Experience.Table.GetLevelFromXp, request.Level, level, steps.Select(step => step.Materials).ToArray()) : null;
            var logs = result?.Level?.Logs.Select(entry => (entry.Key, entry.Value)).ToArray() ?? [];
            view.RenderMiningLevel(request.Game, request.Skill.DisplayName.Text, request.Skill.Icon,
                $"Current level {request.Level:N0} / {level:N0}", options, request.Selected, activity?.Choice.Name,
                activity?.Choice.Icon, result?.Level?.Duration,
                steps is null ? null : (long)Math.Ceiling(steps.Sum(step => step.Actions)),
                activity?.Locked == true && !(steps is { Count: > 0 } &&
                    (steps[0].Actions == 0 || activity.UnlockXp is { } unlock && unlock <= steps[0].StartXp)),
                activity?.Requirements ?? [], route, route is null ? logs : [], result?.Partial == true);
            _window?.SetDetails(result?.Level is null && activity?.Locked != true ? "No complete Mining level estimate is available." : "");
        }
        else if (activity is not null && result?.Reward is { } reward)
        {
            var gold = request.Objective.Unit == "GP";
            var odds = !gold && (result.EffectiveActivity ?? activity.Activity) is { } snapshot
                ? ProductionChainCalculator.MiningPerHitDropChance(snapshot) : null;
            var note = request.Selected == 0 && result.Untimed is { Count: > 0 } unavailable
                ? "No complete estimate for " + string.Join(", ", request.Choices.Where(choice => unavailable.Contains(choice.Choice.Id))
                    .Select(choice => choice.Choice.Name)) + "." : null;
            view.Render(request.Game, new(reward.Id, request.Remaining), reward, false, note, activity.Choice.Icon,
                false, (activity.Choice.Name, request.Objective.Unit),
                miningReward: request.Objective.Unit == "breaks" ? null : new(gold, odds, result.Mixed?.Steps.Select(step =>
                    (request.Choices.First(choice => choice.Choice.Id == step.ActivityId).Choice.Name, step)).ToArray()));
            _window?.SetDetails("");
        }
        else
        {
            view.ShowGatheringRewardUnavailable();
            _window?.SetDetails("No eligible rock has a complete Mining reward estimate.");
        }
        _window?.ShowContent();
    }
}
