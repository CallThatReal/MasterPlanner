// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace MasterPlanner.Core;

public static partial class ProductionChainCalculator
{
    public const string ThievingHook = "MelvorBase:GrapplingHook";
    public const string ThievingCoinbag = "MelvorBase:SnakeskinCoinbag";
    public static IReadOnlyList<string> ThievingSupplyIds { get; } = Array.AsReadOnly(new[]
    {
        "MelvorBase:ThievingPotionP1A", "MelvorBase:ThievingPotionP2A", "MelvorBase:ThievingPotionP2B",
        "MelvorBase:SuperThievingPotionP1A", "MelvorBase:SuperThievingPotionP2A", "MelvorBase:SuperThievingPotionP2B",
        ThievingHook, ThievingCoinbag, "MelvorBase:TroutSushi", "MelvorBase:SalmonSushi", "MelvorBase:CodSushi",
        "MelvorBase:GlowingSushi", "MelvorBase:TunaSharkSushi", "MelvorBase:VegetableSushi", "MelvorBase:CombinationPizza"
    });

    public sealed record ThievingEffect(double Stealth, double Interval = 0, double StunAvoidance = 0,
        double DamageAvoidance = 0, double Fortune = 0, double Currency = 0);

    public static ThievingEffect ThievingConsumableEffect(string id) => id switch
    {
        "MelvorBase:ThievingPotionP1A" => new(20),
        "MelvorBase:ThievingPotionP2A" => new(60),
        "MelvorBase:ThievingPotionP2B" => new(20, StunAvoidance: .15),
        "MelvorBase:SuperThievingPotionP1A" => new(60, StunAvoidance: .15),
        "MelvorBase:SuperThievingPotionP2A" => new(125, StunAvoidance: .15),
        "MelvorBase:SuperThievingPotionP2B" => new(60, StunAvoidance: .15, Fortune: 75),
        ThievingHook => new(30, -.01, .05),
        ThievingCoinbag => new(0, Currency: .10),
        "MelvorBase:TroutSushi" => new(10),
        "MelvorBase:SalmonSushi" => new(20),
        "MelvorBase:CodSushi" => new(30),
        "MelvorBase:GlowingSushi" => new(50),
        "MelvorBase:TunaSharkSushi" => new(70),
        "MelvorBase:VegetableSushi" => new(90),
        "MelvorBase:CombinationPizza" => new(100, DamageAvoidance: .20, Fortune: 20),
        _ => new(0)
    };

    public static bool IsThievingModifierFood(string id) => ThievingSupplyIds.Skip(8).Contains(id);
    public static string ThievingSlot(string id) => IsThievingModifierFood(id) ? "Food" :
        id == ThievingHook ? "MelvorBase:ThievingTool" : id == ThievingCoinbag ? "MelvorBase:ThievingUtility" : "MelvorBase:ThievingPotion";

    public sealed record ThievingOption(CookingSupply Supply, ThievingTraining.Food? Food = null);
    public sealed record ThievingRewardBasis(double Perception, double FlatStealth, double PercentStealth,
        double FlatFortune, double UnderSuccessFortune, double FlatCurrency, double PercentCurrency, ThievingPickpocketRewards Loot);
    public sealed record ThievingProfile(ThievingOption[] Options, ThievingRewardBasis Primary, ThievingRewardBasis[] Secondary,
        double? SecondaryChance, double BaseInterval, double PercentInterval, double Stun, double StunAvoidance,
        double DamageAvoidance, double Xp, double CompletionRate, double Tick, ThievingLootRow[] Completion, bool Gold);

    public sealed record ThievingLevelResult(IReadOnlyList<ThievingTraining.Stage> Stages, ThievingTraining.Food Food,
        TimeSpan Duration, TimeSpan Preparation, IReadOnlyList<ProductionChainNode> Supplies, double PreparationXp);

    public static IReadOnlyList<object?> CaptureThievingInputs(IEnumerable<ThievingTraining.Method> methods)
    {
        var keys = new List<object?>();
        foreach (var method in methods) CaptureThievingMethod(method, keys);
        return keys;
    }

