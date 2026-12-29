// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;

namespace MasterPlanner.Core;

public static partial class ProductionChainCalculator
{
    private static EffectiveArtisanRecipeStats WithoutScarstone(EffectiveArtisanRecipeStats stats) =>
        stats.SmithingScarstone is { } stone ? stats with
        {
            SmithingScarstone = null, RawInterval = stone.OrdinaryInterval,
            RawDoubling = RemoveBonus(stats.RawDoubling, stone.DoublingBonus)
        } : stats;

    private static (double Active, double Carry, long Spent, bool Approximate) ScarstoneCoverage(
        double crafts, long quantity, double preservation, Action<int, double>? depleted = null)
    {
        if (crafts <= 0 || quantity <= 0)
            return (0, 0, 0, false);
        if (preservation == 1 || quantity >= Math.Ceiling(crafts))
            return (crafts, 0, (long)Math.Ceiling(crafts * (1 - preservation)), false);
        if (preservation == 0)
            return (quantity, Math.Min(1, crafts - quantity), quantity, false);

        // Track the probability that a charge remains before each completed craft.
        // The first step after the spend keeps the previous timer interval.
        const int workLimit = 65_536;
        if (Math.Ceiling(crafts) * quantity > workLimit)
        {
            // E[min(N, T)] is below min(N, E[T]) near depletion. Derive a conservative
            // moment bound for consumed charges from X ~ Binomial(N, 1-p):
            // E[min(X,q)] = (E[X]+q-E[|X-q|])/2, with E[|X-q|] <= sqrt(Var(X)+(E[X]-q)^2).
            var spend = 1 - preservation;
            var mean = crafts * spend;
            var variance = crafts * spend * preservation;
            var delta = mean - quantity;
            var correction = variance / (Math.Sqrt(variance + delta * delta) + Math.Abs(delta));
            var expectedSpent = Math.Clamp(Math.Min(mean, quantity) - correction / 2, 0, quantity);
            var active = Math.Clamp(expectedSpent / spend, Math.Min(crafts, quantity), crafts);
            // The probability of a carryover step is at most one; use a zero credit in the
            // bounded fallback rather than assuming that depletion certainly occurs.
            return (active, 0, (long)Math.Min(quantity, Math.Ceiling(Math.Min(mean, quantity))), true);
        }
        var remaining = new double[quantity + 1];
        remaining[quantity] = 1;
        var activeCrafts = 0d;
        var carry = 0d;
        var spent = 0d;
        for (var craft = 0; craft < Math.Ceiling(crafts); craft++)
        {
            var active = 1 - remaining[0];
            var fraction = Math.Min(1, crafts - craft);
            activeCrafts += active * fraction;
            spent += active * (1 - preservation) * fraction;
            var exhausted = remaining[1] * (1 - preservation);
            depleted?.Invoke(craft + 1, exhausted);
            carry += exhausted * Math.Clamp(crafts - craft - 1, 0, 1);
            remaining[0] += exhausted;
            for (var dose = 1; dose < quantity; dose++)
                remaining[dose] = remaining[dose] * preservation + remaining[dose + 1] * (1 - preservation);
            remaining[quantity] *= preservation;
        }
        return (activeCrafts, carry, (long)Math.Min(quantity, Math.Ceiling(Math.Max(0, spent - 1e-9))), false);
    }

    private static double SmithingXp(LevelRecipe method, Allocations ledger, double crafts)
    {
        if (method.Stats.SmithingScarstone is not { } stone)
            return crafts * method.Xp;
        var quantity = ledger.EquippedSupplies.GetValueOrDefault(stone.SupplyId, stone.Quantity);
        var active = ScarstoneCoverage(crafts, quantity, stone.EffectivePreservation).Active;
        var multiplier = method.Xp / stone.AssistedXp;
        return multiplier * (crafts * stone.OrdinaryXp + active * (stone.AssistedXp - stone.OrdinaryXp));
    }

    private static long ScarstoneActions(LevelRecipe method, Allocations ledger, double xp, double goal)
    {
        if (method.Stats.SmithingScarstone is not { } stone)
            return Actions(xp, goal, method.Xp);
        var ordinaryAward = method.Xp * stone.OrdinaryXp / stone.AssistedXp;
        var low = Actions(xp, goal, method.Xp);
        var high = Actions(xp, goal, ordinaryAward);
        while (low < high)
        {
            var mid = low + (high - low) / 2;
            if (xp + SmithingXp(method, ledger, mid) >= goal)
                high = mid;
            else
                low = mid + 1;
        }
        return high;
    }

