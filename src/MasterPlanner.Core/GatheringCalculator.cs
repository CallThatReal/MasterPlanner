// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;

namespace MasterPlanner.Core;

internal static class GatheringCalculator
{
    internal sealed record Estimate(long? Cycles, decimal? Output, TimeSpan? Duration, IReadOnlyList<ProductionDataGap> Gaps)
    {
        public decimal TrapsRequired { get; init; }
        public decimal ExpectedTrapsConsumed { get; init; }
        public long BaitRequired { get; init; }
        public long OvergrowthSpent { get; init; }
        public long? MiningHitsRequired { get; init; }
        public bool IsApproximate { get; init; }
        internal decimal? DependableOutput { get; init; }
        internal DiscreteRewardStoppingTime.Bounds? FishingMilliseconds { get; init; }
        public double? AgilityPaidEntries { get; init; }
        public double? AgilityEntryBudget { get; init; }
    }

    public static Estimate Calculate(GatheringActivitySnapshot activity, decimal shortage, bool conservative,
        long reservedBait = 0, decimal? availableTraps = null, bool countActions = false, bool noPreservation = false,
        long? availableHuntingBait = null, bool countWoodcuttingDamage = false,
        bool countGoldValue = false, long reservedOvergrowth = 0, bool requireFailureFreeCapture = false,
        string? requiredHuntingBaitId = null, System.Threading.CancellationToken cancellationToken = default, int fishingWorkLimit = 160_000)
    {
        if (countWoodcuttingDamage)
        {
            var damageDuration = activity.Cycle is WoodcuttingCycle tree && shortage is > 0 and <= long.MaxValue
                ? GetDuration(activity.RawHitInterval, HitsPerTree(tree, conservative, (long)shortage), 1) : null;
            return damageDuration is { } time
                ? new Estimate(null, shortage, time, [])
                : new Estimate(null, null, null, [new(activity.ActivityId, "Effective Woodcutting damage timing is unavailable.")]);
        }
        if (activity.Cycle is MiningCycle mining)
            return CalculateMining(activity, mining, shortage, conservative, countActions, countGoldValue);
        if (activity.Cycle is FishingCycle fishing)
            return CalculateFishing(activity, fishing, shortage, conservative, reservedBait, countActions, countGoldValue, cancellationToken, fishingWorkLimit);
        if (activity.Cycle is HuntingCycle hunt)
            return CalculateHunting(activity, hunt, shortage, conservative, availableTraps, countActions,
                noPreservation, availableHuntingBait, countGoldValue, requireFailureFreeCapture, requiredHuntingBaitId, cancellationToken);
        if (activity.Cycle is ThievingCycle thieving)
            return CalculateThieving(activity, thieving, shortage, conservative, countGoldValue);
        if (activity.Cycle is AgilityCycle agility)
            return AgilityCourseCalculator.Calculate(activity.ActivityId, agility, shortage, conservative);
        if (countGoldValue && activity.Cycle is not WoodcuttingCycle)
            return new Estimate(null, null, null, [new(activity.ActivityId, "Effective gathering rewards are unavailable.")]);
        if (activity.Cycle is WoodcuttingCycle wood &&
            (countGoldValue || !countActions && wood.Rewards is not null))
            return CalculateWoodcuttingRewards(activity, wood, shortage, conservative, countGoldValue,
                reservedOvergrowth);

        var gaps = new List<ProductionDataGap>();
        var yield = activity.Cycle switch
        {
            WoodcuttingCycle when countActions => 1m,
            _ => GetYield(activity, conservative)
        };
        if (yield is not > 0)
        {
            if (gaps.Count == 0)
                gaps.Add(new(activity.ActivityId, conservative ? "The guaranteed gathering yield is unavailable." :
                    activity.ExpectedYieldLimitation ?? "The expected gathering yield is unavailable."));
            return new Estimate(null, null, null, gaps.AsReadOnly());
        }

        if (GetCycleCount(shortage, yield.Value) is not { } cycles)
        {
            gaps.Add(new(activity.ActivityId, "The gathering quantity exceeds the supported range."));
            return new Estimate(null, null, null, gaps.AsReadOnly());
        }

        var duration = GetDuration(activity.RawHitInterval, HitsPerCycle(activity.Cycle, conservative), cycles);
        if (duration is null)
            gaps.Add(new(activity.ActivityId, "Gathering duration is unavailable for the effective interval or cycle mechanics."));
        return new Estimate(cycles, cycles * yield.Value, duration, gaps.AsReadOnly());
    }

