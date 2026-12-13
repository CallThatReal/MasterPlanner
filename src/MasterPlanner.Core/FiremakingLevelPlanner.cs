// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace MasterPlanner.Core;

public static partial class ProductionChainCalculator
{
    public sealed record LevelRecipe(string Id, string ItemId, double Xp, double? UnlockXp,
        EffectiveArtisanRecipeStats Stats, IReadOnlyList<RecipeRequirement> Prerequisites)
    {
        public bool Smithing { get; init; }
        public bool StepArtisan { get; init; }
        public bool TracksPreparationXp => Smithing || StepArtisan;
        public bool Sacrificed { get; init; }
        public double OrdinaryXp { get; init; }
        public SmithingStepSupply? SmithingSupply { get; init; }
        public IReadOnlyList<ProducedGate> ProducedGates { get; init; } = [];
    }
    public sealed record ProducedGate(string ItemId, long Quantity);
    public sealed record SmithingStepSupply(string Id, long Quantity, double Preservation, double SkipBonus,
        double DoublingBonus = 0, double MaterialPreservationBonus = 0);
    public sealed record LevelStep(string RecipeId, long Actions)
    {
        public double StartXp { get; init; }
        public double EndXp { get; init; }
        public IReadOnlyList<ProductionChainNode> Materials { get; init; } = [];
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public HerbloreConsumablePhase? BrewingSupply { get; init; }
        public bool Equals(LevelStep? other) => other is not null && RecipeId == other.RecipeId &&
            Actions == other.Actions && StartXp.Equals(other.StartXp) && EndXp.Equals(other.EndXp);
        public override int GetHashCode() => HashCode.Combine(RecipeId, Actions, StartXp, EndXp);
    }
    public sealed record LevelForecast(IReadOnlyList<LevelStep> Steps, ProductionChainNode Plan,
        double? BankedXp, IReadOnlyList<LevelStep> BankedSteps);

    private const int LevelStageLimit = 14;
    private const int LevelBeamWidth = 4;
    private const int LevelProbeLimit = 1_200;
    private const int BeastcraftingTimedProbeLimit = 240;
    private const int LateUnlockProbeLimit = 160;
    private const int EarlierBridgeCheckpointLimit = 2;
    private const int PreparationSizingLimit = 3;
    private sealed record LevelState(ProgressionCheckpoint<Allocations> Checkpoint, TrainingStep<long>[] Steps,
        ProductionChainNode[] Costs, TimeSpan Production, TimeSpan? Preparation)
    {
        public double Xp => Checkpoint.Xp;
        public Allocations Ledger => Checkpoint.Ledger;
        public IReadOnlyList<ProductionChainNode[]> StageCosts { get; init; } = [];
        public LevelState? Previous { get; init; }
        public bool BankFunded { get; init; }
        public bool Partial { get; init; }
        public IReadOnlyList<HerbloreConsumablePhase?> BrewingSupplies { get; init; } = [];
    }
    private sealed record LevelBudget(TimeSpan Production, IReadOnlyList<ProductionMaterialEstimate> Materials);
    private sealed record LevelEvaluation(Allocations Ledger, ProductionChainNode[] Costs, TimeSpan? Preparation, bool Partial = false);