    private sealed partial class Scenario
    {
        private (TimeSpan? Duration, double Xp, bool Approximate) ForecastScarstone(EffectiveArtisanRecipeStats stats,
            SmithingStepSupply? potion, double crafts)
        {
            var stone = stats.SmithingScarstone!;
            var quantity = _allocations.EquippedSupplies.GetValueOrDefault(stone.SupplyId, stone.Quantity);
            var steps = stats.Steps.GetValueOrDefault();
            var boosted = steps == 1 ? 0 : stats.RawStepSkipping.GetValueOrDefault();
            var ordinary = Math.Max(0, boosted - (potion?.SkipBonus ?? 0));
            var doses = potion is null ? 0 : _allocations.EquippedSupplies.GetValueOrDefault(potion.Id, potion.Quantity);
            var total = ForecastSmithingSteps(steps, boosted, ordinary, crafts, doses, potion is { ConsumesOnRecipe: false } ? 1 : potion?.Preservation ?? 0);
            var stochasticOverlap = stone.AssistedInterval != stone.OrdinaryInterval && doses > 0 && quantity > 0 && quantity < crafts && stone.EffectivePreservation is > 0 and < 1;
            var exactOverlap = stochasticOverlap && crafts == Math.Floor(crafts) &&
                crafts * crafts * steps * (doses + 1d) <= 65_536 && crafts * quantity <= 65_536;
            var weightedTicks = 0d;
            var depletedProbability = 0d;
            var coverage = ScarstoneCoverage(crafts, quantity, stone.EffectivePreservation, exactOverlap ? (completed, probability) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (probability <= 0)
                    return;
                depletedProbability += probability;
                weightedTicks += probability * ForecastSmithingSteps(steps, boosted, ordinary, completed, doses, potion is { ConsumesOnRecipe: false } ? 1 : potion!.Preservation).Ticks;
            } : null);
            var prefix = stone.AssistedInterval == stone.OrdinaryInterval ? total :
                ForecastSmithingSteps(steps, boosted, ordinary, coverage.Active, doses, potion is { ConsumesOnRecipe: false } ? 1 : potion?.Preservation ?? 0);
            _allocations = _allocations with { EquippedSupplies = _allocations.EquippedSupplies
                .SetItem(stone.SupplyId, quantity - coverage.Spent) };
            if (potion is not null)
                _allocations = _allocations with { EquippedSupplies = _allocations.EquippedSupplies.SetItem(potion.Id, doses - total.DosesUsed) };
            var prefixTicks = exactOverlap ? weightedTicks + Math.Clamp(1 - depletedProbability, 0, 1) * total.Ticks : prefix.Ticks;
            var accelerated = Math.Min(total.Ticks, prefixTicks + coverage.Carry);
            var milliseconds = accelerated * stone.AssistedInterval + (total.Ticks - accelerated) * stone.OrdinaryInterval;
            var xp = crafts * stone.OrdinaryXp + coverage.Active * (stone.AssistedXp - stone.OrdinaryXp);
            return (SmithingDuration(milliseconds, 1), xp, coverage.Approximate || total.Approximate || prefix.Approximate ||
                stochasticOverlap && !exactOverlap);
        }

