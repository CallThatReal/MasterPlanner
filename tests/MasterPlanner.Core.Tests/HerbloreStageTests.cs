// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Linq;
using static MasterPlanner.Core.Tests.ProductionModelTests;

namespace MasterPlanner.Core.Tests;

internal static partial class ProductionChainTests
{
    private static void HerbloreLevelUsesProducedGatesAndCarriesFinalDose()
    {
        const string skill = "MelvorBase:Herblore";
        var a = Brew("First", "Vial", 2);
        var b = Brew("Second", "Vial", 2);
        var methods = new[]
        {
            new ProductionChainCalculator.LevelRecipe(a.Definition.RecipeId, "First", 10, 0, a.Wrapper.Stats!, [])
            { StepArtisan = true, OrdinaryXp = 10 },
            new ProductionChainCalculator.LevelRecipe(b.Definition.RecipeId, "Second", 30, 20, b.Wrapper.Stats!, [])
            { StepArtisan = true, OrdinaryXp = 30, ProducedGates = [new("First", 4)] }
        };
        var request = new ProductionPlanRequest(new("First", 1) { SourceSkillId = skill }, Inventory(("Vial", 4)),
            [a.Wrapper, b.Wrapper], [a.Definition, b.Definition]) { Model = CalculationModel.NoPreservation };
        var result = ProductionChainCalculator.ForecastLevel(request, methods, 0, 80, 80)!;
        Equal(true, result.Steps.Select(step => step.RecipeId).SequenceEqual(["First", "Second"]));
        Equal(2L, result.Steps[0].Actions);
        Equal(2L, result.Steps[1].Actions);
        Equal(2m, result.Steps[0].BrewingSupply!.AssistedTicks);
        Equal(1L, result.Steps[0].BrewingSupply!.EstimatedChargesUsed);
        Equal(0L, result.Steps[1].BrewingSupply!.OpeningCharges);
        Equal<TimeSpan?>(TimeSpan.FromMilliseconds(1_450), result.Plan.ProductionDuration);
        Equal<double?>(80, result.BankedXp);
    }

    private static void HerbloreLevelSizesProductionUnlockFromDependableOutput()
    {
        const string skill = "MelvorBase:Herblore";
        var a = Brew("First", "Vial", 2);
        var b = Brew("Second", "Vial", 2);
        ProductionChainCalculator.LevelRecipe[] methods =
        [
            new("First", "First", 10, 0, a.Wrapper.Stats!, []) { StepArtisan = true, OrdinaryXp = 10 },
            new("Second", "Second", 100, 10, b.Wrapper.Stats!, [])
                { StepArtisan = true, OrdinaryXp = 100, ProducedGates = [new("First", 6)] }
        ];
        var request = new ProductionPlanRequest(new("First", 1) { SourceSkillId = skill }, Inventory(("Vial", 4)),
            [a.Wrapper, b.Wrapper], [a.Definition, b.Definition]) { Model = CalculationModel.NoPreservation };
        var result = ProductionChainCalculator.ForecastLevel(request, methods, 0, 130, 130)!;
        Equal(true, result.Steps.Select(step => (step.RecipeId, step.Actions)).SequenceEqual([("First", 3L), ("Second", 1L)]));
        Equal(0L, result.Steps[1].BrewingSupply!.OpeningCharges);
        Equal<TimeSpan?>(TimeSpan.FromMilliseconds(1450), result.Plan.TotalDuration);
    }

