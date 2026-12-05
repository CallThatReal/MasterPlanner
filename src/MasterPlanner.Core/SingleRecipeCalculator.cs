// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;

using MasterPlanner.Core;

namespace MasterPlanner.Core;

public static class SingleRecipeCalculator
{
    internal const string UnverifiedMultiProductCredit = "Mastery credit for recipes that can award multiple products is unverified.";

    public static ProductionPlanEstimates Calculate(ProductionTarget target, EffectiveArtisanRecipeSnapshot recipe,
        ProductionInventory inventory, bool noPreservation = false)
    {
        if (target.Quantity == 0)
        {
            var complete = new ProductionEstimate([], null, TimeSpan.Zero, [])
            {
                CraftsRequired = 0,
                Outputs = [new(target.ItemId, 0)]
            };
            return new ProductionPlanEstimates(complete, complete);
        }

        return new ProductionPlanEstimates(
            Estimate(target.ItemId, target.Quantity, recipe, inventory, conservative: false,
                unit: target.Unit, noPreservation: noPreservation, sacrificialAnvil: target.SacrificialAnvil),
            Estimate(target.ItemId, target.Quantity, recipe, inventory, conservative: true, unit: target.Unit,
                sacrificialAnvil: target.SacrificialAnvil));
    }

    internal static ProductionEstimate Estimate(string itemId, decimal quantity, EffectiveArtisanRecipeSnapshot recipe,
        ProductionInventory? inventory, bool conservative, bool omitDuration = false,
        ProductionTargetUnit unit = ProductionTargetUnit.Items, bool noPreservation = false,
        SacrificialAnvilValue? sacrificialAnvil = null)
    {
        var gaps = new List<ProductionDataGap>();
        if (recipe.Stats is not { } stats)
        {
            gaps.Add(new(recipe.RecipeId, "Effective recipe statistics are unavailable."));
            return new ProductionEstimate(null, null, null, gaps.AsReadOnly());
        }
        if (unit == ProductionTargetUnit.SingleProductItems && HasMultipleOutputs(stats.Products))
        {
            gaps.Add(new(recipe.RecipeId, UnverifiedMultiProductCredit));
            return new ProductionEstimate(null, null, null, gaps.AsReadOnly());
        }

        var doubling = conservative ? 0m : Probability(stats.RawDoubling);
        var success = SuccessFactor(stats.Cooking, conservative);
        var yields = stats.Products?.GroupBy(product => product.ItemId, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => success == 0m ? 0m : Yield(group, doubling, conservative) * success,
                StringComparer.Ordinal);
        if (success is null)
            gaps.Add(new(recipe.RecipeId, "Cooking success chance is unavailable."));
        else if (conservative && success == 0m)
            gaps.Add(new(recipe.RecipeId, "Cooking can fail, so the output has no finite conservative craft count."));
        var crafts = sacrificialAnvil is { } anvil
            ? RequiredSacrificialCrafts(itemId, stats, anvil, doubling, conservative, recipe.RecipeId, gaps)
            : unit switch
        {
            ProductionTargetUnit.CompletedCrafts => RoundCraftCount(quantity, 1, recipe.RecipeId, gaps),
            ProductionTargetUnit.CreditedSteps => RequiredCraftsForSteps(quantity, stats.Steps, recipe.RecipeId, gaps),
            _ => RequiredCrafts(itemId, quantity, recipe.RecipeId, yields, conservative, gaps)
        };
        decimal? expectedAttempts = crafts;
        RewardLots? reward = null;
        if (!conservative && sacrificialAnvil is null && crafts > 0 &&
            unit is ProductionTargetUnit.Items or ProductionTargetUnit.SingleProductItems &&
            stats.Products?.Where(product => product.ItemId == itemId && product.Quantity > 0 &&
                product.RawChance != 0).ToArray() is [var product] &&
            Probability(product.RawChance) is > 0 and var chance && success is > 0 && doubling is { } doubleChance)
        {
            reward = new(decimal.Ceiling(quantity / product.Quantity), chance * success.Value, doubleChance);
            expectedAttempts = ExpectedRewardAttempts(reward.Value);
            crafts = expectedAttempts is { } count ? (long)decimal.Ceiling(count) : null;
            if (crafts is null)
                gaps.Add(new(recipe.RecipeId, "The required craft count exceeds the supported range."));
        }
        var outputs = sacrificialAnvil is not null ? [] : yields?.Select(yield => new ProductionOutputEstimate(yield.Key,
            ProjectQuantity(yield.Key, yield.Value, expectedAttempts, gaps))).ToArray();
        // In Herblore each production attempt is one bottling tick, including in a partial batch.
        var materials = MaterialEstimates(stats, recipe.RecipeId, inventory, crafts, conservative || noPreservation, gaps);
        var herblore = stats.Herblore;
        var brewing = herblore is null ? null : ReadBrewingEstimate(herblore, recipe.RecipeId, crafts, gaps);
        var duration = omitDuration ? null : herblore is not null && brewing is not null
            ? BrewingDuration(herblore, recipe.RecipeId, brewing, gaps, expectedAttempts,
                reward is { } lots && expectedAttempts is { } attempts && herblore.BottlesPerBatch is > 0 and var size
                    ? ExpectedBrewingBatches(lots, size, attempts) : null)
            : Duration(stats, recipe.RecipeId, expectedAttempts, conservative, gaps);
        return new ProductionEstimate(materials, null, duration, gaps.AsReadOnly())
        {
            CraftsRequired = crafts,
            Brewing = brewing,
            Outputs = outputs is null ? null : Array.AsReadOnly(outputs)
        };
    }

