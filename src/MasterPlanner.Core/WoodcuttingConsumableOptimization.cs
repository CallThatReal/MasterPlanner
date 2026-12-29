// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace MasterPlanner.Core;

public static partial class ProductionChainCalculator
{
    public const string WoodcuttingStake = "MelvorBase:WildebeastStake";
    public static IReadOnlyList<string> WoodcuttingSupplyIds { get; } = Array.AsReadOnly(new[]
    {
        "MelvorBase:WoodcuttingPotionP1A", "MelvorBase:WoodcuttingPotionP2A", "MelvorBase:WoodcuttingPotionP2B",
        "MelvorBase:SuperWoodcuttingPotionP1A", "MelvorBase:SuperWoodcuttingPotionP2A", "MelvorBase:SuperWoodcuttingPotionP2B",
        WoodcuttingStake
    });

    public static (double Damage, double Nest, double Cut) WoodcuttingEffect(string id) => id switch
    {
        "MelvorBase:WoodcuttingPotionP1A" or WoodcuttingStake => (.04, 0, 0),
        "MelvorBase:WoodcuttingPotionP2A" => (.08, 0, 0),
        "MelvorBase:WoodcuttingPotionP2B" => (.04, .00125, 0),
        "MelvorBase:SuperWoodcuttingPotionP1A" => (.08, .00125, 0),
        "MelvorBase:SuperWoodcuttingPotionP2A" => (.15, .00125, 0),
        "MelvorBase:SuperWoodcuttingPotionP2B" => (.08, .00125, .0005),
        _ => default
    };

    private static GatheringActivitySnapshot? ConfiguredWoodcutting(GatheringActivitySnapshot activity, IReadOnlyList<CookingSupply> setup, Allocations ledger)
    {
        if (activity.Cycle is not WoodcuttingCycle { Optimization: { } basis } ||
            setup.Any(supply => !basis.Options.Any(option => option.ItemId == supply.Id)) ||
            setup.Count(supply => supply.Id != WoodcuttingStake) > 1 || setup.Count(supply => supply.Id == WoodcuttingStake) > 1)
            return null;
        var ordinary = basis.Ordinary;
        if (ordinary.RawDoubleDamage is not { } damage) return null;
        var profiles = new WoodcuttingCycle[1 << setup.Count];
        for (var mask = 0; mask < profiles.Length; mask++)
        {
            var effects = setup.Where((_, index) => (mask & (1 << index)) != 0).Select(supply => WoodcuttingEffect(supply.Id)).ToArray();
            var rewards = ordinary.Rewards;
            if (rewards is not null)
            {
                if (basis.RewardMultipliers.Count != rewards.Entries.Count) return null;
                var rows = rewards.Entries.Select((row, index) =>
                {
                    var bonus = row.Cadence == GatheringRewardCadence.OnCompletion ? effects.Sum(effect => effect.Cut) :
                        row.Cadence == GatheringRewardCadence.OnHit && row.ItemId == "MelvorBase:BirdNest" ? effects.Sum(effect => effect.Nest) : 0;
                    return row with { Chance = row.Chance + bonus * basis.RewardMultipliers[index] };
                }).ToArray();
                if (rows.Any(row => row.Chance is not (>= 0 and <= 1))) return null;
                var remaining = Math.Max(0, rewards.OvergrowthStacks - ledger.Overgrowth.GetValueOrDefault(activity.ActivityId));
                rewards = rewards with
                {
                    Entries = rows,
                    ProjectedOvergrowth = rewards.ProjectedOvergrowth + (ledger.ProjectedOvergrowth?.GetValueOrDefault(activity.ActivityId) ?? 0)
                };
                if (remaining != rewards.OvergrowthStacks)
                {
                    rows = remaining == 0 ? rows.Select(row => row with
                        { Quantity = row.Quantity - row.OvergrowthQuantity.GetValueOrDefault(), OvergrowthQuantity = 0 }).ToArray() : rows;
                    rewards = rewards with { OvergrowthStacks = (int)remaining, Entries = rows };
                }
            }
            profiles[mask] = ordinary with { RawDoubleDamage = Math.Clamp(damage + effects.Sum(effect => effect.Damage), 0, 1),
                Rewards = rewards, Optimization = null, FiniteSupplies = null };
        }
        return activity with { Cycle = profiles[^1] with { FiniteSupplies = setup.Count == 0 ? null :
            new(setup.Select(supply => new WoodcuttingSupply(supply.Id, supply.Equipped, supply.Preservation)).ToArray(), profiles) } };
    }