    private static Estimate CalculateThieving(GatheringActivitySnapshot activity, ThievingCycle cycle, decimal target,
        bool conservative, bool goldValue)
    {
        var gaps = new List<ProductionDataGap>();
        var itemYield = cycle.ItemYield;
        if (cycle.SameAreaRewardsUnresolved && (goldValue || itemYield is not null))
            gaps.Add(new(activity.ActivityId, "Estimate excludes Ko’s extra pickpocket rewards."));
        if (cycle.FailureCanDamage)
            gaps.Add(new(activity.ActivityId, "Failed attempts can deal damage. Food and survival are not estimated."));
        if (conservative && itemYield is not null)
            return Unavailable("A guaranteed Thieving item yield is unavailable.");
        if (cycle.Success is not (> 0 and <= 1) || conservative && (cycle.Success != 1 || goldValue))
            return Unavailable("A supported Thieving success rate is unavailable.");
        var firstDrop = target is > 0 and <= 1 ? itemYield?.FirstDrop : null;
        if (firstDrop is null && itemYield is not null && (itemYield.PerSuccess is not >= 0 || itemYield.PerCompletion is not >= 0))
            return Unavailable("Effective Thieving item rewards are unavailable.");
        var failure = 1 - cycle.Success.Value;
        var interval = cycle.Interval;
        if (failure > 0 && cycle.StunAvoidance != 1)
            interval = IsProbability(cycle.StunAvoidance) && cycle.StunInterval is >= 0
                ? interval + failure * (1 - cycle.StunAvoidance) * cycle.StunInterval : null;
        if (firstDrop is not null)
        {
            if (firstDrop.PerSuccess is not (>= 0 and <= 1) || firstDrop.PerCompletion is not (>= 0 and <= 1))
                return Unavailable("The chance of receiving the first Thieving item is unavailable.");
            var success = (decimal)cycle.Success.Value;
            var hit = firstDrop.PerSuccess.Value;
            decimal? firstDropAttempts = null;
            if (cycle.Heist is null || firstDrop.PerCompletion == 0)
            {
                if (hit * success is > 0 and var probability)
                    firstDropAttempts = 1 / probability;
            }
            else if (cycle.Heist is { MaxStages: > 0 and <= 100_000 } path && path.CurrentStage >= 0 &&
                path.CurrentStage < path.MaxStages && IsProbability(path.SkipChance))
            {
                var skip = (decimal)path.SkipChance!.Value;
                // One segment ends at the first award or at heist completion. An empty completion starts a fresh heist.
                var prior = (Actions: 0m, Hit: firstDrop.PerCompletion.Value);
                var previous = prior;
                var first = prior;
                for (var left = 1; left <= path.MaxStages; left++)
                {
                    var next = (
                        Actions: 1 + (1 - hit) * ((1 - skip) * previous.Actions + skip * prior.Actions),
                        Hit: hit + (1 - hit) * ((1 - skip) * previous.Hit + skip * prior.Hit));
                    prior = previous;
                    previous = next;
                    if (left == path.MaxStages - path.CurrentStage)
                        first = next;
                }
                if (previous.Hit > 0 && previous.Hit * success * long.MaxValue >= (1 - first.Hit) * previous.Actions)
                    firstDropAttempts = (first.Actions + (1 - first.Hit) * previous.Actions / previous.Hit) / success;
            }
            if (firstDropAttempts is not (> 0 and <= long.MaxValue))
                return Unavailable("Expected attempts for the first Thieving item are unavailable.");
            var firstDuration = GetDuration(interval, (double)firstDropAttempts.Value, 1);
            if (firstDuration is null)
                gaps.Add(new(activity.ActivityId, "Effective attempt or stun timing is unavailable."));
            return new((long)decimal.Ceiling(firstDropAttempts.Value), 1, firstDuration, gaps.AsReadOnly());
        }
        if (cycle.Heist is { } heist && (itemYield is null || itemYield.PerCompletion > 0))
        {
            if (heist.MaxStages is not (> 0 and <= 100_000) || heist.CurrentStage < 0 ||
                heist.CurrentStage >= heist.MaxStages || !conservative && !IsProbability(heist.SkipChance))
                return Unavailable("Effective heist stages or stage skip chance are unavailable.");

            var stages = heist.MaxStages.Value;
            var firstStages = stages - heist.CurrentStage;
            var skip = conservative ? 0m : (decimal)heist.SkipChance!.Value;
            // E[n] = 1 + (1 - skip) E[n - 1] + skip E[n - 2], with a final single stage always taking one success.
            // The difference between consecutive expectations obeys D[n] = 1 - skip D[n - 1].
            decimal successes = 0, first = 0, difference = 0;
            for (var remaining = 1; remaining <= stages; remaining++)
            {
                difference = 1 - skip * difference;
                successes += difference;
                if (remaining == firstStages)
                    first = successes;
            }

            var perSuccess = itemYield is null ? cycle.GoldPerSuccess : itemYield.PerSuccess;
            var completion = itemYield is null ? heist.CompletionGold : itemYield.PerCompletion;
            var firstYield = goldValue || itemYield is not null ? first * perSuccess + completion : 1m;
            var fullYield = goldValue || itemYield is not null ? successes * perSuccess + completion : 1m;
            if (firstYield is not >= 0 || fullYield is not > 0)
                return Unavailable("Effective heist rewards are unavailable for this target.");
            if ((target <= firstYield.Value ? 0L : GetCycleCount(target - firstYield.Value, fullYield.Value)) is not { } additional)
                return Unavailable("Effective heist rewards are unavailable for this target.");
            var expectedAttempts = (double)(first + additional * successes) / cycle.Success.Value;
            if (expectedAttempts >= (double)long.MaxValue)
                return Unavailable("The heist forecast exceeds the supported range.");
            var heistDuration = GetDuration(interval, expectedAttempts, 1);
            if (heistDuration is null)
                gaps.Add(new(activity.ActivityId, "Effective attempt or stun timing is unavailable."));
            return new((long)Math.Ceiling(expectedAttempts), firstYield + additional * fullYield, heistDuration, gaps.AsReadOnly());
        }

        var yield = (decimal)cycle.Success.Value * (itemYield is not null ? itemYield.PerSuccess : goldValue ? cycle.GoldPerSuccess : 1m);
        if (yield is not > 0 || GetCycleCount(target, yield.Value) is not { } attempts)
            return Unavailable("Effective Thieving rewards are unavailable for this target.");
        var duration = GetDuration(interval, 1, attempts);
        if (duration is null)
            gaps.Add(new(activity.ActivityId, "Effective attempt or stun timing is unavailable."));
        return new(attempts, yield * attempts, duration, gaps.AsReadOnly());

        Estimate Unavailable(string reason) => new(null, null, null, [.. gaps, new(activity.ActivityId, reason)]);
    }

    private static Estimate CalculateWoodcuttingRewards(GatheringActivitySnapshot activity, WoodcuttingCycle wood,
        decimal target, bool conservative, bool goldValue, long reservedOvergrowth)
    {
        Estimate Missing(string reason) => new(null, null, null, [new(activity.ActivityId, reason)]);

        if (wood.Rewards is not { } rewards || goldValue && !rewards.HasCompleteRewardTable)
            return Missing("Effective Woodcutting rewards are unavailable.");
        if (!conservative && activity.ExpectedYieldLimitation is { } limitation)
            return Missing(limitation);
        var rows = rewards.Entries.Where(row => goldValue ? row.BaseSellValueGp > 0 : row.ItemId == activity.ItemId).ToArray();
        if (rows.Length == 0)
            return Missing("This activity has no eligible Woodcutting rewards.");

        var hits = HitsPerTree(wood, conservative);
        if (hits is null && rows.Any(row => row.Cadence == GatheringRewardCadence.OnHit &&
                (conservative ? row.Chance == 1 : row.Chance != 0)))
            return Missing("Effective Woodcutting hit counts are unavailable for rewards earned per hit.");

        var doubling = conservative ? 0 : activity.RawDoubling;
        if (!IsProbability(doubling))
            return Missing("Effective Woodcutting doubling chance is unavailable.");

        var stacks = Math.Max(0, rewards.OvergrowthStacks - reservedOvergrowth);
        var depletedYield = Yield(overgrown: false);
        var boostedYield = stacks > 0 ? Yield(overgrown: true) : depletedYield;
        if (boostedYield is null || depletedYield is null)
            return Missing("Effective Woodcutting reward quantities, chances or Overgrowth bonuses are unavailable.");

        var boostedCuts = boostedYield > 0
            ? Math.Min(stacks, GetCycleCount(target, boostedYield.Value) ?? long.MaxValue) : 0;
        var boostedOutput = boostedCuts * boostedYield.Value;
        var remaining = target - boostedOutput;
        var depletedCuts = remaining <= 0 ? 0 : depletedYield > 0 ? GetCycleCount(remaining, depletedYield.Value) : null;
        if (depletedCuts is null || depletedCuts > long.MaxValue - boostedCuts)
            return Missing(conservative ? "The target cannot be reached with guaranteed Woodcutting rewards."
                : "The target cannot be reached with the available Woodcutting rewards.");

        var cuts = boostedCuts + depletedCuts.Value;
        var duration = GetDuration(activity.RawHitInterval, hits, cuts);
        return new Estimate(cuts, boostedOutput + depletedCuts.Value * depletedYield.Value, duration,
            duration is null ? [new(activity.ActivityId, "Effective Woodcutting duration is unavailable.")] : [])
        {
            OvergrowthSpent = Math.Min(stacks, cuts),
            IsApproximate = !conservative
        };

        decimal? Yield(bool overgrown)
        {
            decimal total = 0;
            foreach (var row in rows)
            {
                if (!IsProbability(row.Chance) || row.Quantity < 0)
                    return null;
                if (row.Chance == 0 || conservative && row.Chance < 1)
                    continue;

                // Snapshot quantities already include active Overgrowth. Strip only its attributable bonus.
                if (!overgrown && (row.OvergrowthQuantity is not >= 0 || row.OvergrowthQuantity > row.Quantity))
                    return null;
                var quantity = overgrown ? row.Quantity : row.Quantity - row.OvergrowthQuantity!.Value;
                var doublable = row.Cadence == GatheringRewardCadence.PrimaryProduct ? activity.DoublableYield : quantity;
                if (doubling > 0 && (doublable is not >= 0 || doublable > quantity))
                    return null;
                var opportunities = row.Cadence == GatheringRewardCadence.OnHit ? (decimal)hits!.Value : 1m;
                total += opportunities * ExpectedReward(row, quantity, doublable.GetValueOrDefault(),
                    (decimal)doubling!.Value, conservative) * (goldValue ? row.BaseSellValueGp : 1m);
            }
            return total;
        }
    }

