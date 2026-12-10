// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using static MasterPlanner.Core.Tests.ProductionModelTests;
using Work = MasterPlanner.Core.FarmingHerbSchedule.Work;

namespace MasterPlanner.Core.Tests;

internal static partial class ProductionChainTests
{
    private static void FarmingHerbFoundationReplaysCapturedOxilymeLots()
    {
        var protectedLot = FarmingHerbSchedule.UndoubledLot(100, 0, .54, 28, 28, 27, 27);
        Equal(150, protectedLot);
        Equal(127, FarmingHerbSchedule.UndoubledLot(100, 0, .54, 28, 28, 12, 27));
        Equal(43, FarmingHerbSchedule.UndoubledLot(100, 0, 0, 28, 28, 0, 0));
        Equal<TimeSpan?>(TimeSpan.FromMilliseconds(19_872_000),
            FarmingHerbSchedule.GrowthDuration(21_600_000, 0, -.08, 1000d / 60));
        Equal(2, FarmingHerbSchedule.FullSeedCost(2, 0));
        var captured = new FarmingHerbSnapshot(
        [
            new("Herb1", false, "Oxilyme", protectedLot, TimeSpan.FromMilliseconds(118_266.66666666667)),
            new("Herb2", false, "Oxilyme", protectedLot, TimeSpan.FromMilliseconds(118_783.33333333333)),
            new("Herb3", false, "Oxilyme", protectedLot, TimeSpan.FromMilliseconds(119_400))
        ], []);
        var opening = new Dictionary<string, FarmingHerbSchedule.PatchUse>();
        var jobs = FarmingHerbSchedule.Assign(captured, "Oxilyme", 450, opening, default)!;
        Equal(3, jobs.Length);
        Equal(TimeSpan.FromMilliseconds(119_400), jobs.Max(job => job.Patch.Remaining));
        Equal<FarmingHerbSchedule.Assignment[]?>(null, FarmingHerbSchedule.Assign(captured, "Oxilyme", 451, opening, default));
        // Once mature, even a boosted lot is frozen. Future undoubled estimates do not revalue it.
        var ready = captured with { Patches = [new("Herb1", false, "Oxilyme", 175)] };
        Equal(175, FarmingHerbSchedule.Assign(ready, "Oxilyme", 175, opening, default)!.Single().Patch.HarvestQuantity);
    }

    private static void FarmingHerbFoundationUsesMatchingAndOccupiedPatchesTogether()
    {
        FarmingHerbPatch[] patches =
        [
            new("Herb1", false, "Oxilyme", 150, TimeSpan.Parse("03:56:15.8666666")) { CanHarvestToRelease = true },
            new("Herb2", false, "Oxilyme", 150, TimeSpan.Parse("03:56:16.6000000")) { CanHarvestToRelease = true },
            new("Herb3", false, "Nomel", 154, TimeSpan.Parse("03:01:05.4166666")) { CanHarvestToRelease = true }
        ];
        var growth = TimeSpan.Parse("05:31:12");
        var farm = new FarmingHerbSnapshot(patches, patches.Select(patch =>
            new FarmingHerbPlanting(patch.PatchId, "Oxilyme", "Seed", 2, 90, growth)).ToArray());
        var jobs = FarmingHerbSchedule.Assign(farm, "Oxilyme", 8366,
            new Dictionary<string, FarmingHerbSchedule.PatchUse>(), default)!;
        Equal(true, jobs.Select(job => job.PlantCount).SequenceEqual([30, 30, 30]));
        Equal(2, jobs.Count(job => job.TakeExisting));
        Equal("Nomel", jobs.Single(job => job.WaitForOpeningCrop).Patch.HerbId);
        Equal(154, jobs.Single(job => job.WaitForOpeningCrop).Patch.HarvestQuantity);
        Equal(true, FarmingHerbSchedule.BankFundedPlantings(jobs, new() { ["Seed"] = 6 }).SequenceEqual([1, 1, 1]));
        Equal(TimeSpan.Parse("7.01:32:16.6000000"), jobs.Max(job => job.FirstRelease + growth * job.PlantCount));
    }

