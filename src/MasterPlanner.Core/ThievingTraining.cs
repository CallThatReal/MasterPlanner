// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace MasterPlanner.Core;

public static class ThievingTraining
{
    public sealed record Supply(string Id, long Equipped, double Preservation, bool Required);
    public sealed record Rates(double Success, double Interval, double Stun, double StunAvoidance,
        double DamageAvoidance, double Xp, decimal? Gp, decimal? ItemYield = null, decimal? Receipt = null)
    {
        public double Milliseconds => Interval + (1 - Success) * (1 - StunAvoidance) * Stun;
    }

    public sealed record Method(string Id, int UnlockLevel, int Damage, Supply[] Supplies, Rates[] Phases)
    {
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

    public sealed record Result(double Milliseconds, double Attempts, double Successes, double Xp, double Gp,
        double Food, long Budget95, long Budget99, bool Lethal, double[] Used)
    {
        public double? ActiveMilliseconds { get; init; }
        public bool StopsOnDeath { get; init; }
        public bool StopsOnAccessDepletion { get; init; }
    }
    public sealed record Stage(Method Method, int Level, int EndLevel, Rates Rates, double Attempts, double Milliseconds)
    {
        public IReadOnlyList<ProductionChainNode> Materials { get; init; } = [];
        public IReadOnlyList<string> Depleted { get; init; } = [];
        public double FoodUsed { get; init; }
        public bool Lethal { get; init; }
    }

    public static double? RoundInterval(double? milliseconds, double tickMilliseconds) =>
        milliseconds is >= 0 and < double.PositiveInfinity && tickMilliseconds is > 0 and < double.PositiveInfinity
            ? Math.Round(milliseconds.Value / tickMilliseconds) * tickMilliseconds : null;

    public static Result? Complete(Method method, decimal target, bool gp, bool item = false, bool firstDrop = false)
    {
        if (!firstDrop)
            return CompleteExpected(method, target, gp, item);
        var stock = method.Opening;
        double elapsed = 0, attempts = 0, survival = 1;
        while (survival > 0)
        {
            var rates = method.At(method.UnlockLevel, Mask(stock), true);
            if (rates.Receipt is not (>= 0 and <= 1 and var receipt))
                return null;
            var probability = (double)receipt * rates.Success;
            var phase = Boundary(method, stock);
            if (double.IsPositiveInfinity(phase) && probability == 0)
                return null;
            var logMiss = probability == 0 ? 0 : double.LogP1(-probability) * phase;
            var miss = Math.Exp(logMiss);
            var actions = probability == 0 ? phase : -double.ExpM1(logMiss) / probability;
            attempts += survival * actions;
            elapsed += survival * actions * rates.Milliseconds;
            if (double.IsPositiveInfinity(phase))
                break;
            Spend(method, stock, phase);
            survival *= miss;
        }
        var used = method.Supplies.Select((supply, index) => supply.Required ? 0 :
            Math.Min(supply.Equipped, attempts * (1 - supply.Preservation))).ToArray();
        return elapsed <= TimeSpan.MaxValue.TotalMilliseconds && attempts < long.MaxValue
            ? new(elapsed, attempts, 0, 0, 0, 0, 0, 0, false, used) : null;
    }

    private static Result? CompleteExpected(Method method, decimal target, bool gp, bool item)
    {
        var stock = method.Opening;
        double remaining = (double)target, elapsed = 0, attempts = 0;
        while (remaining > 1e-8)
        {
            var rates = method.At(method.UnlockLevel, Mask(stock), true);
            var reward = gp ? rates.Gp : item ? rates.ItemYield : 1m;
            if (reward is null)
                return null;
            var credit = rates.Success * (double)reward.Value;
            var take = Math.Min(credit > 0 ? remaining / credit : double.PositiveInfinity, Boundary(method, stock));
            if (!(take > 0) || !double.IsFinite(take))
                return null;
            Spend(method, stock, take);
            remaining -= take * credit;
            elapsed += take * rates.Milliseconds;
            attempts += take;
        }
        return elapsed <= TimeSpan.MaxValue.TotalMilliseconds && attempts < long.MaxValue
            ? new(elapsed, attempts, 0, 0, 0, 0, 0, 0, false,
                method.Opening.Select((opening, index) => opening - stock[index]).ToArray()) : null;
    }

