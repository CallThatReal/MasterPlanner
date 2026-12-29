// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace MasterPlanner.Core;

/// <summary>Expected hit phases carry the distribution of remaining tree HP across equipment expiry.</summary>
internal static class WoodcuttingTimeline
{
    internal static GatheringActivitySnapshot WithRemaining(GatheringActivitySnapshot activity, IReadOnlyDictionary<string, long> spent)
    {
        if (activity.Cycle is not WoodcuttingCycle { FiniteSupplies: { } profile } opening) return activity;
        var supplies = profile.Supplies.Select(supply => supply with
            { Equipped = Math.Max(0, supply.Equipped - spent.GetValueOrDefault(supply.ItemId)) }).ToArray();
        var mask = Mask(supplies.Select(supply => (double)supply.Equipped).ToArray());
        return activity with { Cycle = Phase(opening, profile.Profiles[mask]) with
            { FiniteSupplies = mask == 0 ? null : profile with { Supplies = supplies } } };
    }

    private static int Mask(double[] quantities)
    {
        var mask = 0;
        for (var i = 0; i < quantities.Length; i++)
            if (quantities[i] > 1e-8) mask |= 1 << i;
        return mask;
    }

    private static WoodcuttingCycle Phase(WoodcuttingCycle opening, WoodcuttingCycle phase)
    {
        // Temporary reward quantities (Overgrowth) belong to the opening ledger.
        var rewards = opening.Rewards;
        if (rewards is not null && phase.Rewards is { } rates && rewards.Entries.Count == rates.Entries.Count)
            rewards = rewards with { Entries = rewards.Entries.Select((row, i) => row with { Chance = rates.Entries[i].Chance }).ToArray() };
        return phase with { Rewards = rewards, OvergrowthGeneration = opening.OvergrowthGeneration, FiniteSupplies = null };
    }

