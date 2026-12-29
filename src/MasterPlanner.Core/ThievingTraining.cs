// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace MasterPlanner.Core;

public static class ThievingTraining
{
    public sealed record Supply(string Id, long Equipped, double Preservation, bool Required)
    {
        public bool OnXp { get; init; }
    }
    public sealed record Rates(double Success, double Interval, double Stun, double StunAvoidance,
        double DamageAvoidance, double Xp, decimal? Gp, decimal? ItemYield = null, decimal? Receipt = null)
    {
        public decimal CompletionGp { get; init; }
        public decimal CompletionYield { get; init; }
        public decimal CompletionReceipt { get; init; }
        public double CompletionRate { get; init; } = 1;
        public double XpTriggerRate => Xp > 0 ? Success * CompletionRate : 0;
        public double Milliseconds => Interval + (1 - Success) * (1 - StunAvoidance) * Stun;
    }

    public sealed record Method(string Id, int UnlockLevel, int Damage, Supply[] Supplies, Rates[] Phases)
    {
        public Food? SelectedFood { get; init; }
        public Food? HealingFallback { get; init; }
        public ProductionChainCalculator.ThievingProfile? Optimization { get; init; }
        public double? FirstCompletionActions { get; init; }
        public Rates At(int level, int mask, bool sushi) =>
            Phases[(level - UnlockLevel) * (2 << Supplies.Length) + (sushi ? 1 << Supplies.Length : 0) + mask];

        public double[] Opening => Supplies.Select(supply => (double)supply.Equipped).ToArray();
    }

    public sealed record Food(string Id, long Stock, int Health, int MaximumHealth, int Threshold,
        double HealingTarget, int Healing, double Preservation, bool AddsStealth)
    {
        public int Batch(int hp) => Math.Max(1, (int)Math.Floor((HealingTarget - hp) / Healing));
        public int Heal(int hp, int servings) => (int)Math.Min(MaximumHealth, hp + (long)Healing * servings);
    }

    public sealed record HealingRequirement(string? FoodId, decimal? AdditionalServings, decimal? Available)
    {
        public decimal? Shortage => AdditionalServings - Available;
        public bool IsFallback { get; init; }
    }

    public sealed record Result(double Milliseconds, double Attempts, double Successes, double Xp, double Gp,
        double Food, long Budget95, long Budget99, bool Lethal, double[] Used)
    {
        public HealingRequirement? Healing { get; init; }
        public double? ActiveMilliseconds { get; init; }
        public double Output { get; init; }
        public bool StopsOnDeath { get; init; }
        public bool StopsOnAccessDepletion { get; init; }
    }
    public sealed record Stage(Method Method, int Level, int EndLevel, Rates Rates, double Attempts, double Milliseconds)
    {
        public IReadOnlyList<ProductionChainNode> Materials { get; init; } = [];
        public IReadOnlyList<string> Depleted { get; init; } = [];
        public double FoodUsed { get; init; }
        public HealingRequirement? Healing { get; init; }
        public bool Lethal { get; init; }
    }

    public static double? RoundInterval(double? milliseconds, double tickMilliseconds) =>
        milliseconds is >= 0 and < double.PositiveInfinity && tickMilliseconds is > 0 and < double.PositiveInfinity
            ? Math.Round(milliseconds.Value / tickMilliseconds) * tickMilliseconds : null;