    public static LevelForecast? ForecastLevel(ProductionPlanRequest request, IReadOnlyList<LevelRecipe> recipes,
        double current, double target, double cap, string? fixedRecipe = null, CancellationToken token = default,
        bool useBankedMaterials = true)
    {
        token.ThrowIfCancellationRequested();
        if (!double.IsFinite(cap) || !Progression.IsValid(current, target, cap))
            return null;
        var methods = recipes.Where(method => method.Xp is > 0 and < double.PositiveInfinity &&
            (fixedRecipe is null || method.Id == fixedRecipe)).ToArray();
        if (methods.Length == 0)
            return null;

        var smithing = recipes.Where(recipe => recipe.TracksPreparationXp).ToDictionary(recipe => recipe.Id, StringComparer.Ordinal);
        var catalog = GetCatalog(request);
        var huntingScratch = NewHuntingScratch();
        var timed = new Scenario(request, catalog, false, cancellationToken: token, excludeBankedItems: !useBankedMaterials,
            huntingScratch: huntingScratch);
        var bank = useBankedMaterials ? new Scenario(request, catalog, false, cancellationToken: token, bankedOnly: true,
            huntingScratch: huntingScratch) : null;
        var herblore = request.Target.SourceSkillId == "MelvorBase:Herblore";
        var beastcrafting = request.Target.SourceSkillId == "MelvorBase:Beastcrafting";
        var gatheringCache = herblore
            ? new Dictionary<Scenario.AcquisitionEstimateKey, GatheringCalculator.Estimate>() : null;
        if (gatheringCache is not null)
            timed.ShareAcquisitionEstimates(gatheringCache);
        var quantiles = new Dictionary<(int Attempts, double Chance, double Confidence), int>();
        timed.CacheLevelProductionBudgets(quantiles);
        bank?.CacheLevelProductionBudgets(quantiles);
        var start = Start(timed);
        var risk = (request.Model == CalculationModel.Expected ? .05 : .01) / LevelStageLimit;
        var unlocks = Progression.Boundaries(methods.Select(method => method.UnlockXp), current, cap);
        var budgets = new Dictionary<(string Recipe, long Count), LevelBudget?>();
        var evaluations = new Dictionary<(Scenario Scenario, AllocationCheckpointKey Ledger, string Recipe, long Count, double Xp), LevelEvaluation>();
        var herbloreUnlocks = herblore ? smithing.Values.Select(method => method.UnlockXp)
            .OfType<double>().Distinct().Order().ToArray() : [];
        LevelState? banked = null;
        if (bank is not null)
            banked = Search(bank, Start(bank), cap, true, bank, out _);
        var result = Search(timed, start, target, false, bank, out var fallback);
        var resultScenario = timed;
        if (bank is not null && fixedRecipe is null)
        {
            // Stock breakpoints can crowd earlier unlock routes out of the bounded search.
            var independent = new Scenario(request, catalog, false, cancellationToken: token, excludeBankedItems: true,
                huntingScratch: huntingScratch);
            if (gatheringCache is not null)
            {
                // Give the independent comparison room for its own shortages and supply balances.
                gatheringCache.Clear();
                independent.ShareAcquisitionEstimates(gatheringCache);
            }
            independent.CacheLevelProductionBudgets(quantiles);
            if (Search(independent, Start(independent), target, false, null, out _) is { } baseline &&
                AddTime(baseline.Production, baseline.Preparation).HasValue)
            {
                var repriced = EvaluateRoute(baseline.Steps);
                if (repriced is not null && Better(repriced, result))
                    result = repriced;
                // If using stock changes acquisition choices, the original acquisition plan is still an option.
                if (Better(baseline, result))
                {
                    result = baseline;
                    resultScenario = independent;
                }
            }
        }
        if (result is not null && smithing.Count > 0 && fixedRecipe is null && !herblore)
            result = CompareLaterUnlocks(result, resultScenario);
        result ??= fallback;
        if (result is null && fixedRecipe is not null)
            result = Advance(timed, start, methods[0], Actions(current, target, methods[0].Xp), target);
        var first = methods.FirstOrDefault(method => method.Id == result?.Steps.FirstOrDefault().ActivityId) ?? methods[0];
        var costs = result?.Costs ?? [];
        var production = result?.Production;
        var preparation = result?.Preparation;
        var locked = !LevelEligible(first, current, start.Ledger);
        var plan = new ProductionChainNode(ProductionMaterialKind.Item, first.ItemId, null, null, 0, null,
            null, first.Id, result?.Steps.Sum(step => step.Actions), [], production, result?.Partial == true ? null : preparation,
            result?.Partial == true ? null : AddTime(preparation, production), costs, [])
        {
            IsLocked = locked,
            Prerequisites = locked ? first.Prerequisites : [],
            HasConfidenceFallback = costs.Any(HasBudgetGap),
            ScheduledPreparation = herblore ? preparation : null
        };
        return new(RouteSteps(result), plan, banked?.Xp, RouteSteps(banked));

        static LevelStep[] RouteSteps(LevelState? state) => state?.Steps.Select((step, index) =>
            new LevelStep(step.ActivityId, step.Actions) { StartXp = step.StartXp, EndXp = step.EndXp,
                Materials = state.StageCosts.ElementAtOrDefault(index) ?? [], BrewingSupply = state.BrewingSupplies.ElementAtOrDefault(index) }).ToArray() ?? [];

        LevelState Start(Scenario scenario) => new(new(current, scenario.LevelLedger), [], [], TimeSpan.Zero, TimeSpan.Zero);

        LevelState? EvaluateRoute(IReadOnlyList<TrainingStep<long>> steps)
        {
            var state = start;
            foreach (var step in steps)
            {
                token.ThrowIfCancellationRequested();
                var method = methods.FirstOrDefault(method => method.Id == step.ActivityId);
                if (method is null || !LevelEligible(method, state.Xp, state.Ledger) ||
                    Advance(timed, state, method, method.TracksPreparationXp ? Actions(state.Xp, step.EndXp, method.Xp) : step.Actions,
                        step.EndXp) is not { Preparation: not null } next)
                    return null;
                state = next;
            }
            return state.Xp >= target && AddTime(state.Production, state.Preparation).HasValue ? state : null;
        }

        LevelState CompareLaterUnlocks(LevelState incumbent, Scenario scenario)
        {
            // Keep the original prefix allocation, including the effects of prep XP
            // and finite supplies. Replaying only the displayed crafts can lose it.
            var best = incumbent;
            var probes = 0;
            var frontier = new[] { incumbent };
            for (var pass = 0; pass < 2 && probes < LateUnlockProbeLimit; pass++)
            {
                var next = new List<LevelState>();
                foreach (var route in frontier)
                {
                    if (route.Steps.Length >= LevelStageLimit || route.Previous is not { } prefix ||
                        !smithing.TryGetValue(route.Steps[^1].ActivityId, out var stem))
                        continue;
                    foreach (var group in methods.Where(method => method.UnlockXp > prefix.Xp && method.UnlockXp < target)
                        .GroupBy(method => method.UnlockXp!.Value).OrderBy(group => group.Key))
                    {
                        token.ThrowIfCancellationRequested();
                        if (probes++ >= LateUnlockProbeLimit)
                            break;
                        if (Advance(scenario, prefix, stem, Actions(prefix.Xp, group.Key, stem.Xp), group.Key) is not { Preparation: not null } bridge ||
                            Elapsed(bridge) >= Elapsed(best))
                            continue;
                        foreach (var method in group)
                        {
                            if (probes++ >= LateUnlockProbeLimit)
                                break;
                            if (Advance(scenario, bridge, method, Actions(bridge.Xp, target, method.Xp), target) is not { Preparation: not null } finish ||
                                finish.Xp < target)
                                continue;
                            next.Add(finish);
                            if (Elapsed(finish) < Elapsed(best))
                                best = finish;
                        }
                    }
                }
                if (pass == 0)
                    best = CompareEarlierBridge(best);
                frontier = next.OrderBy(Elapsed).Take(2).ToArray();
            }
            return best;

            LevelState CompareEarlierBridge(LevelState route)
            {
                if (route.Previous is not { Previous: { } anchor } bridge ||
                    !smithing.TryGetValue(bridge.Steps[^1].ActivityId, out var stem) ||
                    !smithing.TryGetValue(route.Steps[^1].ActivityId, out var finish) ||
                    stem.UnlockXp is not { } stemUnlock || finish.UnlockXp is not { } finishUnlock ||
                    anchor.Xp >= finishUnlock)
                    return route;

                // An early recipe can save training time while consuming stock that
                // the final recipe needs. Reprice the whole tail from each original ledger.
                var shortest = route;
                var finishCosts = finish.Stats.ItemCosts!;
                foreach (var producer in methods.Where(method =>
                    method.Id != stem.Id && !method.Sacrificed && method.UnlockXp <= anchor.Xp &&
                    method.Stats.Products?.Any(product => product is { RawChance: 1, Quantity: > 0 } &&
                        finishCosts.Any(cost => cost.Quantity > 0 && cost.ItemId == product.ItemId)) == true)
                    .OrderByDescending(method => method.Xp).Take(2))
                {
                    var from = anchor;
                    while (from.Previous is { } previous && previous.Xp >= producer.UnlockXp)
                        from = previous;
                    Compare(from, producer);
                }
                var earlier = anchor.Previous;
                for (var checkpoint = 0; checkpoint < EarlierBridgeCheckpointLimit &&
                    earlier is not null && earlier.Xp >= stemUnlock && probes + 2 <= LateUnlockProbeLimit;
                    checkpoint++, earlier = earlier.Previous)
                    Compare(earlier, stem);
                return shortest;

                void Compare(LevelState from, LevelRecipe training)
                {
                    if (probes + 2 > LateUnlockProbeLimit)
                        return;
                    token.ThrowIfCancellationRequested();
                    probes++;
                    if (Advance(scenario, from, training, Actions(from.Xp, finishUnlock, training.Xp), finishUnlock)
                        is not { Preparation: not null } replacement)
                        return;
                    probes++;
                    if (Advance(scenario, replacement, finish, Actions(replacement.Xp, target, finish.Xp), target)
                        is { Preparation: not null } candidate && candidate.Xp >= target && Elapsed(candidate) < Elapsed(shortest))
                        shortest = candidate;
                }
            }
        }

        LevelState? Search(Scenario scenario, LevelState initial, double goal, bool onlyBank, Scenario? stockScenario,
            out LevelState? unresolved)
        {
            LevelState? best = onlyBank ? initial : null;
            unresolved = null;
            // A separately validated bank route can bridge several early unlocks.
            // Keep it in consideration even when short timed prefixes fill the beam.
            LevelState[] frontier = beastcrafting && !onlyBank && fixedRecipe is null && stockScenario is not null &&
                banked is { Steps.Length: > 0 and < LevelStageLimit } prefix && prefix.Xp < goal
                ? [initial, prefix with { BankFunded = true }] : [initial];
            var probes = 0;
            var timedProbes = 0;
            var stockProbes = 0;
            var timedLimit = beastcrafting && !onlyBank ? BeastcraftingTimedProbeLimit : LevelProbeLimit;
            for (var stage = 0; stage < LevelStageLimit && frontier.Length > 0 && probes < LevelProbeLimit && timedProbes < timedLimit; stage++)
            {
                var next = new List<LevelState>();
                var stockProbesPending = new List<(LevelState State, LevelRecipe Method, long Finish)>();
                foreach (var state in frontier)
                foreach (var method in methods)
                {
                    token.ThrowIfCancellationRequested();
                    if (!LevelEligible(method, state.Xp, state.Ledger) ||
                        state.Steps.Length >= LevelStageLimit ||
                        !state.BankFunded && state.Steps.LastOrDefault().ActivityId == method.Id ||
                        probes >= LevelProbeLimit || timedProbes >= timedLimit)
                        continue;
                    var finish = Actions(state.Xp, goal, method.Xp);
                    var nextUnlock = Progression.NextBoundary(unlocks, state.Xp, goal);
                    var threshold = nextUnlock is { } boundary ? Actions(state.Xp, boundary, method.Xp) : 0;
                    var productionThresholds = method.Stats.Herblore is not null && method.Stats.Products?.FirstOrDefault() is
                        { Quantity: > 0, RawChance: 1 } potion
                        ? methods.Where(candidate => candidate.UnlockXp is not null).SelectMany(candidate => candidate.ProducedGates)
                            .Where(gate => gate.ItemId == potion.ItemId)
                            .Select(gate => (long)Math.Ceiling((gate.Quantity -
                                (state.Ledger.Produced?.GetValueOrDefault(gate.ItemId) ?? 0)) / potion.Quantity)).Where(count => count < finish)
                        : [];
                    foreach (var count in new[] { finish, threshold }.Concat(productionThresholds).Where(count => count > 0).Distinct())
                    {
                        if (beastcrafting && !onlyBank && timedProbes >= timedLimit)
                            break;
                        probes++;
                        timedProbes++;
                        // Further preparation can only add time. Preserve equal-time route order.
                        if (!method.TracksPreparationXp && best is not null && (!onlyBank || best.Xp >= goal) &&
                            Budget(method, count) is { } candidateBudget &&
                            AddTime(Elapsed(state), candidateBudget.Production) >= Elapsed(best))
                            continue;
                        var stageTarget = count == finish ? goal : count == threshold && !productionThresholds.Contains(count) ? nextUnlock : null;
                        if (Advance(scenario, state, method, count, stageTarget) is not { } candidate)
                            continue;
                        if (candidate.Preparation.HasValue)
                            Consider(candidate);
                        else if (!onlyBank && candidate.Xp >= goal && unresolved is null)
                            unresolved = candidate;
                    }

                    if (stockScenario is not null && (fixedRecipe is null || onlyBank))
                    {
                        if (beastcrafting && !onlyBank)
                            stockProbesPending.Add((state, method, finish));
                        else
                            ProbeStock(stockScenario, state, method, finish);
                    }
                }
                if (stockScenario is not null)
                    foreach (var (state, method, finish) in stockProbesPending)
                    {
                        if (stockProbes >= LevelProbeLimit)
                            break;
                        ProbeStock(stockScenario, state, method, finish);
                    }

                void ProbeStock(Scenario stock, LevelState state, LevelRecipe method, long finish)
                {
                    if (!Affordable(stock, state, method, 1))
                        return;
                    // Find a whole-action breakpoint supported by the current bank ledger, including craftable inputs.
                    var high = finish - 1;
                    var low = 1L;
                    var affordable = 0L;
                    while (low <= high && probes < LevelProbeLimit && stockProbes < LevelProbeLimit)
                    {
                        token.ThrowIfCancellationRequested();
                        if (beastcrafting && !onlyBank)
                            stockProbes++;
                        else
                            probes++;
                        var count = low + (high - low) / 2;
                        if (Affordable(stock, state, method, count))
                        {
                            affordable = count;
                            low = count + 1;
                        }
                        else
                            high = count - 1;
                    }
                    if (affordable > 0 && Advance(stock, state, method, affordable) is { Preparation: not null } funded)
                        Consider(beastcrafting && !onlyBank ? funded with { BankFunded = true } : funded);
                }
                frontier = (onlyBank
                    ? next.OrderByDescending(state => state.Xp).ThenBy(Elapsed)
                    : next.OrderBy(state => Elapsed(state).TotalSeconds / (state.Xp - current)).ThenByDescending(state => state.Xp))
                    .DistinctBy(state => (state.Xp, new AllocationCheckpointKey(state.Ledger), state.Steps[^1].ActivityId))
                    .Take(LevelBeamWidth).ToArray();

                void Consider(LevelState candidate)
                {
                    if (onlyBank ? best is null || candidate.Xp > best.Xp || candidate.Xp == best.Xp && Elapsed(candidate) < Elapsed(best)
                        : candidate.Xp >= goal && Better(candidate, best))
                        best = candidate;
                    if (candidate.Xp < goal && fixedRecipe is null && (onlyBank || Better(candidate, best)))
                        next.Add(candidate);
                }
            }
            return best;
        }

        LevelState? Advance(Scenario scenario, LevelState state, LevelRecipe method, long count, double? goalXp = null)
        {
            if (count <= 0 || method.Stats.Herblore is not null && !LevelEligible(method, state.Xp, state.Ledger) ||
                Budget(method, count) is not { } budget ||
                AddTime(state.Production, budget.Production) is not { } duration)
                return null;
            var stage = Evaluate(scenario, state, method, count, budget);
            var ledger = stage.Ledger;
            HerbloreConsumablePhase? brewingSupply = null;
            var startXp = state.Xp;
            if (method.TracksPreparationXp && stage.Preparation is not null)
            {
                var goal = goalXp ?? Progression.CarryXp(state.Xp, method.Xp, count, cap);
                startXp = Math.Min(cap, state.Xp + PreparationXp(stage.Costs, scenario.UsesExpectedPreparationXp, ref ledger));
                if (startXp > state.Xp && (method.Stats.Herblore is null || goalXp is not null))
                {
                    // Keep a funded upper bound. A smaller batch must earn its own
                    // preparation XP, using precisely the stock and time it requires.
                    var low = Math.Max(1, Actions(startXp, goal, method.Xp));
                    var belowCount = 0L;
                    var belowXp = state.Xp;
                    for (var probe = 0; probe < PreparationSizingLimit && low < count; probe++)
                    {
                        token.ThrowIfCancellationRequested();
                        var upperXp = startXp + count * method.Xp;
                        var projected = belowCount + (long)Math.Ceiling((count - belowCount) *
                            ((goal - belowXp) / (upperXp - belowXp)));
                        var trial = Math.Clamp(projected, low, count - 1);
                        if (Budget(method, trial) is { } smallerBudget &&
                            Evaluate(scenario, state, method, trial, smallerBudget) is { Preparation: not null } smaller)
                        {
                            var smallerLedger = smaller.Ledger;
                            var smallerXp = Math.Min(cap, state.Xp + PreparationXp(smaller.Costs, scenario.UsesExpectedPreparationXp, ref smallerLedger));
                            var trialXp = Progression.CarryXp(smallerXp, method.Xp, trial, cap);
                            if (trialXp >= goal)
                            {
                                count = trial;
                                stage = smaller;
                                ledger = smallerLedger;
                                startXp = smallerXp;
                                continue;
                            }
                            belowCount = trial;
                            belowXp = trialXp;
                        }
                        low = trial + 1;
                    }
                }
                var produced = scenario.SmithingStage(ledger, method, count);
                if (produced is null || AddTime(state.Production, produced.Value.Duration) is not { } adjusted)
                    return null;
                ledger = produced.Value.Ledger;
                duration = adjusted;
                brewingSupply = produced.Value.BrewingSupply;
            }
            var end = Progression.CarryXp(startXp, method.Xp, count, cap);
            var allCosts = new[] { state.Costs, stage.Costs }.SelectMany(nodes => nodes).ToArray();
            var preparation = AddTime(state.Preparation, stage.Preparation);
            if (method.Stats.Herblore is not null && preparation.HasValue)
                preparation = scenario.LevelHerblorePreparation(allCosts) ?? preparation;
            return new(new(end, ledger),
                [.. state.Steps, new TrainingStep<long>(method.Id, count, state.Xp, end)], allCosts, duration,
                preparation) { Previous = state, StageCosts = [.. state.StageCosts, stage.Costs], Partial = state.Partial || stage.Partial,
                    BrewingSupplies = method.Stats.Herblore is not null ? [.. state.BrewingSupplies, brewingSupply] : [] };
        }

        double PreparationXp(IReadOnlyList<ProductionChainNode> nodes, bool expected, ref Allocations ledger)
        {
            var xp = 0d;
            foreach (var node in nodes)
            {
                if (node.Ingredients is { Count: > 0 } nested)
                    xp += PreparationXp(nested, expected, ref ledger);
                if (node is not { RecipeId: { } id, IsLocked: false, UsesBaseStats: false, UnresolvedQuantity: 0,
                    ShortageQuantity: > 0 and var shortage } || !smithing.TryGetValue(id, out var method) ||
                    method.Stats.Products?.FirstOrDefault(product => product.ItemId == node.Id) is not { Quantity: > 0 } lot)
                    continue;
                var maximumLot = method.Stats.RuneSupply?.BoostedQuantity ?? lot.Quantity;
                var minimumCrafts = Math.Ceiling((double)(shortage / ((decimal)maximumLot * (method.Stats.RawDoubling > 0 ? 2 : 1))));
                var crafts = expected && node.ExpectedCrafts is > 0 and var estimate ? (double)estimate : minimumCrafts;
                xp += crafts * method.OrdinaryXp;
                // Acquisition is priced separately. Discard uncertain remaining potion coverage after
                // a preparation craft that can consume the same equipped supply.
                if (method.Smithing && method.SmithingSupply is { } supply)
                    ledger = ledger with { EquippedSupplies = ledger.EquippedSupplies.SetItem(supply.Id, 0) };
            }
            return xp;
        }
        bool Affordable(Scenario stockScenario, LevelState state, LevelRecipe method, long count)
        {
            token.ThrowIfCancellationRequested();
            if (Budget(method, count) is not { } budget)
                return false;
            // Most probes only ask whether a count fits. Skip building a dependency tree
            // when stock alone answers that question, and resolve craftable shortages normally.
            return stockScenario.DirectLevelAffordability(state.Ledger, budget.Materials) ??
                Evaluate(stockScenario, state, method, count, budget).Preparation.HasValue;
        }

        LevelBudget? Budget(LevelRecipe method, long count)
        {
            var key = (method.Id, count);
            if (!budgets.TryGetValue(key, out var budget))
                budgets[key] = budget = timed.ReadLevelBudget(method, count, risk);
            return budget;
        }

        LevelEvaluation Evaluate(Scenario scenario, LevelState state, LevelRecipe method, long count, LevelBudget budget)
        {
            var xp = method.TracksPreparationXp ? state.Xp : 0;
            if (herblore)
            {
                var index = Array.BinarySearch(herbloreUnlocks, xp);
                if (index < 0)
                    index = ~index - 1;
                xp = index < 0 ? 0 : herbloreUnlocks[index];
            }
            var key = (scenario, new AllocationCheckpointKey(state.Ledger), method.Id, count, xp);
            if (!evaluations.TryGetValue(key, out var result))
                evaluations[key] = result = scenario.LevelAction(state.Ledger, budget, risk,
                    method.TracksPreparationXp ? smithing : null, herblore ? xp : state.Xp);
            return result;
        }
    }