    private readonly record struct RewardLots(decimal Required, decimal Chance, decimal Doubling);

    private static decimal? ExpectedRewardAttempts(RewardLots reward)
    {
        var d = reward.Doubling;
        var lots = reward.Required;
        // Condition on a successful reward first. Each reward advances by one or two lots.
        // The recurrence E[n] = 1 + (1-d)E[n-1] + dE[n-2] has this closed form.
        var awarded = d switch
        {
            0 => lots,
            1 => decimal.Ceiling(lots / 2),
            _ when lots == 1 => 1,
            _ => lots / (1 + d) + d * (1 - (lots % 2 == 0 ? 1 : -1) *
                (decimal)Math.Pow((double)d, (double)lots)) / ((1 + d) * (1 + d))
        };
        return reward.Chance > 0 && awarded <= long.MaxValue * reward.Chance ? awarded / reward.Chance : null;
    }

    private static decimal ExpectedBrewingBatches(RewardLots reward, int size, decimal attempts)
    {
        if (size == 1)
            return attempts;
        if (reward.Chance == 1 && reward.Doubling is 0 or 1)
            return decimal.Ceiling(attempts / size);
        // Bound phase-state work independently of the target. Beyond the limit, the
        // approximation differs from the true expected batch count by less than one batch.
        const int phaseStateLimit = 65_536;
        if (reward.Required > phaseStateLimit / size || reward.Chance < 0.000001m)
            return decimal.Ceiling(attempts / size);

        var previous = new decimal[size];
        var twicePrevious = new decimal[size];
        var current = new decimal[size];
        var noReward = 1 - reward.Chance;
        var single = reward.Chance * (1 - reward.Doubling);
        var doubled = reward.Chance * reward.Doubling;
        for (var lots = 1; lots <= (int)reward.Required; lots++)
        {
            var weight = 1m;
            var first = 1m;
            for (var phase = 0; phase < size; phase++)
            {
                var next = (phase + 1) % size;
                current[phase] = single * previous[next] + doubled * twicePrevious[next];
                first += weight * current[phase];
                weight *= noReward;
            }
            // A full cycle without progress returns to the same state at the next batch start.
            current[0] = first / (1 - weight);
            for (var phase = size - 1; phase > 0; phase--)
                current[phase] += noReward * current[(phase + 1) % size];
            (twicePrevious, previous, current) = (previous, current, twicePrevious);
        }
        return previous[0];
    }

    internal static bool HasMultipleOutputs(IReadOnlyList<RecipeProduct>? products) =>
        products?.Where(product => product.Quantity > 0 && product.RawChance > 0).Skip(1).Any() == true;

