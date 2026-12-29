// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace MasterPlanner.Core;

internal static class ProductionConfidenceBudget
{
    private const int AttemptLimit = 100_000;
    private const int JointCellLimit = 512_000;

    internal static ProductionEstimate? Calculate(string itemId, decimal target, EffectiveArtisanRecipeStats stats,
        ProductionEstimate expected, ProductionTargetUnit unit, double risk, bool isFinalRecipe,
        bool omitDuration, string recipeId, bool noPreservation,
        Dictionary<(int Attempts, double Chance, double Confidence), int>? quantiles = null,
        CancellationToken cancellationToken = default,
        IReadOnlyList<ProductionChainCalculator.CookingSupply>? cookingSupplies = null,
        ProductionChainCalculator.OptionalSearchLimit? work = null,
        Dictionary<JointBudgetKey, int>? jointBudgets = null,
        IReadOnlyList<(DiscreteRewardStoppingTime.Payout[] Rewards, long Limit)>? rewardPhases = null)
    {
        if (expected.CraftsRequired is not (> 0 and <= AttemptLimit) || expected.Materials is null ||
            stats.ItemCosts is null || stats.CurrencyCosts is null)
            return null;

        var itemCosts = stats.ItemCosts.GroupBy(cost => cost.ItemId)
            .ToDictionary(group => group.Key, group => group.Sum(cost => (decimal)cost.Quantity));
        var currencyCosts = stats.CurrencyCosts.GroupBy(cost => cost.CurrencyId)
            .ToDictionary(group => group.Key, group => group.Sum(cost => (decimal)cost.Quantity));
        var success = stats.Cooking is { } cooking ? cooking.RawSuccessChance : 1;
        if (!Valid(success) || stats.ItemCosts.Any(cost => cost.Quantity < 0) ||
            stats.CurrencyCosts.Any(cost => cost.Quantity < 0))
            return null;
        var hasItemCosts = itemCosts.Values.Any(cost => cost > 0);
        var preservation = stats.RawPreservation;
        var failurePreservation = stats.Cooking?.RawPreservationOnFailure;
        var validPreservation = (success == 0 || Valid(preservation)) &&
            (success == 1 || Valid(failurePreservation));
        if (hasItemCosts && !noPreservation && !validPreservation)
            return null;

        // Cooking's success outcome changes both output and preservation. A union bound
        // combines their marginal bounds without assuming the two outcomes are independent.
        var nativePaidChance = !hasItemCosts ? 0 : !validPreservation ? (double?)null :
            Math.Clamp(1 - (success!.Value * preservation.GetValueOrDefault() +
                (1 - success.Value) * failurePreservation.GetValueOrDefault()), 0, 1);
        // Both modes give output the same risk allowance. Removing preservation
        // changes what each attempt costs without relaxing the number of attempts.
        var outputRisk = nativePaidChance is 0 or 1 ? risk : risk / 2;
        var paidChance = noPreservation && hasItemCosts ? 1 : nativePaidChance.GetValueOrDefault();
        var cookingProfile = stats.Cooking?.Optimization;
        var usePhases = cookingProfile is not null && cookingSupplies is { Count: > 0 } &&
            cookingSupplies.Any(supply => supply.Equipped > 0 && supply.Proficiency > 0) && success < 1;
        var phases = usePhases ? CookingConfidencePhases.Create(cookingProfile!, cookingSupplies!, risk, cancellationToken, 0, work) : null;
        var materialRisk = risk / 2;
        var budgetAttempts = (int)expected.CraftsRequired.Value;
        int? independentLots = null;
        double independentDoubling = 0;
        ProductionOutputEstimate[] outputs = [];
        if (unit is ProductionTargetUnit.CompletedCrafts or ProductionTargetUnit.CreditedSteps)
        {
            // Cooking failures cannot be relied on for completion credit without verified native semantics.
            if (success != 1)
                return null;
        }
        else if (rewardPhases is not null)
        {
            if (decimal.Ceiling(target) is not (> 0 and <= long.MaxValue and var units) ||
                FiniteRewardAttempts((long)units, rewardPhases, risk / 2, cancellationToken, ReadQuantile) is not { } coveredAttempts)
                return null;
            budgetAttempts = coveredAttempts;
            outputs = [new(itemId, target)];
        }
        else
        {
            if (stats.Products?.Where(product => product.ItemId == itemId && product.Quantity > 0 &&
                product.RawChance != 0).ToArray() is not [var product] ||
                !Valid(product.RawChance) || !Valid(stats.RawDoubling))
                return null;

            var probability = product.RawChance * success!.Value;
            var doubling = stats.RawDoubling!.Value;
            if (probability == 0)
                return null;
            var lots = decimal.Ceiling(target / product.Quantity);
            if (lots is > 0 and <= int.MaxValue && product.RawChance == 1 &&
                stats.Cooking is null && stats.Herblore is null && stats.ConsumableTimingLimitation is null && hasItemCosts &&
                currencyCosts.Values.All(quantity => quantity == 0) && risk is > 0 and < 1)
            {
                independentLots = (int)lots;
                independentDoubling = doubling;
            }
            var stochasticOutput = probability < 1 && doubling is > 0 and < 1;
            var stochasticSupplies = usePhases
                ? cookingSupplies!.Where(supply => supply.Equipped > 0 && supply.Proficiency > 0 &&
                    supply.Preservation is > 0 and < 1).Select(supply => supply.Equipped).Order().ToArray()
                : [];
            var includedBoundaries = 0;
            while (true)
            {
                var coverageRisk = phases?.Risk ?? 0;
                var tailRisk = independentLots.HasValue && paidChance is 0 or 1 ? risk :
                    outputRisk * (1 - coverageRisk / risk) / (stochasticOutput ? 2 : 1);
                var lo = 1;
                var hi = budgetAttempts;
                while (true)
                {
                    // A new phase changes the tail split. Check the end of each earlier
                    // phase before binary searching within a single split.
                    if (phases is not null)
                        foreach (var boundary in phases.OutputBoundaries.Where(boundary => boundary >= lo && boundary < hi))
                        {
                            if (GuaranteedLots(boundary) >= lots)
                            {
                                hi = boundary;
                                break;
                            }
                            lo = boundary + 1;
                        }
                    if (GuaranteedLots(hi) >= lots)
                        break;
                    if (hi == AttemptLimit)
                        return null;
                    lo = hi + 1;
                    hi = Math.Min(AttemptLimit, hi * 2);
                }
                while (lo < hi)
                {
                    var mid = lo + (hi - lo) / 2;
                    if (GuaranteedLots(mid) >= lots) hi = mid;
                    else lo = mid + 1;
                }
                budgetAttempts = lo;
                var relevant = stochasticSupplies.Count(count => count < budgetAttempts);
                if (relevant <= includedBoundaries)
                {
                    materialRisk = (risk - coverageRisk) / 2;
                    break;
                }
                includedBoundaries = relevant;
                phases = CookingConfidencePhases.Create(cookingProfile!, cookingSupplies!, risk, cancellationToken, budgetAttempts, work);

                int GuaranteedLots(int attempts)
                {
                    var successes = phases is null ? LowerCount(attempts, probability, tailRisk) :
                        phases.Count(attempts, product.RawChance, tailRisk, output: true, ReadQuantile);
                    return successes + LowerCount(successes, doubling, tailRisk);
                }
            }
            // With a fixed lot, even stopping at the target produces this whole-craft overshoot.
            // Random extra rolls and byproducts are never credited to later branches here.
            var fixedLot = probability == 1 && doubling is 0 or 1;
            outputs = [new(itemId, fixedLot
                ? budgetAttempts * (decimal)product.Quantity * (doubling == 1 ? 2 : 1)
                : target)];
        }

        var inputSets = 1 + (phases is null || noPreservation || !hasItemCosts
            ? ReadQuantile(budgetAttempts - 1, paidChance, 1 - materialRisk)
            : phases.Count(budgetAttempts - 1, failurePreservation.GetValueOrDefault() - preservation.GetValueOrDefault(),
                materialRisk, output: false, ReadQuantile, 1 - failurePreservation.GetValueOrDefault()));
        if (independentLots is { } jointLots && paidChance is > 0 and < 1)
        {
            if (independentDoubling is 0 or 1)
                inputSets = 1 + ReadQuantile(budgetAttempts - 1, paidChance, 1 - risk);
            else
            {
                if ((long)jointLots * inputSets > JointCellLimit)
                {
                    // A budget sufficient without preservation is also a valid bound
                    // with preservation, even when the joint calculation is too large.
                    var low = 1;
                    var high = budgetAttempts;
                    while (low < high)
                    {
                        var mid = low + (high - low) / 2;
                        if (mid + LowerCount(mid, independentDoubling, risk) >= jointLots) high = mid;
                        else low = mid + 1;
                    }
                    inputSets = Math.Min(inputSets, low);
                }
                if ((long)jointLots * inputSets <= JointCellLimit)
                {
                    var key = new JointBudgetKey(jointLots, independentDoubling, paidChance, risk, inputSets);
                    if (jointBudgets?.TryGetValue(key, out var cached) == true)
                        inputSets = cached;
                    else
                    {
                        inputSets = JointInputSets(jointLots, independentDoubling, paidChance, risk, inputSets, cancellationToken, work);
                        if (jointBudgets is { Count: < 32_768 })
                            jointBudgets.Add(key, inputSets);
                    }
                }
            }
        }
        var materials = expected.Materials.Select(cost =>
        {
            // Reserve a whole input set for the final launch. Charge the entire reserve in the
            // shared ledger so any possible preservation surplus is left with the player.
            var quantity = cost.Kind == ProductionMaterialKind.Item
                ? itemCosts[cost.Id] * inputSets
                : currencyCosts[cost.Id] * budgetAttempts;
            return cost with
            {
                RequiredQuantity = quantity,
                ConsumedQuantity = cost.Kind == ProductionMaterialKind.Item && paidChance == 0 ? 0 : quantity
            };
        }).ToArray();

        if (isFinalRecipe || independentLots.HasValue)
            return expected with { Materials = materials, Outputs = outputs, ConfidenceAttempts = budgetAttempts };

        var gaps = expected.DataGaps.ToList();
        var brewing = stats.Herblore is { } brew
            ? SingleRecipeCalculator.ReadBrewingEstimate(brew, recipeId, budgetAttempts, gaps)
            : null;
        var duration = omitDuration ? null : stats.Herblore is { } brewingPhases && brewing is not null
            ? SingleRecipeCalculator.BrewingDuration(brewingPhases, recipeId, brewing, gaps)
            : SingleRecipeCalculator.Duration(stats, recipeId, budgetAttempts, false, gaps);
        return expected with
        {
            Materials = materials, Outputs = outputs, CraftsRequired = budgetAttempts, Brewing = brewing,
            ExpectedCrafts = budgetAttempts,
            ProductionDuration = duration, DataGaps = gaps
        };

        int LowerCount(int attempts, double chance, double tailRisk) =>
            attempts - ReadQuantile(attempts, 1 - chance, 1 - tailRisk);

        int ReadQuantile(int attempts, double chance, double confidence)
        {
            if (quantiles is null || attempts == 0 || chance is 0 or 1)
                return Quantile(attempts, chance, confidence, work);
            var key = (attempts, chance, confidence);
            if (!quantiles.TryGetValue(key, out var count))
            {
                count = Quantile(attempts, chance, confidence, work);
                if (quantiles.Count < 32_768)
                    quantiles[key] = count;
            }
            else if (work is not null)
                work.NumericalHits++;
            return count;
        }
    }

