// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;

using MasterPlanner.Core;

namespace MasterPlanner.Core.Tests;

internal static class ProductionModelTests
{
    internal static readonly (string Name, Action Run)[] Cases =
    [
        (nameof(EquipmentSourceOptionsHandleUnselectedAndManualSelection), EquipmentSourceOptionsHandleUnselectedAndManualSelection),
        (nameof(TargetSupportsZeroAndLongQuantities), TargetSupportsZeroAndLongQuantities),
        (nameof(TargetRejectsInvalidInputs), TargetRejectsInvalidInputs),
        (nameof(BankOccupancyIncludesPlaceholdersWithoutCountingThemAsStock), BankOccupancyIncludesPlaceholdersWithoutCountingThemAsStock),
        (nameof(InventoryDistinguishesUnknownFromZero), InventoryDistinguishesUnknownFromZero),
        (nameof(RecipeInputsRetainRawCostsProductsAndModifiers), RecipeInputsRetainRawCostsProductsAndModifiers),
        (nameof(RecipeInputsDistinguishUnavailableFromEmpty), RecipeInputsDistinguishUnavailableFromEmpty),
        (nameof(PrerequisiteRecognizesNativeInlineIcons), PrerequisiteRecognizesNativeInlineIcons),
        (nameof(PrerequisitesConsolidateOnlyConjunctiveMinimumLevels), PrerequisitesConsolidateOnlyConjunctiveMinimumLevels),
        (nameof(PrerequisitesDeduplicateSingletonsWithoutUsingTheirText), PrerequisitesDeduplicateSingletonsWithoutUsingTheirText),
        (nameof(PrerequisitesDeduplicateEquivalentWholeOrClauses), PrerequisitesDeduplicateEquivalentWholeOrClauses),
        (nameof(PrerequisitesPreserveOverlappingOrClausesAndSuppressLeadingOr), PrerequisitesPreserveOverlappingOrClausesAndSuppressLeadingOr),
        (nameof(PlannerLabelsRoundDisplayedDurationUp), PlannerLabelsRoundDisplayedDurationUp),
        (nameof(AgilityTicketConfidenceStaysInMaterialTooltip), AgilityTicketConfidenceStaysInMaterialTooltip),
        (nameof(AgilityTechniqueTooltipSeparatesRecommendationAndEstimate), AgilityTechniqueTooltipSeparatesRecommendationAndEstimate),
        (nameof(AgilitySuggestedRoutePreservesCountsTimeAndRisk), AgilitySuggestedRoutePreservesCountsTimeAndRisk),
        (nameof(WoodcuttingTooltipsDescribeCompletionEstimates), WoodcuttingTooltipsDescribeCompletionEstimates),
        (nameof(RequiredMaterialsTooltipKeepsOnlyApplicableNotes), RequiredMaterialsTooltipKeepsOnlyApplicableNotes),
        (nameof(PlannerVisibleGapsKeepActionableLimitations), PlannerVisibleGapsKeepActionableLimitations),
        (nameof(MaterialDividersStayPixelAlignedAcrossLayoutChanges), MaterialDividersStayPixelAlignedAcrossLayoutChanges),
        (nameof(FiremakingLevelPresentationCapsBankedFill), FiremakingLevelPresentationCapsBankedFill),
        (nameof(LevelPlannerPreferencesAndSharedRouteRowsRetainChoices), LevelPlannerPreferencesAndSharedRouteRowsRetainChoices),
        (nameof(FishingLevelInFlightUsesCapturedProgress), FishingLevelInFlightUsesCapturedProgress),
        (nameof(FishingLevelCaptureIgnoresOrdinaryBaitDebits), FishingLevelCaptureIgnoresOrdinaryBaitDebits),
        (nameof(LevelCaptureFreezesDrainingDosesAndDistinguishesCacheInputs), LevelCaptureFreezesDrainingDosesAndDistinguishesCacheInputs),
        (nameof(ProductionTimingTooltipsCoverCompletePartialAndUnavailablePlans), ProductionTimingTooltipsCoverCompletePartialAndUnavailablePlans),
        (nameof(ProductionTimingTooltipWrapPreservesWordingAndParagraphs), ProductionTimingTooltipWrapPreservesWordingAndParagraphs),
        (nameof(AgilityTrapCapNoteUsesNativePercentage), AgilityTrapCapNoteUsesNativePercentage),
        (nameof(PlannerLabelsKeepOnlyDistinctAcquisitionInformation), PlannerLabelsKeepOnlyDistinctAcquisitionInformation),
        (nameof(MasteryCompletionKeepsOneMessageUntilClose), MasteryCompletionKeepsOneMessageUntilClose),
        (nameof(MasteryCompletionDisplaysActualProgress), MasteryCompletionDisplaysActualProgress),
        (nameof(HerbloreManualRecipeSelectionSurvivesReopeningAndReordering), HerbloreManualRecipeSelectionSurvivesReopeningAndReordering),
        (nameof(FiremakingManualRecipeSelectionCanReturnToRecommendation), FiremakingManualRecipeSelectionCanReturnToRecommendation),
        (nameof(WoodcuttingManualChoicesSurviveReopeningWithRecommendedDefault), WoodcuttingManualChoicesSurviveReopeningWithRecommendedDefault),
        (nameof(EquipmentMasteryRefreshReplacesAcquisitionWithOwnedStatusAndNativeCompletion), EquipmentMasteryRefreshReplacesAcquisitionWithOwnedStatusAndNativeCompletion),
        (nameof(EquipmentMasteryBankMessagesStayStableAcrossRefreshesUntilClose), EquipmentMasteryBankMessagesStayStableAcrossRefreshesUntilClose),
        (nameof(EquipmentMasteryStageOnePlanEligibilityExcludesUnsupportedObjectives), EquipmentMasteryStageOnePlanEligibilityExcludesUnsupportedObjectives),
        (nameof(EquipmentLootUsesBaseGatesAndWeightedEntries), EquipmentLootUsesBaseGatesAndWeightedEntries),
        (nameof(EquipmentLootSelectsComparableSourcesAndAccountsForChestStock), EquipmentLootSelectsComparableSourcesAndAccountsForChestStock),
        (nameof(EquipmentLootReconcilesStageFourObjectiveCoverage), EquipmentLootReconcilesStageFourObjectiveCoverage),
        (nameof(EquipmentStageTwoEligibilityKeepsExactItemScope), EquipmentStageTwoEligibilityKeepsExactItemScope),
        (nameof(EquipmentMixedSourcesRespectRankingAndRememberManualRoutes), EquipmentMixedSourcesRespectRankingAndRememberManualRoutes),
        (nameof(EquipmentMixedSourceViewClearsPreviousContentBeforeRendering), EquipmentMixedSourceViewClearsPreviousContentBeforeRendering),
        (nameof(EquipmentUpgradeEligibilityCoversOnlyVerifiedEquipmentAndToolbeltItems), EquipmentUpgradeEligibilityCoversOnlyVerifiedEquipmentAndToolbeltItems),
        (nameof(EquipmentUpgradeSourceSelectionsPersistIndependently), EquipmentUpgradeSourceSelectionsPersistIndependently),
        (nameof(EquipmentUpgradeToolbeltOwnershipAndEquippedStateDoNotCompleteTheTask), EquipmentUpgradeToolbeltOwnershipAndEquippedStateDoNotCompleteTheTask),
        (nameof(EquipmentUpgradeLabelsShowOnlyApplicableDisclosures), EquipmentUpgradeLabelsShowOnlyApplicableDisclosures),
        (nameof(EquipmentChestAccessWordingPreservesNativeClauses), EquipmentChestAccessWordingPreservesNativeClauses),
        (nameof(NestedConsumablesRetainStatusAndMeaningfulStockBreakdowns), NestedConsumablesRetainStatusAndMeaningfulStockBreakdowns),
        (nameof(EquipmentUpgradeDropOddsPairPercentageWithEquivalentOdds), EquipmentUpgradeDropOddsPairPercentageWithEquivalentOdds),
        (nameof(ThievingEquipmentStageOddsUseSuccessfulActionsAndAttempts), ThievingEquipmentStageOddsUseSuccessfulActionsAndAttempts),
        (nameof(EstimatesKeepExpectedAndConservativeDataSeparate), EstimatesKeepExpectedAndConservativeDataSeparate),
        (nameof(SingleRecipeCopperArrowsUsesEffectiveStats), SingleRecipeCopperArrowsUsesEffectiveStats),
        (nameof(SingleRecipeCopperArrowtipsRoundsUpCrafts), SingleRecipeCopperArrowtipsRoundsUpCrafts),
        (nameof(SingleRecipeCopperBarCannotSkipItsOnlyStep), SingleRecipeCopperBarCannotSkipItsOnlyStep),
        (nameof(SingleRecipeArrowShaftAndHeadlessArrowsUseWholeCrafts), SingleRecipeArrowShaftAndHeadlessArrowsUseWholeCrafts),
        (nameof(SingleRecipePreservesFractionalConsumptionAndRoundsShortages), SingleRecipePreservesFractionalConsumptionAndRoundsShortages),
        (nameof(SingleRecipeHighPreservationStillRequiresStartingStock), SingleRecipeHighPreservationStillRequiresStartingStock),
        (nameof(SingleRecipeExcludesRandomProductsConservatively), SingleRecipeExcludesRandomProductsConservatively),
        (nameof(SingleRecipeCanSkipAtMostOneStep), SingleRecipeCanSkipAtMostOneStep),
        (nameof(SingleRecipeKeepsUnknownInputsSeparateFromZero), SingleRecipeKeepsUnknownInputsSeparateFromZero),
        (nameof(SingleRecipeZeroTargetRequiresNoData), SingleRecipeZeroTargetRequiresNoData),
        (nameof(SingleRecipeReportsOutOfRangeEstimates), SingleRecipeReportsOutOfRangeEstimates),
        (nameof(CookingSeparatesMissingFailurePreservationAndGuaranteedSuccess), CookingSeparatesMissingFailurePreservationAndGuaranteedSuccess),
        (nameof(NoPreservationCookingKeepsSuccessAndDoubling), NoPreservationCookingKeepsSuccessAndDoubling)
    ];

    private static void PrerequisiteRecognizesNativeInlineIcons()
    {
        RecipeRequirement Requirement(string description) => new(description, false, false, "MelvorBase:Crafting");
        Equal(true, Requirement("[img height=1.25em]res://Assets/Icons/Crafting.png[/img] [b]Crafting Level 32[/b]").HasInlineIcon);
        Equal(true, Requirement("[IMG=16x16]res://Assets/Icons/Crafting.png[/IMG] Crafting Level 32").HasInlineIcon);
        Equal(true, Requirement("[img]res://Assets/Icons/Crafting.png[/img] Crafting Level 32").HasInlineIcon);
        Equal(false, Requirement("[b]Crafting Level 32[/b]").HasInlineIcon);
        Equal(false, Requirement("[img height=1.25em] Crafting Level 32").HasInlineIcon);
    }

