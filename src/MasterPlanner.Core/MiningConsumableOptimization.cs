// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace MasterPlanner.Core;

public sealed record MiningOptimizationProfile(string Category, MiningDepletedStats Ordinary, double BaseBreakChance,
    double OrdinaryBreakModifier, double BaseInterval, double OrdinaryFlatInterval, double PercentInterval,
    double GeodePercentMultiplier, double TickInterval, int UtilitySlots, IReadOnlyList<MiningFiniteSupply> Options);

public static partial class ProductionChainCalculator
{
    public const string MiningNails = "MelvorBase:ThornbackSpikedNails";
    public const string MiningSplint = "MelvorBase:AncientStoneSplint";
    public static IReadOnlyList<string> MiningPotionIds { get; } = Array.AsReadOnly(new[]
    {
        "MelvorBase:MiningPotionP1A", "MelvorBase:MiningPotionP2A", "MelvorBase:MiningPotionP2B",
        "MelvorBase:SuperMiningPotionP1A", "MelvorBase:SuperMiningPotionP2A", "MelvorBase:SuperMiningPotionP2B"
    });
    public static IReadOnlyList<string> MiningLogIds { get; } = Array.AsReadOnly(new[]
    { "MelvorBase:StarfallSightingsLog", "MelvorBase:GoldenStarfallSightingsLog", "MelvorBase:MeteoriteSightingsLog" });
    public static bool IsMiningPotion(string id) => MiningPotionIds.Contains(id, StringComparer.Ordinal);

    // Native definition contributions, scoped to the selected rock. An all-hit trigger
    // can still consume a Super potion on a rock without an applicable bonus.
    public static (double Chance, int Quantity, double Prospecting, double Interval, double Geode, bool Eligible) MiningEffect(string id, string? category)
    {
        var ore = category == "MelvorBase:Ore";
        var essence = category == "MelvorBase:Essence";
        var gem = category == "MelvorBase:Gem";
        return id switch
        {
            "MelvorBase:MiningPotionP1A" => (ore ? .25 : 0, 0, 0, 0, 0, ore),
            "MelvorBase:MiningPotionP2A" => (ore ? .5 : 0, 0, 0, 0, 0, ore),
            "MelvorBase:MiningPotionP2B" => (ore ? .25 : 0, essence ? 1 : 0, 0, 0, 0, ore || essence),
            "MelvorBase:SuperMiningPotionP1A" => (ore ? .5 : 0, essence ? 1 : 0, 0, 0, 0, ore || essence),
            "MelvorBase:SuperMiningPotionP2A" => (ore || gem ? .5 : 0, essence ? 1 : 0, 0, 0, 0, true),
            "MelvorBase:SuperMiningPotionP2B" => (ore ? .5 : 0, essence ? 1 : 0, 0, 0, .005, true),
            MiningNails => (0, 0, .03, 0, 0, true),
            MiningSplint => (0, 0, 0, -100, 0, true),
            _ => default
        };
    }