    private static void FarmingHerbIntegrationSchedulesExpertShortagesAboveTheOldLimit()
    {
        var patches = new[] { new FarmingHerbPatch("A", true), new FarmingHerbPatch("B", true), new FarmingHerbPatch("C", true) };
        var farm = new FarmingHerbSnapshot(patches, patches.Select(patch =>
            new FarmingHerbPlanting(patch.PatchId, "Penril", "Seed", 2, 150, TimeSpan.FromHours(2))
                { CompostItemId = "Compost" }).ToArray());
        var request = FarmTestRequest(farm, Inventory(("Seed", 60_000), ("Compost", 75)),
            FarmTestBrew([new("Penril", 3_795_983)]), []);
        var result = ProductionChainCalculator.Calculate(request).Expected;
        var herb = Child(result, "Penril");
        Equal(new FarmingHerbEstimate(25_307, 25_307), herb.FarmingHerbs);
        Equal<decimal?>(50_614, Child(herb, "Seed").RequiredQuantity);
        Equal<decimal?>(25_232, Child(herb, "Compost").ShortageQuantity);
        Equal<TimeSpan?>(TimeSpan.FromHours(16_872), herb.ScheduledPreparation);
        Equal("Known total", ProductionPlanLabels.SummarizeTimings(result).TotalHeading);
    }

    private static void FarmingHerbFoundationWateringAndCoalmpostUseNativeModifiers()
    {
        Equal(77, FarmingHerbSchedule.UndoubledLot(100, 0, .09, 34, 34, 12, 27));
        Equal(93, FarmingHerbSchedule.UndoubledLot(100, 0, .09, 34, 34, 12 + 15, 27));
        Equal(136, FarmingHerbSchedule.UndoubledLot(100, 0, .09 + .50, 34, 34, 12 + 15, 27));
        Equal<TimeSpan?>(TimeSpan.Parse("06:26:24"), FarmingHerbSchedule.GrowthDuration(25_200_000, 0, -.08, 1000d / 60));
        Equal<TimeSpan?>(TimeSpan.Parse("09:56:24"), FarmingHerbSchedule.GrowthDuration(25_200_000, 0, -.08 + .50, 1000d / 60));
    }

    private static void FarmingHerbIntegrationBudgetsMixedCompostAndSharesStock()
    {
        var farm = new FarmingHerbSnapshot(
            [new("A", false, "Herb", 175), new("B", true)],
            [new("A", "Herb", "Seed", 2, 130, TimeSpan.FromHours(2)) { CompostItemId = "Super", Watered = true },
             new("B", "Herb", "Seed", 2, 120, TimeSpan.FromHours(3)) { CompostItemId = "Coalmpost", Watered = true },
             new("A", "Other", "OtherSeed", 2, 130, TimeSpan.FromHours(2)) { CompostItemId = "Super", Watered = true }]);
        var brew = FarmTestBrew([new("Herb", 425), new("Other", 100)]);
        var request = FarmTestRequest(farm, Inventory(("Seed", 4), ("OtherSeed", 2), ("Super", 1), ("Coalmpost", 1)), brew, []);
        var result = ProductionChainCalculator.Calculate(request).Expected;
        var first = Child(result, "Herb");
        Equal(new FarmingHerbEstimate(3, 2), first.FarmingHerbs);
        Equal<decimal?>(425, first.Outputs!.Single().Quantity);
        Equal<decimal?>(1, Child(first, "Super").InventoryUsed);
        Equal<decimal?>(1, Child(first, "Coalmpost").InventoryUsed);
        var second = Child(Child(result, "Other"), "Super");
        Equal<decimal?>(0, second.InventoryUsed);
        Equal<decimal?>(1, second.RequiredQuantity);
        Equal<decimal?>(1, second.ShortageQuantity);
        var timing = ProductionPlanLabels.SummarizeTimings(result);
        Equal("Known total", timing.TotalHeading);
        Equal(true, timing.TotalTooltip!.Contains("time to obtain missing compost"));
        Equal(false, timing.TotalTooltip!.Contains("time to obtain missing seeds"));
        Equal<TimeSpan?>(TimeSpan.FromHours(4), timing.Preparation);
        var covered = FarmTestRequest(farm, Inventory(("Seed", 4), ("OtherSeed", 2), ("Super", 2), ("Coalmpost", 1)), brew, []);
        Equal(false, ProductionChainCalculator.CaptureInputs(request).SequenceEqual(ProductionChainCalculator.CaptureInputs(covered)));
        Equal("Total", ProductionPlanLabels.SummarizeTimings(ProductionChainCalculator.Calculate(covered).Expected).TotalHeading);
    }

