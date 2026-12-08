// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace MasterPlanner.Core;

public static partial class ProductionChainCalculator
{
    public sealed record CookingSupply(string Id, int Equipped, double Proficiency);
    public sealed record CookingLevelRecipe(LevelRecipe Recipe, double ProficiencyWithoutSupplies, double Difficulty,
        IReadOnlyList<CookingSupply> Supplies);
    public sealed record CookingLevelThreshold(int Level, double Xp);

    public static double CookingSuccess(double proficiency, double difficulty) =>
        Math.Clamp((69 + proficiency) / (69 + difficulty), 0, 1);

    public static LevelForecast? ForecastCookingLevel(ProductionPlanRequest request, IReadOnlyList<CookingLevelRecipe> recipes,
        IReadOnlyList<CookingLevelThreshold> levels, double current, double target, double cap, string? fixedRecipe = null,
        CancellationToken token = default, bool useBankedMaterials = true)
    {
        token.ThrowIfCancellationRequested();
        if (!Progression.IsValid(current, target, cap) || !double.IsFinite(cap) || levels.Count == 0)
            return null;
        var methods = recipes.Where(m => (fixedRecipe is null || m.Recipe.Id == fixedRecipe) &&
            m.Recipe.Xp is > 0 and < double.PositiveInfinity && m.Difficulty is >= 0 and < double.PositiveInfinity &&
            double.IsFinite(m.ProficiencyWithoutSupplies) && m.Recipe.Stats.RawInterval is > 0 and < double.PositiveInfinity &&
            m.Recipe.Stats.ItemCosts is not null && m.Recipe.Stats.CurrencyCosts is not null).ToArray();
        if (methods.Length == 0)
            return null;
        var catalog = GetCatalog(request);
        var timed = new Scenario(request, catalog, false, cancellationToken: token, excludeBankedItems: !useBankedMaterials);
        var bank = useBankedMaterials ? new Scenario(request, catalog, false, cancellationToken: token, bankedOnly: true) : null;
        var quantiles = new Dictionary<(int Attempts, double Chance, double Confidence), int>();
        timed.CacheLevelProductionBudgets(quantiles);
        bank?.CacheLevelProductionBudgets(quantiles);
        var boundaries = Progression.Boundaries(methods.Select(m => m.Recipe.UnlockXp), current, cap);
        const int stages = LevelStageLimit;
        var risk = (request.Model == CalculationModel.Expected ? .05 : .01) / stages;
        var caches = new Dictionary<(CookingLevelRecipe Method, double Xp, long Count, AllocationCheckpointKey Supplies), CookingBlock?>();
        var budgetCounts = new Dictionary<(long Successes, double Minimum, double Paid), (int Attempts, int InputSets)?>();
        var evaluations = new Dictionary<(Scenario Scenario, AllocationCheckpointKey Stock, string Id, int Attempts, int Sets), LevelEvaluation>();
        var prepRecipes = recipes.ToDictionary(method => method.Recipe.Id, StringComparer.Ordinal);
        var prepStats = request.Recipes?.Where(row => row.Stats?.Cooking is not null).DistinctBy(row => row.RecipeId)
            .ToDictionary(row => row.RecipeId, row => row.Stats!, StringComparer.Ordinal) ?? [];
        var result = Search(timed, target, false, out var unresolved) ?? unresolved;
        var banked = bank is null ? null : Search(bank, cap, true, out _);
        var withoutSupplies = false;
        if (fixedRecipe is null && methods.Any(method => method.Supplies.Count > 0))
        {
            var ordinary = new ProductionPlanRequest(request.Target, request.Inventory, request.Recipes?.Select(row =>
                row.Stats?.Cooking is { } outcome && prepRecipes.TryGetValue(row.RecipeId, out var method) && method.Supplies.Count > 0
                    ? row with { Stats = row.Stats with { Cooking = outcome with
                        { RawSuccessChance = CookingSuccess(method.ProficiencyWithoutSupplies, method.Difficulty) } } }
                    : row), request.RecipeDefinitions, request.GatheringSources?.SelectMany(group => group),
                request.PassiveSources, request.ShopPurchases.SelectMany(group => group).Distinct(), request.UpgradeRoutes,
                request.AccessibleUntimedSources) { Model = request.Model, NoPreservation = request.NoPreservation };
            var ordinaryCatalog = GetCatalog(ordinary);
            var ordinaryTimed = new Scenario(ordinary, ordinaryCatalog, false, cancellationToken: token, excludeBankedItems: !useBankedMaterials);
            var ordinaryBank = bank is null ? null : new Scenario(ordinary, ordinaryCatalog, false, cancellationToken: token, bankedOnly: true);
            ordinaryTimed.CacheLevelProductionBudgets(quantiles);
            ordinaryBank?.CacheLevelProductionBudgets(quantiles);
            var ordinaryMethods = methods.Select(m => m with { Supplies = [] }).ToArray();
            var baseline = Search(ordinaryTimed, target, false, out _, ordinaryMethods, ordinaryBank);
            if (baseline is not null && (result is null || Elapsed(baseline) < Elapsed(result)))
            {
                result = baseline;
                withoutSupplies = true;
            }
            if (ordinaryBank is not null && Search(ordinaryBank, cap, true, out _, ordinaryMethods) is { } bankBaseline &&
                (banked is null || bankBaseline.Xp > banked.Xp ||
                    bankBaseline.Xp == banked.Xp && Elapsed(bankBaseline) < Elapsed(banked)))
                banked = bankBaseline;
        }
        var first = methods.FirstOrDefault(m => m.Recipe.Id == result?.Steps.FirstOrDefault().ActivityId)?.Recipe ?? methods[0].Recipe;
        var locked = !(first.UnlockXp <= current);
        var costs = result?.Costs ?? [];
        var plan = new ProductionChainNode(ProductionMaterialKind.Item, first.ItemId, null, null, 0, null,
            null, first.Id, result?.Steps.Sum(step => step.Actions), [], result?.Production, result?.Preparation,
            AddTime(result?.Preparation, result?.Production), costs, withoutSupplies
                ? [new(first.Id, "This route uses no consumable Cooking equipment.")] : [])
        {
            IsLocked = locked, Prerequisites = locked ? first.Prerequisites : [],
            HasConfidenceFallback = costs.Any(HasBudgetGap)
        };
        return new(Steps(result), plan, banked?.Xp, Steps(banked));

        static LevelStep[] Steps(LevelState? state) => state?.Steps.Select(step =>
            new LevelStep(step.ActivityId, step.Actions) { StartXp = step.StartXp, EndXp = step.EndXp }).ToArray() ?? [];

        LevelState? Search(Scenario scenario, double goal, bool onlyBank, out LevelState? partial,
            CookingLevelRecipe[]? alternatives = null, Scenario? alternativeBank = null)
        {
            var candidates = alternatives ?? methods;
            // The scenario also evaluates stock breakpoints for the timed search.
            // Its last working allocation is never a starting balance for a new forecast.
            var start = new LevelState(new(current, Allocations.Empty), [], [], TimeSpan.Zero, TimeSpan.Zero);
            LevelState? best = onlyBank ? start : null;
            LevelState? untimed = null;
            // Keep completed fixed routes before exploring stock and unlock alternatives.
            foreach (var method in candidates.Where(EligibleAtStart))
                Consider(Advance(scenario, start, method, Actions(current, goal, method.Recipe.Xp)));
            if (fixedRecipe is null && !onlyBank)
            {
                var baseline = start;
                for (var stage = 0; stage < stages && baseline.Xp < goal; stage++)
                {
                    var boundary = Progression.NextBoundary(boundaries, baseline.Xp, goal) ?? goal;
                    LevelState? next = null;
                    foreach (var method in candidates.Where(m => m.Recipe.UnlockXp <= baseline.Xp))
                    {
                        var candidate = Advance(scenario, baseline, method, Actions(baseline.Xp, boundary, method.Recipe.Xp));
                        if (candidate is { Preparation: not null } funded && (next is null || Elapsed(funded) < Elapsed(next)))
                            next = funded;
                    }
                    if (next is null)
                        break;
                    baseline = next;
                    Consider(baseline);
                }
            }
            var frontier = new[] { start };
            var probes = 0;
            for (var stage = 0; stage < stages && frontier.Length > 0 && probes < LevelProbeLimit; stage++)
            {
                var next = new List<LevelState>();
                foreach (var state in frontier)
                foreach (var method in candidates)
                {
                    token.ThrowIfCancellationRequested();
                    if (probes >= LevelProbeLimit || (fixedRecipe is null || onlyBank) && !(method.Recipe.UnlockXp <= state.Xp) ||
                        state.Steps.LastOrDefault().ActivityId == method.Recipe.Id)
                        continue;
                    var finish = Actions(state.Xp, goal, method.Recipe.Xp);
                    var boundary = Progression.NextBoundary(boundaries, state.Xp, goal);
                    var threshold = boundary is { } xp ? Actions(state.Xp, xp, method.Recipe.Xp) : 0;
                    foreach (var count in new[] { finish, threshold }.Where(n => n > 0).Distinct())
                    {
                        probes++;
                        var candidate = Advance(scenario, state, method, count);
                        Consider(candidate);
                        AddNext(candidate);
                    }
                    var stockScenario = onlyBank ? scenario : fixedRecipe is null ? alternatives is null ? bank : alternativeBank : null;
                    if (stockScenario is null || finish <= 1 ||
                        Advance(stockScenario, state, method, 1) is not { Preparation: not null })
                        continue;
                    long low = 1, high = finish - 1;
                    LevelState? funded = null;
                    while (low <= high && probes++ < LevelProbeLimit)
                    {
                        var count = low + (high - low) / 2;
                        var candidate = Advance(stockScenario, state, method, count);
                        if (candidate is { Preparation: not null }) { funded = candidate; low = count + 1; }
                        else high = count - 1;
                    }
                    Consider(funded);
                    AddNext(funded);
                }
                frontier = (onlyBank ? next.OrderByDescending(s => s.Xp).ThenBy(Elapsed) :
                    next.OrderBy(s => Elapsed(s).TotalMilliseconds / (s.Xp - current)).ThenByDescending(s => s.Xp))
                    .DistinctBy(s => (s.Xp, new AllocationCheckpointKey(s.Ledger))).Take(LevelBeamWidth).ToArray();

                void AddNext(LevelState? candidate)
                {
                    if (fixedRecipe is null && candidate is { Preparation: not null } s && s.Xp < goal &&
                        (onlyBank || best is null || Elapsed(s) < Elapsed(best)))
                        next.Add(s);
                }
            }
            partial = untimed;
            return best;

            bool EligibleAtStart(CookingLevelRecipe method) => fixedRecipe is not null && !onlyBank || method.Recipe.UnlockXp <= current;
            void Consider(LevelState? candidate)
            {
                if (candidate is not { } s)
                    return;
                if (s.Preparation is null)
                {
                    if (!onlyBank && s.Xp >= goal && (untimed is null || s.Production < untimed.Production))
                        untimed = s;
                    return;
                }
                if (onlyBank ? best is null || s.Xp > best.Xp || s.Xp == best.Xp && Elapsed(s) < Elapsed(best) :
                    s.Xp >= goal && (best is null || Elapsed(s) < Elapsed(best)))
                    best = s;
            }
        }

        LevelState? Advance(Scenario scenario, LevelState state, CookingLevelRecipe method, long count)
        {
            token.ThrowIfCancellationRequested();
            if (count <= 0)
                return null;
            var recipe = method.Recipe;
            var block = GetBlock(state, method, count);
            if (block is null || AddTime(state.Production, block.Budget.Production) is not { } production)
                return null;
            var evaluated = Evaluate(scenario, state, method, block);
            if (evaluated is null)
                return null;
            var suppliesAfterPrep = state.Ledger.EquippedSupplies;
            var prepXp = evaluated.Preparation.HasValue ? PreparationXp(evaluated.Costs, ref suppliesAfterPrep) : 0;
            var end = Progression.CarryXp(state.Xp + prepXp, recipe.Xp, count, cap);
            if (prepXp > 0)
            {
                // Try consuming fewer inputs on a fresh checkpoint. Keep the original budget
                // if reducing it would remove the preparation XP needed to reach the same goal.
                var destination = Progression.CarryXp(state.Xp, recipe.Xp, count, cap);
                var reduced = Actions(state.Xp + prepXp, destination, recipe.Xp);
                if (reduced > 0 && reduced < count && GetBlock(state, method, reduced) is { } cheaper &&
                    Evaluate(scenario, state, method, cheaper) is { Preparation: not null } smaller)
                {
                    var smallerSupplies = state.Ledger.EquippedSupplies;
                    var credit = PreparationXp(smaller.Costs, ref smallerSupplies);
                    if (Progression.CarryXp(state.Xp + credit, recipe.Xp, reduced, cap) >= destination)
                    {
                        count = reduced;
                        evaluated = smaller;
                        block = cheaper;
                        prepXp = credit;
                        suppliesAfterPrep = smallerSupplies;
                    }
                }
                var startXp = Math.Min(cap, state.Xp + prepXp);
                count = startXp >= destination ? 0 : Actions(startXp, destination, recipe.Xp);
                end = Progression.CarryXp(startXp, recipe.Xp, count, cap);
                // Preparation was priced at the captured stats. Subsequent training uses the attained level.
                var trained = count == 0 ? null : GetBlock(state with
                    { Checkpoint = new(startXp, state.Ledger with { EquippedSupplies = suppliesAfterPrep }) }, method, count);
                if (trained is not null)
                    block = trained;
                production = AddTime(state.Production, count == 0 ? TimeSpan.Zero : block.Budget.Production) ?? production;
            }
            var supplies = method.Supplies.Count == 0 || count == 0 ? suppliesAfterPrep : block.Supplies;
            return new(new(end, evaluated.Ledger with { EquippedSupplies = supplies }), [.. state.Steps, new(recipe.Id, count, state.Xp, end)],
                [.. state.Costs, .. evaluated.Costs], production, AddTime(state.Preparation, evaluated.Preparation))
                { StageCosts = [.. state.StageCosts, evaluated.Costs] };
        }

        CookingBlock? GetBlock(LevelState state, CookingLevelRecipe method, long count)
        {
            var key = (method, state.Xp, count, new AllocationCheckpointKey(Allocations.Empty with
                { EquippedSupplies = method.Supplies.Count == 0 ? Allocations.Empty.EquippedSupplies : state.Ledger.EquippedSupplies }));
            if (!caches.TryGetValue(key, out var block))
                caches[key] = block = ReadBlock(state, method, count);
            return block;
        }

        LevelEvaluation? Evaluate(Scenario scenario, LevelState state, CookingLevelRecipe method, CookingBlock block)
        {
            var ledger = state.Ledger with { EquippedSupplies = Allocations.Empty.EquippedSupplies };
            var key = (scenario, new AllocationCheckpointKey(ledger), method.Recipe.Id, block.Attempts, block.Sets);
            if (!evaluations.TryGetValue(key, out var evaluated))
            {
                if (scenario.IsBankedLevel && scenario.DirectLevelAffordability(ledger, block.Budget.Materials) == false)
                    return null;
                evaluations[key] = evaluated = scenario.LevelAction(ledger, block.Budget, risk);
            }
            return evaluated;
        }

        double PreparationXp(IReadOnlyList<ProductionChainNode> costs,
            ref System.Collections.Immutable.ImmutableDictionary<string, long> supplies)
        {
            var xp = 0d;
            foreach (var node in costs)
            {
                if (node.Ingredients is { Count: > 0 } nested)
                    xp += PreparationXp(nested, ref supplies);
                if (node is not { RecipeId: { } id, UsesBaseStats: false, IsLocked: false,
                    UnresolvedQuantity: 0, ShortageQuantity: > 0 and var quantity } ||
                    !prepRecipes.TryGetValue(id, out var method) || !prepStats.TryGetValue(id, out var stats) ||
                    stats.RawDoubling is not (>= 0 and <= 1) ||
                    stats.Products?.Where(product => product.ItemId == node.Id && product.RawChance > 0).ToArray() is not [var lot] ||
                    lot.Quantity <= 0)
                    continue;
                // Failed attempts and confidence reserve crafts are not successful XP awards.
                var maximumLot = (decimal)lot.Quantity * (stats.RawDoubling > 0 ? 2 : 1);
                xp += (double)decimal.Ceiling(quantity / maximumLot) * method.Recipe.Xp;
                foreach (var supply in method.Supplies)
                {
                    var available = supplies.GetValueOrDefault(supply.Id, supply.Equipped);
                    var attempts = node.HasConfidenceFallback ? available : node.CraftsRequired ?? available;
                    supplies = supplies.SetItem(supply.Id, Math.Max(0, available - attempts));
                }
            }
            return xp;
        }

        CookingBlock? ReadBlock(LevelState state, CookingLevelRecipe method, long count)
        {
            var recipe = method.Recipe;
            var stats = recipe.Stats;
            var supply = state.Ledger.EquippedSupplies;
            var xp = state.Xp;
            var successes = 0L;
            var elapsed = 0d;
            var minimum = 1d;
            var endXp = Progression.CarryXp(state.Xp, recipe.Xp, count, cap);
            var maximumLevel = levels.Last(level => level.Xp <= endXp).Level;
            var equipmentBonus = method.Supplies.Sum(item => item.Proficiency);
            var maximum = CookingSuccess(method.ProficiencyWithoutSupplies + maximumLevel - levels[0].Level +
                equipmentBonus, method.Difficulty);
            var levelIndex = 0;
            while (successes < count)
            {
                token.ThrowIfCancellationRequested();
                while (levelIndex + 1 < levels.Count && levels[levelIndex + 1].Xp <= xp)
                    levelIndex++;
                var proficiency = method.ProficiencyWithoutSupplies + levels[levelIndex].Level - levels[0].Level;
                var ordinary = CookingSuccess(proficiency, method.Difficulty);
                var remaining = count - successes;
                var toNext = levelIndex + 1 < levels.Count ? Actions(xp, levels[levelIndex + 1].Xp, recipe.Xp) : 0;
                var batch = toNext > 0 ? Math.Min(remaining, toNext) : remaining;
                var left = (double)batch;
                minimum = Math.Min(minimum, ordinary);
                if (!(ordinary > 0))
                    return null;
                while (left > 1e-9)
                {
                    var equipped = method.Supplies.Where(item => supply.GetValueOrDefault(item.Id, item.Equipped) > 0).ToArray();
                    var chance = CookingSuccess(proficiency + equipped.Sum(item => item.Proficiency), method.Difficulty);
                    // Assume one dose per eligible attempt. Slot preservation can extend this coverage.
                    var attempts = equipped.Length == 0 ? left / chance :
                        Math.Min(left / chance, equipped.Min(item => supply.GetValueOrDefault(item.Id, item.Equipped)));
                    foreach (var item in equipped)
                        supply = supply.SetItem(item.Id, supply.GetValueOrDefault(item.Id, item.Equipped) - (long)Math.Ceiling(attempts));
                    elapsed += attempts * stats.RawInterval!.Value;
                    left -= attempts * chance;
                }
                successes += batch;
                xp = Progression.CarryXp(state.Xp, recipe.Xp, successes, cap);
            }
            if (!(elapsed >= 0 && elapsed < TimeSpan.MaxValue.TotalMilliseconds))
                return null;
            // Bound successes by the unassisted floor and ingredient spending by the least favorable
            // success/failure mix. No statistical excess or speculative reward offsets enter the ledger.
            var preserve = stats.RawPreservation is >= 0 and <= 1 ? stats.RawPreservation.Value : 0;
            var failure = stats.Cooking?.RawPreservationOnFailure is >= 0 and <= 1 ? stats.Cooking.RawPreservationOnFailure.Value : 0;
            var worst = Math.Min(minimum * preserve + (1 - minimum) * failure,
                maximum * preserve + (1 - maximum) * failure);
            var paid = request.UsesFullInputCosts ? 1 : Math.Clamp(1 - worst, 0, 1);
            var key = (count, minimum, paid);
            if (!budgetCounts.TryGetValue(key, out var reserve))
                budgetCounts[key] = reserve = ProductionConfidenceBudget.SuccessfulActions(count, minimum, paid, risk / 2);
            if (reserve is not { } funded || stats.ItemCosts!.Any(cost => cost.Quantity < 0) ||
                stats.CurrencyCosts!.Any(cost => cost.Quantity < 0))
                return null;
            var costs = stats.ItemCosts!.GroupBy(cost => cost.ItemId).Select(group => new ProductionMaterialEstimate(
                ProductionMaterialKind.Item, group.Key, group.Sum(cost => (decimal)cost.Quantity) * funded.InputSets, null, null))
                .Concat(stats.CurrencyCosts!.GroupBy(cost => cost.CurrencyId).Select(group => new ProductionMaterialEstimate(
                    ProductionMaterialKind.Currency, group.Key, group.Sum(cost => (decimal)cost.Quantity) * funded.Attempts, null, null)))
                .Where(cost => cost.RequiredQuantity > 0).ToArray();
            return new(supply, funded.Attempts, funded.InputSets, new(TimeSpan.FromMilliseconds(elapsed), costs));
        }
    }

    private sealed record CookingBlock(System.Collections.Immutable.ImmutableDictionary<string, long> Supplies,
        int Attempts, int Sets, LevelBudget Budget);

    private sealed partial class Scenario
    {
        public bool IsBankedLevel => bankedOnly;
    }
}