    private static decimal ExpectedReward(GatheringReward reward, int quantity, int doublable,
        decimal doubling, bool conservative) => conservative
        ? reward.Chance == 1 ? quantity : 0
        : (decimal)reward.Chance * (quantity + (reward.EligibleForDoubling ? doublable * doubling : 0));

    private static long? GetCycleCount(decimal shortage, decimal yield)
    {
        if (yield < 1m && yield * long.MaxValue < shortage)
            return null;
        var count = Math.Max(1m, decimal.Ceiling(shortage / yield));
        return count <= long.MaxValue && yield <= decimal.MaxValue / count ? (long)count : null;
    }

    private static Estimate CalculateHunting(GatheringActivitySnapshot activity, HuntingCycle hunt, decimal shortage,
        bool conservative, decimal? availableTraps, bool countActions, bool noPreservation, long? availableBait,
        bool countGoldValue, bool requireFailureFreeCapture, string? requiredBaitId, System.Threading.CancellationToken cancellationToken)
    {
        if (hunt.Limitation is { } limitation)
            return Unavailable(limitation);
        var requireBait = requiredBaitId is not null;
        if (requireBait && hunt.Bait?.ItemId != requiredBaitId)
            return Unavailable("Effective trapping statistics with the required bait are unavailable.");
        if (hunt.TrapItemId is null && !hunt.TraplessEnabled)
            return Unavailable("No compatible trap is selected and Trapless Hunting is disabled.");
        if (countGoldValue && (hunt.RewardLimitation is not null || hunt.Rewards is null))
            return Unavailable(hunt.RewardLimitation ?? "Effective Hunting GP rewards are unavailable.");
        if (!countActions && (activity.EffectiveYield is not > 0 || !IsProbability(hunt.RawRewardChance) || hunt.RawRewardChance == 0))
            return Unavailable("The effective Hunting reward quantity or chance is unavailable.");
        if (hunt.RawTrappingSuccessChance is not { } chance)
            return Unavailable("Effective trapping success chance is unreadable.");
        if (!IsProbability(chance) || chance == 0)
            return Unavailable("Effective trapping success chance must be greater than zero and at most 100%.");
        if (conservative && (chance != 1 || !countActions && hunt.RawRewardChance != 1))
            return Unavailable("The trapping attempt or reward is not guaranteed.");

        var yield = countActions ? 1m : activity.EffectiveYield!.Value * (decimal)hunt.RawRewardChance!.Value;
        if (yield <= 0 || GetCycleCount(shortage, yield) is not { } captures)
            return Unavailable("The Hunting quantity exceeds the supported range.");
        if (hunt.RawSurveyInterval is not { } survey || !double.IsFinite(survey) || survey < 0)
            return Unavailable("The effective surveying interval is missing or invalid.");
        if (hunt.RawSurveySuccessChance is not { } surveyChance || !IsProbability(surveyChance))
            return Unavailable("Effective surveying success chance is missing or invalid.");
        var surveyFailure = 1 - surveyChance;
        var surveyActions = conservative && surveyFailure > 0 ? 3 : 1 + surveyFailure + surveyFailure * surveyFailure;
        if (HuntingInterval(hunt.TrappingInterval, conservative) is not { } trapInterval)
            return Unavailable("The effective unbaited trapping interval range is missing or invalid.");

        var attemptsPerCapture = 1d;
        var failureBonus = 0d;
        if (chance < 1)
        {
            if (hunt.RawConsecutiveFailureBonus is not { } bonus)
                return Unavailable(hunt.ConsecutiveFailureBonusLimitation ?? "The selected trap's consecutive-failure bonus is unreadable.");
            if (!IsProbability(bonus))
                return Unavailable("The selected trap's consecutive-failure bonus is outside the supported probability range.");
            if (ExpectedHuntingAttempts(chance, bonus) is not { } attempts)
                return Unavailable("Expected trapping attempts could not be calculated within the supported range.");
            failureBonus = bonus;
            attemptsPerCapture = attempts;
        }

        if (hunt.JournalLimitation is { } journalLimitation)
            return Unavailable(journalLimitation);
        if (hunt.Bait is { } supply && (!requireBait && availableBait is null || supply.ItemId == hunt.TrapItemId))
            return Unavailable(availableBait is null ? "The selected Hunting bait stock is unreadable."
                : "Using the same item as both Hunting bait and a trap is unsupported.");
        HuntingProgressionForecaster.Forecast? forecast = null;
        if (countGoldValue && hunt.Journal is null)
            return Unavailable("Hunting journal rewards could not be forecast.");
        if ((requireFailureFreeCapture || requireBait) && hunt.Journal is null)
            return Unavailable("Hunting journal progression is unavailable for this objective.");
        // Every capture takes at least one attempt. The full journal forecast cannot
        // rescue a recursive route that already exceeds its trap supply at that floor.
        var trapPreservation = conservative || noPreservation ? 0 : hunt.RawTrapPreservation;
        if (!countActions && hunt.TrapItemId is not null && availableTraps is { } available &&
            trapPreservation is >= 0 and <= 1 &&
            Math.Floor(available) < Math.Max(1, decimal.Ceiling(captures * (1m - (decimal)trapPreservation.Value))))
            return Unavailable("The selected trap stock does not cover the expected trap requirement.");
        if (hunt.Journal is { } journal &&
            (requireFailureFreeCapture || requireBait || countGoldValue || hunt.IsDiscovered != true || journal.FutureLevels.Count > 0))
        {
            forecast = HuntingProgressionForecaster.Calculate(hunt, journal, countGoldValue ? long.MaxValue : captures,
                Math.Max(0, availableBait ?? 0), conservative, countGoldValue ? (double)shortage : null,
                requireFailureFreeCapture, requireBait, cancellationToken);
            if (forecast is null)
                return Unavailable("A progression-aware Hunting estimate is unavailable for the effective stats or journal inputs.");
            if (countGoldValue)
                captures = forecast.Value.Hunts;
        }

        var totalAttempts = forecast?.Attempts ?? captures * attemptsPerCapture;
        var trapsRequired = 0m;
        var trapsConsumed = 0m;
        var gaps = new List<ProductionDataGap>();
        const string trapAcquisitionExcluded = "Time to obtain traps not included.";
        var trackingTime = 0d;
        if (forecast is not null)
        {
            if (forecast.Value.Approximate)
                gaps.Add(new(activity.ActivityId, "Approximate estimate"));
        }
        else if (hunt.IsDiscovered == true)
        {
            if (hunt.TrackingSteps is not { Minimum: >= 0 } steps || steps.Maximum < steps.Minimum)
                return Unavailable("The effective tracking step range is missing or invalid.");
            var skip = conservative ? 0 : hunt.RawSkipTrackingStepChance;
            if (steps.Maximum > 1 && !IsProbability(skip))
                return Unavailable("Effective tracking step skip chance is missing or invalid.");
            var trackInterval = steps.Maximum == 0 ? 0 : HuntingInterval(hunt.TrackingInterval, conservative);
            if (trackInterval is not { } interval)
                return Unavailable("The effective tracking interval range is missing or invalid.");

            var initialActions = conservative ? steps.Maximum : ExpectedTrackingActions(steps.Minimum, steps.Maximum, skip ?? 0);
            var retryActions = 0d;
            if (attemptsPerCapture > 1 && steps.Minimum > 0)
            {
                if (hunt.RawTrappingReattemptChance is not { } reattempt || !IsProbability(reattempt))
                    return Unavailable("Effective trapping reattempt chance is missing or invalid.");
                retryActions = (attemptsPerCapture - 1) * (1 - reattempt) *
                    ExpectedTrackingActions(steps.Minimum, steps.Minimum, skip ?? 0);
            }
            trackingTime = (initialActions + retryActions) * interval;
        }
        else
        {
            gaps.Add(new(activity.ActivityId, hunt.IsDiscovered == false
                ? "Hunting timing is unavailable until the animal is discovered. The first-discovery transition is unverified."
                : "Hunting timing is unavailable because the animal's discovery state is unreadable."));
        }
        if (hunt.TrapItemId is not null)
        {
            var preservation = conservative || noPreservation ? 0 : hunt.RawTrapPreservation;
            if (!IsProbability(preservation))
                return Unavailable("Effective trap preservation is unavailable.");
            if (availableTraps is null)
                return Unavailable("The selected trap stock is unavailable.");
            // A fresh route must be able to start even with guaranteed preservation.
            if (!double.IsFinite(totalAttempts) || totalAttempts > (double)decimal.MaxValue / 2)
                return Unavailable("The expected trapping supply exceeds the supported range.");
            trapsConsumed = decimal.Ceiling((decimal)totalAttempts * (1m - (decimal)preservation!.Value));
            trapsRequired = Math.Max(1m, trapsConsumed);
            if (Math.Floor(availableTraps.Value) < trapsRequired)
            {
                if (!countActions)
                    return Unavailable("The selected trap stock does not cover the expected trap requirement.");
                if (hunt.IsDiscovered == true || forecast is not null)
                    gaps.Add(new(activity.ActivityId, trapAcquisitionExcluded));
            }
        }

        var trappingTime = totalAttempts * trapInterval;
        var baitRequired = 0L;
        if (requireBait)
        {
            if (!double.IsFinite(totalAttempts) || totalAttempts >= long.MaxValue)
                return Unavailable("The expected bait requirement exceeds the supported range.");
            baitRequired = (long)Math.Ceiling(totalAttempts);
            if (availableBait is { } stock && stock < baitRequired)
            {
                var bothShort = gaps.Remove(new(activity.ActivityId, trapAcquisitionExcluded));
                gaps.Add(new(activity.ActivityId, bothShort ? "Time to obtain traps and bait not included."
                    : "Time to obtain bait not included."));
            }
        }
        else if (forecast is { } projected && availableBait is > 0)
        {
            baitRequired = projected.Bait >= availableBait.Value ? availableBait.Value : (long)Math.Ceiling(projected.Bait);
            if (totalAttempts > availableBait.Value)
                gaps.Add(new(activity.ActivityId, "Hunting continues when bait runs out."));
        }
        else if (forecast is null && hunt.Bait is { } bait)
        {
            if (bait.ItemId == hunt.TrapItemId)
                return Unavailable("Using the same item as both Hunting bait and a trap is unsupported.");
            if (availableBait is null)
                return Unavailable("The selected Hunting bait stock is unreadable.");
            if (availableBait > 0)
            {
                if (HuntingInterval(bait.BaitedInterval, conservative) is not { } baitedInterval)
                    return Unavailable("The effective baited trapping interval is unavailable.");
                if (ExpectedBaitedAttempts(captures, availableBait.Value, chance, failureBonus, totalAttempts) is not { } covered)
                    return Unavailable("The Hunting bait-exhaustion distribution exceeds the supported calculation size.");

                baitRequired = covered >= availableBait.Value ? availableBait.Value : (long)Math.Ceiling(covered);
                trappingTime += covered * (baitedInterval - trapInterval);
                if (hunt.IsDiscovered == true && totalAttempts > availableBait.Value)
                    gaps.Add(new(activity.ActivityId, "Hunting continues when bait runs out."));
            }
        }

        var duration = hunt.IsDiscovered == true || forecast is not null
            ? GetDuration(forecast?.Milliseconds ?? captures * (surveyActions * survey + trackingTime) + trappingTime, 1, 1)
            : null;
        if ((hunt.IsDiscovered == true || forecast is not null) && duration is null)
            return Unavailable("The Hunting duration exceeds the supported range.");
        var output = countGoldValue && forecast is { Gold: var gold } ? (decimal)gold : captures * yield;
        return new Estimate(captures, output, duration, gaps.AsReadOnly())
            { TrapsRequired = trapsRequired, ExpectedTrapsConsumed = trapsConsumed, BaitRequired = baitRequired,
                IsApproximate = forecast?.Approximate == true };

        Estimate Unavailable(string reason) => new(null, null, null, [new(activity.ActivityId, reason)]);
    }