    public static IReadOnlyList<Stage> Level(IReadOnlyList<Method> methods, int startingLevel, int target,
        double xp, IReadOnlyList<double> thresholds, Food? food = null)
    {
        var baseline = LevelPass(methods, startingLevel, target, xp, thresholds, food, refineFood: false);
        return baseline.Count == 0 || food is null ? baseline
            : LevelPass(methods, startingLevel, target, xp, thresholds, food, refineFood: true);
    }

    private static IReadOnlyList<Stage> LevelPass(IReadOnlyList<Method> methods, int startingLevel, int target,
        double xp, IReadOnlyList<double> thresholds, Food? food, bool refineFood)
    {
        var stock = methods.SelectMany(method => method.Supplies).DistinctBy(supply => supply.Id)
            .ToDictionary(supply => supply.Id, supply => (double)supply.Equipped);
        var stages = new List<Stage>();
        var sushiStock = food is { AddsStealth: true } ? (double)food.Stock : 0;
        var foodPerHit = food?.Batch(1) ?? 0;
        var foodStock = (double)(food?.Stock ?? 0);
        var hp = (double)(food?.Health ?? 0);
        for (var level = startingLevel; level < target; level++)
        {
            var goal = thresholds[level + 1];
            while (xp + 1e-7 < goal)
            {
                var best = methods.Where(method => method.UnlockLevel <= level)
                    .Select(method => (Method: method, Stock: method.Supplies.Select(supply => stock[supply.Id]).ToArray()))
                    .Select(row => (row.Method, row.Stock, Rates: row.Method.At(level, Mask(row.Stock), sushiStock > 1e-8)))
                    .Where(row => HasRequiredSupplies(row.Method, row.Stock) && row.Rates.Success * row.Rates.Xp > 0 && row.Rates.Milliseconds > 0)
                    .OrderByDescending(row => row.Rates.Success * row.Rates.Xp / row.Rates.Milliseconds).FirstOrDefault();
                if (best.Method is null)
                    return [];
                var earned = best.Rates.Success * best.Rates.Xp;
                var take = Math.Min((goal - xp) / earned, Boundary(best.Method, best.Stock, spendRequired: true));
                // The level search budgets a conservative stock allowance. Only
                // sessions forecast actual healing, survival and preservation paths.
                var sushiPerAttempt = sushiStock > 1e-8 && best.Method.Damage > 0 &&
                    best.Rates.Success < 1 && best.Rates.DamageAvoidance < 1 &&
                    food is { Threshold: > 0, Preservation: < 1 } ? foodPerHit : 0;
                var beforeFood = foodStock;
                var hadSushi = sushiStock > 1e-8;
                var maxHit = best.Method.Damage;
                var damaging = maxHit > 0 && best.Rates.Success < 1 && best.Rates.DamageAvoidance < 1;
                var lethal = refineFood && food is not null && damaging &&
                    (hp <= maxHit || foodStock <= 1e-8 && take * maxHit >= hp ||
                        foodStock > 1e-8 && !CanAutoEatAboveHit(food, maxHit));
                if (refineFood && food is not null && damaging)
                {
                    var damagePerAttempt = (1 - best.Rates.Success) * (1 - best.Rates.DamageAvoidance) * (maxHit + 1d) / 2;
                    if (hadSushi)
                        take = Math.Min(take, AttemptsUntilFoodDepletion(food, hp, foodStock, damagePerAttempt));
                    AdvanceExpectedFood(food, take * damagePerAttempt, ref hp, ref foodStock);
                    sushiStock = food.AddsStealth ? foodStock : 0;
                    lethal |= foodStock <= 1e-8 && hp <= maxHit;
                }
                else if (!refineFood && sushiPerAttempt > 0)
                {
                    take = Math.Min(take, sushiStock / sushiPerAttempt);
                    sushiStock = Math.Max(0, sushiStock - take * sushiPerAttempt);
                }
                if (!(take > 0))
                    return [];
                var opening = (double[])best.Stock.Clone();
                Spend(best.Method, best.Stock, take, spendRequired: true);
                for (var index = 0; index < best.Stock.Length; index++)
                    stock[best.Method.Supplies[index].Id] = best.Stock[index];
                xp += take * earned;
                var end = xp + 1e-7 >= goal ? level + 1 : level;
                stages.Add(new(best.Method, level, end, best.Rates, take, take * best.Rates.Milliseconds)
                {
                    FoodUsed = beforeFood - foodStock,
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
        var firstDebit = Math.Min(stock, food.Batch(Math.Max(1, (int)Math.Min(hp, food.Threshold))) * (1 - food.Preservation));
        var fullBatch = food.Batch(food.Threshold);
        var cycle = food.Heal(food.Threshold, fullBatch) - food.Threshold;
        var additional = cycle <= 0 ? 0 : Math.Ceiling(Math.Max(0, stock - firstDebit) /
            (fullBatch * (1 - food.Preservation)));
        return Math.Max(1, (Math.Max(0, hp - food.Threshold) + additional * cycle) / damagePerAttempt);
    }

    private static void AdvanceExpectedFood(Food food, double damage, ref double hp, ref double stock)
    {
        if (stock <= 1e-8 || food.Threshold <= 0 || hp - damage > food.Threshold)
        {
            hp = Math.Max(0, hp - damage);
            return;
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
        hp = Math.Max(0, hp - damage);
    }

    private static void EatExpected(Food food, ref double hp, ref double stock)
    {
        var batch = food.Batch((int)hp);
        var servings = Math.Min(stock, batch);
        stock = Math.Max(0, stock - batch * (1 - food.Preservation));
        hp = Math.Min(food.MaximumHealth, hp + servings * food.Healing);
    }

    private static bool CanAutoEatAboveHit(Food food, int maximum) =>
        food.Threshold >= maximum && !Enumerable.Range(1, Math.Min(maximum, food.MaximumHealth))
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
            var attempts = Math.Min(milliseconds / rates.Milliseconds, Boundary(method, remaining));
            if (!(attempts > 0))
                break;
            for (var index = 0; index < remaining.Length; index++)
            {
                var supply = method.Supplies[index];
                var expectedDebit = attempts * (1 - supply.Preservation);
                debits[index] += supply.Required ? expectedDebit : Math.Min(remaining[index], expectedDebit);
            }
            Spend(method, remaining, attempts);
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
            return !method.Supplies.Where((supply, slot) => (index & (1 << slot)) == 0 &&
                (supply.Equipped >= maxAttempts && supply.Equipped > 0 || supply.Preservation == 1 && supply.Equipped > 0)).Any();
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
                if (random.NextDouble() < rates.Success)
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
                    if (stock[index] > 0 && random.NextDouble() >= method.Supplies[index].Preservation)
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

    private static bool HasRequiredSupplies(Method method, double[] stock)
    {
        for (var index = 0; index < stock.Length; index++)
            if (method.Supplies[index].Required && stock[index] <= 1e-8)
                return false;
        return true;
    }

    private static double Boundary(Method method, double[] stock, bool spendRequired = false) => stock.Select((amount, index) =>
        amount > 1e-8 && method.Supplies[index] is { Preservation: < 1 } supply && (spendRequired || !supply.Required)
            ? amount / (1 - supply.Preservation) : double.PositiveInfinity).DefaultIfEmpty(double.PositiveInfinity).Min();

    private static void Spend(Method method, double[] stock, double attempts, bool spendRequired = false)
    {
        for (var index = 0; index < stock.Length; index++)
            if (spendRequired || !method.Supplies[index].Required)
                stock[index] = Math.Max(0, stock[index] - attempts * (1 - method.Supplies[index].Preservation));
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
