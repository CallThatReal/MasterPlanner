// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;

namespace MasterPlanner.Core;

internal static class HuntingProgressionForecaster
{
    internal readonly record struct Forecast(double Milliseconds, double Attempts, double Bait, bool Approximate = false, double Gold = 0)
    {
        internal long Hunts { get; init; }
        internal long? PotionCharges { get; init; }
        internal IReadOnlyDictionary<string, long>? FiniteSpent { get; init; }
        internal double ItemOutput { get; init; }
        internal double SkillXp { get; init; }
        internal double JournalXp { get; init; }
        internal bool Discovered { get; init; }
        internal Forecast Add(Forecast second, double probability = 1) =>
            new(Milliseconds + second.Milliseconds * probability, Attempts + second.Attempts * probability,
                Bait + second.Bait * probability, Approximate || second.Approximate, Gold + second.Gold * probability);
    }

    internal enum Phase { Survey, Track, Trap }
    // The first capture implies discovery for every descendant; targets survive level changes.
    internal readonly record struct State(long Captures, double Xp, bool Discovered, Phase Phase, int Steps, int Failures, long Bait,
        double? RetainedRareChance = null);
    internal sealed class Scratch
    {
        private const int ItemMemoLimit = 4096;
        private const int CutoffProofLimit = 512;
        private readonly record struct ItemKey(HuntingCycle Setup, HuntingJournalForecast Journal,
            long Captures, long Bait, bool Conservative, bool FailureFree, bool RequireBait);
        private readonly Dictionary<ItemKey, Forecast?> _itemForecasts = new();
        private readonly Queue<ItemKey> _itemInsertionOrder = new();
        private Dictionary<(HuntingCycle Setup, HuntingJournalForecast Journal, bool Conservative), long>? _cutoffMinimums;

        internal Dictionary<State, double> First { get; } = new();
        internal Dictionary<State, double> Second { get; } = new();
        internal int MemoHits { get; private set; }
        internal int MemoMisses { get; private set; }
        internal int CutoffProofHits { get; private set; }

        internal Forecast? ItemForecast(HuntingCycle setup, HuntingJournalForecast journal, long captures, long bait,
            bool conservative, bool failureFree, bool requireBait, System.Threading.CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var key = new ItemKey(setup, journal, captures, bait, conservative, failureFree, requireBait);
            if (_itemForecasts.TryGetValue(key, out var cached))
            {
                MemoHits++;
                return cached;
            }
            MemoMisses++;
            var result = Calculate(setup, journal, captures, bait, conservative, requireFailureFree: failureFree,
                requireBait: requireBait, cancellationToken: token, scratch: this, itemAcquisition: true);
            if (_itemForecasts.Count == ItemMemoLimit)
                _itemForecasts.Remove(_itemInsertionOrder.Dequeue());
            _itemForecasts.Add(key, result);
            _itemInsertionOrder.Enqueue(key);
            return result;
        }

        internal bool HasCutoffProof(HuntingCycle setup, HuntingJournalForecast journal, bool conservative, long captures)
        {
            if (_cutoffMinimums is null || !_cutoffMinimums.TryGetValue((setup, journal, conservative), out var minimum) ||
                captures < minimum)
                return false;
            CutoffProofHits++;
            return true;
        }

        internal void RecordCutoffProof(HuntingCycle setup, HuntingJournalForecast journal, bool conservative, long minimum)
        {
            var proofs = _cutoffMinimums ??= new();
            var key = (setup, journal, conservative);
            if (proofs.TryGetValue(key, out var previous))
                proofs[key] = Math.Min(previous, minimum);
            else if (proofs.Count < CutoffProofLimit)
                proofs.Add(key, minimum);
        }

        internal void Clear()
        {
            First.Clear();
            Second.Clear();
        }
    }
    private readonly record struct Timing((int Min, int Max) Steps, double Tracking, double Trapping, double Baited, double Chance,
        HuntingRewardRates? Rewards);

