// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;

namespace MasterPlanner.Core;

public static partial class ProductionChainCalculator
{
    public const string CookingMitts = "MelvorBase:RabbitOvenMitts";
    public const string CookingPotion = "MelvorBase:CookingPotionP1A";

    public static IReadOnlyList<string> CookingPotionIds { get; } = Array.AsReadOnly(new[]
    {
        CookingPotion, "MelvorBase:CookingPotionP2A", "MelvorBase:CookingPotionP2B",
        "MelvorBase:SuperCookingPotionP1A", "MelvorBase:SuperCookingPotionP2A", "MelvorBase:SuperCookingPotionP2B"
    });

    public static bool IsCookingPotion(string id) => CookingPotionIds.Contains(id, StringComparer.Ordinal);

    internal static T CompareOptional<T>(T incumbent, IEnumerable<Func<T, T?>> candidates, Func<T, TimeSpan> elapsed)
        where T : class
    {
        try
        {
            foreach (var evaluate in candidates)
                if (evaluate(incumbent) is { } result && elapsed(result) < elapsed(incumbent))
                    incumbent = result;
        }
        catch (OptionalSearchLimit.Exhausted) { }
        return incumbent;
    }

    internal static IEnumerable<CookingSupply[]> CookingCoverage(IEnumerable<CookingSupply> available,
        ProductionInventory inventory, double attempts, Func<CookingSupply, int, int>? bankProduction = null,
        Func<CookingSupply[]?>? bestOwned = null, Func<CookingSupply[], double>? attemptsWith = null)
    {
        if (attempts is not (> 0 and < int.MaxValue))
            yield break;
        var supplies = available.GroupBy(supply => supply.Id, StringComparer.Ordinal)
            .Select(group => group.MaxBy(supply => supply.Proficiency)!).ToArray();
        var seen = new HashSet<(string First, int FirstCount, string? Second, int SecondCount)>();
        var quantities = supplies.ToDictionary(supply => supply.Id, supply => new List<int> { Owned(supply) });
        var fundedQuantities = new Dictionary<(string Id, int Limit), int>();
        var ownedSetups = Candidates().OrderByDescending(Promise).ToArray();
        CookingSupply[]? extended = null;
        foreach (var setup in ownedSetups.Where(setup => setup.Length == 2))
        {
            if (New(setup))
                yield return setup;
            if (bestOwned?.Invoke() is { Length: 2 } preferred && !ReferenceEquals(extended, preferred))
            {
                extended = preferred;
                foreach (var extension in Extensions(preferred))
                    yield return extension;
            }
        }

        // Standalone setups still compete, after promising owned combinations have
        // had a chance to extend their coverage within the same work allowance.
        foreach (var setup in ownedSetups.Where(setup => setup.Length == 1))
            if (New(setup))
                yield return setup;
        if (bestOwned?.Invoke() is { Length: > 0 } lastOwned && !ReferenceEquals(extended, lastOwned))
            foreach (var extension in Extensions(lastOwned))
                yield return extension;

        IEnumerable<CookingSupply[]> Extensions(CookingSupply[] preferred)
        {
            if (attemptsWith is null)
                yield break;
            for (var i = 0; i < preferred.Length; i++)
            {
                var supply = preferred[i];
                var held = preferred.Where(item => item.Id != supply.Id).ToArray();
                var owned = Owned(supply);
                var full = Full(supply, attemptsWith(held));
                if (full <= owned)
                    continue;
                var extension = preferred.ToArray();
                extension[i] = supply with { Equipped = full };
                if (New(extension))
                    yield return extension;
                var funded = Funded(supply, full - owned);
                if (funded > 0 && funded < full - owned)
                {
                    var partial = preferred.ToArray();
                    partial[i] = supply with { Equipped = owned + funded };
                    if (New(partial))
                        yield return partial;
                }
            }
        }

        foreach (var supply in supplies.OrderByDescending(supply => Promise([supply with { Equipped = Full(supply, attempts) }])))
        {
            var owned = Owned(supply);
            var full = Full(supply, attempts);
            if (full <= owned)
                continue;
            var funded = Funded(supply, full - owned);
            var options = quantities[supply.Id];
            options.AddRange([owned + funded, Math.Max(owned, (int)Math.Ceiling(full / 4d)), full]);
            foreach (var setup in Candidates().Where(setup => setup.Any(item => item.Id == supply.Id))
                .OrderBy(setup => setup.Sum(item => Math.Max(0d, item.Equipped - (double)Owned(item))))
                .ThenByDescending(Promise))
                if (New(setup))
                    yield return setup;
        }

        IEnumerable<CookingSupply[]> Candidates()
        {
            for (var i = 0; i < supplies.Length; i++)
            {
                var first = supplies[i];
                foreach (var count in quantities[first.Id].Where(count => count > 0).Distinct())
                {
                    var selected = first with { Equipped = count };
                    yield return [selected];
                    foreach (var second in supplies.Skip(i + 1))
                    {
                        if (IsCookingPotion(first.Id) && IsCookingPotion(second.Id))
                            continue;
                        foreach (var other in quantities[second.Id].Where(count => count > 0).Distinct())
                            yield return [selected, second with { Equipped = other }];
                    }
                }
            }
        }

        bool New(CookingSupply[] setup) => seen.Add((setup[0].Id, setup[0].Equipped,
            setup.Length == 2 ? setup[1].Id : null, setup.Length == 2 ? setup[1].Equipped : 0));
        int Owned(CookingSupply supply) => (int)Math.Clamp(
            supply.Equipped + inventory.GetItemQuantity(supply.Id).GetValueOrDefault(), 0, int.MaxValue);
        int Full(CookingSupply supply, double horizon) => Math.Max(Owned(supply),
            (int)Math.Clamp(Math.Ceiling(horizon * (1 - supply.Preservation)), 1, int.MaxValue));
        int Funded(CookingSupply supply, int limit)
        {
            var key = (supply.Id, limit);
            if (!fundedQuantities.TryGetValue(key, out var funded))
                fundedQuantities[key] = funded = bankProduction?.Invoke(supply, limit) ?? 0;
            return funded;
        }
        double Promise(CookingSupply[] setup) => attemptsWith is not null ? -attemptsWith(setup) : setup.Sum(supply =>
            supply.Proficiency * Math.Min(attempts, supply.Preservation == 1 ?
                attempts : supply.Equipped / (1 - supply.Preservation)));
    }