    private static GatheringActivitySnapshot? ConfiguredMining(GatheringActivitySnapshot activity, IReadOnlyList<CookingSupply> setup,
        Allocations ledger)
    {
        if (activity.Cycle is not MiningCycle { Optimization: { } basis } opening)
            return null;
        var selected = setup.Where(supply => supply.Equipped > 0 && MiningEffect(supply.Id, basis.Category).Eligible).ToArray();
        if (setup.Any(supply => !basis.Options.Any(option => option.ItemId == supply.Id)) ||
            setup.Count(supply => IsMiningPotion(supply.Id)) > 1 || setup.Count(supply => !IsMiningPotion(supply.Id)) > basis.UtilitySlots ||
            setup.Select(supply => supply.Id).Distinct(StringComparer.Ordinal).Count() != setup.Count)
            return null;
        var supplies = selected.Select(supply => new MiningFiniteSupply(supply.Id, supply.Equipped, supply.Preservation, supply.Id == MiningNails)).ToArray();
        var profiles = new MiningDepletedStats[1 << supplies.Length];
        for (var mask = 0; mask < profiles.Length; mask++)
        {
            var effects = supplies.Where((_, index) => (mask & (1 << index)) != 0)
                .Select(supply => MiningEffect(supply.ItemId, basis.Category)).ToArray();
            var interval = Math.Floor((basis.BaseInterval + basis.OrdinaryFlatInterval + effects.Sum(effect => effect.Interval)) * (1 + basis.PercentInterval));
            if (interval < basis.TickInterval || basis.TickInterval <= 0) return null;
            interval = Math.Round(interval / basis.TickInterval) * basis.TickInterval;
            var minimum = basis.Ordinary.Cycle.RawMinimumProspecting + effects.Sum(effect => effect.Prospecting);
            if (minimum is not (>= 0 and <= 1)) return null;
            var chance = Math.Clamp(basis.BaseBreakChance * (1 + basis.OrdinaryBreakModifier + effects.Sum(effect => effect.Chance)), 0, 1);
            var rewards = basis.Ordinary.Cycle.Rewards;
            if (rewards is not null && effects.Sum(effect => effect.Geode) is > 0 and var geode)
            {
                var entries = rewards.Entries.Select(row => row is { ItemId: "MelvorBase:Geode", Cadence: GatheringRewardCadence.OnHit }
                    ? row with { Chance = row.Chance + geode * basis.GeodePercentMultiplier } : row).ToArray();
                if (entries.Any(row => row.Chance is not (>= 0 and <= 1))) return null;
                rewards = rewards with { Entries = entries };
            }
            profiles[mask] = basis.Ordinary with { Interval = interval, Quantity = basis.Ordinary.Quantity + effects.Sum(effect => effect.Quantity),
                Cycle = basis.Ordinary.Cycle with { RawBreakChance = chance, RawMinimumProspecting = minimum, Rewards = rewards } };
        }
        var initial = profiles[^1];
        var logs = opening.SightingsLogs;
        if (logs is not null) logs = logs with { Equipped = Math.Max(0, logs.Equipped - ledger.EquippedSupplies.GetValueOrDefault(logs.ItemId)) };
        return activity with { RawHitInterval = initial.Interval, RawDoubling = initial.Doubling, EffectiveYield = initial.Quantity,
            DoublableYield = initial.Quantity, Cycle = initial.Cycle with { SightingsLogs = logs, InitialProspecting = opening.InitialProspecting,
                RewardItemId = opening.RewardItemId, FiniteSupplies = supplies.Length == 0 ? null : new(supplies, profiles) } };
    }

    private static ProductionInventory MiningRemainingInventory(ProductionInventory original, Allocations ledger) => new(null,
        itemBalances: MiningLogIds.Where(id => original.GetItemQuantity(id).HasValue).ToDictionary(id => id, id =>
            (long)Math.Max(0, ledger.Stock.TryGetValue(new(ProductionMaterialKind.Item, id), out var stock)
                ? stock.Inventory.GetValueOrDefault() : original.GetItemQuantity(id).GetValueOrDefault()), StringComparer.Ordinal));

    public sealed record MiningRewardOptimization(GatheringActivitySnapshot? Activity, ProductionChainNode? Plan,
        MiningGoldRoute? Mixed, IReadOnlyList<string> Untimed);
    public sealed record MiningOptimizationMethod(GatheringActivitySnapshot Activity, double? UnlockXp, double BreakXp);
    private sealed record MiningEvaluation<T>(T Value, TimeSpan Duration, IReadOnlyDictionary<string, double> Spent) where T : class;

