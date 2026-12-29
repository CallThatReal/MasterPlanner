// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;

namespace MasterPlanner.Core;

public sealed record HerbloreConsumablePhase(string ItemId, long OpeningCharges, decimal AssistedTicks, long EstimatedChargesUsed);

public static partial class ProductionChainCalculator
{
    internal static EffectiveArtisanRecipeStats WithoutHerbloreSupply(EffectiveArtisanRecipeStats stats)
    {
        if (stats.Herblore is not { } brewing)
            return stats;
        if (stats.HerbloreSupply is { } supply)
            stats = stats with
            {
                Products = [supply.OrdinaryProduct],
                RawDoubling = supply.OrdinaryDoubling,
                Herblore = brewing with { RawPreparingInterval = supply.OrdinaryPreparingInterval },
                HerbloreSupply = null
            };
        if (stats.HerbloreCatalyst is not { } catalyst)
            return stats;
        return stats with
        {
            RawDoubling = stats.RawDoubling is { } doubling ? Math.Clamp(doubling - catalyst.DoublingBonus, 0, 1) : null,
            RawPreservation = stats.RawPreservation is { } preservation ? Math.Clamp(preservation - catalyst.IngredientPreservationBonus, 0, 1) : null,
            Herblore = stats.Herblore! with
            {
                RawHeatingInterval = catalyst.OrdinaryHeatingInterval,
                RawStirringInterval = catalyst.OrdinaryStirringInterval
            },
            HerbloreCatalyst = null
        };
    }

    private static IReadOnlyList<ProductionMaterialEstimate>? CatalystPreservationMaterials(
        EffectiveArtisanRecipeStats ordinary, HerbloreCatalystSupply catalyst, long quantity, long ticks,
        IReadOnlyList<ProductionMaterialEstimate>? materials, double? risk) =>
        CraftingPreservationMaterials(ordinary with { Steps = 1 },
            new(catalyst.Id, quantity, catalyst.Preservation, 0, MaterialPreservationBonus: catalyst.IngredientPreservationBonus),
            quantity + 1, ticks, materials, risk);

