// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace MasterPlanner.Core;

internal static class MiningGoldStoppingTime
{
    private const int MaximumWork = 160_000;
    private const int MaximumPayouts = 64;
    private readonly record struct Payout(long Value, double Chance);

    public static double? Hits(decimal target, int primary, double doubling, MiningCycle rock, CancellationToken token,
        int workLimit = MaximumWork)
    {
        if (target is not (> 0 and <= long.MaxValue) || rock.Rewards is not { } rewards ||
            rock.RawBreakChance is not (>= 0 and <= 1) ||
            rock.RawExtraProductChance is not (>= 0 and <= 1) || rock.RawShatterChance is not (>= 0 and <= 1))
            return null;
        var maximum = (long)decimal.Ceiling(target);
        var freshHits = GatheringCalculator.HitsPerRock(rock, true);
        var initialHits = GatheringCalculator.HitsPerRock(rock, true, rock.InitialProspecting);
        if (freshHits is not (>= 1 and <= 256) || initialHits is not (>= 1 and <= 256))
            return null;
        var freshCap = (int)freshHits.Value;
        var initialCap = (int)initialHits.Value;
        Payout[] onHit = [new(0, 1)];
        Payout[] onBreak = [new(0, 1)];
        if (rewards.PrimarySellValueGp > 0)
        {
            if (rewards.PrimarySellValueGp > long.MaxValue || rewards.PrimarySellValueGp != decimal.Truncate(rewards.PrimarySellValueGp))
                return null;
            var price = (long)rewards.PrimarySellValueGp;
            var primaryRolls = from extra in Bernoulli(rock.RawExtraProductChance!.Value)
                               from twice in Bernoulli(doubling)
                               from shatter in Bernoulli(rock.RawShatterChance!.Value)
                               select new Payout(Multiply(Multiply(primary + extra.Value, twice.Value + 1),
                                   Multiply(price, 1 + 2 * shatter.Value)), extra.Chance * twice.Chance * shatter.Chance);
            onBreak = Combine(onBreak, primaryRolls.ToArray())!;
        }
        foreach (var row in rewards.Entries.Where(reward => reward.Chance > 0 && reward.BaseSellValueGp > 0 && reward.Quantity > 0))
        {
            if (row.BaseSellValueGp > long.MaxValue || row.BaseSellValueGp != decimal.Truncate(row.BaseSellValueGp))
                return null;
            var amount = Multiply((long)row.BaseSellValueGp, row.Quantity);
            var doubleChance = row.EligibleForDoubling ? doubling : 0;
            Payout[] rolls = [new(0, 1 - row.Chance), new(amount, row.Chance * (1 - doubleChance)),
                new(Multiply(amount, 2), row.Chance * doubleChance)];
            if (row.Cadence == GatheringRewardCadence.OnHit)
            {
                if (Combine(onHit, rolls) is not { } hit)
                    return null;
                onHit = hit;
            }
            else
            {
                if (Combine(onBreak, rolls) is not { } reward)
                    return null;
                onBreak = reward;
            }
        }
        if (Combine(onHit, onBreak) is not { } finishingHit)
            return null;
        var divisor = onHit.Concat(finishingHit).Aggregate(0L, (gcd, payout) => Gcd(gcd, payout.Value));
        if (divisor == 0)
            return null;
        var units = 1 + (maximum - 1) / divisor;
        var width = (double)freshCap * (onHit.Length + finishingHit.Length);
        if (units > workLimit / width)
            return null;

        onHit = onHit.Select(payout => payout with { Value = payout.Value / divisor }).ToArray();
        finishingHit = finishingHit.Select(payout => payout with { Value = payout.Value / divisor }).ToArray();
        var fresh = new double[(int)units + 1, freshCap];
        var intercept = new double[freshCap];
        var coefficient = new double[freshCap];
        var pBreak = rock.RawBreakChance.Value;
        for (var remaining = 1; remaining <= units; remaining++)
        {
            token.ThrowIfCancellationRequested();
            for (var progress = freshCap - 1; progress >= 0; progress--)
            {
                var chance = progress == freshCap - 1 ? 1 : pBreak;
                var a = 1d;
                var b = 0d;
                foreach (var payout in finishingHit)
                {
                    if (payout.Value == 0)
                        b += chance * payout.Chance;
                    else if (payout.Value < remaining)
                        a += chance * payout.Chance * fresh[remaining - (int)payout.Value, 0];
                }
                if (chance < 1)
                    foreach (var payout in onHit)
                    {
                        if (payout.Value == 0)
                        {
                            a += (1 - chance) * payout.Chance * intercept[progress + 1];
                            b += (1 - chance) * payout.Chance * coefficient[progress + 1];
                        }
                        else if (payout.Value < remaining)
                            a += (1 - chance) * payout.Chance * fresh[remaining - (int)payout.Value, progress + 1];
                    }
                intercept[progress] = a;
                coefficient[progress] = b;
            }
            var root = intercept[0] / (1 - coefficient[0]);
            if (!double.IsFinite(root))
                return null;
            for (var progress = 0; progress < freshCap; progress++)
                fresh[remaining, progress] = intercept[progress] + coefficient[progress] * root;
        }
        if (initialCap == freshCap)
            return fresh[(int)units, 0];
        if ((double)units * initialCap * (onHit.Length + finishingHit.Length) > workLimit)
            return null;
        var initial = new double[(int)units + 1, initialCap];
        for (var remaining = 1; remaining <= units; remaining++)
        {
            token.ThrowIfCancellationRequested();
            for (var progress = initialCap - 1; progress >= 0; progress--)
            {
                var chance = progress == initialCap - 1 ? 1 : pBreak;
                var expected = 1d;
                foreach (var payout in finishingHit)
                    if (payout.Value < remaining)
                        expected += chance * payout.Chance * fresh[remaining - (int)payout.Value, 0];
                if (chance < 1)
                    foreach (var payout in onHit)
                        if (payout.Value < remaining)
                            expected += (1 - chance) * payout.Chance * initial[remaining - (int)payout.Value, progress + 1];
                initial[remaining, progress] = expected;
            }
        }
        return initial[(int)units, 0];

        long Multiply(long left, long right) => left == 0 || right == 0 ? 0 : left > maximum / right ? maximum : left * right;

        Payout[]? Combine(Payout[] first, Payout[] second)
        {
            var combined = new Dictionary<long, double>();
            foreach (var left in first)
            foreach (var right in second)
            {
                var chance = left.Chance * right.Chance;
                if (chance <= 0)
                    continue;
                var value = left.Value >= maximum - right.Value ? maximum : left.Value + right.Value;
                combined[value] = combined.GetValueOrDefault(value) + chance;
                if (combined.Count > MaximumPayouts)
                    return null;
            }
            return combined.Select(pair => new Payout(pair.Key, pair.Value)).ToArray();
        }

        static Payout[] Bernoulli(double chance) => [new(0, 1 - chance), new(1, chance)];

        static long Gcd(long first, long second)
        {
            while (second != 0)
                (first, second) = (second, first % second);
            return first;
        }
    }
}