    public static MiningRewardOptimization OptimizeMiningReward(ProductionPlanRequest request,
        IReadOnlyList<GatheringActivitySnapshot> activities, long remaining, bool gold, string? selected = null,
        CancellationToken token = default)
    {
        var initial = Evaluate(null, Allocations.Empty, []);
        var baseline = initial?.Value ?? new(null, null, null, []);
        var result = OptimizeMining(request, activities, initial, Evaluate, Attach, remaining, token);
        return result?.Value ?? baseline;

        MiningEvaluation<MiningRewardOptimization>? Evaluate(IReadOnlyList<CookingSupply>? setup, Allocations ledger, IReadOnlyList<ProductionChainNode> costs)
        {
            var candidates = setup is null ? activities : activities.Select(activity => ConfiguredMining(activity, setup, ledger))
                .OfType<GatheringActivitySnapshot>().ToArray();
            var inventory = MiningRemainingInventory(request.Inventory, ledger);
            var ranked = selected is null ? RankMiningReward(candidates, remaining, inventory, gold, token) : default;
            var winner = selected is null ? ranked.Winner : candidates.FirstOrDefault(activity => activity.ActivityId == selected);
            if (winner is null) return new(new(null, null, null, ranked.Untimed ?? []), TimeSpan.MaxValue, new Dictionary<string, double>());
            if (ranked.Mixed is { } mixed)
                winner = candidates.FirstOrDefault(activity => activity.ActivityId == mixed.Steps[0].ActivityId) ?? winner;
            var plan = Calculate(new(winner.Identity?.SkillId ?? "MelvorBase:Mining", winner.ActivityId, remaining) { CountGoldValue = gold }, winner, inventory, token).Expected;
            if (ranked.Mixed is { } route) plan = PresentMixedMiningGold(plan, route);
            var duration = !plan.IsLocked && plan.UnresolvedQuantity == 0 && plan.Ingredients?.Any(node => node.MiningLogs?.NeedsExternalSupply == true) != true
                ? plan.TotalDuration ?? TimeSpan.MaxValue : TimeSpan.MaxValue;
            var estimate = ranked.Mixed is null ? GatheringCalculator.Calculate(winner, remaining, false, countActions: true,
                countGoldValue: gold, cancellationToken: token) : null;
            var spent = ranked.Mixed?.FiniteSpent ?? estimate?.MiningSupplyDosesUsed ?? new Dictionary<string, long>();
            return new(new(winner, plan, ranked.Mixed, ranked.Untimed ?? []), duration,
                spent.ToDictionary(entry => entry.Key, entry => (double)entry.Value));
        }

        MiningRewardOptimization Attach(MiningRewardOptimization result, IReadOnlyList<ProductionChainNode> supplies, TimeSpan preparation)
        {
            var plan = result.Plan!;
            return result with { Plan = plan with { Ingredients = [.. supplies, .. plan.Ingredients ?? []],
                PreparationDuration = preparation, TotalDuration = AddTime(preparation, plan.TotalDuration) } };
        }
    }

    public static MiningLevelRoute? OptimizeMiningLevel(ProductionPlanRequest request, IReadOnlyList<MiningOptimizationMethod> methods,
        double current, double target, double cap, string? selected = null, CancellationToken token = default)
    {
        var initial = Evaluate(null, Allocations.Empty, []);
        var activities = methods.Select(method => method.Activity).ToArray();
        var fallbackHorizon = (target - current) / Math.Max(1, methods.Select(method => method.BreakXp).DefaultIfEmpty(1).Max());
        return OptimizeMining(request, activities, initial, Evaluate, Attach, fallbackHorizon, token, creditPreparationXp: true)?.Value ?? initial?.Value;

        MiningEvaluation<MiningLevelRoute>? Evaluate(IReadOnlyList<CookingSupply>? setup, Allocations ledger, IReadOnlyList<ProductionChainNode> costs)
        {
            var configured = methods.Select(method => (Method: method, Activity: setup is null ? method.Activity : ConfiguredMining(method.Activity, setup, ledger)))
                .Where(entry => entry.Activity?.Cycle is MiningCycle)
                .Select(entry => new ProgressionMethod<MiningLevelStats>(entry.Method.Activity.ActivityId, entry.Method.UnlockXp,
                    new(entry.Method.BreakXp, new(entry.Activity!.RawHitInterval, (MiningCycle)entry.Activity.Cycle!)))).ToArray();
            var openingXp = Math.Min(cap, current + ProcurementXp(costs, node => node.MiningPreparationXp.GetValueOrDefault()));
            var route = openingXp >= target
                ? new MiningLevelRoute(TimeSpan.Zero, [new(selected ?? methods[0].Activity.ActivityId, 0, current, openingXp)],
                    new Dictionary<string, MiningLogEstimate>())
                : ForecastMiningLevel(configured, MiningRemainingInventory(request.Inventory, ledger), openingXp, target, cap, selected, token);
            return route is null ? null : new(route, route.Logs.Values.Any(log => log.NeedsExternalSupply) ? TimeSpan.MaxValue : route.Duration, route.FiniteSpent);
        }

        MiningLevelRoute Attach(MiningLevelRoute route, IReadOnlyList<ProductionChainNode> supplies, TimeSpan preparation)
        {
            var steps = route.Steps.ToArray();
            if (steps.Length > 0) steps[0] = steps[0] with { Materials = [.. supplies, .. steps[0].Materials] };
            return route with { Duration = AddTime(route.Duration, preparation) ?? TimeSpan.MaxValue, Steps = steps, Preparation = preparation };
        }
    }