    internal static GatheringCalculator.Estimate Forecast(GatheringActivitySnapshot activity, decimal target, bool conservative,
        bool noPreservation, bool countActions, bool damage, bool gold, long reservedOvergrowth, CancellationToken token,
        bool sticks = false)
    {
        GatheringCalculator.Estimate Unavailable() => new(null, null, null,
            [new(activity.ActivityId, "Effective finite Woodcutting timing is unavailable.")]);
        if (activity.Cycle is not WoodcuttingCycle { FiniteSupplies: { } profile, Health: > 0 and var health } opening ||
            profile.Supplies.Count > 2 || profile.Profiles.Count != 1 << profile.Supplies.Count ||
            profile.Supplies.Any(supply => supply.Equipped < 0 || supply.Preservation is not (>= 0 and <= 1)) ||
            activity.RawHitInterval is not (> 0 and < double.PositiveInfinity and var interval) || target <= 0)
            return Unavailable();

        countActions = countActions && !gold && !sticks && !damage;
        var quantities = profile.Supplies.Select(supply => (double)supply.Equipped).ToArray();
        var spendRate = profile.Supplies.Select(supply => conservative || noPreservation ? 1 : 1 - supply.Preservation).ToArray();
        var hp = new double[health];
        hp[health - 1] = 1;
        var hitsTotal = 0d;
        var cutsTotal = 0d;
        double? firstDepletionCuts = null;
        var credit = 0d;
        var realStacks = Math.Max(0, (opening.Rewards?.OvergrowthStacks ?? 0) - reservedOvergrowth);
        var projectedStacks = conservative ? 0d : (double)(opening.Rewards?.ProjectedOvergrowth ?? 0);
        var stackCoverage = realStacks + projectedStacks;

        for (var phaseNumber = 0; phaseNumber <= profile.Supplies.Count; phaseNumber++)
        {
            token.ThrowIfCancellationRequested();
            var mask = Mask(quantities);
            var phase = Phase(opening, profile.Profiles[mask]);
            var outcomes = GatheringCalculator.WoodcuttingDamageDistribution(phase, conservative);
            if (outcomes is null || phase.Health != health) return Unavailable();
            var times = GatheringCalculator.WoodcuttingHitTimes(health, outcomes);
            var first = hp.Select((probability, i) => probability * times[i + 1]).Sum();
            var mean = times[health];
            var remaining = (double)target - credit;
            if (remaining <= 1e-8) break;
            var covered = quantities.Select((quantity, i) => quantity > 1e-8 && spendRate[i] > 0
                ? Math.Ceiling(quantity / spendRate[i]) : double.PositiveInfinity).DefaultIfEmpty(double.PositiveInfinity).Min();

            if (Rates(phase, out var ordinaryHit, out var ordinaryCut, out var boostedHit, out var boostedCut) == false)
                return Unavailable();

            // A cut-based finish uses the expected first partial cut followed by complete cuts.
            // Incidental rewards use the existing expected-yield approximation.
            var remainingStacks = Math.Max(0, stackCoverage - cutsTotal);
            var ordinaryPerCut = ordinaryCut + mean * ordinaryHit;
            var boostedPerCut = boostedCut + mean * boostedHit;
            double finishHits;
            double finishReward = remaining;
            if (damage)
            {
                finishHits = hp.Select((probability, i) => probability * DamageTime(i + 1, remaining)).Sum();
            }
            else if (sticks)
            {
                var boostedHits = remainingStacks > 0 ? Math.Max(0, first + (remainingStacks - 1) * mean) : 0;
                var boostedCredit = boostedHits * boostedHit;
                finishHits = remaining <= boostedCredit && boostedHit > 0 ? Math.Max(1, remaining / boostedHit) :
                    ordinaryHit > 0 ? boostedHits + Math.Max(1, (remaining - boostedCredit) / ordinaryHit) : double.PositiveInfinity;
            }
            else
            {
                var boostedCuts = boostedPerCut > 0 ? Math.Min(remainingStacks, Math.Ceiling(remaining / boostedPerCut)) : 0;
                var leftover = Math.Max(0, remaining - boostedCuts * boostedPerCut);
                var finishCuts = boostedCuts + (leftover == 0 ? 0 : ordinaryPerCut > 0 ? Math.Ceiling(leftover / ordinaryPerCut) : double.PositiveInfinity);
                if (!countActions && finishCuts > 0 && double.IsFinite(finishCuts))
                {
                    var firstHitRate = remainingStacks > 0 ? boostedHit : ordinaryHit;
                    var shortfall = Math.Max(0, (mean - first) * firstHitRate);
                    var projected = boostedCuts * boostedPerCut + (finishCuts - boostedCuts) * ordinaryPerCut - shortfall;
                    if (projected < remaining && ordinaryPerCut > 0)
                        finishCuts += Math.Ceiling((remaining - projected) / ordinaryPerCut);
                    finishReward = boostedCuts * boostedPerCut + (finishCuts - boostedCuts) * ordinaryPerCut - shortfall;
                }
                if (countActions) finishCuts = remaining;
                finishHits = finishCuts <= 0 ? 0 : finishCuts < 1 ? first * finishCuts : first + (finishCuts - 1) * mean;
            }

            if (finishHits < covered - 1e-8 || double.IsPositiveInfinity(covered))
            {
                if (finishHits is not (> 0 and < double.PositiveInfinity)) return Unavailable();
                // No dose expires before this expected stopping point.
                var finishedCuts = countActions ? remaining : damage || sticks
                    ? Advance(hp, outcomes, (long)Math.Floor(finishHits), token).Cuts
                    : Math.Max(0, (finishHits - first) / mean + 1);
                cutsTotal += finishedCuts;
                hitsTotal += finishHits;
                Spend(finishHits);
                credit += countActions || damage || sticks ? remaining : Math.Max(remaining, finishReward);
                break;
            }

            if (covered is not (> 0 and < long.MaxValue)) return Unavailable();
            // Resolve the first covered hits, then the final hit separately: TreeDamaged
            // spends doses before on-cut rewards, while on-hit rewards and damage retain them.
            var prefix = Advance(hp, outcomes, (long)covered - 1, token);
            var final = Advance(prefix.Health, outcomes, 1, token);
            var cuts = prefix.Cuts + final.Cuts;
            var appliedDamage = prefix.Damage + final.Damage;
            Spend(covered);
            var post = Phase(opening, profile.Profiles[Mask(quantities)]);
            if (!Rates(post, out _, out var postCut, out _, out var postBoostedCut)) return Unavailable();

            if (damage) credit += appliedDamage;
            else if (countActions) credit += cuts;
            else
            {
                var boostedCuts = Math.Min(remainingStacks, cuts);
                var boostedHits = remainingStacks > 0 ? Math.Min(covered, Math.Max(0, first + (remainingStacks - 1) * mean)) : 0;
                var finalBoosted = Math.Min(final.Cuts, Math.Max(0, remainingStacks - prefix.Cuts));
                credit += (covered - boostedHits) * ordinaryHit + boostedHits * boostedHit +
                    (cuts - boostedCuts) * ordinaryCut + boostedCuts * boostedCut +
                    (final.Cuts - finalBoosted) * (postCut - ordinaryCut) + finalBoosted * (postBoostedCut - boostedCut);
            }
            hp = final.Health;
            cutsTotal += cuts;
            if (countActions)
                firstDepletionCuts ??= cutsTotal;
            hitsTotal += covered;

            double DamageTime(int startingHp, double amount)
            {
                if (amount <= startingHp) return times[Math.Min(startingHp, (int)Math.Ceiling(amount))];
                var tail = amount - startingHp;
                var full = Math.Floor(tail / health);
                return times[startingHp] + full * mean + times[(int)Math.Ceiling(tail - full * health)];
            }
        }

        if (credit + 1e-8 < (double)target || hitsTotal is not (> 0 and < long.MaxValue) ||
            hitsTotal * interval >= TimeSpan.MaxValue.TotalMilliseconds || cutsTotal >= long.MaxValue)
            return Unavailable();
        var used = profile.Supplies.Select((supply, index) => (supply.ItemId,
            Used: (long)Math.Clamp(Math.Ceiling(supply.Equipped - quantities[index] - 1e-8), 0, supply.Equipped)))
            .ToDictionary(entry => entry.ItemId, entry => entry.Used, StringComparer.Ordinal);
        return new GatheringCalculator.Estimate(damage || sticks ? null : (long)Math.Ceiling(cutsTotal - 1e-8),
            (decimal)credit, TimeSpan.FromMilliseconds(hitsTotal * interval), [])
        {
            WoodcuttingExpectedHits = hitsTotal,
            WoodcuttingFirstDepletionCuts = firstDepletionCuts,
            WoodcuttingSupplyDosesUsed = used,
            DependableOutput = conservative && !countActions && !damage && !gold && !sticks ? (decimal)credit : null,
            OvergrowthSpent = (long)Math.Min(realStacks, Math.Ceiling(cutsTotal - 1e-8)),
            ProjectedOvergrowthSpent = (decimal)Math.Clamp(cutsTotal - realStacks, 0, projectedStacks),
            IsApproximate = true
        };

        void Spend(double hits)
        {
            for (var i = 0; i < quantities.Length; i++)
                quantities[i] = Math.Max(0, quantities[i] - hits * spendRate[i]);
        }

        bool Rates(WoodcuttingCycle cycle, out double hit, out double cut, out double boostedHit, out double boostedCut)
        {
            hit = cut = boostedHit = boostedCut = 0;
            if (damage) return true;
            if (countActions) { cut = boostedCut = 1; return true; }
            var doubling = conservative ? 0 : activity.RawDoubling;
            if (doubling is not (>= 0 and <= 1)) return false;
            if (cycle.Rewards is not { } rewards)
            {
                if (gold || sticks || activity.EffectiveYield is not > 0) return false;
                cut = boostedCut = activity.EffectiveYield.Value + (activity.DoublableYield ?? 0) * doubling.Value;
                return true;
            }
            if (gold && !rewards.HasCompleteRewardTable || !conservative && activity.ExpectedYieldLimitation is not null) return false;
            foreach (var row in rewards.Entries.Where(row => gold ? row.BaseSellValueGp > 0 :
                row.ItemId == (sticks ? WoodcuttingRoutes.StickItemId : activity.ItemId)))
            {
                if (row.Chance is not (>= 0 and <= 1) || row.Quantity < 0) return false;
                if (conservative && row.Chance != 1) continue;
                var ordinary = row.Quantity - row.OvergrowthQuantity.GetValueOrDefault();
                var extra = row.NewOvergrowthQuantity ?? row.OvergrowthQuantity ?? 0;
                if (ordinary < 0 || extra < 0) return false;
                var multiplier = row.Chance * (gold ? (double)row.BaseSellValueGp : 1);
                var doubleChance = row.EligibleForDoubling ? doubling.Value : 0;
                var ordinaryDoublable = row.Cadence == GatheringRewardCadence.PrimaryProduct
                    ? Math.Min(ordinary, activity.DoublableYield.GetValueOrDefault()) : ordinary;
                var boostedDoublable = row.Cadence == GatheringRewardCadence.PrimaryProduct && rewards.OvergrowthStacks > 0
                    ? Math.Min(ordinary + extra, activity.DoublableYield.GetValueOrDefault()) : ordinaryDoublable + extra;
                var ordinaryValue = (ordinary + ordinaryDoublable * doubleChance) * multiplier;
                var boostedValue = (ordinary + extra + boostedDoublable * doubleChance) * multiplier;
                if (row.Cadence == GatheringRewardCadence.OnHit) { hit += ordinaryValue; boostedHit += boostedValue; }
                else { cut += ordinaryValue; boostedCut += boostedValue; }
            }
            return true;
        }
    }