    private static void HerbloreLevelSwitchesAfterAssistedBatch()
    {
        var recipe = Recipe("Assisted", "Potion A", 2, [new("A", 1)]);
        var steady = Recipe("Steady", "Potion B", 2, [new("B", 1)]);
        var assistedStats = recipe.Wrapper.Stats! with
        {
            Herblore = new(2, 0, 0, 0, 100),
            HerbloreSupply = new("Potion", 1, 0, new("Potion A", 2, 1), 0, 700)
        };
        var steadyStats = steady.Wrapper.Stats! with { Herblore = new(2, 100, 0, 0, 100) };
        ProductionChainCalculator.LevelRecipe[] methods =
        [
            new("Assisted", "Potion A", 10, 0, assistedStats, []) { StepArtisan = true, OrdinaryXp = 10 },
            new("Steady", "Potion B", 10, 0, steadyStats, []) { StepArtisan = true, OrdinaryXp = 10 }
        ];
        var request = new ProductionPlanRequest(new("Potion A", 1) { SourceSkillId = "MelvorBase:Herblore" },
            Inventory(("A", 4), ("B", 4)), [], []) { Model = CalculationModel.NoPreservation };
        var route = ProductionChainCalculator.ForecastLevel(request, methods, 0, 40, 40)!;
        Equal(true, route.Steps.Select(step => (step.RecipeId, step.Actions)).SequenceEqual([("Assisted", 2L), ("Steady", 2L)]));
        Equal(1m, route.Steps[0].BrewingSupply!.AssistedTicks);
        Equal<TimeSpan?>(TimeSpan.FromMilliseconds(500), route.Plan.TotalDuration);
    }

    private static void HerbloreRankingPrefersCompletePreparationAndFiniteBrewing()
    {
        const string skill = "MelvorBase:Herblore";
        var a = Brew("First", "Missing", 2);
        var b = Brew("Second", "Vial", 2);
        ProductionTarget Target(string item) => new(item, 9) { SourceSkillId = skill, SourceRecipeId = item };
        var request = new ProductionPlanRequest(Target("First"), Inventory(("Vial", 20)), [a.Wrapper, b.Wrapper],
            [a.Definition, b.Definition]) { Model = CalculationModel.Expected };
        ProductionChainCalculator.RecipeCandidate[] candidates = [new(0, Target("First")), new(1, Target("Second"))];
        var route = ProductionChainCalculator.RankRecipes(request, candidates, default, candidates[0], allowSingleCompleteRoute: true)!;
        Equal("Second", route.Candidate.Target.SourceRecipeId);
        Equal(true, route.IsRecommended);
        Equal(1L, route.Estimate.BrewingSupply!.EstimatedChargesUsed);
        Equal(2m, route.Estimate.BrewingSupply!.AssistedTicks);
        var gpCandidates = candidates.Select(candidate => candidate with
        {
            Target = ProductionTarget.FromItemValue(candidate.Target.ItemId, 0, 90, 10, skill,
                candidate.Target.SourceRecipeId!)!
        }).ToArray();
        var gpRoute = ProductionChainCalculator.RankRecipes(request, gpCandidates, default, gpCandidates[0], allowSingleCompleteRoute: true)!;
        Equal("Second", gpRoute.Candidate.Target.SourceRecipeId);
        Equal(true, gpRoute.IsRecommended);
    }

