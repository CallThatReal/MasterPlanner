// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace MasterPlanner.Core;

public sealed record FishingSupplyOption(string ItemId, bool IsPotion, int Equipped, double Preservation,
    double Doubling = 0, double Special = 0, double MinimumInterval = 0, double FlatFish = 0, double JunkConversion = 0);

public sealed record FishingOptimizationProfile(FishingRates Ordinary, IReadOnlyList<FishingSupplyOption> Options,
    double BaseFish, double FlatFish, double IncreasedFish, double FlatSpecial, double IncreasedSpecial,
    IReadOnlyList<double> SpecialBases, double BaseMinimum, double FlatMinimum, double PercentMinimum,
    double BaseMaximum, double FlatMaximum, double PercentMaximum)
{
    public FishingRates Rates(FishingSupplyOption? potion, FishingSupplyOption? bait)
    {
        var fish = Math.Clamp((BaseFish + FlatFish + (bait?.FlatFish ?? 0)) * (1 + IncreasedFish), 0, 1);
        var relative = IncreasedSpecial + (potion?.Special ?? 0) + (bait?.Special ?? 0);
        var minimum = Math.Floor((BaseMinimum + FlatMinimum) * (1 + PercentMinimum + (potion?.MinimumInterval ?? 0)));
        var maximum = Math.Floor((BaseMaximum + FlatMaximum) * (1 + PercentMaximum));
        return Ordinary with
        {
            RawFishChance = fish, RawJunkChance = 1 - fish,
            RawDoubling = Math.Clamp(Ordinary.RawDoubling!.Value + (potion?.Doubling ?? 0) + (bait?.Doubling ?? 0), 0, 1),
            RawJunkConversion = Ordinary.RawJunkConversion + (bait?.JunkConversion ?? 0),
            RawMinimumInterval = Math.Min(minimum, maximum), RawMaximumInterval = Math.Max(minimum, maximum),
            SpecialRewards = Ordinary.SpecialRewards?.Select((row, index) => row with
                { Chance = Math.Clamp(SpecialBases[index] + FlatSpecial + SpecialBases[index] * relative, 0, 1) }).ToArray()
        };
    }
}

public static partial class ProductionChainCalculator
{
    public static IReadOnlyList<string> FishingPotionIds { get; } = Array.AsReadOnly(new[]
    {
        "MelvorBase:FishingPotionP1A", "MelvorBase:FishingPotionP2A", "MelvorBase:FishingPotionP2B",
        "MelvorBase:SuperFishingPotionP1A", "MelvorBase:SuperFishingPotionP2A", "MelvorBase:SuperFishingPotionP2B"
    });
    public static (double Doubling, double Special, double Minimum) FishingPotionEffect(string id) => id switch
    {
        "MelvorBase:FishingPotionP1A" => (.05, 0, 0),
        "MelvorBase:FishingPotionP2A" => (.10, 0, 0),
        "MelvorBase:FishingPotionP2B" => (.05, .10, 0),
        "MelvorBase:SuperFishingPotionP1A" => (.10, .10, 0),
        "MelvorBase:SuperFishingPotionP2A" => (.10, 0, -.08),
        "MelvorBase:SuperFishingPotionP2B" => (.10, .25, 0),
        _ => default
    };

    public sealed record FishingLoadout(string? PotionId, string? BaitId);
    public sealed record FishingRewardRoute(string ActivityId, ProductionChainNode Plan)
    {
        public FishingLoadout? Loadout { get; init; }
    }
    public sealed record FishingLevelMethod(GatheringActivitySnapshot Activity, double? UnlockXp, double XpPerCast,
        FishingLevelStats Baseline);
    private sealed record FishingCandidate<T>(T Route, TimeSpan Duration, IReadOnlyDictionary<string, long>? Used);