    private static bool HasBudgetGap(ProductionChainNode node) => node.HasConfidenceFallback ||
        node.IsLocked || (node.UnresolvedQuantity != 0 && !node.IsGoldFundingShortage) || node.Ingredients?.Any(HasBudgetGap) == true;

    private static bool LevelEligible(LevelRecipe method, double xp, Allocations ledger) =>
        method.UnlockXp is { } unlock && unlock <= xp && method.ProducedGates.All(gate =>
            (ledger.Produced?.GetValueOrDefault(gate.ItemId) ?? 0) >= gate.Quantity);

    private static TimeSpan Elapsed(LevelState state) => AddTime(state.Production, state.Preparation) ?? TimeSpan.MaxValue;
    private static bool Better(LevelState candidate, LevelState? current) => current is null ||
        !candidate.Partial && current.Partial || candidate.Partial == current.Partial && Elapsed(candidate) < Elapsed(current);

    private static TimeSpan? AddTime(TimeSpan? left, TimeSpan? right) => left is { } a && right is { } b &&
        a.Ticks <= long.MaxValue - b.Ticks ? a + b : null;

    private static long Actions(double xp, double goal, double award) =>
        Progression.ActionsToReach(xp, goal, award, int.MaxValue);

    private sealed partial class Scenario
    {
        public Allocations LevelLedger => _allocations;
        public bool UsesExpectedPreparationXp => !bankedOnly;