    private static ProductionChainNode OptimizeCookingProduction(ProductionPlanRequest request, ProductionTarget target,
        ProductionChainNode incumbent, Lazy<HuntingProgressionForecaster.Scratch> huntingScratch,
        System.Threading.CancellationToken token = default, OptionalSearchLimit? work = null)
    {
        if (target.SourceRecipeId is null || target.Unit is not (ProductionTargetUnit.Items or ProductionTargetUnit.SingleProductItems) ||
            incumbent.IsLocked || incumbent.UsesBaseStats ||
            request.Recipes?.FirstOrDefault(row => row.RecipeId == target.SourceRecipeId)?.Stats?.Cooking?.Optimization
                is not { Options.Count: > 0 } profile)
            return incumbent;
        var ordinaryRecipes = request.Recipes.Select(OrdinaryBudget).ToArray();
        var ordinary = new ProductionPlanRequest(target, request.Inventory, ordinaryRecipes,
            request.RecipeDefinitions, request.GatheringSources?.SelectMany(group => group),
            request.PassiveSources, request.ShopPurchases.SelectMany(group => group).Distinct(), request.UpgradeRoutes,
            request.AccessibleUntimedSources)
        {
            Model = request.Model, NoPreservation = request.NoPreservation,
            FarmingHerbs = request.FarmingHerbs, FishingUnlockTraining = request.FishingUnlockTraining
        };
        work ??= OptionalSearchLimit.Adaptive(token);
        var scenario = new Scenario(ordinary, GetCatalog(ordinary), false, token, huntingScratch: huntingScratch);
        var quantiles = new Dictionary<(int Attempts, double Chance, double Confidence), int>();
        scenario.CacheLevelProductionBudgets(quantiles);
        var risk = request.Model == CalculationModel.Expected ? .05 : .01;
        var material = new Material(ProductionMaterialKind.Item, target.ItemId);
        var success = CookingSuccess(profile.OrdinaryProficiency, profile.Difficulty);
        if (success is not (> 0 and < 1))
            return incumbent;
        var equipped = profile.Options.Where(supply => supply.Equipped > 0).ToArray();
        var existing = incumbent;
        CookingSupply[]? bestOwned = null;
        var normalized = new HashSet<(CookingSupply First, CookingSupply? Second)>();
        try
        {
            // Incumbent construction is mandatory. Only optional probes share the work allowance.
            var baseline = ordinaryRecipes.SequenceEqual(request.Recipes)
                ? incumbent
                : scenario.CookingTarget(material, target.Quantity, Allocations.Empty, risk);
            if (baseline.ExpectedCrafts is not > 0 || baseline.ProductionDuration is null)
                return existing;
            if (equipped.Length > 0)
            {
                var coverage = RequiredCoverage(equipped, risk, (double)baseline.ExpectedCrafts.Value);
                var assisted = scenario.CookingTarget(material, target.Quantity, Allocations.Empty, risk, coverage);
                existing = ApplyTiming(assisted, coverage, [], TimeSpan.Zero) ?? baseline;
                if (!ReferenceEquals(existing, baseline))
                {
                    bestOwned = coverage;
                    normalized.Add((coverage[0], coverage.Length == 2 ? coverage[1] : null));
                }
            }
            work.Resume();
            scenario.OptionalCookingWork = work;
            if (equipped.Length > 0 && EquivalentObligations(existing, baseline) && KnownTime(baseline) < KnownTime(existing))
            {
                existing = baseline;
                bestOwned = null;
            }
            if (work.IsExhausted)
                return existing;
            return CompareOptional(existing, CookingCoverage(profile.Options, request.Inventory, (double)baseline.ExpectedCrafts.Value,
                (supply, limit) => scenario.CookingBankProduction(supply.Id, limit, risk / 4, [target.ItemId]),
                () => bestOwned,
                held => CookingAttempts((double)baseline.ExpectedCrafts.Value * success,
                    profile.OrdinaryProficiency, profile.Difficulty, held))
                .Select<CookingSupply[], Func<ProductionChainNode, ProductionChainNode?>>(setup => best =>
                {
                    token.ThrowIfCancellationRequested();
                    work.Candidates++;
                    // Cooking alone is a lower bound because preparation costs can decrease.
                    if (ApplyTiming(baseline, setup, [], TimeSpan.Zero)?.ProductionDuration is not { } optimistic ||
                        optimistic >= KnownTime(best))
                        return null;
                    var needsProcurement = setup.Any(supply => supply.Equipped >
                        (equipped.FirstOrDefault(opening => opening.Id == supply.Id)?.Equipped ?? 0) +
                        request.Inventory.GetItemQuantity(supply.Id).GetValueOrDefault());
                    setup = RequiredCoverage(setup, needsProcurement ? risk / 2 : risk, (double)baseline.ExpectedCrafts.Value);
                    if (!normalized.Add((setup[0], setup.Length == 2 ? setup[1] : null)))
                        return null;
                    if (!scenario.CanProcureCooking(setup, equipped, out needsProcurement) ||
                        !work.TryBeginCandidate(needsProcurement,
                        (KnownTime(best) - optimistic).TotalMilliseconds / Math.Max(1, KnownTime(best).TotalMilliseconds)))
                        return null;
                    var funded = scenario.CookingProcurement(Allocations.Empty, setup, equipped, risk / 2, [target.ItemId]);
                    if (funded.Preparation is not { } preparation)
                    {
                        work.EndCandidate(false, false);
                        return null;
                    }
                    var trainingRisk = funded.Costs.Any(cost => cost.ShortageQuantity > 0) ? risk / 2 : risk;
                    var result = scenario.CookingTarget(material, target.Quantity, funded.Ledger, trainingRisk, setup);
                    var comparable = !result.HasProductionConfidenceFallback && EquivalentObligations(best, result);
                    var candidate = comparable ? ApplyTiming(result, setup, funded.Costs, preparation) : null;
                    var improved = candidate is not null && KnownTime(candidate) < KnownTime(best);
                    work.EndCandidate(candidate is not null, improved);
                    if (improved && trainingRisk == risk)
                        bestOwned = setup;
                    return candidate;
                }), KnownTime);
        }
        catch (OptionalSearchLimit.Exhausted) { return existing; }
        finally { work.Pause(); ReportCookingWork(request, work); }

        CookingSupply[] RequiredCoverage(CookingSupply[] setup, double candidateRisk, double ordinaryAttempts)
        {
            var mean = CookingAttempts(ordinaryAttempts * success, profile.OrdinaryProficiency, profile.Difficulty, setup);
            if (request.Model is null || setup.All(supply => supply.Equipped <= mean))
                return setup;
            var recipe = ordinaryRecipes.First(row => row.RecipeId == target.SourceRecipeId);
            if (request.ExcludesDoubling)
                recipe = recipe with { Stats = recipe.Stats! with { RawDoubling = 0 } };
            var estimate = SingleRecipeCalculator.Estimate(target.ItemId, target.Quantity, recipe, null, false,
                unit: target.Unit, noPreservation: request.UsesFullInputCosts);
            var budget = ProductionConfidenceBudget.Calculate(target.ItemId, target.Quantity, recipe.Stats!, estimate,
                target.Unit, candidateRisk / 2, true, false, recipe.RecipeId, request.UsesFullInputCosts, quantiles, token, setup, scenario.OptionalCookingWork);
            if (budget?.ConfidenceAttempts is not (> 0 and var attempts))
                return setup;
            return setup.Select(supply => supply with { Equipped = Math.Min(supply.Equipped, attempts) }).ToArray();
        }

        static TimeSpan KnownTime(ProductionChainNode node) =>
            TimeSpan.FromTicks((long)Math.Clamp(KnownPreparationTicks(node), 0, long.MaxValue));

        static bool EquivalentObligations(ProductionChainNode incumbent, ProductionChainNode candidate)
        {
            var before = Obligations(incumbent);
            var after = Obligations(candidate);
            // Compare known durations only with the same exclusions and no increase in any unpaid quantity.
            return before.Count == after.Count && after.All(entry =>
                before.TryGetValue(entry.Key, out var quantity) && entry.Value.HasValue &&
                    quantity.HasValue && entry.Value <= quantity);

            static Dictionary<(ProductionMaterialKind Kind, string Id, string? Source, bool Funding, bool Locked), decimal?> Obligations(
                ProductionChainNode root)
            {
                var result = new Dictionary<(ProductionMaterialKind, string, string?, bool, bool), decimal?>();
                Visit(root);
                return result;

                bool Visit(ProductionChainNode node)
                {
                    var childExcluded = false;
                    foreach (var child in node.Ingredients ?? [])
                        childExcluded |= Visit(child);
                    var source = node.UntimedAcquisitionSource ?? node.UnlockTimingExclusion ?? node.PassiveAcquisitionSource;
                    var own = node.IsGoldFundingShortage || node.IsLocked || source is not null ||
                        node.UnresolvedQuantity > 0 || (!childExcluded && node.TotalDuration is null && !node.ManualCookingSupply);
                    if (own)
                    {
                        var key = (node.Kind, node.Id, source ?? node.RecipeId ?? node.Gathering?.ActivityId,
                            node.IsGoldFundingShortage, node.IsLocked);
                        var quantity = node.ShortageQuantity ?? node.RequiredQuantity;
                        result[key] = result.TryGetValue(key, out var previous) ? previous + quantity : quantity;
                    }
                    return own || childExcluded;
                }
            }
        }

        EffectiveArtisanRecipeSnapshot OrdinaryBudget(EffectiveArtisanRecipeSnapshot row)
        {
            if (row.Stats?.Cooking is not { Optimization: { } setup } outcome)
                return row;
            var ordinaryChance = CookingSuccess(setup.OrdinaryProficiency, setup.Difficulty);
            if (outcome.RawSuccessChance == ordinaryChance)
                return row;
            return row with { Stats = row.Stats with
            {
                Cooking = outcome with { RawSuccessChance = ordinaryChance }
            } };
        }

        ProductionChainNode? ApplyTiming(ProductionChainNode floor, CookingSupply[] setup, ProductionChainNode[] costs,
            TimeSpan procurement)
        {
            if (floor is not { ExpectedCrafts: > 0 and var attempts, ProductionDuration: { } production,
                PreparationDuration: var preparation })
                return null;
            var adjusted = CookingAttempts((double)attempts * success, profile.OrdinaryProficiency, profile.Difficulty, setup);
            var duration = production.TotalMilliseconds * adjusted / (double)attempts;
            if (!(duration >= 0 && duration < TimeSpan.MaxValue.TotalMilliseconds))
                return null;
            var prep = AddTime(preparation, procurement);
            var cooking = TimeSpan.FromMilliseconds(duration);
            return floor with { ProductionDuration = cooking, PreparationDuration = prep,
                ScheduledPreparation = floor.ScheduledPreparation is { } scheduled ? AddTime(scheduled, procurement) : null,
                TotalDuration = floor.TotalDuration.HasValue ? AddTime(prep, cooking) : null,
                CraftsRequired = (long)Math.Ceiling(adjusted),
                ExpectedCrafts = (decimal)adjusted,
                Ingredients = [.. CookingSupplyRows(setup, equipped, costs, request.Inventory), .. floor.Ingredients ?? []] };
        }
    }