        private ProductionEstimate ApplySmithingScarstone(ProductionEstimate estimate, EffectiveArtisanRecipeStats assisted,
            EffectiveArtisanRecipeStats ordinary, SmithingStepSupply? potion, string itemId, decimal target,
            ProductionTargetUnit unit, bool isObjective, bool sacrificed, out string note, out double? xp)
        {
            note = assisted.SmithingScarstone?.SupplyId == SmithingScarstoneSupply.ItemId
                ? "Timing uses equipped Resonating Scarstones and applicable potion doses, then continues at depleted rates. Material budgets use post-depletion rates."
                : "Crafting timing uses the equipped potion and Chisel until their independent depletion.";
            xp = null;
            if (estimate.ExpectedCrafts is not > 0 || assisted.Steps is not > 0 || estimate.ProductionDuration is null)
                return estimate;
            var stone = assisted.SmithingScarstone!;
            var quantity = _allocations.EquippedSupplies.GetValueOrDefault(stone.SupplyId, stone.Quantity);
            var crafts = (double)estimate.ExpectedCrafts.Value;
            if (!sacrificed && (isObjective || !UsesConfidence) && (stone.DoublingBonus > 0 || potion?.DoublingBonus > 0) &&
                unit is ProductionTargetUnit.Items or ProductionTargetUnit.SingleProductItems &&
                !SingleRecipeCalculator.HasMultipleOutputs(assisted.Products) && ordinary.RawDoubling is >= 0 and <= 1 and var chance &&
                assisted.Products?.Where(product => product.ItemId == itemId && product.Quantity > 0 && product.RawChance > 0).ToArray()
                    is [{ RawChance: <= 1 and var success, Quantity: var lot }] &&
                decimal.Ceiling(target / lot) is > 0 and <= long.MaxValue and var lots)
            {
                // Scarstone's final dose retains its doubling bonus. Use the guaranteed prefix;
                // additional preserved doses and overlapping potion doubling can only improve it.
                var doses = potion is null ? 0 : _allocations.EquippedSupplies.GetValueOrDefault(potion.Id, potion.Quantity);
                var boundedStones = success == 1 ? Math.Min(quantity, (long)lots) : quantity;
                var boundedDoses = success == 1 && lots < long.MaxValue ? Math.Min(doses, (long)lots + 1) : doses;
                if (assisted.Steps == 1 && SingleStepScarstoneRewards((long)lots, boundedStones, boundedDoses, stone, potion, chance, success) is { } exact)
                {
                    _allocations = _allocations with { EquippedSupplies = _allocations.EquippedSupplies
                        .SetItem(stone.SupplyId, Remaining(quantity, exact.StoneSpent)) };
                    if (potion is not null)
                        _allocations = _allocations with { EquippedSupplies = _allocations.EquippedSupplies
                            .SetItem(potion.Id, Remaining(doses, exact.PotionSpent)) };
                    xp = exact.Xp;
                    return estimate with { ExpectedCrafts = (decimal)exact.Crafts, CraftsRequired = (long)Math.Ceiling(exact.Crafts),
                        ProductionDuration = SmithingDuration(exact.Milliseconds, 1) };
                }
                var stonePrefix = quantity > 0 && stone.EffectivePreservation == 1 ? long.MaxValue : quantity;
                var potionPrefix = doses == 0 ? 0 : potion is { ConsumesOnRecipe: false } || potion!.Preservation == 1 ? long.MaxValue : (doses - 1) / assisted.Steps.Value;
                var (finiteCrafts, approximate) = GuaranteedCombinedRewards((long)lots, success, chance,
                    stonePrefix, stone.DoublingBonus, potionPrefix, potion?.DoublingBonus ?? 0);
                crafts = Math.Min(crafts, finiteCrafts);
                note += approximate ? " Output timing uses a bounded combined doubling estimate; preserved charges may shorten it."
                    : " Output timing includes both guaranteed doubling phases; preserved charges may shorten it.";
            }
            var timing = ForecastScarstone(assisted, potion, crafts);
            xp = timing.Xp;
            if (timing.Approximate)
                note += " Combined depletion timing uses expected supply coverage.";
            return estimate with { ExpectedCrafts = (decimal)crafts, CraftsRequired = (long)Math.Ceiling(crafts), ProductionDuration = timing.Duration };
        }

        private static long Remaining(long opening, double spent) =>
            opening - (long)Math.Clamp(Math.Ceiling(spent - 1e-9), 0, opening);

        private (double Crafts, bool Approximate) GuaranteedCombinedRewards(long lots, double chance, double ordinary,
            long firstCoverage, double firstBonus, long secondCoverage, double secondBonus)
        {
            var shared = Math.Min(firstCoverage, secondCoverage);
            var remaining = Math.Max(firstCoverage, secondCoverage) - shared;
            var together = Math.Min(1, ordinary + firstBonus + secondBonus);
            var alone = Math.Min(1, ordinary + (firstCoverage >= secondCoverage ? firstBonus : secondBonus));
            if (shared == long.MaxValue || chance == 1 && shared >= lots)
                return (DiscreteRewardStoppingTime.FixedLots(lots, chance, together), false);
            var tail = remaining == long.MaxValue || chance == 1 && remaining >= lots ? alone : ordinary;
            var lastLength = tail == alone ? 0 : remaining;
            const int workLimit = 160_000;
            if (lots * (1d + shared + lastLength) <= workLimit)
            {
                var previous = new double[lots + 1];
                var next = new double[lots + 1];
                for (var lot = 1; lot <= lots; lot++)
                    previous[lot] = DiscreteRewardStoppingTime.FixedLots(lot, chance, tail);
                Extend(lastLength, alone);
                Extend(shared, together);
                return (previous[lots], false);

                void Extend(long length, double doubling)
                {
                    for (var attempt = 0; attempt < length; attempt++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        for (var lot = 1; lot <= lots; lot++)
                            next[lot] = 1 + (1 - chance) * previous[lot] + chance * (1 - doubling) * previous[lot - 1] +
                                chance * doubling * previous[Math.Max(0, lot - 2)];
                        (previous, next) = (next, previous);
                    }
                }
            }
            // Large plans approximate the sequential phase reward means with one extra lot
            // for the terminal doubling overshoot. The ordinary stopping time remains a fallback.
            var need = lots + 1d;
            var elapsed = Consume(shared, together) + Consume(lastLength, alone) + need / (chance * (1 + tail));
            return (Math.Min(elapsed, DiscreteRewardStoppingTime.FixedLots(lots, chance, ordinary)), true);

            double Consume(long coverage, double doubling)
            {
                var actions = Math.Min(coverage, need / (chance * (1 + doubling)));
                need = Math.Max(0, need - actions * chance * (1 + doubling));
                return actions;
            }
        }

