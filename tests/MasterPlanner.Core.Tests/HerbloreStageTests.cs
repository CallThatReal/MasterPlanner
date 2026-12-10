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
