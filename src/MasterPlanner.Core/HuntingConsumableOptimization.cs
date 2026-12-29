// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace MasterPlanner.Core;

internal sealed record HuntingPreparationProgress(double SkillXp, double JournalXp, bool Discovered);

public static partial class ProductionChainCalculator
{
    public const string HuntingKnife = "MelvorBase:WolfFangKnife";
    public const string HuntingNet = "MelvorBase:MoonscaleNet";
    public static IReadOnlyList<string> HuntingSupplyIds { get; } = Array.AsReadOnly(new[]
    {
        "MelvorBase:HuntingPotionP1A", "MelvorBase:HuntingPotionP2A", "MelvorBase:HuntingPotionP2B",
        "MelvorBase:SuperHuntingPotionP1A", "MelvorBase:SuperHuntingPotionP2A", "MelvorBase:SuperHuntingPotionP2B",
        HuntingKnife, HuntingNet
    });

    public static string HuntingSlot(string id) => id switch
    {
        HuntingKnife => "MelvorBase:HuntingTool",
        HuntingNet => "MelvorBase:HuntingUtility",
        _ => "MelvorBase:HuntingPotion"
    };

    public static (double Quantity, double Chance, double Reattempt, double Doubling, double Rare) HuntingEffect(string id) => id switch
    {
        "MelvorBase:HuntingPotionP1A" => (.06, 0, 0, 0, 0),
        "MelvorBase:HuntingPotionP2A" => (.15, 0, 0, 0, 0),
        "MelvorBase:HuntingPotionP2B" => (.06, .05, 0, 0, 0),
        "MelvorBase:SuperHuntingPotionP1A" => (.15, .05, 0, 0, 0),
        "MelvorBase:SuperHuntingPotionP2A" => (.30, .05, 0, 0, 0),
        "MelvorBase:SuperHuntingPotionP2B" => (.15, .10, 0, 0, 0),
        HuntingKnife => (0, 0, 0, .04, 0),
        HuntingNet => (0, 0, .02, 0, .10),
        _ => default
    };

    private static HuntingCycle AdvanceHuntingJournal(HuntingCycle cycle, string animal, Allocations ledger)
    {
        if (cycle.Journal is not { } journal || ledger.HuntingJournals?.GetValueOrDefault(animal) is not { } progress ||
            progress.JournalXp < journal.Experience)
            return cycle;
        return AdvanceHuntingJournal(cycle, progress.JournalXp, progress.Discovered);
    }

    private static HuntingCycle AdvanceHuntingJournal(HuntingCycle cycle, double experience, bool discovered)
    {
        if (cycle.Journal is not { } journal) return cycle;
        var reached = journal.FutureLevels.LastOrDefault(level => level.Experience <= experience);
        if (reached is not null)
            cycle = cycle with
            {
                JournalLevel = reached.Level, TrackingSteps = reached.Steps, TrackingInterval = reached.TrackingInterval,
                TrappingInterval = reached.TrappingInterval, RawTrappingSuccessChance = reached.TrappingChance,
                RawFreshTrappingChance = reached.RawFreshTrappingChance,
                Rewards = cycle.Rewards is { } rewards && reached.Rewards is { } rates
                    ? rewards with { Current = rates, RawRareChance = rates.RawRareChance } : cycle.Rewards,
                Bait = cycle.Bait is { } bait && reached.BaitedInterval is { } interval
                    ? bait with { BaitedInterval = interval } : cycle.Bait
            };
        return cycle with { IsDiscovered = discovered || cycle.IsDiscovered == true,
            Journal = journal with { Experience = experience,
                FutureLevels = journal.FutureLevels.Where(level => level.Experience > experience).ToArray() } };
    }

