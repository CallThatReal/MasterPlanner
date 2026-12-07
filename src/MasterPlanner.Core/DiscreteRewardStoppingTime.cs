// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace MasterPlanner.Core;

internal static class DiscreteRewardStoppingTime
{
    internal readonly record struct Payout(long Units, double Probability);
    internal readonly record struct Bounds(double Lower, double Upper)
    {
        public double Midpoint => Lower + (Upper - Lower) / 2;
        public bool IsExact => Lower == Upper;
        public static Bounds Exact(double value) => new(value, value);
    }
    internal readonly record struct Result(Bounds Boosted, Bounds Ordinary, long ReservedBoostedAttempts, decimal DependableOutput);

    internal static (long Boosted, long Ordinary) SplitFixedActions(long actions, long coverage)
    {
        var boosted = Math.Min(actions, coverage);
        return (boosted, actions - boosted);
    }

    internal static double ExpectedActionsBeforeDepletion(long quantity, double preservation) =>
        preservation == 1 ? double.PositiveInfinity : quantity / (1 - preservation);

    internal static double FixedLots(double lots, double chance, double doubling)
    {
        var rewarded = doubling switch
        {
            0 => lots,
            1 => Math.Ceiling(lots / 2),
            _ when lots == 1 => 1,
            _ => lots / (1 + doubling) + doubling * (1 - (lots % 2 == 0 ? 1 : -1) *
                Math.Pow(doubling, lots)) / ((1 + doubling) * (1 + doubling))
        };
        return rewarded / chance;
    }

    internal static decimal FixedLots(decimal lots, decimal chance, decimal doubling)
    {
        // Preserve the artisan calculator's precision and fixed-lot behavior.
        var rewarded = doubling switch
        {
            0 => lots,
            1 => decimal.Ceiling(lots / 2),
            _ when lots == 1 => 1,
            _ => lots / (1 + doubling) + doubling * (1 - (lots % 2 == 0 ? 1 : -1) *
                (decimal)Math.Pow((double)doubling, (double)lots)) / ((1 + doubling) * (1 + doubling))
        };
        return rewarded / chance;
    }

