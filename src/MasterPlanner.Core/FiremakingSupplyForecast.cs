// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;

namespace MasterPlanner.Core;

// Phases are indexed by the bit mask of active slots. Rewards use the opening
// phase through the final charge. The next burn uses the new phase.
public sealed record FiremakingSupplySnapshot(IReadOnlyList<FiremakingCharge> Charges,
    IReadOnlyList<FiremakingPhase> Phases, bool EventReward = false);
public sealed record FiremakingCharge(string ItemId, long Quantity, double Preservation, bool Consumes);
public sealed record FiremakingPhase(double Interval, double Preservation, double Doubling, IReadOnlyList<RecipeProduct> Products);

public sealed record FiremakingOption(FiremakingCharge Charge, double Flat = 0, double Percent = 0,
    double Preservation = 0, double Doubling = 0, double ProductChance = 0);
public sealed record FiremakingProduct(RecipeProduct Product, double UncappedChance, double BaseChance);
public sealed record FiremakingOptimizationSnapshot(double BaseInterval, double Tick, double Flat, double Percent,
    double Preservation, double Doubling, IReadOnlyList<FiremakingProduct> Products,
    IReadOnlyList<FiremakingOption> Options)
{
    public string? EventItem { get; init; }
    public int EventQuantity { get; init; }
    public double EventChance { get; init; }

    public EffectiveArtisanRecipeStats Apply(EffectiveArtisanRecipeStats stats, IReadOnlyList<FiremakingOption> selected)
    {
        var phases = new FiremakingPhase[1 << selected.Count];
        for (var mask = 0; mask < phases.Length; mask++)
        {
            var flat = Flat;
            var percent = Percent;
            var preservation = Preservation;
            var doubling = Doubling;
            var chance = 0d;
            for (var i = 0; i < selected.Count; i++)
            {
                if ((mask & (1 << i)) == 0) continue;
                var option = selected[i];
                flat += option.Flat;
                percent += option.Percent;
                preservation += option.Preservation;
                doubling += option.Doubling;
                chance += option.ProductChance;
            }
            var interval = Math.Round(Math.Floor((BaseInterval + flat) * (1 + percent)) / Tick) * Tick;
            if (interval is not (> 0 and < double.PositiveInfinity))
                return stats;
            IReadOnlyList<RecipeProduct> products;
            if (EventItem is not null)
            {
                if (FiremakingEventYield.Read(interval, Tick, EventQuantity, EventChance) is not { } payout)
                    return stats;
                interval = payout.Milliseconds;
                products = [new(EventItem, payout.Quantity, EventChance)];
                doubling = 0;
            }
            else
                products = Products.Select(row => row.Product with
                { RawChance = Math.Clamp(row.UncappedChance + row.BaseChance * chance, 0, 1) }).ToArray();
            phases[mask] = new(interval, Math.Clamp(preservation, 0, 1), Math.Clamp(doubling, 0, 1), products);
        }
        var active = phases[^1];
        return stats with { RawInterval = active.Interval, RawPreservation = active.Preservation,
            RawDoubling = active.Doubling, Products = active.Products,
            FiremakingSupply = selected.Count == 0 ? null : new(selected.Select(option => option.Charge).ToArray(), phases, EventItem is not null) };
    }
}

public static partial class ProductionChainCalculator
{
    private static EffectiveArtisanRecipeStats FiremakingBudgetStats(EffectiveArtisanRecipeStats stats)
    {
        if (stats.FiremakingSupply is not { } supply)
            return stats;
        var ordinary = supply.Phases[0];
        // For event targets a shorter timer can yield a smaller lot. Use the
        // smallest lot for the confidence reserve and keep the native chance.
        var products = supply.EventReward
            ? supply.Phases.MinBy(phase => phase.Products[0].Quantity)!.Products : ordinary.Products;
        return stats with { RawInterval = ordinary.Interval, RawPreservation = ordinary.Preservation,
            RawDoubling = ordinary.Doubling, Products = products };
    }

    private static FiremakingCharge? FiremakingPreservationSupply(EffectiveArtisanRecipeStats stats) =>
        stats.FiremakingSupply is { } supply
            ? supply.Charges.FirstOrDefault(charge => charge.ItemId is "MelvorBase:FiremakingPotionP2B" or
                "MelvorBase:SuperFiremakingPotionP1A" or "MelvorBase:SuperFiremakingPotionP2A")
            : null;

    private static long FiremakingRemaining(Allocations ledger, FiremakingCharge charge) =>
        Math.Max(0, charge.Quantity - ledger.EquippedSupplies.GetValueOrDefault(charge.ItemId));

    private static long FiremakingChargeCoverage(decimal remaining, FiremakingCharge charge) =>
        remaining > 0 && charge.Consumes && charge.Preservation < 1
            ? (long)Math.Min(long.MaxValue, decimal.Ceiling(remaining / (1m - (decimal)charge.Preservation)))
            : long.MaxValue;