    private static ThievingTraining.Method? CaptureThievingMethod(ThievingTraining.Method? method, List<object?> keys)
    {
        if (method is null) return null;
        keys.Add(method.Supplies.Length);
        keys.AddRange(method.Supplies);
        keys.Add(method.Phases.Length);
        keys.AddRange(method.Phases);
        if (method.Optimization is { } profile)
        {
            ThievingRewardBasis Reward(ThievingRewardBasis target)
            {
                keys.Add(target.Loot.Common.Count);
                keys.AddRange(target.Loot.Common);
                keys.Add(target.Loot.Rare.Count);
                keys.AddRange(target.Loot.Rare);
                return target with { Loot = target.Loot with { Common = [], Rare = [] } };
            }
            keys.Add(profile.Options.Length);
            keys.AddRange(profile.Options);
            keys.Add(profile.Secondary.Length);
            foreach (var target in profile.Secondary) keys.Add(Reward(target));
            keys.Add(profile.Completion.Length);
            keys.AddRange(profile.Completion);
            keys.Add(profile with { Options = [], Primary = Reward(profile.Primary), Secondary = [], Completion = [] });
        }
        var captured = method with { Supplies = [], Phases = [], Optimization = null };
        keys.Add(captured);
        return captured;
    }

    public static ThievingTraining.Method? ConfigureThieving(ThievingTraining.Method method, IReadOnlyList<CookingSupply> setup) =>
        ConfigureThievingRewards(method, setup);

    private static ThievingTraining.Method? ConfigureThievingRewards(ThievingTraining.Method method,
        IReadOnlyList<CookingSupply> setup, string? itemId = null, bool doubling = true)
    {
        if (method.Optimization is not { } basis || setup.Any(supply => !basis.Options.Any(option => option.Supply.Id == supply.Id)) ||
            setup.Select(supply => ThievingSlot(supply.Id)).Distinct().Count() != setup.Count)
            return null;
        var required = method.Supplies.Where(supply => supply.Required).ToArray();
        if (required.Length > 0 && setup.Any(supply => supply.Id == ThievingHook)) return null;
        var tools = setup.Where(supply => !IsThievingModifierFood(supply.Id)).ToArray();
        var selectedFood = setup.FirstOrDefault(supply => IsThievingModifierFood(supply.Id));
        var food = selectedFood is not null
            ? basis.Options.First(option => option.Supply.Id == selectedFood.Id).Food! with { Stock = selectedFood.Equipped }
            : method.SelectedFood is { AddsStealth: false } ordinary ? ordinary :
                method.SelectedFood is { } old ? old with { Stock = 0, AddsStealth = false } : null;
        var supplies = required.Concat(tools.Select(supply => new ThievingTraining.Supply(supply.Id, supply.Equipped,
            supply.Preservation, false) { OnXp = supply.Id == ThievingCoinbag })).ToArray();
        var masks = 1 << supplies.Length;
        var levels = method.Phases.Length / (2 << method.Supplies.Length);
        var phases = new ThievingTraining.Rates[levels * masks * 2];
        for (var mask = 0; mask < masks; mask++)
        for (var foodActive = 0; foodActive < 2; foodActive++)
        {
            var effects = supplies.Where((_, index) => (mask & (1 << index)) != 0)
                .Select(supply => ThievingConsumableEffect(supply.Id)).ToList();
            if (foodActive != 0 && selectedFood is not null) effects.Add(ThievingConsumableEffect(selectedFood.Id));
            // Lockpicks have access requirements and no action modifiers.
            var stealth = effects.Sum(effect => effect.Stealth);
            var fortune = effects.Sum(effect => effect.Fortune);
            var currency = effects.Sum(effect => effect.Currency);
            var interval = ThievingTraining.RoundInterval(Math.Floor(basis.BaseInterval *
                (1 + basis.PercentInterval + effects.Sum(effect => effect.Interval))), basis.Tick);
            if (interval is not > 0) return null;
            var avoidStun = Math.Clamp(basis.StunAvoidance + effects.Sum(effect => effect.StunAvoidance), 0, 1);
            var avoidDamage = Math.Clamp(basis.DamageAvoidance + effects.Sum(effect => effect.DamageAvoidance), 0, 1);
            for (var offset = 0; offset < levels; offset++)
            {
                var level = method.UnlockLevel + offset;
                ThievingPickpocketRewards Reward(ThievingRewardBasis target)
                {
                    var success = Math.Clamp((100 + Math.Max(0, Math.Floor((level + target.FlatStealth + stealth) *
                        (1 + target.PercentStealth)))) / (100 + target.Perception), 0, 1);
                    var effectiveFortune = target.FlatFortune + fortune + (success < 1 ? target.UnderSuccessFortune : 0);
                    return target.Loot with { Success = success, Fortune = effectiveFortune,
                        MinimumGp = (long)Math.Max(0, Math.Floor((target.Loot.MinimumGp + target.FlatCurrency) * (1 + target.PercentCurrency + currency))),
                        MaximumGp = (long)Math.Max(0, Math.Floor((target.Loot.MaximumGp + target.FlatCurrency) * (1 + target.PercentCurrency + currency))) };
                }
                var primary = Reward(basis.Primary);
                var gold = basis.Gold ? ThievingRewards.WithSecondaryValue(primary.Gold, basis.SecondaryChance,
                    basis.Secondary.Select(Reward).ToArray(), row => row.Gold) : null;
                var secondary = itemId is null ? [] : basis.Secondary.Select(Reward).ToArray();
                var quantity = itemId is null ? null : ThievingRewards.WithSecondaryValue(primary.Quantity(itemId, doubling),
                    basis.SecondaryChance, secondary, row => row.Quantity(itemId, doubling));
                var receipt = itemId is null ? null : ThievingRewards.WithSecondaryReceipt(primary.Receipt(itemId),
                    basis.SecondaryChance, secondary, itemId);
                phases[offset * masks * 2 + foodActive * masks + mask] = new(primary.Success!.Value, interval.Value,
                    basis.Stun, avoidStun, avoidDamage, basis.Xp, gold, quantity, receipt)
                {
                    CompletionRate = basis.CompletionRate,
                    CompletionYield = itemId is null ? 0 : ThievingRewards.ItemQuantity(itemId, 1, basis.Completion,
                        primary.Fortune, doubling ? primary.Doubling : 0) ?? 0,
                    CompletionReceipt = itemId is null ? 0 : ThievingRewards.ItemReceiptChance(itemId, 1, basis.Completion, primary.Fortune) ?? 0,
                    CompletionGp = basis.Gold ? ThievingRewards.CompletionGold(basis.Completion, primary.Fortune, primary.Doubling) ?? 0 : 0
                };
            }
        }
        return method with
        {
            Supplies = supplies, Phases = phases, SelectedFood = food, Optimization = null,
            HealingFallback = selectedFood is not null && method.SelectedFood is { AddsStealth: false, Id.Length: > 0 } fallback
                ? fallback : null
        };
    }