    private static void FarmingHerbFoundationSchedulesConcurrentGrowthAndSeedDependencies()
    {
        var seeds = new Work(TimeSpan.FromHours(3), false, []);
        var unrelated = new Work(TimeSpan.FromHours(5), false, []);
        var openedGrowth = new Work(TimeSpan.FromHours(6), true, []);
        var newGrowth = new Work(TimeSpan.FromHours(6), true, [seeds]);
        var secondPlant = new Work(TimeSpan.FromHours(2), true, [openedGrowth, seeds]);
        var craft = new Work(TimeSpan.FromHours(2), false, [unrelated, newGrowth, openedGrowth, secondPlant, seeds]);
        Equal<TimeSpan?>(TimeSpan.FromHours(11), FarmingHerbSchedule.Finish(craft, default));
    }

    private static void FarmingHerbFoundationAllocatesMixedHerbsWithoutClearingUnrelatedCrops()
    {
        var firstHarvest = new Work(TimeSpan.FromHours(6), true, []);
        var used = new Dictionary<string, FarmingHerbSchedule.PatchUse> { ["First"] = new(firstHarvest, firstHarvest.Duration) };
        var farm = new FarmingHerbSnapshot([new("First", false, "A", 100), new("Second", true), new("Third", false, "Unrelated", 100)],
            [new("First", "B", "SeedB", 2, 100, TimeSpan.FromHours(3)),
             new("Second", "B", "SeedB", 2, 100, TimeSpan.FromHours(3)),
             new("Third", "B", "SeedB", 2, 100, TimeSpan.FromHours(3))]);
        var two = FarmingHerbSchedule.Assign(farm, "B", 200, used, default)!;
        Equal("Second", two.Single().Patch.PatchId);
        Equal(2, two.Single().PlantCount);
        var four = FarmingHerbSchedule.Assign(farm, "B", 400, used, default)!;
        Equal(2, four.Length);
        Equal(firstHarvest, four.Single(job => job.Patch.PatchId == "First").Previous?.Harvest);
        var seedStock = new Dictionary<string, decimal> { ["SeedB"] = 3 };
        Equal(1, FarmingHerbSchedule.BankFundedPlantings(four, seedStock).Sum());
        Equal(1m, seedStock["SeedB"]);
    }

    private static void FarmingHerbIntegrationGrowsWithBankedSeedsDuringRemainingPreparation()
    {
        var farm = new FarmingHerbSnapshot([new("First", true)],
            [new("First", "Herb", "Seed", 2, 100, TimeSpan.FromHours(2))]);
        var brew = FarmTestBrew([new("Herb", 150), new("Other", 1)]);
        var seed = Recipe("CollectSeed", "Seed", 2, [new("SeedInput", 1)], interval: 3_600_000);
        var other = Recipe("PrepareOther", "Other", 1, [], interval: 10_800_000);
        var request = FarmTestRequest(farm, Inventory(("Seed", 2), ("SeedInput", 1)), brew, [seed, other]);
        var result = ProductionChainCalculator.Calculate(request).Expected;
        var herb = Child(result, "Herb");
        Equal(new FarmingHerbEstimate(2, 2), herb.FarmingHerbs);
        Equal<decimal?>(4, Child(herb, "Seed").RequiredQuantity);
        Equal<decimal?>(2, Child(herb, "Seed").InventoryUsed);
        Equal("CollectSeed", Child(herb, "Seed").RecipeId);
        Equal<TimeSpan?>(TimeSpan.FromHours(4), result.PreparationDuration);
        Equal<TimeSpan?>(TimeSpan.FromHours(4) + TimeSpan.FromSeconds(4), result.TotalDuration);
        Equal(false, herb.HasConfidenceFallback);
        var dependencies = ProductionChainCalculator.CollectDependencies(request, [], [], [])!;
        Equal(true, dependencies.Items.IsSupersetOf(["Herb", "Seed", "SeedInput"]));
        var next = FarmTestRequest(farm, Inventory(("Seed", 1), ("SeedInput", 2)), brew, [seed, other]);
        Equal(false, ProductionChainCalculator.CaptureInputs(request).SequenceEqual(ProductionChainCalculator.CaptureInputs(next)));
    }

