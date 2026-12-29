// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace MasterPlanner.Core;

public static partial class ProductionChainCalculator
{
    public static IReadOnlyList<string> AgilityConsumableIds { get; } = Array.AsReadOnly(new[]
    {
        "MelvorBase:AgilityPotionP1A", "MelvorBase:AgilityPotionP2A", "MelvorBase:AgilityPotionP2B",
        "MelvorBase:SuperAgilityPotionP1A", "MelvorBase:SuperAgilityPotionP2A", "MelvorBase:SuperAgilityPotionP2B",
        "MelvorBase:JointPadding", "MelvorBase:GlidingSol", "MelvorBase:ClimbingCheatSheet",
        "MelvorBase:JumpingCheatSheet", "MelvorBase:EvadingCheatSheet", "MelvorBase:BalancingCheatSheet",
        "MelvorBase:RappellingCheatSheet", "MelvorBase:SeaBreamSoup", "MelvorBase:SalmonSoup", "MelvorBase:LionfishSoup",
        "MelvorBase:SharkSoup", "MelvorBase:VegetableSoup", "MelvorBase:MulletStew"
    });

    public static ProductionChainNode OptimizeAgilityObjective(ProductionPlanRequest request, GatheringObjectiveTarget target,
        GatheringActivitySnapshot activity, CancellationToken token = default)
    {
        var baseline = CalculateGathering(target, activity, request.Inventory, null, token).Expected;
        if (!activity.IsAvailable || activity.IsHidden || activity.Cycle is not AgilityCycle
            { Optimization: { Supplies: { } options } path } cycle)
            return baseline;
        return OptimizeAgility(request, options, baseline, forecast => forecast.TotalDuration,
            forecast => forecast.Gathering?.AgilitySupplies,
            Math.Max(1, (baseline.Gathering?.CyclesRequired ?? target.Remaining) * (double)cycle.Obstacles.Count),
            (setup, food) =>
            {
                if (ConfigureAgility(path, setup, food) is not { } configured) return null;
                var adjusted = AgilityProgression.ApplyOpeningProfile(cycle, configured);
                var ordinary = CalculateGathering(target, activity with { Cycle = adjusted }, request.Inventory, null, token).Expected;
                var trainers = cycle.TechniqueTrainingPaths.Select(candidate => ConfigureAgility(candidate, setup, food))
                    .OfType<AgilityProgressionPath>().ToArray();
                var training = AgilityProgression.ForecastTechniqueTraining(activity.ActivityId, adjusted,
                    configured, trainers, target.Remaining, token);
                if (training?.Duration is { } trained && (ordinary.Gathering?.AgilityLethalRisk == true ||
                        ordinary.TotalDuration is null || trained < ordinary.TotalDuration))
                    return CalculateGathering(target, activity with { Cycle = adjusted }, request.Inventory, null, token,
                        projectedAgility: training).Expected;
                return ordinary;
            },
            (forecast, supplies, rows, prep) => forecast with
            {
                PreparationDuration = AddTime(forecast.PreparationDuration, prep),
                TotalDuration = AddTime(forecast.TotalDuration, prep),
                Ingredients = [.. rows, .. forecast.Ingredients!.Where(row => !supplies.Materials.Any(material => material.Id == row.Id))]
            }, token);
    }

    public static AgilityProgressionForecast OptimizeAgilityLevel(ProductionPlanRequest request,
        IReadOnlyList<AgilityProgressionPath> paths, IReadOnlyDictionary<string, int> targets, bool manual,
        bool guaranteedOnly = false, CancellationToken token = default)
    {
        AgilityProgressionForecast Forecast(IReadOnlyList<AgilityProgressionPath> candidates, bool optional) =>
            manual && candidates.Count == 1 ? AgilityProgression.Forecast(candidates[0], targets, guaranteedOnly, token)
                : AgilityProgression.ForecastAdaptive(candidates, targets, beamWidth: optional ? 3 : 8,
                    transitionBudget: optional ? 384 : 8192, guaranteedOnly, token).Forecast;
        var baseline = Forecast(paths, false);
        var reconciled = paths.Where(path => AgilityProgression.HasReconciledOpening(path, targets)).ToArray();
        if (reconciled.Select(path => path.Supplies).OfType<AgilitySupplyProfile>().FirstOrDefault() is not { } profile)
            return baseline;
        var horizon = baseline.Batches.Sum(batch => batch.Completions *
            (double)(paths.FirstOrDefault(path => path.Id == batch.PathId)?.Obstacles.Count ?? 1));
        return OptimizeAgility(request, profile, baseline, forecast => forecast.ExpectedDuration, forecast => forecast.Supplies,
            Math.Max(1, horizon), (gear, food) =>
            {
                var candidates = reconciled.Select(path => ConfigureAgility(path, gear, food)).OfType<AgilityProgressionPath>().ToArray();
                if (candidates.Length == 0) return null;
                var ordinary = Forecast(candidates, true);
                return manual ? ordinary : AgilityProgression.CompareTechniqueMilestones(
                    candidates, targets, ordinary, guaranteedOnly, token);
            },
            (forecast, supplies, rows, prep) => forecast with { ExpectedDuration = AddTime(forecast.ExpectedDuration, prep),
                PreparationDuration = prep, Supplies = supplies with { Materials = rows } }, token);
    }

