// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace MasterPlanner.Core;

internal sealed class CookingConfidencePhases(CookingOptimizationProfile profile,
    (int Lower, int Upper, double Bonus)[] coverage, double risk)
{
    private const int Horizon = 100_000;
    internal double Risk => risk;
    internal IEnumerable<int> OutputBoundaries => coverage.Select(entry => entry.Lower).Distinct().Order();

    internal static CookingConfidencePhases Create(CookingOptimizationProfile profile,
        IReadOnlyList<ProductionChainCalculator.CookingSupply> supplies, double risk, CancellationToken token,
        int attemptHorizon, ProductionChainCalculator.OptionalSearchLimit? work = null)
    {
        var active = supplies.Where(supply => supply.Equipped > 0 && supply.Proficiency > 0).ToArray();
        var stochastic = active.Count(supply => supply.Preservation is > 0 and < 1 && supply.Equipped < attemptHorizon);
        // Reserve a share for simultaneous bounds on all random depletion boundaries.
        var coverageRisk = stochastic > 0 ? risk / 8 : 0;
        return new(profile, active.Select(supply =>
        {
            token.ThrowIfCancellationRequested();
            var count = Math.Min(Horizon, supply.Equipped);
            if (supply.Preservation == 1 || count == Horizon)
                return (Horizon, Horizon, supply.Proficiency);
            if (supply.Preservation == 0 || count >= attemptHorizon)
                return (count, count, supply.Proficiency);
            var tail = coverageRisk / (2 * stochastic);
            var pay = 1 - supply.Preservation;
            // The last paid charge still boosts its action. To guarantee N boosted
            // actions, bound debits in the preceding N-1 actions.
            var lower = Boundary(n => ProductionConfidenceBudget.Quantile(n - 1, pay, 1 - tail, work) >= count) - 1;
            var upper = Boundary(n => n - ProductionConfidenceBudget.Quantile(n, 1 - pay, 1 - tail, work) >= count);
            return (Math.Max(count, lower), upper, supply.Proficiency);

            int Boundary(Func<int, bool> condition)
            {
                var lo = count;
                var hi = Horizon;
                while (lo < hi)
                {
                    var mid = lo + (hi - lo) / 2;
                    if (condition(mid))
                        hi = mid;
                    else
                        lo = mid + 1;
                }
                return lo;
            }
        }).ToArray(), coverageRisk);
    }

    internal int Count(int attempts, double scale, double tail, bool output,
        Func<int, double, double, int> quantile, double offset = 0)
    {
        // On the coverage event, these fixed schedules bound native outcomes by
        // coupling each attempt to the same success and ingredient-preservation rolls.
        var useUpper = !output && scale > 0;
        var groups = new List<(int Attempts, double Chance)>();
        var start = 0;
        foreach (var end in coverage.Select(entry => useUpper ? entry.Upper : entry.Lower)
                     .Where(end => end > 0 && end < attempts).Append(attempts).Distinct().Order())
        {
            var proficiency = profile.OrdinaryProficiency + coverage.Where(entry =>
                start < (useUpper ? entry.Upper : entry.Lower)).Sum(entry => entry.Bonus);
            var chance = Math.Clamp(offset + scale * ProductionChainCalculator.CookingSuccess(proficiency, profile.Difficulty), 0, 1);
            if (groups.Count > 0 && groups[^1].Chance == chance)
                groups[^1] = (groups[^1].Attempts + end - start, chance);
            else
                groups.Add((end - start, chance));
            start = end;
        }
        // Split the marginal tail across at most three fixed sections. The outer
        // union bound also covers correlation between output and ingredient use.
        var share = tail / Math.Max(1, groups.Count(group => group.Chance is > 0 and < 1));
        return groups.Sum(group => output
            ? group.Attempts - quantile(group.Attempts, 1 - group.Chance, 1 - share)
            : quantile(group.Attempts, group.Chance, 1 - share));
    }
}