    private sealed partial class Scenario
    {
        private (decimal Ticks, HerbloreConsumablePhase Phase, TimeSpan? Duration) HerblorePhase(EffectiveArtisanRecipeStats stats,
            decimal ordinaryTicks, decimal target, bool fixedCount)
        {
            if (stats.HerbloreCatalyst is { } catalyst)
                return HerbloreCatalystPhase(stats, catalyst, ordinaryTicks, target, fixedCount);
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

        private (decimal Ticks, HerbloreConsumablePhase Phase, TimeSpan? Duration) HerbloreCatalystPhase(
            EffectiveArtisanRecipeStats stats, HerbloreCatalystSupply catalyst, decimal ordinaryTicks, decimal target, bool fixedCount)
        {
            var brew = stats.Herblore!;
            var ordinary = WithoutHerbloreSupply(stats);
            var potion = stats.HerbloreSupply;
            var potionCharges = potion is null ? 0 : _allocations.EquippedSupplies.GetValueOrDefault(potion.Id, potion.Quantity);
            var catalystCharges = _allocations.EquippedSupplies.GetValueOrDefault(catalyst.Id, catalyst.Quantity);
            var potionSpend = 1 - (potion?.Preservation ?? 0);
            var catalystSpend = catalyst.TriggerChance * (1 - catalyst.Preservation);
            var potionCoverage = Coverage(potionCharges, potionSpend);
            var catalystCoverage = Coverage(catalystCharges, catalystSpend);
            var ticks = ordinaryTicks;

            if (!fixedCount && RuneOutputForecast.TargetUnits(target) is > 0 and var need &&
                ordinary.Products is [{ Quantity: > 0 } baseProduct] && stats.Products is [{ Quantity: > 0 } boosted] &&
                (potionCoverage > 0 && (boosted.Quantity != baseProduct.Quantity || stats.RawDoubling != potion?.OrdinaryDoubling) ||
                 catalystCoverage > 0 && catalyst.DoublingBonus > 0))
            {
                var baseChance = ordinary.RawDoubling.GetValueOrDefault();
                var potionBonus = (potion?.OrdinaryDoubling is { } chance
                    ? stats.RawDoubling.GetValueOrDefault() - chance : 0);
                var shared = Math.Min(potionCoverage, catalystCoverage);
                var extra = Math.Max(potionCoverage, catalystCoverage) - shared;
                var phases = new List<(DiscreteRewardStoppingTime.Payout[] Rewards, long Limit)>(3);
                if (shared > 0)
                    phases.Add((Rewards(boosted.Quantity, baseChance + potionBonus + catalyst.DoublingBonus), shared));
                if (extra > 0)
                    phases.Add(potionCoverage > catalystCoverage
                        ? (Rewards(boosted.Quantity, baseChance + potionBonus), extra)
                        : (Rewards(baseProduct.Quantity, baseChance + catalyst.DoublingBonus), extra));
                phases.Add((Rewards(baseProduct.Quantity, baseChance), long.MaxValue));
                if (DiscreteRewardStoppingTime.EstimatePhases(need, phases, 160_000, cancellationToken) is { } forecast)
                    ticks = (decimal)System.Linq.Enumerable.Sum(forecast.Attempts);
            }

            var potionTicks = Math.Min(ticks, potionCoverage);
            var catalystTicks = Math.Min(ticks, catalystCoverage);
            var potionUses = Spent(potionCharges, potionTicks, potionSpend);
            var catalystUses = Spent(catalystCharges, catalystTicks, catalystSpend);
            var phase = potion is null ? new HerbloreConsumablePhase(catalyst.Id, catalystCharges, catalystTicks, catalystUses)
                : new(potion.Id, potionCharges, potionTicks, potionUses);
            if (brew is not { BottlesPerBatch: > 0 and var batchSize, RawBottlingInterval: { } bottling,
                RawPreparingInterval: { } preparing, RawHeatingInterval: { } heating, RawStirringInterval: { } stirring })
                return (ticks, phase, null);

            var batches = (double)decimal.Ceiling(ticks / batchSize);
            var potionBatches = (double)decimal.Ceiling(potionTicks / batchSize);
            var catalystBatches = (double)decimal.Ceiling(catalystTicks / batchSize);
            var milliseconds = (double)ticks * bottling +
                potionBatches * preparing + (batches - potionBatches) * (potion?.OrdinaryPreparingInterval ?? preparing) +
                catalystBatches * (heating + stirring) +
                (batches - catalystBatches) * (catalyst.OrdinaryHeatingInterval + catalyst.OrdinaryStirringInterval);
            if (!(milliseconds >= 0 && milliseconds < TimeSpan.MaxValue.TotalMilliseconds))
                return (ticks, phase, null);
            _allocations = _allocations with
            {
                EquippedSupplies = _allocations.EquippedSupplies.SetItem(catalyst.Id, catalystCharges - catalystUses)
            };
            return (ticks, phase, TimeSpan.FromMilliseconds(milliseconds));

            DiscreteRewardStoppingTime.Payout[] Rewards(int lot, double chance)
            {
                chance = request.ExcludesDoubling ? 0 : Math.Clamp(chance, 0, 1);
                return [new(lot, 1 - chance), new(2L * lot, chance)];
            }
            static long Coverage(long charges, double spend) => charges <= 0 ? 0 : spend == 0 ? long.MaxValue :
                (long)Math.Min(long.MaxValue / 2d, Math.Ceiling(charges / spend));
            static long Spent(long charges, decimal ticks, double spend) =>
                (long)Math.Min(charges, decimal.Ceiling(ticks * (decimal)spend));
        }

        private void SpendHerbloreSupply(HerblorePotionSupply supply, long spent)
        {
            var opening = _allocations.EquippedSupplies.GetValueOrDefault(supply.Id, supply.Quantity);
            _allocations = _allocations with { EquippedSupplies = _allocations.EquippedSupplies.SetItem(supply.Id, opening - spent) };
        }
    }
}