        private const int LevelProductionBudgetLimit = 8192;
        private Dictionary<(Recipe Recipe, string Item, decimal Shortage, double Risk), ProductionEstimate?>? _levelProductionBudgets;
        private Queue<(Recipe Recipe, string Item, decimal Shortage, double Risk)>? _levelProductionBudgetOrder;
        private Dictionary<(int Attempts, double Chance, double Confidence), int>? _levelQuantiles;

        public void CacheLevelProductionBudgets(Dictionary<(int Attempts, double Chance, double Confidence), int> quantiles)
        {
            _levelProductionBudgets = new();
            _levelProductionBudgetOrder = new();
            _levelQuantiles = quantiles;
        }

        public LevelBudget? ReadLevelBudget(LevelRecipe method, long count, double risk)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var wrapper = new EffectiveArtisanRecipeSnapshot("", method.Id, false, false, WithoutHerbloreSupply(method.Stats));
            var unit = ProductionTargetUnit.CompletedCrafts;
            // XP credit is per action. Output doubling never changes this burn count.
            var full = SingleRecipeCalculator.Estimate(method.ItemId, count, wrapper, null, false, unit: unit, noPreservation: true);
            if (full.ProductionDuration is not { } duration || full.Materials is not { Count: > 0 } ||
                method.Stats.ItemCosts?.Any(cost => cost.Quantity < 0) != false)
                return null;
            var budget = request.UsesFullInputCosts ? full : ProductionConfidenceBudget.Calculate(method.ItemId, count,
                wrapper.Stats!, full, unit, risk / 2, true, false, method.Id, false, _levelQuantiles) ?? full;
            return new(duration, budget.Materials!);
        }