    private static IReadOnlyList<ProductionMaterialEstimate>? FiremakingPreservationMaterials(
        EffectiveArtisanRecipeStats stats, FiremakingCharge charge, long remaining, long count,
        IReadOnlyList<ProductionMaterialEstimate>? materials, double? risk)
    {
        if (remaining <= 0)
            return null;
        var supply = stats.FiremakingSupply!;
        var index = Array.IndexOf(supply.Charges.ToArray(), charge);
        var ordinary = supply.Phases[0].Preservation;
        var bonus = supply.Phases[1 << index].Preservation - ordinary;
        // The burn event follows the preservation roll, so the last charge
        // still protects that burn. The helper reserves the last input set.
        return CraftingPreservationMaterials(FiremakingBudgetStats(stats),
            new(charge.ItemId, remaining, charge.Preservation, 0, MaterialPreservationBonus: bonus)
            { ConsumesOnRecipe = charge.Consumes },
            remaining == long.MaxValue ? remaining : remaining + 1, count, materials, risk);
    }

    private sealed partial class Scenario
    {
        private sealed record FiremakingForecast(Allocations Ledger, decimal Actions, TimeSpan Duration,
            IReadOnlyList<ProductionOutputEstimate> Outputs);

        public (Allocations Ledger, TimeSpan Duration)? FiremakingLevelStage(Allocations opening, LevelRecipe method, long count)
        {
            _allocations = opening;
            return ForecastFiremaking(method.Stats, method.ItemId, count, true) is { } forecast
                ? (forecast.Ledger, forecast.Duration) : null;
        }

        private FiremakingForecast? ForecastFiremaking(EffectiveArtisanRecipeStats stats, string itemId, decimal target, bool fixedCount)
        {
            if (stats.FiremakingSupply is not { } supply)
                return null;
            var opening = _allocations;
            var spent = opening.EquippedSupplies;
            var initial = supply.Charges.Select(charge => Math.Max(0, charge.Quantity - spent.GetValueOrDefault(charge.ItemId))).ToArray();
            var quantities = Array.ConvertAll(initial, quantity => (decimal)quantity);
            var mask = 0;
            for (var index = 0; index < quantities.Length; index++)
                if (quantities[index] > 0)
                    mask |= 1 << index;

            var windows = new List<(FiremakingPhase Phase, int Mask, long Limit)>();
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var limit = long.MaxValue;
                for (var index = 0; index < quantities.Length; index++)
                {
                    var charge = supply.Charges[index];
                    limit = Math.Min(limit, FiremakingChargeCoverage(quantities[index], charge));
                }
                windows.Add((supply.Phases[mask], mask, limit));
                if (limit == long.MaxValue)
                    break;
                for (var index = 0; index < quantities.Length; index++)
                {
                    var charge = supply.Charges[index];
                    if (quantities[index] == 0 || !charge.Consumes || charge.Preservation >= 1)
                        continue;
                    var debit = limit * (1m - (decimal)charge.Preservation);
                    quantities[index] = Math.Max(0, quantities[index] - debit);
                    if (quantities[index] == 0)
                        mask &= ~(1 << index);
                }
            }

            var counts = fixedCount ? FixedBurns() : FiremakingRewardBurns(itemId, target, windows);
            if (counts is null)
                return null;
            for (var index = 0; index < quantities.Length; index++)
                quantities[index] = initial[index];
            var outputs = new Dictionary<string, decimal>(StringComparer.Ordinal);
            var duration = TimeSpan.Zero;
            var actions = 0m;
            for (var window = 0; window < windows.Count; window++)
            {
                var (phase, active, _) = windows[window];
                var count = counts[window];
                if (count < 0 || count > long.MaxValue - actions ||
                    SingleRecipeCalculator.Duration(stats with { RawInterval = phase.Interval }, itemId,
                        count, false, []) is not { } elapsed || AddTime(duration, elapsed) is not { } next)
                    return null;
                duration = next;
                actions += count;
                foreach (var product in phase.Products)
                {
                    var quantity = count * product.Quantity * (decimal)product.RawChance * (1m + (decimal)phase.Doubling);
                    outputs[product.ItemId] = outputs.GetValueOrDefault(product.ItemId) + quantity;
                }
                for (var index = 0; index < quantities.Length; index++)
                {
                    var charge = supply.Charges[index];
                    if ((active & (1 << index)) != 0 && charge.Consumes)
                        quantities[index] = Math.Max(0, quantities[index] - count * (1m - (decimal)charge.Preservation));
                }
            }
            for (var index = 0; index < quantities.Length; index++)
            {
                var debit = (long)decimal.Ceiling(initial[index] - quantities[index]);
                if (debit > 0)
                {
                    var id = supply.Charges[index].ItemId;
                    spent = spent.SetItem(id, spent.GetValueOrDefault(id) + debit);
                }
            }
            // Remove floating-point noise at exact action boundaries before the
            // caller rounds expected actions upward for the displayed burn count.
            var nearest = decimal.Round(actions);
            if (Math.Abs(nearest - actions) <= .000000001m)
                actions = nearest;
            return new(opening with { EquippedSupplies = spent }, actions, duration,
                outputs.Select(output => new ProductionOutputEstimate(output.Key, output.Value)).ToArray());

