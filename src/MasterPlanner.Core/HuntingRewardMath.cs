// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Linq;

namespace MasterPlanner.Core;

internal sealed class HuntingRewardMath(HuntingRewards rewards, double surveyChance, bool conservative)
{
    internal static bool Valid(HuntingRewards rewards) =>
        rewards.Products.Count > 0 && double.IsFinite(rewards.FailureDoubling) &&
        rewards.Products.Concat(rewards.Findings).Concat(rewards.Potion?.DepletedProducts ?? [])
            .Concat(rewards.Potion?.DepletedFindings ?? []).All(row => row.Quantity is >= 0 and <= 100_000 &&
            row.Chance is >= 0 and <= 1 && row.BaseSellValueGp >= 0);

    internal static double MeanRoundedQuantity(int quantity, int level)
    {
        var lower = 0.5 + level / 100d;
        var upper = lower + 0.8;
        // The tail-sum formula integrates floor(max(1, qty × mean(size, weight))).
        var mean = 1d;
        for (var units = 2; units <= Math.Floor(quantity * upper); units++)
        {
            var x = (units / (double)quantity - lower) / 0.8;
            mean += x <= 0 ? 1 : x <= .5 ? 1 - 2 * x * x : x < 1 ? 2 * (1 - x) * (1 - x) : 0;
        }
        return mean;
    }

    internal double PrimaryValue(int level, bool depleted = false) =>
        (depleted ? rewards.Potion!.DepletedProducts : rewards.Products).Sum(row => (double)row.BaseSellValueGp *
        (conservative
            ? row.Chance == 1 ? Math.Max(1, Math.Floor(row.Quantity * (0.5 + level / 100d))) : 0
            : row.Chance * MeanRoundedQuantity(row.Quantity, level)));

    internal double PrimaryItemValue(string itemId, int level) => rewards.Products.Where(row => row.ItemId == itemId)
        .Sum(row => conservative ? row.Chance == 1 ? Math.Max(1, Math.Floor(row.Quantity * (0.5 + level / 100d))) : 0
            : row.Chance * MeanRoundedQuantity(row.Quantity, level));

    internal double SurveyValue(HuntingRewardRates rates, bool depleted = false)
    {
        if (conservative)
            return 0;
        var noFind = 1d;
        var value = 0d;
        foreach (var reward in depleted ? rewards.Potion!.DepletedFindings : rewards.Findings)
        {
            value += noFind * reward.Chance * reward.Quantity * (double)reward.BaseSellValueGp;
            noFind *= 1 - reward.Chance;
        }
        var continues = (1 - surveyChance) * noFind;
        return value * (1 + continues + continues * continues) * (1 + Doubling(rates, 0));
    }

    internal double Doubling(HuntingRewardRates rates, int failures) =>
        conservative ? 0 : Math.Clamp(rates.RawDoubling + failures * rewards.FailureDoubling, 0, 1);

    internal double MeanCaptureDoubling(HuntingRewardRates rates, double success, double failureBonus)
    {
        if (conservative || rewards.FailureDoubling == 0 || success == 1)
            return Doubling(rates, 0);

        var probability = 1d;
        var expected = 0d;
        for (var failures = 0; probability > 1e-12 && failures < 100_000; failures++)
        {
            var chance = Math.Min(1, success + failures * failureBonus);
            expected += probability * chance * Doubling(rates, failures);
            probability *= 1 - chance;
        }
        return expected;
    }
}