    private sealed record Prefix(double[] Health, double Cuts, double Damage);

    // Augment the HP transition matrix with accumulated cut and applied-damage counters.
    // Exponentiation carries the exact HP distribution through long fixed-hit prefixes.
    private static Prefix Advance(double[] health, (int Damage, double Chance)[] outcomes, long hits, CancellationToken token)
    {
        var n = health.Length;
        if (hits <= 64)
        {
            var current = (double[])health.Clone();
            var next = new double[n];
            var cuts = 0d;
            var damage = 0d;
            for (var hit = 0L; hit < hits; hit++)
            {
                token.ThrowIfCancellationRequested();
                Array.Clear(next);
                for (var hp = 1; hp <= n; hp++)
                foreach (var outcome in outcomes)
                {
                    var probability = current[hp - 1] * outcome.Chance;
                    var after = hp - outcome.Damage;
                    next[after <= 0 ? n - 1 : after - 1] += probability;
                    if (after <= 0) cuts += probability;
                    damage += Math.Min(hp, outcome.Damage) * probability;
                }
                (current, next) = (next, current);
            }
            return new(current, cuts, damage);
        }
        var matrix = new double[n + 2, n + 2];
        for (var hp = 1; hp <= n; hp++)
        foreach (var outcome in outcomes)
        {
            var after = hp - outcome.Damage;
            matrix[hp - 1, after <= 0 ? n - 1 : after - 1] += outcome.Chance;
            if (after <= 0) matrix[hp - 1, n] += outcome.Chance;
            matrix[hp - 1, n + 1] += Math.Min(hp, outcome.Damage) * outcome.Chance;
        }
        matrix[n, n] = matrix[n + 1, n + 1] = 1;
        var state = new double[n + 2];
        Array.Copy(health, state, n);
        while (hits > 0)
        {
            token.ThrowIfCancellationRequested();
            if ((hits & 1) != 0)
            {
                var next = new double[n + 2];
                for (var i = 0; i < next.Length; i++)
                    for (var j = 0; j < next.Length; j++) next[j] += state[i] * matrix[i, j];
                state = next;
            }
            hits >>= 1;
            if (hits == 0) break;
            var squared = new double[n + 2, n + 2];
            for (var i = 0; i < state.Length; i++)
                for (var k = 0; k < state.Length; k++)
                    if (matrix[i, k] != 0)
                        for (var j = 0; j < state.Length; j++) squared[i, j] += matrix[i, k] * matrix[k, j];
            matrix = squared;
        }
        return new(state[..n], state[n], state[n + 1]);
    }
}