    public static WoodcuttingRoutes.Route? OptimizeWoodcuttingReward(ProductionPlanRequest request,
        IReadOnlyList<GatheringActivitySnapshot> activities, long remaining, string unit, string? selected = null, CancellationToken token = default)
    {
        WoodcuttingRoutes.Route? Evaluate(IReadOnlyList<CookingSupply>? setup, Allocations ledger, IReadOnlyList<ProductionChainNode> costs)
        {
            var candidates = setup is null ? activities : activities.Select(activity => ConfiguredWoodcutting(activity, setup, ledger))
                .OfType<GatheringActivitySnapshot>().ToArray();
            if (unit == "GP") return WoodcuttingRoutes.Gold(candidates, remaining, selected, token);
            if (unit == "sticks") return WoodcuttingRoutes.Sticks(candidates, remaining, selected, token);
            var activity = candidates.FirstOrDefault(candidate => candidate.ActivityId == selected);
            if (activity is null) return null;
            var estimate = GatheringCalculator.Calculate(activity, remaining, false, countActions: true,
                countWoodcuttingDamage: unit == "damage", cancellationToken: token);
            return estimate.Duration is { } duration ? new WoodcuttingRoutes.Route(activity.ActivityId, duration, unit == "damage" ? null : estimate.Cycles)
                { FiniteSpent = estimate.WoodcuttingSupplyDosesUsed } : null;
        }
        return OptimizeWoodcutting(request, activities, Evaluate, remaining, token, false);
    }

    public static WoodcuttingRoutes.Route? OptimizeWoodcuttingLevel(ProductionPlanRequest request,
        IReadOnlyList<WoodcuttingRoutes.LevelMethod> methods, double current, double target, double cap, string? selected = null,
        CancellationToken token = default)
    {
        WoodcuttingRoutes.Route? Evaluate(IReadOnlyList<CookingSupply>? setup, Allocations ledger, IReadOnlyList<ProductionChainNode> costs)
        {
            var openingXp = Math.Min(cap, current + ProcurementXp(costs, node => node.WoodcuttingPreparationXp.GetValueOrDefault()));
            if (methods.Count == 0) return null;
            if (openingXp >= target)
            {
                var id = selected ?? methods[0].Activity.ActivityId;
                return new WoodcuttingRoutes.Route(id, TimeSpan.Zero) { LevelSteps = [new(id, 0, current, openingXp)] };
            }
            var configured = setup is null ? methods : methods.Select(method => (method, activity: ConfiguredWoodcutting(method.Activity, setup, ledger)))
                .Where(entry => entry.activity is not null).Select(entry => entry.method with { Activity = entry.activity! }).ToArray();
            var route = WoodcuttingRoutes.Level(configured, openingXp, target, selected, token);
            if (route is not null && route.LevelSteps is null && selected is not null &&
                configured.FirstOrDefault(method => method.Activity.ActivityId == selected)?.XpPerCut is > 0 and var award)
            {
                var cuts = Math.Ceiling((target - openingXp) / award);
                route = route with { LevelSteps = [new(selected, cuts, openingXp, Math.Min(cap, openingXp + cuts * award))] };
            }
            return route;
        }
        return OptimizeWoodcutting(request, methods.Select(method => method.Activity).ToArray(), Evaluate, target - current, token, true);
    }