    internal static GatheringActivitySnapshot? ConfiguredHunting(GatheringActivitySnapshot activity,
        IReadOnlyList<CookingSupply> setup)
    {
        if (activity.Cycle is not HuntingCycle { Optimization: { } basis, Rewards: { } rewards, Journal: { } journal } hunt ||
            setup.Any(supply => !basis.Options.Any(option => option.ItemId == supply.Id)) ||
            setup.Select(supply => HuntingSlot(supply.Id)).Distinct().Count() != setup.Count)
            return null;
        var old = (hunt.FiniteEquipment?.Supplies ?? []).Select(supply => HuntingEffect(supply.ItemId)).ToArray();
        var selected = setup.Select(supply => HuntingEffect(supply.Id)).ToArray();
        var chance = selected.Sum(effect => effect.Chance) - old.Sum(effect => effect.Chance);
        var retry = selected.Sum(effect => effect.Reattempt) - old.Sum(effect => effect.Reattempt);
        var doubling = selected.Sum(effect => effect.Doubling) - old.Sum(effect => effect.Doubling);
        var rare = rewards.RareBaseChance * (selected.Sum(effect => effect.Rare) - old.Sum(effect => effect.Rare));
        var profiles = new HuntingFinitePhase[1 << setup.Count];
        for (var mask = 0; mask < profiles.Length; mask++)
        {
            var removed = selected.Where((_, index) => (mask & (1 << index)) == 0).ToArray();
            var percent = basis.OrdinaryQuantityPercent + selected.Sum(effect => effect.Quantity) - removed.Sum(effect => effect.Quantity);
            GatheringReward[] Rows(IReadOnlyList<GatheringReward> rows) => rows.Select(row => row with
                { Quantity = (int)Math.Clamp(Math.Truncate((row.Quantity + basis.QuantityFlat) * (1 + percent)), 1, int.MaxValue) }).ToArray();
            profiles[mask] = new(-removed.Sum(effect => effect.Chance), -removed.Sum(effect => effect.Reattempt),
                -removed.Sum(effect => effect.Doubling), -rewards.RareBaseChance * removed.Sum(effect => effect.Rare),
                Rows(basis.BaseProducts), Rows(basis.BaseFindings));
        }
        var rawChance = (hunt.RawFreshTrappingChance ?? hunt.RawTrappingSuccessChance ?? 0) + chance;
        HuntingRewardRates Rates(HuntingRewardRates rates, double? rawRare)
        {
            var raw = (rates.RawRareChance ?? rawRare ?? rates.RareChance) + rare;
            return rates with { RawDoubling = rates.RawDoubling + doubling, RawRareChance = raw,
                RareChance = rewards.HasRareSpecies ? Math.Clamp(raw, 0, 1) : 0 };
        }
        var current = Rates(rewards.Current, rewards.RawRareChance);
        var configured = hunt with
        {
            Optimization = null,
            RawFreshTrappingChance = rawChance, RawTrappingSuccessChance = Math.Clamp(rawChance, 0, 1),
            RawTrappingReattemptChance = (hunt.RawTrappingReattemptChance ?? 0) + retry,
            Rewards = rewards with { Products = profiles[^1].Products, Findings = profiles[^1].Findings,
                RawRareChance = current.RawRareChance, Current = current, Potion = null },
            Journal = journal with { FutureLevels = journal.FutureLevels.Select(row =>
            {
                var raw = (row.RawFreshTrappingChance ?? row.TrappingChance) + chance;
                return row with { RawFreshTrappingChance = raw, TrappingChance = Math.Clamp(raw, 0, 1),
                    Rewards = row.Rewards is { } rates ? Rates(rates, null) : null };
            }).ToArray() },
            FiniteEquipment = setup.Count == 0 ? null : new(setup.Select(supply =>
                new HuntingFiniteSupply(supply.Id, supply.Equipped, supply.Preservation)).ToArray(), profiles)
        };
        return activity with { Cycle = configured };
    }

