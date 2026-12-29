// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Linq;
using MasterPlanner.Core;
using static MasterPlanner.Core.ThievingTraining;

namespace MasterPlanner.Core.Tests;

internal static class ThievingTrainingTests
{
    internal static (string Name, Action Run)[] Cases =>
    [
        (nameof(ThievingLethalWarningFollowsReachableDamageAndDepletion), ThievingLethalWarningFollowsReachableDamageAndDepletion),
        (nameof(ThievingHeistHealingExtendsPastModifierFood), ThievingHeistHealingExtendsPastModifierFood),
        (nameof(ThievingSessionPrefersEligibleRememberedTarget), ThievingSessionPrefersEligibleRememberedTarget),
        (nameof(ThievingDurationUsesFractionalAttempts), ThievingDurationUsesFractionalAttempts),
        (nameof(ThievingRoundsAttemptAndStunToNativeTicks), ThievingRoundsAttemptAndStunToNativeTicks),
        (nameof(ThievingIndependentSuppliesIncludeFinalBoost), ThievingIndependentSuppliesIncludeFinalBoost),
        (nameof(ThievingProjectsUnlocksAndCarriesEquippedPicks), ThievingProjectsUnlocksAndCarriesEquippedPicks),
        (nameof(ThievingSessionUsesFinalSushiAndThenLosesStealth), ThievingSessionUsesFinalSushiAndThenLosesStealth),
        (nameof(ThievingSessionCannotEatAfterLethalHit), ThievingSessionCannotEatAfterLethalHit),
        (nameof(ThievingChestStopsOnFinalLockpick), ThievingChestStopsOnFinalLockpick),
        (nameof(ThievingAdaptiveFoodCarriesHpAndReranks), ThievingAdaptiveFoodCarriesHpAndReranks),
        (nameof(ThievingBlacksmithFoodBudgetAndIntrinsicSafety), ThievingBlacksmithFoodBudgetAndIntrinsicSafety),
        (nameof(ThievingLevel99ReranksWithinLevel73AndAtUnlocks), ThievingLevel99ReranksWithinLevel73AndAtUnlocks),
        (nameof(ThievingSessionPreservationKeepsWholeBatch), ThievingSessionPreservationKeepsWholeBatch),
        (nameof(ThievingSessionBudgetsCoverIndependentDemand), ThievingSessionBudgetsCoverIndependentDemand),
        (nameof(ThievingSessionResolvesOnlyFoodShortage), ThievingSessionResolvesOnlyFoodShortage),
        (nameof(ThievingAcquisitionIncludesDepletedFirstDropTail), ThievingAcquisitionIncludesDepletedFirstDropTail),
        (nameof(ThievingCoinbagSpendsOnlyOnPositiveXp), ThievingCoinbagSpendsOnlyOnPositiveXp),
        (nameof(ThievingCoinbagCoversFinalHeistRewards), ThievingCoinbagCoversFinalHeistRewards),
        (nameof(ThievingPizzaDepletionChangesDamageAndRewards), ThievingPizzaDepletionChangesDamageAndRewards),
        (nameof(ThievingPreservedSingleFoodStillDepletes), ThievingPreservedSingleFoodStillDepletes)
    ];

    private static void ThievingLethalWarningFollowsReachableDamageAndDepletion()
    {
        var ordinary = Rate(.5);
        var safeFood = new Food("Sushi", 100, 100, 100, 50, 100, 25, 0, true);
        var method = new Method("NPC", 1, 10, [], [ordinary, ordinary]) { SelectedFood = safeFood };
        Equal(false, Complete(method, 10, false)!.Lethal);
        Equal(true, Complete(method with { SelectedFood = safeFood with { Threshold = 10 } }, 10, false)!.Lethal);
        Equal(true, Complete(method with { SelectedFood = safeFood with { Threshold = 9 } }, 10, false)!.Lethal);
        var guaranteed = Rate(1);
        Equal(false, Complete(method with { Phases = [guaranteed, guaranteed],
            SelectedFood = safeFood with { Threshold = 9 } }, 10, false)!.Lethal);
        var avoided = ordinary with { DamageAvoidance = 1 };
        var finite = method with
        {
            Supplies = [new("Potion", 1, 0, false)],
            Phases = [ordinary, avoided, ordinary, avoided],
            SelectedFood = safeFood with { Threshold = 10 }
        };
        Equal(false, Complete(finite, .5m, false)!.Lethal);
        Equal(true, Complete(finite, 1, false)!.Lethal);
        var shortFood = method with { SelectedFood = safeFood with { Stock = 1 } };
        Equal(false, Complete(shortFood, 1, false)!.Lethal);
        Equal(true, Complete(shortFood, 100, false)!.Lethal);
        Equal(false, Complete(method with { FirstCompletionActions = 1 }, 3, false)!.Lethal);
        Equal(true, Complete(method with { FirstCompletionActions = 1,
            SelectedFood = safeFood with { Threshold = 10 } }, 3, false)!.Lethal);
        Equal(false, Level([method], 1, 2, 0, [0, 0, 10], safeFood).Any(stage => stage.Lethal));
        Equal(true, Level([method], 1, 2, 0, [0, 0, 10],
            safeFood with { Threshold = 10 }).Any(stage => stage.Lethal));
    }