    private static void FarmingHerbIntegrationSharesSurplusAcrossRecursiveIngredients()
    {
        var farm = new FarmingHerbSnapshot([new("First", false, "A", 100, TimeSpan.FromHours(2)), new("Unrelated", false, "C", 100)],
            [new("First", "B", "SeedB", 2, 100, TimeSpan.FromHours(3)),
             new("Unrelated", "B", "SeedB", 2, 100, TimeSpan.FromHours(3))]);
        var brew = FarmTestBrew([new("Part", 1), new("A", 40), new("B", 1)]);
        var part = Recipe("DistillPart", "Part", 1, [new("A", 60)], interval: 3_600_000);
        var result = ProductionChainCalculator.Calculate(FarmTestRequest(farm, Inventory(("SeedB", 2)), brew, [part])).Expected;
        Equal(new FarmingHerbEstimate(1, 0), Child(Child(result, "Part"), "A").FarmingHerbs);
        Equal(40m, Child(result, "A").ProjectedSurplusUsed);
        Equal(new FarmingHerbEstimate(1, 1), Child(result, "B").FarmingHerbs);
        Equal<TimeSpan?>(TimeSpan.FromHours(5), result.PreparationDuration);
    }

    private static void FarmingHerbIntegrationRanksAlternativesAndRollsBackSeedStock()
    {
        var farm = new FarmingHerbSnapshot([new("First", false, "A", 100), new("Second", true)],
            [new("First", "A", "Seed", 2, 100, TimeSpan.FromHours(2)),
             new("Second", "A", "Seed", 2, 100, TimeSpan.FromHours(2))]);
        var brew = FarmTestBrew([new("A", 120), new("Seed", 2)]);
        var direct = new GatheringActivitySnapshot("Forage", "A", true, 30_000, 1, 1, 0, new WoodcuttingCycle(1, 0, 0, 0));
        var result = ProductionChainCalculator.Calculate(FarmTestRequest(farm, Inventory(("Seed", 2)), brew, [],
            sources: [direct])).Expected;
        var mixed = Child(result, "A").Ingredients!;
        Equal(new FarmingHerbEstimate(1, 0), mixed[0].FarmingHerbs);
        Equal<decimal?>(100, mixed[0].RequiredQuantity);
        Equal<decimal?>(20, mixed[1].RequiredQuantity);
        Equal("Forage", mixed[1].Gathering?.ActivityId);
        Equal<decimal?>(2, Child(result, "Seed").InventoryUsed);
        Equal<TimeSpan?>(TimeSpan.FromMinutes(10), result.PreparationDuration);
    }

    private static void FarmingHerbIntegrationPreservesPartialAndUnavailableSeedRoutes()
    {
        var farm = new FarmingHerbSnapshot([new("First", true)],
            [new("First", "Herb", "Seed", 2, 100, TimeSpan.FromHours(2))]);
        var brew = FarmTestBrew([new("Herb", 20)]);
        var partial = ProductionChainCalculator.Calculate(FarmTestRequest(farm, Inventory(), brew, [],
            untimed: new Dictionary<string, string> { ["Seed"] = "Combat" })).Expected;
        Equal("Combat", Child(Child(partial, "Herb"), "Seed").UntimedAcquisitionSource);
        Equal(true, Child(partial, "Herb").HasConfidenceFallback);
        Equal<TimeSpan?>(null, partial.TotalDuration);
        var timing = ProductionPlanLabels.SummarizeTimings(partial);
        Equal("Known total", timing.TotalHeading);
        Equal<TimeSpan?>(TimeSpan.FromHours(2) + TimeSpan.FromSeconds(4), timing.Total);

        var locked = new GatheringActivitySnapshot("Locked", "Seed", false, 500, 1, 1, 0, new WoodcuttingCycle(1, 0, 0, 0));
        var unavailable = ProductionChainCalculator.Calculate(FarmTestRequest(farm, Inventory(), brew, [], sources: [locked])).Expected;
        Equal(new FarmingHerbEstimate(1, 1), Child(unavailable, "Herb").FarmingHerbs);
        Equal(true, Child(Child(unavailable, "Herb"), "Seed").IsLocked);
        Equal<TimeSpan?>(TimeSpan.FromHours(2) + TimeSpan.FromSeconds(1), unavailable.ScheduledPreparation);
        Equal<TimeSpan?>(null, unavailable.TotalDuration);
        var cycle = Recipe("CircularSeed", "Seed", 2, [new("Herb", 1)]);
        var circular = ProductionChainCalculator.Calculate(FarmTestRequest(farm, Inventory(), brew, [cycle])).Expected;
        Equal<decimal?>(2, Child(Child(circular, "Herb"), "Seed").UnresolvedQuantity);
        Equal<TimeSpan?>(null, circular.TotalDuration);
        var direct = locked with { ActivityId = "Direct herb source", ItemId = "Herb", IsAvailable = true };
        var alternative = ProductionChainCalculator.Calculate(FarmTestRequest(farm, Inventory(), brew, [],
            sources: [direct])).Expected;
        Equal("Direct herb source", Child(alternative, "Herb").Gathering?.ActivityId);
        var requirement = new RecipeRequirement("Farming level 50", false, false, "MelvorBase:Farming");
        var belowLevel = farm with
        {
            Plantings = [],
            UnmetPlantingRequirements = new Dictionary<string, IReadOnlyList<RecipeRequirement>> { ["Herb"] = [requirement] }
        };
        var lockedHerb = ProductionChainCalculator.Calculate(FarmTestRequest(belowLevel, Inventory(), brew, [])).Expected;
        Equal(requirement, Child(lockedHerb, "Herb").Prerequisites.Single());
    }