    private static void PrerequisitesConsolidateOnlyConjunctiveMinimumLevels()
    {
        const string skill = "MelvorBase:Smithing";
        var lower = new RecipeRequirement("Localized lower level", false, false, skill) { ConjunctiveMinimumLevel = 20 };
        var higher = lower with { Description = "Localized higher level", ConjunctiveMinimumLevel = 50 };
        var otherSkill = lower with { SkillId = "MelvorBase:Crafting" };
        var alternativeStart = lower with { ConjunctiveMinimumLevel = null };
        var alternative = new RecipeRequirement("Use a key", true, false);
        var unrelated = new RecipeRequirement("Mastery rank", false, false, skill);
        RecipeRequirement[] original = [lower, alternativeStart, alternative, otherSkill, higher, higher, unrelated];
        var group = new RecipeRequirementGroup(false, original);

        RecipeRequirement[] expected = [alternativeStart, alternative, otherSkill, higher, unrelated];
        Equal(true, expected.SequenceEqual(ProductionPlanLabels.ConsolidatePrerequisites(group.GetUnmetConditions().ToArray())));
        Equal(true, original.SequenceEqual(group.GetUnmetConditions()));
    }

    private static void PrerequisitesDeduplicateSingletonsWithoutUsingTheirText()
    {
        var quest = QuestRequirement("MQ11", isOr: true);
        var duplicate = quest with { Description = "Different localized wording" };
        var otherQuest = quest with { ConditionIdentity = quest.ConditionIdentity! with { TargetId = "MQ12" } };
        var otherComponent = quest with { ConditionIdentity = quest.ConditionIdentity! with { ComponentId = "OtherQuests" } };
        var unknown = quest with { ConditionIdentity = null };
        var rows = RenderRequirements([quest], [duplicate], [otherQuest], [otherComponent], [unknown], [unknown]);
        Equal(5, rows.Length);
        Equal(quest.Description, rows[0].Description);
        Equal(true, rows.All(row => !row.ContinuesClause));
        Equal(true, quest.IsOr); // Native flag is retained.
        Equal(true, rows[0].StartsClause);
    }

    private static void PrerequisitesDeduplicateEquivalentWholeOrClauses()
    {
        var quest = QuestRequirement("MQ11", isOr: true);
        var key = new RecipeRequirement("Use the key", true, false)
        {
            ConditionIdentity = new("ToolbeltItemEquipped", "Thieving", "Toolbelt", "Key", Value: 1)
        };
        var twoKeys = key with { ConditionIdentity = key.ConditionIdentity! with { Value = 2 } };
        var rows = RenderRequirements([quest, key], [key, quest], [quest, twoKeys]);
        Equal(4, rows.Length);
        Equal(true, rows.Select(row => row.ConditionIdentity).SequenceEqual(
            new[] { quest.ConditionIdentity, key.ConditionIdentity, quest.ConditionIdentity, twoKeys.ConditionIdentity }));
        Equal(true, rows.Select(row => row.ContinuesClause).SequenceEqual([false, true, false, true]));
    }

    private static void PrerequisitesPreserveOverlappingOrClausesAndSuppressLeadingOr()
    {
        var a = QuestRequirement("A", isOr: true);
        var b = QuestRequirement("B", isOr: true);
        var c = QuestRequirement("C", isOr: true);
        var rows = RenderRequirements([a, b], [a, c]);
        Equal(true, rows.Select(row => row.ConditionIdentity!.TargetId).SequenceEqual(["A", "B", "A", "C"]));
        Equal(true, rows.Select(row => row.ContinuesClause).SequenceEqual([false, true, false, true]));

        rows = RenderRequirements([a, b with { IsMet = true }], [a, c]);
        Equal(true, rows.Select(row => row.ConditionIdentity!.TargetId).SequenceEqual(["A", "C"]));
        Equal(false, rows[0].ContinuesClause);
    }

    private static RecipeRequirement QuestRequirement(string id, bool isOr) =>
        new("Complete the quest", isOr, false)
        {
            ConditionIdentity = new("QuestComplete", "Quests", "Quests", id)
        };

    private static RecipeRequirement[] RenderRequirements(params RecipeRequirement[][] groups) =>
        ProductionPlanLabels.ConsolidatePrerequisites(groups
            .SelectMany(group => new RecipeRequirementGroup(false, group).GetUnmetConditions()).ToArray()).ToArray();

    private static void AgilityTrapCapNoteUsesNativePercentage()
    {
        Equal("Trap success chance is capped at 95%.", ProductionPlanLabels.AgilityTrapSuccessCap(.95));
        Equal("Trap success chance is capped at 91%.", ProductionPlanLabels.AgilityTrapSuccessCap(.91));
    }

    private static void WoodcuttingTooltipsDescribeCompletionEstimates()
    {
        Equal("The objective can finish before the last cut.",
            ProductionPlanLabels.WoodcuttingGoldTooltip);
        Equal<string?>(null,
            ProductionPlanLabels.WoodcuttingLevelTooltip);
    }

    private static void LevelPlannerPreferencesAndSharedRouteRowsRetainChoices()
    {
        var preferences = new MasteryRecipeSelection();
        Equal(true, preferences.UseBankedMaterials);
        preferences.UseBankedMaterials = false;
        preferences.Remember("Level60", "Willow");
        Equal(1, preferences.Restore("Level60", ["Oak", "Willow"], 0));
        Equal(false, preferences.UseBankedMaterials);
        preferences.Clear();
        Equal(true, preferences.UseBankedMaterials);
        var rows = ProductionPlanLabels.LevelRouteRows([("tree", "Tree", 2, 1, 13), ("bush", "Bush", 1, 13, 19),
            ("tree", "Tree", 3, 19, 25)],
            [10], xp => (int)(xp / 10) + 1, 1, 3);
        Equal(true, rows.SequenceEqual([new("1 → 2", "Tree", 2), new("2 → 3", "Bush", 1), new(null, "Tree", 3)]));
        Equal("Recommended Route · 3 steps", ProductionPlanLabels.LevelRouteHeading(rows.Count));
        Equal("Recommended Route · 1 step", ProductionPlanLabels.LevelRouteHeading(1));
        var combined = ProductionPlanLabels.LevelRouteRows([("tree", "Tree", 2, 1, 13), ("tree", "Tree", 4, 13, 22),
            ("distinct", "Tree", 3, 22, 35)], [10], xp => (int)(xp / 10) + 1, 1, 4);
        Equal(true, combined.SequenceEqual([new("1 → 3", "Tree", 6), new("3 → 4", "Tree", 3)]));
        Equal("Recommended Route · 2 steps", ProductionPlanLabels.LevelRouteHeading(combined.Count));
        Equal(true, ProductionPlanLabels.CookingLevelTimingTooltip.Contains("successful cooks", StringComparison.Ordinal));
    }

    private static void FishingLevelCaptureIgnoresOrdinaryBaitDebits()
    {
        Equal(true, FishingLevelCaptureProfile.CanContinue(true, (79, 20), (79, 19)));
        Equal(true, FishingLevelCaptureProfile.CanContinue(true, (79, 0), (79, 0)));
        Equal(false, FishingLevelCaptureProfile.CanContinue(true, (79, 1), (79, 0)));
        Equal(false, FishingLevelCaptureProfile.CanContinue(true, (79, 20), (80, 19)));
    }

    private static void FishingLevelInFlightUsesCapturedProgress()
    {
        var captured = (Level: 79, NativeBait: 1L);
        var afterTraining = (Level: 80, NativeBait: 0L);
        Equal(false, FishingLevelCaptureProfile.CanContinue(true, captured, afterTraining));
        Equal(true, FishingLevelCaptureProfile.CanContinue(true, captured, null));
        Equal(false, FishingLevelCaptureProfile.CanContinue(false, captured, null));
        Equal(false, FishingLevelCaptureProfile.CanContinue(false, captured, captured));
    }

    private static void LevelCaptureFreezesDrainingDosesAndDistinguishesCacheInputs()
    {
        var captured = new LevelSupplySnapshot([("Potion", 10, .08)]);
        Equal(true, captured.MatchesProfile([("Potion", 4, .08)]));
        Equal(false, captured.MatchesProfile([]));
        Equal(false, captured.MatchesProfile([("Different potion", 4, .08)]));
        Equal(false, captured.MatchesProfile([("Potion", 4, .1)]));

        var native = new EffectiveArtisanRecipeStats([], [], [new("Rune", 6, 1)], 2_000, 1, .04, .02, 0)
        {
            RuneSupply = new("Potion", 4, .08, new("Rune", 5, 1), 6)
        };
        var frozen = captured.WithCapturedQuantities(native);
        Equal(10L, frozen.RuneSupply!.Quantity);
        Equal(4L, native.RuneSupply!.Quantity);
        Equal(native.RuneSupply.BoostedQuantity, frozen.RuneSupply.BoostedQuantity);
        var step = native with { RuneSupply = null, SmithingSupply = new("Potion", 6, .08, .05) };
        Equal(10L, captured.WithCapturedQuantities(step).SmithingSupply!.Quantity);

        List<object?> CacheInputs(double xp, LevelSupplySnapshot supplies)
        {
            var inputs = new List<object?> { xp };
            supplies.AddCacheInputs(inputs);
            return inputs;
        }
        var previous = CacheInputs(128, captured);
        Equal(true, previous.SequenceEqual(CacheInputs(128, new([("Potion", 10, .08)]))));
        Equal(false, previous.SequenceEqual(CacheInputs(136.48, captured)));
        Equal(false, previous.SequenceEqual(CacheInputs(128, new([("Potion", 4, .08)]))));
    }

    private static void FiremakingLevelPresentationCapsBankedFill()
    {
        Equal("Owned / Est. required", ProductionPlanLabels.OwnedMaterialHeading);
        Equal("Banked materials excluded from this plan.", ProductionPlanLabels.BankedMaterialsExcluded);
        Equal<decimal?>(0, ProductionPlanLabels.OwnedMaterialShortage(20, 15));
        Equal<decimal?>(5, ProductionPlanLabels.OwnedMaterialShortage(10, 15));
        Equal<decimal?>(null, ProductionPlanLabels.OwnedMaterialShortage(null, 15));
        Equal<decimal?>(null, ProductionPlanLabels.OwnedMaterialShortage(20, null));
        Equal(0d, ProductionPlanLabels.BankedProgressFraction(40, 60, null));
        Equal(0.5d, ProductionPlanLabels.BankedProgressFraction(40, 60, 50));
        Equal(1d, ProductionPlanLabels.BankedProgressFraction(40, 60, 68));
    }