    private static bool Valid(double? chance) => chance is >= 0 and <= 1;

    internal readonly record struct JointBudgetKey(int Lots, double Doubling, double PaidChance, double Risk, int Upper);

    internal static bool RewardDominates(IReadOnlyList<DiscreteRewardStoppingTime.Payout> boosted,
        IReadOnlyList<DiscreteRewardStoppingTime.Payout> plain) =>
        boosted.Concat(plain).Select(row => row.Units).Distinct().All(units =>
            boosted.Where(row => row.Units >= units).Sum(row => row.Probability) >=
            plain.Where(row => row.Units >= units).Sum(row => row.Probability));

    internal static int? FiniteRewardAttempts(long target,
        IReadOnlyList<(DiscreteRewardStoppingTime.Payout[] Rewards, long Limit)> phases, double risk,
        CancellationToken token, Func<int, double, double, int>? quantile = null)
    {
        if (target <= 0 || risk is not (> 0 and < 1) || phases.Count == 0 || phases[^1].Limit != long.MaxValue)
            return null;

        // Decompose each payout into thresholds. A union bound over all stochastic
        // thresholds and phases does not require their rewards to be independent.
        var thresholds = phases.Select(phase =>
        {
            var previous = 0L;
            return phase.Rewards.Where(reward => reward.Units > 0 && reward.Probability > 0)
                .Select(reward => reward.Units).Distinct().Order().Select(units =>
                {
                    var width = units - previous;
                    previous = units;
                    return (Width: width, Chance: Math.Clamp(phase.Rewards.Where(reward => reward.Units >= units)
                        .Sum(reward => reward.Probability), 0, 1));
                }).ToArray();
        }).ToArray();
        var stochastic = thresholds.Sum(phase => phase.Count(threshold => threshold.Chance is > 0 and < 1));
        var tailRisk = risk / Math.Max(1, stochastic);
        if (1 - tailRisk >= 1)
            return null;

        var low = 1;
        var high = (int)Math.Min(target, AttemptLimit);
        while (!Covers(high))
        {
            token.ThrowIfCancellationRequested();
            if (high == AttemptLimit)
                return null;
            low = high + 1;
            high = Math.Min(AttemptLimit, high * 2);
        }
        while (low < high)
        {
            token.ThrowIfCancellationRequested();
            var middle = low + (high - low) / 2;
            if (Covers(middle)) high = middle;
            else low = middle + 1;
        }
        return low;

        bool Covers(int attempts)
        {
            decimal output = 0;
            for (var i = 0; i < phases.Count && attempts > 0; i++)
            {
                var count = (int)Math.Min(attempts, phases[i].Limit);
                attempts -= count;
                foreach (var (width, chance) in thresholds[i])
                {
                    var guaranteed = chance == 1 ? count :
                        count - (quantile?.Invoke(count, 1 - chance, 1 - tailRisk) ??
                            Quantile(count, 1 - chance, 1 - tailRisk));
                    output += (decimal)width * guaranteed;
                }
            }
            return output >= target;
        }
    }