    private static void FarmingHerbIntegrationSharesShopLimitsAndWallet()
    {
        const string gp = "MelvorBase:GoldPieces";
        var farm = new FarmingHerbSnapshot([new("First", true), new("Second", true)],
            [new("First", "Herb", "Seed", 2, 100, TimeSpan.FromHours(2)),
             new("Second", "OtherHerb", "Seed", 2, 100, TimeSpan.FromHours(2))]);
        var brew = FarmTestBrew([new("Herb", 20), new("OtherHerb", 20)]);
        var wallet = new ProductionInventory(Inventory().Bank, new Dictionary<string, long> { [gp] = 300 });
        var listing = new ShopPurchaseSnapshot("SeedShop", "Seed", null, [new("Seed", 1)], [], [new(gp, 100)], true, 4);
        var result = ProductionChainCalculator.Calculate(FarmTestRequest(farm, wallet, brew, [], shops: [listing])).Expected;
        var first = Child(Child(Child(result, "Herb"), "Seed"), gp);
        var second = Child(Child(Child(result, "OtherHerb"), "Seed"), gp);
        Equal<decimal?>(200, first.InventoryUsed);
        Equal<decimal?>(100, second.InventoryUsed);
        Equal<decimal?>(100, second.ShortageQuantity);
        Equal(true, second.IsGoldFundingShortage);
        Equal("Known total", ProductionPlanLabels.SummarizeTimings(result).TotalHeading);
        var limited = ProductionChainCalculator.Calculate(FarmTestRequest(farm, wallet, brew, [],
            shops: [listing with { RemainingPurchases = 3 }])).Expected;
        Equal(new FarmingHerbEstimate(1, 1), Child(limited, "OtherHerb").FarmingHerbs);
        Equal<decimal?>(2, Child(Child(limited, "OtherHerb"), "Seed").UnresolvedQuantity);
    }

