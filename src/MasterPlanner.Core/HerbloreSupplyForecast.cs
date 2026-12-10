// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;

namespace MasterPlanner.Core;

public sealed record HerbloreConsumablePhase(string ItemId, long OpeningCharges, decimal AssistedTicks, long EstimatedChargesUsed);

public static partial class ProductionChainCalculator
{
    internal static EffectiveArtisanRecipeStats WithoutHerbloreSupply(EffectiveArtisanRecipeStats stats) =>
        stats.HerbloreSupply is not { } supply || stats.Herblore is not { } brewing ? stats : stats with
        {
            Products = [supply.OrdinaryProduct],
            RawDoubling = supply.OrdinaryDoubling,
            Herblore = brewing with { RawPreparingInterval = supply.OrdinaryPreparingInterval },
            HerbloreSupply = null
        };

    private sealed partial class Scenario
    {
        private (decimal Ticks, HerbloreConsumablePhase Phase, TimeSpan? Duration) HerblorePhase(EffectiveArtisanRecipeStats stats,
            decimal ordinaryTicks, decimal target, bool fixedCount)
        {
            var supply = stats.HerbloreSupply!;
            var brew = stats.Herblore!;
            var charges = _allocations.EquippedSupplies.GetValueOrDefault(supply.Id, supply.Quantity);
            var coverage = charges <= 0 ? 0m : supply.Preservation == 1 ? decimal.MaxValue :
                decimal.Ceiling(charges / (1m - (decimal)supply.Preservation));
            var ticks = ordinaryTicks;
            var boosted = Math.Min(ticks, coverage);
            if (!fixedCount && stats.Products is [{ Quantity: > 0 } product])
            {
                var ordinary = supply.OrdinaryProduct.Quantity * (1 + (decimal)supply.OrdinaryDoubling);
                var assisted = product.Quantity * (1 + (decimal)stats.RawDoubling.GetValueOrDefault());
                if (assisted > ordinary && ordinary > 0)
                {
                    boosted = Math.Min(coverage, DiscreteRewardStoppingTime.FixedLots(
                        decimal.Ceiling(target / product.Quantity), 1, (decimal)stats.RawDoubling.GetValueOrDefault()));
                    ticks = boosted + (boosted == coverage
                        ? DiscreteRewardStoppingTime.FixedLots(decimal.Ceiling(Math.Max(0, target - boosted * assisted) /
                            supply.OrdinaryProduct.Quantity), 1, (decimal)supply.OrdinaryDoubling)
                        : 0);
                }
            }
            if (brew.BottlesPerBatch is not (> 0 and var size) || brew.RawBottlingInterval is not { } bottling ||
                brew.RawHeatingInterval is not { } heating || brew.RawStirringInterval is not { } stirring ||
                brew.RawPreparingInterval is not { } preparing)
                return (ticks, new(supply.Id, charges, boosted, 0), null);
            var batches = decimal.Ceiling(ticks / size);
            var assistedBatches = Math.Min(batches, decimal.Ceiling(boosted / size));
            var milliseconds = (double)ticks * bottling + (double)batches * (heating + stirring) +
                (double)assistedBatches * preparing + (double)(batches - assistedBatches) * supply.OrdinaryPreparingInterval;
            var spent = (long)Math.Min(charges, decimal.Ceiling(boosted * (1 - (decimal)supply.Preservation)));
            return (ticks, new(supply.Id, charges, boosted, spent), milliseconds is >= 0 && milliseconds < TimeSpan.MaxValue.TotalMilliseconds
                ? TimeSpan.FromMilliseconds(milliseconds) : (TimeSpan?)null);
        }

        private void SpendHerbloreSupply(HerblorePotionSupply supply, long spent)
        {
            var opening = _allocations.EquippedSupplies.GetValueOrDefault(supply.Id, supply.Quantity);
            _allocations = _allocations with { EquippedSupplies = _allocations.EquippedSupplies.SetItem(supply.Id, opening - spent) };
        }
    }
}