    private static void ThievingHeistHealingExtendsPastModifierFood()
    {
        var sushi = new Food("Sushi", 1, 100, 100, 50, 100, 25, 0, true);
        var method = new Method("Heist", 1, 55, [], [Rate(.5), Rate(.5)])
            { SelectedFood = sushi, FirstCompletionActions = 1 };
        var partial = Complete(method, 100, false) ?? throw new InvalidOperationException("Heist forecast unavailable.");
        Equal(1d, partial.Food);
        Equal(true, partial.Healing is { FoodId: "Sushi", AdditionalServings: > 1, Available: 0 });
        Equal(true, partial.Lethal);
        var fallback = new Food("Bread", 5, 100, 100, 50, 100, 25, 0, false);
        var covered = Complete(method with { HealingFallback = fallback }, 100, false) ??
            throw new InvalidOperationException("Fallback forecast unavailable.");
        Equal(partial.Milliseconds, covered.Milliseconds);
        Equal(partial.Attempts, covered.Attempts);
        Equal(partial.Food, covered.Food);
        Equal(true, covered.Healing is { FoodId: "Bread", Available: 5, Shortage: > 0 });
        Equal(true, covered.Lethal);
        Equal(true, Complete(method, 1, false) is { Healing: null });
        Equal(true, Complete(method with { SelectedFood = sushi with { Stock = 0, Id = "", Healing = 0 } },
            100, false) is { Healing: { FoodId: null, AdditionalServings: null } });
        var stages = Level([method], 1, 2, 0, [0, 0, 100], sushi);
        Equal(true, stages.Last().Healing is { AdditionalServings: > 0 });
    }

    private static void ThievingSessionPrefersEligibleRememberedTarget()
    {
        Equal(2, ProductionPlanLabels.ThievingSessionTargetIndex(["First", "Active", "Manual"], "Manual", "Active"));
        Equal(1, ProductionPlanLabels.ThievingSessionTargetIndex(["First", "Active"], "Locked", "Active"));
        Equal(0, ProductionPlanLabels.ThievingSessionTargetIndex(["First"], "OtherLocation", "Active"));
        Equal(-1, ProductionPlanLabels.ThievingSessionTargetIndex([], "Manual", "Active"));
    }

    private static void ThievingDurationUsesFractionalAttempts()
    {
        var cycle = new ThievingCycle(.5, 1_000, 2_000, .25, 0, 25, 7, false, "District", null, null);
        var activity = new GatheringActivitySnapshot("NPC", "", true, null, null, null, null, cycle);
        var estimate = GatheringCalculator.Calculate(activity, 14, conservative: false, countGoldValue: true);
        Equal(4L, estimate.Cycles!.Value);
        Near(7_000, estimate.Duration!.Value.TotalMilliseconds);
        estimate = GatheringCalculator.Calculate(activity, 15, conservative: false, countGoldValue: true);
        Equal(5L, estimate.Cycles!.Value);
        Near(7_500, estimate.Duration!.Value.TotalMilliseconds);
    }

    private static void ThievingRoundsAttemptAndStunToNativeTicks()
    {
        Near(2_760, RoundInterval(2_757, 10)!.Value);
        Near(3_220, RoundInterval(3_225, 10)!.Value);
        Near(3_240, RoundInterval(3_235, 10)!.Value);
    }

    private static void ThievingIndependentSuppliesIncludeFinalBoost()
    {
        Rates[] phases = [Rate(.25), Rate(.5), Rate(.75), Rate(1)];
        var method = new Method("NPC", 1, 0, [new("Potion", 1, 0, false), new("Hook", 1, .5, false)], [.. phases, .. phases]);
        var forecast = Complete(method, 2, false)!;
        Near(3, forecast.Attempts);
        Near(3_000, forecast.Milliseconds);
        Near(1, forecast.Used[0]);
        Near(1, forecast.Used[1]);
    }