    private static long RemainingBank(ProductionPlanRequest request, Allocations ledger, string id) =>
        ledger.Stock.TryGetValue(new Material(ProductionMaterialKind.Item, id), out var stock)
            ? (long)Math.Max(0, stock.Inventory.GetValueOrDefault()) : request.Inventory.GetItemQuantity(id).GetValueOrDefault();

    private static ThievingTraining.Method Remaining(ThievingTraining.Method method, Allocations ledger) => method with
    {
        Supplies = method.Supplies.Select(supply => supply.Required ? supply with
            { Equipped = Math.Max(0, supply.Equipped - ledger.EquippedSupplies.GetValueOrDefault(supply.Id)) } : supply).ToArray(),
        SelectedFood = method.SelectedFood is { AddsStealth: false } food &&
            ledger.Stock.TryGetValue(new Material(ProductionMaterialKind.Item, food.Id), out var stock)
            ? food with { Stock = (long)Math.Max(0, stock.Inventory.GetValueOrDefault()) } : method.SelectedFood
    };

    private static ProductionPlanRequest ThievingProcurementRequest(ProductionPlanRequest request)
    {
        GatheringActivitySnapshot Ordinary(GatheringActivitySnapshot source)
        {
            if (source.Cycle is not ThievingCycle { Training: { } training } cycle) return source;
            ThievingTraining.Method Strip(ThievingTraining.Method method) => method with
            {
                Supplies = method.Supplies.Select(supply => supply.Required ? supply : supply with { Equipped = 0 }).ToArray(),
                SelectedFood = method.SelectedFood is { AddsStealth: true } food ? food with { Stock = 0 } : method.SelectedFood
            };
            var stripped = Strip(training);
            var without = cycle.TrainingWithoutDoubling is { } alternate ? Strip(alternate) : null;
            int RequiredMask(ThievingTraining.Method method) => method.Supplies.Select((supply, index) =>
                supply.Required && supply.Equipped > 0 ? 1 << index : 0).Sum();
            var rates = stripped.At(stripped.UnlockLevel, RequiredMask(stripped), false);
            var noDouble = without?.At(without.UnlockLevel, RequiredMask(without), false);
            ThievingItemYield Yield(ThievingTraining.Rates row) => new(row.ItemYield, row.CompletionYield)
                { FirstDrop = new(row.Receipt, row.CompletionReceipt) };
            return source with { Cycle = cycle with { Training = stripped, TrainingWithoutDoubling = without,
                Success = rates.Success, Interval = rates.Interval, StunInterval = rates.Stun,
                StunAvoidance = rates.StunAvoidance, DamageAvoidance = rates.DamageAvoidance,
                ItemYield = cycle.ItemYield is null ? null : Yield(rates),
                ItemYieldWithoutDoubling = noDouble is null ? cycle.ItemYieldWithoutDoubling : Yield(noDouble) } };
        }
        return new(request.Target, request.Inventory, request.Recipes, request.RecipeDefinitions,
            request.GatheringSources?.SelectMany(group => group).Select(Ordinary), request.PassiveSources,
            request.ShopPurchases.SelectMany(group => group).Distinct(), accessibleUntimedSources: request.AccessibleUntimedSources)
        { Model = request.Model, NoPreservation = request.NoPreservation, FarmingHerbs = request.FarmingHerbs,
            FishingUnlockTraining = request.FishingUnlockTraining };
    }