    private static AgilityProgressionPath? ConfigureAgility(AgilityProgressionPath path,
        IReadOnlyList<CookingSupply> setup, ThievingTraining.Food food)
    {
        if (path.Supplies is not { } profile)
            return null;
        var charges = new List<AgilityFiniteCharge>();
        var utility = 0;
        foreach (var supply in setup.OrderByDescending(row => row.Equipped))
        {
            if (profile.Options.FirstOrDefault(option => option.Food is null && option.Effect.Id == supply.Id) is not { } option)
                return null;
            var preservation = option.Effect.Preservation;
            if (!IsAgilityPotion(supply.Id))
            {
                if (utility >= profile.UtilityPreservations.Count) return null;
                preservation = profile.UtilityPreservations[utility++];
            }
            charges.Add(option.Effect with { Quantity = supply.Equipped, Preservation = preservation });
        }
        var modifier = food.Stock > 0
            ? profile.Options.FirstOrDefault(option => option.Food?.Id == food.Id)?.Effect ??
                (food.Id == profile.Food.Id ? profile.FoodModifiers : null)
            : null;
        return AgilityProgression.ConfigureSupplies(path, profile with { Charges = charges.AsReadOnly(), Food = food,
            FoodModifiers = modifier is null ? null : modifier with { Quantity = food.Stock } });
    }

    private static bool IsAgilityPotion(string id) => id.Contains("AgilityPotion", StringComparison.Ordinal);