    internal static double? ExpectedHuntingAttempts(double chance, double failureBonus)
    {
        if (failureBonus == 0)
            return 1 / chance;

        var survival = 1d;
        var expected = 0d;
        for (var failures = 0; failures < 100_000; failures++)
        {
            expected += survival;
            var success = Math.Min(1, chance + failures * failureBonus);
            survival *= 1 - success;
            if (survival == 0)
                return expected;
            // Use the current chance to bound the remaining tail from above.
            if (survival / success < 1e-12)
                return expected + survival / success;
        }
        return null;
    }

    internal static double? ExpectedBaitedAttempts(long captures, long bait, double chance, double failureBonus, double totalAttempts,
        int workLimit = 12_000_000, System.Threading.CancellationToken cancellationToken = default)
    {
        if (bait <= captures || chance == 1)
            return Math.Min(bait, captures);
        var extra = bait - captures;
        // Each capture requires one success. Compute the truncated distribution of failures
        // before those successes and subtract the expected unused part of the bait stock.
        var maximumFailures = failureBonus > 0 ? Math.Ceiling((1 - chance) / failureBonus) : double.PositiveInfinity;
        if (extra / (double)captures >= maximumFailures)
            return totalAttempts;
        // The attempt distribution is bounded above by geometric attempts at the fresh chance.
        // Its exponential moment bounds the expected attempts beyond the available bait stock.
        const double tailTolerance = 1e-9;
        var tilt = chance / (2 * (1 - chance));
        var logTilt = double.LogP1(tilt);
        var logTailBound = captures * Math.Log(2) - extra * logTilt - Math.Log(tilt);
        if (logTailBound < Math.Log(tailTolerance))
            return Math.Max(captures, totalAttempts - tailTolerance);
        const int binLimit = 250_000;
        if (extra > binLimit || captures > workLimit)
            return null;
        var bins = (int)extra; // Failure totals >= bins consume all available bait.
        if (captures * bins > workLimit)
            return null;
        var distribution = new double[bins];
        var next = new double[bins];
        distribution[0] = 1;
        if (failureBonus == 0)
        {
            // Repeated convolution with a geometric distribution, using its one-step recurrence.
            for (var capture = 0; capture < captures; capture++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                next[0] = chance * distribution[0];
                for (var failures = 1; failures < bins; failures++)
                    next[failures] = chance * distribution[failures] + (1 - chance) * next[failures - 1];
                (distribution, next) = (next, distribution);
            }
        }
        else
        {
            var single = new List<double>();
            var survival = 1d;
            for (var failures = 0; failures < bins && survival > 0; failures++)
            {
                var success = Math.Min(1, chance + failures * failureBonus);
                single.Add(survival * success);
                survival *= 1 - success;
            }
            if (captures * bins * (double)single.Count > workLimit)
                return null;
            for (var capture = 0; capture < captures; capture++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Array.Clear(next);
                for (var failures = 0; failures < bins; failures++)
                {
                    if (distribution[failures] == 0)
                        continue;
                    for (var added = 0; added < Math.Min(single.Count, bins - failures); added++)
                        next[failures + added] += distribution[failures] * single[added];
                }
                (distribution, next) = (next, distribution);
            }
        }
        var unused = 0d;
        for (var failures = 0; failures < bins; failures++)
            unused += (bins - failures) * distribution[failures];
        return Math.Clamp(bait - unused, captures, Math.Max(captures, Math.Min(bait, totalAttempts)));
    }

