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
        EffectiveArtisanRecipeStats Stats, IReadOnlyList<RecipeRequirement> Prerequisites);
    public sealed record LevelStep(string RecipeId, long Actions)
    {
        public double StartXp { get; init; }
        public double EndXp { get; init; }
    }
    public sealed record LevelForecast(IReadOnlyList<LevelStep> Steps, ProductionChainNode Plan,
        double? BankedXp, IReadOnlyList<LevelStep> BankedSteps);

    private const int LevelStageLimit = 14;
    private const int LevelBeamWidth = 4;
    private const int LevelProbeLimit = 1_200;
    private sealed record LevelState(double Xp, Allocations Ledger, LevelStep[] Steps, ProductionChainNode[] Costs,
        TimeSpan Production, TimeSpan? Preparation);
    private sealed record LevelBudget(TimeSpan Production, IReadOnlyList<ProductionMaterialEstimate> Materials);
    private sealed record LevelEvaluation(Allocations Ledger, ProductionChainNode[] Costs, TimeSpan? Preparation);

    // Different action orders can produce independent immutable maps with identical balances.
    private readonly struct LevelLedgerKey(Allocations ledger) : IEquatable<LevelLedgerKey>
    {
        private Allocations Ledger { get; } = ledger;
        public bool Equals(LevelLedgerKey other) =>
            Same(Ledger.Stock, other.Ledger.Stock) && Same(Ledger.Purchases, other.Ledger.Purchases) &&
            Same(Ledger.Overgrowth, other.Ledger.Overgrowth) && Same(Ledger.EquippedSupplies, other.Ledger.EquippedSupplies);
        public override bool Equals(object? obj) => obj is LevelLedgerKey other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(Hash(Ledger.Stock), Hash(Ledger.Purchases),
            Hash(Ledger.Overgrowth), Hash(Ledger.EquippedSupplies));

        private static bool Same<TKey, TValue>(IReadOnlyDictionary<TKey, TValue> left, IReadOnlyDictionary<TKey, TValue> right)
            where TKey : notnull => ReferenceEquals(left, right) || left.Count == right.Count && left.All(entry =>
                right.TryGetValue(entry.Key, out var value) && EqualityComparer<TValue>.Default.Equals(entry.Value, value));

        private static int Hash<TKey, TValue>(IReadOnlyDictionary<TKey, TValue> map) where TKey : notnull
        {
            var hash = 0;
            foreach (var entry in map)
                hash ^= HashCode.Combine(entry.Key, entry.Value);
            return hash;
        }
    }

    public static LevelForecast? ForecastLevel(ProductionPlanRequest request, IReadOnlyList<LevelRecipe> recipes,
        double current, double target, double cap, string? fixedRecipe = null, CancellationToken token = default,
        bool useBankedMaterials = true)
    {
        token.ThrowIfCancellationRequested();
        if (!double.IsFinite(current) || !double.IsFinite(target) || !double.IsFinite(cap) || current < 0 || target <= current || cap < target)
            return null;
        var methods = recipes.Where(method => method.Xp is > 0 and < double.PositiveInfinity &&
            (fixedRecipe is null || method.Id == fixedRecipe)).ToArray();
        if (methods.Length == 0)
            return null;

        var catalog = BuildCatalog(request);
        var timed = new Scenario(request, catalog, false, cancellationToken: token, excludeBankedItems: !useBankedMaterials);
        var bank = useBankedMaterials ? new Scenario(request, catalog, false, cancellationToken: token, bankedOnly: true) : null;
        var quantiles = new Dictionary<(int Attempts, double Chance, double Confidence), int>();
        timed.CacheLevelProductionBudgets(quantiles);
        bank?.CacheLevelProductionBudgets(quantiles);
        var start = new LevelState(current, timed.LevelLedger, [], [], TimeSpan.Zero, TimeSpan.Zero);
        var risk = (request.Model == CalculationModel.Expected ? .05 : .01) / LevelStageLimit;
        var unlocks = methods.Select(method => method.UnlockXp).OfType<double>().Where(xp => xp > current).Distinct().Order().ToArray();
        var budgets = new Dictionary<(string Recipe, long Count), LevelBudget?>();
        var evaluations = new Dictionary<(Scenario Scenario, LevelLedgerKey Ledger, string Recipe, long Count), LevelEvaluation>();
        var banked = bank is null ? null : Search(bank, cap, true, out _);
        var result = Search(timed, target, false, out var fallback) ?? fallback;
        if (result is null && fixedRecipe is not null)
            result = Advance(timed, start, methods[0], Actions(current, target, methods[0].Xp));
        var first = methods.FirstOrDefault(method => method.Id == result?.Steps.FirstOrDefault()?.RecipeId) ?? methods[0];
        var costs = result?.Costs ?? [];
        var production = result?.Production;
        var preparation = result?.Preparation;
        var locked = first.UnlockXp is null || first.UnlockXp > current;
        var plan = new ProductionChainNode(ProductionMaterialKind.Item, first.ItemId, null, null, 0, null,
            null, first.Id, result?.Steps.Sum(step => step.Actions), [], production, preparation, AddTime(preparation, production), costs, [])
        {
            IsLocked = locked,
            Prerequisites = locked ? first.Prerequisites : [],
            HasConfidenceFallback = costs.Any(HasBudgetGap)
        };
        return new(result?.Steps ?? [], plan, banked?.Xp, banked?.Steps ?? []);

        LevelState? Search(Scenario scenario, double goal, bool onlyBank, out LevelState? unresolved)
        {
            LevelState? best = onlyBank ? start : null;
            unresolved = null;
            LevelState[] frontier = [start];
            var probes = 0;
            for (var stage = 0; stage < LevelStageLimit && frontier.Length > 0 && probes < LevelProbeLimit; stage++)
            {
                var next = new List<LevelState>();
                foreach (var state in frontier)
                foreach (var method in methods)
                {
                    token.ThrowIfCancellationRequested();
                    if (method.UnlockXp is not { } unlock || unlock > state.Xp || state.Steps.LastOrDefault()?.RecipeId == method.Id ||
                        probes >= LevelProbeLimit)
                        continue;
                    var finish = Actions(state.Xp, goal, method.Xp);
                    var nextUnlock = unlocks.FirstOrDefault(xp => xp > state.Xp && xp < goal);
                    var threshold = nextUnlock == 0 ? 0 : Actions(state.Xp, nextUnlock, method.Xp);
                    foreach (var count in new[] { finish, threshold }.Where(count => count > 0).Distinct())
                    {
                        probes++;
                        // Further preparation can only add time. Preserve equal-time route order.
                        if (best is not null && (!onlyBank || best.Xp >= goal) &&
                            Budget(method, count) is { } candidateBudget &&
                            AddTime(Elapsed(state), candidateBudget.Production) >= Elapsed(best))
                            continue;
                        if (Advance(scenario, state, method, count) is not { } candidate)
                            continue;
                        if (candidate.Preparation.HasValue)
                            Consider(candidate);
                        else if (!onlyBank && candidate.Xp >= goal && unresolved is null)
                            unresolved = candidate;
                    }

                    if (bank is null || fixedRecipe is not null && !onlyBank ||
                        !Affordable(state, method, 1))
                        continue;
                    // Find a whole-action breakpoint supported by the current bank ledger, including craftable inputs.
                    var high = finish - 1;
                    var low = 1L;
                    var affordable = 0L;
                    while (low <= high && probes < LevelProbeLimit)
                    {
                        token.ThrowIfCancellationRequested();
                        probes++;
                        var count = low + (high - low) / 2;
                        if (Affordable(state, method, count))
                        {
                            affordable = count;
                            low = count + 1;
                        }
                        else
                            high = count - 1;
                    }
                    if (affordable > 0 && Advance(bank, state, method, affordable) is { Preparation: not null } funded)
                        Consider(funded);
                }
                frontier = (onlyBank
                    ? next.OrderByDescending(state => state.Xp).ThenBy(Elapsed)
                    : next.OrderBy(state => Elapsed(state).TotalSeconds / (state.Xp - current)).ThenByDescending(state => state.Xp))
                    .DistinctBy(state => (state.Xp, new LevelLedgerKey(state.Ledger), state.Steps[^1].RecipeId))
                    .Take(LevelBeamWidth).ToArray();

                void Consider(LevelState candidate)
                {
                    if (onlyBank ? best is null || candidate.Xp > best.Xp || candidate.Xp == best.Xp && Elapsed(candidate) < Elapsed(best)
                        : candidate.Xp >= goal && (best is null || Elapsed(candidate) < Elapsed(best)))
                        best = candidate;
                    if (candidate.Xp < goal && fixedRecipe is null && (onlyBank || best is null || Elapsed(candidate) < Elapsed(best)))
                        next.Add(candidate);
                }
            }
            return best;
        }

        LevelState? Advance(Scenario scenario, LevelState state, LevelRecipe method, long count)
        {
            if (count <= 0 || Budget(method, count) is not { } budget ||
                AddTime(state.Production, budget.Production) is not { } duration)
                return null;
            var stage = Evaluate(scenario, state, method, count, budget);
            var end = Math.Min(cap, state.Xp + count * method.Xp);
            return new(end, stage.Ledger,
                [.. state.Steps, new LevelStep(method.Id, count) { StartXp = state.Xp, EndXp = end }], [.. state.Costs, .. stage.Costs], duration,
                AddTime(state.Preparation, stage.Preparation));
        }

        bool Affordable(LevelState state, LevelRecipe method, long count)
        {
            token.ThrowIfCancellationRequested();
            if (bank is null || Budget(method, count) is not { } budget)
                return false;
            // Most probes only ask whether a count fits. Skip building a dependency tree
            // when stock alone answers that question, and resolve craftable shortages normally.
            return bank.DirectLevelAffordability(state.Ledger, budget.Materials) ??
                Evaluate(bank, state, method, count, budget).Preparation.HasValue;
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
            var key = (scenario, new LevelLedgerKey(state.Ledger), method.Id, count);
            if (!evaluations.TryGetValue(key, out var result))
                evaluations[key] = result = scenario.LevelAction(state.Ledger, budget, risk);
            return result;
        }
    }

    private static bool HasBudgetGap(ProductionChainNode node) => node.HasConfidenceFallback ||
        node.IsLocked || node.UnresolvedQuantity != 0 || node.Ingredients?.Any(HasBudgetGap) == true;

    private static TimeSpan Elapsed(LevelState state) => AddTime(state.Production, state.Preparation) ?? TimeSpan.MaxValue;

    private static TimeSpan? AddTime(TimeSpan? left, TimeSpan? right) => left is { } a && right is { } b &&
        a.Ticks <= long.MaxValue - b.Ticks ? a + b : null;

    private static long Actions(double xp, double goal, double award)
    {
        var required = Math.Ceiling((goal - xp) / award);
        if (!(required > 0 && required < int.MaxValue))
            return 0;
        var count = (long)required;
        return xp + count * award < goal ? count + 1 : count;
    }

    private sealed partial class Scenario
    {
        public Allocations LevelLedger => _allocations;

        private Dictionary<(Recipe Recipe, string Item, decimal Shortage, double Risk), ProductionEstimate?>? _levelProductionBudgets;
        private Dictionary<(int Attempts, double Chance, double Confidence), int>? _levelQuantiles;

        public void CacheLevelProductionBudgets(Dictionary<(int Attempts, double Chance, double Confidence), int> quantiles)
        {
            _levelProductionBudgets = new();
            _levelQuantiles = quantiles;
        }

        public LevelBudget? ReadLevelBudget(LevelRecipe method, long count, double risk)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var wrapper = new EffectiveArtisanRecipeSnapshot("", method.Id, false, false, method.Stats);
            var unit = ProductionTargetUnit.CompletedCrafts;
            // XP credit is per action. Output doubling never changes this burn count.
            var full = SingleRecipeCalculator.Estimate(method.ItemId, count, wrapper, null, false, unit: unit, noPreservation: true);
            if (full.ProductionDuration is not { } duration || full.Materials is not { Count: > 0 } ||
                method.Stats.ItemCosts?.Any(cost => cost.Quantity < 0) != false)
                return null;
            var budget = request.UsesFullInputCosts ? full : ProductionConfidenceBudget.Calculate(method.ItemId, count,
                method.Stats, full, unit, risk / 2, true, false, method.Id, false, _levelQuantiles) ?? full;
            return new(duration, budget.Materials!);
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

        public LevelEvaluation LevelAction(Allocations start, LevelBudget budget, double risk)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _allocations = start;
            var materials = budget.Materials;
            var costs = materials.Select(cost => Resolve(new Material(cost.Kind, cost.Id), cost.RequiredQuantity,
                confidenceRisk: risk / (2 * materials.Count))).ToArray();
            var nodes = costs.Select(cost => cost.Node).ToArray();
            var complete = costs.All(cost => cost.IsResolved) && (!bankedOnly || !nodes.Any(HasBudgetGap));
            var preparation = complete ? SumDurations(nodes.Select(node => node.TotalDuration), request.Target.ItemId, []) : null;
            return new(_allocations, nodes, preparation);
        }
    }
}