    private static int JointInputSets(int lots, double doubling, double paidChance, double risk, int upper,
        CancellationToken cancellationToken, ProductionChainCalculator.OptionalSearchLimit? work)
    {
        // Failure with zero sets is certain for any positive target. Once the
        // target is reached, the final craft succeeds whether or not it paid.
        // Each row adds one whole input set. Preserved crafts stay in that row.
        var previous = new double[lots + 1];
        var current = new double[lots + 1];
        Array.Fill(previous, 1d, 1, lots);
        var single = 1 - doubling;
        var preserved = 1 - paidChance;
        for (var sets = 1; sets < upper; sets++)
        {
            if ((sets & 31) == 1)
            {
                cancellationToken.ThrowIfCancellationRequested();
                work?.NumericalMiss(lots * 32);
            }
            for (var remaining = 1; remaining <= lots; remaining++)
            {
                var afterDouble = Math.Max(0, remaining - 2);
                current[remaining] = preserved * (single * current[remaining - 1] + doubling * current[afterDouble]) +
                    paidChance * (single * previous[remaining - 1] + doubling * previous[afterDouble]);
            }
            if (current[lots] <= risk)
                return sets;
            (previous, current) = (current, previous);
        }
        return upper;
    }

    internal static (int Attempts, int InputSets)? SuccessfulActions(long successes, double minimumSuccess,
        double maximumInputSpend, double risk, ProductionChainCalculator.OptionalSearchLimit? work = null)
    {
        if (successes is <= 0 or >= int.MaxValue || minimumSuccess is not (> 0 and <= 1) ||
            !Valid(maximumInputSpend) || risk is not (> 0 and < 1))
            return null;
        var low = (int)successes;
        var high = low;
        while (!Covered(high))
        {
            if (high == int.MaxValue - 1)
                return null;
            low = high + 1;
            high = (int)Math.Min(int.MaxValue - 1L, (long)high * 2);
        }
        while (low < high)
        {
            var mid = low + (high - low) / 2;
            if (Covered(mid)) high = mid;
            else low = mid + 1;
        }
        return (low, 1 + Quantile(low - 1, maximumInputSpend, 1 - risk / 2, work));

        bool Covered(int attempts) =>
            attempts - Quantile(attempts, 1 - minimumSuccess, 1 - risk / 2, work) >= successes;
    }