    internal static Forecast? Calculate(HuntingCycle hunt, HuntingJournalForecast journal, long captures, long bait, bool conservative,
        double? goldTarget = null, bool requireFailureFree = false, bool requireBait = false,
        System.Threading.CancellationToken cancellationToken = default, double? skillXpTarget = null, double baseAward = 0,
        Scratch? scratch = null, bool itemAcquisition = false, string? finiteItemId = null, double? finiteItemTarget = null,
        bool noPreservation = false)
    {
        if (hunt.IsDiscovered is not { } discovered || hunt.RawSurveyInterval is not { } survey ||
            hunt.RawSurveySuccessChance is not { } surveyChance || surveyChance is not (>= 0 and <= 1) ||
            (conservative ? 0 : hunt.RawSkipTrackingStepChance) is not { } skip || skip is not (>= 0 and <= 1) ||
            hunt.RawTrappingSuccessChance is not { } chance || chance is not (> 0 and <= 1) ||
            hunt.TrackingSteps is not { } steps || hunt.TrackingInterval is not { } track ||
            hunt.TrappingInterval is not { } trap)
            return null;
        var failureBonus = hunt.RawConsecutiveFailureBonus ?? 0;
        var reattempt = hunt.RawTrappingReattemptChance ?? 0;
        if (!double.IsFinite(survey) || survey < 0 || steps.Minimum < 0 || steps.Maximum < steps.Minimum ||
            !Valid(track) || !Valid(trap) || hunt.Bait is { } selectedBait && !Valid(selectedBait.BaitedInterval) ||
            journal.TrackingExperience < 0 || journal.CaptureExperience < 0)
            return null;
        if (chance < 1 && (hunt.RawConsecutiveFailureBonus is not (>= 0 and <= 1) ||
            hunt.RawTrappingReattemptChance is not (>= 0 and <= 1)))
            return null;
        var q = 1 - surveyChance;
        var surveyTime = survey * (conservative && q > 0 ? 3 : 1 + q + q * q);
        HuntingRewardMath? rewards = null;
        if (goldTarget is not null || finiteItemTarget is not null)
        {
            if (hunt.Rewards is not { } snapshot || !HuntingRewardMath.Valid(snapshot) || !ValidRewards(snapshot.Current))
                return null;
            foreach (var level in journal.FutureLevels)
                if (!ValidRewards(level.Rewards))
                    return null;
            rewards = new HuntingRewardMath(snapshot, surveyChance, conservative);
        }
        var potion = goldTarget is not null && hunt.Rewards?.Potion is { Equipped: > 0, Preservation: >= 0 and <= 1 } active
            ? active : null;
        var changesRewards = potion is not null && hunt.Rewards is { } nativeRewards &&
            (!nativeRewards.Products.SequenceEqual(potion.DepletedProducts) ||
                !nativeRewards.Findings.SequenceEqual(potion.DepletedFindings));
        var preservation = conservative ? 0 : potion?.Preservation ?? 0;
        var coverage = potion is null ? null : PotionCoverage(potion.Equipped, preservation, cancellationToken);
        var primaryValues = new Dictionary<(int Level, bool Depleted), double>();
        var initial = ToTiming(steps, track, trap, hunt.Bait?.BaitedInterval, chance, rewards is null ? null : hunt.Rewards!.Current);
        var levels = journal.FutureLevels;
        var trackCutoff = itemAcquisition && scratch is not null && captures > 0 && bait == 0 && hunt.Bait is null &&
            !requireFailureFree && !requireBait && goldTarget is null && skillXpTarget is null;
        long? cutoffMinimum = null;
        // A bait-required plan assumes replenishment before any unbaited attempt.
        // Price every attempt at the baited interval and leave finite-bait state unused.
        if (requireBait)
        {
            if (hunt.Bait is null)
                return null;
            foreach (var level in levels)
                if (level.BaitedInterval is not { } interval || !Valid(interval))
                    return null;
            bait = 0;
        }
        var lastThreshold = levels.Count == 0 ? journal.Experience : levels[^1].Experience;
        if (hunt.FiniteEquipment is { } finite)
            return Finite(finite);
        if (hunt.CreditPreparation && hunt.Rewards is { } preparationRewards)
            return Finite(new([], [new(0, 0, 0, 0, preparationRewards.Products, preparationRewards.Findings)]));
        if (skillXpTarget is { } goal)
            return Train(goal);
        if (goldTarget is null)
        {
            if (trackCutoff && scratch!.HasCutoffProof(hunt, journal, conservative, captures))
            {
                cancellationToken.ThrowIfCancellationRequested();
                return Approximate();
            }
            var result = Exact(captures, 35_000) ?? (requireFailureFree ? ApproximateFailureFree() : Approximate());
            if (cutoffMinimum is { } minimum)
            {
                cancellationToken.ThrowIfCancellationRequested();
                scratch!.RecordCutoffProof(hunt, journal, conservative, minimum);
            }
            return result;
        }

        var approximation = Approximate();
        if (changesRewards || approximation is not { Hunts: <= 32 } plan || levels.Count == 0 && discovered)
            return approximation;
        // Keep the exact search bounded. The fallback uses level batches for both GP and duration.
        var high = Math.Min(32, plan.Hunts + 4);
        if (Exact(high, 4_000) is not { } upper || upper.Gold < goldTarget.Value)
            return plan;
        var low = 1L;
        while (low < high)
        {
            var mid = low + (high - low) / 2;
            if (Exact(mid, 4_000) is not { } candidate)
                return plan;
            if (candidate.Gold >= goldTarget.Value)
            {
                high = mid;
                upper = candidate;
            }
            else
                low = mid + 1;
        }
        return upper with { PotionCharges = Charges(upper.Hunts) };

        Timing ToTiming((int, int) target, (double, double) tracking, (double, double) trapping,
            (double, double)? baited, double probability, HuntingRewardRates? rewardRates) =>
            new(target, Interval(tracking), Interval(requireBait ? baited ?? trapping : trapping),
                Interval(baited ?? trapping), probability, rewardRates);

        double Interval((double Min, double Max) range) => conservative ? range.Max : range.Min + (range.Max - range.Min) / 2;
        static bool Valid((double Min, double Max) range) => range.Min >= 0 && range.Max >= range.Min && double.IsFinite(range.Max);
        static bool ValidRewards(HuntingRewardRates? rates) => rates is { Level: >= 1 and <= 256, RareChance: >= 0 and <= 1 } &&
            double.IsFinite(rates.RawDoubling);

        double Primary(HuntingRewardRates rates, bool depleted = false)
        {
            if (!primaryValues.TryGetValue((rates.Level, depleted), out var value))
                primaryValues[(rates.Level, depleted)] = value = rewards!.PrimaryValue(rates.Level, depleted);
            return value;
        }

        double SurveyGold(Timing stats, bool depleted = false) => stats.Rewards is { } rates ? rewards!.SurveyValue(rates, depleted) : 0;
        double FixedGold(Timing stats, bool depleted = false) => stats.Rewards is { } rates
            ? SurveyGold(stats, depleted) + Primary(rates, depleted) * (1 + rewards!.MeanCaptureDoubling(rates, stats.Chance, failureBonus)) *
                (conservative ? 1 : 1 + rates.RareChance)
            : 0;

        Timing At(double experience)
        {
            for (var i = levels.Count - 1; i >= 0; i--)
            {
                var level = levels[i];
                if (experience >= level.Experience)
                    return ToTiming(level.Steps, level.TrackingInterval, level.TrappingInterval, level.BaitedInterval, level.TrappingChance,
                        rewards is null ? null : level.Rewards);
            }
            return initial;
        }

        // Only trapping failures affect qualification. An immediate reattempt retains that failure.
        bool CreditsCapture(int failures) => !requireFailureFree || failures == 0;

        Forecast? Exact(long count, int workLimit)
        {
            var work = 0;
            var canProveCutoff = trackCutoff;
            var mostCreditedCaptures = 0L;
            var first = new State(count, journal.Experience, discovered, Phase.Survey, 0, 0, bait);
            var pending = scratch?.First ?? new Dictionary<State, double>();
            var next = scratch?.Second ?? new Dictionary<State, double>();
            pending.Add(first, 1);
            var result = new Forecast();
            var tails = new Dictionary<(long Captures, long Bait), Forecast>();
            try
            {
                while (pending.Count > 0)
                {
                    next.Clear();
                    foreach (var (state, weight) in pending)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        if (++work > workLimit)
                            return WorkLimitReached();
                        if (state.Captures == 0)
                            continue;
                        var stats = At(state.Xp);
                        switch (state.Phase)
                        {
                            case Phase.Survey:
                                if (state.Discovered && state.Xp >= lastThreshold)
                                {
                                    canProveCutoff = false;
                                    var key = (state.Captures, state.Bait);
                                    if (!tails.TryGetValue(key, out var tail))
                                    {
                                        if (tails.Count >= 32 ||
                                            Fixed(stats, state.Captures, state.Bait, true, 4_000, false) is not { } fixedTail)
                                            return null;
                                        tails[key] = tail = fixedTail;
                                    }
                                    result = result.Add(tail, weight);
                                    break;
                                }
                                var min = state.Discovered ? stats.Steps.Min : (long)stats.Steps.Max * 4;
                                var max = state.Discovered ? stats.Steps.Max : min;
                                if (conservative)
                                    min = max;
                                if (min < 0 || max > int.MaxValue)
                                    return null;
                                if (max - min >= workLimit - work)
                                    return WorkLimitReached();
                                result = result.Add(new(surveyTime, 0, 0, Gold: SurveyGold(stats)), weight);
                                var share = weight / (max - min + 1);
                                for (var target = min; target <= max; target++)
                                {
                                    work++;
                                    Push(state with { Phase = target == 0 ? Phase.Trap : Phase.Track, Steps = (int)target }, share);
                                }
                                break;
                            case Phase.Track:
                                result = result.Add(new(stats.Tracking, 0, 0), weight);
                                var tracked = state with { Xp = Advance(state.Xp, journal.TrackingExperience) };
                                var skipChance = state.Steps > 1 ? skip : 0;
                                CompleteSteps(tracked, 1, weight * (1 - skipChance));
                                CompleteSteps(tracked, 2, weight * skipChance);
                                break;
                            case Phase.Trap:
                                var usesBait = state.Bait > 0;
                                result = result.Add(new(usesBait ? stats.Baited : stats.Trapping, 1, usesBait ? 1 : 0), weight);
                                var rare = state.RetainedRareChance ?? stats.Rewards?.RareChance;
                                var attempted = state with { Bait = Math.Max(0, state.Bait - 1), RetainedRareChance = rare };
                                var success = TrappingChance(stats, state.Failures);
                                if (stats.Rewards is { } rates)
                                    result = result.Add(new(0, 0, 0, Gold: Primary(rates) * (1 + rewards!.Doubling(rates, state.Failures)) *
                                        (conservative ? 1 : 1 + rare.GetValueOrDefault())), weight * success);
                                Push(attempted with { Captures = state.Captures - (CreditsCapture(state.Failures) ? 1 : 0),
                                    Xp = Advance(state.Xp, journal.CaptureExperience),
                                    Discovered = true, Phase = Phase.Survey, Failures = 0, RetainedRareChance = null }, weight * success);
                                var failed = attempted with { Failures = state.Failures + 1 };
                                Push(failed, weight * (1 - success) * reattempt);
                                Push(failed with { Phase = stats.Steps.Min == 0 ? Phase.Trap : Phase.Track, Steps = stats.Steps.Min },
                                    weight * (1 - success) * (1 - reattempt));
                                break;
                        }
                    }
                    (pending, next) = (next, pending);
                }
                return result with { Hunts = count };
            }
            finally { scratch?.Clear(); }

            void CompleteSteps(State state, int count, double weight)
            {
                var remaining = state.Steps - count;
                Push(state with { Steps = remaining, Phase = remaining == 0 ? Phase.Trap : Phase.Track }, weight);
            }

            void Push(State state, double weight)
            {
                if (!(weight > 0))
                    return;
                if (state.Captures <= 0)
                {
                    canProveCutoff = false;
                    return;
                }
                if (canProveCutoff)
                    mostCreditedCaptures = Math.Max(mostCreditedCaptures, count - state.Captures);
                next[state] = next.GetValueOrDefault(state) + weight;
            }

            Forecast? WorkLimitReached()
            {
                // Without a terminal capture or fixed-stat tail, changing the target only
                // shifts the remaining-capture key. It cannot change the work before this cutoff.
                if (canProveCutoff)
                    cutoffMinimum = mostCreditedCaptures + 1;
                return null;
            }

            double Advance(double xp, int amount) => Math.Min(lastThreshold, xp + amount);
        }