    private static void MaterialDividersStayPixelAlignedAcrossLayoutChanges()
    {
        // Window centering and fractional resize positions shift the canvas pixel phase.
        // Expansion shifts the divider's layout row, while scrolling changes its transform.
        foreach (var scale in new[] { .5f, .67f, .75f, 1f, 1.25f, 1.5f, 2f })
        foreach (var windowWidth in new[] { 320f, 391.5f, 450f, 610.25f })
        foreach (var windowHeight in new[] { 275.5f, 320f, 401f, 586.75f })
        foreach (var draggedPosition in new[] { 0f, .25f, 49.6f })
        foreach (var scroll in new[] { 0f, 23.25f, 198.5f, 650f })
        foreach (var row in new[] { 130f, 265.5f })
        {
            var wrappedContent = windowWidth < 400 ? 18f : 0f;
            var origin = ((630 - windowHeight) / 2 + draggedPosition - scroll + row + wrappedContent) * scale;
            var (top, height) = ProductionPlanLabels.MaterialDividerStroke(2, origin, scale, 1);
            var firstPixel = origin + top * scale;
            var lastPixel = origin + (top + height) * scale;
            Equal(true, Math.Abs(firstPixel - MathF.Round(firstPixel)) < .0002f);
            Equal(true, Math.Abs(lastPixel - firstPixel - Math.Max(1, MathF.Round(scale))) < .0002f);
            Equal(true, Math.Abs((firstPixel + lastPixel) / 2 - (origin + 2 * scale)) <= .5002f);
        }

        var before = ProductionPlanLabels.MaterialDividerStroke(2, 10.25f, .75f, 1);
        var after = ProductionPlanLabels.MaterialDividerStroke(2, 10.5f, .75f, 1);
        Equal(true, before.Top != after.Top);
        Equal(before.Height, after.Height);
    }

    private static void RequiredMaterialsTooltipKeepsOnlyApplicableNotes()
    {
        const string models = "Expected: Targets 95% completion confidence.\n" +
            "Conservative: Targets 99% completion confidence.\n" +
            "No Preservation: Assumes no ingredients are preserved.\n" +
            "No Preservation or Doubling: Targets 99% material confidence without either bonus.";
        Equal<string?>(null, ProductionPlanLabels.RequiredMaterialsTooltip(false, false));
        Equal<string?>(null, ProductionPlanLabels.RequiredMaterialsTooltip(false, true));
        Equal(models, ProductionPlanLabels.RequiredMaterialsTooltip(true, false));
        Equal(models, ProductionPlanLabels.RequiredMaterialsTooltip(true, true));

        var recipeFallback = new ProductionChainNode(ProductionMaterialKind.Item, "Recipe", 1, 0, 0, 1, 0,
            "Recipe", 1, [], null, null, null, [], []) { HasConfidenceFallback = true };
        var averageGathering = recipeFallback with { RecipeId = null, Gathering = new("Spot", 1) };
        Equal(false, ProductionPlanLabels.UsesAverageGatheringYields(recipeFallback));
        Equal(false, ProductionPlanLabels.UsesAverageGatheringYields(averageGathering with { Gathering = new("Spot", null) }));
        Equal(false, ProductionPlanLabels.UsesAverageGatheringYields(averageGathering with { HasConfidenceFallback = false }));
        Equal(true, ProductionPlanLabels.UsesAverageGatheringYields(recipeFallback with { Ingredients = [averageGathering] }));
    }

    private static void PlannerVisibleGapsKeepActionableLimitations()
    {
        ProductionDataGap[] gaps =
        [
            new("Fish", "Fishing time is approximate for this target and bait supply."),
            new("Fish", "Fishing time is approximate."),
            new("Fish", "Some Fishing routes could not be separated reliably within the calculation limit."),
            new("Potion", "The consumable comparison was limited by the calculation budget."),
            new("Potion", "The material budget uses a conservative bound for finite consumable coverage."),
            new("Food", "Failed attempts can deal damage. Survival is not estimated."),
            new("Chest", "Bank stock unavailable."),
            new("Fish", "Time to obtain bait not included.")
        ];
        Equal(true, ProductionPlanLabels.VisibleDataGaps(gaps).SequenceEqual(gaps.Skip(6)));
    }

    private static void ProductionTimingTooltipsCoverCompletePartialAndUnavailablePlans()
    {
        var production = TimeSpan.FromSeconds(8);
        var recipe = new ProductionChainNode(ProductionMaterialKind.Item, "Potion", 1, 0, 0, 1, 0,
            "Potion", 1, [], production, TimeSpan.Zero, production, [], []);
        var shop = recipe with
        {
            RecipeId = null, ProductionDuration = null, TotalDuration = TimeSpan.Zero,
            ShopPurchase = new("Sand", "Bucket of Sand", "Materials", 188) { GoldCost = 940 }
        };

        var plain = ProductionPlanLabels.SummarizeTimings(recipe);
        Equal("Total", plain.TotalHeading);
        Equal<string?>(null, plain.TotalTooltip);

        var shopOnly = ProductionPlanLabels.SummarizeTimings(recipe with { Ingredients = [shop] });
        Equal("Total", shopOnly.TotalHeading);
        Equal<TimeSpan?>(production, shopOnly.Total);
        Equal("Times exclude untimed acquisition, including manual shop transactions.", shopOnly.TotalTooltip);

        const string potion = "Smithing timing uses equipped potion doses, then continues without the potion.";
        var locked = recipe with
        {
            IsLocked = true, UnlockDuration = TimeSpan.FromSeconds(42),
            UnlockTimingExclusion = "Preparation timing excludes time to meet unlock requirements.",
            SmithingPotionTiming = potion
        };
        var full = ProductionPlanLabels.SummarizeTimings(locked with { Ingredients = [locked] });
        Equal("Total", full.TotalHeading);
        Equal<TimeSpan?>(production, full.Total);
        Equal("Times exclude time to meet unlock requirements.", full.TotalTooltip);

        var pending = recipe with { PreparationDuration = null, TotalDuration = null };
        var known = ProductionPlanLabels.SummarizeTimings(pending with { Ingredients = [recipe] });
        Equal("Known total", known.TotalHeading);
        Equal<TimeSpan?>(production + production, known.Total);
        Equal("Known times exclude untimed acquisition.", known.TotalTooltip);

        var passive = shop with { ShopPurchase = null, PassiveAcquisitionSource = "Farming", TotalDuration = null };
        var mining = recipe with { MiningLogs = new(2, 1, 0) };
        var thieving = recipe with { Lockpicks = new(2, 1, 0) };
        var combined = ProductionPlanLabels.SummarizeTimings(pending with { Ingredients = [shop, passive, mining, thieving] });
        Equal("Known total", combined.TotalHeading);
        Equal("Known times exclude untimed acquisition, including passive Farming and Ranching and manual shop transactions and " +
            "obtaining and equipping additional sightings logs and obtaining and equipping additional lockpicks.", combined.TotalTooltip);

        var knownLocked = ProductionPlanLabels.SummarizeTimings(pending with { Ingredients = [shop, locked] });
        Equal("Known total", knownLocked.TotalHeading);
        Equal<TimeSpan?>(production + production, knownLocked.Total);
        Equal("Known times exclude untimed acquisition, including manual shop transactions and time to meet unlock requirements.", knownLocked.TotalTooltip);

        var unavailable = ProductionPlanLabels.SummarizeTimings(pending with { Ingredients = [passive] });
        Equal<TimeSpan?>(null, unavailable.Preparation);
        Equal<string?>(null, unavailable.TotalTooltip);
        Equal("Preparation time is unavailable. Production excludes untimed acquisition, including passive Farming and Ranching.",
            unavailable.ExclusionNote);
    }

    private static void ProductionTimingTooltipWrapPreservesWordingAndParagraphs()
    {
        const string note = "Known times exclude untimed acquisition, including manual shop transactions.\n\nOther information.";
        var wrapped = ProductionPlanLabels.WrapTooltip(note, line => line.Length <= 28);
        Equal(true, wrapped.Split('\n').All(line => line.Length <= 28));
        Equal(note, string.Join("\n\n", wrapped.Split("\n\n").Select(paragraph => paragraph.Replace('\n', ' '))));
        Equal("Short note.", ProductionPlanLabels.WrapTooltip("Short note.", line => line.Length <= 28));
    }

    private static void AgilityTechniqueTooltipSeparatesRecommendationAndEstimate()
    {
        Equal<string?>(null, ProductionPlanLabels.AgilityTechniqueCompletionTooltip);
    }

    private static void AgilitySuggestedRoutePreservesCountsTimeAndRisk()
    {
        AgilityProgressionBatch Batch(string path, int start, int end, int actions, int seconds, bool safe) =>
            new(actions, TimeSpan.FromSeconds(seconds))
            {
                PathId = path, StartLevels = new Dictionary<string, int> { ["Target"] = start },
                EndLevels = new Dictionary<string, int> { ["Target"] = end }, GuaranteedSuccess = safe, CanDealDamage = !safe
            };
        var rows = ProductionPlanLabels.AgilityLevelRouteRows(
            [Batch("Bridge", 8, 8, 2, 3, true), Batch("Bridge", 8, 9, 3, 5, true) with
                { TechniqueMilestone = new Dictionary<string, int> { ["Jump"] = 31 } }, Batch("Arena", 9, 12, 7, 14, false)],
            "Target", 10, id => id ?? "", _ => "Jumping");
        Equal(2, rows.Count);
        Equal("8 → 9", rows[0].Range);
        Equal("9 → 10", rows[1].Range);
        Equal(5d, rows[0].Actions);
        Equal("Train until Jumping Level 31", rows[0].Detail);
        Equal<string?>(null, rows[1].Detail);
        Equal(TimeSpan.FromSeconds(22).Ticks, rows.Sum(row => row.Duration!.Value.Ticks));
        Equal(8, rows[0].AgilityOpeningLevels!["Target"]);
        Equal(9, rows[1].AgilityOpeningLevels!["Target"]);
        var changed = ProductionPlanLabels.AgilityLevelRouteRows(
            [Batch("Arena", 8, 9, 2, 3, false) with { EntryCompletionChance = .5 },
                Batch("Arena", 9, 10, 2, 3, false) with { EntryCompletionChance = .6 }],
            "Target", 10, id => id ?? "");
        Equal(2, changed.Count);
    }