    // Sum the discrete distribution from its mode in both directions. Relative weights
    // avoid underflow at either endpoint. Past the mode, each weight is no greater
    // than the last. Once an addition rounds away, subsequent additions do too.
    internal static int Quantile(int n, double chance, double confidence, ProductionChainCalculator.OptionalSearchLimit? work = null)
    {
        if (n == 0 || chance == 0) return 0;
        if (chance == 1 || confidence >= 1) return n;
        work?.NumericalMiss(n);
        var mode = Math.Min(n, (int)((n + 1) * chance));
        var odds = chance / (1 - chance);
        double Down(double weight, int k) => weight * k / (n - k + 1) / odds;
        double Up(double weight, int k) => weight * (n - k) / (k + 1) * odds;

        var left = 1d;
        var weight = 1d;
        for (var k = mode; k > 0 && weight > 0; k--)
        {
            weight = Down(weight, k);
            var next = left + weight;
            if (next == left) break;
            left = next;
        }
        var right = 0d;
        weight = 1d;
        for (var k = mode; k < n && weight > 0; k++)
        {
            weight = Up(weight, k);
            var next = right + weight;
            if (next == right) break;
            right = next;
        }
        var threshold = (left + right) * confidence;
        var cumulative = left;
        var term = 1d;
        var index = mode;
        if (cumulative >= threshold)
        {
            while (index > 0 && term > 0 && cumulative - term >= threshold)
            {
                cumulative -= term;
                term = Down(term, index--);
            }
        }
        else
        {
            while (index < n && term > 0 && cumulative < threshold)
            {
                term = Up(term, index++);
                cumulative += term;
            }
            if (cumulative < threshold) return n;
        }
        return index;
    }
}