    private static long? RequiredSacrificialCrafts(string itemId, EffectiveArtisanRecipeStats stats,
        SacrificialAnvilValue anvil, decimal? doubling, bool conservative, string recipeId, List<ProductionDataGap> gaps)
    {
        if (stats.Products?.Where(product => product.Quantity > 0 && product.RawChance > 0).ToArray() is not [var output] ||
            output.ItemId != itemId || Probability(output.RawChance) is not { } chance || doubling is null ||
            anvil is not { BaseSellValue: > 0, RemainingGp: >= 0, BonusChance: >= 0 and <= 1, BonusMultiplier: >= 1 })
        {
            gaps.Add(new(recipeId, "Sacrificial Anvil mastery value is unavailable for this recipe."));
            return null;
        }
        if (conservative && chance != 1)
        {
            gaps.Add(new(recipeId, "Sacrificial Anvil has no guaranteed eligible output."));
            return null;
        }
        try
        {
            var normal = (decimal)output.Quantity * anvil.BaseSellValue;
            var bonusChance = conservative ? 0 : anvil.BonusChance;
            // Round each awarded lot to whole GP before weighting ordinary and doubled outcomes.
            decimal Credit(decimal value) => value + bonusChance * (decimal.Floor(value * anvil.BonusMultiplier) - value);
            var credited = chance * ((1 - doubling.Value) * Credit(normal) + doubling.Value * Credit(2 * normal));
            return RoundCraftCount(anvil.RemainingGp, credited, recipeId, gaps);
        }
        catch (OverflowException)
        {
            gaps.Add(new(recipeId, "Sacrificial Anvil mastery value exceeds the supported range."));
            return null;
        }
    }

    internal static BrewingEstimate ReadBrewingEstimate(HerbloreBrewingSnapshot stats, string recipeId, long? ticks,
        List<ProductionDataGap> gaps)
    {
        if (stats.BottlesPerBatch is not > 0)
        {
            gaps.Add(new(recipeId, "Effective Herblore bottling count per batch is unavailable."));
            return new BrewingEstimate(ticks, null);
        }

        return new BrewingEstimate(ticks, ticks is { } count
            ? (long)Math.Ceiling((decimal)count / stats.BottlesPerBatch.Value) : null);
    }

    internal static TimeSpan? BrewingDuration(HerbloreBrewingSnapshot stats, string recipeId, BrewingEstimate estimate,
        List<ProductionDataGap> gaps, decimal? expectedBottles = null, decimal? expectedBatches = null)
    {
        if (stats.RawPreparingInterval is not { } prepare || !ValidInterval(prepare) ||
            stats.RawHeatingInterval is not { } heat || !ValidInterval(heat) ||
            stats.RawStirringInterval is not { } stir || !ValidInterval(stir) ||
            stats.RawBottlingInterval is not { } bottle || !ValidInterval(bottle))
        {
            gaps.Add(new(recipeId, "One or more effective Herblore phase intervals are unavailable."));
            return null;
        }
        if (estimate.Batches is not { } batches || estimate.BottlingTicks is not { } bottles)
            return null;

        // Start from a fresh batch. Each additional batch repeats all three setup phases.
        var maxMilliseconds = (decimal)long.MaxValue / TimeSpan.TicksPerMillisecond;
        var batchCount = expectedBatches ?? batches;
        var bottleCount = expectedBottles ?? bottles;
        var milliseconds = (prepare + heat + stir) * (double)batchCount + bottle * (double)bottleCount;
        if (milliseconds <= (double)maxMilliseconds)
        {
            var durationTicks = decimal.Ceiling((((decimal)prepare + (decimal)heat + (decimal)stir) * batchCount +
                (decimal)bottle * bottleCount) * TimeSpan.TicksPerMillisecond);
            if (durationTicks <= long.MaxValue)
                return TimeSpan.FromTicks((long)durationTicks);
        }
        gaps.Add(new(recipeId, "The Herblore production duration exceeds the supported range."));
        return null;

        static bool ValidInterval(double interval) => double.IsFinite(interval) && interval >= 0;
    }

    private static long? RequiredCraftsForSteps(decimal quantity, int? steps, string recipeId, List<ProductionDataGap> gaps)
    {
        if (steps is > 0)
            return RoundCraftCount(quantity, steps.Value, recipeId, gaps);

        gaps.Add(new(recipeId, "Mastery steps credited per completed craft are unavailable."));
        return null;
    }

