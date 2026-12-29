// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace MasterPlanner.Core;

public static partial class ProductionChainCalculator
{
    public sealed record CookingSupply(string Id, int Equipped, double Proficiency, double Preservation = 0);
    public sealed record CookingLevelRecipe(LevelRecipe Recipe, double ProficiencyWithoutSupplies, double Difficulty,
        IReadOnlyList<CookingSupply> Supplies)
    {
        public IReadOnlyList<CookingSupply> OptionalSupplies { get; init; } = [];
    }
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
        var huntingScratch = NewHuntingScratch();
        var timed = new Scenario(request, catalog, false, cancellationToken: token, excludeBankedItems: !useBankedMaterials,
            huntingScratch: huntingScratch);
        var bank = useBankedMaterials ? new Scenario(request, catalog, false, cancellationToken: token, bankedOnly: true,
            huntingScratch: huntingScratch) : null;
        var gatheringCache = new Dictionary<Scenario.AcquisitionEstimateKey, GatheringCalculator.Estimate>();
        var mandatoryScenarios = new List<Scenario> { timed };
        timed.ShareAcquisitionEstimates(gatheringCache);
        if (bank is not null)
        {
            mandatoryScenarios.Add(bank);
            bank.ShareAcquisitionEstimates(gatheringCache);
        }
        var quantiles = new Dictionary<(int Attempts, double Chance, double Confidence), int>();
        timed.CacheLevelProductionBudgets(quantiles);
        bank?.CacheLevelProductionBudgets(quantiles);
        var boundaries = Progression.Boundaries(methods.Select(m => m.Recipe.UnlockXp), current, cap);
        const int stages = LevelStageLimit;
        var risk = (request.Model == CalculationModel.Expected ? .05 : .01) / stages;
        var caches = new Dictionary<(CookingLevelRecipe Method, double Xp, long Count, AllocationCheckpointKey Supplies), CookingBlock?>();
        var budgetCounts = new Dictionary<(long Successes, double Minimum, double Paid), (int Attempts, int InputSets)?>();
        var evaluations = new Dictionary<(Scenario Scenario, AllocationCheckpointKey Stock, string Id, int Attempts, int Sets), LevelEvaluation>();
        var preparationSources = new Dictionary<Scenario, Scenario>();
        var changedPreparationRecipes = new HashSet<string>(StringComparer.Ordinal);
        var equivalentPreparationItems = new Dictionary<string, bool>(StringComparer.Ordinal);
        var preparationHits = 0;
        var prepRecipes = recipes.ToDictionary(method => method.Recipe.Id, StringComparer.Ordinal);
        var prepStats = request.Recipes?.Where(row => row.Stats?.Cooking is not null).DistinctBy(row => row.RecipeId)
            .ToDictionary(row => row.RecipeId, row => row.Stats!, StringComparer.Ordinal) ?? [];
        var result = Search(timed, target, false, out var unresolved) ?? unresolved;
        var banked = bank is null ? null : Search(bank, cap, true, out _);
        var withoutSupplies = false;
        Scenario? procurement = null;
        if (methods.Any(method => method.Supplies.Count > 0))
        {
            var ordinary = new ProductionPlanRequest(request.Target, request.Inventory, request.Recipes?.Select(WithoutPreparationSupplies),
                request.RecipeDefinitions, request.GatheringSources?.SelectMany(group => group),
                request.PassiveSources, request.ShopPurchases.SelectMany(group => group).Distinct(), request.UpgradeRoutes,
                request.AccessibleUntimedSources)
            {
                Model = request.Model, NoPreservation = request.NoPreservation,
                FarmingHerbs = request.FarmingHerbs, FishingUnlockTraining = request.FishingUnlockTraining
            };
            var ordinaryCatalog = GetCatalog(ordinary);
            var ordinaryTimed = new Scenario(ordinary, ordinaryCatalog, false, cancellationToken: token, excludeBankedItems: !useBankedMaterials,
                huntingScratch: huntingScratch);
            procurement = ordinaryTimed;
            var ordinaryBank = bank is null ? null : new Scenario(ordinary, ordinaryCatalog, false, cancellationToken: token, bankedOnly: true,
                huntingScratch: huntingScratch);
            if (request.UpgradeRoutes is null && request.Target.ItemUpgradeId is null &&
                request.ShopPurchases.Count == ordinary.ShopPurchases.Count &&
                request.ShopPurchases.All(group => group.SequenceEqual(ordinary.ShopPurchases[group.Key])))
            {
                preparationSources.Add(ordinaryTimed, timed);
                if (ordinaryBank is not null)
                    preparationSources.Add(ordinaryBank, bank!);
            }
            mandatoryScenarios.Add(ordinaryTimed);
            ordinaryTimed.ShareAcquisitionEstimates(gatheringCache);
            if (ordinaryBank is not null)
            {
                mandatoryScenarios.Add(ordinaryBank);
                ordinaryBank.ShareAcquisitionEstimates(gatheringCache);
            }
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
        request.CookingGatheringMeasured?.Invoke(mandatoryScenarios.Sum(scenario => scenario.SharedGatheringHits),
            mandatoryScenarios.Sum(scenario => scenario.SharedGatheringMisses));
        if (request.CookingHuntingMemoMeasured is { } observeHunting)
            observeHunting(huntingScratch.IsValueCreated ? huntingScratch.Value.MemoHits : 0,
                huntingScratch.IsValueCreated ? huntingScratch.Value.MemoMisses : 0);
        request.CookingPreparationReused?.Invoke(preparationHits);
        preparationSources.Clear();
        // Keep optional procurement work accounting independent of the mandatory searches.
        foreach (var scenario in mandatoryScenarios)
            scenario.ShareAcquisitionEstimates(null);
        gatheringCache.Clear();
        if (useBankedMaterials && result is { Preparation: not null })
        {
            var incumbent = result;
            var selectedMethods = incumbent.Steps.Select(step => methods.First(method => method.Recipe.Id == step.ActivityId)).ToArray();
            var optional = selectedMethods.SelectMany(method => method.OptionalSupplies).ToArray();
            var trainingProducts = selectedMethods.SelectMany(method =>
                prepStats.GetValueOrDefault(method.Recipe.Id)?.Products ?? []).Select(product => product.ItemId).Distinct().ToArray();
            if (optional.Length > 0)
            {
                var scenario = procurement ?? new Scenario(request, catalog, false, cancellationToken: token, huntingScratch: huntingScratch);
                var work = OptionalSearchLimit.Adaptive(token);
                scenario.OptionalCookingWork = work;
                var equipped = methods.SelectMany(method => method.Supplies).DistinctBy(supply => supply.Id).ToArray();
                var attempts = incumbent.Steps.Select((step, index) => step.Actions /
                    CookingSuccess(selectedMethods[index].ProficiencyWithoutSupplies, selectedMethods[index].Difficulty)).Sum();
                var reserveByRecipe = new Lazy<int?[]>(() => incumbent.Steps.Select((step, index) =>
                    ProductionConfidenceBudget.SuccessfulActions(step.Actions,
                        CookingSuccess(selectedMethods[index].ProficiencyWithoutSupplies, selectedMethods[index].Difficulty),
                        1, risk / 2, work)?.Attempts).ToArray());
                CookingSupply[]? bestOwned = null;
                var evaluated = new HashSet<(CookingSupply First, CookingSupply? Second)>();
                var setups = CookingCoverage(optional, request.Inventory, attempts,
                    (supply, limit) => scenario.CookingBankProduction(supply.Id, limit, risk / 2, trainingProducts),
                    () => bestOwned, AttemptsWith, batchSizes: scenario.CookingProcurementBatchSizes)
                    .Select<CookingSupply[], Func<LevelState, LevelState?>>(setup => best => EvaluateSetup(setup, best));
                work.Resume();
                try { result = CompareOptional(incumbent, setups, Elapsed); }
                finally { work.Pause(); ReportCookingWork(request, work); }
                if (!ReferenceEquals(result, incumbent))
                    withoutSupplies = false;

                static IEnumerable<CookingSupply> ForRecipe(CookingLevelRecipe method, CookingSupply[] setup) =>
                    from supply in setup
                    join option in method.OptionalSupplies on supply.Id equals option.Id
                    select option with { Equipped = supply.Equipped };

                double AttemptsWith(CookingSupply[] held)
                {
                    var total = 0d;
                    for (var i = 0; i < selectedMethods.Length; i++)
                    {
                        var method = selectedMethods[i];
                        var active = ForRecipe(method, held).ToArray();
                        var used = CookingAttempts(incumbent.Steps[i].Actions,
                            method.ProficiencyWithoutSupplies, method.Difficulty, active);
                        total += used;
                        // Hold only charges that remain available for the following stage.
                        held = held.Select(supply => active.Any(item => item.Id == supply.Id)
                            ? supply with { Equipped = (int)Math.Max(0, supply.Equipped - Math.Ceiling(used * (1 - supply.Preservation))) }
                            : supply).ToArray();
                    }
                    return total;
                }

                LevelState? EvaluateSetup(CookingSupply[] setup, LevelState best)
                {
                    try
                    {
                        var candidate = CompareSetup(setup, best, out var completedLoss);
                        work.RecordLevelComparison(candidate is not null || completedLoss,
                            candidate is not null && Elapsed(candidate) < Elapsed(best));
                        return candidate;
                    }
                    catch (OptionalSearchLimit.Exhausted)
                    {
                        work.RecordLevelInterruption();
                        throw;
                    }
                }

                LevelState? CompareSetup(CookingSupply[] setup, LevelState best, out bool completedLoss, bool refine = true)
                {
                    completedLoss = false;
                    token.ThrowIfCancellationRequested();
                    work.Candidates++;
                    if (!scenario.CanProcureCooking(setup, equipped, out var potentialProcurement)) return null;
                    if (!potentialProcurement && !selectedMethods.Any(method => setup.Any(supply =>
                        method.OptionalSupplies.Any(option => option.Id == supply.Id) &&
                        CookingSuccess(method.ProficiencyWithoutSupplies, method.Difficulty) <
                        CookingSuccess(method.ProficiencyWithoutSupplies + method.OptionalSupplies.First(option => option.Id == supply.Id).Proficiency, method.Difficulty))))
                        return null;
                    // Recursive preparation can award Cooking XP and replace training actions.
                    // Only use the training-only bound when that cannot happen.
                    var bestTraining = potentialProcurement || selectedMethods.Any(method => method.Recipe.Stats.ItemCosts!.Count > 0 ||
                        method.Recipe.Stats.CurrencyCosts!.Count > 0) ? 0 : incumbent.Steps.Select((step, index) =>
                    {
                        var method = selectedMethods[index];
                        var maximum = CookingSuccess(method.ProficiencyWithoutSupplies + levels[^1].Level - levels[0].Level +
                            ForRecipe(method, setup)
                                .Sum(supply => supply.Proficiency), method.Difficulty);
                        return step.Actions * method.Recipe.Stats.RawInterval!.Value / maximum;
                    }).Sum();
                    if (bestTraining >= Elapsed(best).TotalMilliseconds)
                        return null;
                    setup = setup.Select(supply =>
                    {
                        var applicable = reserveByRecipe.Value.Where((_, index) => selectedMethods[index].OptionalSupplies
                            .Any(option => option.Id == supply.Id)).ToArray();
                        return applicable.Any(count => count is null) ? supply : supply with
                        {
                            Equipped = (int)Math.Min(supply.Equipped, applicable.Sum(count => (long)count!.Value))
                        };
                    }).ToArray();
                    if (!evaluated.Add((setup[0], setup.Length == 2 ? setup[1] : null)))
                        return null;
                    if (!scenario.CanProcureCooking(setup, equipped, out var procurement) ||
                        !work.TryBeginCandidate(procurement,
                            1 - bestTraining / Math.Max(1, Elapsed(best).TotalMilliseconds)))
                        return null;
                    try
                    {
                        var funded = scenario.CookingProcurement(Allocations.Empty, setup, equipped, risk, trainingProducts, creditSkill: "MelvorBase:Cooking");
                        if (funded.Preparation is not { } preparation || preparation >= Elapsed(best))
                            return null;
                        var supplyRows = CookingSupplyRows(setup, equipped, funded.Costs, request.Inventory).ToArray();
                        var openingXp = Math.Min(cap, current + ProcurementXp(funded.Costs, node =>
                            node.RecipeId is { } id && prepRecipes.TryGetValue(id, out var recipe) &&
                            node.CookingExpectedSuccesses is > 0 and var successes ? recipe.Recipe.Xp * successes : 0));
                        var opening = new LevelState(new(openingXp, funded.Ledger), [], supplyRows, TimeSpan.Zero, preparation);
                        var state = opening;
                        for (var index = 0; index < selectedMethods.Length; index++)
                        {
                            var method = selectedMethods[index];
                            var end = incumbent.Steps[index].EndXp;
                            if (state.Xp >= end)
                                continue;
                            var adjusted = method with
                            {
                                Supplies = ForRecipe(method, setup).ToArray()
                            };
                            if (Advance(scenario, state, adjusted, Actions(state.Xp, end, method.Recipe.Xp))
                                is not { Preparation: not null } next)
                            {
                                if (openingXp == current) return null;
                                break;
                            }
                            if (openingXp == current && Elapsed(next) >= Elapsed(best))
                            {
                                completedLoss = next.Xp >= target &&
                                    (index == selectedMethods.Length - 1 || next.Xp >= incumbent.Steps[^1].EndXp) &&
                                    !next.Costs.Any(HasFundingGap);
                                return null;
                            }
                            if (next.Costs.Any(HasFundingGap))
                            {
                                if (openingXp == current) return null;
                                break;
                            }
                            state = next;
                        }
                        if (openingXp > current && openingXp < target)
                        {
                            try
                            {
                                var alternatives = methods.Select(method => method with { Supplies = ForRecipe(method, setup).ToArray() }).ToArray();
                                var reranked = Search(scenario, target, false, out _, alternatives, opening: opening);
                                if (reranked is not null && !reranked.Costs.Any(HasFundingGap) && (state.Xp < target || Elapsed(reranked) < Elapsed(state)))
                                    state = reranked;
                            }
                            catch (OptionalSearchLimit.Exhausted) { }
                        }
                        if (state.Xp < target)
                            return null;
                        if (state.Steps.Length == 0)
                            state = state with { Steps = [new(selectedMethods[0].Recipe.Id, 0, current, openingXp)], StageCosts = [[]] };
                        if (funded.Costs.All(cost => cost.ShortageQuantity == 0))
                            bestOwned = setup;
                        if (state.StageCosts is [var first, ..])
                            state = state with { StageCosts = new[] { supplyRows.Concat(first).ToArray() }.Concat(state.StageCosts.Skip(1)).ToArray() };
                        work.EndCandidate(true, Elapsed(state) < Elapsed(best));
                        if (refine && openingXp > current && openingXp < target && potentialProcurement && !work.IsExhausted)
                        {
                            var reduced = setup.Select(supply => supply with { Equipped = Math.Clamp(
                                supply.Equipped - (int)state.Ledger.EquippedSupplies.GetValueOrDefault(supply.Id, supply.Equipped),
                                0, supply.Equipped) }).Where(supply => supply.Equipped > 0).ToArray();
                            if (reduced.Length > 0 && !reduced.SequenceEqual(setup))
                            {
                                try
                                {
                                    var smaller = CompareSetup(reduced, state, out _, false);
                                    if (smaller is not null && Elapsed(smaller) < Elapsed(state)) state = smaller;
                                }
                                catch (OptionalSearchLimit.Exhausted) { }
                            }
                        }
                        return state;
                    }
                    finally { work.EndCandidate(false, false); }
                }
            }
        }
        var first = methods.FirstOrDefault(m => m.Recipe.Id == result?.Steps.FirstOrDefault().ActivityId)?.Recipe ?? methods[0].Recipe;
        var locked = result?.Steps.Sum(step => step.Actions) != 0 && !(first.UnlockXp <= (result?.Steps.FirstOrDefault().StartXp ?? current));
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

        static LevelStep[] Steps(LevelState? state) => state?.Steps.Select((step, index) =>
            new LevelStep(step.ActivityId, step.Actions) { StartXp = step.StartXp, EndXp = step.EndXp,
                Materials = state.StageCosts.Count > index ? state.StageCosts[index] : [] }).ToArray() ?? [];

        LevelState? Search(Scenario scenario, double goal, bool onlyBank, out LevelState? partial,
            CookingLevelRecipe[]? alternatives = null, Scenario? alternativeBank = null, LevelState? opening = null)
        {
            var candidates = alternatives ?? methods;
            // The scenario also evaluates stock breakpoints for the timed search.
            // Its last working allocation is never a starting balance for a new forecast.
            var start = opening ?? new LevelState(new(current, Allocations.Empty), [], [], TimeSpan.Zero, TimeSpan.Zero);
            LevelState? best = onlyBank ? start : null;
            LevelState? untimed = null;
            // Keep completed fixed routes before exploring stock and unlock alternatives.
            foreach (var method in candidates.Where(EligibleAtStart))
                Consider(Advance(scenario, start, method, Actions(start.Xp, goal, method.Recipe.Xp)));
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
                    var supplyThresholds = fixedRecipe is null && candidates.Length > 1 &&
                        method.Supplies.Any(item => state.Ledger.EquippedSupplies.GetValueOrDefault(item.Id, item.Equipped) > 0)
                        ? GetBlock(state, method, finish, scenario.OptionalCookingWork)?.SupplyThresholds ?? []
                        : [];
                    foreach (var count in new[] { finish, threshold }.Concat(supplyThresholds)
                        .Where(n => n > 0 && n <= finish).Distinct())
                    {
                        if (probes >= LevelProbeLimit)
                            break;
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

            bool EligibleAtStart(CookingLevelRecipe method) => fixedRecipe is not null && !onlyBank || method.Recipe.UnlockXp <= start.Xp;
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
            var block = GetBlock(state, method, count, scenario.OptionalCookingWork);
            if (block is null || AddTime(state.Production, block.Budget.Production) is not { } production)
                return null;
            var evaluated = Evaluate(scenario, state, method, block);
            if (evaluated is null)
                return null;
            var suppliesAfterPrep = state.Ledger.EquippedSupplies;
            var consumeDuringPreparation = scenario.OptionalCookingWork is null;
            var prepXp = evaluated.Preparation.HasValue ? PreparationXp(evaluated.Costs, ref suppliesAfterPrep, consumeDuringPreparation) : 0;
            var end = Progression.CarryXp(state.Xp + prepXp, recipe.Xp, count, cap);
            if (prepXp > 0)
            {
                // Try consuming fewer inputs on a fresh checkpoint. Keep the original budget
                // if reducing it would remove the preparation XP needed to reach the same goal.
                var destination = Progression.CarryXp(state.Xp, recipe.Xp, count, cap);
                var reduced = Actions(state.Xp + prepXp, destination, recipe.Xp);
                if (reduced > 0 && reduced < count && GetBlock(state, method, reduced, scenario.OptionalCookingWork) is { } cheaper &&
                    Evaluate(scenario, state, method, cheaper) is { Preparation: not null } smaller)
                {
                    var smallerSupplies = state.Ledger.EquippedSupplies;
                    var credit = PreparationXp(smaller.Costs, ref smallerSupplies, consumeDuringPreparation);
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
                    { Checkpoint = new(startXp, state.Ledger with { EquippedSupplies = suppliesAfterPrep }) }, method, count, scenario.OptionalCookingWork);
                if (trained is not null)
                    block = trained;
                production = AddTime(state.Production, count == 0 ? TimeSpan.Zero : block.Budget.Production) ?? production;
            }
            var supplies = method.Supplies.Count == 0 || count == 0 ? suppliesAfterPrep : block.Supplies;
            return new(new(end, evaluated.Ledger with { EquippedSupplies = supplies }), [.. state.Steps, new(recipe.Id, count, state.Xp, end)],
                [.. state.Costs, .. evaluated.Costs], production, AddTime(state.Preparation, evaluated.Preparation))
                { StageCosts = [.. state.StageCosts, evaluated.Costs] };
        }

        CookingBlock? GetBlock(LevelState state, CookingLevelRecipe method, long count, OptionalSearchLimit? work)
        {
            var key = (method, state.Xp, count, new AllocationCheckpointKey(Allocations.Empty with
                { EquippedSupplies = method.Supplies.Count == 0 ? Allocations.Empty.EquippedSupplies : state.Ledger.EquippedSupplies }));
            if (!caches.TryGetValue(key, out var block))
                caches[key] = block = ReadBlock(state, method, count, work);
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
                // Duration and preparation XP are calculated separately for each training stage.
                // The shared result contains only the material resolution and its closing ledger.
                if (preparationSources.TryGetValue(scenario, out var source) &&
                    evaluations.TryGetValue((source, key.Item2, key.Id, key.Attempts, key.Sets), out var reusable) &&
                    block.Budget.Materials.All(cost => cost.Kind == ProductionMaterialKind.Currency || EquivalentPreparation(cost.Id)))
                {
                    evaluated = reusable;
                    preparationHits++;
                }
                else
                    evaluated = scenario.LevelAction(ledger, block.Budget, risk);
                evaluations.Add(key, evaluated);
            }
            return evaluated;
        }

        EffectiveArtisanRecipeSnapshot WithoutPreparationSupplies(EffectiveArtisanRecipeSnapshot row)
        {
            if (row.Stats?.Cooking is not { } cooking || !prepRecipes.TryGetValue(row.RecipeId, out var method) ||
                method.Supplies.Count == 0)
                return row;
            var success = CookingSuccess(method.ProficiencyWithoutSupplies, method.Difficulty);
            if (cooking.RawSuccessChance == success)
                return row;
            changedPreparationRecipes.Add(row.RecipeId);
            return row with { Stats = row.Stats with { Cooking = cooking with { RawSuccessChance = success } } };
        }

        bool EquivalentPreparation(string item)
        {
            if (changedPreparationRecipes.Count == 0)
                return true;
            if (equivalentPreparationItems.TryGetValue(item, out var equivalent))
                return equivalent;

            // Check every reachable recipe, including conditional and losing routes. An incomplete
            // dependency walk cannot establish equivalence. Normalization changes success only,
            // so both catalogs have the same dependency edges.
            ProductionDependencies? dependencies = null;
            foreach (var step in WalkDependencies([], [item], [],
                id => (catalog.Products.GetValueOrDefault(id) ?? []).Select(row => row.Id),
                id => catalog.Recipes.GetValueOrDefault(id) ?? [], id => request.ShopPurchases[id],
                id => request.GatheringSources?[id] ?? [], request.FarmingHerbs))
            {
                token.ThrowIfCancellationRequested();
                dependencies = step;
            }
            equivalent = dependencies is not null && !dependencies.Recipes.Overlaps(changedPreparationRecipes);
            equivalentPreparationItems.Add(item, equivalent);
            return equivalent;
        }

        double PreparationXp(IReadOnlyList<ProductionChainNode> costs,
            ref System.Collections.Immutable.ImmutableDictionary<string, long> supplies, bool consumeSupplies)
        {
            var xp = 0d;
            foreach (var node in costs)
            {
                if (node.Ingredients is { Count: > 0 } nested)
                    xp += PreparationXp(nested, ref supplies, consumeSupplies);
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
                if (!consumeSupplies)
                    continue;
                foreach (var supply in method.Supplies)
                {
                    var available = supplies.GetValueOrDefault(supply.Id, supply.Equipped);
                    var attempts = node.HasConfidenceFallback ? available : node.CraftsRequired ?? available;
                    supplies = supplies.SetItem(supply.Id, Math.Max(0, available - attempts));
                }
            }
            return xp;
        }

        CookingBlock? ReadBlock(LevelState state, CookingLevelRecipe method, long count, OptionalSearchLimit? work)
        {
            var recipe = method.Recipe;
            var stats = recipe.Stats;
            var supply = state.Ledger.EquippedSupplies;
            var xp = state.Xp;
            var successes = 0L;
            List<long>? supplyThresholds = null;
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
                        Math.Min(left / chance, equipped.Min(item =>
                            supply.GetValueOrDefault(item.Id, item.Equipped) / (1 - item.Preservation)));
                    var depleted = false;
                    foreach (var item in equipped)
                    {
                        var remainingDoses = Math.Max(0, supply.GetValueOrDefault(item.Id, item.Equipped) -
                            (long)Math.Ceiling(attempts * (1 - item.Preservation)));
                        depleted |= remainingDoses == 0 && item.Proficiency != 0;
                        supply = supply.SetItem(item.Id, remainingDoses);
                    }
                    elapsed += attempts * stats.RawInterval!.Value;
                    left -= attempts * chance;
                    if (depleted)
                    {
                        var checkpoint = successes + (long)Math.Ceiling(batch - left - 1e-9);
                        if (checkpoint > 0 && checkpoint < count)
                            (supplyThresholds ??= []).Add(checkpoint);
                    }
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
                budgetCounts[key] = reserve = ProductionConfidenceBudget.SuccessfulActions(count, minimum, paid, risk / 2, work);
            if (reserve is not { } funded || stats.ItemCosts!.Any(cost => cost.Quantity < 0) ||
                stats.CurrencyCosts!.Any(cost => cost.Quantity < 0))
                return null;
            var costs = stats.ItemCosts!.GroupBy(cost => cost.ItemId).Select(group => new ProductionMaterialEstimate(
                ProductionMaterialKind.Item, group.Key, group.Sum(cost => (decimal)cost.Quantity) * funded.InputSets, null, null))
                .Concat(stats.CurrencyCosts!.GroupBy(cost => cost.CurrencyId).Select(group => new ProductionMaterialEstimate(
                    ProductionMaterialKind.Currency, group.Key, group.Sum(cost => (decimal)cost.Quantity) * funded.Attempts, null, null)))
                .Where(cost => cost.RequiredQuantity > 0).ToArray();
            return new(supply, funded.Attempts, funded.InputSets, new(TimeSpan.FromMilliseconds(elapsed), costs),
                supplyThresholds ?? []);
        }
    }

    private sealed record CookingBlock(System.Collections.Immutable.ImmutableDictionary<string, long> Supplies,
        int Attempts, int Sets, LevelBudget Budget, IReadOnlyList<long> SupplyThresholds);

    private sealed partial class Scenario
    {
        public bool IsBankedLevel => bankedOnly;
    }
}