    public static Result? Complete(Method method, decimal target, bool gp, bool item = false, bool firstDrop = false, CancellationToken token = default)
    {
        if (!firstDrop && method.FirstCompletionActions.HasValue)
            return CompleteHeist(method, target, gp, item, token);
        if (!firstDrop)
            return CompleteExpected(method, target, gp, item, token);
        var stock = method.Opening;
        var food = method.SelectedFood;
        var hp = (double)(food?.Health ?? 0);
        var foodStock = (double)(food?.Stock ?? 0);
        double elapsed = 0, attempts = 0, survival = 1, xp = 0;
        var used = new double[stock.Length];
        double foodUsed = 0;
        var lethal = false;
        while (survival > 0)
        {
            token.ThrowIfCancellationRequested();
            var rates = method.At(method.UnlockLevel, Mask(stock), food is null || food.AddsStealth && foodStock > 1e-8);
            if (rates.Receipt is not (>= 0 and <= 1 and var receipt))
                return null;
            var probability = rates.Success * (double)(receipt + (1 - receipt) * rates.CompletionReceipt * (decimal)rates.CompletionRate);
            var phase = Math.Min(Boundary(method, stock, rates), FoodBoundary(method, rates, food, hp, foodStock));
            if (double.IsPositiveInfinity(phase) && probability == 0)
                return null;
            var logMiss = probability == 0 ? 0 : double.LogP1(-probability) * phase;
            var miss = Math.Exp(logMiss);
            var actions = probability == 0 ? phase : -double.ExpM1(logMiss) / probability;
            lethal |= LethalHitRisk(method.Damage, rates, food, hp, foodStock, actions);
            for (var index = 0; index < stock.Length; index++)
                if (!method.Supplies[index].Required)
                    used[index] += survival * Math.Min(stock[index], actions * Debit(method.Supplies[index], rates));
            if (food is { AddsStealth: true } && ExpectedDamage(method, rates) > 0)
            {
                var remainingFood = foodStock;
                var remainingHp = hp;
                AdvanceFood(method, rates, food, actions, ref remainingHp, ref remainingFood);
                foodUsed += survival * (foodStock - remainingFood);
            }
            xp += survival * actions * rates.Success * rates.Xp;
            attempts += survival * actions;
            elapsed += survival * actions * rates.Milliseconds;
            if (double.IsPositiveInfinity(phase))
                break;
            Spend(method, stock, phase, rates);
            AdvanceFood(method, rates, food, phase, ref hp, ref foodStock);
            survival *= miss;
        }

        return elapsed <= TimeSpan.MaxValue.TotalMilliseconds && attempts < long.MaxValue
            ? new(elapsed, attempts, 0, xp, 0, foodUsed, 0, 0, lethal, used) : null;
    }

    private static Result? CompleteExpected(Method method, decimal target, bool gp, bool item, CancellationToken token)
    {
        var stock = method.Opening;
        var food = method.SelectedFood;
        var hp = (double)(food?.Health ?? 0);
        var foodStock = (double)(food?.Stock ?? 0);
        double remaining = (double)target, elapsed = 0, attempts = 0, xp = 0;
        var lethal = false;
        var healing = new HealingTail();
        while (remaining > 1e-8)
        {
            token.ThrowIfCancellationRequested();
            var rates = method.At(method.UnlockLevel, Mask(stock), food is null || food.AddsStealth && foodStock > 1e-8);
            var reward = gp ? rates.Gp + rates.CompletionGp * (decimal)rates.CompletionRate : item ? rates.ItemYield + rates.CompletionYield * (decimal)rates.CompletionRate : (decimal)rates.CompletionRate;
            if (reward is null)
                return null;
            var credit = rates.Success * (double)reward.Value;
            var take = Math.Min(credit > 0 ? remaining / credit : double.PositiveInfinity, Math.Min(Boundary(method, stock, rates), FoodBoundary(method, rates, food, hp, foodStock)));
            if (!(take > 0) || !double.IsFinite(take))
                return null;
            lethal |= LethalHitRisk(method.Damage, rates, food, hp, foodStock, take);
            Spend(method, stock, take, rates);
            healing.Advance(food, ExpectedDamage(method, rates) * take, ref hp, ref foodStock);
            xp += take * rates.Success * rates.Xp;
            remaining -= take * credit;
            elapsed += take * rates.Milliseconds;
            attempts += take;
        }
        return elapsed <= TimeSpan.MaxValue.TotalMilliseconds && attempts < long.MaxValue
            ? new(elapsed, attempts, 0, xp, 0, (food?.Stock ?? 0) - foodStock, 0, 0, lethal,
                method.Opening.Select((opening, index) => opening - stock[index]).ToArray()) { Output = (double)target - remaining, Healing = healing.Requirement(food, method.HealingFallback) } : null;
    }