        public (Allocations Ledger, TimeSpan Duration, HerbloreConsumablePhase? BrewingSupply)? SmithingStage(Allocations start, LevelRecipe method, long count)
        {
            _allocations = start;
            if (count == 0)
                return (_allocations, TimeSpan.Zero, null);
            HerbloreConsumablePhase? brewingSupply = null;
            var duration = SingleRecipeCalculator.Duration(method.Stats, method.Id, count, false, []);
            if (method.Stats.Herblore is { } brewing)
                duration = SingleRecipeCalculator.ReadBrewingEstimate(brewing, method.Id, count, []) is { } batches
                    ? SingleRecipeCalculator.BrewingDuration(brewing, method.Id, batches, []) : null;
            if (method.Stats.HerbloreSupply is { } potion)
            {
                var phase = HerblorePhase(method.Stats, count, 0, fixedCount: true);
                duration = phase.Duration;
                brewingSupply = phase.Phase;
                SpendHerbloreSupply(potion, phase.Phase.EstimatedChargesUsed);
            }
            if (method.SmithingSupply is { } supply && method.Stats.RawInterval is > 0 and var interval &&
                method.Stats.Steps is > 0 and var steps && method.Stats.RawStepSkipping is >= 0 and <= 1 and var skip)
            {
                var quantity = start.EquippedSupplies.GetValueOrDefault(supply.Id, supply.Quantity);
                var forecast = ForecastSmithingSteps(steps, skip, Math.Max(0, skip - supply.SkipBonus),
                    count, quantity, supply.Preservation);
                duration = SmithingDuration(interval, forecast.Ticks);
                _allocations = _allocations with
                {
                    EquippedSupplies = start.EquippedSupplies.SetItem(supply.Id, quantity - forecast.DosesUsed)
                };
            }
            if (!method.Sacrificed)
                foreach (var product in WithoutHerbloreSupply(method.Stats).Products ?? [])
                    if (product.RawChance == 1 && product.Quantity > 0)
                    {
                        CreditSurplus(new Material(ProductionMaterialKind.Item, product.ItemId),
                            (decimal)product.Quantity * count, ResourceCredit.DeterministicBatch, []);
                        if (method.Stats.Herblore is not null)
                            RecordProduced(product.ItemId, (decimal)product.Quantity * count);
                    }
            if (method.Stats.RuneSupply is { } rune)
                ReserveRuneSupply(rune, count);
            return duration is { } time ? (_allocations, time, brewingSupply) : null;
        }
        public bool? DirectLevelAffordability(Allocations start, IReadOnlyList<ProductionMaterialEstimate> materials)
        {
            _allocations = start;
            var needsCrafting = false;
            foreach (var cost in materials)
            {
                var stock = GetStock(new(cost.Kind, cost.Id));
                if (cost.RequiredQuantity is not { } required)
                    return false;
                if (required - stock.Surplus <= stock.Inventory.GetValueOrDefault())
                    continue;
                if (!stock.Inventory.HasValue || cost.Kind != ProductionMaterialKind.Item || catalog.Candidates(cost.Id, null) is not { Count: > 0 })
                    return false;
                needsCrafting = true;
            }
            return needsCrafting ? null : true;
        }