    private static void ThievingProjectsUnlocksAndCarriesEquippedPicks()
    {
        var ordinary = new Method("NPC", 1, 0, [], [Rate(1), Rate(1), Rate(1), Rate(1)]);
        var chest = new Method("Chest", 2, 0, [new("Lockpick", 1, 0, true)],
            Enumerable.Repeat(Rate(1) with { Xp = 10 }, 4).ToArray());
        var stages = Level([ordinary, chest], 1, 3, 0, [0, 0, 10, 30]);
        Equal("NPC,Chest,NPC", string.Join(",", stages.Select(stage => stage.Method.Id)));
        Equal("NPC", stages[0].Method.Id);
        Equal("Chest", stages[1].Method.Id);
        Near(1, stages[1].Attempts);
        Equal("NPC", stages[2].Method.Id);
        Equal(0, Level([], 1, 3, 0, [0, 0, 10, 30]).Count);
        Equal(2L, new ThievingLockpickSupply("Lockpick", 1) { Preservation = .5 }.Required(4));
    }

    private static void ThievingSessionUsesFinalSushiAndThenLosesStealth()
    {
        // The initial hit is deterministic. Losing the food changes the following attempt's interval and success.
        var method = new Method("NPC", 1, 1, [], [Rate(1) with { Interval = 2_000 }, Rate(0)]);
        var food = new Food("Sushi", 1, 2, 2, 1, 2, 1, 0, true);
        var result = Session(method, 1, food, 3_000, default);
        Near(2, result.Attempts);
        Near(1, result.Successes);
        Near(1, result.Food);
    }

    private static void ThievingSessionCannotEatAfterLethalHit()
    {
        var method = new Method("NPC", 1, 1, [], [Rate(0), Rate(0)]);
        var result = Session(method, 1, new("Food", 100, 1, 10, 3, 10, 1, 0, false), 10_000, default);
        Near(1, result.Attempts);
        Near(0, result.Food);
        Equal(true, result.Lethal);
        Equal(true, result.StopsOnDeath);
        Near(1_000, result.ActiveMilliseconds!.Value);
    }

    private static void ThievingChestStopsOnFinalLockpick()
    {
        var rate = Rate(1);
        var food = new Food("", 0, 10, 10, 0, 0, 1, 0, false);
        var method = new Method("Chest", 1, 0, [new("Lockpick", 2, 0, true)], [rate, rate, rate, rate]);
        var stopped = Session(method, 1, food, 10_000, default);
        Near(2, stopped.Attempts);
        Equal(10L, IntendedSessionSupplies(method, 1, false, 10_000).Single());
        var preserved = method with { Supplies = [new("Lockpick", 2, .5, true)] };
        Equal(5L, IntendedSessionSupplies(preserved, 1, false, 10_000).Single());
        Near(2_000, stopped.ActiveMilliseconds!.Value);
        Equal(true, stopped.StopsOnAccessDepletion);
        Equal(false, stopped.StopsOnDeath);
        var key = Session(method with { Supplies = [], Phases = [rate, rate] }, 1, food, 10_000, default);
        Near(10, key.Attempts);
        Equal(false, key.StopsOnAccessDepletion);
    }

    private static void ThievingAdaptiveFoodCarriesHpAndReranks()
    {
        var boosted = Rate(.5) with { Xp = 4 };
        var unboosted = Rate(.25) with { Xp = 4 };
        var regular = Rate(1) with { Xp = 1.5 };
        var bandit = new Method("Bandit Leader", 1, 1, [], [unboosted, boosted, unboosted, boosted]);
        var herbalist = new Method("Herbalist", 1, 0, [], [regular, regular, regular, regular]);
        var food = new Food("Sushi", 1, 10, 10, 5, 10, 5, 0, true);
        var stages = Level([bandit, herbalist], 1, 3, 0, [0, 0, 12, 32], food);
        Equal("Bandit Leader", stages[0].Method.Id);
        Near(6, stages[0].Attempts);
        Equal("Bandit Leader", stages[1].Method.Id);
        Near(4, stages[1].Attempts);
        Equal("Sushi", stages[1].Depleted.Single());
        Near(1, stages.Sum(stage => stage.FoodUsed));
        Equal("Herbalist", stages[2].Method.Id);
    }