    private static GatheringActivitySnapshot? ConfiguredFishing(GatheringActivitySnapshot activity, IReadOnlyList<CookingSupply> setup)
    {
        if (activity.Cycle is not FishingCycle { Optimization: { } profile } fishing) return null;
        var selected = setup.Select(supply => (Supply: supply, Option: profile.Options.FirstOrDefault(option => option.ItemId == supply.Id))).ToArray();
        if (selected.Any(entry => entry.Option is null)) return null;
        var potion = selected.FirstOrDefault(entry => entry.Option!.IsPotion);
        var bait = selected.FirstOrDefault(entry => !entry.Option!.IsPotion);
        var ordinary = profile.Ordinary;
        var potionRates = potion.Option is null ? ordinary : profile.Rates(potion.Option, null);
        var baitRates = bait.Option is null ? ordinary : profile.Rates(null, bait.Option);
        var both = potion.Option is null ? baitRates : bait.Option is null ? potionRates : profile.Rates(potion.Option, bait.Option);
        return activity with { Cycle = fishing with
        {
            Rates = both, Optimization = null,
            Bait = bait.Option is null ? null : new(bait.Option.ItemId, bait.Supply.Equipped, 1, potionRates, bait.Option.Preservation),
            Potion = potion.Option is null ? null : new(potion.Option.ItemId, potion.Supply.Equipped, potion.Option.Preservation, baitRates, ordinary)
        } };
    }

    public static FishingRewardRoute? OptimizeFishingReward(ProductionPlanRequest request,
        IReadOnlyList<GatheringActivitySnapshot> activities, long remaining, bool gold, string? selected = null,
        string? manualBait = null, CancellationToken token = default)
    {
        FishingCandidate<FishingRewardRoute>? Evaluate(IReadOnlyList<CookingSupply>? setup, IReadOnlyList<ProductionChainNode> costs)
        {
            FishingCandidate<FishingRewardRoute>? fastest = null;
            foreach (var source in activities)
            {
                token.ThrowIfCancellationRequested();
                if (selected is null ? !source.IsAvailable : source.ActivityId != selected) continue;
                var activity = setup is null ? source : ConfiguredFishing(source, setup);
                if (activity is null) continue;
                var estimate = GatheringCalculator.Calculate(activity, remaining, false, countActions: true, countGoldValue: gold, cancellationToken: token);
                if (estimate.Duration is not { } duration || duration >= (fastest?.Duration ?? TimeSpan.MaxValue)) continue;
                var plan = new ProductionChainNode(ProductionMaterialKind.Item, activity.ItemId, remaining, 0, 0,
                    remaining, 0, null, null, null, duration, TimeSpan.Zero, duration, [], estimate.Gaps)
                {
                    Gathering = new(activity.ActivityId, estimate.Cycles) { Identity = activity.Identity, IsApproximate = estimate.IsApproximate },
                    IsLocked = !activity.IsAvailable, Prerequisites = activity.Prerequisites
                };
                var used = new Dictionary<string, long>();
                if (activity.Cycle is FishingCycle { Bait: { } bait }) used[bait.ItemId] = estimate.BaitRequired;
                if (activity.Cycle is FishingCycle { Potion: { } potion }) used[potion.ItemId] = estimate.FishingDosesUsed;
                if (setup is null && activity.Cycle is FishingCycle { Bait: { } activeBait } && estimate.BaitRequired > 0)
                    plan = plan with { Ingredients = [new(ProductionMaterialKind.Item, activeBait.ItemId, estimate.BaitRequired,
                        estimate.BaitRequired, 0, 0, 0, null, null, null, null, TimeSpan.Zero, TimeSpan.Zero, [], [])
                        { AvailableStock = activeBait.Stock, ManualFishingBait = true }] };
                var loadout = activity.Cycle is FishingCycle selectedCycle ?
                    new FishingLoadout(selectedCycle.Potion?.ItemId, selectedCycle.Bait?.ItemId) : null;
                fastest = new(new(activity.ActivityId, plan) { Loadout = loadout }, duration, used);
            }
            return fastest;
        }
        return OptimizeFishing(request, activities, Evaluate, (candidate, total, prep, rows) =>
            candidate with { Plan = candidate.Plan with { TotalDuration = total, PreparationDuration = prep, Ingredients = rows } },
            remaining, manualBait, false, token);
    }