    private static void AgilityTicketConfidenceStaysInMaterialTooltip()
    {
        const string exclusion = "Estimated time excludes obtaining entry supplies.";
        const string locked = "This plan assumes you meet the requirements above.";
        Equal(exclusion, ProductionPlanLabels.AgilityCompletionTooltip(excludesEntrySupplies: true, locked: false));
        Equal(exclusion + "\n\n" + locked, ProductionPlanLabels.AgilityCompletionTooltip(excludesEntrySupplies: true, locked: true));
        Equal(locked, ProductionPlanLabels.AgilityCompletionTooltip(excludesEntrySupplies: false, locked: true));
        Equal<string?>(null, ProductionPlanLabels.AgilityCompletionTooltip(excludesEntrySupplies: false, locked: false));
        const string confidence = "Each new entry requires its full cost,\neven with preservation.";
        Equal(confidence, ProductionPlanLabels.AgilityTicketTooltip(new(40)));
        Equal(confidence,
            ProductionPlanLabels.AgilityTicketTooltip(new(40, true)));
        Equal(confidence + "\n\nA 95% supply estimate is unavailable\nfor this route.",
            ProductionPlanLabels.AgilityTicketTooltip(new(null)));
    }

    private static void PlannerLabelsRoundDisplayedDurationUp()
    {
        Equal("Unavailable", ProductionPlanLabels.Duration(null));
        Equal("0s", ProductionPlanLabels.Duration(TimeSpan.Zero));
        Equal("1s", ProductionPlanLabels.Duration(TimeSpan.FromTicks(1)));
        Equal("2s", ProductionPlanLabels.Duration(TimeSpan.FromSeconds(2)));
        Equal("1m 0s", ProductionPlanLabels.Duration(TimeSpan.FromSeconds(59.5)));
        Equal("1h 0m 0s", ProductionPlanLabels.Duration(TimeSpan.FromHours(1) - TimeSpan.FromTicks(1)));
        Equal("1d 0h 0m 0s", ProductionPlanLabels.Duration(TimeSpan.FromDays(1) - TimeSpan.FromTicks(1)));
        Equal("1d 0h 0m 2s", ProductionPlanLabels.Duration(TimeSpan.FromDays(1) + TimeSpan.FromSeconds(1.1)));
        Equal("10675199d 2h 48m 6s", ProductionPlanLabels.Duration(TimeSpan.MaxValue));
    }

    private static void PlannerLabelsKeepOnlyDistinctAcquisitionInformation()
    {
        Equal("Shop  ·  Materials", ProductionPlanLabels.Shop(new("Sand", "Bucket of Sand", "Materials", 42)));
        Equal("Shop", ProductionPlanLabels.Shop(new("Sand", "Bucket of Sand", null, 1)));
        Equal("Shop  ·  3 purchases  ·  Pack of Vials (Crafting Counter)",
            ProductionPlanLabels.Shop(new("Vials", "Pack of Vials", "Crafting Counter", 3, IsPack: true)));
        Equal("Shop  ·  1 purchase  ·  Pack of Vials", ProductionPlanLabels.Shop(new("Vials", "Pack of Vials", null, 1, IsPack: true)));
        var rabbit = new GatheringSourceIdentity("Hunting", "Hunting", "Bushland Rabbit");
        Equal("Hunting  ·  Bushland Rabbit  ·  Trapless",
            ProductionPlanLabels.Gathering(rabbit, "Rabbit Fur", new(true, null, null)));
        Equal("Hunting  ·  Bushland Rabbit  ·  Reinforced Snare  ·  Vege Bait",
            ProductionPlanLabels.Gathering(rabbit, "Rabbit Fur", new(false, "snare", "bait"),
                id => id == "snare" ? "Reinforced Snare" : "Vege Bait"));
        Equal("Mining", ProductionPlanLabels.Gathering(new("Mining", "Mining", "Rune Essence"), "Rune Essence"));
        Equal("Fishing  ·  Moonlit Stream",
            ProductionPlanLabels.Gathering(new("Fishing", "Fishing", "Moonlit Stream"), "Raw Moonlight Minnow"));
    }

    private static void MasteryCompletionKeepsOneMessageUntilClose()
    {
        string[] approved =
        [
            "Nothing left to plan. A rather inconvenient outcome for a planner.",
            "Estimated time remaining: Surprisingly, zero.",
            "Required materials: A sense of accomplishment.",
            "All requirements satisfied. You may now find something else to obsess over.",
            "Congratulations. This window is now unemployed.",
            "The calculations suggest you've already done the thing."
        ];
        var completion = new MasteryCompletion();
        var random = new SixMessageRandom();
        for (var index = 0; index < approved.Length; index++)
        {
            Equal(approved[index], completion.GetMessage(random));
            Equal(approved[index], completion.GetMessage(random));
            Equal(index + 1, random.Calls);
            completion.Close();
        }
    }

    private static void HerbloreManualRecipeSelectionSurvivesReopeningAndReordering()
    {
        var selection = new MasteryRecipeSelection();
        selection.Remember("FishingPotions", "P2-B");
        Equal(1, selection.Restore("FishingPotions", ["P2-A", "P2-B"], 0));
        Equal(0, selection.Restore("FishingPotions", ["P2-B", "P2-A"], 1));
        Equal(1, selection.Restore("FishingPotions", ["P2-A", "P2-C"], 1));
        Equal(0, selection.Restore("OtherObjective", ["P2-A", "P2-B"], 0));
        selection.Clear();
        Equal(0, selection.Restore("FishingPotions", ["P2-A", "P2-B"], 0));
        Equal("Est. batches 2", ProductionPlanLabels.BrewingBatches(2));
        Equal("Est. batches Unavailable", ProductionPlanLabels.BrewingBatches(null));
    }

    private static void FiremakingManualRecipeSelectionCanReturnToRecommendation()
    {
        var selection = new MasteryRecipeSelection();
        selection.Remember("Ash", "Ashen");
        selection.Remember("Cinder", "Magic");
        Equal(1, selection.Restore("Ash", ["Normal", "Ashen"], -1));
        Equal(0, selection.Restore("Ash", ["Ashen", "Normal"], -1));
        selection.Forget("Ash");
        Equal(-1, selection.Restore("Ash", ["Normal", "Ashen"], -1));
        Equal(0, selection.Restore("Cinder", ["Magic", "Yew"], -1));
    }

    private static void WoodcuttingManualChoicesSurviveReopeningWithRecommendedDefault()
    {
        var selection = new MasteryRecipeSelection();
        string[] methods = ["", "Oak", "Ashen"];
        Equal(0, selection.Restore("Gold", methods, 0));
        selection.Remember("Gold", "Ashen");
        Equal(2, selection.Restore("Gold", methods, 0));
        Equal(1, selection.Restore("Gold", ["", "Ashen", "Oak"], 0));
        Equal(0, selection.Restore("Gold", ["", "Oak"], 0));
        Equal(0, selection.Restore("Level", methods, 0));
        selection.Remember("Gold", "");
        Equal(0, selection.Restore("Gold", methods, 0));
    }

    private static void EquipmentSourceOptionsHandleUnselectedAndManualSelection()
    {
        string[] options = ["Smithing", "Combat (Locked)"];
        const string placeholder = "Select an acquisition source";
        Equal(-1, ProductionPlanLabels.OptionIndex(-1, options.Length));
        Equal(-1, ProductionPlanLabels.OptionIndex(2, options.Length));
        Equal(1, ProductionPlanLabels.OptionIndex(1, options.Length));
        Equal(placeholder, ProductionPlanLabels.OptionTooltip(options, -1, label => label, placeholder));
        Equal(placeholder, ProductionPlanLabels.OptionTooltip(options, 2, label => label, placeholder));
        Equal("Combat (Locked)", ProductionPlanLabels.OptionTooltip(options, 1, label => label, placeholder));
        Equal(2, options.Length);
    }

    private static void EquipmentChestAccessWordingPreservesNativeClauses()
    {
        const string keyId = "MelvorBase:ThugChestKey";
        var level = new RecipeRequirement("Thieving Level 10", false, false);
        var pick = new RecipeRequirement("Equip a Lockpick", false, false)
        {
            ConditionIdentity = new("Native.ToolbeltItemEquippedCondition", "MelvorBase:Thieving", "Toolbelt",
                "MelvorBase:Lockpick", Value: 1)
        };
        var key = pick with { IsOr = true, ConditionIdentity = pick.ConditionIdentity! with { TargetId = keyId } };
        var rows = ProductionPlanLabels.ChestAccessRequirements([level, pick, key], keyId, "Thug Chest Key");
        Equal(level, rows[0]);
        Equal("Requires an equipped Lockpick or Thug Chest Key.", rows[1].Description);
        Equal(2, rows.Count);
        var unrelated = level with { IsOr = true };
        Equal(true, ProductionPlanLabels.ChestAccessRequirements([pick, key, unrelated], keyId, "Thug Chest Key")
            .SequenceEqual([pick, key, unrelated]));
    }

    private static void EquipmentUpgradeLabelsShowOnlyApplicableDisclosures()
    {
        const string exclusion = "Known times exclude untimed acquisition.";
        const string bonuses = "Estimates account for your current bonuses.";
        Equal<string?>(null, ProductionPlanLabels.UpgradePreparationTooltip(false, null, null));
        Equal<string?>(exclusion, ProductionPlanLabels.UpgradePreparationTooltip(false, exclusion, null));
        Equal<string?>(bonuses, ProductionPlanLabels.UpgradePreparationTooltip(false, null, bonuses));
        Equal<string?>($"This plan assumes you meet the listed requirements.\n\n{exclusion}\n\n{bonuses}",
            ProductionPlanLabels.UpgradePreparationTooltip(true, exclusion, bonuses));
        Equal("Available / Required", ProductionPlanLabels.MaterialQuantityHeading(estimated: false));
        Equal("Available / Est. required", ProductionPlanLabels.MaterialQuantityHeading(estimated: true));
    }

    private static void NestedConsumablesRetainStatusAndMeaningfulStockBreakdowns()
    {
        var equipped = new ProductionChainNode(ProductionMaterialKind.Item, "Potion", 1008, 0, 0, 0, 0,
            null, null, null, null, null, null, [], []) { AvailableStock = 5410, EquippedConsumable = true };
        Equal("Equipped", ProductionPlanLabels.NestedEquippedStatus(equipped, 5410));
        Equal<string?>(null, ProductionPlanLabels.NestedEquippedStatus(equipped, null));
        var supply = equipped with { ManualCookingSupply = true, CookingEquipped = 5410 };
        Equal("Equipped", ProductionPlanLabels.NestedEquippedStatus(supply, 5410));
        Equal<string?>(null, ProductionPlanLabels.NestedEquippedStatus(supply with { CookingEquipped = 4000 }, 5410));
        Equal<string?>(null, ProductionPlanLabels.NestedEquippedStatus(supply with { ShortageQuantity = 20 }, 5410));
        Equal<string?>(null, ProductionPlanLabels.NestedEquippedStatus(supply with { InventoryUsed = 10 }, 5410));
        var lockpicks = equipped with { Lockpicks = new(1008, 5410, 0) };
        Equal("Equipped", ProductionPlanLabels.NestedEquippedStatus(lockpicks, 5410));
        Equal<string?>(null, ProductionPlanLabels.NestedEquippedStatus(lockpicks with { Lockpicks = new(1008, 5410, null) }, 5410));
    }

