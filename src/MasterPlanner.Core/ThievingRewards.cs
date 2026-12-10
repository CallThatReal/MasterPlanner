// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;

namespace MasterPlanner.Core;

public sealed record ThievingLootRow(string ItemId, int Weight, int Minimum, int Maximum, decimal SellValue);
public sealed record ThievingOdds(decimal ConditionalOnSuccess, decimal PerAttempt);
public sealed record ThievingStageOdds(decimal PerSuccessfulStage, decimal? PerAttempt);
public sealed record ThievingLockpickSupply(string ItemId, long Equipped)
{
    public double Preservation { get; init; }
    public long Required(long attempts) => attempts == 0 ? 0 :
        Math.Max(1, (long)decimal.Ceiling(attempts * (1 - (decimal)Preservation)));
}
public sealed record ThievingHeist(int? MaxStages, int CurrentStage, double? SkipChance, decimal? CompletionGold);
public sealed record ThievingItemYield(decimal? PerSuccess, decimal? PerCompletion)
{
    public ThievingItemReceipt? FirstDrop { get; init; }
}
public sealed record ThievingItemReceipt(decimal? PerSuccess, decimal? PerCompletion);
public sealed record ThievingCycle(double? Success, double? Interval, double? StunInterval, double? StunAvoidance,
    double? DamageAvoidance, int Damage, decimal? GoldPerSuccess, bool SameAreaRewardsUnresolved,
    string Location, ThievingOdds? RareItemOdds, ThievingLockpickSupply? Lockpicks) : GatheringCycle
{
    public ThievingTraining.Method? Training { get; init; }
    public ThievingTraining.Method? TrainingWithoutDoubling { get; init; }
    public bool HasSameAreaRewards { get; init; }
    public bool FailureCanDamage => Success != 1 && Damage > 0 && DamageAvoidance is not 1;
    public ThievingHeist? Heist { get; init; }
    public decimal? CompletionItemOdds { get; init; }
    public ThievingItemYield? ItemYield { get; init; }
    public ThievingItemYield? ItemYieldWithoutDoubling { get; init; }
}

public sealed record ThievingPickpocketRewards(double? Success, double? CurrencyChance, long MinimumGp, long MaximumGp,
    double? CommonChance, IReadOnlyList<ThievingLootRow> Common, double? RareChance, IReadOnlyList<ThievingLootRow> Rare,
    double? Fortune, double? Doubling)
{
    public decimal? Gold => ThievingRewards.GoldPerSuccess(CurrencyChance, MinimumGp, MaximumGp,
        CommonChance, Common, RareChance, Rare, Fortune, Doubling);

    public decimal? Quantity(string itemId, bool doubling) =>
        ThievingRewards.ItemQuantity(itemId, CommonChance, Common, Fortune, doubling ? Doubling : 0) +
        ThievingRewards.ItemQuantity(itemId, RareChance, Rare, Fortune, doubling ? Doubling : 0);

    public decimal? Receipt(string itemId)
    {
        var common = ThievingRewards.ItemReceiptChance(itemId, CommonChance, Common, Fortune);
        var rare = ThievingRewards.ItemReceiptChance(itemId, RareChance, Rare, Fortune);
        return common + rare - common * rare;
    }

    public IEnumerable<string> Items => Common.Concat(Rare).Where(row => row.Maximum > 0).Select(row => row.ItemId);
}

public static class ThievingRewards
{
    public static decimal? WithSecondaryValue(decimal? primary, double? proc,
        IReadOnlyList<ThievingPickpocketRewards> secondary, Func<ThievingPickpocketRewards, decimal?> value)
    {
        if (secondary.Count == 0 || proc == 0)
            return primary;
        if (!Probability(proc))
            return null;
        decimal extra = 0;
        foreach (var target in secondary)
        {
            if (Weighted(target, value) is not { } contribution)
                return null;
            extra += contribution;
        }
        return primary + (decimal)proc!.Value * extra;
    }

    public static decimal? WithSecondaryReceipt(decimal? primary, double? proc,
        IReadOnlyList<ThievingPickpocketRewards> secondary, string itemId)
    {
        if (secondary.Count == 0 || proc == 0)
            return primary;
        if (!Probability(proc))
            return null;

        decimal noSecondaryReceipt = 1;
        foreach (var target in secondary)
        {
            if (Weighted(target, reward => reward.Receipt(itemId)) is not { } hit)
                return null;
            noSecondaryReceipt *= 1 - hit;
        }
        // The secondary rolls share one proc. The primary receipt is outside that gate.
        return primary + (1 - primary) * (decimal)proc!.Value * (1 - noSecondaryReceipt);
    }

    public static ThievingOdds? AttemptOdds(decimal? conditional, double? success) =>
        conditional is >= 0 and <= 1 && Probability(success)
            ? new(conditional.Value, conditional.Value * (decimal)success!.Value)
            : null;

    private static decimal? Weighted(ThievingPickpocketRewards target, Func<ThievingPickpocketRewards, decimal?> value)
    {
        if (target.Success == 0)
            return 0;
        var reward = value(target);
        if (reward == 0)
            return 0;
        return Probability(target.Success) ? (decimal)target.Success!.Value * reward : null;
    }