    public static ProductionChainNode OptimizeThievingObjective(ProductionPlanRequest request, GatheringObjectiveTarget target,
        GatheringActivitySnapshot activity, CancellationToken token = default)
    {
        var baseline = CalculateGathering(target, activity, request.Inventory, acquisition: null, token).Expected;
        if (activity.Cycle is not ThievingCycle { Training: { Optimization: not null } method } cycle || target.AcquisitionOnly ||
            !activity.IsAvailable || activity.IsHidden)
            return target.AcquisitionOnly ? baseline : AddThievingHealingRows(baseline);
        ProductionChainNode? Evaluate(CookingSupply[] setup, IReadOnlyList<ProductionChainNode> costs, Allocations ledger, CookingSupply? ordinaryFood)
        {
            if (ConfigureThieving(Remaining(method, ledger), setup) is not { } configured) return null;
            configured = WithFundedOrdinaryFood(configured, ordinaryFood);
            var rates = configured.At(configured.UnlockLevel, (1 << configured.Supplies.Length) - 1,
                configured.SelectedFood is { AddsStealth: true, Stock: > 0 });
            var adjusted = cycle with { Training = configured,
                Lockpicks = cycle.Lockpicks is { } picks ? picks with { Equipped = Math.Max(0, picks.Equipped -
                    ledger.EquippedSupplies.GetValueOrDefault(picks.ItemId)) } : null, Success = rates.Success, Interval = rates.Interval,
                StunAvoidance = rates.StunAvoidance, DamageAvoidance = rates.DamageAvoidance, GoldPerSuccess = rates.Gp,
                Heist = cycle.Heist is { } heist ? heist with { CompletionGold = rates.CompletionGp } : null };
            var inventory = adjusted.Lockpicks is { } pick
                ? new ProductionInventory(request.Inventory.Bank, itemBalances: new Dictionary<string, long>
                    { [pick.ItemId] = RemainingBank(request, ledger, pick.ItemId) }) : request.Inventory;
            return CalculateGathering(target, activity with { Cycle = adjusted }, inventory, acquisition: null, token).Expected;
        }
        var optimized = OptimizeThieving(request, [method], baseline, result => result.TotalDuration,
            baseline.Gathering?.CyclesRequired ?? target.Remaining, Evaluate,
            (result, rows, time) => result with
            {
                TotalDuration = AddTime(result.TotalDuration, time), PreparationDuration = AddTime(result.PreparationDuration, time),
                Ingredients = [.. rows, .. result.Ingredients!.Where(node => !node.EquippedConsumable &&
                    !IsThievingModifierFood(node.Id) && !rows.Any(row => row.Id == node.Id))]
            }, result => result.Ingredients!.Where(node => node.EquippedConsumable || IsThievingModifierFood(node.Id))
                .ToDictionary(node => node.Id, node => (long)(node.RequiredQuantity ?? 0)),
            result => result.Gathering?.ThievingHealing, token, false);
        return AddThievingHealingRows(optimized);
    }

    private static ThievingTraining.Method WithFundedOrdinaryFood(ThievingTraining.Method method, CookingSupply? funded)
    {
        if (funded is null) return method;
        if (method.HealingFallback is { } fallback && fallback.Id == funded.Id)
            return method with { HealingFallback = fallback with { Stock = funded.Equipped } };
        if (method.SelectedFood is { AddsStealth: false } selected && selected.Id == funded.Id)
            return method with { SelectedFood = selected with { Stock = funded.Equipped } };
        return method;
    }

    private static ProductionChainNode AddThievingHealingRows(ProductionChainNode result) =>
        result with { Ingredients = ThievingFoodMaterialRows(result.Ingredients ?? [], result.Gathering?.ThievingHealing) };