    private static void EquipmentUpgradeDropOddsPairPercentageWithEquivalentOdds()
    {
        var (percent, equivalent) = ProductionPlanLabels.DropOddsParts(1m / 44);
        Equal($"{2.2727m:0.####}%", percent);
        Equal<string?>("about 1 in 44", equivalent);
        Equal<(string, string?)>(("0%", null), ProductionPlanLabels.DropOddsParts(0));
        Equal("1E-5%", ProductionPlanLabels.DropOddsParts(0.0000001m).Percent);
    }

    private static void EquipmentUpgradeEligibilityCoversOnlyVerifiedEquipmentAndToolbeltItems()
    {
        string[] equipment = ["EliteAmuletOfMelee", "EliteAmuletOfRanged", "EliteAmuletOfMagic", "ScorpionStingMallet",
            "BlackstonePlatebody", "GemDragonscaleShield", "GemDragonscaleShield", "RainbowStaff", "SanguineVortexStaff"];
        string[] toolbelt = ["ThugChestKey", "RanchersChestKey", "BankChestKey", "BeastChestKey"];
        Equal(13, equipment.Length + toolbelt.Length);
        Equal(12, equipment.Concat(toolbelt).Distinct().Count());
        foreach (var (items, isToolbelt) in new[] { (equipment, false), (toolbelt, true) })
        foreach (var item in items)
        {
            var id = $"MelvorBase:{item}";
            Equal<EquipmentMastery.Acquisition?>(EquipmentMastery.Acquisition.Upgrade,
                EquipmentMastery.PlanAcquisition(id, isToolbelt, false, _ => false, _ => true));
            Equal<EquipmentMastery.Acquisition?>(null, EquipmentMastery.PlanAcquisition(id, !isToolbelt, false, _ => false, _ => true));
            Equal<EquipmentMastery.Acquisition?>(null, EquipmentMastery.PlanAcquisition(id, isToolbelt, true, _ => false, _ => true));
            Equal<EquipmentMastery.Acquisition?>(null, EquipmentMastery.PlanAcquisition(id, isToolbelt, false, _ => false, _ => false));
        }
        Equal<EquipmentMastery.Acquisition?>(null,
            EquipmentMastery.PlanAcquisition("MelvorBase:BankChestKeyHalfA", true, false, _ => false, _ => true));
    }

    private static void EquipmentUpgradeSourceSelectionsPersistIndependently()
    {
        var retained = new MasteryRecipeSelection();
        const string left = "First/RecipeA/Gem";
        const string right = "Second/RecipeB/Gem";
        retained.Remember(EquipmentLoot.DependencyKey("Objective", left), "chest");
        retained.Remember(EquipmentLoot.DependencyKey("Objective", right), "other");
        EquipmentLoot.Choice[] routes =
        [
            new("other", EquipmentLoot.Unit.Kill, .1m, true),
            new("chest", EquipmentLoot.Unit.ChestOpening, .9m, false),
            new("enemy", EquipmentLoot.Unit.Kill, .2m, true)
        ];
        Equal(1, Select(left, routes));
        Equal(0, Select(right, routes));
        Equal(0, Select(left, [routes[1], routes[2], routes[0]]));
        Equal(1, Select(left, [routes[0], routes[2]]));
        Equal(2, EquipmentLoot.Select(routes, retained.Get(EquipmentLoot.DependencyKey("DifferentObjective", left))));

        int Select(string dependency, EquipmentLoot.Choice[] choices) =>
            EquipmentLoot.Select(choices, retained.Get(EquipmentLoot.DependencyKey("Objective", dependency)));
    }

    private static void EquipmentUpgradeToolbeltOwnershipAndEquippedStateDoNotCompleteTheTask()
    {
        var planner = new EquipmentMastery();
        var events = new List<string>();
        IReadOnlyList<object?>? previous = null;
        Refresh(0, equipped: false, nativeCredit: false);
        Refresh(1, equipped: false, nativeCredit: false);
        Refresh(0, equipped: true, nativeCredit: false);
        Refresh(0, equipped: false, nativeCredit: true);
        Equal(true, events.SequenceEqual(["acquire", "clear", "Item already in bank", "clear", "Item already equipped", "complete"]));

        void Refresh(long stock, bool equipped, bool nativeCredit)
        {
            var state = EquipmentMastery.ReadState(false, nativeCredit, equipped, stock);
            previous = planner.Refresh("MelvorBase:BankChestKey", state, null, previous, Random.Shared,
                keys => { events.Add("acquire"); return keys; }, () => events.Add("clear"),
                status => events.Add(status.Text), () => events.Add("complete"));
        }
    }

    private static void EquipmentMasteryRefreshReplacesAcquisitionWithOwnedStatusAndNativeCompletion()
    {
        var planner = new EquipmentMastery();
        var random = new SixMessageRandom();
        IReadOnlyList<object?>? previous = null;
        var events = new List<string>();
        var acquisitionVisible = false;
        EquipmentMastery.Status? latest = null;
        var level = new RecipeRequirement("Attack Level 92", false, false);
        var locked = new RecipeRequirementGroup(false, [level]);

        void Refresh(long stock, RecipeRequirementGroup? requirements = null, bool triggerMet = false,
            bool taskComplete = false, bool equipped = false)
        {
            var state = EquipmentMastery.ReadState(taskComplete, triggerMet, equipped, stock);
            previous = planner.Refresh("MelvorBase:VampireCloak", state, requirements, previous, random,
                keys =>
                {
                    events.Add("acquire");
                    acquisitionVisible = true;
                    return keys;
                },
                () =>
                {
                    events.Add("clear");
                    acquisitionVisible = false;
                },
                status =>
                {
                    Equal(false, acquisitionVisible);
                    events.Add("owned");
                    latest = status;
                },
                () => events.Add("complete"));
        }

        Refresh(0);
        Equal(true, acquisitionVisible);
        Refresh(1, locked);
        Equal(true, events.SequenceEqual(["acquire", "clear", "owned"]));
        Equal("Item already in bank", latest!.Text);
        Equal(false, latest.ReadyToEquip);
        Equal(level, latest.Requirements!.GetUnmetConditions().Single());

        events.Clear();
        Refresh(2, new RecipeRequirementGroup(false, [level])); // Equivalent owned inputs leave the view alone.
        Equal(0, events.Count);
        Refresh(1, new RecipeRequirementGroup(true, []));
        Equal(true, events.SequenceEqual(["clear", "owned"]));
        Equal(true, latest!.ReadyToEquip);
        Equal(1, random.Calls);

        events.Clear();
        Refresh(0, equipped: true);
        Equal(true, events.SequenceEqual(["clear", "owned"]));
        Equal("Item already equipped", latest!.Text);
        Equal<string?>(null, latest.BankMessage);
        Equal(false, latest.ReadyToEquip);

        events.Clear();
        Refresh(1, triggerMet: true);
        Equal(true, events.SequenceEqual(["complete"]));
        Equal<IReadOnlyList<object?>?>(null, previous);
        events.Clear();
        Refresh(0, taskComplete: true); // Native completion survives a later unequip.
        Equal(true, events.SequenceEqual(["complete"]));
        Equal(EquipmentMastery.State.Unknown, EquipmentMastery.ReadState(false, false, false, null));
    }

    private static void EquipmentMasteryBankMessagesStayStableAcrossRefreshesUntilClose()
    {
        string[] approved =
        [
            "An acquisition plan seems somewhat unnecessary.",
            "The required item has been located. It was in your bank.",
            "Estimated acquisition time: Yesterday, apparently.",
            "You've completed the shopping portion of this objective.",
            "Fortunately, your past self has already handled this.",
            "Required materials: One trip to the bank."
        ];
        var planner = new EquipmentMastery();
        var random = new SixMessageRandom();
        IReadOnlyList<object?>? previous = null;
        var drawn = new List<string?>();
        for (var index = 0; index < approved.Length; index++)
        {
            Refresh(null);
            Refresh(null);
            Refresh(new RecipeRequirementGroup(false, [new("Equip requirement", false, false)]));
            Equal(index + 1, random.Calls);
            Equal(approved[index], drawn[^2]);
            Equal(approved[index], drawn[^1]);
            Equal((index + 1) * 2, drawn.Count);
            planner.Close();
            previous = null; // The planner clears its rendered-input cache on close.
        }

        void Refresh(RecipeRequirementGroup? requirements) => previous = planner.Refresh("MelvorBase:BasicSlayerGauntlet",
            EquipmentMastery.State.Banked, requirements, previous, random,
            _ => throw new InvalidOperationException("Owned equipment must bypass acquisition."),
            () => { }, status => drawn.Add(status.BankMessage),
            () => throw new InvalidOperationException("Bank stock cannot complete an equipment objective."));
    }

    private static void EquipmentMasteryStageOnePlanEligibilityExcludesUnsupportedObjectives()
    {
        foreach (var amulet in new[] { "DracolithRavagerAmulet", "DracolithSpitfireAmulet", "DracolithTyrantAmulet" })
            Equal<EquipmentMastery.Acquisition?>(EquipmentMastery.Acquisition.Craft,
                EquipmentMastery.StageOneAcquisition($"MelvorBase:{amulet}", toolbelt: false, hasExtraRequirements: false));
        const string gauntlet = "MelvorBase:BasicSlayerGauntlet";
        Equal<EquipmentMastery.Acquisition?>(EquipmentMastery.Acquisition.Shop, EquipmentMastery.StageOneAcquisition(gauntlet, false, false));
        Equal<EquipmentMastery.Acquisition?>(null, EquipmentMastery.StageOneAcquisition("MelvorBase:VampireCloak", false, false));
        Equal<EquipmentMastery.Acquisition?>(null, EquipmentMastery.StageOneAcquisition("MelvorBase:ThugChestKey", true, false));
        Equal<EquipmentMastery.Acquisition?>(null, EquipmentMastery.StageOneAcquisition(gauntlet, true, false));
        Equal<EquipmentMastery.Acquisition?>(null, EquipmentMastery.StageOneAcquisition(gauntlet, false, true));
        Equal<EquipmentMastery.Acquisition?>(null, EquipmentMastery.StageOneAcquisition(null, false, false));
    }