    private static Result? CompleteHeist(Method method, decimal target, bool gp, bool item, CancellationToken token)
    {
        var stock = method.Opening;
        var food = method.SelectedFood;
        var hp = (double)(food?.Health ?? 0);
        var foodStock = (double)(food?.Stock ?? 0);
        var progress = method.FirstCompletionActions!.Value;
        double output = 0, attempts = 0, elapsed = 0, xp = 0;
        var lethal = false;
        var healing = new HealingTail();
        while (true)
        {
            token.ThrowIfCancellationRequested();
            var rates = method.At(method.UnlockLevel, Mask(stock), food is null || food.AddsStealth && foodStock > 1e-8);
            if (rates.Success <= 0 || rates.CompletionRate <= 0)
                return null;
            var full = 1 / rates.CompletionRate;
            var stageReward = gp ? rates.Gp : item ? rates.ItemYield : 0;
            var completionReward = gp ? rates.CompletionGp : item ? rates.CompletionYield : 1m;
            if (stageReward is null)
                return null;
            var toCompletion = progress / rates.Success;
            // Attempt-triggered supplies and food may expire mid-heist. XP-triggered
            // charges are spent only at the completion, after its payout.
            var attemptBoundary = stock.Select((amount, index) =>
                !method.Supplies[index].OnXp && !method.Supplies[index].Required && amount > 1e-8
                    ? amount / Debit(method.Supplies[index], rates) : double.PositiveInfinity)
                .DefaultIfEmpty(double.PositiveInfinity).Min();
            attemptBoundary = Math.Min(attemptBoundary, FoodBoundary(method, rates, food, hp, foodStock));
            var completed = attemptBoundary + 1e-8 >= toCompletion;
            var take = Math.Min(toCompletion, attemptBoundary);
            if (!(take > 0) || !double.IsFinite(take))
                return null;
            double runs = completed ? 1 : 0;
            if (completed)
            {
                var fullReward = full * (double)stageReward.Value + (double)completionReward;
                if (fullReward <= 0 && output + progress * (double)stageReward.Value + (double)completionReward < (double)target &&
                    double.IsPositiveInfinity(attemptBoundary) && double.IsPositiveInfinity(Boundary(method, stock, rates)))
                    return null;
                var needed = fullReward > 0 ? Math.Max(0, Math.Ceiling(((double)target - output -
                    progress * (double)stageReward.Value - (double)completionReward) / fullReward)) : double.PositiveInfinity;
                var available = Math.Max(0, Math.Floor((attemptBoundary - toCompletion) * rates.Success / full));
                foreach (var (supply, index) in method.Supplies.Select((supply, index) => (supply, index)))
                    if (supply.OnXp && stock[index] > 1e-8 && supply.Preservation < 1 && rates.Xp > 0)
                        available = Math.Min(available, Math.Max(0, Math.Ceiling(stock[index] / (1 - supply.Preservation)) - 1));
                runs += Math.Min(needed, available);
                take += (runs - 1) * full / rates.Success;
            }
            lethal |= LethalHitRisk(method.Damage, rates, food, hp, foodStock, take);
            for (var index = 0; index < stock.Length; index++)
            {
                var supply = method.Supplies[index];
                if (!supply.Required)
                    stock[index] = Math.Max(0, stock[index] - (supply.OnXp
                        ? (rates.Xp > 0 ? runs * (1 - supply.Preservation) : 0) : take * (1 - supply.Preservation)));
            }
            healing.Advance(food, ExpectedDamage(method, rates) * take, ref hp, ref foodStock);
            xp += runs * rates.Xp / rates.CompletionRate;
            output += take * rates.Success * (double)stageReward.Value + runs * (double)completionReward;
            attempts += take;
            elapsed += take * rates.Milliseconds;
            if (completed)
            {
                if (output + 1e-8 >= (double)target)
                    break;
                progress = full;
            }
            else
                progress -= take * rates.Success;
            if (!double.IsFinite(elapsed) || elapsed > TimeSpan.MaxValue.TotalMilliseconds || attempts >= long.MaxValue)
                return null;
        }
        return elapsed <= TimeSpan.MaxValue.TotalMilliseconds && attempts < long.MaxValue
            ? new(elapsed, attempts, 0, xp, 0, (food?.Stock ?? 0) - foodStock, 0, 0, lethal,
                method.Opening.Select((opening, index) => opening - stock[index]).ToArray()) { Output = output, Healing = healing.Requirement(food, method.HealingFallback) } : null;
    }