    public static FishingLevelRoute? OptimizeFishingLevel(ProductionPlanRequest request,
        IReadOnlyList<FishingLevelMethod> methods, double current, double target, double cap, string? selected = null,
        string? manualBait = null, CancellationToken token = default)
    {
        FishingCandidate<FishingLevelRoute>? Evaluate(IReadOnlyList<CookingSupply>? setup, IReadOnlyList<ProductionChainNode> costs)
        {
            var opening = Math.Min(cap, current + ProcurementXp(costs, node => node.FishingPreparationXp.GetValueOrDefault()));
            if (opening >= target)
                return new(new(TimeSpan.Zero, [new(selected ?? methods[0].Activity.ActivityId, 0, current, opening)], new Dictionary<string, long>())
                    { Loadout = new(setup?.FirstOrDefault(supply => FishingPotionIds.Contains(supply.Id))?.Id,
                        setup?.FirstOrDefault(supply => !FishingPotionIds.Contains(supply.Id))?.Id) },
                    TimeSpan.Zero, new Dictionary<string, long>());
            var training = new List<ProgressionMethod<FishingLevelStats>>();
            foreach (var method in methods)
            {
                var stats = method.Baseline;
                if (setup is not null)
                {
                    if (ConfiguredFishing(method.Activity, setup)?.Cycle is not FishingCycle cycle) continue;
                    var interval = FishingBaitRates.CastInterval(cycle.Rates.RawMinimumInterval, cycle.Rates.RawMaximumInterval);
                    var tail = cycle.Potion is { } potion ?
                        FishingBaitRates.CastInterval(potion.UnbaitedDepletedRates.RawMinimumInterval, potion.UnbaitedDepletedRates.RawMaximumInterval) : null;
                    stats = new(interval, cycle.Bait?.ItemId, cycle.Bait is null ? null : interval)
                    {
                        BaitPreservation = cycle.Bait?.Preservation,
                        Potion = cycle.Potion is { } supply && tail.HasValue ?
                            new(supply.ItemId, supply.Equipped, supply.Preservation, tail.Value) : null
                    };
                }
                training.Add(new(method.Activity.ActivityId, method.UnlockXp, new(method.XpPerCast, stats)));
            }
            var inventory = setup is null ? request.Inventory : new ProductionInventory(null,
                itemBalances: setup.ToDictionary(supply => supply.Id, supply => (long)supply.Equipped));
            var result = ForecastFishingLevel(training, inventory, opening, target, cap, selected, token);
            if (result is null) return null;
            var openingMethod = training.FirstOrDefault(method => method.ActivityId == result.Steps.FirstOrDefault().ActivityId);
            var active = openingMethod?.At(opening).Effective;
            result = result with { Loadout = new(active?.Potion?.ItemId, active?.BaitId) };
            var used = result.BaitUsed.Concat(result.FiniteSpent ?? new Dictionary<string, long>()).ToDictionary(pair => pair.Key, pair => pair.Value);
            return new(result, result.Duration, used);
        }
        if (methods.Count == 0) return null;
        return OptimizeFishing(request, methods.Select(method => method.Activity).ToArray(), Evaluate,
            (candidate, total, prep, rows) => candidate with { Duration = total, Supplies = rows },
            target - current, manualBait, true, token);
    }