    public static IReadOnlyList<ProductionChainNode> ThievingLevelFoodMaterials(ThievingLevelResult forecast)
    {
        var materials = forecast.Supplies;
        var food = forecast.Food;
        var used = (decimal)Math.Ceiling(forecast.Stages.Sum(stage => stage.FoodUsed));
        if (food.Id.Length > 0 && used > 0 && !materials.Any(row => row.Id == food.Id))
            materials = [.. materials, ThievingFoodSupply(food.Id, used, food.Stock)];
        return ThievingFoodMaterialRows(materials, forecast.Stages.LastOrDefault()?.Healing);
    }

    private static IReadOnlyList<ProductionChainNode> ThievingFoodMaterialRows(
        IReadOnlyList<ProductionChainNode> materials, ThievingTraining.HealingRequirement? healing)
    {
        if (healing is not { FoodId: { } id, AdditionalServings: > 0 and var extra })
            return materials;

        var current = materials.FirstOrDefault(row => row.Id == id);
        // A funded fallback row already represents the entire post-modifier demand.
        if (healing.IsFallback && current is not null)
            return materials;
        var required = (current?.RequiredQuantity ?? 0) + extra;
        var available = current is null ? healing.Available : current.AvailableStock;
        if (current is null)
            return [.. materials, ThievingFoodSupply(id, required, available)];

        var additionalShortage = Math.Max(0, extra - Math.Max(0,
            (available ?? 0) - (current.InventoryUsed ?? 0)));
        var combined = current with
        {
            RequiredQuantity = required,
            InventoryUsed = available.HasValue ? Math.Min(required, available.Value) : null,
            ShortageQuantity = current.ShortageQuantity + additionalShortage,
            UnresolvedQuantity = current.UnresolvedQuantity + additionalShortage
        };
        return materials.Select(row => ReferenceEquals(row, current) ? combined : row).ToArray();
    }

    public static ThievingLevelResult OptimizeThievingLevel(ProductionPlanRequest request, IReadOnlyList<ThievingTraining.Method> methods,
        int startingLevel, int target, double xp, IReadOnlyList<double> thresholds, ThievingTraining.Food food, CancellationToken token = default)
    {
        ThievingLevelResult Forecast(IReadOnlyList<ThievingTraining.Method> selected, double opening, ThievingTraining.Food selectedFood)
        {
            var level = startingLevel;
            while (level < target && thresholds[level + 1] <= opening) level++;
            var stages = ThievingTraining.Level(selected, level, target, opening, thresholds, selectedFood, token);
            var complete = opening >= thresholds[target] || stages.Count > 0 && stages[^1].EndLevel >= target;
            var duration = stages.Sum(stage => stage.Milliseconds);
            return new(stages, selectedFood, complete && duration < TimeSpan.MaxValue.TotalMilliseconds
                ? TimeSpan.FromMilliseconds(duration) : TimeSpan.MaxValue,
                TimeSpan.Zero, [], opening - xp);
        }
        var baseline = Forecast(methods, xp, food);
        ThievingLevelResult? Evaluate(CookingSupply[] setup, IReadOnlyList<ProductionChainNode> costs, Allocations ledger, CookingSupply? ordinaryFood)
        {
            var opening = Math.Min(thresholds[target], xp + ProcurementXp(costs, node => node.ThievingPreparationXp.GetValueOrDefault()));
            if (opening >= thresholds[target]) return new([], food, TimeSpan.Zero, TimeSpan.Zero, [], opening - xp);
            var configured = methods.Select(method => ConfigureThieving(Remaining(method, ledger), setup))
                .OfType<ThievingTraining.Method>().Select(method => WithFundedOrdinaryFood(method, ordinaryFood)).ToArray();
            if (configured.Length == 0) return null;
            var selectedFood = configured[0].SelectedFood ?? food with { Stock = 0, AddsStealth = false };
            return Forecast(configured, opening, selectedFood);
        }
        return OptimizeThieving(request, methods, baseline, result => result.Duration,
            baseline.Stages.Sum(stage => stage.Attempts), Evaluate,
            (result, rows, time) => result with { Duration = AddTime(result.Duration, time) ?? TimeSpan.MaxValue,
                Preparation = time, Supplies = rows },
            result => result.Stages.SelectMany(stage => stage.Materials).Where(node => node.EquippedConsumable)
                .GroupBy(node => node.Id).ToDictionary(group => group.Key, group => (long)Math.Ceiling(group.Sum(node => node.RequiredQuantity ?? 0)))
                .Concat(result.Food.AddsStealth ? new[] { new KeyValuePair<string, long>(result.Food.Id,
                    (long)Math.Ceiling(result.Stages.Sum(stage => stage.FoodUsed))) } : []).ToDictionary(),
            result => result.Stages.LastOrDefault()?.Healing, token, true);
    }