    private static ProductionPlanRequest HuntingProcurementRequest(ProductionPlanRequest request)
    {
        // Equipment being compared cannot supply its own preparation. Retain permanent modifiers
        // and remove equipped finite benefits through the verified depleted profiles.
        GatheringActivitySnapshot Ordinary(GatheringActivitySnapshot source) =>
            source.Cycle is HuntingCycle { FiniteEquipment: { } finite } hunt
                ? source with { Cycle = hunt with { FiniteEquipment = finite with
                    { Supplies = finite.Supplies.Select(supply => supply with { Equipped = 0 }).ToArray() } } }
                : source;
        return new(request.Target, request.Inventory, request.Recipes, request.RecipeDefinitions,
            request.GatheringSources?.SelectMany(group => group).Select(Ordinary), request.PassiveSources,
            request.ShopPurchases.SelectMany(group => group).DistinctBy(row => row.PurchaseId),
            accessibleUntimedSources: request.AccessibleUntimedSources)
        { Model = request.Model, NoPreservation = request.NoPreservation, FarmingHerbs = request.FarmingHerbs,
            FishingUnlockTraining = request.FishingUnlockTraining };
    }

    internal static HuntingRanking.Result? OptimizeHuntingRanking(IReadOnlyList<HuntingRanking.Candidate> candidates,
        ProductionInventory inventory, long remaining, CancellationToken token, ProductionPlanRequest? acquisition, bool gold)
    {
        var baseline = HuntingRanking.FindBestCore(candidates, inventory, remaining, token, acquisition, gold);
        if (acquisition is null) return baseline;
        var scratch = NewHuntingScratch();
        return OptimizeHunting(acquisition, candidates.Select(candidate => candidate.Activity).ToArray(), baseline,
            result => result.Estimate, baseline?.Estimate.Gathering?.CyclesRequired ?? remaining,
            (setup, ledger, request, scenario) =>
            {
                var configured = candidates.Select(candidate => (candidate, activity: ConfiguredHunting(candidate.Activity, setup)))
                    .Where(entry => entry.activity is not null)
                    .Select(entry => entry.candidate with { Activity = entry.activity! }).ToArray();
                return HuntingRanking.FindBestCore(configured, inventory, remaining, token, request, gold, (candidate, target) =>
                {
                    scenario.OptionalCookingWork?.Visit();
                    var activity = candidate.Activity;
                    var cycle = (HuntingCycle)activity.Cycle!;
                    activity = activity with { Cycle = AdvanceHuntingJournal(cycle, activity.ActivityId, ledger) };
                    return CalculatePreparedHuntingCore(target, activity, inventory, request, token, scratch, ledger, scenario);
                });
            },
            (result, costs, time) => result with { Estimate = HuntingWithSupplies(result.Estimate, costs, time) }, token);
    }

    private static ProductionChainNode HuntingWithSupplies(ProductionChainNode node, IReadOnlyList<ProductionChainNode> costs, TimeSpan time) =>
        node with { TotalDuration = AddTime(node.TotalDuration, time), PreparationDuration = AddTime(node.PreparationDuration, time),
            Ingredients = [.. costs, .. node.Ingredients!.Where(row => !row.EquippedConsumable)] };

    private static ProductionChainNode OptimizeHuntingObjective(GatheringObjectiveTarget target,
        GatheringActivitySnapshot activity, ProductionInventory inventory, ProductionPlanRequest? acquisition,
        CancellationToken token, Lazy<HuntingProgressionForecaster.Scratch>? scratch)
    {
        var baseline = CalculatePreparedHuntingCore(target, activity, inventory, acquisition, token, scratch);
        if (activity.Cycle is not HuntingCycle { Optimization: not null } || acquisition is null)
            return baseline;
        return OptimizeHunting(acquisition, [activity], baseline, node => node,
            baseline.Gathering?.CyclesRequired ?? target.Remaining,
            (setup, ledger, request, scenario) =>
            {
                var configured = ConfiguredHunting(activity, setup);
                if (configured?.Cycle is not HuntingCycle hunt) return null;
                configured = configured with { Cycle = AdvanceHuntingJournal(hunt, activity.ActivityId, ledger) };
                return CalculatePreparedHuntingCore(target, configured, inventory, request, token, scratch, ledger, scenario);
            },
            HuntingWithSupplies, token) ?? baseline;
    }