            decimal[] FixedBurns()
            {
                var result = new decimal[windows.Count];
                var left = decimal.Ceiling(target);
                for (var i = 0; i < result.Length && left > 0; i++)
                {
                    result[i] = Math.Min(left, windows[i].Limit);
                    left -= result[i];
                }
                return result;
            }
        }

        private decimal[]? FiremakingRewardBurns(string itemId, decimal target,
            IReadOnlyList<(FiremakingPhase Phase, int Mask, long Limit)> windows)
        {
            if (target <= 0 || target > long.MaxValue)
                return null;

            // Firemaking recipes award a single row per product. A successful
            // roll awards a whole lot, optionally doubled, even on the last dose.
            var payouts = new (DiscreteRewardStoppingTime.Payout[] Rewards, long Limit)[windows.Count];
            var divisor = 0L;
            for (var i = 0; i < windows.Count; i++)
            {
                var (phase, _, limit) = windows[i];
                var products = phase.Products.Where(product => product.ItemId == itemId && product.Quantity > 0 &&
                    product.RawChance > 0).ToArray();
                if (products.Length > 1)
                    return null;
                if (products is not [var product])
                {
                    payouts[i] = ([], limit);
                    continue;
                }
                var rewards = new List<DiscreteRewardStoppingTime.Payout>(2);
                if (phase.Doubling < 1)
                    rewards.Add(new(product.Quantity, product.RawChance * (1 - phase.Doubling)));
                if (phase.Doubling > 0)
                    rewards.Add(new(2L * product.Quantity, product.RawChance * phase.Doubling));
                foreach (var reward in rewards)
                    divisor = Gcd(divisor, reward.Units);
                payouts[i] = (rewards.ToArray(), limit);
            }
            if (divisor == 0)
                return null;
            var need = (long)decimal.Ceiling(target / divisor);
            for (var i = 0; i < payouts.Length; i++)
                payouts[i] = (payouts[i].Rewards.Select(reward => reward with { Units = reward.Units / divisor }).ToArray(),
                    payouts[i].Limit);

            // For first-award objectives the only unfinished state is no award.
            // This remains exact even for very long windows.
            if (payouts.All(phase => phase.Rewards.All(reward => reward.Units >= need)) &&
                payouts[^1].Rewards.Length > 0)
            {
                var survival = 1d;
                var counts = new double[payouts.Length];
                for (var i = 0; i < counts.Length; i++)
                {
                    var chance = payouts[i].Rewards.Sum(reward => reward.Probability);
                    if (chance <= 0)
                    {
                        counts[i] = survival * payouts[i].Limit;
                        continue;
                    }
                    var completion = i == counts.Length - 1 || chance >= 1 ? 1 :
                        -double.ExpM1(payouts[i].Limit * double.LogP1(-chance));
                    counts[i] = survival * completion / chance;
                    survival *= 1 - completion;
                }
                return ToDecimal(counts);
            }

            if (DiscreteRewardStoppingTime.EstimatePhases(need, payouts, 160_000, cancellationToken)
                is { Approximate: false } exact)
                return ToDecimal(exact.Attempts);

            var stationary = payouts[0].Rewards;
            if (!payouts.All(phase => phase.Rewards.SequenceEqual(stationary)))
            {
                // Over-budget mixed distributions use a common lower reward
                // envelope. Do not rank the expected remainder as a real lot.
                if (payouts.Any(phase => phase.Rewards.Length == 0))
                    return null;
                stationary = [new(payouts.Min(phase => phase.Rewards[0].Units),
                    payouts.Min(phase => phase.Rewards.Sum(reward => reward.Probability)))];
            }
            if (DiscreteRewardStoppingTime.Estimate(need, stationary, token: cancellationToken) is not { } total)
                return null;
            var remaining = total.Ordinary.Upper;
            var covered = 0L;
            var prefix = new double[payouts.Length];
            for (var i = 0; i < prefix.Length - 1; i++)
            {
                covered = (long)Math.Min(long.MaxValue, (decimal)covered + payouts[i].Limit);
                var previous = total.Ordinary.Upper - remaining;
                var forecast = DiscreteRewardStoppingTime.Estimate(need, stationary, stationary, covered, token: cancellationToken);
                prefix[i] = Math.Clamp((forecast?.Boosted.Lower ?? 0) - previous, 0, remaining);
                remaining -= prefix[i];
            }
            prefix[^1] = remaining;
            return ToDecimal(prefix);

            static long Gcd(long left, long right)
            {
                while (right != 0)
                    (left, right) = (right, left % right);
                return left;
            }

            static decimal[]? ToDecimal(double[] counts) => counts.All(count => count is >= 0 and < (double)long.MaxValue)
                ? counts.Select(count => (decimal)count).ToArray() : null;
        }
    }
}