    private static void FarmingHerbIntegrationReconstructsPenrilSourweedAndOxilyme()
    {
        const string oxilyme = "MelvorBase:OxilymeHerb";
        const string penril = "MelvorBase:PenrilHerb";
        const string sourweed = "MelvorBase:SourweedHerb";
        FarmingHerbPatch[] patches =
        [
            new("Herb1", false, oxilyme, 150) { CanHarvestToRelease = true },
            new("Herb2", false, oxilyme, 150, TimeSpan.FromHours(1)) { CanHarvestToRelease = true },
            new("Herb3", false)
        ];
        var options = patches.SelectMany(patch => new[]
        {
            new FarmingHerbPlanting(patch.PatchId, oxilyme, oxilyme + "Seed", 2, 90, TimeSpan.FromHours(5.52)),
            new FarmingHerbPlanting(patch.PatchId, penril, penril + "Seed", 2, 90, TimeSpan.FromHours(1.84)),
            new FarmingHerbPlanting(patch.PatchId, sourweed, sourweed + "Seed", 2, 90, TimeSpan.FromHours(2.76))
        }).ToArray();
        var farm = new FarmingHerbSnapshot(patches, options);
        var ox = Harvest(oxilyme, 18_715, 6, .02884m);
        var seed = Child(ox, oxilyme + "Seed");
        Equal(new FarmingHerbEstimate(207, 205), ox.FarmingHerbs);
        Equal<decimal?>(18_750, ox.Outputs!.Single().Quantity);
        Equal<decimal?>(410, seed.RequiredQuantity);
        Equal<decimal?>(6, seed.InventoryUsed);
        Equal<decimal?>(404, seed.ShortageQuantity);
        Equal("Herbalist", seed.Gathering?.ActivityId);
        Equal<long?>(14_009, seed.Gathering?.CyclesRequired);
        var seedTicks = (long)decimal.Ceiling(404m * 2_850 * TimeSpan.TicksPerMillisecond / .02884m);
        Equal<TimeSpan?>(TimeSpan.FromTicks(seedTicks), seed.TotalDuration);
        var previousPolicy = farm with { Patches = patches.Select(patch => patch with { CanHarvestToRelease = false }).ToArray() };
        Equal(Harvest(oxilyme, 18_715, 6, .02884m, previousPolicy).TotalDuration, ox.TotalDuration);

        foreach (var (herb, shortage, owned) in new[] { (penril, 8_514, 0), (sourweed, 12_822, 8) })
        {
            var planned = Harvest(herb, shortage, owned, .05m);
            var count = (int)Math.Ceiling(shortage / 90d);
            Equal(new FarmingHerbEstimate(count, count) { OpeningCropsToHarvest = 2 }, planned.FarmingHerbs);
            Equal<decimal?>(count * 2 - owned, Child(planned, herb + "Seed").ShortageQuantity);
            Equal("Herbalist", Child(planned, herb + "Seed").Gathering?.ActivityId);
            Equal(true, planned.TotalDuration > patches[1].Remaining);
            Equal<FarmingHerbEstimate?>(null, Harvest(herb, shortage, owned, .05m, previousPolicy).FarmingHerbs);
        }

        var mixed = ProductionChainCalculator.Calculate(FarmTestRequest(farm, Inventory((penril + "Seed", 2)),
            FarmTestBrew([new(penril, 20), new(oxilyme, 150)]), [])).Expected;
        Equal(new FarmingHerbEstimate(1, 1) { OpeningCropsToHarvest = 1 }, Child(mixed, penril).FarmingHerbs);
        Equal(150m, Child(mixed, oxilyme).ProjectedSurplusUsed);
        Equal<FarmingHerbEstimate?>(null, Child(mixed, oxilyme).FarmingHerbs);

        ProductionChainNode Harvest(string herb, int shortage, int owned, decimal rate, FarmingHerbSnapshot? snapshot = null)
        {
            var gathering = new GatheringActivitySnapshot("Herbalist", herb + "Seed", true, null, null, null, null,
                new ThievingCycle(1, 2_850, 0, 0, 1, 0, null, false, "Market", null, null)
                { ItemYield = new(rate, 0) });
            var result = ProductionChainCalculator.Calculate(FarmTestRequest(snapshot ?? farm, Inventory((herb + "Seed", owned)),
                FarmTestBrew([new(herb, shortage)]), [], sources: [gathering])).Expected;
            return Child(result, herb);
        }
    }

    private static void FarmingHerbIntegrationPlansLockedPlantingsConditionally()
    {
        foreach (var (name, level, hours) in new[] { ("Sporlyle", 65, 7), ("Larx", 75, 8), ("Barrentoe", 90, 9) })
        {
            var herb = "MelvorBase:" + name + "Herb";
            var seed = herb + "Seed";
            var gate = new RecipeRequirement($"Farming level {level}", false, false, "MelvorBase:Farming")
                { ConjunctiveMinimumLevel = level };
            var farm = new FarmingHerbSnapshot([new("A", true), new("B", true)],
                [new("A", herb, seed, 2, 100, TimeSpan.FromHours(hours)), new("B", herb, seed, 2, 100, TimeSpan.FromHours(hours))])
            {
                UnmetPlantingRequirements = new Dictionary<string, IReadOnlyList<RecipeRequirement>> { [herb] = [gate] }
            };
            var brew = FarmTestBrew([new(herb, 250)]);
            var forecast = ProductionChainCalculator.Calculate(FarmTestRequest(farm, Inventory((seed, 6)), brew, [])).Expected;
            var crop = Child(forecast, herb);
            Equal(new FarmingHerbEstimate(3, 3), crop.FarmingHerbs);
            Equal<decimal?>(6, Child(crop, seed).RequiredQuantity);
            Equal(true, crop.IsLocked);
            Equal(gate, crop.Prerequisites.Single());
            Equal<TimeSpan?>(TimeSpan.FromHours(2 * hours), crop.TotalDuration);
            Equal<TimeSpan?>(null, crop.UnlockDuration);
            Equal(true, ProductionPlanLabels.SummarizeTimings(forecast).TotalTooltip!.Contains("time to meet unlock requirements"));

            var missing = ProductionChainCalculator.Calculate(FarmTestRequest(farm, Inventory(), brew, [])).Expected;
            Equal<decimal?>(6, Child(Child(missing, herb), seed).UnresolvedQuantity);
            Equal("Known total", ProductionPlanLabels.SummarizeTimings(missing).TotalHeading);

            var source = new GatheringActivitySnapshot("Accessible", herb, true, 1, 1, 1, 0, new WoodcuttingCycle(1, 0, 0, 0));
            var preferred = ProductionChainCalculator.Calculate(FarmTestRequest(farm, Inventory((seed, 6)), brew, [], sources: [source])).Expected;
            Equal("Accessible", Child(preferred, herb).Gathering?.ActivityId);
        }
    }