    public static IReadOnlyList<Stage> Level(IReadOnlyList<Method> methods, int startingLevel, int target,
        double xp, IReadOnlyList<double> thresholds, Food? food = null, CancellationToken token = default)
    {
        var baseline = LevelPass(methods, startingLevel, target, xp, thresholds, food, refineFood: false, token);
        return baseline.Count == 0 || food is null ? baseline
            : LevelPass(methods, startingLevel, target, xp, thresholds, food, refineFood: true, token);
    }

    private static IReadOnlyList<Stage> LevelPass(IReadOnlyList<Method> methods, int startingLevel, int target,
        double xp, IReadOnlyList<double> thresholds, Food? food, bool refineFood, CancellationToken token)
    {
        var stock = methods.SelectMany(method => method.Supplies).DistinctBy(supply => supply.Id)
            .ToDictionary(supply => supply.Id, supply => (double)supply.Equipped);
        var stages = new List<Stage>();
        var sushiStock = food is { AddsStealth: true } ? (double)food.Stock : 0;
        var foodPerHit = food?.Batch(1) ?? 0;
        var foodStock = (double)(food?.Stock ?? 0);
        var hp = (double)(food?.Health ?? 0);
        var healing = new HealingTail();
        for (var level = startingLevel; level < target; level++)
        {
            var goal = thresholds[level + 1];
            while (xp + 1e-7 < goal)
            {
                token.ThrowIfCancellationRequested();
                var best = methods.Where(method => method.UnlockLevel <= level)
                    .Select(method => (Method: method, Stock: method.Supplies.Select(supply => stock[supply.Id]).ToArray()))
                    .Select(row => (row.Method, row.Stock, Rates: row.Method.At(level, Mask(row.Stock), sushiStock > 1e-8)))
                    .Where(row => HasRequiredSupplies(row.Method, row.Stock) && row.Rates.Success * row.Rates.Xp > 0 && row.Rates.Milliseconds > 0)
                    .OrderByDescending(row => row.Rates.Success * row.Rates.Xp / row.Rates.Milliseconds).FirstOrDefault();
                if (best.Method is null)
                    return [];
                var earned = best.Rates.Success * best.Rates.Xp;
                var take = Math.Min((goal - xp) / earned, Boundary(best.Method, best.Stock, best.Rates, spendRequired: true));
                // The level search budgets a conservative stock allowance. Only
                // sessions forecast actual healing, survival and preservation paths.
                var sushiPerAttempt = sushiStock > 1e-8 && best.Method.Damage > 0 &&
                    best.Rates.Success < 1 && best.Rates.DamageAvoidance < 1 &&
                    food is { Threshold: > 0, Preservation: < 1 } ? foodPerHit : 0;
                var beforeFood = foodStock;
                var hadSushi = sushiStock > 1e-8;
                var maxHit = best.Method.Damage;
                var damaging = maxHit > 0 && best.Rates.Success < 1 && best.Rates.DamageAvoidance < 1;
                var lethal = false;
                if (refineFood && damaging)
                {
                    var damagePerAttempt = (1 - best.Rates.Success) * (1 - best.Rates.DamageAvoidance) * (maxHit + 1d) / 2;
                    if (hadSushi && food is not null)
                        take = Math.Min(take, AttemptsUntilFoodDepletion(food, hp, foodStock, damagePerAttempt));
                    lethal = LethalHitRisk(maxHit, best.Rates, food, hp, foodStock, take);
                    healing.Advance(food, take * damagePerAttempt, ref hp, ref foodStock);
                    sushiStock = food?.AddsStealth == true ? foodStock : 0;
                    if (!hadSushi && beforeFood > 1e-8 && foodStock <= 1e-8)
                        lethal |= hp < maxHit;
                }
                else if (!refineFood && sushiPerAttempt > 0)
                {
                    take = Math.Min(take, sushiStock / sushiPerAttempt);
                    sushiStock = Math.Max(0, sushiStock - take * sushiPerAttempt);
                }
                if (!(take > 0))
                    return [];
                var opening = (double[])best.Stock.Clone();
                Spend(best.Method, best.Stock, take, best.Rates, spendRequired: true);
                for (var index = 0; index < best.Stock.Length; index++)
                    stock[best.Method.Supplies[index].Id] = best.Stock[index];
                xp += take * earned;
                var end = xp + 1e-7 >= goal ? level + 1 : level;
                stages.Add(new(best.Method, level, end, best.Rates, take, take * best.Rates.Milliseconds)
                {
                    FoodUsed = beforeFood - foodStock,
                    Healing = healing.Requirement(food, best.Method.HealingFallback),
                    Lethal = lethal,
                    Depleted = [.. best.Method.Supplies.Where((supply, index) => opening[index] > 1e-8 && best.Stock[index] <= 1e-8)
                        .Select(supply => supply.Id), .. beforeFood > 1e-8 && foodStock <= 1e-8 && food is not null ? new[] { food.Id } : []],
                    Materials = best.Method.Supplies.Select((supply, index) =>
                        ProductionChainCalculator.ThievingEquippedSupply(supply with { Equipped = (long)Math.Ceiling(opening[index]) },
                            (decimal)(opening[index] - best.Stock[index]))).Where(node => node.RequiredQuantity > 0).ToArray()
                });
            }
        }
        return stages;
    }