    private static void HerbloreCatalystFinalDoseAndIndependentBatchTiming()
    {
        var (recipe, wrapper) = Recipe("Brew", "Potion", 6, [new("Vial", 1)]);
        var (kit, kitWrapper) = Recipe("Kit", "Kit", 1, [new("Potion", 12), new("SecondPotion", 6)]);
        var (second, secondWrapper) = Recipe("Second", "SecondPotion", 6, [new("Vial", 1)]);
        EffectiveArtisanRecipeSnapshot Assisted(EffectiveArtisanRecipeSnapshot source, string item) =>
            source with { Stats = source.Stats! with
            {
                RawDoubling = 1,
                Herblore = new(2, 10, 20, 30, 100),
                HerbloreSupply = new("PotionSupply", 1, 0, new(item, 5, 1), 1, 20),
                HerbloreCatalyst = new("Catalyst", 1, 0, 1, 1, 0, 40, 30)
            } };
        ProductionChainNode Plan(long quantity, ProductionTargetUnit unit = ProductionTargetUnit.Items, double chance = 1)
        {
            var effective = Assisted(wrapper, "Potion");
            return Budget(new ProductionTarget("Potion", quantity) { SourceRecipeId = recipe.RecipeId, Unit = unit },
                CalculationModel.Conservative, Inventory(("Vial", 20)), (recipe, effective with
                { Stats = effective.Stats! with { HerbloreCatalyst = effective.Stats.HerbloreCatalyst! with { TriggerChance = chance } } }));
        }

        Equal<long?>(1, Plan(12).CraftsRequired);
        Equal<TimeSpan?>(TimeSpan.FromMilliseconds(160), Plan(12).ProductionDuration);
        Equal<TimeSpan?>(TimeSpan.FromMilliseconds(450), Plan(18).ProductionDuration);
        Equal<TimeSpan?>(TimeSpan.FromMilliseconds(430), Plan(3, ProductionTargetUnit.CompletedCrafts, .1).ProductionDuration);
        var recursive = Budget(new("Kit", 1), CalculationModel.Conservative, Inventory(("Vial", 20)),
            (kit, kitWrapper), (recipe, Assisted(wrapper, "Potion")), (second, Assisted(secondWrapper, "SecondPotion")));
        Equal<long?>(2, Child(recursive, "SecondPotion").CraftsRequired);
    }

    private static void HerbloreOptimizerCreditsSequentialBrewingAndPreparationXp()
    {
        const string skill = "MelvorBase:Herblore";
        const string potionId = "Boost";
        const string catalystId = "Catalyst";
        var (boost, makeBoost) = Recipe("BoostRecipe", potionId, 2, [new("Vial", 1)]);
        var (finish, makeFinish) = Recipe("FinishRecipe", "Finish", 2, [new("Vial", 1)]);
        var option = new ProductionChainCalculator.SmithingStepSupply(potionId, 0, 0, 0)
            { BrewingPotion = new(4, 0), OrdinaryProduct = new(potionId, 2, 1) };
        var catalyst = new HerbloreCatalystOption(new(catalystId, 0, 0, 1, 1, 0, 0, 0), 0, 0);
        var profile = new SmithingOptimizationProfile([option], null)
            { Crafting = true, Herblore = true, Catalysts = [catalyst] };
        var brewStats = makeBoost.Stats! with { Herblore = new(10, 0, 0, 0, 100), SmithingOptimization = profile };
        var finishStats = makeFinish.Stats! with { Herblore = new(10, 0, 0, 0, 100_000), SmithingOptimization = profile };
        var target = new ProductionTarget(potionId, 20) { SourceSkillId = skill, SourceRecipeId = boost.RecipeId };
        var request = new ProductionPlanRequest(target, Inventory(("Vial", 50), (catalystId, 1)),
            [makeBoost with { EntityId = skill, Stats = brewStats }, makeFinish with { EntityId = skill, Stats = finishStats }],
            [boost with { SkillId = skill }, finish with { SkillId = skill }]) { Model = CalculationModel.Expected };
        var baseline = TimeSpan.FromSeconds(1);
        var plan = ProductionChainCalculator.Calculate(request).Expected;
        Equal(true, plan.TotalDuration < baseline);
        Equal(true, Child(plan, potionId).ShortageQuantity > 0);
        Equal<decimal?>(20, plan.RequiredQuantity);

        ProductionChainCalculator.LevelRecipe[] methods =
        [
            new(finish.RecipeId, "Finish", 10, 0, finishStats, []) { StepArtisan = true, OrdinaryXp = 10 },
            new(boost.RecipeId, potionId, 10, 0, brewStats, []) { StepArtisan = true, OrdinaryXp = 10 }
        ];
        var level = ProductionChainCalculator.ForecastLevel(request, methods, 0, 10, 100, finish.RecipeId)!;
        Equal(0L, level.Steps.Sum(step => step.Actions));
        Equal<TimeSpan?>(TimeSpan.FromMilliseconds(100), level.Plan.TotalDuration);
    }