    private static void FarmingHerbIntegrationRetainsSeedNeedsForAllEightNativeDefinitions()
    {
        var names = new[] { "Penril", "Sourweed", "Mantalyme", "Nomel", "Oxilyme", "Sporlyle", "Larx", "Barrentoe" };
        for (var index = 0; index < names.Length; index++)
        {
            var herb = "MelvorBase:" + names[index] + "Herb";
            var seed = herb + "Seed";
            var growth = TimeSpan.FromHours(index + 2);
            var farm = new FarmingHerbSnapshot([new("Herb1", true)], [new("Herb1", herb, seed, 2, 100, growth)]);
            var brew = FarmTestBrew([new(herb, 250)]);
            var result = ProductionChainCalculator.Calculate(FarmTestRequest(farm, Inventory((seed, 2)), brew, [])).Expected;
            var crop = Child(result, herb);
            Equal(new FarmingHerbEstimate(3, 3), crop.FarmingHerbs);
            Equal<decimal?>(6, Child(crop, seed).RequiredQuantity);
            Equal<decimal?>(4, Child(crop, seed).UnresolvedQuantity);
            Equal<TimeSpan?>(3 * growth, crop.ScheduledPreparation);
            Equal("Known total", ProductionPlanLabels.SummarizeTimings(result).TotalHeading);
            Equal(true, ProductionPlanLabels.SummarizeTimings(result).TotalTooltip!.Contains("time to obtain missing seeds"));
        }
    }

    private static (ArtisanRecipeSnapshot Definition, EffectiveArtisanRecipeSnapshot Wrapper) FarmTestBrew(
        IReadOnlyList<RecipeItemIngredient> ingredients)
    {
        var brew = Recipe("Brew", "Potion", 1, ingredients);
        return (brew.Definition with { SkillId = "MelvorBase:Herblore" }, brew.Wrapper with
        {
            EntityId = "MelvorBase:Herblore",
            Stats = brew.Wrapper.Stats! with { Herblore = new(10, 1_000, 1_000, 1_000, 1_000) }
        });
    }

    private static ProductionPlanRequest FarmTestRequest(FarmingHerbSnapshot farm, ProductionInventory inventory,
        (ArtisanRecipeSnapshot Definition, EffectiveArtisanRecipeSnapshot Wrapper) brew,
        (ArtisanRecipeSnapshot Definition, EffectiveArtisanRecipeSnapshot Wrapper)[] preparation,
        GatheringActivitySnapshot[]? sources = null, IReadOnlyDictionary<string, string>? untimed = null,
        ShopPurchaseSnapshot[]? shops = null) =>
        new(new("Potion", 1) { SourceSkillId = "MelvorBase:Herblore", SourceRecipeId = brew.Definition.RecipeId }, inventory,
            preparation.Select(recipe => recipe.Wrapper).Append(brew.Wrapper),
            preparation.Select(recipe => recipe.Definition).Append(brew.Definition), sources,
            farm.Plantings.Select(option => option.HerbId).Concat(farm.UnmetPlantingRequirements?.Keys ?? [])
                .Distinct().ToDictionary(id => id, _ => "Farming"),
            shopPurchases: shops, accessibleUntimedSources: untimed)
        {
            FarmingHerbs = farm,
            Model = CalculationModel.Expected
        };
}