    // Replay only selected blocks using mean damage. At the auto-eat threshold the
    // same native batch repeats, so a long block can be advanced in constant time.
    private static double AttemptsUntilFoodDepletion(Food food, double hp, double stock, double damagePerAttempt)
    {
        if (food.Threshold <= 0 || food.Preservation == 1)
            return double.PositiveInfinity;
        var firstDebit = Math.Min(stock, Math.Min(Math.Ceiling(stock),
            food.Batch(Math.Max(1, (int)Math.Min(hp, food.Threshold)))) * (1 - food.Preservation));
        var fullBatch = (int)Math.Min(Math.Ceiling(stock), food.Batch(food.Threshold));
        var cycle = food.Heal(food.Threshold, fullBatch) - food.Threshold;
        var additional = cycle <= 0 ? 0 : Math.Ceiling(Math.Max(0, stock - firstDebit) /
            (fullBatch * (1 - food.Preservation)));
        return Math.Max(1, (Math.Max(0, hp - food.Threshold) + additional * cycle) / damagePerAttempt);
    }

    internal static (double Damage, double Health) AdvanceExpectedFood(Food food, double damage, ref double hp, ref double stock)
    {
        if (stock <= 1e-8 || food.Threshold <= 0 || hp - damage > food.Threshold)
        {
            var opening = hp;
            hp = Math.Max(0, hp - damage);
            return stock <= 1e-8 || food.Threshold <= 0 ? (damage, opening) : default;
        }

        damage -= Math.Max(0, hp - food.Threshold);
        hp = Math.Max(1, Math.Min(hp, food.Threshold));
        EatExpected(food, ref hp, ref stock);
        var batch = food.Batch(food.Threshold);
        var gain = food.Heal(food.Threshold, batch) - food.Threshold;
        if (gain > 0 && stock > 1e-8 && damage >= hp - food.Threshold)
        {
            var debit = batch * (1 - food.Preservation);
            var untilLastBatch = debit == 0 ? double.PositiveInfinity :
                Math.Max(0, Math.Floor((stock - batch) / debit) + 1);
            var fullBatches = Math.Min(Math.Floor((damage - (hp - food.Threshold)) / gain), untilLastBatch);
            damage -= fullBatches * gain;
            stock = Math.Max(0, stock - fullBatches * debit);
            if (stock > 1e-8 && damage >= hp - food.Threshold)
            {
                damage -= hp - food.Threshold;
                hp = food.Threshold;
                EatExpected(food, ref hp, ref stock);
            }
        }
        var remaining = stock <= 1e-8 ? (damage, hp) : default;
        hp = Math.Max(0, hp - damage);
        return remaining;
    }

    public struct HealingTail
    {
        private double _damage;
        private double _openingHealth;