    private static void ThievingBlacksmithFoodBudgetAndIntrinsicSafety()
    {
        const double attempts = 7_200;
        var rates = Rate(1 - 1707 / attempts) with { Interval = 4_000 };
        var method = new Method("Blacksmith", 1, 156, [], [rates, rates]);
        var food = new Food("Glowing Sushi", 689, 467, 540, 162, 540, 188, 0, false);
        var normal = Session(method, 1, food, 28_800_000, default);
        Equal(false, normal.Lethal);
        Equal(758L, normal.Budget95);
        Equal(769L, normal.Budget99);
        // Running out can stop the session. It does not make the setup intrinsically unsafe.
        var shortStock = Session(method, 1, food with { Stock = 1 }, 28_800_000, default);
        Equal(false, shortStock.Lethal);
        Equal(true, shortStock.Attempts < normal.Attempts);

        Equal(true, Session(method, 1, food with { Health = 156 }, 28_800_000, default).Lethal);
        Equal(true, Session(method, 1, food with { Threshold = 155 }, 28_800_000, default).Lethal);
        Equal(true, Session(method, 1, food with { Healing = 20, HealingTarget = 160 }, 28_800_000, default).Lethal);
    }

    private static void ThievingLevel99ReranksWithinLevel73AndAtUnlocks()
    {
        var thresholds = Enumerable.Range(0, 100).Select(level => level * 4_000d).ToArray();
        var opening = Rate(1) with { Xp = 1 };
        var boosted = opening with { Xp = 10 };
        var regular = opening with { Xp = 5 };
        var late = opening with { Xp = 20 };
        var bandit = new Method("Bandit Leader", 73, 0, [new("Grappling Hook", 344, 0, false)],
            Enumerable.Range(73, 26).SelectMany(_ => new[] { opening, boosted, opening, boosted }).ToArray());
        var ordinary = new Method("Herbalist", 73, 0, [], Enumerable.Repeat(regular, 26 * 2).ToArray());
        var unlocked = new Method("Late", 90, 0, [], Enumerable.Repeat(late, 9 * 2).ToArray());
        var stages = Level([bandit, ordinary, unlocked], 73, 99, thresholds[73], thresholds);
        Equal(27, stages.Count);
        Equal("Bandit Leader", stages[0].Method.Id);
        Equal(73, stages[0].EndLevel);
        Equal("Grappling Hook", stages[0].Depleted.Single());
        Near(344, stages[0].Attempts);
        Equal("Herbalist", stages[1].Method.Id);
        Equal(90, stages.First(stage => stage.Method.Id == "Late").Level);
        Equal(99, stages[^1].EndLevel);
        Near(104_000, stages.Sum(stage => stage.Attempts * stage.Rates.Xp * stage.Rates.Success));
    }

    private static void ThievingSessionPreservationKeepsWholeBatch()
    {
        var method = new Method("NPC", 1, 1, [], [Rate(0), Rate(0)]);
        var food = new Food("Food", 10, 3, 10, 3, 10, 2, 1, false);
        var result = Session(method, 1, food, 9_000, default);
        Near(9, result.Attempts);
        Near(0, result.Food);
        Equal(false, result.Lethal);
        result = Session(method, 1, food with { Preservation = 0 }, 1_000, default);
        Near(4, result.Food);
    }

    private static void ThievingSessionBudgetsCoverIndependentDemand()
    {
        var method = new Method("NPC", 1, 1, [], [Rate(.5), Rate(.5)]);
        var food = new Food("Food", 100, 10, 10, 10, 10, 1, 0, false);
        var result = Session(method, 1, food, 100_000, default);
        Equal(true, result.Budget99 >= result.Budget95);
        Equal(true, BinomialCdf((int)result.Budget95) >= .95);
        Equal(true, BinomialCdf((int)result.Budget99) >= .99);

        static double BinomialCdf(int count)
        {
            const int trials = 100;
            var probability = Math.Pow(.5, trials);
            var sum = probability;
            for (var index = 1; index <= Math.Min(count, trials); index++)
            {
                probability *= (double)(trials - index + 1) / index;
                sum += probability;
            }
            return sum;
        }
    }

    private static void ThievingSessionResolvesOnlyFoodShortage()
    {
        var inventory = new ProductionInventory(new BankSnapshot([new("Food", "Food", 4, false),
            new("Potion", "Potion", 100, false)], 2, 10));
        var source = new GatheringActivitySnapshot("Gather food", "Food", true, 1_000, 1, 1, 0, new WoodcuttingCycle(1, 0, 0, 0));
        var request = new ProductionPlanRequest(new("Food", 10), inventory, [], gatheringActivities: [source]);
        var food = new ProductionChainNode(ProductionMaterialKind.Item, "Food", 10, 4, 0, 6, 6,
            null, null, null, null, null, null, [], []);
        var potion = ProductionChainCalculator.ThievingEquippedSupply(new("Potion", 2, 0, false), 2);
        var preparation = ProductionChainCalculator.PrepareThievingSession(request, [food, potion], default);
        Equal(6m, preparation.Materials[0].ShortageQuantity!.Value);
        Equal(2m, preparation.Materials[1].AvailableStock!.Value);
        Equal(TimeSpan.FromSeconds(6), preparation.KnownTime);
        Equal(false, preparation.Partial);
    }