    private static void ReportCookingWork(ProductionPlanRequest request, OptionalSearchLimit work)
    {
        request.CookingOptimizationMeasured?.Invoke(work.Candidates, work.ResolverCalls, work.CacheHits);
        if (work.Units > 0 || work.HasLevelComparisons)
            ObserveCookingBudget(work.Measurement());
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static void ObserveCookingBudget(OptionalWorkMeasurement measurement) { }

    private static IEnumerable<ProductionChainNode> CookingSupplyRows(IReadOnlyList<CookingSupply> setup,
        IReadOnlyList<CookingSupply> equipped, IReadOnlyList<ProductionChainNode> costs, ProductionInventory inventory)
    {
        foreach (var supply in setup)
        {
            var opening = Math.Min(supply.Equipped, equipped.FirstOrDefault(item => item.Id == supply.Id)?.Equipped ?? 0);
            var cost = costs.FirstOrDefault(node => node.Id == supply.Id);
            if (cost is not null)
                yield return cost with { CookingEquipped = opening, RequiredQuantity = supply.Equipped,
                    AvailableStock = cost.AvailableStock + opening };
            else if (opening > 0)
                yield return new(ProductionMaterialKind.Item, supply.Id, opening, 0, 0, 0, 0, null, null, null,
                    null, TimeSpan.Zero, TimeSpan.Zero, [], [])
                {
                    AvailableStock = equipped.First(item => item.Id == supply.Id).Equipped +
                        (decimal)inventory.GetItemQuantity(supply.Id).GetValueOrDefault(),
                    ManualCookingSupply = true, CookingEquipped = opening
                };
        }
    }

    private static double CookingAttempts(double successes, double proficiency, double difficulty,
        IReadOnlyList<CookingSupply> setup)
    {
        var elapsed = 0d;
        var used = setup.Select(supply => supply.Preservation == 1 ? double.PositiveInfinity :
            supply.Equipped / (1 - supply.Preservation)).ToArray();
        while (successes > 1e-9)
        {
            var chance = CookingSuccess(proficiency + setup.Where((_, index) => used[index] > 0).Sum(supply => supply.Proficiency), difficulty);
            if (chance <= 0)
                return double.PositiveInfinity;
            var attempts = Math.Min(successes / chance, used.Where(value => value > 0).DefaultIfEmpty(double.PositiveInfinity).Min());
            for (var index = 0; index < used.Length; index++)
                if (double.IsFinite(used[index]))
                    used[index] = Math.Max(0, used[index] - attempts);
            successes -= attempts * chance;
            elapsed += attempts;
        }
        return elapsed;
    }

    private sealed partial class Scenario
    {
        internal int CookingBankProduction(string id, int limit, double risk, IReadOnlyList<string>? trainingProducts = null)
        {
            if (limit <= 0 || OptionalCookingWork?.CanProbeProcurement == false)
                return 0;
            var material = new Material(ProductionMaterialKind.Item, id);
            var owned = request.Inventory.GetItemQuantity(id).GetValueOrDefault();
            var before = _allocations;
            var bankPrefix = _bankFundedPrefix;
            _activeItems.UnionWith(trainingProducts ?? []);
            try
            {
                _bankFundedPrefix = true;
                var best = 0;
                foreach (var recipe in (catalog.Candidates(id, null) ?? []).Where(recipe => !recipe.IsLocked).Take(2))
                {
                    if (recipe.Wrapper?.Stats is not { ItemCosts.Count: > 0 } stats ||
                        stats.Products?.Where(product => product.ItemId == id && product.RawChance == 1)
                            .ToArray() is not [{ Quantity: > 0 and var lot }])
                        continue;
                    var crafts = stats.ItemCosts.Where(cost => cost.Quantity > 0).GroupBy(cost => cost.ItemId)
                        .Select(group => request.Inventory.GetItemQuantity(group.Key).GetValueOrDefault() /
                            group.Sum(cost => (long)cost.Quantity)).DefaultIfEmpty(0).Min();
                    var high = (int)Math.Min(limit, crafts * (decimal)lot);
                    var low = Math.Max(1, best + 1);
                    for (var probe = 0; probe < 7 && low <= high; probe++)
                    {
                        var quantity = probe == 0 ? high : low + (high - low) / 2;
                        _allocations = Allocations.Empty;
                        var result = Resolve(material, owned + (decimal)quantity, confidenceRisk: risk);
                        if (result is { IsResolved: true, Node: { RecipeId: not null, TotalDuration: not null } } &&
                            !HasBudgetGap(result.Node) && !HasFundingGap(result.Node))
                        {
                            best = quantity;
                            low = quantity + 1;
                        }
                        else
                            high = quantity - 1;
                    }
                }
                return best;
            }
            finally
            {
                _allocations = before;
                _bankFundedPrefix = bankPrefix;
                _activeItems.ExceptWith(trainingProducts ?? []);
            }
        }

        internal OptionalSearchLimit? OptionalCookingWork { get; set; }
        private IReadOnlyList<CookingSupply>? _cookingProductionSupplies;
        private readonly Dictionary<(string Id, decimal Quantity, double Risk, AllocationCheckpointKey Opening), LevelEvaluation>
            _cookingPurchases = new();

        internal ProductionChainNode CookingTarget(Material material, decimal quantity, Allocations opening, double risk,
            IReadOnlyList<CookingSupply>? supplies = null)
        {
            _allocations = opening;
            _cookingProductionSupplies = supplies;
            try { return Resolve(material, quantity, allocateStock: false, confidenceRisk: risk).Node; }
            finally { _cookingProductionSupplies = null; }
        }

        internal bool CanProcureCooking(IReadOnlyList<CookingSupply> setup, IReadOnlyList<CookingSupply> equipped,
            out bool needsProcurement)
        {
            needsProcurement = false;
            foreach (var supply in setup)
            {
                var opening = equipped.FirstOrDefault(item => item.Id == supply.Id)?.Equipped ?? 0;
                if (supply.Equipped <= opening + request.Inventory.GetItemQuantity(supply.Id).GetValueOrDefault())
                    continue;
                needsProcurement = true;
                if (!(catalog.Candidates(supply.Id, null)?.Any(recipe => !recipe.IsLocked) ?? false) &&
                    !request.ShopPurchases[supply.Id].Any(row => row.IsUnlocked && row.RemainingPurchases != 0) &&
                    !(request.GatheringSources?[supply.Id].Any(row => row.IsAvailable) ?? false) &&
                    !request.PassiveSources.ContainsKey(supply.Id))
                    return false;
            }
            return true;
        }

        internal LevelEvaluation CookingProcurement(Allocations start, IReadOnlyList<CookingSupply> setup,
            IReadOnlyList<CookingSupply> equipped, double risk, IReadOnlyList<string>? trainingProducts = null)
        {
            var inputs = setup.Select(supply => new ProductionMaterialEstimate(ProductionMaterialKind.Item, supply.Id,
                Math.Max(0, supply.Equipped - (int)(equipped.FirstOrDefault(item => item.Id == supply.Id)?.Equipped ?? 0)), null, null))
                .Where(material => material.RequiredQuantity > 0).ToArray();
            var ledger = start;
            var costs = new List<ProductionChainNode>();
            var elapsed = TimeSpan.Zero;
            foreach (var input in inputs)
            {
                var quantity = input.RequiredQuantity!.Value;
                var branchRisk = risk / inputs.Length;
                var key = (input.Id, quantity, branchRisk, new AllocationCheckpointKey(ledger));
                if (!_cookingPurchases.TryGetValue(key, out var result))
                {
                    OptionalCookingWork?.CacheMiss();
                    _activeItems.UnionWith(trainingProducts ?? []);
                    try { result = LevelAction(ledger, new(TimeSpan.Zero, [input]), branchRisk); }
                    finally { _activeItems.ExceptWith(trainingProducts ?? []); }
                    _cookingPurchases.Add(key, result);
                }
                else if (OptionalCookingWork is { } work)
                    work.CacheHits++;
                if (result.Preparation is not { } prep || result.Costs.Any(HasFundingGap) ||
                    AddTime(elapsed, prep) is not { } total)
                    return new(start, [], null);
                costs.AddRange(result.Costs.Select(node => node with { ManualCookingSupply = true }));
                ledger = result.Ledger;
                elapsed = total;
            }
            return new(ledger, costs.ToArray(), elapsed);
        }
    }
}