    internal static double ExpectedTrackingActions(int minimum, int maximum, double skip)
    {
        var meanSteps = (minimum + (double)maximum) / 2;
        if (skip == 0)
            return meanSteps;

        // Average the closed form of A(n) = 1 + (1 - skip) A(n - 1) + skip A(n - 2)
        // over the inclusive uniform step roll. The last step cannot be skipped.
        var denominator = 1 + skip;
        var outcomes = (long)maximum - minimum + 1;
        var meanPower = Math.Pow(-skip, minimum) * (1 - Math.Pow(-skip, outcomes)) / (denominator * outcomes);
        return meanSteps / denominator + skip * (1 - meanPower) / (denominator * denominator);
    }

    private static double? HuntingInterval((double Minimum, double Maximum)? interval, bool conservative) =>
        interval is { Minimum: >= 0 } range && double.IsFinite(range.Maximum) && range.Maximum >= range.Minimum
            ? conservative ? range.Maximum : range.Minimum + (range.Maximum - range.Minimum) / 2 : null;
    private static Estimate CalculateFishing(GatheringActivitySnapshot activity, FishingCycle fishing, decimal target,
        bool conservative, long reservedBait, bool countActions, bool goldValue,
        System.Threading.CancellationToken token, int workLimit)
    {
        Estimate Unavailable(string reason) => new(null, null, null, [new(activity.ActivityId, reason)]);

        if (fishing.Limitation is { } limitation)
            return Unavailable(limitation);
        if (!conservative && !goldValue)
            return ExpectedFishingItems(activity, fishing, target, reservedBait, countActions, token, workLimit);

        var rates = fishing.Rates;
        var baitedCasts = 0L;
        var baitUsed = 0L;
        var baitedOutput = 0m;
        TimeSpan? baitedDuration = TimeSpan.Zero;
        if (fishing.Bait is { Stock: > 0 } bait)
        {
            if (bait.MaximumUnitsPerCast is not > 0)
                return Unavailable("Maximum bait consumption per cast is unavailable.");
            if (bait.UnbaitedRates is not { } unbaited)
                return Unavailable("Fishing stats without the selected bait could not be verified.");

            var coveredCasts = Math.Max(0, bait.Stock - reservedBait) / bait.MaximumUnitsPerCast.Value;
            if (coveredCasts > 0)
            {
                if (Yield(rates) is not { } baitedYield)
                    return Unavailable("Fishing rewards with the selected bait are unavailable.");
                baitedCasts = baitedYield > 0 ? Math.Min(coveredCasts, GetCycleCount(target, baitedYield) ?? long.MaxValue) : coveredCasts;
                baitUsed = baitedCasts * bait.MaximumUnitsPerCast.Value;
                baitedOutput = baitedCasts * baitedYield;
                baitedDuration = GetDuration(FishingInterval(rates, conservative), 1, baitedCasts);
            }
            rates = unbaited;
        }

        if (baitedOutput >= target)
            return Finish(baitedCasts, baitedOutput, baitedDuration);

        if (Yield(rates) is not { } yield)
            return Unavailable("Effective Fishing rewards or chances are unavailable.");
        if (yield <= 0)
            return Unavailable("The target has no supported Fishing yield.");
        if (GetCycleCount(target - baitedOutput, yield) is not { } casts || casts > long.MaxValue - baitedCasts)
            return Unavailable("The Fishing target exceeds the supported range.");

        var unbaitedDuration = GetDuration(FishingInterval(rates, conservative), 1, casts);
        var duration = baitedDuration is { } first && unbaitedDuration is { } later && first.Ticks <= long.MaxValue - later.Ticks
            ? first + later : (TimeSpan?)null;
        return Finish(baitedCasts + casts, baitedOutput + casts * yield, duration);

        decimal? Yield(FishingRates phase) => FishingYield(activity.ItemId, fishing, phase, conservative, countActions, goldValue);
        Estimate Finish(long count, decimal output, TimeSpan? time) => new(count, output, time,
            time is null ? [new(activity.ActivityId, "Gathering duration is unavailable for the effective intervals.")] : [])
        { BaitRequired = baitUsed, IsApproximate = goldValue && !conservative };
    }