    private static MiningEvaluation<T>? OptimizeMining<T>(ProductionPlanRequest request, IReadOnlyList<GatheringActivitySnapshot> activities,
        MiningEvaluation<T>? incumbent, Func<IReadOnlyList<CookingSupply>?, Allocations, IReadOnlyList<ProductionChainNode>, MiningEvaluation<T>?> evaluate,
        Func<T, IReadOnlyList<ProductionChainNode>, TimeSpan, T> attach, double fallbackHorizon, CancellationToken token, bool creditPreparationXp = false) where T : class
    {
        var profiles = activities.Select(activity => (activity.Cycle as MiningCycle)?.Optimization).OfType<MiningOptimizationProfile>().ToArray();
        if (profiles.Length == 0) return incumbent;
        var options = profiles.SelectMany(profile => profile.Options).DistinctBy(supply => supply.ItemId).ToArray();
        if (options.Length == 0) return incumbent;
        var equipped = options.Select(option => new CookingSupply(option.ItemId, (int)Math.Min(int.MaxValue, option.Equipped), 0, option.Preservation)).ToArray();
        var procurement = MiningProcurementRequest(request);
        var scenario = new Scenario(procurement, GetCatalog(procurement), false, cancellationToken: token, huntingScratch: NewHuntingScratch());
        scenario.ShareAcquisitionEstimates(new());
        scenario.CacheLevelProductionBudgets(new());
        var best = incumbent;
        var minimumInterval = profiles.Min(profile => Math.Max(profile.TickInterval,
            Math.Round(Math.Floor((profile.BaseInterval + profile.OrdinaryFlatInterval - 100) * (1 + profile.PercentInterval)) / profile.TickInterval) * profile.TickInterval));
        var horizon = incumbent?.Duration is { } baseline && baseline < TimeSpan.MaxValue
            ? Math.Max(1, baseline.TotalMilliseconds / minimumInterval) : Math.Max(1, fallbackHorizon * 4);
        int Full(CookingSupply option) => (int)Math.Clamp(Math.Ceiling(horizon * (1 - option.Preservation)), 1, int.MaxValue);
        int Owned(CookingSupply option) => (int)Math.Min(Full(option), equipped.First(opening => opening.Id == option.Id).Equipped + (decimal)request.Inventory.GetItemQuantity(option.Id).GetValueOrDefault());

        var utilities = equipped.Where(option => !IsMiningPotion(option.Id)).ToArray();
        var utilitySlots = profiles.Min(profile => profile.UtilitySlots);
        var patterns = new List<CookingSupply[]>();
        foreach (var potion in equipped.Where(option => IsMiningPotion(option.Id)).Prepend(null))
            for (var mask = 0; mask < 1 << utilities.Length; mask++)
            {
                var available = utilities.Where((_, index) => (mask & (1 << index)) != 0).ToArray();
                if (available.Length > utilitySlots || potion is null && available.Length == 0) continue;
                patterns.Add(potion is null ? available : [potion, .. available]);
            }
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var tried = new HashSet<string>(StringComparer.Ordinal);
        var bankProduction = new Dictionary<string, int>(StringComparer.Ordinal);
        var work = OptionalSearchLimit.Adaptive(token);
        CookingSupply[]? bestOwned = equipped.Where(supply => best?.Spent.GetValueOrDefault(supply.Id) > 0)
            .Select(supply => supply with { Equipped = Owned(supply) }).ToArray();
        Compare([], false);
        foreach (var pattern in patterns)
        {
            token.ThrowIfCancellationRequested();
            var owned = pattern.Select(option => option with { Equipped = Owned(option) }).Where(option => option.Equipped > 0).ToArray();
            if (owned.Length == pattern.Length) Compare(owned, false);
        }

        scenario.OptionalCookingWork = work;
        work.Resume();
        try
        {
            // Compare promising configurations first, with bounded procurement and bank-funded partial coverage.
            double Promise(CookingSupply[] pattern) => profiles.Max(profile => pattern.Sum(option =>
            {
                var effect = MiningEffect(option.Id, profile.Category);
                return effect.Chance + effect.Quantity * .2 + effect.Prospecting * 2 - effect.Interval / profile.BaseInterval + effect.Geode * 50;
            })) / (1 + .25 * (pattern.Length - 1));
            int Bank(CookingSupply option)
            {
                if (!bankProduction.TryGetValue(option.Id, out var extra))
                    bankProduction[option.Id] = extra = scenario.CookingBankProduction(option.Id, Math.Max(0, Full(option) - Owned(option)), .025);
                return extra;
            }
            IEnumerable<int> Funded(CookingSupply option)
            {
                var owned = Owned(option);
                var extra = Bank(option);
                return new[] { owned + extra }.Concat(FundedIntermediateQuantities(owned, extra,
                    scenario.CookingProcurementBatchSizes(option.Id))).Where(quantity => quantity > owned).Distinct();
            }
            if (bestOwned is { Length: > 0 } preferred)
                for (var i = 0; i < preferred.Length; i++)
                    foreach (var quantity in Funded(preferred[i]))
                    {
                        var extension = preferred.ToArray();
                        extension[i] = extension[i] with { Equipped = quantity };
                        Compare(extension, true);
                    }
            foreach (var pattern in patterns.OrderByDescending(Promise))
            {
                token.ThrowIfCancellationRequested();
                if (work.IsExhausted) break;
                var full = pattern.Select(option =>
                {
                    var maximum = option with { Equipped = Full(option) };
                    return scenario.CanProcureCooking([maximum], equipped, out _) ? maximum : option with { Equipped = Owned(option) };
                }).ToArray();
                if (full.Any(option => option.Equipped == 0) || !scenario.CanProcureCooking(full, equipped, out var needs) || !needs) continue;
                var bank = full.Select(option =>
                {
                    var owned = Owned(option);
                    var extra = Bank(option);
                    return option with { Equipped = Math.Min(option.Equipped, owned + extra) };
                }).Where(option => option.Equipped > 0).ToArray();
                Compare(bank, true);
                foreach (var option in pattern)
                    foreach (var quantity in Funded(option))
                    {
                        var setup = pattern.Select(item => item with { Equipped = item.Id == option.Id ? quantity : Owned(item) })
                            .Where(item => item.Equipped > 0).ToArray();
                        Compare(setup, true);
                    }
                foreach (var fraction in new[] { 1d, .5, .25 })
                {
                    var setup = full.Select(option => option with { Equipped = Math.Max(Owned(option), (int)Math.Max(1, Math.Ceiling(option.Equipped * fraction))) }).ToArray();
                    Compare(setup, true);
                }
            }
        }
        catch (OptionalSearchLimit.Exhausted) { }
        finally { work.Pause(); }
        return best;

        void Compare(CookingSupply[] setup, bool optional, bool refine = true)
        {
            token.ThrowIfCancellationRequested();
            var rawKey = string.Join("|", setup.Select(supply => $"{supply.Id}:{supply.Equipped}"));
            if (!tried.Add(rawKey) || !scenario.CanProcureCooking(setup, equipped, out var possibleProcurement) ||
                possibleProcurement && !optional || optional && (work.IsExhausted || possibleProcurement && !work.CanProbeProcurement)) return;
            var mayEarnXp = creditPreparationXp && possibleProcurement;
            var optimistic = mayEarnXp ? null : evaluate(setup, Allocations.Empty, []);
            if (!mayEarnXp && (optimistic is null || optimistic.Duration >= (best?.Duration ?? TimeSpan.MaxValue))) return;
            if (!mayEarnXp && setup.Length > 0 && optimistic is not null)
                setup = setup.Where(supply => optimistic.Spent.ContainsKey(supply.Id)).Select(supply => supply with { Equipped = Math.Min(supply.Equipped,
                    (int)Math.Clamp(Math.Ceiling(optimistic.Spent.GetValueOrDefault(supply.Id)), 1, int.MaxValue)) }).ToArray();
            var key = string.Join("|", setup.Select(supply => $"{supply.Id}:{supply.Equipped}"));
            if (!seen.Add(key) || !scenario.CanProcureCooking(setup, equipped, out var needs) || needs && !optional) return;
            if (optional && !work.TryBeginCandidate(needs, .1)) return;
            var funded = scenario.CookingProcurement(Allocations.Empty, setup, equipped, .025, creditSkill: creditPreparationXp ? "MelvorBase:Mining" : null);
            if (funded.Preparation is not { } preparation)
            {
                if (optional) work.EndCandidate(false, false);
                // A full purchase can fail even when the original training-only coverage
                // is fundable. Preserve that bounded candidate as a separate transaction.
                if (mayEarnXp && refine && !work.IsExhausted && evaluate(setup, Allocations.Empty, []) is { } training)
                {
                    var affordable = setup.Where(supply => training.Spent.ContainsKey(supply.Id)).Select(supply => supply with
                    {
                        Equipped = Math.Min(supply.Equipped, (int)Math.Clamp(Math.Ceiling(training.Spent[supply.Id]), 1, int.MaxValue))
                    }).ToArray();
                    if (affordable.Length > 0 && !affordable.SequenceEqual(setup)) Compare(affordable, true, false);
                }
                return;
            }
            var candidate = evaluate(setup, funded.Ledger, funded.Costs);
            var total = candidate is null ? null : AddTime(preparation, candidate.Duration);
            var improved = total is { } time && time < (best?.Duration ?? TimeSpan.MaxValue);
            if (optional) work.EndCandidate(total.HasValue, improved);
            if (improved)
            {
                if (!needs) bestOwned = setup;
                var rows = CookingSupplyRows(setup, equipped, funded.Costs, request.Inventory).ToArray();
                best = candidate! with { Value = attach(candidate.Value, rows, preparation), Duration = total!.Value };
            }
            // A smaller purchase changes both preparation XP and the allocation checkpoint.
            // Compare it from scratch; keep the original funded plan if it remains faster.
            if (mayEarnXp && refine && candidate is not null && candidate.Spent.Count > 0)
            {
                var reduced = setup.Select(supply => supply with { Equipped = Math.Min(supply.Equipped,
                    (int)Math.Clamp(Math.Ceiling(candidate.Spent.GetValueOrDefault(supply.Id)), 0, int.MaxValue)) })
                    .Where(supply => supply.Equipped > 0).ToArray();
                if (reduced.Length > 0 && !reduced.SequenceEqual(setup)) Compare(reduced, true, false);
            }
        }
    }