        private readonly record struct ScarstoneRewardTime(double Crafts, double Milliseconds, double Xp, double StoneSpent, double PotionSpent)
        {
            public static ScarstoneRewardTime operator +(ScarstoneRewardTime a, ScarstoneRewardTime b) =>
                new(a.Crafts + b.Crafts, a.Milliseconds + b.Milliseconds, a.Xp + b.Xp, a.StoneSpent + b.StoneSpent, a.PotionSpent + b.PotionSpent);
            public static ScarstoneRewardTime operator *(ScarstoneRewardTime a, double weight) =>
                new(a.Crafts * weight, a.Milliseconds * weight, a.Xp * weight, a.StoneSpent * weight, a.PotionSpent * weight);
        }

        private ScarstoneRewardTime? SingleStepScarstoneRewards(long lots, long stones, long doses,
            SmithingScarstoneSupply stone, SmithingStepSupply? potion, double ordinaryDoubling, double success)
        {
            // Bounded stopping time over remaining output, each independent stock and the restarted timer.
            // Potion spends before the output roll; Scarstone spends after output and XP.
            if (lots * (stones + 1d) * (doses + 1d) * 2 > 65_536)
                return null;
            var before = new ScarstoneRewardTime[stones + 1, doses + 1, 2];
            var previous = new ScarstoneRewardTime[stones + 1, doses + 1, 2];
            var current = new ScarstoneRewardTime[stones + 1, doses + 1, 2];
            var stoneSpend = 1 - stone.EffectivePreservation;
            var potionSpend = 1 - (potion is { ConsumesOnRecipe: false } ? 1 : potion?.Preservation ?? 0);
            for (var remaining = 1; remaining <= lots; remaining++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                for (var s = 0; s <= stones; s++)
                for (var p = 0; p <= doses; p++)
                for (var carry = 0; carry <= (s == 0 ? 1 : 0); carry++)
                {
                    var sum = new ScarstoneRewardTime(1, s > 0 || carry == 1 ? stone.AssistedInterval : stone.OrdinaryInterval,
                        s > 0 ? stone.AssistedXp : stone.OrdinaryXp, s > 0 ? stoneSpend : 0, p > 0 ? potionSpend : 0);
                    var self = 0d;
                    for (var spendStone = 0; spendStone <= (s > 0 ? 1 : 0); spendStone++)
                    for (var spendPotion = 0; spendPotion <= (p > 0 ? 1 : 0); spendPotion++)
                    {
                        var probability = (s == 0 ? 1 : spendStone == 1 ? stoneSpend : 1 - stoneSpend) *
                            (p == 0 ? 1 : spendPotion == 1 ? potionSpend : 1 - potionSpend);
                        if (probability == 0)
                            continue;
                        var nextS = s - spendStone;
                        var nextP = p - spendPotion;
                        var nextCarry = s == 1 && spendStone == 1 ? 1 : 0;
                        var doubling = Math.Clamp(ordinaryDoubling + (s > 0 ? stone.DoublingBonus : 0) +
                            (nextP > 0 ? potion?.DoublingBonus ?? 0 : 0), 0, 1);
                        sum += previous[nextS, nextP, nextCarry] * (probability * success * (1 - doubling));
                        sum += before[nextS, nextP, nextCarry] * (probability * success * doubling);
                        if (nextS == s && nextP == p && nextCarry == carry)
                            self += probability * (1 - success);
                        else
                            sum += current[nextS, nextP, nextCarry] * (probability * (1 - success));
                    }
                    current[s, p, carry] = sum * (1 / (1 - self));
                }
                (before, previous, current) = (previous, current, before);
            }
            return previous[stones, doses, 0];
        }
    }
}