    private static WoodcuttingRoutes.Route? OptimizeWoodcutting(ProductionPlanRequest request, IReadOnlyList<GatheringActivitySnapshot> activities,
        Func<IReadOnlyList<CookingSupply>?, Allocations, IReadOnlyList<ProductionChainNode>, WoodcuttingRoutes.Route?> evaluate,
        double fallbackHorizon, CancellationToken token, bool level)
    {
        var best = evaluate(null, Allocations.Empty, []);
        var options = activities.Select(activity => (activity.Cycle as WoodcuttingCycle)?.Optimization).OfType<WoodcuttingOptimizationProfile>()
            .SelectMany(profile => profile.Options).DistinctBy(supply => supply.ItemId)
            .Select(supply =>
            {
                var effect = WoodcuttingEffect(supply.ItemId);
                return new CookingSupply(supply.ItemId, (int)Math.Min(int.MaxValue, supply.Equipped),
                    effect.Damage + effect.Nest * 40 + effect.Cut * 40, supply.Preservation);
            }).ToArray();
        if (options.Length == 0) return best;
        var minimum = activities.Where(activity => activity.RawHitInterval > 0).Select(activity => activity.RawHitInterval!.Value).DefaultIfEmpty(1000).Min();
        var horizon = Math.Clamp(best is null ? fallbackHorizon : best.Duration.TotalMilliseconds / minimum, 1, int.MaxValue - 1d);
        var canGenerateOvergrowth = activities.Any(activity => activity.Cycle is WoodcuttingCycle { Rewards.Entries: { } entries } &&
            entries.Any(row => row.NewOvergrowthQuantity > 0)) &&
            request.GatheringSources?.SelectMany(group => group).Any(source => source.Cycle is WoodcuttingCycle { OvergrowthGeneration: not null }) == true;

        // Proposed supplies cannot assist their own procurement. Ordinary Woodcutting can
        // still gather sticks, logs and herbs and generate Overgrowth for the funded route.
        GatheringActivitySnapshot Ordinary(GatheringActivitySnapshot source) =>
            source.Cycle is WoodcuttingCycle { FiniteSupplies: { } profile }
                ? WoodcuttingTimeline.WithRemaining(source, profile.Supplies.ToDictionary(supply => supply.ItemId, supply => supply.Equipped)) : source;
        var preparation = new ProductionPlanRequest(request.Target, request.Inventory, request.Recipes, request.RecipeDefinitions,
            request.GatheringSources?.SelectMany(group => group).Select(Ordinary), request.PassiveSources,
            request.ShopPurchases.SelectMany(group => group).DistinctBy(row => row.PurchaseId), accessibleUntimedSources: request.AccessibleUntimedSources)
        { Model = request.Model, NoPreservation = request.NoPreservation, FarmingHerbs = request.FarmingHerbs, FishingUnlockTraining = request.FishingUnlockTraining };
        var scenario = new Scenario(preparation, GetCatalog(preparation), false, cancellationToken: token, huntingScratch: NewHuntingScratch());
        scenario.ShareAcquisitionEstimates(new());
        scenario.CacheLevelProductionBudgets(new());
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var work = OptionalSearchLimit.Adaptive(token);
        CookingSupply[]? bestOwned = options.Where(supply => best?.FiniteSpent?.GetValueOrDefault(supply.Id) > 0)
            .Select(supply => supply with { Equipped = (int)Math.Min(int.MaxValue,
                supply.Equipped + request.Inventory.GetItemQuantity(supply.Id).GetValueOrDefault()) }).ToArray();
        bool Compatible(string a, string b) => a == WoodcuttingStake || b == WoodcuttingStake;
        Compare([], false);
        foreach (var setup in CookingCoverage(options, request.Inventory, horizon, compatible: Compatible))
        {
            if (!scenario.CanProcureCooking(setup, options, out var needs) || needs) continue;
            Compare(setup, false);
        }
        scenario.OptionalCookingWork = work;
        work.Resume();
        try
        {
            foreach (var setup in CookingCoverage(options, request.Inventory, horizon,
                (supply, limit) => scenario.CookingBankProduction(supply.Id, limit, .025),
                bestOwned: () => bestOwned, compatible: Compatible, batchSizes: scenario.CookingProcurementBatchSizes))
            {
                token.ThrowIfCancellationRequested();
                if (work.IsExhausted) break;
                Compare(setup, true);
            }
        }
        catch (OptionalSearchLimit.Exhausted) { }
        finally { work.Pause(); }
        return best;

        void Compare(CookingSupply[] setup, bool optional, bool refine = true)
        {
            token.ThrowIfCancellationRequested();
            if (!scenario.CanProcureCooking(setup, options, out var needs) || needs && !optional) return;
            var rawKey = string.Join("|", setup.Select(supply => $"{supply.Id}:{supply.Equipped}"));
            if (!seen.Add(rawKey)) return;
            var mayEarnXp = needs && (level || canGenerateOvergrowth);
            var optimistic = mayEarnXp ? null : evaluate(setup, Allocations.Empty, []);
            if (!mayEarnXp && (optimistic is null || optimistic.Duration >= (best?.Duration ?? TimeSpan.MaxValue))) return;
            if (optimistic?.FiniteSpent is { } spent)
            {
                setup = setup.Select(supply => supply with { Equipped = (int)Math.Min(supply.Equipped, spent.GetValueOrDefault(supply.Id)) })
                    .Where(supply => supply.Equipped > 0).ToArray();
                if (!scenario.CanProcureCooking(setup, options, out needs)) return;
            }
            if (optional && !work.TryBeginCandidate(needs, .1)) return;
            var funded = scenario.CookingProcurement(Allocations.Empty, setup, options, .025,
                creditSkill: level ? "MelvorBase:Woodcutting" : null);
            if (funded.Preparation is not { } prep)
            {
                if (optional) work.EndCandidate(false, false);
                if (mayEarnXp && refine && !work.IsExhausted && evaluate(setup, Allocations.Empty, [])?.FiniteSpent is { Count: > 0 } training)
                {
                    var smaller = setup.Select(supply => supply with { Equipped = (int)Math.Min(supply.Equipped, training.GetValueOrDefault(supply.Id)) })
                        .Where(supply => supply.Equipped > 0).ToArray();
                    if (smaller.Length > 0 && !smaller.SequenceEqual(setup)) Compare(smaller, true, false);
                }
                return;
            }
            var candidate = evaluate(setup, funded.Ledger, funded.Costs);
            var total = candidate is null ? null : AddTime(candidate.Duration, prep);
            var improved = total is { } timed && timed < (best?.Duration ?? TimeSpan.MaxValue);
            if (optional) work.EndCandidate(total.HasValue, improved);
            if (improved)
            {
                if (!needs) bestOwned = setup;
                var rows = CookingSupplyRows(setup, options, funded.Costs, request.Inventory).ToArray();
                best = candidate! with { Duration = total!.Value, Supplies = rows };
            }
            if (mayEarnXp && refine && candidate?.FiniteSpent is { Count: > 0 } used && !work.IsExhausted)
            {
                var reduced = setup.Select(supply => supply with { Equipped = (int)Math.Min(supply.Equipped, used.GetValueOrDefault(supply.Id)) })
                    .Where(supply => supply.Equipped > 0).ToArray();
                if (reduced.Length > 0 && !reduced.SequenceEqual(setup)) Compare(reduced, true, false);
            }
        }
    }
}
