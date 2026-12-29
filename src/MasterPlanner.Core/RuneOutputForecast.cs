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
    private static EffectiveArtisanRecipeStats WithoutRuneSupplies(EffectiveArtisanRecipeStats stats)
    {
        if ((stats.RuneSupply ?? stats.RuneToolSupply) is not { } supply)
            return stats;
        return stats with
        {
            Products = supply.OrdinaryProducts ?? (stats.Products is [{ } product] && product.ItemId == supply.OrdinaryProduct.ItemId
                ? [supply.OrdinaryProduct] : stats.Products),
            RawDoubling = stats.RawDoubling is { } chance
                ? Math.Max(0, chance - (stats.RuneSupply?.DoublingBonus ?? 0) - (stats.RuneToolSupply?.DoublingBonus ?? 0))
                : null,
            RuneSupply = null,
            RuneToolSupply = null
        };
    }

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

        private ProductionEstimate ApplyRuneTool(ProductionEstimate estimate, EffectiveArtisanRecipeStats assisted,
            EffectiveArtisanRecipeStats ordinary, RuneOutputSupply? potion, RuneOutputSupply? tool,
            string itemId, decimal target, ProductionTargetUnit unit)
        {
            if (estimate.ExpectedCrafts is not > 0 || estimate.ProductionDuration is null)
                return estimate;

            var attempts = (double)estimate.ExpectedCrafts.Value;
            var potionCoverage = Coverage(potion);
            var toolCoverage = Coverage(tool);
            if ((potionCoverage > 0 || toolCoverage > 0) && unit is
                (ProductionTargetUnit.Items or ProductionTargetUnit.SingleProductItems or ProductionTargetUnit.AggregateProductItems) &&
                ordinary.RawDoubling is { } baseChance && RuneOutputForecast.TargetUnits(target) is > 0 and var need)
            {
                var shared = Math.Min(potionCoverage, toolCoverage);
                var extra = Math.Max(potionCoverage, toolCoverage) - shared;
                var phases = new List<(DiscreteRewardStoppingTime.Payout[] Rewards, long Limit)>(3);
                if (shared > 0)
                    phases.Add((Rewards(assisted.Products, tool?.DoublingBonus ?? 0), shared));
                if (extra > 0)
                {
                    var active = toolCoverage > potionCoverage ? tool! : potion!;
                    IReadOnlyList<RecipeProduct>? products = active.BoostedProducts ?? (ordinary.Products is [{ } product]
                        ? [product with { Quantity = active.BoostedQuantity }] : ordinary.Products);
                    phases.Add((Rewards(products, active.DoublingBonus), extra));
                }
                phases.Add((Rewards(ordinary.Products, 0), long.MaxValue));
                if (phases.All(phase => phase.Rewards.Length > 0) &&
                    DiscreteRewardStoppingTime.EstimatePhases(need, phases, 160_000, cancellationToken) is { } forecast)
                    attempts = forecast.Attempts.Sum();

                DiscreteRewardStoppingTime.Payout[] Rewards(IReadOnlyList<RecipeProduct>? products, double extraChance)
                {
                    var chance = request.ExcludesDoubling ? 0 : Math.Clamp(baseChance + extraChance, 0, 1);
                    if (unit == ProductionTargetUnit.AggregateProductItems && products is { Count: > 1 })
                        return RuneOutputForecast.PackPayouts(products, chance);
                    if (products?.Where(product => product.ItemId == itemId).ToArray() is not
                        [{ RawChance: > 0 and <= 1, Quantity: > 0 } product])
                        return [];
                    return [new(product.Quantity, product.RawChance * (1 - chance)),
                        new(2L * product.Quantity, product.RawChance * chance)];
                }
            }

            if (potion is not null)
                ReserveRuneSupply(potion, (long)Math.Ceiling(attempts));
            if (tool is not null)
                ReserveRuneSupply(tool, (long)Math.Ceiling(attempts));
            return estimate with { CraftsRequired = (long)Math.Ceiling(attempts), ExpectedCrafts = (decimal)attempts,
                ProductionDuration = SingleRecipeCalculator.Duration(assisted, itemId, (decimal)attempts, false, []) };

            long Coverage(RuneOutputSupply? supply)
            {
                if (supply is null)
                    return 0;
                var remaining = _allocations.EquippedSupplies.GetValueOrDefault(supply.Id, supply.Quantity);
                if (remaining <= 0)
                    return 0;
                return !supply.ConsumesOnRecipe || supply.Preservation == 1 ? long.MaxValue :
                    (long)Math.Min(long.MaxValue / 2d,
                        DiscreteRewardStoppingTime.ExpectedActionsBeforeDepletion(remaining, supply.Preservation));
            }
        }

        private IEnumerable<ProductionChainNode> EquippedRuneSupplyRows(
            IReadOnlyDictionary<string, long> opening, RuneOutputSupply? potion, RuneOutputSupply? tool)
        {
            foreach (var supply in new[] { potion, tool })
            {
                if (supply is null)
                    continue;
                var available = opening.GetValueOrDefault(supply.Id, supply.Quantity);
                var reserved = available - _allocations.EquippedSupplies.GetValueOrDefault(supply.Id, available);
                if (reserved > 0)
                    yield return EquippedMaterial(supply.Id, available, reserved);
            }
        }

        private IEnumerable<ProductionChainNode> EquippedArtisanRows(EffectiveArtisanRecipeStats stats,
            IReadOnlyDictionary<string, long> opening)
        {
            foreach (var row in EquippedRuneSupplyRows(opening, stats.RuneSupply, stats.RuneToolSupply))
                yield return row;
            if (stats.SmithingSupply is { } potion && ByRemaining(potion.Id, potion.Quantity) is { } potionRow)
                yield return potionRow;
            if (stats.SmithingScarstone is { } tool && ByRemaining(tool.SupplyId, tool.Quantity) is { } toolRow)
                yield return toolRow;
            if (stats.HerbloreSupply is { } brew && ByRemaining(brew.Id, brew.Quantity) is { } brewRow)
                yield return brewRow;
            if (stats.HerbloreCatalyst is { } catalyst && ByRemaining(catalyst.Id, catalyst.Quantity) is { } catalystRow)
                yield return catalystRow;
            foreach (var charge in stats.FiremakingSupply?.Charges ?? [])
            {
                var previous = opening.GetValueOrDefault(charge.ItemId);
                var reserved = _allocations.EquippedSupplies.GetValueOrDefault(charge.ItemId) - previous;
                if (reserved > 0)
                    yield return EquippedMaterial(charge.ItemId, Math.Max(0, charge.Quantity - previous), reserved);
            }

            ProductionChainNode? ByRemaining(string id, long stock)
            {
                var available = opening.GetValueOrDefault(id, stock);
                var reserved = available - _allocations.EquippedSupplies.GetValueOrDefault(id, available);
                return reserved > 0 ? EquippedMaterial(id, available, reserved) : null;
            }
        }

        private static ProductionChainNode EquippedMaterial(string id, long available, long reserved) =>
            new(ProductionMaterialKind.Item, id, reserved, reserved, 0, 0, 0,
                null, 0, [], TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero, [], [])
            { AvailableStock = available, EquippedConsumable = true };

        private void ReserveRuneSupply(RuneOutputSupply supply, long attempts)
        {
            var remaining = _allocations.EquippedSupplies.GetValueOrDefault(supply.Id, supply.Quantity);
            // Reserve up to one equipped dose per action across dependency branches.
            var spent = !supply.ConsumesOnRecipe || supply.Preservation == 1 ? 0 : Math.Min(remaining, attempts);
            _allocations = _allocations with { EquippedSupplies = _allocations.EquippedSupplies.SetItem(supply.Id, remaining - spent) };
        }
    }
}