    private static ProductionPlanRequest MiningProcurementRequest(ProductionPlanRequest request)
    {
        // Supply preparation may mine ordinary ingredients, but cannot assume the proposed consumables
        // were already acquired. Preserve the other skills' established acquisition snapshots.
        GatheringActivitySnapshot Ordinary(GatheringActivitySnapshot source)
        {
            if (source.Cycle is MiningCycle { FiniteSupplies: { } profile })
                return RestoreXp(WithRemainingDoses(source, profile.Supplies.ToDictionary(supply => supply.ItemId, supply => supply.Equipped)), source);
            if (source.Cycle is MiningCycle { Consumable: { } supply })
                return supply.Depleted is null ? source with { Cycle = null } :
                    RestoreXp(WithRemainingDoses(source, new Dictionary<string, long> { [supply.ItemId] = supply.Equipped }), source);
            return source;
        }
        static GatheringActivitySnapshot RestoreXp(GatheringActivitySnapshot ordinary, GatheringActivitySnapshot source) =>
            ordinary.Cycle is MiningCycle cycle && source.Cycle is MiningCycle opening
                ? ordinary with { Cycle = cycle with { BreakXp = opening.BreakXp } } : ordinary;
        return new(request.Target, request.Inventory, request.Recipes, request.RecipeDefinitions,
            request.GatheringSources?.SelectMany(group => group).Select(Ordinary), request.PassiveSources,
            request.ShopPurchases.SelectMany(group => group).DistinctBy(row => row.PurchaseId),
            accessibleUntimedSources: request.AccessibleUntimedSources)
        { Model = request.Model, NoPreservation = request.NoPreservation, FarmingHerbs = request.FarmingHerbs, FishingUnlockTraining = request.FishingUnlockTraining };
    }
}
