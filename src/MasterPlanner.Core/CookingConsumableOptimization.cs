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

    // Sample newly fundable stock, including nearby lower recipe lot boundaries.
    // Every probe is still priced by the transactional acquisition resolver.
    internal static IEnumerable<int> FundedIntermediateQuantities(int owned, int funded, IReadOnlyList<int> batchSizes)
    {
        if (funded <= 1) yield break;
        var increments = new[] { (int)Math.Ceiling(funded * .25), (int)Math.Ceiling(funded * .5),
            (int)Math.Ceiling(funded * .75), funded };
        foreach (var increment in increments)
            if (increment < funded) yield return owned + increment;
        foreach (var increment in increments.Reverse())
            foreach (var lot in batchSizes)
            {
                var lower = (increment - 1) / lot * lot;
                if (lower > 0) yield return owned + lower;
            }
    }

    internal static IEnumerable<CookingSupply[]> CookingCoverage(IEnumerable<CookingSupply> available,
        ProductionInventory inventory, double attempts, Func<CookingSupply, int, int>? bankProduction = null,
        Func<CookingSupply[]?>? bestOwned = null, Func<CookingSupply[], double>? attemptsWith = null,
        Func<string, string, bool>? compatible = null, int maximumSlots = 2, Func<string, IReadOnlyList<int>>? batchSizes = null,
        IReadOnlySet<string>? preferredFunded = null, bool fullBeforeIntermediates = false)
    {
        if (attempts is not (> 0 and < int.MaxValue))
            yield break;
        var supplies = available.GroupBy(supply => supply.Id, StringComparer.Ordinal)
            .Select(group => group.MaxBy(supply => supply.Proficiency)!).ToArray();
        var seen = new HashSet<(string First, int FirstCount, string? Second, int SecondCount, string? Third, int ThirdCount)>();
        var quantities = supplies.ToDictionary(supply => supply.Id, supply => new List<int> { Owned(supply) });
        var fundedQuantities = new Dictionary<(string Id, int Limit), int>();
        var ownedSetups = Candidates().OrderByDescending(Promise).ToArray();
        foreach (var setup in ownedSetups.Where(setup => setup.Length >= 2))
        {
            if (New(setup))
                yield return setup;

        }

        // Compare owned singles as well as combinations before extending the incumbent.
        foreach (var setup in ownedSetups.Where(setup => setup.Length == 1))
            if (New(setup))
                yield return setup;
        var orderedSupplies = supplies.OrderByDescending(supply =>
                preferredFunded?.Contains(supply.Id) == true || bestOwned?.Invoke()?.Any(item => item.Id == supply.Id) == true)
            .ThenByDescending(supply => Promise([supply with { Equipped = Full(supply, attempts) }])).ToArray();
        // Give each funded endpoint a complete comparison before expanding the quantity grid.
        foreach (var supply in orderedSupplies)
        {
            var owned = Owned(supply);
            var full = Full(supply, attempts);
            var held = (bestOwned?.Invoke() ?? []).Where(item => item.Id != supply.Id &&
                (compatible?.Invoke(item.Id, supply.Id) ?? !(IsCookingPotion(item.Id) && IsCookingPotion(supply.Id))))
                .Take(maximumSlots - 1).ToArray();
            var combinedFull = held.Length > 0 && attemptsWith is not null ? Full(supply, attemptsWith(held)) : full;
            var limit = Math.Max(full, combinedFull) - owned;
            if (limit <= 0)
                continue;
            var funded = Funded(supply, limit);
            if (funded <= 0)
                continue;
            if (held.Length > 0 && combinedFull > owned)
            {
                var combinedEndpoint = supply with { Equipped = Math.Min(owned + funded, combinedFull) };
                var extension = held.Append(combinedEndpoint).OrderBy(item => Array.FindIndex(supplies, option => option.Id == item.Id)).ToArray();
                if (New(extension)) yield return extension;
            }
            if (full > owned)
            {
                var endpoint = supply with { Equipped = Math.Min(owned + funded, full) };
                if (New([endpoint])) yield return [endpoint];
            }
        }
        if (bestOwned?.Invoke() is { Length: > 0 } lastOwned)
            foreach (var extension in Extensions(lastOwned))
                yield return extension;

        IEnumerable<CookingSupply[]> Extensions(CookingSupply[] preferred)
        {
            if (bankProduction is null)
                yield break;
            for (var i = 0; i < preferred.Length; i++)
            {
                var supply = preferred[i];
                var held = preferred.Where(item => item.Id != supply.Id).ToArray();
                var opening = supplies.First(option => option.Id == supply.Id);
                var owned = Owned(opening);
                var full = Full(opening, attemptsWith?.Invoke(held) ?? attempts);
                if (full <= owned)
                    continue;
                var funded = Funded(opening, full - owned);
                var intermediates = FundedIntermediateQuantities(owned, funded, batchSizes?.Invoke(supply.Id) ?? []);
                var probes = fullBeforeIntermediates ? intermediates.Prepend(full) : intermediates.Append(full);
                foreach (var quantity in probes.Prepend(owned + funded).Where(quantity => quantity > owned).Distinct())
                {
                    var extension = preferred.ToArray();
                    extension[i] = supply with { Equipped = quantity };
                    if (New(extension)) yield return extension;
                }
            }
        }

        foreach (var supply in orderedSupplies)
        {
            var owned = Owned(supply);
            var full = Full(supply, attempts);
            if (full <= owned)
                continue;
            var funded = Funded(supply, full - owned);
            var options = quantities[supply.Id];
            options.AddRange([owned + funded, Math.Max(owned, (int)Math.Ceiling(full / 4d)), full]);
            // Interpolate the actually fundable additional stock. Fractions of the
            // full coverage horizon can fall below stock already owned.
            options.AddRange(FundedIntermediateQuantities(owned, funded, batchSizes?.Invoke(supply.Id) ?? []));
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
                        if (compatible is not null ? !compatible(first.Id, second.Id) : IsCookingPotion(first.Id) && IsCookingPotion(second.Id))
                            continue;
                        foreach (var other in quantities[second.Id].Where(count => count > 0).Distinct())
                        {
                            var paired = second with { Equipped = other };
                            yield return [selected, paired];
                            if (maximumSlots < 3 || compatible is null) continue;
                            foreach (var third in supplies.SkipWhile(item => item.Id != second.Id).Skip(1))
                                if (compatible(first.Id, third.Id) && compatible(second.Id, third.Id))
                                    foreach (var thirdCount in quantities[third.Id].Where(quantity => quantity > 0).Distinct())
                                        yield return [selected, paired, third with { Equipped = thirdCount }];
                        }
                    }
                }
            }
        }

        bool New(CookingSupply[] setup) => seen.Add((setup[0].Id, setup[0].Equipped,
            setup.Length >= 2 ? setup[1].Id : null, setup.Length >= 2 ? setup[1].Equipped : 0,
            setup.Length == 3 ? setup[2].Id : null, setup.Length == 3 ? setup[2].Equipped : 0));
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
        System.Threading.CancellationToken token = default, OptionalSearchLimit? work = null, bool compareRecursive = true)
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
        CookingSupply[]? existingSetup = null;
        CookingSupply[]? bestOwned = null;
        CookingSupply[]? winningSetup = null;
        LevelEvaluation? winningFunding = null;
        var winningRisk = risk;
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
                    bestOwned = existingSetup = coverage;
                    normalized.Add((coverage[0], coverage.Length == 2 ? coverage[1] : null));
                }
            }
            work.Resume();
            scenario.OptionalCookingWork = work;
            if (equipped.Length > 0 && EquivalentObligations(existing, baseline) && KnownTime(baseline) < KnownTime(existing))
            {
                existing = baseline;
                bestOwned = existingSetup = null;
            }
            if (work.IsExhausted)
                return CompareRecursive(existing, existingSetup, null, risk);
            var recommendation = CompareOptional(existing, CookingCoverage(profile.Options, request.Inventory, (double)baseline.ExpectedCrafts.Value,
                (supply, limit) => scenario.CookingBankProduction(supply.Id, limit, risk / 4, [target.ItemId]),
                () => bestOwned,
                held => CookingAttempts((double)baseline.ExpectedCrafts.Value * success,
                    profile.OrdinaryProficiency, profile.Difficulty, held), batchSizes: scenario.CookingProcurementBatchSizes,
                fullBeforeIntermediates: true)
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
                    if (improved)
                    {
                        winningSetup = setup;
                        winningFunding = funded;
                        winningRisk = trainingRisk;
                        if (trainingRisk == risk) bestOwned = setup;
                    }
                    return candidate;
                }), KnownTime);
            if (winningSetup is null || winningFunding is null)
                return CompareRecursive(recommendation, existingSetup, null, risk);
            work.Pause();
            scenario.OptionalCookingWork = null;
            var rabbit = scenario.FundRabbitFurPilot(winningSetup, equipped, risk / 2, target.ItemId, winningFunding);
            if (rabbit?.Preparation is not { } rabbitPrep)
                return CompareRecursive(recommendation, winningSetup, winningFunding, winningRisk);
            var rabbitPlan = scenario.CookingTarget(material, target.Quantity, rabbit.Ledger, winningRisk, winningSetup);
            var combined = ApplyTiming(rabbitPlan, winningSetup, rabbit.Costs, rabbitPrep);
            return combined?.TotalDuration is { } total && recommendation.TotalDuration is { } prior &&
                total < prior && !rabbitPlan.HasProductionConfidenceFallback && EquivalentObligations(recommendation, combined)
                ? CompareRecursive(combined, winningSetup, rabbit, winningRisk)
                : CompareRecursive(recommendation, winningSetup, winningFunding, winningRisk);
        }
        catch (OptionalSearchLimit.Exhausted) { return CompareRecursive(existing, existingSetup, null, risk); }
        finally { work.Pause(); ReportCookingWork(request, work); }

        ProductionChainNode CompareRecursive(ProductionChainNode selected, CookingSupply[]? setup, LevelEvaluation? funding, double branchRisk)
        {
            if (!compareRecursive)
                return selected;
            work.Pause();
            scenario.OptionalCookingWork = null;
            return scenario.CompareGatheringParent(target, selected, () =>
            {
                var floor = scenario.CookingTarget(material, target.Quantity, funding?.Ledger ?? Allocations.Empty, branchRisk, setup);
                if (floor.HasProductionConfidenceFallback)
                    return null;
                return setup is null ? floor : ApplyTiming(floor, setup, funding?.Costs ?? [], funding?.Preparation ?? TimeSpan.Zero);
            });
        }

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

    private static double ProcurementXp(IEnumerable<ProductionChainNode> nodes, Func<ProductionChainNode, double> credit)
    {
        var total = 0d;
        foreach (var node in nodes)
        {
            if (node.Ingredients is { Count: > 0 } children) total += ProcurementXp(children, credit);
            if (!node.IsLocked && !node.UsesBaseStats && node.UnresolvedQuantity == 0 &&
                node.ShortageQuantity > 0 && node.ProductionDuration.HasValue)
                total += credit(node);
        }
        return total;
    }

    private sealed partial class Scenario
    {
        internal IReadOnlyList<int> CookingProcurementBatchSizes(string id) =>
            (catalog.Candidates(id, null) ?? []).Where(recipe => !recipe.IsLocked).Take(2)
                .SelectMany(recipe => recipe.Wrapper?.Stats?.Products ?? [])
                .Where(product => product.ItemId == id && product.RawChance == 1 && product.Quantity > 0)
                .Select(product => (int)Math.Min(int.MaxValue, product.Quantity)).Distinct().ToArray();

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
        private string? _procurementCreditSkill;
        private readonly Dictionary<(string Id, decimal Quantity, double Risk, AllocationCheckpointKey Opening, string? CreditSkill), LevelEvaluation>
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
            IReadOnlyList<CookingSupply> equipped, double risk, IReadOnlyList<string>? trainingProducts = null, string? creditSkill = null)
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
                var key = (input.Id, quantity, branchRisk, new AllocationCheckpointKey(ledger), creditSkill);
                if (_recursivePilot is not null || !_cookingPurchases.TryGetValue(key, out var result))
                {
                    OptionalCookingWork?.CacheMiss();
                    _activeItems.UnionWith(trainingProducts ?? []);
                    _procurementCreditSkill = creditSkill;
                    try { result = LevelAction(ledger, new(TimeSpan.Zero, [input]), branchRisk); }
                    finally
                    {
                        _procurementCreditSkill = null;
                        _activeItems.ExceptWith(trainingProducts ?? []);
                    }
                    if (_recursivePilot is null) _cookingPurchases.Add(key, result);
                }
                else if (OptionalCookingWork is { } work)
                    work.CacheHits++;
                if (result.Preparation is not { } prep || creditSkill is ("MelvorBase:Herblore" or "MelvorBase:Firemaking") && result.Partial || result.Costs.Any(HasFundingGap) ||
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