    private static Estimate ExpectedFishingItems(GatheringActivitySnapshot activity, FishingCycle fishing, decimal target,
        long reservedBait, bool countActions, System.Threading.CancellationToken token, int workLimit)
    {
        Estimate Unavailable(string reason) => new(null, null, null, [new(activity.ActivityId, reason)]);
        if (target is <= 0 or > long.MaxValue)
            return Unavailable("The Fishing target exceeds the supported range.");

        var ordinary = fishing.Rates;
        var unitsPerCast = 0;
        long coverage = 0;
        if (fishing.Bait is { Stock: > 0 } bait)
        {
            if (bait.MaximumUnitsPerCast is not > 0)
                return Unavailable("Maximum bait consumption per cast is unavailable.");
            if (bait.UnbaitedRates is not { } unbaited)
                return Unavailable("Fishing stats without the selected bait could not be verified.");
            unitsPerCast = bait.MaximumUnitsPerCast.Value;
            coverage = Math.Max(0, bait.Stock - reservedBait) / unitsPerCast;
            ordinary = unbaited;
        }

        var boosted = coverage > 0 ? FishingPayouts(activity.ItemId, fishing, fishing.Rates, countActions) : [];
        var payouts = FishingPayouts(activity.ItemId, fishing, ordinary, countActions);
        if (boosted is null || payouts is null && coverage == 0)
            return Unavailable("Effective Fishing rewards or chances are unavailable.");
        if (DiscreteRewardStoppingTime.Estimate((long)decimal.Ceiling(target), payouts ?? [], boosted, coverage,
            workLimit, token) is not { } forecast)
            return Unavailable("The target has no supported Fishing yield.");

        var attempts = forecast.Boosted.Midpoint + forecast.Ordinary.Midpoint;
        if (!double.IsFinite(attempts) || attempts >= long.MaxValue)
            return Unavailable("The Fishing target exceeds the supported range.");
        var head = forecast.Boosted.Upper == 0 ? 0 : FishingInterval(fishing.Rates, false);
        var tail = forecast.Ordinary.Upper == 0 ? 0 : FishingInterval(ordinary, false);
        DiscreteRewardStoppingTime.Bounds? bounds = head is { } boostedInterval && tail is { } ordinaryInterval
            ? new(forecast.Boosted.Lower * boostedInterval + forecast.Ordinary.Lower * ordinaryInterval,
                forecast.Boosted.Upper * boostedInterval + forecast.Ordinary.Upper * ordinaryInterval)
            : null;
        var ticks = bounds?.Midpoint * TimeSpan.TicksPerMillisecond;
        var duration = ticks is >= 0 and < long.MaxValue ? TimeSpan.FromTicks((long)Math.Ceiling(ticks.Value)) : (TimeSpan?)null;
        var approximate = bounds is { IsExact: false };
        return new Estimate((long)Math.Ceiling(attempts), forecast.DependableOutput, duration,
            duration is null ? [new(activity.ActivityId, "Gathering duration is unavailable for the effective intervals.")] :
            approximate ? [new(activity.ActivityId, "Fishing time is approximate for this target and bait supply.")] : [])
        {
            BaitRequired = forecast.ReservedBoostedAttempts * unitsPerCast, FishingMilliseconds = bounds,
            DependableOutput = forecast.DependableOutput,
            IsApproximate = approximate
        };
    }

    private static DiscreteRewardStoppingTime.Payout[]? FishingPayouts(string item, FishingCycle fishing,
        FishingRates rates, bool countActions)
    {
        if (FishingOutcomes(fishing, rates, false) is not { } outcomes)
            return null;
        if (countActions)
            return [new(1, (double)outcomes.TotalFishChance)];
        if (!IsProbability(rates.RawDoubling))
            return null;

        var rewards = new List<DiscreteRewardStoppingTime.Payout>();
        var doubling = (decimal)rates.RawDoubling!.Value;
        foreach (var (catchOption, probability) in outcomes.Fish)
        {
            if (catchOption.ItemId != item)
                continue;
            var count = (long)catchOption.MaximumQuantity - catchOption.MinimumQuantity + 1;
            // Only native bounded inclusive quantity ranges are supported. Avoid expanding a malformed table.
            if (count > 4096 || rewards.Count + 2 * count > 8192)
                return null;
            var weight = probability / count;
            for (long quantity = catchOption.MinimumQuantity; quantity <= catchOption.MaximumQuantity; quantity++)
            {
                rewards.Add(new(quantity, (double)(weight * (1 - doubling))));
                if (doubling != 0)
                    rewards.Add(new(2 * quantity, (double)(weight * doubling)));
            }
        }
        return rewards.ToArray();
    }

    private static decimal? FishingYield(string itemId, FishingCycle fishing, FishingRates rates, bool conservative,
        bool countActions, bool goldValue)
    {
        if (FishingOutcomes(fishing, rates, conservative) is not { } outcomes)
            return null;
        if (countActions && !goldValue)
            return conservative
                ? (rates.RawFishChance == 1 ? 1 : 0)
                : outcomes.TotalFishChance;
        if (!conservative && !IsProbability(rates.RawDoubling))
            return null;
        var doubling = conservative ? 0m : (decimal)rates.RawDoubling!.Value;
        if (!goldValue)
            return rates.RawFishChance == 1 &&
                outcomes.Fish.All(outcome => outcome.Catch.ItemId == itemId)
                ? outcomes.Fish.Min(outcome => outcome.Catch.MinimumQuantity) : 0;

        if (outcomes.Junk is not { } junk || rates.SpecialRewards is not { } specials ||
            (!conservative && specials.Any(reward => reward.Chance > 0) && !IsProbability(rates.RawSecondSpecialChance)))
            return null;
        decimal junkValue = 0;
        if (junk > 0)
        {
            if (fishing.JunkSellValueGp is not { } price || rates.RawJunkConversion is not (>= 0 and <= int.MaxValue))
                return null;
            var conversion = (decimal)rates.RawJunkConversion.Value;
            junkValue = conversion > 0 ? price * conversion : price * (1 + doubling);
            // Current native conversion sources yield whole GP. Fractional native payout rounding is unverified.
            if (conversion > 0 && decimal.Truncate(junkValue) != junkValue)
                return null;
        }

        if (specials.Any(reward => reward.Quantity < 0 || !IsProbability(reward.Chance)))
            return null;
        decimal specialValue = 0;
        decimal noSpecial = 1;
        decimal? minimumSpecial = null;
        foreach (var reward in specials.Where(reward => reward.Chance > 0).OrderBy(reward => reward.Chance))
        {
            specialValue += noSpecial * ExpectedReward(reward, reward.Quantity, reward.Quantity, doubling, conservative: false) *
                reward.BaseSellValueGp;
            minimumSpecial = Math.Min(minimumSpecial ?? decimal.MaxValue, reward.Quantity * reward.BaseSellValueGp);
            noSpecial *= 1 - (decimal)reward.Chance;
            if (noSpecial == 0)
                break;
        }
        if (!conservative)
            return outcomes.Fish.Sum(outcome => outcome.Probability * MeanQuantity(outcome.Catch) * outcome.Catch.BaseSellValueGp) *
                (1 + doubling) + junk * junkValue +
                (specialValue == 0 ? 0 : specialValue * (1 + (decimal)rates.RawSecondSpecialChance!.Value));

        var ordinaryValues = outcomes.Fish.Select(outcome => outcome.Catch.MinimumQuantity * outcome.Catch.BaseSellValueGp);
        if (junk > 0)
            ordinaryValues = ordinaryValues.Append(junkValue);
        if ((decimal)rates.RawFishChance!.Value + junk < 1)
            ordinaryValues = ordinaryValues.Append(0);
        return ordinaryValues.DefaultIfEmpty().Min() + (noSpecial == 0 ? minimumSpecial.GetValueOrDefault() : 0);

        static decimal MeanQuantity(FishingCatch fish) => ((decimal)fish.MinimumQuantity + fish.MaximumQuantity) / 2;
    }