    private static HuntingLevelPlan? OptimizeHuntingLevel(ProductionPlanRequest request, IReadOnlyList<HuntingLevelMethod> methods,
        double current, double target, bool useBank, HuntingLevelPlan? baseline, double bankedXp,
        HuntingLevelBankedRoute? bankedRoute, CancellationToken token)
    {
        if (!methods.Any(method => method.Activity.Cycle is HuntingCycle { Optimization: not null }))
            return baseline;
        CookingSupply[]? ownedSetup = null;
        ProductionChainNode? ownedPlan = null;
        var options = methods.Select(method => (method.Activity.Cycle as HuntingCycle)?.Optimization)
            .OfType<HuntingOptimizationProfile>().SelectMany(profile => profile.Options).DistinctBy(option => option.ItemId).ToArray();
        var optimized = OptimizeHunting(request, methods.Select(method => method.Activity).ToArray(), baseline, result => result.Plan,
            baseline?.Stages.Sum(stage => (double)stage.Captures) ?? (target - current) / methods.Min(method => method.Award),
            (setup, ledger, preparation, scenario) =>
            {
                var opening = Math.Min(target, current + ledger.HuntingXp);
                if (opening >= target)
                    return new HuntingLevelPlan(HuntingLevelNode(TimeSpan.Zero, TimeSpan.Zero, false, []),
                        [new("Hunting", current, opening, 0, TimeSpan.Zero, TimeSpan.Zero)], bankedXp)
                        { BankedRoute = bankedRoute };
                var configured = methods.Select(method => (method, activity: ConfiguredHunting(method.Activity, setup)))
                    .Where(entry => entry.activity is not null).Select(entry => entry.method with { Activity = entry.activity! }).ToArray();
                if (configured.Length == 0) return null;
                var result = scenario.HuntingLevel(configured, opening, target, false, token, ledger);
                if (useBank && setup.Count > 0 && result.End >= target &&
                    setup.All(supply => supply.Equipped <= options.First(option => option.ItemId == supply.Id).Equipped +
                        request.Inventory.GetItemQuantity(supply.Id).GetValueOrDefault()) &&
                    (ownedPlan is null || Better(result.Plan, ownedPlan)))
                {
                    ownedPlan = result.Plan;
                    var used = result.Plan.Ingredients!.Where(row => row.EquippedConsumable).GroupBy(row => row.Id)
                        .ToDictionary(group => group.Key, group => group.Sum(row => row.RequiredQuantity ?? 0));
                    ownedSetup = setup.Select(supply => supply with
                        { Equipped = (int)Math.Min(supply.Equipped, Math.Max(1, used.GetValueOrDefault(supply.Id))) }).ToArray();
                }
                return result.End >= target ? new HuntingLevelPlan(result.Plan, result.Stages, bankedXp)
                    { BankedRoute = bankedRoute } : null;
            },
            (result, costs, time) =>
            {
                var stages = result.Stages.Select(stage => stage with
                    { Materials = stage.Materials.Where(row => !row.EquippedConsumable).ToArray() }).ToArray();
                if (stages.Length > 0)
                    stages[0] = stages[0] with { StartXp = current, Preparation = stages[0].Preparation + time,
                        Materials = [.. costs, .. stages[0].Materials] };
                return result with { Stages = stages, Plan = result.Plan with
                    { TotalDuration = AddTime(result.Plan.TotalDuration, time), PreparationDuration = AddTime(result.Plan.PreparationDuration, time),
                        Ingredients = [.. costs, .. result.Plan.Ingredients!.Where(row => !row.EquippedConsumable)] } };
            }, token, useBank) ?? baseline;
        if (optimized is null || ownedSetup is null || !useBank)
            return optimized;
        var bankRequest = HuntingProcurementRequest(request);
        var bankScenario = new Scenario(bankRequest, GetCatalog(bankRequest), false, cancellationToken: token,
            bankedOnly: true, huntingScratch: NewHuntingScratch());
        var budget = OptionalSearchLimit.Adaptive(token);
        bankScenario.OptionalCookingWork = budget;
        budget.Resume();
        try
        {
            var equipped = options.Select(option => new CookingSupply(option.ItemId, (int)Math.Min(int.MaxValue, option.Equipped),
                0, option.Preservation)).ToArray();
            var funded = bankScenario.CookingProcurement(Allocations.Empty, ownedSetup, equipped, .025);
            if (funded.Preparation != TimeSpan.Zero) return optimized;
            var configured = methods.Select(method => (method, activity: ConfiguredHunting(method.Activity, ownedSetup)))
                .Where(entry => entry.activity is not null).Select(entry => entry.method with { Activity = entry.activity! }).ToArray();
            var route = bankScenario.HuntingBankedLevel(configured, current, target, token, funded.Ledger);
            if (route.EndXp > bankedXp || route.EndXp >= target && bankedRoute is { } prior &&
                route.Stages.Sum(stage => stage.Hunting.TotalMilliseconds + stage.Preparation.TotalMilliseconds) <
                prior.Stages.Sum(stage => stage.Hunting.TotalMilliseconds + stage.Preparation.TotalMilliseconds))
            {
                var rows = CookingSupplyRows(ownedSetup, equipped, funded.Costs, request.Inventory).ToArray();
                var stages = route.Stages.Select(stage => stage with
                    { Materials = stage.Materials.Where(row => !row.EquippedConsumable).ToArray() }).ToArray();
                if (stages.Length > 0) stages[0] = stages[0] with { Materials = [.. rows, .. stages[0].Materials] };
                optimized = optimized with { BankedXp = Math.Min(target, route.EndXp), BankedRoute = new(stages, route.EndXp) };
            }
        }
        catch (OptionalSearchLimit.Exhausted) { }
        finally { budget.Pause(); }
        return optimized;
    }