        private IReadOnlyDictionary<string, LevelRecipe>? _smithingPreparation;
        private double _smithingPreparationXp;
        private Dictionary<(Material Material, decimal? Quantity, double Risk, double Unlock, AllocationCheckpointKey Opening),
            (Resolution Result, Allocations After)>? _herbloreDependencies;

        public LevelEvaluation LevelAction(Allocations start, LevelBudget budget, double risk,
            IReadOnlyDictionary<string, LevelRecipe>? smithingPreparation = null, double xp = 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _allocations = start;
            _smithingPreparation = smithingPreparation;
            _smithingPreparationXp = xp;
            var materials = budget.Materials;
            var herblore = request.Target.SourceSkillId == "MelvorBase:Herblore";
            var chance = risk / (2 * materials.Count);
            var costs = materials.Select(cost => ReadCost(cost, chance)).ToArray();
            var nodes = costs.Select(cost => cost.Node).ToArray();
            var complete = costs.All(cost => cost.IsResolved) && (!bankedOnly || !nodes.Any(HasBudgetGap)) &&
                (!herblore || !nodes.Any(HasFundingGap));
            var preparation = complete ? SumDurations(nodes.Select(node => node.TotalDuration), request.Target.ItemId, []) : null;
            if (herblore && (complete || !BankOnly))
                preparation = LevelHerblorePreparation(nodes);
            return new(_allocations, nodes, preparation, herblore && !complete);

            Resolution ReadCost(ProductionMaterialEstimate cost, double confidence)
            {
                var material = new Material(cost.Kind, cost.Id);
                if (!herblore)
                    return Resolve(material, cost.RequiredQuantity, confidenceRisk: confidence);
                var key = (material, cost.RequiredQuantity, confidence, xp, new AllocationCheckpointKey(_allocations));
                var cache = _herbloreDependencies ??= new();
                if (cache.TryGetValue(key, out var hit))
                {
                    _allocations = hit.After;
                    return hit.Result;
                }
                var resolved = Resolve(material, cost.RequiredQuantity, confidenceRisk: confidence);
                if (cache.Count < 2048)
                    cache.Add(key, (resolved, _allocations));
                return resolved;
            }
        }

