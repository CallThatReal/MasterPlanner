// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;

namespace MasterPlanner.Core;

public static partial class ProductionChainCalculator
{
    private sealed partial class Scenario
    {
        private sealed record RewardClaim(string Id, long Quantity, long Charges, bool CountsSpent, int Guard)
        {
            public long Available(Allocations ledger) => CountsSpent
                ? Quantity - ledger.EquippedSupplies.GetValueOrDefault(Id)
                : ledger.EquippedSupplies.GetValueOrDefault(Id, Quantity);
        }

        private CoveredArtisanReward? OtherFiniteArtisanReward(Recipe recipe, string itemId, decimal shortage,
            EffectiveArtisanRecipeStats ordinary, EffectiveArtisanRecipeStats assisted, ProductionEstimate expected,
            ProductionTargetUnit unit, double risk, bool usesBase, bool prepaid)
        {
            if (!UsesConfidence || request.ExcludesDoubling || usesBase || recipe.IsLocked ||
                unit is not (ProductionTargetUnit.Items or ProductionTargetUnit.SingleProductItems) ||
                expected.ProductionDuration is null || RuneOutputForecast.TargetUnits(shortage) is not > 0 ||
                ordinary.RawDoubling is not (>= 0 and <= 1 and var baseChance))
                return null;

            var slots = new List<(RewardClaim Stock, long Coverage, int Steps)>(3);
            var payouts = new List<(DiscreteRewardStoppingTime.Payout[] Rewards, long Limit)>(4);
            Func<int, DiscreteRewardStoppingTime.Payout[]> rewards;
            if (assisted.FiremakingSupply is { } fire)
            {
                foreach (var charge in fire.Charges)
                    Add(charge.ItemId, charge.Quantity, !charge.Consumes || charge.Preservation == 1, countsSpent: true);
                rewards = mask =>
                {
                    var phase = fire.Phases[mask];
                    return Payout(phase.Products, fire.EventReward ? 0 : phase.Doubling);
                };
            }
            else if (assisted.Herblore is not null && (assisted.HerbloreSupply is not null || assisted.HerbloreCatalyst is not null) &&
                ordinary.Products is [_] && assisted.Products is [_])
            {
                var potion = assisted.HerbloreSupply;
                var catalyst = assisted.HerbloreCatalyst;
                if (potion is not null) Add(potion.Id, potion.Quantity, potion.Preservation == 1);
                var catalystMask = 1 << slots.Count;
                if (catalyst is not null) Add(catalyst.Id, catalyst.Quantity, catalyst.Preservation == 1 || catalyst.TriggerChance == 0);
                var potionBonus = potion is null ? 0 :
                    assisted.RawDoubling.GetValueOrDefault() - baseChance - (catalyst?.DoublingBonus ?? 0);
                rewards = mask =>
                {
                    var potionActive = potion is not null && (mask & 1) != 0;
                    var catalystActive = catalyst is not null && (mask & catalystMask) != 0;
                    return Payout(potionActive ? assisted.Products : ordinary.Products, baseChance +
                        (potionActive ? potionBonus : 0) + (catalystActive ? catalyst!.DoublingBonus : 0));
                };
            }
            else if (assisted.RuneSupply is not null || assisted.RuneToolSupply is not null)
            {
                var potion = assisted.RuneSupply;
                var tool = assisted.RuneToolSupply;
                if (potion is not null) Add(potion.Id, potion.Quantity, !potion.ConsumesOnRecipe || potion.Preservation == 1);
                var toolMask = 1 << slots.Count;
                if (tool is not null) Add(tool.Id, tool.Quantity, !tool.ConsumesOnRecipe || tool.Preservation == 1);
                rewards = mask =>
                {
                    var potionActive = potion is not null && (mask & 1) != 0;
                    var toolActive = tool is not null && (mask & toolMask) != 0;
                    var single = potionActive ? potion : toolActive ? tool : null;
                    var products = potionActive && toolActive ? assisted.Products : single is null ? ordinary.Products :
                        single.BoostedProducts ?? (ordinary.Products is [{ } product] && product.ItemId == single.OrdinaryProduct.ItemId
                            ? [product with { Quantity = single.BoostedQuantity }] : ordinary.Products);
                    return Payout(products, baseChance + (potionActive ? potion!.DoublingBonus : 0) +
                        (toolActive ? tool!.DoublingBonus : 0));
                };
            }
            else if (recipe.Definition?.SkillId == "MelvorBase:Fletching" && assisted.Steps is > 0 and var steps &&
                (assisted.SmithingSupply?.OrdinaryProduct is not null || assisted.SmithingScarstone is not null))
            {
                var potion = assisted.SmithingSupply;
                var tool = assisted.SmithingScarstone;
                if (potion is not null)
                    Add(potion.Id, potion.Quantity, !potion.ConsumesOnRecipe || potion.Preservation == 1, steps, expiresBeforeReward: true);
                var toolMask = 1 << slots.Count;
                if (tool is not null) Add(tool.SupplyId, tool.Quantity, tool.EffectivePreservation == 1);
                rewards = mask =>
                {
                    var potionActive = potion is not null && (mask & 1) != 0;
                    var toolActive = tool is not null && (mask & toolMask) != 0;
                    return Payout(potionActive ? assisted.Products : ordinary.Products,
                        baseChance + (toolActive ? tool!.DoublingBonus : 0));
                };
            }
            else
                return null;

            // If preservation keeps an effect longer than its guaranteed prefix,
            // it must not lower the target payout. Firefly timer effects can fail this check.
            var profiles = Enumerable.Range(0, 1 << slots.Count).Select(rewards).ToArray();
            if (profiles.Any(profile => profile.Length == 0))
                return null;
            for (var mask = 1; mask < profiles.Length; mask++)
                for (var bit = 1; bit < profiles.Length; bit <<= 1)
                    if ((mask & bit) != 0 && !ProductionConfidenceBudget.RewardDominates(profiles[mask], profiles[mask ^ bit]))
                        return null;

            long completed = 0;
            foreach (var boundary in slots.Select(slot => slot.Coverage).Where(coverage => coverage > 0)
                .Append(long.MaxValue).Distinct().Order())
            {
                var mask = 0;
                for (var i = 0; i < slots.Count; i++)
                    if (slots[i].Coverage > completed)
                        mask |= 1 << i;
                var phase = profiles[mask];
                if (phase.Length == 0)
                    return null;
                payouts.Add((phase, boundary == long.MaxValue ? boundary : boundary - completed));
                completed = boundary;
            }

            var ordinaryPayout = profiles[0];
            if (payouts.All(phase => phase.Rewards.SequenceEqual(ordinaryPayout)) ||
                DiscreteRewardStoppingTime.EstimatePhases((long)decimal.Ceiling(shortage), payouts, 160_000, cancellationToken)
                    is not { } timed || timed.Attempts.Sum() is not (> 0 and < int.MaxValue and var attempts))
                return null;

            expected = expected with { ExpectedCrafts = (decimal)attempts, CraftsRequired = (long)Math.Ceiling(attempts) };
            var budget = ProductionConfidenceBudget.Calculate(itemId, shortage, ordinary, expected, unit, risk / 2,
                true, false, recipe.Id, request.UsesFullInputCosts, _levelQuantiles, cancellationToken,
                work: OptionalCookingWork, rewardPhases: payouts);
            if (budget?.ConfidenceAttempts is not > 0)
                return null;

            var claims = slots.Where(slot => slot.Coverage > 0).Select(slot =>
            {
                var exposure = Math.Min(budget.ConfidenceAttempts.Value, slot.Coverage);
                var debit = slot.Coverage == long.MaxValue ? 0 : exposure * slot.Steps;
                return slot.Stock with { Charges = debit + slot.Stock.Charges };
            }).ToArray();
            return new(budget, null, null, 0, 0, claims);

            void Add(string id, long quantity, bool unlimited, int steps = 1, bool expiresBeforeReward = false, bool countsSpent = false)
            {
                var guard = unlimited || expiresBeforeReward ? 1 : 0;
                var stock = new RewardClaim(id, quantity, guard, countsSpent, guard);
                var available = prepaid ? quantity : stock.Available(_allocations);
                var coverage = available <= 0 ? 0 : unlimited ? long.MaxValue : (available - stock.Charges) / steps;
                slots.Add((stock, coverage, steps));
            }

            DiscreteRewardStoppingTime.Payout[] Payout(IReadOnlyList<RecipeProduct>? products, double chance)
            {
                if (products?.Where(product => product.ItemId == itemId).ToArray() is not
                    [{ RawChance: > 0 and <= 1, Quantity: > 0 } product])
                    return [];
                chance = Math.Clamp(chance, 0, 1);
                return [new(product.Quantity, product.RawChance * (1 - chance)), new(2L * product.Quantity, product.RawChance * chance)];
            }
        }
    }
}