    private static ((FishingCatch Catch, decimal Probability)[] Fish, decimal TotalFishChance, decimal? Junk)? FishingOutcomes(
        FishingCycle fishing, FishingRates rates, bool conservative)
    {
        if (!IsProbability(rates.RawFishChance) ||
            fishing.Catches.Any(catchOption => catchOption.Weight < 0 ||
                catchOption.MinimumQuantity < 0 || catchOption.MaximumQuantity < catchOption.MinimumQuantity))
            return null;
        var catches = fishing.Catches.Where(fish => fish.Weight > 0).ToArray();
        var totalWeight = catches.Sum(fish => (decimal)fish.Weight);
        if (totalWeight == 0)
            return null;

        var fishChance = (decimal)rates.RawFishChance!.Value;
        decimal? junk = IsProbability(rates.RawJunkChance) ? (decimal)rates.RawJunkChance!.Value : fishChance == 1 ? 0m : null;
        if (junk is { } measured && Math.Abs(fishChance + measured - 1) <= 0.000000000001m)
            junk = 1 - fishChance;
        if (fishChance + junk > 1)
            return null;
        decimal redrawFactor = 1;
        decimal keep = 0;
        if (!conservative && fishing.PriorityItemId is { } priority)
        {
            var weight = catches.Where(fish => fish.ItemId == priority).Sum(fish => (decimal)fish.Weight);
            if (weight == 0)
                return null;
            keep = fishChance * weight / totalWeight;
            redrawFactor = 1 - keep;
            junk *= redrawFactor;
        }
        else if (!conservative && fishChance != 1 && junk != 0 && rates.RawJunkRerollChance != 0)
        {
            if (junk is null || !IsProbability(rates.RawJunkRerollChance))
                return null;
            var reroll = junk.Value * (decimal)rates.RawJunkRerollChance!.Value;
            redrawFactor += reroll;
            junk = junk.Value - reroll * (1 - junk.Value);
        }

        var outcomes = catches.Select(fish => (Catch: fish, Probability: fishChance * fish.Weight / totalWeight *
            (redrawFactor + (keep > 0 && fish.ItemId == fishing.PriorityItemId ? 1 : 0))))
            .Where(outcome => outcome.Probability > 0).ToArray();
        return (outcomes, keep + fishChance * redrawFactor, junk);
    }

    private static double? FishingInterval(FishingRates rates, bool conservative) =>
        FishingBaitRates.CastInterval(rates.RawMinimumInterval, rates.RawMaximumInterval, conservative);

    private static decimal? GetYield(GatheringActivitySnapshot activity, bool conservative)
    {
        if (activity.EffectiveYield is not > 0)
            return null;
        if (conservative)
            return activity.EffectiveYield.Value;
        if (activity.ExpectedYieldLimitation is not null || !IsProbability(activity.RawDoubling))
            return null;
        if (activity.RawDoubling == 0)
            return activity.EffectiveYield.Value;
        if (activity.DoublableYield is not >= 0 || activity.DoublableYield > activity.EffectiveYield)
            return null;

        // Flat extra product is added after doubling and remains outside the roll.
        return activity.EffectiveYield.Value + activity.DoublableYield.Value * (decimal)activity.RawDoubling!.Value;
    }

    private static Estimate CalculateMining(GatheringActivitySnapshot activity, MiningCycle rock, decimal target,
        bool conservative, bool countActions, bool goldValue)
    {
        Estimate Unavailable(string reason) => new(null, null, null, [new(activity.ActivityId, reason)]);
        var hits = HitsPerRock(rock, conservative);
        var usesPrimaryReward = !countActions || goldValue;
        if (usesPrimaryReward && !conservative)
        {
            if (activity.ExpectedYieldLimitation is { } limitation)
                return Unavailable(limitation);
            if (!IsProbability(activity.RawDoubling))
                return Unavailable("Effective Mining doubling chance is unavailable or invalid.");
            if (!IsProbability(rock.RawShatterChance))
                return Unavailable("Effective Mining Shatter chance is unavailable or invalid.");
            if (!IsProbability(rock.RawExtraProductChance))
                return Unavailable("Effective Mining extra-product chance is unavailable or invalid.");
        }
        decimal? yield = usesPrimaryReward ? PrimaryYield() : 1m;
        if (goldValue)
        {
            if (rock.Rewards is not { } rewards)
                return Unavailable("Effective Mining rewards are unavailable.");
            if (rewards.Limitation is { } limitation)
                return Unavailable(limitation);
            if (hits is not (>= 1 and <= long.MaxValue) && rewards.Entries.Any(row =>
                    row.Cadence == GatheringRewardCadence.OnHit && row.BaseSellValueGp > 0 &&
                    (conservative ? row.Chance == 1 : row.Chance > 0)))
                return Unavailable("Effective Mining hit counts are unavailable for per-hit rewards.");
            yield *= rewards.PrimarySellValueGp;
            foreach (var row in rewards.Entries)
            {
                if (row.Quantity < 0 || !IsProbability(row.Chance))
                    return Unavailable("Effective Mining bonus quantities or chances are unavailable.");
                if (row.Chance == 0 || row.BaseSellValueGp == 0 || conservative && row.Chance < 1)
                    continue;
                var opportunities = row.Cadence == GatheringRewardCadence.OnHit ? (decimal)hits!.Value : 1m;
                var doubling = conservative ? 0 : (decimal)(activity.RawDoubling ?? 0);
                yield += opportunities * ExpectedReward(row, row.Quantity, row.Quantity, doubling, conservative) * row.BaseSellValueGp;
            }
        }

        if (yield is not > 0)
            return Unavailable(activity.ExpectedYieldLimitation ?? "Effective Mining output or modifier chances are unavailable.");
        if (GetCycleCount(target, yield.Value) is not { } breaks)
            return Unavailable("The Mining target exceeds the supported range.");

        var duration = GetDuration(activity.RawHitInterval, hits, breaks);
        long? requiredHits = null;
        if (rock.SightingsLogs is not null && hits is >= 1 and < (double)long.MaxValue)
        {
            var hitsPerBreak = (decimal)hits.Value;
            if (hitsPerBreak <= (decimal)long.MaxValue / breaks)
                requiredHits = (long)decimal.Ceiling(hitsPerBreak * breaks);
        }
        if (rock.SightingsLogs is not null && requiredHits is null)
            return Unavailable("The required Mining sightings logs could not be estimated.");
        return new Estimate(breaks, breaks * yield.Value, duration,
            duration is null ? [new(activity.ActivityId, "Effective Mining duration is unavailable.")] : [])
        {
            MiningHitsRequired = requiredHits
        };

        decimal? PrimaryYield()
        {
            if (activity.EffectiveYield is not > 0)
                return null;
            if (conservative)
                return activity.EffectiveYield.Value;
            var quantity = activity.EffectiveYield.Value;
            var extra = (decimal)rock.RawExtraProductChance!.Value;
            var multiplier = (1m + (decimal)activity.RawDoubling!.Value) * (1m + 2m * (decimal)rock.RawShatterChance!.Value);
            if (multiplier == 1)
                return quantity + extra;
            if (activity.DoublableYield is not >= 0 || activity.DoublableYield > quantity)
                return null;

            // Keep unverified flat bonuses outside the multipliers. The extra-product roll is applied before both.
            var baseQuantity = activity.DoublableYield.Value;
            return quantity - baseQuantity + (baseQuantity + extra) * multiplier;
        }
    }

