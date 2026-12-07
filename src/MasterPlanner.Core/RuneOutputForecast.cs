// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;

namespace MasterPlanner.Core;

internal static class RuneOutputForecast
{
    internal static long TargetUnits(decimal target) =>
        target is > 0 and <= long.MaxValue ? (long)decimal.Ceiling(target) : 0;

    internal static DiscreteRewardStoppingTime.Payout[] PackPayouts(IReadOnlyList<RecipeProduct>? products, double? doubling)
    {
        if (products is not { Count: > 1 and <= 4 } || doubling is not (>= 0 and <= 1) ||
            products.Any(product => product.Quantity <= 0 || product.RawChance is not (> 0 and <= 1)))
            return [];
        var distribution = new Dictionary<long, double> { [0] = 1 };
        foreach (var product in products)
        {
            var next = new Dictionary<long, double>();
            var chance = product.RawChance;
            foreach (var (quantity, probability) in distribution)
            {
                Add(quantity, probability * (1 - chance));
                Add(quantity + product.Quantity, probability * chance * (1 - doubling.Value));
                Add(quantity + 2L * product.Quantity, probability * chance * doubling.Value);
            }
            distribution = next;
            void Add(long quantity, double probability)
            {
                if (probability > 0)
                    next[quantity] = next.GetValueOrDefault(quantity) + probability;
            }
        }
        return distribution.Where(entry => entry.Key > 0).OrderBy(entry => entry.Key)
            .Select(entry => new DiscreteRewardStoppingTime.Payout(entry.Key, entry.Value)).ToArray();
    }
}

public static partial class ProductionChainCalculator
{
    private sealed partial class Scenario
    {
        private ProductionEstimate ApplyRuneSupply(ProductionEstimate estimate, EffectiveArtisanRecipeStats assisted,
            RuneOutputSupply supply, string itemId, decimal target, ProductionTargetUnit unit, out string? note)
        {
            note = null;
            var remaining = _allocations.EquippedSupplies.GetValueOrDefault(supply.Id, supply.Quantity);
            if (remaining <= 0 || estimate.ExpectedCrafts is not > 0 || estimate.ProductionDuration is null)
                return estimate;
            var attempts = (double)estimate.ExpectedCrafts.Value;
            var approximate = false;
            if (unit is ProductionTargetUnit.Items or ProductionTargetUnit.SingleProductItems &&
                assisted.Products is [var boosted] && boosted.ItemId == itemId &&
                assisted.RawDoubling is >= 0 and <= 1 and var doubling)
            {
                var need = RuneOutputForecast.TargetUnits(target);
                var ordinary = supply.OrdinaryProduct.Quantity;
                if (need > 0 && need * ((double)remaining + 1) <= 65_536)
                {
                    // CreateRecipe fires after rewards. The spend that empties the slot
                    // therefore still awards the boosted lot, including its doubling roll.
                    var prior = new double[need + 1];
                    var current = new double[need + 1];
                    for (var resource = 1; resource <= need; resource++)
                        prior[resource] = DiscreteRewardStoppingTime.FixedLots(Math.Ceiling(resource / (double)ordinary), 1, doubling);
                    for (var dose = 0L; dose < remaining; dose++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        for (var resource = 1; resource <= need; resource++)
                        {
                            var single = Math.Max(0, resource - boosted.Quantity);
                            var doubled = (int)Math.Max(0, resource - 2L * boosted.Quantity);
                            current[resource] = 1 + (1 - doubling) * Mix(single) + doubling * Mix(doubled);
                            double Mix(int index) => supply.Preservation * current[index] + (1 - supply.Preservation) * prior[index];
                        }
                        (prior, current) = (current, prior);
                    }
                    attempts = prior[need];
                }
                else if (need > 0)
                {
                    var coverage = DiscreteRewardStoppingTime.ExpectedActionsBeforeDepletion(remaining, supply.Preservation);
                    var slots = (long)Math.Min(Math.Ceiling(need / (double)boosted.Quantity), coverage);
                    var forecast = DiscreteRewardStoppingTime.Estimate(need, Payouts(ordinary), Payouts(boosted.Quantity), slots,
                        token: cancellationToken);
                    if (forecast is { } route)
                        attempts = route.Boosted.Midpoint + route.Ordinary.Midpoint;
                    approximate = true;
                }
                DiscreteRewardStoppingTime.Payout[] Payouts(int lot) => [new(lot, 1 - doubling), new(2L * lot, doubling)];
            }
            ReserveRuneSupply(supply, (long)Math.Ceiling(attempts));
            note = "Equipped Runecrafting potion boosts output through the final dose. Material budgets use the ordinary output rate.";
            if (approximate)
                note += " Depletion timing uses expected dose coverage.";
            return estimate with { CraftsRequired = (long)Math.Ceiling(attempts), ExpectedCrafts = (decimal)attempts,
                ProductionDuration = SingleRecipeCalculator.Duration(assisted, itemId, (decimal)attempts, false, []) };
        }

        private void ReserveRuneSupply(RuneOutputSupply supply, long attempts)
        {
            var remaining = _allocations.EquippedSupplies.GetValueOrDefault(supply.Id, supply.Quantity);
            // Reserve up to one equipped dose per action across dependency branches.
            var spent = supply.Preservation == 1 ? 0 : Math.Min(remaining, attempts);
            _allocations = _allocations with { EquippedSupplies = _allocations.EquippedSupplies.SetItem(supply.Id, remaining - spent) };
        }
    }
}
