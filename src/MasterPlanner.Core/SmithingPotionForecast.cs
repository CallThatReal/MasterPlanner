// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;

namespace MasterPlanner.Core;

public static partial class ProductionChainCalculator
{
    private static EffectiveArtisanRecipeStats WithoutSmithingSupply(EffectiveArtisanRecipeStats stats, SmithingStepSupply supply) =>
        stats with
        {
            SmithingSupply = null,
            RawStepSkipping = RemoveBonus(stats.RawStepSkipping, supply.SkipBonus),
            RawDoubling = RemoveBonus(stats.RawDoubling, supply.DoublingBonus),
            RawPreservation = RemoveBonus(stats.RawPreservation, supply.MaterialPreservationBonus)
        };

    private static double? RemoveBonus(double? chance, double bonus) =>
        bonus > 0 && chance is >= 0 and <= 1 and var value ? Math.Max(0, value - bonus) : chance;

    private static TimeSpan? SmithingDuration(double interval, double ticks)
    {
        var elapsed = Math.Ceiling(interval * ticks * TimeSpan.TicksPerMillisecond);
        return elapsed is >= 0 and < long.MaxValue ? TimeSpan.FromTicks((long)elapsed) : null;
    }

    private static (double Ticks, long DosesUsed, bool Approximate) ForecastSmithingSteps(int steps, double assisted,
        double ordinary, double crafts, long quantity, double preservation)
    {
        var ordinaryTicks = DiscreteRewardStoppingTime.FixedLots((double)steps, 1, ordinary);
        if (quantity <= 0 || crafts <= 0)
            return (crafts * ordinaryTicks, 0, false);

        var assistedTicks = DiscreteRewardStoppingTime.FixedLots((double)steps, 1, assisted);
        if (preservation == 1 || quantity >= Math.Ceiling(crafts) * steps)
            return (crafts * assistedTicks, Reserve(crafts * assistedTicks * (1 - preservation)), false);

        const int workLimit = 65_536;
        if (Math.Ceiling(crafts) * steps * ((double)quantity + 1) > workLimit)
        {
            var coverage = DiscreteRewardStoppingTime.ExpectedActionsBeforeDepletion(quantity, preservation);
            var boostedCrafts = Math.Min(crafts, coverage / assistedTicks);
            return (boostedCrafts * assistedTicks + (crafts - boostedCrafts) * ordinaryTicks,
                Reserve(boostedCrafts * assistedTicks * (1 - preservation)), true);
        }

        // A tick rolls skipping before the native dose check. Even the tick that spends
        // the last dose retains the assisted chance, including a possible skipped step.
        var before = new (double Ticks, double Spent)[quantity + 1];
        var previous = new (double Ticks, double Spent)[quantity + 1];
        var current = new (double Ticks, double Spent)[quantity + 1];
        var whole = (int)Math.Floor(crafts) * steps;
        var end = (int)Math.Ceiling(crafts) * steps;
        var fraction = crafts - Math.Floor(crafts);
        var lower = (Ticks: 0d, Spent: 0d);
        var spend = 1 - preservation;
        for (var remaining = 1; remaining <= end; remaining++)
        {
            var canSkip = (remaining - 1) % steps != 0;
            current[0] = (1 + Mix(previous[0], before[0], canSkip ? ordinary : 0).Ticks, 0);
            for (var doses = 1; doses < current.Length; doses++)
            {
                var withoutSpend = Mix(previous[doses], before[doses], canSkip ? assisted : 0);
                var withSpend = Mix(previous[doses - 1], before[doses - 1], canSkip ? assisted : 0);
                var next = Mix(withoutSpend, withSpend, spend);
                current[doses] = (1 + next.Ticks, spend + next.Spent);
            }
            if (remaining == whole)
                lower = current[^1];
            (before, previous, current) = (previous, current, before);
        }
        var result = Mix(lower, previous[^1], fraction);
        return (result.Ticks, Reserve(result.Spent), false);

        long Reserve(double spent) => (long)Math.Min(quantity, Math.Ceiling(Math.Max(0, spent - 1e-9)));
        static (double Ticks, double Spent) Mix((double Ticks, double Spent) first, (double Ticks, double Spent) second,
            double chance) => (first.Ticks + chance * (second.Ticks - first.Ticks),
                first.Spent + chance * (second.Spent - first.Spent));
    }