        public void Advance(Food? food, double damage, ref double hp, ref double stock)
        {
            if (!(damage > 0)) return;
            var tail = food is { Healing: > 0 }
                ? AdvanceExpectedFood(food, damage, ref hp, ref stock)
                : (Damage: damage, Health: hp);
            if (!(tail.Damage > 0)) return;
            if (_damage == 0) _openingHealth = tail.Health;
            _damage += tail.Damage;
        }

        public HealingRequirement? Requirement(Food? selected, Food? fallback)
        {
            if (!(_damage > Math.Max(0, _openingHealth - (selected?.Threshold ?? 0)))) return null;
            var reference = fallback ?? selected;
            if (reference is not { Id.Length: > 0, Healing: > 0, Threshold: > 0 })
                return new(null, null, null);

            // Count the opening auto-eat batch and repeated batches at the threshold.
            // The demand is independent of stock and never changes the timed phases.
            var opening = Math.Max(1, (int)Math.Min(_openingHealth, reference.Threshold));
            var first = reference.Batch(opening);
            var healed = reference.Heal(opening, first);
            var batch = reference.Batch(reference.Threshold);
            var gain = reference.Heal(reference.Threshold, batch) - reference.Threshold;
            if (gain <= 0) return new(null, null, null);
            var remaining = Math.Max(0, _damage - Math.Max(0, _openingHealth - reference.Threshold));
            var batches = remaining < healed - reference.Threshold ? 0 :
                1 + Math.Floor((remaining - (healed - reference.Threshold)) / gain);
            var servings = Math.Ceiling((first + batches * batch) * (1 - reference.Preservation));
            return servings is > 0 and <= long.MaxValue
                ? new(reference.Id, (long)servings, fallback is null ? 0 : fallback.Stock) { IsFallback = fallback is not null } : null;
        }
    }

    private static void EatExpected(Food food, ref double hp, ref double stock)
    {
        var batch = food.Batch((int)hp);
        // A fractional expected balance still represents at least one possible
        // integer serving. Using the fraction as a batch size forever prevents depletion.
        var servings = Math.Min(Math.Ceiling(stock), batch);
        stock = Math.Max(0, stock - servings * (1 - food.Preservation));
        hp = Math.Min(food.MaximumHealth, hp + servings * food.Healing);
    }

    // The native hit resolves before auto-eat. Evaluate this only in reachable
    // damaging phases, including phases after the selected food or gear expires.
    private static bool LethalHitRisk(int maximum, Rates rates, Food? food, double hp, double stock, double attempts)
    {
        if (food is null || maximum <= 0 || rates.Success >= 1 || rates.DamageAvoidance >= 1 || attempts <= 0)
            return false;
        if (hp <= maximum)
            return true;
        if (stock <= 1e-8 || food.Threshold <= 0)
            return attempts * maximum >= hp;
        return !CanAutoEatAboveHit(food, maximum);
    }

    private static bool CanAutoEatAboveHit(Food food, int maximum) =>
        food.Threshold > maximum && !Enumerable.Range(1, Math.Min(maximum, food.MaximumHealth))
            .Any(hp => food.Heal(hp, food.Batch(hp)) <= maximum);

    public static long[] IntendedSessionSupplies(Method method, int level, bool suppliedSushi, double milliseconds)
    {
        var millisecondsRequested = milliseconds > 0;
        var remaining = method.Opening;
        var debits = new double[remaining.Length];
        while (milliseconds > 0)
        {
            var mask = Mask(remaining);
            for (var index = 0; index < remaining.Length; index++)
                if (method.Supplies[index].Required)
                    mask |= 1 << index;
            var rates = method.At(level, mask, suppliedSushi);
            if (rates.Milliseconds <= 0)
                break;
            var attempts = Math.Min(milliseconds / rates.Milliseconds, Boundary(method, remaining, rates));
            if (!(attempts > 0))
                break;
            for (var index = 0; index < remaining.Length; index++)
            {
                var supply = method.Supplies[index];
                var expectedDebit = attempts * Debit(supply, rates);
                debits[index] += supply.Required ? expectedDebit : Math.Min(remaining[index], expectedDebit);
            }
            Spend(method, remaining, attempts, rates);
            milliseconds -= attempts * rates.Milliseconds;
        }
        return debits.Select((debit, index) => method.Supplies[index].Required
            ? Math.Max(millisecondsRequested ? 1L : 0L, (long)Math.Ceiling(debit))
            : (long)Math.Ceiling(debit)).ToArray();
    }