    private static decimal? SuccessFactor(CookingOutcomeSnapshot? cooking, bool conservative)
    {
        if (cooking is null)
            return 1m;

        var success = Probability(cooking.RawSuccessChance);
        return conservative && success < 1m ? 0m : success;
    }

    private static decimal? Yield(IEnumerable<RecipeProduct> products, decimal? doubling, bool conservative)
    {
        decimal total = 0;
        foreach (var product in products)
        {
            if (product.Quantity < 0)
                return null;
            if (product.Quantity == 0)
                continue;

            var chance = Probability(product.RawChance);
            if (chance is null)
                return null;
            total += product.Quantity * (conservative ? (chance == 1m ? 1m : 0m) : chance.Value);
        }

        return total == 0 ? 0 : total * (1 + doubling);
    }

    private static long? RequiredCrafts(string itemId, decimal quantity, string recipeId,
        IReadOnlyDictionary<string, decimal?>? yields, bool conservative, List<ProductionDataGap> gaps)
    {
        if (yields is null || !yields.TryGetValue(itemId, out var yield) || yield is null)
        {
            gaps.Add(new(recipeId, $"Output per craft for {itemId} is unavailable."));
            return null;
        }

        if (yield == 0)
        {
            gaps.Add(new(recipeId, conservative ? $"No guaranteed output for {itemId}." :
                $"Expected output for {itemId} is zero."));
            return null;
        }

        return RoundCraftCount(quantity, yield.Value, recipeId, gaps);
    }

    private static long? RoundCraftCount(decimal quantity, decimal yield, string recipeId, List<ProductionDataGap> gaps)
    {
        if (yield < 1m && yield * long.MaxValue < quantity)
        {
            gaps.Add(new(recipeId, "The required craft count exceeds the supported range."));
            return null;
        }

        var required = decimal.Ceiling(quantity / yield);
        if (required <= long.MaxValue)
            return (long)required;

        gaps.Add(new(recipeId, "The required craft count exceeds the supported range."));
        return null;
    }

    private static IReadOnlyList<ProductionMaterialEstimate>? MaterialEstimates(EffectiveArtisanRecipeStats stats, string recipeId,
        ProductionInventory? inventory, long? crafts, bool noPreservation, List<ProductionDataGap> gaps)
    {
        var consumptionFactor = noPreservation ? 1m : ItemConsumptionFactor(stats);
        var materials = new List<ProductionMaterialEstimate>();
        if (stats.ItemCosts is null)
        {
            gaps.Add(new(recipeId, "Item costs are unavailable."));
        }
        else
        {
            AddMaterials(stats.ItemCosts.Select(cost => (cost.ItemId, (decimal)cost.Quantity)), ProductionMaterialKind.Item,
                consumptionFactor, inventory is null ? null : inventory.GetItemQuantity, crafts, materials, gaps);
        }

        if (stats.CurrencyCosts is null)
        {
            gaps.Add(new(recipeId, "Currency costs are unavailable."));
        }
        else
        {
            // The game's item preservation rule does not establish how currency costs are treated.
            var currencyFactor = consumptionFactor == 1m ? 1m : (decimal?)null;
            AddMaterials(stats.CurrencyCosts.Select(cost => (cost.CurrencyId, (decimal)cost.Quantity)), ProductionMaterialKind.Currency,
                currencyFactor, inventory is null ? null : inventory.GetCurrencyQuantity, crafts, materials, gaps);
        }

        return stats.ItemCosts is null && stats.CurrencyCosts is null ? null : materials.AsReadOnly();
    }

    internal static bool PreservationAffectsCosts(EffectiveArtisanRecipeStats stats) =>
        (stats.ItemCosts?.Any(cost => cost.Quantity > 0) == true ||
         stats.CurrencyCosts?.Any(cost => cost.Quantity > 0) == true) && ItemConsumptionFactor(stats) != 1m;

