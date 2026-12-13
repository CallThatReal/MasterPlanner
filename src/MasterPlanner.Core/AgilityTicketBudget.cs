// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace MasterPlanner.Core;

public readonly record struct AgilityTicketPhase(long Completions, long Cost, double CompletionChance, double PaymentChance,
    double? ActiveCompletionChance = null);

public readonly record struct AgilityTicketBudget(long? Required, bool UsesBound = false)
{
    private const double Confidence = .95;
    private const long WorkLimit = 2_000_000;

    internal static AgilityTicketBudget Calculate(IEnumerable<AgilityTicketPhase> route, CancellationToken token = default)
    {
        var phases = new List<AgilityTicketPhase>();
        long unit = 0;
        foreach (var phase in route)
        {
            if (phase.Completions < 1 || phase.Cost < 1 || phase.CompletionChance is not (> 0 and <= 1) ||
                phase.PaymentChance is not (>= 0 and <= 1) ||
                phase.ActiveCompletionChance is { } active && active is not (>= 0 and <= 1))
                return new(null);
            unit = Gcd(unit, phase.Cost);
            if (phases.Count > 0 && phase.ActiveCompletionChance is null &&
                phases[^1] is var previous && previous.Cost == phase.Cost &&
                previous.CompletionChance == phase.CompletionChance && previous.PaymentChance == phase.PaymentChance &&
                previous.Completions <= long.MaxValue - phase.Completions)
                phases[^1] = previous with { Completions = previous.Completions + phase.Completions };
            else
                phases.Add(phase);
        }
        if (phases.Count == 0)
            return new(0);
        if (phases is [{ Completions: 1, ActiveCompletionChance: >= Confidence }])
            return new(0);

        // Bound the debit before each phase's final successful entry, then reserve its full cost.
        // The last entry can debit at most one lot. The union bound preserves 95% for the whole route.
        double upper = 0, debit = 0, work = 0;
        var risk = (1 - Confidence) / phases.Count;
        foreach (var phase in phases)
        {
            token.ThrowIfCancellationRequested();
            var n = phase.Completions - (phase.ActiveCompletionChance == 1 ? 1 : 0);
            if (n == 0)
                continue;
            var odds = phase.PaymentChance * (1 - phase.CompletionChance) / phase.CompletionChance;
            var failedVariance = n * odds * (1 + odds);
            var successes = n - 1d;
            var q = phase.PaymentChance;
            var mean = n * odds + successes * q;
            var variance = failedVariance + successes * q * (1 - q);
            var bound = Math.Ceiling(mean + Math.Sqrt(variance * (1 - risk) / risk));
            if (odds == 0)
                bound = Math.Min(bound, successes);
            var lot = (double)(phase.Cost / unit);
            upper = Math.Max(upper, debit + (bound + 1) * lot);
            debit += (bound + (q > 0 ? 1 : 0)) * lot;
            work += n;
        }
        if (!double.IsFinite(upper) || upper >= (double)long.MaxValue / unit)
            return new(null);
        if (upper == 0)
            return new(0);
        if (phases.All(phase => (phase.PaymentChance == 0 ||
            phase.PaymentChance == 1 && phase.CompletionChance == 1) &&
            phase.ActiveCompletionChance is null or 0 or 1))
            return new((long)upper * unit);
        if (upper > int.MaxValue - 1 || work * (upper + 1) * (1 + Math.Ceiling(Math.Log2(upper + 1))) > WorkLimit)
            return new((long)upper * unit, true);

        long low = 0, high = (long)upper;
        while (low < high)
        {
            token.ThrowIfCancellationRequested();
            var mid = low + (high - low) / 2;
            if (Probability((int)mid) >= Confidence - 1e-12)
                high = mid;
            else
                low = mid + 1;
        }
        return new(low * unit);

        double Probability(int stock)
        {
            var balances = new double[stock + 1];
            var next = new double[stock + 1];
            balances[stock] = 1;
            foreach (var phase in phases)
            {
                var cost = phase.Cost / unit;
                var q = phase.PaymentChance;
                var failures = (1 - phase.CompletionChance) * q;
                var exit = phase.CompletionChance + failures;
                var wins = phase.CompletionChance / exit;
                var debitedFailure = failures / exit;
                for (long completion = 0; completion < phase.Completions; completion++)
                {
                    if ((completion & 255) == 0)
                        token.ThrowIfCancellationRequested();
                    Array.Clear(next);
                    if (completion == 0 && phase.ActiveCompletionChance is { } active)
                    {
                        // An active entry has already passed the affordability check and preservation roll.
                        for (var balance = 0; balance <= stock; balance++)
                        {
                            next[balance] = balances[balance] * active;
                            balances[balance] *= 1 - active;
                        }
                    }
                    if (cost <= stock)
                    {
                        var stride = (int)cost;
                        // Convolve the geometric paid-failure count in one descending pass.
                        for (var balance = stock; balance >= stride; balance--)
                        {
                            var incoming = balance <= stock - stride ? balances[balance + stride] : 0;
                            balances[balance] += incoming * debitedFailure;
                            var success = balances[balance] * wins;
                            next[balance] += success * (1 - q);
                            next[balance - stride] += success * q;
                        }
                    }
                    (balances, next) = (next, balances);
                }
            }
            return balances.Sum();
        }
    }

    private static long Gcd(long first, long second)
    {
        while (second != 0)
            (first, second) = (second, first % second);
        return first;
    }
}