    private static void HerblorePreparationAcquiresRabbitTraps()
    {
        var brew = Brew("Potion", "RabbitFur", 0);
        var snare = Recipe("BasicSnare", "BasicSnare", 1, [new("String", 1)]);
        var rabbit = new GatheringActivitySnapshot("BushlandRabbit", "RabbitFur", true, null, 5, null, null,
            new HuntingCycle(3920, (6720, 10848), (1, 4), .5, (6300, 9900), .52, 1, "BasicSnare")
            {
                IsDiscovered = true, RawSkipTrackingStepChance = .1, RawTrappingReattemptChance = .06,
                RawConsecutiveFailureBonus = .02, RawTrapPreservation = .05
            });
        var request = new ProductionPlanRequest(new("Potion", 40)
        {
            SourceSkillId = "MelvorBase:Herblore", SourceRecipeId = "Potion", Unit = ProductionTargetUnit.CompletedCrafts
        }, Inventory(("String", 100)), [brew.Wrapper, snare.Wrapper], [brew.Definition, snare.Definition], [rabbit]);
        var fur = Child(ProductionChainCalculator.Calculate(request).Expected, "RabbitFur");
        Equal(true, fur.TotalDuration > fur.ProductionDuration);
        Equal("BasicSnare", Child(fur, "BasicSnare").RecipeId);

        // The second source prices the same trap dependency from the same opening
        // stock. Comparing it must leave only the selected route's debits.
        var withAlternative = new ProductionPlanRequest(request.Target, request.Inventory,
            [brew.Wrapper, snare.Wrapper], [brew.Definition, snare.Definition],
            [rabbit, rabbit with { ActivityId = "ZEquivalentRabbitSource" }]);
        var compared = Child(ProductionChainCalculator.Calculate(withAlternative).Expected, "RabbitFur");
        Equal(fur.TotalDuration, compared.TotalDuration);
        var originalString = Child(Child(fur, "BasicSnare"), "String");
        var comparedString = Child(Child(compared, "BasicSnare"), "String");
        Equal(originalString.AvailableStock, comparedString.AvailableStock);
        Equal(originalString.InventoryUsed, comparedString.InventoryUsed);
    }

    private static void HerblorePreparationTimesCapturedDawnsteelBarRoute()
    {
        var brew = Brew("Potion", "DawnsteelBar", 0);
        var ore = new GatheringActivitySnapshot("DawnsteelOre", "DawnsteelBar", true, 1455, 1, 1, .16,
            new MiningCycle(.2286, 0, .03, 0)
            {
                RewardItemId = "DawnsteelBar",
                Rewards = new(37, [new("DawnsteelBar", GatheringRewardCadence.OnCompletion, 1, .025, 127)])
            }) { IsIncidental = true };
        var request = new ProductionPlanRequest(new("Potion", 144_560)
        {
            SourceSkillId = "MelvorBase:Herblore", SourceRecipeId = "Potion", Unit = ProductionTargetUnit.CompletedCrafts
        }, Inventory(), [brew.Wrapper], [brew.Definition], [ore]) { Model = CalculationModel.NoPreservation };
        var bar = Child(ProductionChainCalculator.Calculate(request).Expected, "DawnsteelBar");
        Equal<long?>(4_984_828, bar.Gathering?.CyclesRequired);
        Equal(true, bar.TotalDuration is { } time && Math.Abs(time.TotalDays - 266.913) < .01);
    }

    private static (ArtisanRecipeSnapshot Definition, EffectiveArtisanRecipeSnapshot Wrapper) Brew(string item, string ingredient, int supply)
    {
        var recipe = Recipe(item, item, 3, [new(ingredient, 1)]);
        return (recipe.Definition with { SkillId = "MelvorBase:Herblore" }, recipe.Wrapper with
        {
            EntityId = "MelvorBase:Herblore",
            Stats = recipe.Wrapper.Stats! with
            {
                Herblore = new(10, 50, 100, 100, 200),
                HerbloreSupply = new("Potion", supply / 2, .5, new(item, 2, 1), 0, 200)
            }
        });
    }
}