    private static T? OptimizeFishing<T>(ProductionPlanRequest request, IReadOnlyList<GatheringActivitySnapshot> activities,
        Func<IReadOnlyList<CookingSupply>?, IReadOnlyList<ProductionChainNode>, FishingCandidate<T>?> evaluate,
        Func<T, TimeSpan, TimeSpan, IReadOnlyList<ProductionChainNode>, T> fundedRoute,
        double fallbackHorizon, string? manualBait, bool level, CancellationToken token) where T : class
    {
        var best = evaluate(null, []);
        var options = activities.Select(activity => (activity.Cycle as FishingCycle)?.Optimization).OfType<FishingOptimizationProfile>()
            .SelectMany(profile => profile.Options).DistinctBy(option => option.ItemId)
            .Where(option => option.IsPotion || manualBait is null || option.ItemId == manualBait).ToArray();
        if (options.Length == 0) return best?.Route;
        var available = options.Select(option => new CookingSupply(option.ItemId, option.Equipped,
            level ? Math.Abs(option.MinimumInterval) * 10 + (option.IsPotion ? .01 : .001) :
                option.Doubling + option.Special + Math.Abs(option.MinimumInterval) + option.FlatFish + option.JunkConversion / 100,
            option.Preservation)).ToArray();
        var requiresBait = manualBait is { Length: > 0 } && request.Inventory.GetItemQuantity(manualBait) > 0;
        var nativeBait = activities.Select(source => (source.Cycle as FishingCycle)?.Bait?.ItemId).OfType<string>().FirstOrDefault();
        bool Allowed(IReadOnlyList<CookingSupply> setup) => !requiresBait || setup.Any(supply => supply.Id == manualBait);
        bool Compatible(string a, string b) => FishingPotionIds.Contains(a) != FishingPotionIds.Contains(b);
        var minimum = activities.Select(activity => (activity.Cycle as FishingCycle)?.Rates.RawMinimumInterval)
            .OfType<double>().Where(interval => interval > 0).DefaultIfEmpty(1000).Min();
        var horizon = Math.Clamp(best is null ? fallbackHorizon : best.Duration.TotalMilliseconds / minimum, 1, int.MaxValue - 1d);

        // Supplies being considered are activated only after preparation; native bait and potion are also reserved.
        GatheringActivitySnapshot Ordinary(GatheringActivitySnapshot source)
        {
            if (source.Cycle is not FishingCycle fishing) return source;
            if (fishing.Bait is { Stock: > 0, UnbaitedRates: null })
                return source with { Cycle = fishing with { Limitation = "Fishing stats without the selected bait could not be verified." } };
            var rates = fishing.Potion?.UnbaitedDepletedRates ?? fishing.Bait?.UnbaitedRates ?? fishing.Rates;
            return source with { Cycle = fishing with { Rates = rates, Bait = null, Potion = null, Optimization = null },
                FishingTraining = source.FishingTraining is { Potion: { } potion } training
                    ? training with { MillisecondsPerCast = potion.DepletedMilliseconds, Potion = null } : source.FishingTraining };
        }
        var preparation = new ProductionPlanRequest(request.Target, request.Inventory, request.Recipes, request.RecipeDefinitions,
            request.GatheringSources?.SelectMany(group => group).Select(Ordinary), request.PassiveSources,
            request.ShopPurchases.SelectMany(group => group).DistinctBy(row => row.PurchaseId), accessibleUntimedSources: request.AccessibleUntimedSources)
        {
            Model = request.Model, NoPreservation = request.NoPreservation, FarmingHerbs = request.FarmingHerbs,
            FishingUnlockTraining = request.FishingUnlockTraining.Select(method => method.Potion is { } potion ?
                method with { MillisecondsPerCast = potion.DepletedMilliseconds, Potion = null } : method).ToArray()
        };
        var scenario = new Scenario(preparation, GetCatalog(preparation), false, cancellationToken: token, huntingScratch: NewHuntingScratch());
        scenario.ShareAcquisitionEstimates(new());
        scenario.CacheLevelProductionBudgets(new());
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var work = OptionalSearchLimit.Adaptive(token);
        Compare([], false);
        foreach (var setup in CookingCoverage(available, request.Inventory, horizon, compatible: Compatible))
            if (scenario.CanProcureCooking(setup, available, out var needs) && !needs)
                Compare(setup, false);
        // Extend the fastest completed owned configuration before spending the
        // optional acquisition allowance on alternative consumable families.
        var preferredFunded = best?.Used?.Where(entry => entry.Value > 0)
            .Select(entry => entry.Key).ToHashSet(StringComparer.Ordinal);
        scenario.OptionalCookingWork = work;
        work.Resume();
        try
        {
            foreach (var setup in CookingCoverage(available, request.Inventory, horizon,
                (supply, limit) => scenario.CookingBankProduction(supply.Id, limit, .025), compatible: Compatible,
                preferredFunded: preferredFunded, batchSizes: scenario.CookingProcurementBatchSizes))
            {
                token.ThrowIfCancellationRequested();
                if (work.IsExhausted) break;
                Compare(setup, true);
            }
        }
        catch (OptionalSearchLimit.Exhausted) { }
        finally { work.Pause(); }
        return best?.Route;

        void Compare(CookingSupply[] setup, bool optional, bool refine = true)
        {
            token.ThrowIfCancellationRequested();
            if (!Allowed(setup) || !scenario.CanProcureCooking(setup, available, out var needs) || needs && !optional) return;
            // Reward-only bait cannot improve a level route with no preparation time or XP.
            if (level && !needs && !requiresBait && best is not null &&
                setup.Any(supply => !FishingPotionIds.Contains(supply.Id) && supply.Id != nativeBait))
                return;
            var key = string.Join("|", setup.Select(supply => $"{supply.Id}:{supply.Equipped}"));
            if (!seen.Add(key)) return;
            var mayEarnXp = level && needs;
            var optimistic = mayEarnXp ? null : evaluate(setup, []);
            if (!mayEarnXp && (optimistic is null || optimistic.Duration >= (best?.Duration ?? TimeSpan.MaxValue))) return;
            if (optimistic?.Used is { } used)
            {
                var smaller = Reduce(setup, used);
                // A finite expected-use quantity can remove valuable stochastic coverage.
                // Keep the original feasible setup unless the reduced forecast is as fast.
                if (!smaller.SequenceEqual(setup) && Allowed(smaller) &&
                    evaluate(smaller, []) is { } reduced && reduced.Duration <= optimistic.Duration)
                    setup = smaller;
            }
            if (!scenario.CanProcureCooking(setup, available, out needs) || !Allowed(setup)) return;
            if (optional && !work.TryBeginCandidate(needs, .1)) return;
            var funded = scenario.CookingProcurement(Allocations.Empty, setup, available, .025,
                creditSkill: level ? "MelvorBase:Fishing" : null);
            if (funded.Preparation is not { } prep)
            {
                if (optional) work.EndCandidate(false, false);
                if (mayEarnXp && refine && !work.IsExhausted && evaluate(setup, [])?.Used is { Count: > 0 } training)
                {
                    var smaller = Reduce(setup, training);
                    if (smaller.Length > 0 && !smaller.SequenceEqual(setup)) Compare(smaller, true, false);
                }
                return;
            }
            var candidate = evaluate(setup, funded.Costs);
            var total = candidate is null ? null : AddTime(candidate.Duration, prep);
            var improved = total is { } timed && timed < (best?.Duration ?? TimeSpan.MaxValue);
            if (optional) work.EndCandidate(total.HasValue, improved);
            if (improved)
            {
                var rows = CookingSupplyRows(setup, available, funded.Costs, request.Inventory).Select(row =>
                    FishingPotionIds.Contains(row.Id) ? row : row with { ManualCookingSupply = false, ManualFishingBait = true }).ToArray();
                best = candidate! with { Duration = total!.Value, Route = fundedRoute(candidate.Route, total.Value, prep, rows) };
            }
            if (mayEarnXp && refine && candidate?.Used is { Count: > 0 } spent && !work.IsExhausted)
            {
                var reduced = Reduce(setup, spent);
                if (Allowed(reduced) && reduced.Length > 0 && !reduced.SequenceEqual(setup)) Compare(reduced, true, false);
            }
        }

        CookingSupply[] Reduce(CookingSupply[] setup, IReadOnlyDictionary<string, long> used) =>
            setup.Select(supply => supply with { Equipped = (int)Math.Min(supply.Equipped,
                Math.Max(supply.Id == manualBait && requiresBait || supply.Preservation == 1 && used.ContainsKey(supply.Id) ? 1 : 0,
                    used.GetValueOrDefault(supply.Id))) })
                .Where(supply => supply.Equipped > 0).ToArray();
    }
}