    private static void ThievingAcquisitionIncludesDepletedFirstDropTail()
    {
        var depleted = Rate(1) with { Receipt = .25m };
        var boosted = Rate(1) with { Receipt = .5m };
        var method = new Method("NPC", 1, 0, [new("Potion", 1, 0, false)], [depleted, boosted, depleted, boosted]);
        var estimate = Complete(method, 1, false, firstDrop: true)!;
        Near(3, estimate.Attempts);
        Near(3_000, estimate.Milliseconds);
    }

    private static void ThievingCoinbagSpendsOnlyOnPositiveXp()
    {
        var baseRate = Rate(.5);
        var boosted = baseRate with { Gp = 2 };
        var supply = new Supply("Coinbag", 1, 0, false) { OnXp = true };
        var method = new Method("NPC", 1, 0, [supply], [baseRate, boosted, baseRate, boosted]);
        var estimate = Complete(method, 3, gp: true)!;
        Near(4, estimate.Attempts);
        Near(1, estimate.Used[0]);
        var disabled = method with { Phases = method.Phases.Select(rate => rate with { Xp = 0 }).ToArray() };
        estimate = Complete(disabled, 3, gp: true)!;
        Near(3, estimate.Attempts);
        Near(0, estimate.Used[0]);

        var failure = boosted with { Success = 0 };
        var session = Session(method with { Phases = [baseRate, failure, baseRate, failure] }, 1,
            new("", 0, 10, 10, 0, 0, 1, 0, false), 10_000, default);
        Near(0, session.Used[0]);
        Near(10, session.Attempts);
    }

    private static void ThievingCoinbagCoversFinalHeistRewards()
    {
        var normal = Rate(1) with { CompletionRate = 1d / 3, CompletionGp = 4 };
        var coinbag = normal with { Gp = 2 };
        var potion = normal with { Interval = 500 };
        var combined = coinbag with { Interval = 500 };
        Rates[] phases = [normal, coinbag, potion, combined];
        var method = new Method("Heist", 1, 0,
            [new Supply("Coinbag", 1, 0, false) { OnXp = true }, new("Potion", 1, 0, false)],
            [.. phases, .. phases]) { FirstCompletionActions = 2 };
        var result = Complete(method, 9, gp: true)!;
        Near(5, result.Attempts);
        Near(4_500, result.Milliseconds);
        Near(15, result.Output);
        Near(1, result.Used[0]);
        Near(1, result.Used[1]);
        var count = Complete(method, 2, gp: false)!;
        Near(5, count.Attempts);
    }

    private static void ThievingPizzaDepletionChangesDamageAndRewards()
    {
        var unboosted = Rate(1) with { Gp = 1 };
        var boosted = Rate(0) with { Gp = 5 };
        var food = new Food("Combination Pizza", 1, 2, 2, 1, 2, 1, 0, true);
        var method = new Method("NPC", 1, 1, [], [unboosted, boosted]) { SelectedFood = food };
        var result = Complete(method, 2, gp: true)!;
        Near(3, result.Attempts);
        Near(1, result.Food);
        var preserved = method with { SelectedFood = food with { Preservation = 1 } };
        Equal(true, Complete(preserved, 2, gp: true) is null);
    }

    private static void ThievingPreservedSingleFoodStillDepletes()
    {
        var method = new Method("NPC", 1, 1, [], [Rate(1), Rate(0)])
        {
            SelectedFood = new("Food", 1, 2, 2, 1, 2, 1, .5, true)
        };
        var result = Complete(method, 1, false)!;
        Near(3, result.Attempts);
        Near(1, result.Food);
    }

    private static Rates Rate(double success) => new(success, 1_000, 0, 1, 0, 1, 1);

    private static void Equal<T>(T expected, T actual) where T : notnull
    {
        if (!expected.Equals(actual))
            throw new InvalidOperationException($"Expected {expected}, got {actual}.");
    }

    private static void Near(double expected, double actual)
    {
        if (Math.Abs(expected - actual) > 1e-6)
            throw new InvalidOperationException($"Expected {expected}, got {actual}.");
    }
}