    private static decimal? ItemConsumptionFactor(EffectiveArtisanRecipeStats stats)
    {
        var normalConsumption = 1 - Probability(stats.RawPreservation);
        if (stats.Cooking is not { } cooking)
            return normalConsumption;

        var success = Probability(cooking.RawSuccessChance);
        var failureConsumption = 1 - Probability(cooking.RawPreservationOnFailure);
        if (success == 1m)
            return normalConsumption;
        if (success == 0m)
            return failureConsumption;

        return success * normalConsumption + (1 - success) * failureConsumption;
    }

    private static void AddMaterials(IEnumerable<(string Id, decimal Quantity)> costs, ProductionMaterialKind kind,
        decimal? consumptionFactor, Func<string, long?>? getAvailable, long? crafts,
        List<ProductionMaterialEstimate> materials, List<ProductionDataGap> gaps)
    {
        foreach (var group in costs.GroupBy(cost => cost.Id, StringComparer.Ordinal))
        {
            var startingCost = group.Any(cost => cost.Quantity < 0) ? (decimal?)null : group.Sum(cost => cost.Quantity);
            var consumed = ProjectQuantity(group.Key, startingCost * consumptionFactor, crafts, gaps);
            var required = consumed;
            // The last attempt needs one complete set even if it ends up preserving it.
            if (crafts > 0 && startingCost is { } cost && consumptionFactor is { } factor && consumed is { } total)
            {
                var finalReserve = cost * (1 - factor);
                required = total <= decimal.MaxValue - finalReserve ? total + finalReserve : null;
                if (required is null)
                    gaps.Add(new(group.Key, "The projected quantity exceeds the supported range."));
            }
            var available = getAvailable?.Invoke(group.Key);
            if (getAvailable is not null && available is null)
                gaps.Add(new(group.Key, $"{kind} balance is unavailable."));

            // Preserve fractional expected consumption, but shortages are whole units.
            var shortage = required.HasValue && available.HasValue
                ? decimal.Ceiling(Math.Max(0, required.Value - available.Value))
                : (decimal?)null;
            materials.Add(new ProductionMaterialEstimate(kind, group.Key, required, available, shortage)
            {
                ConsumedQuantity = consumed
            });
        }
    }

    private static decimal? ProjectQuantity(string id, decimal? perCraft, decimal? crafts, List<ProductionDataGap> gaps)
    {
        if (perCraft is null)
        {
            gaps.Add(new(id, "Effective quantity per craft is unavailable."));
            return null;
        }

        if (crafts is null)
            return null;

        if (crafts > 0 && perCraft > decimal.MaxValue / crafts.Value)
        {
            gaps.Add(new(id, "The projected quantity exceeds the supported range."));
            return null;
        }

        return perCraft.Value * crafts.Value;
    }

    internal static TimeSpan? Duration(EffectiveArtisanRecipeStats stats, string recipeId, decimal? crafts,
        bool conservative, List<ProductionDataGap> gaps)
    {
        // At most one creation step is skipped per craft. A craft still takes at least one interval.
        var skippedSteps = conservative || stats.Steps == 1 ? 0m : Probability(stats.RawStepSkipping);
        if (stats.RawInterval is not { } interval || !double.IsFinite(interval) || interval < 0 ||
            stats.Steps is not > 0 || skippedSteps is null)
        {
            gaps.Add(new(recipeId, "Effective interval, step count, or step-skipping chance is unavailable."));
            return null;
        }

        if (crafts is null)
            return null;

        // Compare before converting to decimal to keep unusually large raw values out of arithmetic.
        var timedSteps = (stats.Steps.Value - skippedSteps.Value) * crafts.Value;
        if (timedSteps == 0)
            return TimeSpan.Zero;
        if (interval > (double)(long.MaxValue / timedSteps / TimeSpan.TicksPerMillisecond))
        {
            gaps.Add(new(recipeId, "The production duration exceeds the supported range."));
            return null;
        }

        var ticks = decimal.Ceiling((decimal)interval * timedSteps * TimeSpan.TicksPerMillisecond);
        if (ticks <= long.MaxValue)
            return TimeSpan.FromTicks((long)ticks);

        gaps.Add(new(recipeId, "The production duration exceeds the supported range."));
        return null;
    }

    private static decimal? Probability(double? value) =>
        value is >= 0 and <= 1 ? (decimal)value.Value : null;
}