    public static Result Session(Method method, int level, Food food, double milliseconds, CancellationToken token)
    {
        const int pathsLimit = 128;
        var profiles = Enumerable.Range(0, 2 << method.Supplies.Length)
            .Select(index => method.At(level, index % (1 << method.Supplies.Length), index >= 1 << method.Supplies.Length))
            .ToArray();
        var maxAttempts = (long)Math.Floor(milliseconds / profiles.Min(rates => rates.Interval));
        var paths = (int)Math.Clamp(500_000 / Math.Max(1, maxAttempts), 8, pathsLimit);
        var damageProbability = profiles.Where((_, index) => Reachable(index))
            .Max(rates => (1 - rates.Success) * (1 - rates.DamageAvoidance));

        bool Reachable(int index)
        {
            var sushi = (index & (1 << method.Supplies.Length)) != 0;
            if (sushi && (!food.AddsStealth || food.Stock <= 0))
                return false;
            if (!sushi && food.AddsStealth && food.Stock > maxAttempts * (double)food.Batch(1))
                return false;
            return !method.Supplies.Where((supply, slot) => (index & (1 << slot)) == 0
                ? supply.Equipped > 0 && (supply.Equipped >= maxAttempts || supply.Preservation == 1)
                : supply.Equipped <= 0).Any();
        }
        var maximumBatch = food.Batch(1);
        var maximum = method.Damage;
        // Auto-eat can only act after a nonlethal hit. Check the lowest reachable
        // pre-hit HP and every post-hit HP that can cross the safety floor.
        var minimumHealth = Math.Min(food.Health, food.MaximumHealth);
        var lethal = maxAttempts > 0 && maximum > 0 && damageProbability > 0 &&
            (minimumHealth <= maximum || food.Id.Length == 0 && maxAttempts * maximum >= minimumHealth ||
                food.Id.Length > 0 && !CanAutoEatAboveHit(food, maximum));

        var random = new Random(17327);
        double attempts = 0, successes = 0, xp = 0, gp = 0, consumed = 0;
        var used = new double[method.Supplies.Length];
        double activeMilliseconds = 0;
        var stopsOnDeath = false;
        var stopsOnAccessDepletion = false;
        for (var path = 0; path < paths; path++)
        {
            token.ThrowIfCancellationRequested();
            var stock = method.Opening;
            var foodLeft = food.Stock;
            var hp = food.Health;
            double elapsed = 0;
            double lastAttempt = 0;
            while (hp > 0 && HasRequiredSupplies(method, stock))
            {
                var rates = method.At(level, Mask(stock), food.AddsStealth && foodLeft > 0);
                elapsed += rates.Interval;
                if (elapsed > milliseconds)
                    break;
                if (((long)attempts & 1023) == 0)
                    token.ThrowIfCancellationRequested();
                lastAttempt = elapsed;
                attempts++;
                var successful = random.NextDouble() < rates.Success;
                if (successful)
                {
                    successes++;
                    xp += rates.Xp;
                    gp += (double)(rates.Gp ?? 0);
                }
                else
                {
                    if (maximum > 0 && random.NextDouble() >= rates.DamageAvoidance)
                    {
                        hp -= random.Next(1, maximum + 1);
                        if (hp > 0 && hp <= food.Threshold && foodLeft > 0)
                        {
                            var batch = (int)Math.Min(foodLeft, food.Batch(hp));
                            hp = food.Heal(hp, batch);
                            if (random.NextDouble() >= food.Preservation)
                            {
                                foodLeft -= batch;
                                consumed += batch;
                            }
                        }
                    }
                    if (random.NextDouble() >= rates.StunAvoidance)
                        elapsed += rates.Stun;
                }
                for (var index = 0; index < stock.Length; index++)
                    if (stock[index] > 0 && (!method.Supplies[index].OnXp || successful && rates.Xp > 0) &&
                        random.NextDouble() >= method.Supplies[index].Preservation)
                    {
                        stock[index]--;
                        used[index]++;
                    }
            }
            var endedEarly = lastAttempt < milliseconds && (hp <= 0 || !HasRequiredSupplies(method, stock));
            activeMilliseconds += endedEarly ? lastAttempt : milliseconds;
            stopsOnDeath |= endedEarly && hp <= 0;
            stopsOnAccessDepletion |= endedEarly && hp > 0;
        }

        // Dominate every attempt with the largest reachable damage probability.
        // For a damaging attempt the roll is uniform, including the maximum.
        long Budget(double risk)
        {
            if (maximum == 0 || damageProbability == 0 || food.Id.Length == 0 || food.Threshold <= 0 || maxAttempts == 0)
                return 0;
            // The minimum-one rule can waste healing when a serving exceeds the
            // gap to max HP. Charge that worst-case waste to each damaging hit.
            var overheal = Math.Max(0, food.Healing - (food.MaximumHealth - food.Threshold));
            var meanHit = (maximum + 1d) / 2;
            var mean = damageProbability * (meanHit + overheal);
            var variance = damageProbability * ((maximum * (double)maximum - 1) / 12) +
                damageProbability * (1 - damageProbability) * Math.Pow(meanHit + overheal, 2);
            var bound = maximum + (double)overheal;
            var log = Math.Log(1 / risk);
            var scale = bound * log / 3;
            var upper = Math.Min(maxAttempts * bound,
                maxAttempts * mean + scale + Math.Sqrt(2 * maxAttempts * variance * log + scale * scale));
            return (long)Math.Min(maxAttempts * (double)maximumBatch,
                Math.Floor((upper + food.MaximumHealth - food.Health) / food.Healing));
        }

        return new(milliseconds, attempts / paths, successes / paths, xp / paths, gp / paths, consumed / paths,
            Budget(.05), Budget(.01), lethal, used.Select(value => value / paths).ToArray())
        {
            ActiveMilliseconds = activeMilliseconds / paths,
            StopsOnDeath = stopsOnDeath,
            StopsOnAccessDepletion = stopsOnAccessDepletion
        };
    }