    private static T OptimizeAgility<T>(ProductionPlanRequest request, AgilitySupplyProfile profile, T baseline,
        Func<T, TimeSpan?> duration, Func<T, AgilitySupplyResult?> supplies, double horizon,
        Func<CookingSupply[], ThievingTraining.Food, T?> evaluate,
        Func<T, AgilitySupplyResult, IReadOnlyList<ProductionChainNode>, TimeSpan, T> attach, CancellationToken token)
        where T : class
    {
        if (profile.Options.Count == 0) return baseline;
        var scenario = new Scenario(request, GetCatalog(request), false, cancellationToken: token, huntingScratch: NewHuntingScratch());
        var work = OptionalSearchLimit.BoundedByWork(token);
        var gear = profile.Options.Where(option => option.Food is null).Select(option => new CookingSupply(option.Effect.Id,
            (int)Math.Clamp(option.Effect.Quantity, 0, int.MaxValue),
            -option.Effect.Interval + option.Effect.Retry + option.Effect.Avoidance + option.Effect.Xp +
            option.Effect.Trap - option.Effect.Difficulty - option.Effect.Damage, option.Effect.Preservation)).ToArray();
        var equipped = gear.Where(option => option.Equipped > 0).ToArray();
        var meals = profile.Options.Select(option => option.Food).OfType<ThievingTraining.Food>()
            .OrderByDescending(food => request.Inventory.GetItemQuantity(food.Id) > 0)
            .ThenByDescending(food => food.Healing).Prepend(profile.Food).DistinctBy(food => food.Id).ToArray();
        var best = baseline;
        var bestTime = Funded(supplies(baseline)) ? duration(baseline) : null;
        CookingSupply[] bestOwned = [];
        var seen = new HashSet<string>(StringComparer.Ordinal);
        scenario.OptionalCookingWork = work;
        work.Resume();
        try
        {
            foreach (var meal in meals)
            {
                Compare(equipped, meal);
                Compare([], meal);
            }
            foreach (var setup in CookingCoverage(gear, request.Inventory, Math.Clamp(horizon, 1, int.MaxValue - 1d),
                (option, limit) => scenario.CookingBankProduction(option.Id, limit, .025),
                bestOwned: () => bestOwned, compatible: (left, right) =>
                    IsAgilityPotion(left) && IsAgilityPotion(right) ? false :
                    IsAgilityPotion(left) || IsAgilityPotion(right) || profile.UtilityPreservations.Count > 1,
                maximumSlots: Math.Min(3, 1 + profile.UtilityPreservations.Count), batchSizes: scenario.CookingProcurementBatchSizes))
            {
                foreach (var meal in meals) Compare(setup, meal);
                if (work.IsExhausted) break;
            }
        }
        catch (OptionalSearchLimit.Exhausted) { }
        finally { work.Pause(); }
        return best;

        static bool Funded(AgilitySupplyResult? result) => result is { Lethal: false } &&
            result.Materials.All(row => row.RequiredQuantity.HasValue && row.ShortageQuantity == 0);

        void Compare(CookingSupply[] setup, ThievingTraining.Food meal)
        {
            token.ThrowIfCancellationRequested();
            if (work.IsExhausted || !seen.Add(meal.Id + "|" + string.Join("|", setup.OrderBy(item => item.Id, StringComparer.Ordinal)
                    .Select(item => $"{item.Id}:{item.Equipped}"))))
                return;
            // Bound full progression comparisons as well as dependency work.
            if (work.Candidates >= 48)
                return;
            work.Candidates++;
            if (!scenario.CanProcureCooking(setup, equipped, out var gearProcurement) ||
                !work.TryBeginCandidate(gearProcurement || meal.Id.Length > 0 &&
                    request.Inventory.GetItemQuantity(meal.Id) is not > 0, .1)) return;
            var completed = false;
            var improved = false;
            try
            {
                var mealQuantity = 0;
                var stock = meal.Id.Length == 0 ? 0 : request.Inventory.GetItemQuantity(meal.Id).GetValueOrDefault();
                for (var pass = 0; pass < 5; pass++)
                {
                    work.Visit();
                    var all = mealQuantity > 0 ? setup.Append(new CookingSupply(meal.Id, mealQuantity, 0)).ToArray() : setup;
                    if (!scenario.CanProcureCooking(all, equipped, out var needs))
                        return;
                    var funding = scenario.CookingProcurement(Allocations.Empty, all, equipped, .025);
                    if (funding.Preparation is not { } prep || funding.Partial || funding.Costs.Any(HasFundingGap) ||
                        bestTime is { } incumbent && prep >= incumbent)
                        return;
                    var available = mealQuantity > 0 ? mealQuantity : meal.Id.Length == 0 ? 0 : RemainingBank(request, funding.Ledger, meal.Id);
                    // One serving activates food effects even on routes with no auto-eat.
                    if (available == 0 && pass == 0 && meal.Id.Length > 0 &&
                        profile.Options.Any(option => option.Food?.Id == meal.Id))
                    {
                        mealQuantity = 1;
                        continue;
                    }
                    var result = evaluate(setup, meal with { Stock = available });
                    if (result is null || supplies(result) is not { } use || duration(result) is not { } production)
                        return;
                    var foodRow = use.Materials.FirstOrDefault(row => row.Id == meal.Id);
                    if (foodRow?.RequiredQuantity is { } demand && demand > available && demand <= int.MaxValue)
                    {
                        mealQuantity = (int)decimal.Ceiling(demand);
                        continue;
                    }
                    if (!Funded(use) || AddTime(prep, production) is not { } time)
                        return;
                    completed = true;
                    if (bestTime is { } bestComplete && time >= bestComplete)
                        return;
                    if (!needs) bestOwned = setup;
                    var rows = CookingSupplyRows(all, equipped, funding.Costs, request.Inventory).ToList();
                    if (mealQuantity == 0 && foodRow is not null)
                        rows.Add(foodRow with { AvailableStock = stock });
                    best = attach(result, use, rows, prep);
                    bestTime = time;
                    improved = true;
                    return;
                }
            }
            finally { work.EndCandidate(completed, improved); }
        }
    }
}