    public static bool IsOrdinarySource(int stages, bool questOnly) => stages == 1 && !questOnly;

    public static bool IsHeistSource(int stages, bool heistType, bool questOnly) =>
        stages > 1 && heistType && !questOnly;

    public static bool HasRareItem(string itemId, IEnumerable<(string ItemId, int Weight)> rows) =>
        rows.Any(row => row.Weight > 0 && row.ItemId == itemId);

    public static decimal? CompletionItemChance(string itemId, IReadOnlyList<ThievingLootRow> rows) =>
        RareOdds(itemId, 1, 1, rows)?.ConditionalOnSuccess;

    public static ThievingStageOdds? CommonStageItemOdds(string itemId, double? success, double? gate,
        IReadOnlyList<ThievingLootRow> rows) =>
        RareOdds(itemId, 1, gate, rows) is { ConditionalOnSuccess: var conditional }
            ? new(conditional, Probability(success) ? conditional * (decimal)success!.Value : null) : null;

    public static decimal? CompletionGold(IReadOnlyList<ThievingLootRow> rows, double? fortune, double? doubling) =>
        GoldPerSuccess(0, 0, 0, 1, rows, 0, [], fortune, doubling);

    public static decimal? ItemQuantity(string itemId, double? chance, IReadOnlyList<ThievingLootRow> table,
        double? fortune, double? doubling) => TableValue(chance, table, fortune, doubling, itemId);

    public static decimal? ItemReceiptChance(string itemId, double? chance, IReadOnlyList<ThievingLootRow> table,
        double? fortune)
    {
        var matching = table.Where(row => row.ItemId == itemId).ToArray();
        if (matching.Length == 0 || chance == 0)
            return 0;
        var total = table.Sum(row => (decimal)row.Weight);
        if (!Probability(chance) || total <= 0 || fortune is not (>= -100 and <= 100_000))
            return null;
        var factor = 1 + (decimal)fortune.Value / 100;
        if (factor == 0)
            return 0;
        var minimumPositiveRoll = decimal.Ceiling(1 / factor);
        decimal weight = 0;
        foreach (var row in matching)
        {
            if (row.Weight <= 0 || row.Minimum < 0 || row.Maximum < row.Minimum)
                return null;
            var positiveRolls = Math.Max(0, row.Maximum - Math.Max(row.Minimum, minimumPositiveRoll) + 1);
            weight += row.Weight * positiveRolls / ((decimal)row.Maximum - row.Minimum + 1);
        }
        return (decimal)chance!.Value * weight / total;
    }

    public static decimal? GoldPerSuccess(double? currencyChance, long minimumGp, long maximumGp,
        double? commonChance, IReadOnlyList<ThievingLootRow> common, double? rareChance,
        IReadOnlyList<ThievingLootRow> rare, double? fortune, double? doubling)
    {
        if (!Probability(currencyChance) || minimumGp < 0 || maximumGp < minimumGp ||
            (common.Count + rare.Count > 0 && (fortune is not (>= -100 and <= 100_000) || !Probability(doubling))))
            return null;
        var commonGp = TableValue(commonChance, common, fortune, doubling);
        var rareGp = TableValue(rareChance, rare, fortune, doubling);
        return (decimal)currencyChance!.Value * ((decimal)minimumGp + maximumGp) / 2 + commonGp + rareGp;
    }

    private static decimal? TableValue(double? chance, IReadOnlyList<ThievingLootRow> table, double? fortune,
        double? doubling, string? itemId = null)
    {
        if (table.Count == 0 || chance == 0 || itemId is not null && !table.Any(row => row.ItemId == itemId))
            return 0;
        var total = table.Sum(row => (decimal)row.Weight);
        if (!Probability(chance) || total <= 0 || fortune is not (>= -100 and <= 100_000) || !Probability(doubling))
            return null;
        var quantityFactor = 1m + (decimal)fortune.Value / 100m;
        var value = 0m;
        foreach (var row in table)
        {
            if (itemId is not null && row.ItemId != itemId)
                continue;
            if (row.Weight <= 0 || row.Minimum < 0 || row.Maximum < row.Minimum || (long)row.Maximum - row.Minimum > 100_000)
                return null;
            var sum = 0m;
            for (long quantity = row.Minimum; quantity <= row.Maximum; quantity++)
                sum += decimal.Floor(quantity * quantityFactor);
            value += row.Weight * (itemId is null ? row.SellValue : 1m) * sum / ((long)row.Maximum - row.Minimum + 1);
        }
        return (decimal)chance!.Value * value / total * (1 + (decimal)doubling!.Value);
    }

    public static ThievingOdds? RareOdds(string itemId, double? success, double? gate, IReadOnlyList<ThievingLootRow> rows)
    {
        var weight = rows.Sum(row => (decimal)row.Weight);
        if (!Probability(success) || !Probability(gate) || weight <= 0)
            return null;
        var matching = rows.Where(row => row.ItemId == itemId).Sum(row => (decimal)row.Weight);
        var conditional = (decimal)gate!.Value * matching / weight;
        return new(conditional, conditional * (decimal)success!.Value);
    }

    private static bool Probability(double? value) => value is >= 0 and <= 1;
}