    private static T OptimizeThieving<T>(ProductionPlanRequest request, IReadOnlyList<ThievingTraining.Method> methods,
        T baseline, Func<T, TimeSpan?> elapsed, double horizon, Func<CookingSupply[], IReadOnlyList<ProductionChainNode>, Allocations, CookingSupply?, T?> evaluate,
        Func<T, IReadOnlyList<ProductionChainNode>, TimeSpan, T> attach, Func<T, Dictionary<string, long>> spent,
        Func<T, ThievingTraining.HealingRequirement?> healing, CancellationToken token, bool level) where T : class
    {
        var options = methods.SelectMany(method => method.Optimization?.Options ?? []).DistinctBy(option => option.Supply.Id)
            .Select(option => option.Supply).ToArray();
        if (options.Length == 0) return baseline;
        horizon = Math.Clamp(horizon > 0 ? horizon : 1000, 1, int.MaxValue - 1d);
        var preparation = ThievingProcurementRequest(request);
        var scenario = new Scenario(preparation, GetCatalog(preparation), false, cancellationToken: token, huntingScratch: NewHuntingScratch());
        scenario.ShareAcquisitionEstimates(new());
        scenario.CacheLevelProductionBudgets(new());
        var work = OptionalSearchLimit.Adaptive(token);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var best = baseline;
        var baselineSpent = spent(baseline);
        var bestSetup = options.Where(option => baselineSpent.GetValueOrDefault(option.Id) > 0)
            .Select(option => option with { Equipped = (int)Math.Min(int.MaxValue, baselineSpent[option.Id]) }).ToArray();
        CookingSupply[] bestOwned = options.Where(option => baselineSpent.GetValueOrDefault(option.Id) > 0)
            .Select(option => option with { Equipped = (int)Math.Min(int.MaxValue, option.Equipped + request.Inventory.GetItemQuantity(option.Id).GetValueOrDefault()) }).ToArray();
        var tools = options.Where(option => !IsThievingModifierFood(option.Id)).ToArray();
        var foods = options.Where(option => IsThievingModifierFood(option.Id)).ToArray();
        bool Compatible(string a, string b) => ThievingSlot(a) != ThievingSlot(b);
        IEnumerable<CookingSupply[]> Owned()
        {
            var groups = options.Select(option => option with { Equipped = (int)Math.Clamp(option.Equipped +
                    request.Inventory.GetItemQuantity(option.Id).GetValueOrDefault(), 0, int.MaxValue) })
                .Where(option => option.Equipped > 0).GroupBy(option => ThievingSlot(option.Id)).Select(group => group.ToArray()).ToArray();
            IEnumerable<CookingSupply[]> Combinations(int index)
            {
                if (index == groups.Length) { yield return []; yield break; }
                foreach (var tail in Combinations(index + 1))
                {
                    yield return tail;
                    foreach (var option in groups[index]) yield return [option, .. tail];
                }
            }
            return Combinations(0);
        }
        IEnumerable<CookingSupply[]> Setups()
        {
            int Bank(CookingSupply supply, int limit) => scenario.CookingBankProduction(supply.Id, limit, .025);
            var maximumDamage = methods.Max(method => method.Damage);
            // Test single-slot extensions of the completed owned setup before
            // generating the larger gear/meal cross-product.
            foreach (var supply in tools.OrderByDescending(supply => bestOwned.Any(owned => owned.Id == supply.Id)))
                foreach (var extension in CookingCoverage([supply], request.Inventory, horizon, Bank,
                    batchSizes: scenario.CookingProcurementBatchSizes))
                    yield return [.. bestOwned.Where(owned => Compatible(owned.Id, supply.Id)), .. extension];

            var meals = foods.SelectMany(supply =>
            {
                var healing = methods.SelectMany(method => method.Optimization?.Options ?? [])
                    .First(option => option.Supply.Id == supply.Id).Food?.Healing ?? 1;
                var servingsHorizon = Math.Clamp(horizon * Math.Max(1, maximumDamage / (double)Math.Max(1, healing)),
                    1, int.MaxValue - 1d);
                return CookingCoverage([supply], request.Inventory, servingsHorizon, Bank, batchSizes: scenario.CookingProcurementBatchSizes);
            }).ToArray();
            // Prefer inexpensive extensions of the already evaluated owned setups.
            foreach (var meal in meals)
            {
                yield return [.. bestOwned.Where(supply => !IsThievingModifierFood(supply.Id)), .. meal];
                yield return meal;
            }
            foreach (var gear in CookingCoverage(tools, request.Inventory, horizon, Bank,
                bestOwned: () => bestOwned.Where(supply => !IsThievingModifierFood(supply.Id)).ToArray(),
                compatible: Compatible, maximumSlots: 3, batchSizes: scenario.CookingProcurementBatchSizes))
            {
                yield return gear;
                if (bestOwned.FirstOrDefault(supply => IsThievingModifierFood(supply.Id)) is { } selectedMeal)
                    yield return [.. gear, selectedMeal];
                foreach (var meal in meals) yield return [.. gear, .. meal];
            }
        }
        Compare([], false);
        foreach (var setup in Owned()) Compare(setup, false);
        scenario.OptionalCookingWork = work;
        work.Resume();
        try
        {
            foreach (var setup in Setups())
            {
                token.ThrowIfCancellationRequested();
                if (work.IsExhausted) break;
                Compare(setup, true);
            }
        }
        catch (OptionalSearchLimit.Exhausted) { }
        finally { work.Pause(); }
        return CompleteFood(best, bestSetup);

        T CompleteFood(T current, CookingSupply[] selected)
        {
            var completion = OptionalSearchLimit.Adaptive(token);
            scenario.OptionalCookingWork = completion;
            completion.Resume();
            try
            {
                // Resolve each revised amount from the same opening ledger. More modifier
                // food changes the attempt count, so forecast again before fixing the budget.
                CookingSupply? ordinaryFood = null;
                for (var pass = 0; pass < 3; pass++)
                {
                    token.ThrowIfCancellationRequested();
                    if (healing(current) is not { FoodId: { } id, AdditionalServings: > 0 and var additional } demand)
                        break;
                    var existing = selected.FirstOrDefault(supply => supply.Id == id) ?? ordinaryFood;
                    var option = options.FirstOrDefault(supply => supply.Id == id);
                    var modifier = option is not null && IsThievingModifierFood(id);
                    var ordinary = methods.Select(method => method.SelectedFood).OfType<ThievingTraining.Food>()
                        .FirstOrDefault(food => !food.AddsStealth && food.Id == id);
                    if (!modifier && ordinary is null) break;
                    if (!modifier && selected.Any(supply => IsThievingModifierFood(supply.Id)) &&
                        healing(current)?.Shortage == 0) break;
                    var opening = modifier ? 0 : Math.Max(0, ordinary?.Stock ?? 0);
                    var count = Math.Min(int.MaxValue, demand.IsFallback ? additional : (existing?.Equipped ?? opening) + additional);
                    var supply = (option ?? new CookingSupply(id, 0, 0)) with { Equipped = (int)count };
                    var funding = Fund(supply, out var next, out var nextOrdinary, out var inputs);
                    if (funding is null)
                    {
                        var owned = request.Inventory.GetItemQuantity(id).GetValueOrDefault();
                        var bankLimit = (int)Math.Clamp(count - owned, 0, int.MaxValue);
                        var bankFunded = scenario.CookingBankProduction(id, bankLimit, .025);
                        var partial = (int)Math.Clamp(owned + bankFunded, 0, int.MaxValue);
                        if (partial >= count || partial <= (existing?.Equipped ?? opening)) break;
                        funding = Fund(supply with { Equipped = partial }, out next, out nextOrdinary, out inputs);
                    }
                    if (funding?.Preparation is not { } prep ||
                        evaluate(next, funding.Costs, funding.Ledger, nextOrdinary) is not { } result || elapsed(result) is null)
                        break;

                    LevelEvaluation? Fund(CookingSupply candidate, out CookingSupply[] nextSetup,
                        out CookingSupply? nextFallback, out CookingSupply[] all)
                    {
                        nextSetup = modifier ? selected.Where(row => row.Id != id).Append(candidate).ToArray() : selected;
                        nextFallback = modifier ? ordinaryFood : candidate;
                        all = nextFallback is null ? nextSetup : [.. nextSetup, nextFallback];
                        if (!scenario.CanProcureCooking(all, options, out _)) return null;
                        var resolved = scenario.CookingProcurement(Allocations.Empty, all, options, .025,
                            creditSkill: level ? "MelvorBase:Thieving" : null);
                        return resolved.Preparation.HasValue ? resolved : null;
                    }
                    if (scenario.FundThievingPilot(inputs, options, level, funding) is { Preparation: { } pilotPrep } pilot &&
                        evaluate(next, pilot.Costs, pilot.Ledger, nextOrdinary) is { } pilotResult &&
                        healing(pilotResult) is null &&
                        AddTime(elapsed(pilotResult), pilotPrep) is { } pilotTime && pilotTime < AddTime(elapsed(result), prep))
                    {
                        funding = pilot;
                        prep = pilotPrep;
                        result = pilotResult;
                    }
                    current = attach(result, SupplyRows(inputs, funding.Costs), prep);
                    // A longer boosted phase can lower the serving demand. Reprice the
                    // smaller amount and keep it only if the reforecast still has coverage.
                    if (modifier && healing(result) is null &&
                        spent(result).GetValueOrDefault(id) is > 0 and var used &&
                        used < next.First(row => row.Id == id).Equipped)
                    {
                        var trimmed = Fund(supply with { Equipped = (int)used }, out var reduced,
                            out var reducedOrdinary, out var reducedInputs);
                        if (trimmed?.Preparation is { } reducedPrep &&
                            evaluate(reduced, trimmed.Costs, trimmed.Ledger, reducedOrdinary) is { } reducedResult &&
                            healing(reducedResult) is null &&
                            AddTime(elapsed(reducedResult), reducedPrep) is { } reducedTotal && reducedTotal <= elapsed(current))
                            return attach(reducedResult, SupplyRows(reducedInputs, trimmed.Costs), reducedPrep);
                    }
                    selected = next;
                    ordinaryFood = nextOrdinary;
                }
            }
            catch (OptionalSearchLimit.Exhausted) { }
            finally { completion.Pause(); }
            return current;
        }

        ProductionChainNode[] SupplyRows(CookingSupply[] setup, IReadOnlyList<ProductionChainNode> costs) =>
            CookingSupplyRows(setup, options, costs, request.Inventory).Select(row => IsThievingModifierFood(row.Id)
                ? row with { ManualCookingSupply = false, ManualThievingFood = true } : row).ToArray();

        void Compare(CookingSupply[] setup, bool optional, bool refine = true)
        {
            token.ThrowIfCancellationRequested();
            if (!scenario.CanProcureCooking(setup, options, out var needs) || needs && !optional) return;
            if (!seen.Add(string.Join("|", setup.OrderBy(supply => supply.Id).Select(supply => $"{supply.Id}:{supply.Equipped}")))) return;
            var optimistic = evaluate(setup, [], Allocations.Empty, null);
            if (!level || !needs)
            {
                if (optimistic is null || elapsed(optimistic) >= (elapsed(best) ?? TimeSpan.MaxValue)) return;
            }
            if (optimistic is not null)
            {
                var used = spent(optimistic);
                setup = setup.Select(supply => supply with { Equipped = (int)Math.Min(supply.Equipped,
                    Math.Max(1, used.GetValueOrDefault(supply.Id))) }).ToArray();
            }
            if (!scenario.CanProcureCooking(setup, options, out needs) || needs && !optional ||
                optional && !work.TryBeginCandidate(needs, .1)) return;
            var funding = scenario.CookingProcurement(Allocations.Empty, setup, options, .025,
                creditSkill: level ? "MelvorBase:Thieving" : null);
            if (funding.Preparation is not { } prep)
            {
                if (optional) work.EndCandidate(false, false);
                return;
            }
            // Lockpick stock participates in the same transaction. Preparation cannot spend
            // bank stock later counted toward the selected loadout.
            var result = evaluate(setup, funding.Costs, funding.Ledger, null);
            var total = result is null ? null : AddTime(elapsed(result), prep);
            if (scenario.FundThievingPilot(setup, options, level, funding) is { Preparation: { } pilotPrep } candidate &&
                evaluate(setup, candidate.Costs, candidate.Ledger, null) is { } pilotResult &&
                AddTime(elapsed(pilotResult), pilotPrep) is { } pilotTotal && (total is null || pilotTotal < total))
            {
                funding = candidate;
                result = pilotResult;
                prep = pilotPrep;
                total = pilotTotal;
            }
            var improved = total is { } duration && duration < (elapsed(best) ?? TimeSpan.MaxValue);
            if (optional) work.EndCandidate(total.HasValue, improved);
            if (improved)
            {
                if (!needs) bestOwned = setup;
                bestSetup = setup;
                best = attach(result!, SupplyRows(setup, funding.Costs), prep);
            }
            if (level && needs && refine && result is not null && !work.IsExhausted)
            {
                var used = spent(result);
                var reduced = setup.Select(supply => supply with { Equipped = (int)Math.Min(supply.Equipped,
                    Math.Max(1, used.GetValueOrDefault(supply.Id))) }).ToArray();
                if (!reduced.SequenceEqual(setup)) Compare(reduced, true, false);
            }
        }
    }
}