    private static double? HitsPerCycle(GatheringCycle? cycle, bool conservative) => cycle switch
    {
        WoodcuttingCycle tree => HitsPerTree(tree, conservative),
        _ => null
    };

    internal static double? HitsPerTree(WoodcuttingCycle tree, bool conservative, long? damageTarget = null)
    {
        if (tree.Health is not > 0)
            return null;

        var health = tree.Health.Value;
        var target = damageTarget ?? health;
        if (conservative || health == 1)
            return target;
        if (damageTarget is null)
            return WoodcuttingRewardHitModel(tree)?.Hits;

        if (!IsProbability(tree.RawDoubleDamage) || !IsProbability(tree.RawInstantCut) || !IsProbability(tree.RawWeakSpot))
            return null;

        var doubleDamage = tree.RawDoubleDamage!.Value;
        var instantCut = tree.RawInstantCut!.Value;
        var weakSpot = tree.RawWeakSpot!.Value;
        // The tooltip describes 3 + 10% of max HP. Round down while the game's rounding is unverified.
        var weakSpotDamage = 3 + health / 10;
        var fullTrees = Math.DivRem(target, health, out var finalDamage);
        // Each broken tree credits at most its HP. The last tree only needs to reach the remaining objective damage.
        var doubleDamageHits = SumHits(2, doubleDamage);
        var weakSpotHits = SumHits(weakSpotDamage, weakSpot);
        var instantCutHits = instantCut == 0 ? target : fullTrees * CappedAttempts(instantCut, health) +
            (finalDamage == 0 ? 0 : CappedAttempts(instantCut, finalDamage));

        // Credit one standalone speedup while the interaction between rolls is unverified.
        return Math.Min(instantCutHits, Math.Min(doubleDamageHits, weakSpotHits));

        double SumHits(int boostedDamage, double chance) =>
            (fullTrees == 0 ? 0 : fullTrees * ExpectedDamageHits(health, boostedDamage, chance)) +
            (finalDamage == 0 ? 0 : ExpectedDamageHits((int)finalDamage, boostedDamage, chance));
    }

    internal static (int Damage, double Chance, double Hits)? WoodcuttingRewardHitModel(WoodcuttingCycle tree)
    {
        if (tree.Health is not > 0)
            return null;
        var health = tree.Health.Value;
        if (health == 1)
            return (1, 0, 1);
        if (!IsProbability(tree.RawDoubleDamage) || !IsProbability(tree.RawInstantCut) || !IsProbability(tree.RawWeakSpot))
            return null;

        // Match the established strongest standalone modifier for a full cut.
        var instant = tree.RawInstantCut!.Value;
        var best = (Damage: health, Chance: instant, Hits: ExpectedDamageHits(health, health, instant));
        var doubled = tree.RawDoubleDamage!.Value;
        var doubleHits = ExpectedDamageHits(health, 2, doubled);
        if (doubleHits < best.Hits)
            best = (2, doubled, doubleHits);
        var weak = tree.RawWeakSpot!.Value;
        var weakDamage = 3 + health / 10;
        var weakHits = ExpectedDamageHits(health, weakDamage, weak);
        return weakHits < best.Hits ? (weakDamage, weak, weakHits) : best;
    }

    private static double ExpectedDamageHits(int health, int boostedDamage, double chance)
    {
        if (chance == 0)
            return health;
        if (chance == 1)
            return Math.Ceiling(health / (double)boostedDamage);
        if (boostedDamage >= health)
            return CappedAttempts(chance, health);

        // E(h) = 1 + (1-p)E(h-1) + pE(max(0,h-d)). Store only the last d results.
        var history = new double[boostedDamage];
        var previous = 0d;
        for (var remaining = 0; remaining < health; remaining++)
        {
            var slot = (remaining + 1) % boostedDamage;
            previous = 1 + (1 - chance) * previous + chance * history[slot];
            history[slot] = previous;
        }
        return previous;
    }

    private static double? HitsPerRock(MiningCycle rock, bool conservative)
    {
        if (!IsProbability(rock.RawBreakChance) || !IsProbability(rock.RawMinimumProspecting))
            return null;

        var chance = rock.RawBreakChance!.Value;
        var start = rock.RawMinimumProspecting!.Value;
        const decimal breakThreshold = 0.9999m;
        if (start >= (double)breakThreshold || chance == 1)
            return 1;
        if (chance == 0)
            return null;

        // A failed hit advances the bar by the break chance. The cap forces the final hit to break the rock.
        // Use decimal for ordinary values so rounding cannot add a hit at an exact threshold.
        var decimalChance = (decimal)chance;
        var decimalRemaining = breakThreshold - (decimal)start;
        var cappedHits = decimalChance == 0 || decimalRemaining == 0
            ? Math.Max(1, Math.Ceiling(((double)breakThreshold - start) / chance))
            : (double)Math.Max(1m, decimal.Ceiling(decimalRemaining / decimalChance));
        return conservative ? cappedHits : CappedAttempts(chance, cappedHits);
    }

    private static double CappedAttempts(double chance, double cap) =>
        chance == 1 || cap == 1 ? 1 : -double.ExpM1(cap * double.LogP1(-chance)) / chance;

    private static TimeSpan? GetDuration(double? interval, double? hits, long cycles)
    {
        if (interval is not { } milliseconds || !double.IsFinite(milliseconds) || milliseconds < 0 ||
            hits is not { } hitsPerCycle || !double.IsFinite(hitsPerCycle) || hitsPerCycle < 1)
            return null;

        var ticks = Math.Ceiling(milliseconds * hitsPerCycle * cycles * TimeSpan.TicksPerMillisecond);
        return ticks < (double)long.MaxValue ? TimeSpan.FromTicks((long)ticks) : null;
    }

    private static bool IsProbability(double? value) => value is >= 0 and <= 1;
}