    private static void EquipmentLootUsesBaseGatesAndWeightedEntries()
    {
        Equal<decimal?>(0.006m, EquipmentLoot.Probability(false, [new(0.6, 1, 100, true)]));
        Equal<decimal?>(0.3m, EquipmentLoot.Probability(false, [new(1, 3, 10, true)]));
        Equal<decimal?>(1, EquipmentLoot.Probability(true, []));
        Equal<decimal?>(null, EquipmentLoot.Probability(false, [new(1, 1, 10, false)]));
        Equal<decimal?>(null, EquipmentLoot.Probability(false, [new(0.5, 1, 10, true), new(0.5, 1, 10, true)]));
        Equal<decimal?>(1, EquipmentLoot.Probability(false, [new(0.5, 1, 10, true), new(1, 1, 1, true)]));
        Equal<decimal?>(0.1m, EquipmentLoot.Probability(false, [new(0, 1, 1, true), new(1, 1, 10, true)]));
        Equal<decimal?>(null, EquipmentLoot.Probability(false, [new(1, 4, 3, true)]));
    }

    private static void EquipmentLootSelectsComparableSourcesAndAccountsForChestStock()
    {
        Equal(EquipmentLoot.SourceControl.Hidden, EquipmentLoot.Presentation(0));
        Equal(EquipmentLoot.SourceControl.StaticRow, EquipmentLoot.Presentation(1));
        Equal(EquipmentLoot.SourceControl.Dropdown, EquipmentLoot.Presentation(2));
        Equal(false, EquipmentLoot.IsUnlocked(false, true, isChest: false, chestStock: null));
        Equal(false, EquipmentLoot.IsUnlocked(false, true, isChest: true, chestStock: 0));
        Equal(false, EquipmentLoot.IsUnlocked(false, true, isChest: true, chestStock: null));
        Equal(true, EquipmentLoot.IsUnlocked(false, true, isChest: true, chestStock: 1));
        Equal(false, EquipmentLoot.IsUnlocked(true, false, isChest: true, chestStock: 1));
        Equal(true, EquipmentLoot.IsUnlocked(true, true, isChest: true, chestStock: 0));

        EquipmentLoot.Choice[] choices =
        [
            new("locked", EquipmentLoot.Unit.Kill, 0.5m, false),
            new("first", EquipmentLoot.Unit.Kill, 0.1m, true),
            new("chest", EquipmentLoot.Unit.ChestOpening, 0.9m, true),
            new("best", EquipmentLoot.Unit.Kill, 0.2m, true),
            new("tie", EquipmentLoot.Unit.Kill, 0.2m, true)
        ];
        Equal(3, EquipmentLoot.Select(choices, null));
        Equal(2, EquipmentLoot.Select(choices, "chest"));
        Equal(0, EquipmentLoot.Select(choices, "locked"));
        Equal(2, EquipmentLoot.Select(choices.Select(c => c with
            { Unlocked = c.Unit == EquipmentLoot.Unit.ChestOpening }).ToArray(), null));
        Equal(1, EquipmentLoot.Select(choices.Select(c => c with { Probability = null }).ToArray(), null));
        Equal(0, EquipmentLoot.Select(choices.Select(c => c with { Unlocked = false }).ToArray(), null));
        Equal(-1, EquipmentLoot.Select([], null));
    }