    private static double ExpectedDamage(Method method, Rates rates) =>
        (1 - rates.Success) * (1 - rates.DamageAvoidance) * (method.Damage + 1d) / 2 * (method.Damage > 0 ? 1 : 0);

    private static double FoodBoundary(Method method, Rates rates, Food? food, double hp, double stock) =>
        food is { AddsStealth: true } && stock > 1e-8 && ExpectedDamage(method, rates) > 0
            ? AttemptsUntilFoodDepletion(food, hp, stock, ExpectedDamage(method, rates))
            : double.PositiveInfinity;

    private static void AdvanceFood(Method method, Rates rates, Food? food, double attempts, ref double hp, ref double stock)
    {
        if (food is { AddsStealth: true } && ExpectedDamage(method, rates) > 0)
            AdvanceExpectedFood(food, attempts * ExpectedDamage(method, rates), ref hp, ref stock);
    }

    private static bool HasRequiredSupplies(Method method, double[] stock)
    {
        for (var index = 0; index < stock.Length; index++)
            if (method.Supplies[index].Required && stock[index] <= 1e-8)
                return false;
        return true;
    }

    private static double Debit(Supply supply, Rates rates) =>
        (1 - supply.Preservation) * (supply.OnXp ? rates.XpTriggerRate : 1);

    private static double Boundary(Method method, double[] stock, Rates rates, bool spendRequired = false) => stock.Select((amount, index) =>
        amount > 1e-8 && method.Supplies[index] is { Preservation: < 1 } supply && (spendRequired || !supply.Required)
            ? amount / Debit(supply, rates) : double.PositiveInfinity).DefaultIfEmpty(double.PositiveInfinity).Min();

    private static void Spend(Method method, double[] stock, double attempts, Rates rates, bool spendRequired = false)
    {
        for (var index = 0; index < stock.Length; index++)
            if (spendRequired || !method.Supplies[index].Required)
                stock[index] = Math.Max(0, stock[index] - attempts * Debit(method.Supplies[index], rates));
    }

    private static int Mask(double[] stock)
    {
        var mask = 0;
        for (var index = 0; index < stock.Length; index++)
            if (stock[index] > 1e-8)
                mask |= 1 << index;
        return mask;
    }
}