        public TimeSpan? LevelHerblorePreparation(IReadOnlyList<ProductionChainNode> costs)
        {
            var work = new FarmingHerbSchedule.Work(TimeSpan.Zero, false, costs.Select(WorkFor).Distinct().ToArray());
            return FarmingHerbSchedule.Finish(work, cancellationToken);
        }
        private Recipe WithSmithingPreparationProfile(Recipe recipe)
        {
            if (_smithingPreparation is null || recipe.Definition is not { SkillId: "MelvorBase:Smithing" or "MelvorBase:Crafting" or "MelvorBase:Fletching" or "MelvorBase:Runecrafting" or "MelvorBase:Beastcrafting" or "MelvorBase:Herblore" } definition ||
                !_smithingPreparation.TryGetValue(recipe.Id, out var method) || recipe.Wrapper is not { Stats: { } stats } wrapper)
                return recipe;
            if (method.Smithing && method.SmithingSupply is { } supply)
                wrapper = wrapper with { Stats = WithoutSmithingSupply(stats, supply) };
            if (recipe.IsLocked && LevelEligible(method, _smithingPreparationXp, _allocations))
                definition = definition with { Requirements = null, DisplayRequirements = null };
            return recipe with { Definition = definition, Wrapper = wrapper };
        }

        private void RecordProduced(string item, decimal quantity)
        {
            var produced = _allocations.Produced ?? System.Collections.Immutable.ImmutableDictionary<string, decimal>.Empty;
            _allocations = _allocations with { Produced = produced.SetItem(item, produced.GetValueOrDefault(item) + quantity) };
        }
    }
}