    private static void EquipmentLootReconcilesStageFourObjectiveCoverage()
    {
        // Installed v0.11.8.0 assigned exact-item trigger inventory, grouped by source profile
        // and by number of objectives targeting the same native item.
        const string oneEnemy = """
            AmuletOfMagic AmuletOfMelee AmuletOfRanged BasicWizardMitts BleedAvoidanceRing BloodBoots BloodReapScythe
            BloodSpikesStaff BloodVolleyBow BurningAvoidanceRing CulfishShield DarkWizardCloak DireWolfCloak
            DracolithBoots DracolithGauntlets DrownedBoots DrownedDefender DrownedOrb EnchantedSandOrb EnsnaringBoots
            FlayingGraspWhip GlowingLurkerCape HivemindHat KelsarinBow KelsarinGloves KelsarinJavelin KelsarinMaul
            KelsarinStaff KrakelingShield LaceratingSwipesClaws MantisDefender MesmerizingWand MindShatterWand NightwingCloak
            PetrifyingAmulet PhantasmCrossbow PhantasmShield PhantasmSword PhantasmWand PsychicBlastCrossbow PumpkinHead
            RockBarrageGloves SandGliderBoots SandNomadCape SandTossGloves SandTrapNet SandWavesWand SpiritStagHelmet
            StaggeringLashGreatsword StarblightCrossbow StarblightSword StarblightWand SteamShooterCrossbow
            StormDragonhideVambraces TorfishPlatebody ToxicPowderWand ToxicRazorsScimitar VampireCloak WakingHelmet
            """;
        const string twoEnemy = "DrownedVambraces HarpyBoots Infectious2HCrossbow SpiderSilkBoots SpiderSilkVambraces ToxicWeaverHat";
        const string oneChest = """
            BlackstoneGauntlet BloodHelmet BloodPlatebody BloodPlatelegs BoneScythe DarkAbyssMallet DrownedHelmet
            DrownedPlatebody DrownedPlatelegs HobgolbinChiefCape HypnosisStaff MurkwoodCape PestilenceRing SandBurialStaff
            StarblightedGauntlets StarblightedMitts StarblightedVambraces StarslashKatana ToxicStrikesBow ViciousStabsDagger
            """;
        const string twoChest = """
            BloodBody BloodBottoms BloodChaps BloodCowl BloodHat BloodHeartGloves BloodRobes DrownedBody DrownedBottoms
            DrownedChaps DrownedCowl DrownedHat DrownedRobes VenomQueenBody
            """;
        var enemy = Objectives(oneEnemy, twoEnemy).ToArray();
        var chest = Objectives(oneChest, twoChest).ToArray();
        var catalog = enemy.Concat(chest).Append("MelvorBase:GoldDiamondRing").ToHashSet(StringComparer.Ordinal);
        bool Eligible(string id) => EquipmentMastery.PlanAcquisition(id, false, false, catalog.Contains) == EquipmentMastery.Acquisition.CombatLoot;
        Equal(65, enemy.Distinct().Count());
        Equal(34, chest.Distinct().Count());
        Equal(0, enemy.Intersect(chest).Count());
        Equal(71, enemy.Count(Eligible));
        Equal(48, chest.Count(Eligible));
        Equal(119, enemy.Concat(chest).Count(Eligible));
        Equal(false, Eligible("MelvorBase:GoldDiamondRing"));
        Equal(false, Eligible("MelvorBase:BanditBow"));
        Equal(false, Eligible("MelvorBase:EliteAmuletOfMelee"));
        Equal<EquipmentMastery.Acquisition?>(null, EquipmentMastery.PlanAcquisition(enemy[0], true, false, catalog.Contains));
        Equal<EquipmentMastery.Acquisition?>(null, EquipmentMastery.PlanAcquisition(enemy[0], false, true, catalog.Contains));
        Equal<EquipmentMastery.Acquisition?>(EquipmentMastery.Acquisition.Shop,
            EquipmentMastery.PlanAcquisition("MelvorBase:BasicSlayerGauntlet", false, false, catalog.Contains));

        static IEnumerable<string> Objectives(string single, string doubleCredit) =>
            single.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                .Concat(doubleCredit.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).SelectMany(id => new[] { id, id }))
                .Select(id => $"MelvorBase:{id}");
    }

    private static void EquipmentStageTwoEligibilityKeepsExactItemScope()
    {
        foreach (var target in new[] { "PalaceScimitar", "BeastslayerGloves", "BanditBow", "Reslinger2HCrossbow" })
            Equal<EquipmentMastery.Acquisition?>(EquipmentMastery.Acquisition.ThievingLoot,
                EquipmentMastery.PlanAcquisition($"MelvorBase:{target}", false, false, _ => false));
        const string ring = "MelvorBase:GoldDiamondRing";
        Equal<EquipmentMastery.Acquisition?>(EquipmentMastery.Acquisition.MixedLoot,
            EquipmentMastery.PlanAcquisition(ring, false, false, _ => true));
        Equal<EquipmentMastery.Acquisition?>(null, EquipmentMastery.PlanAcquisition(ring, true, false, _ => true));
        Equal<EquipmentMastery.Acquisition?>(null, EquipmentMastery.PlanAcquisition(ring, false, true, _ => true));
        Equal<EquipmentMastery.Acquisition?>(null,
            EquipmentMastery.PlanAcquisition("MelvorBase:ThugChestKey", false, false, _ => false));
    }

    private static void EquipmentMixedSourcesRespectRankingAndRememberManualRoutes()
    {
        EquipmentLoot.Choice[] routes =
        [
            new("craft:ring", EquipmentLoot.Unit.Craft, null, true),
            new("thieving:PalaceCitizen", EquipmentLoot.Unit.Thieving, 0.5m, true),
            new("thieving:PalaceVault", EquipmentLoot.Unit.Thieving, 0.9m, true),
            new("kill:DrownedCrewman", EquipmentLoot.Unit.Kill, 0.2m, true),
            new("kill:DrownedFlayer", EquipmentLoot.Unit.Kill, 0.3m, true),
            new("kill:PhantasmGuardian", EquipmentLoot.Unit.Kill, 0.3m, true)
        ];
        Equal(EquipmentLoot.SourceControl.Dropdown, EquipmentLoot.Presentation(routes.Length));
        Equal(0, EquipmentLoot.Select(routes, null));
        routes[0] = routes[0] with { Unlocked = false };
        Equal(1, EquipmentLoot.Select(routes, null)); // Different success units are not a ranking.
        routes[1] = routes[1] with { Unlocked = false };
        routes[2] = routes[2] with { Unlocked = false };
        Equal(4, EquipmentLoot.Select(routes, null)); // Enemy-only fallback retains Stage 4 ranking.
        var memory = new MasteryRecipeSelection();
        memory.Remember("PrayerTask100", routes[2].Id);
        var ids = routes.Select(route => route.Id).ToArray();
        var retained = memory.Restore("PrayerTask100", ids, -1);
        Equal(2, EquipmentLoot.Select(routes, ids[retained]));
        var reordered = routes.Reverse().ToArray();
        Equal(3, memory.Restore("PrayerTask100", reordered.Select(route => route.Id).ToArray(), -1));
        Equal(0, EquipmentLoot.Select(routes.Select(route => route with { Unlocked = false }).ToArray(), null));
    }

    private static void EquipmentMixedSourceViewClearsPreviousContentBeforeRendering()
    {
        var controls = new List<string>();
        void Render(EquipmentLoot.Unit unit) => EquipmentLoot.RenderAcquisition(unit, controls.Clear,
            () => controls.AddRange(["materials", "timer", "preservation"]),
            () => controls.AddRange(["odds", "failure warning"]));
        Render(EquipmentLoot.Unit.Craft);
        Equal(true, controls.SequenceEqual(["materials", "timer", "preservation"]));
        Render(EquipmentLoot.Unit.Thieving);
        Equal(true, controls.SequenceEqual(["odds", "failure warning"]));
        Render(EquipmentLoot.Unit.Craft);
        Equal(true, controls.SequenceEqual(["materials", "timer", "preservation"]));
    }

    private static void ThievingEquipmentStageOddsUseSuccessfulActionsAndAttempts()
    {
        ThievingLootRow[] table = [new("Ring", 50, 1, 1, 0), new("Other", 150, 1, 1, 0)];
        var odds = ThievingRewards.CommonStageItemOdds("Ring", 0.5, 0.8, table);
        Equal(new ThievingStageOdds(0.2m, 0.1m), odds);
        Equal(new ThievingStageOdds(0.2m, null), ThievingRewards.CommonStageItemOdds("Ring", null, 0.8, table));
        Equal<ThievingStageOdds?>(null, ThievingRewards.CommonStageItemOdds("Ring", 0.5, null, table));
        Equal<decimal?>(0.25m, ThievingRewards.CompletionItemChance("Ring", table));
        Equal(true, ProductionPlanLabels.ThievingStageOddsLines(odds!, _ => "odds").SequenceEqual(
            ["Per successful stage action · odds", "Per attempt · odds"]));
        Equal("Per successful stage action and per attempt · odds",
            ProductionPlanLabels.ThievingStageOddsLines(new(0.2m, 0.2m), _ => "odds").Single());
        Equal("Per successful stage action · odds",
            ProductionPlanLabels.ThievingStageOddsLines(new(0.2m, null), _ => "odds").Single());
    }

    private sealed class SixMessageRandom : Random
    {
        public int Calls { get; private set; }
        public override int Next(int maxValue)
        {
            Equal(6, maxValue);
            return Calls++;
        }
    }

    private static void MasteryCompletionDisplaysActualProgress()
    {
        Equal("753 / 750", MasteryCompletion.FormatProgress(753, 750));
        Equal("60 / 60", MasteryCompletion.FormatProgress(60, 60));
        Equal("Progress unavailable", MasteryCompletion.FormatProgress(null, 750));
        Equal("Progress unavailable", MasteryCompletion.FormatProgress(750, double.NaN));
    }

    private static void TargetSupportsZeroAndLongQuantities()
    {
        Equal(0L, new ProductionTarget("test:Plank", 0).Quantity);
        Equal(5_000_000_000L, new ProductionTarget("test:Plank", 5_000_000_000).Quantity);
    }

    private static void TargetRejectsInvalidInputs()
    {
        Throws<ArgumentException>(() => new ProductionTarget(" ", 1));
        Throws<ArgumentOutOfRangeException>(() => new ProductionTarget("test:Plank", -1));
    }

    private static void BankOccupancyIncludesPlaceholdersWithoutCountingThemAsStock()
    {
        var bank = new BankSnapshot(
            [new("test:Log", "Log", 4, false), new("test:Log", "Log", 2, true), new("test:Reserve", "Reserve", 0, true)],
            3, 15);
        var wallet = new Dictionary<string, long> { ["test:Coin"] = 5_000_000_000 };
        var inventory = new ProductionInventory(bank, wallet);
        wallet["test:Coin"] = 0;

        Equal(3, bank.OccupiedSlots);
        Equal(1, bank.EmptyPlaceholderSlots);
        Equal<long?>(4, inventory.GetItemQuantity("test:Log"));
        Equal<long?>(0, inventory.GetItemQuantity("test:Reserve"));
        Equal<long?>(0, inventory.GetItemQuantity("test:log"));
        Equal<long?>(5_000_000_000, inventory.GetCurrencyQuantity("test:Coin"));
        Equal<long?>(0, inventory.GetCurrencyQuantity("test:coin"));
    }

    private static void InventoryDistinguishesUnknownFromZero()
    {
        var missing = new ProductionInventory(null);
        var empty = new ProductionInventory(new BankSnapshot([], 0, 0), new Dictionary<string, long>());

        Equal<long?>(null, missing.GetItemQuantity("test:Log"));
        Equal<long?>(null, missing.GetCurrencyQuantity("test:Coin"));
        Equal<long?>(0, empty.GetItemQuantity("test:Log"));
        Equal<long?>(0, empty.GetCurrencyQuantity("test:Coin"));
    }

    private static void RecipeInputsRetainRawCostsProductsAndModifiers()
    {
        var stats = new EffectiveArtisanRecipeStats([new("test:Log", 1)], [new("test:Coin", 2)],
            [new("test:Plank", 4, 0.75)], 1_800, 2, 0, null, 0.06);
        var recipes = new List<EffectiveArtisanRecipeSnapshot> { new("test:Skill", "test:PlankRecipe", false, false, stats) };
        var request = new ProductionPlanRequest(new("test:Plank", 10), new(null), recipes);
        recipes.Clear();
        var effective = request.Recipes![0].Stats!;

        Equal(new RecipeItemIngredient("test:Log", 1), effective.ItemCosts![0]);
        Equal(new RecipeCurrencyIngredient("test:Coin", 2), effective.CurrencyCosts![0]);
        Equal(new RecipeProduct("test:Plank", 4, 0.75), effective.Products![0]);
        Equal<double?>(1_800, effective.RawInterval);
        Equal<int?>(2, effective.Steps);
        Equal<double?>(0, effective.RawDoubling);
        Equal<double?>(null, effective.RawPreservation);
        Equal<double?>(0.06, effective.RawStepSkipping);
    }

    private static void RecipeInputsDistinguishUnavailableFromEmpty()
    {
        var target = new ProductionTarget("test:Plank", 10);
        var inventory = new ProductionInventory(null);
        var unknown = new ProductionPlanRequest(target, inventory, null);
        var empty = new ProductionPlanRequest(target, inventory, []);
        var missingWrapperStats = new ProductionPlanRequest(target, inventory,
            [new("test:Skill", "test:PlankRecipe", false, false, null)]);

        Equal<IReadOnlyList<EffectiveArtisanRecipeSnapshot>?>(null, unknown.Recipes);
        Equal(0, empty.Recipes!.Count);
        Equal<EffectiveArtisanRecipeStats?>(null, missingWrapperStats.Recipes![0].Stats);
    }

    private static void EstimatesKeepExpectedAndConservativeDataSeparate()
    {
        var gap = new ProductionDataGap("test:PlankRecipe", "Effective interval unavailable.");
        var result = new ProductionPlanEstimates(
            new([new(ProductionMaterialKind.Item, "test:Log", 2.5m, 2, 0.5m)], TimeSpan.Zero, null, [gap]),
            new([new(ProductionMaterialKind.Item, "test:Log", 4m, 2, 2m),
                new(ProductionMaterialKind.Currency, "test:Coin", 6m, null, null)], null, null, [gap]));

        Equal<decimal?>(2.5m, result.Expected.Materials![0].RequiredQuantity);
        Equal<decimal?>(4m, result.Conservative.Materials![0].RequiredQuantity);
        Equal<long?>(null, result.Conservative.Materials[1].AvailableQuantity);
        Equal<decimal?>(null, result.Conservative.Materials[1].ShortageQuantity);
        Equal<TimeSpan?>(TimeSpan.Zero, result.Expected.PreparationDuration);
        Equal<TimeSpan?>(null, result.Expected.ProductionDuration);
        Equal(gap, result.Expected.DataGaps[0]);
    }

    private static void SingleRecipeCopperArrowsUsesEffectiveStats()
    {
        var stats = new EffectiveArtisanRecipeStats(
            [new("MelvorBase:CopperArrowtips", 4), new("MelvorBase:HeadlessArrows", 4)], [],
            [new("MelvorBase:CopperArrows", 4, 1)], 2_000, 2, 0.25, 0.25, 0.5);
        var bank = new BankSnapshot([new("MelvorBase:CopperArrowtips", "Copper Arrowtips", 26, false)], 1, 20);
        var result = Calculate("MelvorBase:CopperArrows", 43, stats, new ProductionInventory(bank));

        Equal<long?>(9, result.Expected.CraftsRequired);
        Equal<long?>(11, result.Conservative.CraftsRequired);
        Equal(44.8m, decimal.Round(result.Expected.Outputs!.Single().Quantity!.Value, 5));
        Equal<decimal?>(44, result.Conservative.Outputs!.Single().Quantity);
        Equal<decimal?>(28, result.Expected.Materials![0].RequiredQuantity);
        Equal<decimal?>(28, result.Expected.Materials[1].RequiredQuantity);
        Equal<decimal?>(2, result.Expected.Materials[0].ShortageQuantity);
        Equal<decimal?>(44, result.Conservative.Materials![0].RequiredQuantity);
        Equal<TimeSpan?>(TimeSpan.FromTicks(268_800_002), result.Expected.ProductionDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(44), result.Conservative.ProductionDuration);
    }

    private static void SingleRecipeCopperArrowtipsRoundsUpCrafts()
    {
        var stats = new EffectiveArtisanRecipeStats([new("MelvorBase:CopperBar", 1)], [],
            [new("MelvorBase:CopperArrowtips", 10, 1)], 2_000, 2, 0.1, 0, 0.5);
        var result = Calculate("MelvorBase:CopperArrowtips", 21, stats);

        Equal<long?>(3, result.Expected.CraftsRequired);
        Equal<long?>(3, result.Conservative.CraftsRequired);
        Equal<decimal?>(30.91m, result.Expected.Outputs!.Single().Quantity);
        Equal<decimal?>(30, result.Conservative.Outputs!.Single().Quantity);
        Equal<decimal?>(3, result.Expected.Materials!.Single().RequiredQuantity);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(8.43), result.Expected.ProductionDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(12), result.Conservative.ProductionDuration);
    }

    private static void SingleRecipeCopperBarCannotSkipItsOnlyStep()
    {
        var stats = new EffectiveArtisanRecipeStats([new("MelvorBase:CopperOre", 1)], [],
            [new("MelvorBase:CopperBar", 1, 1)], 2_500, 1, 0, 0, 1);
        var result = Calculate("MelvorBase:CopperBar", 3, stats);

        Equal<long?>(3, result.Expected.CraftsRequired);
        Equal<decimal?>(3, result.Expected.Materials!.Single().RequiredQuantity);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(7.5), result.Expected.ProductionDuration);
        Equal(result.Expected.ProductionDuration, result.Conservative.ProductionDuration);
    }

    private static void SingleRecipeArrowShaftAndHeadlessArrowsUseWholeCrafts()
    {
        var shafts = new EffectiveArtisanRecipeStats([new("MelvorBase:NormalLog", 1)], [],
            [new("MelvorBase:ArrowShaft", 20, 1)], 2_000, 1, 0, 0, 0);
        var headless = new EffectiveArtisanRecipeStats(
            [new("MelvorBase:ArrowShaft", 10), new("MelvorBase:Feathers", 1)], [],
            [new("MelvorBase:HeadlessArrows", 10, 1)], 2_000, 1, 0, 0, 0);

        var shaftResult = Calculate("MelvorBase:ArrowShaft", 21, shafts).Expected;
        var headlessResult = Calculate("MelvorBase:HeadlessArrows", 11, headless).Conservative;
        Equal<long?>(2, shaftResult.CraftsRequired);
        Equal<decimal?>(40, shaftResult.Outputs!.Single().Quantity);
        Equal<long?>(2, headlessResult.CraftsRequired);
        Equal<decimal?>(20, headlessResult.Materials!.Single(material => material.Id == "MelvorBase:ArrowShaft").RequiredQuantity);
        Equal<decimal?>(2, headlessResult.Materials!.Single(material => material.Id == "MelvorBase:Feathers").RequiredQuantity);
    }

    private static void SingleRecipePreservesFractionalConsumptionAndRoundsShortages()
    {
        var stats = new EffectiveArtisanRecipeStats([new("test:Ore", 1), new("test:Ore", 1)], [new("test:Coin", 4)],
            [new("test:Bar", 3, 1)], 500, 1, 0.1, 0.2, null);
        var bank = new BankSnapshot([new("test:Ore", "Ore", 1, false)], 1, 15);
        var result = Calculate("test:Bar", 4, stats, new ProductionInventory(bank));
        var expected = result.Expected.Materials!.Single(material => material.Kind == ProductionMaterialKind.Item);
        var expectedCurrency = result.Expected.Materials!.Single(material => material.Kind == ProductionMaterialKind.Currency);

        Equal<decimal?>(6.27m, result.Expected.Outputs!.Single().Quantity);
        Equal<decimal?>(3.6m, expected.RequiredQuantity);
        Equal<decimal?>(3, expected.ShortageQuantity);
        Equal<decimal?>(null, expectedCurrency.RequiredQuantity);
        Equal<decimal?>(8, result.Conservative.Materials!.Single(material => material.Kind == ProductionMaterialKind.Currency).RequiredQuantity);
    }

    private static void SingleRecipeHighPreservationStillRequiresStartingStock()
    {
        var stats = new EffectiveArtisanRecipeStats([new("Ore", 2), new("Ore", 2)], [],
            [new("Bar", 1, 1)], 1_000, 1, 0, 0.9, 0);
        var stock = new ProductionInventory(null, itemBalances: new Dictionary<string, long> { ["Ore"] = 2 });
        var plan = Calculate("Bar", 3, stats, stock);
        var ore = plan.Expected.Materials!.Single();

        Equal<decimal?>(4.8m, ore.RequiredQuantity);
        Equal<decimal?>(3, ore.ShortageQuantity);
        Equal<long?>(3, plan.Expected.CraftsRequired);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(3), plan.Expected.ProductionDuration);
        Equal<decimal?>(12, plan.Conservative.Materials!.Single().RequiredQuantity);
    }

    private static void SingleRecipeExcludesRandomProductsConservatively()
    {
        var stats = new EffectiveArtisanRecipeStats([], [],
            [new("test:Bar", 2, 1), new("test:Bar", 2, 0.5), new("test:Gem", 1, 0.25)], 1_000, 1, 0, 0, 0);
        var bars = Calculate("test:Bar", 6, stats);
        var gems = Calculate("test:Gem", 2, stats);

        Equal<long?>(2, bars.Expected.CraftsRequired);
        Equal<long?>(3, bars.Conservative.CraftsRequired);
        Equal<decimal?>(0, bars.Conservative.Outputs!.Single(output => output.ItemId == "test:Gem").Quantity);
        Equal<long?>(8, gems.Expected.CraftsRequired);
        Equal<long?>(null, gems.Conservative.CraftsRequired);
        Equal(true, gems.Conservative.DataGaps.Any(gap => gap.Reason.Contains("No guaranteed output", StringComparison.Ordinal)));
    }

    private static void SingleRecipeCanSkipAtMostOneStep()
    {
        var stats = new EffectiveArtisanRecipeStats([], [], [new("test:Bar", 1, 1)], 1_000, 3, 0, 0, 0.5);

        var result = Calculate("test:Bar", 1, stats);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(2.5), result.Expected.ProductionDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(3), result.Conservative.ProductionDuration);

        var rounded = Calculate("test:Bar", 1, stats with { RawInterval = 0.00015, Steps = 1 });
        Equal<TimeSpan?>(TimeSpan.FromTicks(2), rounded.Expected.ProductionDuration);
    }

    private static void SingleRecipeKeepsUnknownInputsSeparateFromZero()
    {
        var stats = new EffectiveArtisanRecipeStats([new("test:Ore", 1)], null,
            [new("test:Bar", 1, 1)], null, 2, 0, null, null);
        var result = Calculate("test:Bar", 2, stats);

        Equal<long?>(2, result.Expected.CraftsRequired);
        Equal<decimal?>(null, result.Expected.Materials!.Single().RequiredQuantity);
        Equal<decimal?>(2, result.Conservative.Materials!.Single().RequiredQuantity);
        Equal<decimal?>(null, result.Conservative.Materials!.Single().ShortageQuantity);
        Equal<TimeSpan?>(null, result.Expected.ProductionDuration);
        Equal<TimeSpan?>(TimeSpan.Zero, Calculate("test:Bar", 2,
            stats with { RawInterval = 0, RawStepSkipping = 0 }).Expected.ProductionDuration);
        Equal<long?>(null, Calculate("test:Bar", 2, stats with { RawDoubling = null }).Expected.CraftsRequired);
        Equal<long?>(null, Calculate("test:Bar", 2, stats with { Products = [new("test:Bar", 1, double.NaN)] }).Expected.CraftsRequired);
        Equal<long?>(null, Calculate("test:Bar", 2, null).Conservative.CraftsRequired);
    }

    private static void SingleRecipeZeroTargetRequiresNoData()
    {
        var result = Calculate("test:Bar", 0, null);
        Equal<long?>(0, result.Expected.CraftsRequired);
        Equal<decimal?>(0, result.Expected.Outputs!.Single().Quantity);
        Equal<TimeSpan?>(TimeSpan.Zero, result.Conservative.ProductionDuration);
        Equal(0, result.Conservative.DataGaps.Count);
    }

    private static void SingleRecipeReportsOutOfRangeEstimates()
    {
        var stats = new EffectiveArtisanRecipeStats([], [new("test:Coin", long.MaxValue)],
            [new("test:Bar", 1, 1)], double.MaxValue, int.MaxValue, 0, 0, 0);
        var result = Calculate("test:Bar", long.MaxValue, stats).Expected;

        Equal<long?>(long.MaxValue, result.CraftsRequired);
        Equal<TimeSpan?>(null, result.ProductionDuration);
        Equal<decimal?>(null, result.Materials!.Single().RequiredQuantity);
        Equal<long?>(null, Calculate("test:Bar", long.MaxValue,
            stats with { Products = [new("test:Bar", 1, 0.1)] }).Expected.CraftsRequired);
    }

    private static void CookingSeparatesMissingFailurePreservationAndGuaranteedSuccess()
    {
        var stats = new EffectiveArtisanRecipeStats([new("test:Fish", 1)], [],
            [new("test:Meal", 1, 1)], 1_000, 1, 0, 0.5, 0)
        {
            Cooking = new CookingOutcomeSnapshot(0.5, null)
        };
        var missingFailure = Calculate("test:Meal", 2, stats);
        Equal<long?>(4, missingFailure.Expected.CraftsRequired);
        Equal<decimal?>(null, missingFailure.Expected.Materials!.Single().RequiredQuantity);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(4), missingFailure.Expected.ProductionDuration);
        Equal<long?>(null, missingFailure.Conservative.CraftsRequired);

        var guaranteed = Calculate("test:Meal", 2, stats with { Cooking = new CookingOutcomeSnapshot(1, null) });
        Equal<decimal?>(1.5m, guaranteed.Expected.Materials!.Single().RequiredQuantity);
        Equal<decimal?>(2, guaranteed.Conservative.Materials!.Single().RequiredQuantity);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(2), guaranteed.Conservative.ProductionDuration);

        var unknown = Calculate("test:Meal", 2, stats with { Cooking = new CookingOutcomeSnapshot(null, 0) });
        Equal<long?>(null, unknown.Expected.CraftsRequired);
        Equal<long?>(null, unknown.Conservative.CraftsRequired);
        Equal(true, unknown.Expected.DataGaps.Any(gap => gap.Reason == "Cooking success chance is unavailable."));
    }

    private static void NoPreservationCookingKeepsSuccessAndDoubling()
    {
        var stats = new EffectiveArtisanRecipeStats([new("test:Fish", 2)], [new("test:Coins", 2)],
            [new("test:Meal", 1, 1)], 1_000, 1, 0.5, 0.5, 0)
        {
            Cooking = new CookingOutcomeSnapshot(0.5, 0.75)
        };
        var baseline = Calculate("test:Meal", 3, stats);
        var fullCost = Calculate("test:Meal", 3, stats, noPreservation: true);
        Equal<long?>(5, fullCost.Expected.CraftsRequired);
        Equal(baseline.Expected.CraftsRequired, fullCost.Expected.CraftsRequired);
        Equal<decimal?>(3.375m, fullCost.Expected.Outputs!.Single().Quantity);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(4.5), fullCost.Expected.ProductionDuration);
        Equal<decimal?>(5m, baseline.Expected.Materials!.Single(cost => cost.Id == "test:Fish").RequiredQuantity);
        Equal<decimal?>(null, baseline.Expected.Materials!.Single(cost => cost.Id == "test:Coins").RequiredQuantity);
        Equal(true, fullCost.Expected.Materials!.All(cost => cost.RequiredQuantity == 10));
        Equal<long?>(null, fullCost.Conservative.CraftsRequired);

        var unknownPreservation = Calculate("test:Meal", 3,
            stats with { RawPreservation = null, Cooking = new CookingOutcomeSnapshot(0.5, null) }, noPreservation: true);
        Equal(true, unknownPreservation.Expected.Materials!.All(cost => cost.RequiredQuantity == 10));
    }

    private static ProductionPlanEstimates Calculate(string itemId, long quantity, EffectiveArtisanRecipeStats? stats,
        ProductionInventory? inventory = null, bool noPreservation = false) =>
        SingleRecipeCalculator.Calculate(new(itemId, quantity), new("test:Skill", "test:Recipe", false, false, stats),
            inventory ?? new ProductionInventory(null), noPreservation);

    internal static void Equal<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new InvalidOperationException($"Expected '{expected}', got '{actual}'.");
    }

    internal static void Throws<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}.");
    }
}