        Forecast? Finite(HuntingFiniteProfile finite)
        {
            if (finite.Supplies.Count > 3 || finite.Profiles.Count != 1 << finite.Supplies.Count ||
                finite.Supplies.Any(supply => supply.Equipped < 0 || supply.Preservation is not (>= 0 and <= 1)) ||
                hunt.Rewards is null || hunt.RewardLimitation is not null)
                return null;
            var horizons = finite.Supplies.Select(supply =>
            {
                var spend = conservative || noPreservation ? 1 : 1 - supply.Preservation;
                return supply.Equipped == 0 ? 0L : spend == 0 ? long.MaxValue :
                    (long)Math.Min(long.MaxValue - 4096d, Math.Floor(supply.Equipped / spend));
            }).ToArray();
            if (skillXpTarget is { } goal && (!double.IsFinite(goal) || goal <= 0 || !double.IsFinite(baseAward) || baseAward <= 0))
                return null;
            var xp = journal.Experience;
            var known = discovered;
            long hunts = 0;
            var credited = 0d;
            var skillXp = 0d;
            var itemOutput = 0d;
            var total = new Forecast(0, 0, 0, true);
            var target = skillXpTarget ?? goldTarget ?? finiteItemTarget ?? captures;
            while ((skillXpTarget is not null ? skillXp : goldTarget is not null ? total.Gold :
                    finiteItemTarget is not null ? itemOutput : credited) < target)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var mask = 0;
                var limit = long.MaxValue - hunts - 1;
                for (var index = 0; index < horizons.Length; index++)
                    if (hunts < horizons[index])
                    {
                        mask |= 1 << index;
                        limit = Math.Min(limit, horizons[index] - hunts);
                    }
                var phase = finite.Profiles[mask];
                var reached = levels.LastOrDefault(row => row.Experience <= xp);
                var stats = At(xp);
                var rawChance = reached?.RawFreshTrappingChance ?? (reached is null ? hunt.RawFreshTrappingChance : null) ?? stats.Chance;
                stats = stats with { Chance = Math.Clamp(rawChance + phase.ChanceDelta, 0, 1) };
                reattempt = Math.Clamp((hunt.RawTrappingReattemptChance ?? 0) + phase.ReattemptDelta, 0, 1);
                if (stats.Chance <= 0 || conservative && stats.Chance != 1 ||
                    stats.Chance < 1 && (hunt.RawConsecutiveFailureBonus is not (>= 0 and <= 1) ||
                        hunt.RawTrappingReattemptChance is not { } rawRetry || !double.IsFinite(rawRetry)) ||
                    Actions(stats, known) is not { } actions || !double.IsFinite(actions.Tracking))
                    return null;
                var gain = actions.Tracking * journal.TrackingExperience + journal.CaptureExperience;
                var next = levels.FirstOrDefault(row => row.Experience > xp);
                if (!known)
                    limit = Math.Min(limit, 1);
                else if (next is not null && gain > 0)
                    limit = (long)Math.Min(limit, Math.Max(1, Math.Ceiling((next.Experience - xp) / gain)));
                if (limit <= 0)
                    return null;

                var math = new HuntingRewardMath(hunt.Rewards with { Products = phase.Products, Findings = phase.Findings, Potion = null },
                    surveyChance, conservative);
                var openingRates = Rates(xp);
                double CaptureReward(HuntingRewardRates rates)
                {
                    var primary = goldTarget is not null ? math.PrimaryValue(rates.Level) :
                        finiteItemId is not null ? math.PrimaryItemValue(finiteItemId, rates.Level) : 0;
                    return primary * (1 + math.MeanCaptureDoubling(rates, stats.Chance, failureBonus)) *
                        (conservative ? 1 : 1 + openingRates.RareChance);
                }
                var surveyGold = goldTarget is not null ? math.SurveyValue(openingRates) : 0;
                var reward = CaptureReward(openingRates);
                var award = baseAward * (.9 + openingRates.Level / 100d);
                var credit = requireFailureFree ? stats.Chance : 1;
                var remaining = target - (skillXpTarget is not null ? skillXp : goldTarget is not null ? total.Gold :
                    finiteItemTarget is not null ? itemOutput : credited);
                var perHunt = skillXpTarget is not null ? award : goldTarget is not null ? reward + surveyGold :
                    finiteItemTarget is not null ? reward : credit;
                double BatchReward(long count) => (count - 1) * reward + CaptureReward(Rates(xp + count * gain));
                double BatchXp(long count) => (count - 1) * award + baseAward * (.9 + Rates(xp + count * gain).Level / 100d);
                double Credits(long count) => skillXpTarget is not null ? BatchXp(count) :
                    goldTarget is not null ? BatchReward(count) + count * surveyGold :
                    finiteItemTarget is not null ? BatchReward(count) : count * credit;
                if (perHunt <= 0 && next is null && mask == 0)
                    return null;
                if (perHunt <= 0 && limit == long.MaxValue - hunts - 1)
                    return null;
                var count = perHunt > 0 ? (long)Math.Min(limit, Math.Max(1, Math.Ceiling(remaining / perHunt))) : limit;
                if (Credits(count) >= remaining)
                {
                    var low = 1L;
                    var high = count;
                    while (low < high)
                    {
                        var middle = low + (high - low) / 2;
                        if (Credits(middle) >= remaining) high = middle;
                        else low = middle + 1;
                    }
                    count = low;
                }
                var attempts = count * actions.Attempts;
                var stock = (long)Math.Max(0, bait - Math.Ceiling(total.Bait));
                var covered = requireBait ? 0 : GatheringCalculator.ExpectedBaitedAttempts(count, stock, stats.Chance,
                    failureBonus, attempts, 4000, cancellationToken) ?? Math.Min(stock, count);
                total = total.Add(HuntCost(stats, actions, count, covered) with
                { Gold = goldTarget is not null ? BatchReward(count) + count * surveyGold : 0 });
                if (finiteItemTarget is not null) itemOutput += BatchReward(count);
                if (skillXpTarget is not null || hunt.CreditPreparation) skillXp += BatchXp(count);
                credited += count * credit;
                hunts += count;
                xp += count * gain;
                known = true;

                HuntingRewardRates Rates(double experience)
                {
                    var level = levels.LastOrDefault(row => row.Experience <= experience);
                    var rates = level?.Rewards ?? hunt.Rewards.Current;
                    var rawRare = rates.RawRareChance ?? (level is null ? hunt.Rewards.RawRareChance : null) ?? rates.RareChance;
                    return rates with { RawDoubling = rates.RawDoubling + phase.DoublingDelta,
                        RareChance = hunt.Rewards.HasRareSpecies ? Math.Clamp(rawRare + phase.RareDelta, 0, 1) : 0 };
                }
            }
            var spent = finite.Supplies.Select((supply, index) => (supply.ItemId, Used:
                (long)Math.Min(supply.Equipped, Math.Ceiling(Math.Min(hunts, horizons[index]) *
                    (conservative || noPreservation ? 1 : 1 - supply.Preservation)))))
                .ToDictionary(entry => entry.ItemId, entry => entry.Used, StringComparer.Ordinal);
            return total with { Hunts = hunts, SkillXp = skillXp, JournalXp = xp, Discovered = known,
                FiniteSpent = spent, ItemOutput = itemOutput };
        }

        Forecast? Train(double goal)
        {
            if (!double.IsFinite(goal) || goal <= 0 || !double.IsFinite(baseAward) || baseAward <= 0)
                return null;
            var skillXp = 0d;
            var journalXp = journal.Experience;
            var known = discovered;
            var result = new Forecast(0, 0, 0, true);
            long hunts = 0;
            while (skillXp < goal)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var stats = At(journalXp);
                if (Actions(stats, known) is not { } actions || !double.IsFinite(actions.Tracking))
                    return null;
                var journalGain = actions.Tracking * journal.TrackingExperience + journal.CaptureExperience;
                var level = hunt.JournalLevel ?? 1;
                double? next = null;
                foreach (var row in levels)
                {
                    if (row.Experience > journalXp)
                    {
                        next = row.Experience;
                        break;
                    }
                    level = row.Level;
                }
                var award = baseAward * (.9 + level / 100d);
                var batch = Math.Max(1, Math.Ceiling((goal - skillXp) / award));
                if (!known)
                    batch = 1;
                else if (next is { } threshold && journalGain > 0)
                    batch = Math.Min(batch, Math.Max(1, Math.Ceiling((threshold - journalXp) / journalGain)));
                if (batch >= long.MaxValue - hunts)
                    return null;
                var lastXp = journalXp + batch * journalGain;
                var endLevel = levels.LastOrDefault(row => row.Experience <= lastXp)?.Level ?? level;
                skillXp += (batch - 1) * award + baseAward * (.9 + endLevel / 100d);
                result = result.Add(HuntCost(stats, actions, batch, 0));
                hunts += (long)batch;
                journalXp = lastXp;
                known = true;
            }
            return result with { Hunts = hunts, SkillXp = skillXp, JournalXp = journalXp, Discovered = known };
        }

        Forecast? Approximate()
        {
            // Advance journal XP in capture batches using expected XP at the current level.
            // Targets and intervals within a batch stay fixed; the next batch uses the earned bonuses.
            var result = new Forecast(0, 0, 0, levels.Count > 0 || !discovered || goldTarget is null || changesRewards);
            var xp = journal.Experience;
            var remaining = captures;
            var known = discovered;
            while (remaining > 0 && (goldTarget is null || result.Gold < goldTarget.Value))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var stats = At(xp);
                if (Actions(stats, known) is not { } actions)
                    return null;
                var xpPerCapture = actions.Tracking * journal.TrackingExperience + journal.CaptureExperience;
                var batch = remaining;
                if (!known)
                    batch = 1;
                else if (xpPerCapture > 0 && xp < lastThreshold)
                {
                    foreach (var level in levels)
                        if (level.Experience > xp)
                        {
                            batch = (long)Math.Min(remaining, Math.Max(1, Math.Ceiling((level.Experience - xp) / xpPerCapture)));
                            break;
                        }
                }
                var perHunt = FixedGold(stats);
                var completed = captures - remaining;
                var depletedGold = changesRewards ? FixedGold(stats, depleted: true) : perHunt;
                double BatchGold(long count) => (depletedGold * count) +
                    (coverage!(completed + count) - coverage(completed)) * (perHunt - depletedGold);
                if (goldTarget is { } target)
                {
                    if (changesRewards && BatchGold(batch) >= target - result.Gold)
                    {
                        var low = 1L;
                        var high = batch;
                        while (low < high)
                        {
                            var mid = low + (high - low) / 2;
                            if (BatchGold(mid) >= target - result.Gold)
                                high = mid;
                            else
                                low = mid + 1;
                        }
                        batch = low;
                    }
                    else if (!changesRewards && perHunt > 0)
                    {
                        var needed = Math.Max(1, Math.Ceiling((target - result.Gold) / perHunt));
                        if (needed < batch)
                            batch = (long)needed;
                    }
                    else if ((xp >= lastThreshold || xpPerCapture <= 0) &&
                        (!changesRewards || BatchGold(batch) < target - result.Gold))
                        return null;
                }
                var stock = (long)Math.Max(0, bait - Math.Ceiling(result.Bait));
                if (Fixed(stats, batch, stock, known, 150_000, true) is not { } estimate)
                    return null;
                result = result.Add(changesRewards ? estimate with { Gold = BatchGold(batch) } : estimate);
                remaining -= batch;
                xp += batch * xpPerCapture;
                known = true;
            }
            var hunts = captures - remaining;
            return goldTarget is null || result.Gold >= goldTarget.Value ? result with
            {
                Hunts = hunts,
                PotionCharges = Charges(hunts)
            } : null;
        }

        long? Charges(long hunts) => potion is null ? null : (long)Math.Min(potion.Equipped,
            Math.Ceiling(coverage!(hunts) * (1 - preservation)));

        (double Attempts, double Tracking)? Actions(Timing stats, bool known)
        {
            if (GatheringCalculator.ExpectedHuntingAttempts(stats.Chance, failureBonus) is not { } attempts)
                return null;
            var initialActions = known
                ? conservative ? stats.Steps.Max : GatheringCalculator.ExpectedTrackingActions(stats.Steps.Min, stats.Steps.Max, skip)
                : stats.Steps.Max > int.MaxValue / 4 ? double.NaN :
                    GatheringCalculator.ExpectedTrackingActions(stats.Steps.Max * 4, stats.Steps.Max * 4, skip);
            return (attempts, initialActions + (attempts - 1) * (1 - reattempt) *
                GatheringCalculator.ExpectedTrackingActions(stats.Steps.Min, stats.Steps.Min, skip));
        }

        Forecast? ApproximateFailureFree()
        {
            var result = new Forecast(0, 0, 0, true);
            var xp = journal.Experience;
            var remaining = (double)captures;
            if (!discovered && remaining > 0)
            {
                var stats = At(xp);
                if (Actions(stats, false) is not { } actions || !double.IsFinite(actions.Tracking))
                    return null;
                AddBatch(stats, actions, 1);
            }
            foreach (var level in levels)
            {
                if (remaining <= 0)
                    break;
                if (level.Experience <= xp)
                    continue;
                var stats = At(xp);
                if (Actions(stats, true) is not { } actions || !double.IsFinite(actions.Tracking))
                    return null;
                var xpPerHunt = actions.Tracking * journal.TrackingExperience + journal.CaptureExperience;
                if (xpPerHunt <= 0)
                    break;
                var untilLevel = Math.Ceiling((level.Experience - xp) / xpPerHunt);
                if (remaining <= untilLevel * stats.Chance)
                    break;
                if (untilLevel >= long.MaxValue)
                    return null;
                AddBatch(stats, actions, (long)untilLevel);
            }
            if (remaining <= 0)
                return result;
            // Earlier batches can leave a fractional expected credit balance. Use a lower
            // bound for bait savings if the discrete calculation exceeds its budget.
            var tailStats = At(xp);
            var stock = BaitStock(result);
            var wholeCredits = (long)Math.Floor(remaining);
            if (Actions(tailStats, true) is not { } tailActions || tailStats.Chance <= 0)
                return null;
            var coverage = FailureFreeBait(tailStats, wholeCredits, stock, 150_000) ?? Math.Min(stock, wholeCredits);
            return result.Add(HuntCost(tailStats, tailActions, remaining / tailStats.Chance, coverage));

            void AddBatch(Timing stats, (double Attempts, double Tracking) actions, long batch)
            {
                var stock = BaitStock(result);
                var coverage = GatheringCalculator.ExpectedBaitedAttempts(batch, stock, stats.Chance, failureBonus,
                    batch * actions.Attempts, 4_000) ?? Math.Min(stock, batch);
                result = result.Add(HuntCost(stats, actions, batch, coverage));
                remaining -= batch * stats.Chance;
                xp += batch * (actions.Tracking * journal.TrackingExperience + journal.CaptureExperience);
            }
        }

        long BaitStock(Forecast forecast) => (long)Math.Max(0, bait - Math.Ceiling(forecast.Bait));

        double TrappingChance(Timing stats, int failures) => Math.Min(1, stats.Chance + failures * failureBonus);

        Forecast HuntCost(Timing stats, (double Attempts, double Tracking) actions, double hunts, double covered)
        {
            var attempts = hunts * actions.Attempts;
            return new(hunts * (surveyTime + actions.Tracking * stats.Tracking) + attempts * stats.Trapping +
                covered * (stats.Baited - stats.Trapping), attempts, covered);
        }

        double? FailureFreeBait(Timing stats, long count, long stock, int workLimit)
        {
            if (stock <= count || stats.Chance == 1)
                return Math.Min(stock, count);
            if (count == 0)
                return 0;
            // Sum the chance of reaching each baited attempt. A successful retry returns
            // to a fresh hunt without spending a mastery credit.
            var pending = new Dictionary<(long Remaining, int Failures), double> { [(count, 0)] = 1 };
            var next = new Dictionary<(long Remaining, int Failures), double>();
            var covered = 0d;
            for (var attempt = 0L; attempt < stock && pending.Count > 0; attempt++)
            {
                next.Clear();
                foreach (var (state, weight) in pending)
                {
                    if (--workLimit < 0)
                        return null;
                    covered += weight;
                    var success = TrappingChance(stats, state.Failures);
                    var remaining = state.Remaining - (CreditsCapture(state.Failures) ? 1 : 0);
                    if (remaining > 0 && success > 0)
                        next[(remaining, 0)] = next.GetValueOrDefault((remaining, 0)) + weight * success;
                    if (success < 1)
                    {
                        var failure = (state.Remaining, state.Failures + 1);
                        next[failure] = next.GetValueOrDefault(failure) + weight * (1 - success);
                    }
                }
                (pending, next) = (next, pending);
            }
            return Math.Clamp(covered, count, (double)stock);
        }

        Forecast? Fixed(Timing stats, long count, long stock, bool known, int workLimit, bool allowBaitLowerBound)
        {
            if (Actions(stats, known) is not { } actions)
                return null;
            if (requireFailureFree)
            {
                if (stats.Chance <= 0)
                    return null;
                return FailureFreeBait(stats, count, stock, workLimit) is { } coverageForCleanCaptures
                    ? HuntCost(stats, actions, count / stats.Chance, coverageForCleanCaptures) : null;
            }
            var attempts = count * actions.Attempts;
            var coverage = GatheringCalculator.ExpectedBaitedAttempts(count, stock, stats.Chance, failureBonus, attempts,
                workLimit, cancellationToken);
            if (coverage is null && !allowBaitLowerBound)
                return null;
            var covered = coverage ?? Math.Min(count, stock);
            return new(count * (surveyTime + actions.Tracking * stats.Tracking) + attempts * stats.Trapping +
                covered * (stats.Baited - stats.Trapping), attempts, covered, Gold: count * FixedGold(stats));
        }
    }

    private static Func<long, double> PotionCoverage(long charges, double preservation, System.Threading.CancellationToken token)
    {
        if (preservation == 1)
            return hunts => hunts;
        if (preservation == 0)
            return hunts => Math.Min(hunts, charges);
        var mean = DiscreteRewardStoppingTime.ExpectedActionsBeforeDepletion(charges, preservation);
        // The last charge contributes before its spend. Track the probability of opening
        // each capture with stock when the dose distribution fits the work budget.
        var horizon = (int)Math.Min(16_000, Math.Ceiling(mean + 10 * Math.Sqrt(mean * preservation / (1 - preservation))));
        if (charges > 0 && charges * (double)horizon <= 120_000)
        {
            var probabilities = new double[(int)charges];
            probabilities[0] = 1;
            var prefix = new double[horizon + 1];
            var active = 1d;
            for (var capture = 1; capture <= horizon; capture++)
            {
                token.ThrowIfCancellationRequested();
                prefix[capture] = prefix[capture - 1] + active;
                active = Math.Max(0, active - probabilities[^1] * (1 - preservation));
                for (var spent = probabilities.Length - 1; spent > 0; spent--)
                    probabilities[spent] = preservation * probabilities[spent] + (1 - preservation) * probabilities[spent - 1];
                probabilities[0] *= preservation;
            }
            return hunts => hunts <= horizon ? prefix[(int)hunts] : Math.Max(prefix[^1], Math.Min(hunts, mean));
        }
        return hunts => Math.Min(hunts, mean);
    }
}