    private static T? OptimizeHunting<T>(ProductionPlanRequest request, IReadOnlyList<GatheringActivitySnapshot> activities,
        T? incumbent, Func<T, ProductionChainNode> plan, double horizon,
        Func<IReadOnlyList<CookingSupply>, Allocations, ProductionPlanRequest, Scenario, T?> evaluate,
        Func<T, IReadOnlyList<ProductionChainNode>, TimeSpan, T> attach, CancellationToken token, bool useBank = true)
        where T : class
    {
        var options = activities.Select(activity => (activity.Cycle as HuntingCycle)?.Optimization)
            .OfType<HuntingOptimizationProfile>().SelectMany(profile => profile.Options).DistinctBy(option => option.ItemId)
            .Select(option =>
            {
                var effect = HuntingEffect(option.ItemId);
                return new CookingSupply(option.ItemId, (int)Math.Min(int.MaxValue, option.Equipped),
                    effect.Quantity + 3 * effect.Chance + effect.Reattempt + effect.Doubling + effect.Rare / 4, option.Preservation);
            }).ToArray();
        if (options.Length == 0) return incumbent;
        var preparation = HuntingProcurementRequest(request);
        var scenario = new Scenario(preparation, GetCatalog(preparation), false, cancellationToken: token,
            excludeBankedItems: !useBank, huntingScratch: NewHuntingScratch());
        scenario.ShareAcquisitionEstimates(new());
        scenario.CacheLevelProductionBudgets(new());
        var inventory = useBank ? request.Inventory : new ProductionInventory(null);
        var best = incumbent;
        var incumbentSupplies = incumbent is null ? [] : plan(incumbent).Ingredients?.Where(node => node.EquippedConsumable).Select(node => node.Id).ToArray() ?? [];
        CookingSupply[]? bestOwned = options.Where(supply => incumbentSupplies.Contains(supply.Id))
            .Select(supply => supply with { Equipped = (int)Math.Min(int.MaxValue,
                supply.Equipped + inventory.GetItemQuantity(supply.Id).GetValueOrDefault()) }).ToArray();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var budget = OptionalSearchLimit.Adaptive(token);
        scenario.OptionalCookingWork = budget;
        horizon = Math.Clamp(horizon, 1, int.MaxValue - 1d);
        bool Compatible(string first, string second) => HuntingSlot(first) != HuntingSlot(second);
        budget.Resume();
        try
        {
            if (options.Any(option => option.Equipped > 0)) Compare([], false);
            foreach (var setup in CookingCoverage(options, inventory, horizon, compatible: Compatible, maximumSlots: 3))
            {
                if (budget.IsExhausted) break;
                Compare(setup, false);
            }
            foreach (var setup in CookingCoverage(options, inventory, horizon,
                (supply, limit) => scenario.CookingBankProduction(supply.Id, limit, .025),
                bestOwned: () => bestOwned, compatible: Compatible, maximumSlots: 3,
                batchSizes: scenario.CookingProcurementBatchSizes))
            {
                if (budget.IsExhausted) break;
                Compare(setup, true);
            }
        }
        catch (OptionalSearchLimit.Exhausted) { }
        finally { budget.Pause(); }
        return best;

        void Compare(CookingSupply[] setup, bool procurement, bool refine = true)
        {
            token.ThrowIfCancellationRequested();
            if (!scenario.CanProcureCooking(setup, options, out var needs) ||
                (needs = setup.Any(supply => supply.Equipped > options.First(option => option.Id == supply.Id).Equipped +
                    inventory.GetItemQuantity(supply.Id).GetValueOrDefault())) && !procurement ||
                !seen.Add(string.Join("|", setup.Select(supply => $"{supply.Id}:{supply.Equipped}"))))
                return;
            if (!budget.TryBeginCandidate(needs, .1)) return;
            var funded = scenario.CookingProcurement(Allocations.Empty, setup, options, .025, creditSkill: "MelvorBase:Hunting");
            if (funded.Preparation is not { } time) { budget.EndCandidate(false, false); return; }
            var candidate = evaluate(setup, funded.Ledger, preparation, scenario);
            var total = candidate is null ? null : AddTime(plan(candidate).TotalDuration, time);
            if (candidate is null || total is null || plan(candidate).IsAcquisitionBlocked)
            {
                budget.EndCandidate(false, false);
                return;
            }
            var spent = plan(candidate).Ingredients?.Where(node => node.EquippedConsumable)
                .GroupBy(node => node.Id).ToDictionary(group => group.Key, group => group.Sum(row => row.RequiredQuantity ?? 0));
            var rows = CookingSupplyRows(setup, options, funded.Costs, inventory).Select(row =>
            {
                if (needs || spent is null) return row;
                var quantity = Math.Min(row.RequiredQuantity.GetValueOrDefault(), Math.Max(1, spent.GetValueOrDefault(row.Id)));
                var equipped = (long)Math.Min(quantity, row.CookingEquipped);
                return row with { RequiredQuantity = quantity, CookingEquipped = equipped,
                    InventoryUsed = Math.Min(row.InventoryUsed.GetValueOrDefault(), quantity - equipped) };
            }).ToArray();
            candidate = attach(candidate, rows, time);
            var improved = best is null || plan(best).IsAcquisitionBlocked || plan(best).TotalDuration is null || Better(plan(candidate), plan(best));
            if (improved)
            {
                best = candidate;
                if (!needs) bestOwned = setup;
            }
            budget.EndCandidate(true, improved);
            if (!refine || !needs || budget.IsExhausted) return;
            // Reprice smaller funded coverage after preparation has changed the remaining hunt.
            if (spent is null || spent.Count == 0) return;
            var reduced = setup.Select(supply => supply with
                { Equipped = (int)Math.Min(supply.Equipped, spent.GetValueOrDefault(supply.Id)) })
                .Where(supply => supply.Equipped > 0).ToArray();
            if (reduced.Length > 0 && !reduced.SequenceEqual(setup)) Compare(reduced, true, false);
        }
    }
}