    private sealed partial class Scenario
    {
        private ProductionEstimate ApplySmithingPotion(ProductionEstimate estimate, EffectiveArtisanRecipeStats assisted,
            EffectiveArtisanRecipeStats ordinary, SmithingStepSupply supply, string itemId, decimal target,
            ProductionTargetUnit unit, bool isObjective, bool sacrificed, out string? note)
        {
            note = null;
            if (estimate.ExpectedCrafts is not > 0 || estimate.ProductionDuration is null ||
                assisted is not { Steps: > 0 and var steps, RawInterval: >= 0 and var interval } ||
                !double.IsFinite(interval))
                return estimate;
            var quantity = _allocations.EquippedSupplies.GetValueOrDefault(supply.Id, supply.Quantity);
            if (quantity <= 0)
                return estimate;
            var crafts = (double)estimate.ExpectedCrafts.Value;
            var boosted = steps == 1 ? 0 : assisted.RawStepSkipping.GetValueOrDefault();
            var unboosted = steps == 1 ? 0 : ordinary.RawStepSkipping.GetValueOrDefault();

            if (!sacrificed && (isObjective || !UsesConfidence) && supply.DoublingBonus > 0 &&
                unit is ProductionTargetUnit.Items or ProductionTargetUnit.SingleProductItems &&
                !SingleRecipeCalculator.HasMultipleOutputs(assisted.Products) &&
                assisted.RawDoubling is >= 0 and <= 1 and var doubleWith && ordinary.RawDoubling is >= 0 and <= 1 and var doubleWithout &&
                assisted.Products?.Where(product => product.ItemId == itemId && product.Quantity > 0 && product.RawChance != 0).ToArray()
                    is [{ RawChance: > 0 and <= 1 } product] &&
                decimal.Ceiling(target / product.Quantity) is > 0 and <= long.MaxValue and var lots)
            {
                // On completion the native StepPerformed consumption fires before preservation and reward rolls.
                var projected = steps == 1 ? SingleStepRewardTime((long)lots, quantity, supply.Preservation,
                    product.RawChance, doubleWith, doubleWithout) : null;
                if (projected is null)
                {
                    // A guaranteed prefix uses only whole crafts that cannot spend the final dose.
                    var coverage = supply.Preservation == 1 ? long.MaxValue : (quantity - 1) / steps;
                    var payout = DiscreteRewardStoppingTime.Estimate((long)lots,
                        Payouts(doubleWithout), Payouts(doubleWith), coverage, token: cancellationToken);
                    if (payout is { } forecast)
                        projected = forecast.Boosted.Midpoint + forecast.Ordinary.Midpoint;
                }
                if (projected is > 0 and < long.MaxValue and var attempts)
                {
                    crafts = attempts;
                    estimate = estimate with { CraftsRequired = (long)Math.Ceiling(crafts), ExpectedCrafts = (decimal)crafts };
                }
                DiscreteRewardStoppingTime.Payout[] Payouts(double doubling) =>
                    [new(1, product.RawChance * (1 - doubling)), new(2, product.RawChance * doubling)];
            }

            var stepsForecast = ForecastSmithingSteps(steps, boosted, unboosted, crafts, quantity, supply.Preservation);
            _allocations = _allocations with
            {
                EquippedSupplies = _allocations.EquippedSupplies.SetItem(supply.Id, quantity - stepsForecast.DosesUsed)
            };
            note = "Smithing timing uses equipped potion doses, then continues without the potion.";
            if (stepsForecast.Approximate)
                note += " Depletion timing uses expected dose coverage.";
            if (supply.DoublingBonus > 0 || supply.MaterialPreservationBonus > 0)
                note += " Material budgets use post-depletion rates for potion bonuses to output or material preservation.";
            return estimate with { ProductionDuration = SmithingDuration(interval, stepsForecast.Ticks) };
        }

        private double? SingleStepRewardTime(long lots, long quantity, double preservation, double chance,
            double boosted, double ordinary)
        {
            if (preservation is 0 or 1 || lots * ((double)quantity + 1) > 65_536)
                return null;

            var before = new double[quantity + 1];
            var previous = new double[quantity + 1];
            var current = new double[quantity + 1];
            var spend = 1 - preservation;
            var fail = 1 - chance;
            for (var remaining = 1; remaining <= lots; remaining++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                current[0] = DiscreteRewardStoppingTime.FixedLots((double)remaining, chance, ordinary);
                for (var doses = 1; doses < current.Length; doses++)
                {
                    var afterSpend = doses == 1 ? ordinary : boosted;
                    var preservedReward = chance * (previous[doses] * (1 - boosted) + before[doses] * boosted);
                    var spentReward = chance * (previous[doses - 1] * (1 - afterSpend) + before[doses - 1] * afterSpend);
                    current[doses] = (1 + preservation * preservedReward + spend * (spentReward + fail * current[doses - 1])) /
                        (1 - preservation * fail);
                }
                (before, previous, current) = (previous, current, before);
            }
            return previous[^1];
        }
    }
}