    internal static Result? Estimate(long target, IReadOnlyList<Payout> ordinary,
        IReadOnlyList<Payout>? boosted = null, long coverage = 0, int workLimit = 160_000,
        CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (target <= 0 || coverage < 0 || !Read(ordinary, out var tail) || !Read(boosted ?? [], out var head))
            return null;
        if (head.Length == 0 && coverage == 0)
            head = tail;
        var divisor = head.Concat(tail).Aggregate(0L, (gcd, payout) => Gcd(gcd, payout.Units));
        if (divisor == 0)
            return null;
        var need = CeilDivide(target, divisor);
        var dependable = (decimal)need * divisor;
        if (divisor > 1)
        {
            tail = tail.Select(p => p with { Units = p.Units / divisor }).ToArray();
            head = head.Select(p => p with { Units = p.Units / divisor }).ToArray();
        }

        var headCertain = head.Sum(p => p.Probability) >= 1;
        var guaranteed = headCertain && head.Length > 0 ? CeilDivide(need, head[0].Units) : long.MaxValue;
        var reserved = Math.Min(coverage, guaranteed);
        if (coverage == 0)
            return tail.Length == 0 ? null : new(Bounds.Exact(0), Stationary(need, tail), 0, dependable);
        if (head is [{ Units: var lot }] && headCertain)
        {
            var (boostedAttempts, _) = SplitFixedActions(CeilDivide(need, lot), coverage);
            var rest = boostedAttempts >= CeilDivide(need, lot) ? 0 : need - boostedAttempts * lot;
            return rest > 0 && tail.Length == 0 ? null :
                new(Bounds.Exact(boostedAttempts), Stationary(rest, tail), boostedAttempts, dependable);
        }
        if (tail.Length == 0 && guaranteed > coverage)
            return null;
        if (guaranteed <= coverage)
            return new(Stationary(need, head), Bounds.Exact(0), reserved, dependable);

        // The finite phase evolves the full residual-target distribution with completion absorbing at zero.
        if (need < int.MaxValue && (double)need * (tail.Length + (double)coverage * (head.Length + 1)) <= workLimit)
        {
            var length = (int)need + 1;
            var residual = new double[length];
            var next = new double[length];
            residual[^1] = 1;
            var pZero = Math.Max(0, 1 - head.Sum(p => p.Probability));
            var boostedAttempts = 0d;
            for (long cast = 0; cast < coverage; cast++)
            {
                token.ThrowIfCancellationRequested();
                Array.Clear(next);
                for (var r = 1; r < length; r++)
                {
                    var p = residual[r];
                    if (p == 0)
                        continue;
                    boostedAttempts += p;
                    next[r] += p * pZero;
                    foreach (var reward in head)
                        if (reward.Units < r)
                            next[r - (int)reward.Units] += p * reward.Probability;
                }
                (residual, next) = (next, residual);
            }
            var ordinaryAttempts = 0d;
            var stationary = Table((int)need, tail);
            for (var r = 1; r < length; r++)
                ordinaryAttempts += residual[r] * stationary[r];
            return new(Bounds.Exact(boostedAttempts), Bounds.Exact(ordinaryAttempts), reserved, dependable);
        }

        // Jensen and Cauchy–Schwarz bound E[(need-S_n)+] using the mean and variance of S_n.
        // Wald's identity bounds stopped phase attempts using residual need and bounded overshoot.
        var mean = Mean(head);
        var tailMean = Mean(tail);
        if (mean == 0)
            return new(Bounds.Exact(coverage), Stationary(need, tail), reserved, dependable);
        var variance = head.Sum(p => p.Units * (double)p.Units * p.Probability) - mean * mean;
        var remaining = need - coverage * mean;
        var low = Math.Max(0, remaining);
        var high = Math.Min(need, (remaining + Math.Sqrt(remaining * remaining + coverage * Math.Max(0, variance))) / 2);
        high = Math.Max(low, high);
        var minimumBoosted = Math.Clamp((need - high) / mean, 0, coverage);
        var maximumBoosted = Math.Clamp((need - low + (head[^1].Units - 1)) / mean, minimumBoosted, coverage);
        return new(new(minimumBoosted, maximumBoosted),
            new(low / tailMean, (high + Math.Min(1, high) * (tail[^1].Units - 1)) / tailMean), reserved, dependable);

        Bounds Stationary(long remainingTarget, Payout[] phase)
        {
            if (remainingTarget == 0)
                return Bounds.Exact(0);
            var chance = phase.Sum(p => p.Probability);
            if (remainingTarget <= phase[0].Units)
                return Bounds.Exact(1 / chance);
            if (phase is [{ Units: var payout }])
                return Bounds.Exact(CeilDivide(remainingTarget, payout) / chance);
            if (phase is [{ Units: var single }, { Units: var doubled }] && doubled - single == single)
                return Bounds.Exact(FixedLots(CeilDivide(remainingTarget, single), chance, phase[1].Probability / chance));
            if (remainingTarget < int.MaxValue && (double)remainingTarget * phase.Length <= workLimit)
                return Bounds.Exact(Table((int)remainingTarget, phase)[^1]);
            var rate = Mean(phase);
            return new(remainingTarget / rate, (remainingTarget + (double)(phase[^1].Units - 1)) / rate);
        }

        double[] Table(int remainingTarget, Payout[] phase)
        {
            var result = new double[remainingTarget + 1];
            var chance = phase.Sum(p => p.Probability);
            for (var r = 1; r <= remainingTarget; r++)
            {
                if ((r & 255) == 0)
                    token.ThrowIfCancellationRequested();
                var attempts = 1d;
                foreach (var payout in phase)
                    if (payout.Units < r)
                        attempts += payout.Probability * result[r - (int)payout.Units];
                result[r] = attempts / chance;
            }
            return result;
        }
    }

    private static bool Read(IReadOnlyList<Payout> payouts, out Payout[] positive)
    {
        positive = [];
        if (payouts.Any(p => p.Units < 0 || p.Probability is not (>= 0 and <= 1)) ||
            payouts.Sum(p => p.Probability) > 1 + 1e-12)
            return false;
        var total = payouts.Sum(p => p.Probability);
        positive = payouts.Where(p => p.Units > 0 && p.Probability > 0).GroupBy(p => p.Units)
            .OrderBy(g => g.Key).Select(g => new Payout(g.Key, g.Sum(p => p.Probability) / Math.Max(1, total))).ToArray();
        return true;
    }

    private static double Mean(Payout[] payouts) => payouts.Sum(p => p.Units * p.Probability);
    private static long CeilDivide(long numerator, long denominator) => 1 + (numerator - 1) / denominator;
    private static long Gcd(long a, long b)
    {
        while (b != 0)
            (a, b) = (b, a % b);
        return a;
    }
}
