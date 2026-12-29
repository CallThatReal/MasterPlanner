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
            Products = supply.OrdinaryProduct is { } ordinary ? [ordinary] : stats.Products,
            RawStepSkipping = RemoveBonus(stats.RawStepSkipping, supply.SkipBonus),
            RawDoubling = RemoveBonus(stats.RawDoubling, supply.DoublingBonus),
            RawPreservation = RemoveBonus(stats.RawPreservation, supply.MaterialPreservationBonus)
        };

    private static double? RemoveBonus(double? chance, double bonus) =>
        bonus > 0 && chance is >= 0 and < double.PositiveInfinity and var value ? Math.Max(0, value - bonus) : chance;

    private static TimeSpan? SmithingDuration(double interval, double ticks)
    {
        var elapsed = Math.Ceiling(interval * ticks * TimeSpan.TicksPerMillisecond);
        return elapsed is >= 0 and < long.MaxValue ? TimeSpan.FromTicks((long)elapsed) : null;
    }

    private static (double Ticks, long DosesUsed, bool Approximate) ForecastSmithingSteps(int steps, double assisted,
        double ordinary, double crafts, long quantity, double preservation)
    {
        assisted = Math.Clamp(assisted, 0, 1);
        ordinary = Math.Clamp(ordinary, 0, 1);
        var ordinaryTicks = DiscreteRewardStoppingTime.FixedLots((double)steps, 1, ordinary);
        if (quantity <= 0 || crafts <= 0)
            return (crafts * ordinaryTicks, 0, false);

        var assistedTicks = DiscreteRewardStoppingTime.FixedLots((double)steps, 1, assisted);
        if (preservation == 1 || quantity >= Math.Ceiling(crafts) * steps)
            return (crafts * assistedTicks, Reserve(crafts * assistedTicks * (1 - preservation)), false);

        const int workLimit = 65_536;
        if (Math.Ceiling(crafts) * steps * ((double)quantity + 1) > workLimit)
        {
            var coverage = ScarstoneCoverage(crafts * assistedTicks, quantity, preservation);
            var boostedCrafts = Math.Min(crafts, coverage.Active / assistedTicks);
            return (boostedCrafts * assistedTicks + (crafts - boostedCrafts) * ordinaryTicks,
                coverage.Spent, true);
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
        private ProductionEstimate ApplyFletchingOutput(ProductionEstimate estimate, EffectiveArtisanRecipeStats assisted,
            EffectiveArtisanRecipeStats ordinary, SmithingStepSupply? potion, SmithingScarstoneSupply? tool,
            string itemId, decimal target, ProductionTargetUnit unit)
        {
            if (unit is not (ProductionTargetUnit.Items or ProductionTargetUnit.SingleProductItems) ||
                estimate.ExpectedCrafts is not > 0 || assisted.Steps is not (> 0 and var steps) ||
                ordinary.Products is not [{ RawChance: 1, Quantity: > 0 } product] || product.ItemId != itemId ||
                assisted.Products is not [{ RawChance: 1 } boosted] ||
                ordinary.RawDoubling is not (>= 0 and <= 1 and var doubling) ||
                decimal.Ceiling(target) is not (> 0 and <= long.MaxValue and var units))
                return estimate;

            var doses = potion is null ? 0 : _allocations.EquippedSupplies.GetValueOrDefault(potion.Id, potion.Quantity);
            var tools = tool is null ? 0 : _allocations.EquippedSupplies.GetValueOrDefault(tool.SupplyId, tool.Quantity);
            // The performed-step charge expires before the completing reward.
            // An XP-triggered Carver remains active for the reward on its final charge.
            var potionPrefix = potion?.OrdinaryProduct is null || doses <= 0 ? 0 :
                !potion.ConsumesOnRecipe || potion.Preservation == 1 ? long.MaxValue : (doses - 1) / steps;
            var toolPrefix = tools <= 0 ? 0 : tool!.EffectivePreservation == 1 ? long.MaxValue : tools;
            if (request.ExcludesDoubling) { doubling = 0; toolPrefix = 0; }
            var shared = Math.Min(potionPrefix, toolPrefix);
            var separate = Math.Max(potionPrefix, toolPrefix) - shared;
            var boostedDoubling = Math.Min(1, doubling + (tool?.DoublingBonus ?? 0));
            var phases = new List<(DiscreteRewardStoppingTime.Payout[] Rewards, long Limit)>(3);
            if (shared > 0)
                phases.Add((Payout(boosted.Quantity, boostedDoubling), shared));
            if (separate > 0)
                phases.Add((potionPrefix > toolPrefix ? Payout(boosted.Quantity, doubling) :
                    Payout(product.Quantity, boostedDoubling), separate));
            if (phases.Count == 0)
                return estimate;
            if (phases[^1].Limit != long.MaxValue)
                phases.Add((Payout(product.Quantity, doubling), long.MaxValue));
            var forecast = DiscreteRewardStoppingTime.EstimatePhases((long)units, phases, 160_000, cancellationToken);
            if (forecast is not { } result || result.Attempts.Sum() is not (> 0 and < long.MaxValue and var attempts) ||
                (decimal)attempts >= estimate.ExpectedCrafts)
                return estimate;
            return estimate with { ExpectedCrafts = (decimal)attempts, CraftsRequired = (long)Math.Ceiling(attempts) };

            static DiscreteRewardStoppingTime.Payout[] Payout(int lot, double chance) =>
                [new(lot, 1 - chance), new(2L * lot, chance)];
        }

        private sealed record CoveredArtisanReward(ProductionEstimate Estimate, SmithingStepSupply? Potion,
            SmithingScarstoneSupply? Tool, long PotionSteps, long ToolCrafts, IReadOnlyList<RewardClaim>? Claims = null)
        {
            public bool HasCoverage(Allocations ledger) =>
                (Claims?.All(claim => claim.Available(ledger) >= claim.Charges) ?? true) &&
                (Potion is not { } potion || ledger.EquippedSupplies.GetValueOrDefault(potion.Id, potion.Quantity) >= PotionSteps) &&
                (Tool is not { } tool || ledger.EquippedSupplies.GetValueOrDefault(tool.SupplyId, tool.Quantity) >= ToolCrafts);
        }

        private CoveredArtisanReward? FiniteArtisanReward(Recipe recipe, string itemId, decimal shortage,
            EffectiveArtisanRecipeStats ordinary, EffectiveArtisanRecipeStats assisted, ProductionTargetUnit unit,
            double risk, bool usesBase, bool prepaid)
        {
            if (!UsesConfidence || request.ExcludesDoubling || usesBase || recipe.IsLocked ||
                recipe.Definition?.SkillId is not ("MelvorBase:Smithing" or "MelvorBase:Crafting") ||
                unit is not (ProductionTargetUnit.Items or ProductionTargetUnit.SingleProductItems) || assisted.Steps is not (> 0 and var steps) ||
                ordinary.Products is not [{ RawChance: 1, Quantity: > 0 } product] || product.ItemId != itemId ||
                assisted.Products is not [{ } boosted] || product != boosted ||
                ordinary.RawDoubling is not (>= 0 and < 1 and var baseline))
                return null;
            var potion = assisted.SmithingSupply is { DoublingBonus: > 0 } stepSupply ? stepSupply : null;
            var tool = assisted.SmithingScarstone is { DoublingBonus: > 0 } xpSupply ? xpSupply : null;
            var doubling = Math.Min(1, baseline + (potion?.DoublingBonus ?? 0) + (tool?.DoublingBonus ?? 0));
            if (doubling <= baseline || decimal.Ceiling(shortage / product.Quantity) is not (> 0 and <= int.MaxValue and var lots))
                return null;

            var potionStock = potion is null ? 0 : Available(potion.Id, potion.Quantity);
            var toolStock = tool is null ? 0 : Available(tool.SupplyId, tool.Quantity);
            var potionCoverage = potion is null || potionStock <= 0 ? 0 :
                !potion.ConsumesOnRecipe || potion.Preservation == 1 ? long.MaxValue : (potionStock - 1) / steps;
            var toolCoverage = tool is null || toolStock <= 0 ? 0 :
                tool.EffectivePreservation == 1 ? long.MaxValue : toolStock;
            if (Math.Max(potionCoverage, toolCoverage) == 0)
                return null;

            var rewardStats = ordinary with { RawDoubling = doubling };
            var wrapper = new EffectiveArtisanRecipeSnapshot(recipe.Wrapper?.EntityId ?? "", recipe.Id, false, false, rewardStats);
            var expected = SingleRecipeCalculator.Estimate(itemId, shortage, wrapper, null, false, unit: unit,
                noPreservation: request.UsesFullInputCosts, baseRecipeSteps: recipe.Definition?.ProductionSteps);
            var budget = ProductionConfidenceBudget.Calculate(itemId, shortage, rewardStats, expected, unit, risk / 2,
                true, false, recipe.Id, request.UsesFullInputCosts, _levelQuantiles, cancellationToken, work: OptionalCookingWork);
            if (budget?.ConfidenceAttempts is > 0 and var full && (potion is null || potionCoverage >= full) &&
                (tool is null || toolCoverage >= full))
                return Create(budget, full);

            var phases = new List<(DiscreteRewardStoppingTime.Payout[] Rewards, long Limit)>(3);
            var overlap = Math.Min(potionCoverage, toolCoverage);
            var longest = Math.Max(potionCoverage, toolCoverage);
            if (overlap > 0)
                phases.Add((Payout(doubling), overlap));
            if (longest > overlap)
                phases.Add((Payout(Math.Min(1, baseline + (potionCoverage > toolCoverage
                    ? potion!.DoublingBonus : tool!.DoublingBonus))), longest - overlap));
            if (longest != long.MaxValue)
                phases.Add((Payout(baseline), long.MaxValue));

            if (DiscreteRewardStoppingTime.EstimatePhases((long)lots, phases, 160_000, cancellationToken) is not { } timed ||
                timed.Attempts.Sum() is not (> 0 and < int.MaxValue and var mean))
                return null;
            expected = expected with { ExpectedCrafts = (decimal)mean, CraftsRequired = (long)Math.Ceiling(mean) };
            budget = ProductionConfidenceBudget.Calculate(itemId, shortage, ordinary, expected, unit, risk / 2,
                true, false, recipe.Id, request.UsesFullInputCosts, _levelQuantiles, cancellationToken,
                work: OptionalCookingWork, rewardPhases: phases);
            return budget?.ConfidenceAttempts is > 0 and var attempts ? Create(budget, attempts) : null;

            CoveredArtisanReward Create(ProductionEstimate funded, int attempts)
            {
                var potionCrafts = Math.Min(potionCoverage, attempts);
                var toolCrafts = Math.Min(toolCoverage, attempts);
                return new(expected with { Materials = funded.Materials, Outputs = funded.Outputs, ConfidenceAttempts = attempts },
                    potion, tool, potionCrafts == 0 ? 0 : PotionSteps(potionCrafts), toolCrafts == 0 ? 0 : ToolCrafts(toolCrafts));
            }
            static DiscreteRewardStoppingTime.Payout[] Payout(double chance) => [new(1, 1 - chance), new(2, chance)];

            long Available(string id, long configured) => prepaid ? configured :
                _allocations.EquippedSupplies.GetValueOrDefault(id, configured);
            long PotionSteps(long crafts) => potion is null ? 0 :
                !potion.ConsumesOnRecipe || potion.Preservation == 1 ? 1 : crafts * steps + 1;
            long ToolCrafts(long crafts) => tool is null ? 0 : tool.EffectivePreservation == 1 ? 1 : crafts;
        }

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
                assisted.RawDoubling is >= 0 and < double.PositiveInfinity and var rawDoubleWith && ordinary.RawDoubling is >= 0 and <= 1 and var doubleWithout &&
                assisted.Products?.Where(product => product.ItemId == itemId && product.Quantity > 0 && product.RawChance != 0).ToArray()
                    is [{ RawChance: > 0 and <= 1 } product] &&
                decimal.Ceiling(target / product.Quantity) is > 0 and <= long.MaxValue and var lots)
            {
                var doubleWith = Math.Min(1, rawDoubleWith);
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

            var stepsForecast = ForecastSmithingSteps(steps, boosted, unboosted, crafts, quantity, supply.ConsumesOnRecipe ? supply.Preservation : 1);
            _allocations = _allocations with
            {
                EquippedSupplies = _allocations.EquippedSupplies.SetItem(supply.Id, quantity - stepsForecast.DosesUsed)
            };
            note = "Timing uses equipped potion doses, then continues without the potion.";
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
