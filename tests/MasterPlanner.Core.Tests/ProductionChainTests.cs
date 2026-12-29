// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using static MasterPlanner.Core.Tests.ProductionModelTests;

using MasterPlanner.Core;

namespace MasterPlanner.Core.Tests;

internal static partial class ProductionChainTests
{
    internal static readonly (string Name, Action Run)[] Cases =
    [
        (nameof(ProgressionThresholdsRetainWholeActionCarryover), ProgressionThresholdsRetainWholeActionCarryover),
        (nameof(ProgressionProfilesChangeAfterCompletingBoundaryAction), ProgressionProfilesChangeAfterCompletingBoundaryAction),
        (nameof(CookingProgressionUsesSuccessfulXpAndProjectedProficiency), CookingProgressionUsesSuccessfulXpAndProjectedProficiency),
        (nameof(CookingOptionalConsumablesCompareCompleteRoutes), CookingOptionalConsumablesCompareCompleteRoutes),
        (nameof(CookingCarrotCakeCreditsFiniteMittsWithPartialPreparation), CookingCarrotCakeCreditsFiniteMittsWithPartialPreparation),
        (nameof(CookingPotionFamilySharesSlotsAndUsesOwnedStock), CookingPotionFamilySharesSlotsAndUsesOwnedStock),
        (nameof(MixedSourceAvailabilityPreservesParentStock), MixedSourceAvailabilityPreservesParentStock),
        (nameof(CookingOptionalBudgetRetainsCompleteIncumbent), CookingOptionalBudgetRetainsCompleteIncumbent),
        (nameof(CookingAdaptiveBudgetReservesCompletionAndSharesWork), CookingAdaptiveBudgetReservesCompletionAndSharesWork),
        (nameof(CookingProgressionRanksCompleteUnlockRoutesAndIsolatesStock), CookingProgressionRanksCompleteUnlockRoutesAndIsolatesStock),
        (nameof(CookingProgressionAccountsForFiniteEquippedSupplies), CookingProgressionAccountsForFiniteEquippedSupplies),
        (nameof(CookingProgressionBudgetsFailurePreservationAndFinalInputs), CookingProgressionBudgetsFailurePreservationAndFinalInputs),
        (nameof(CookingProgressionBankForecastIncludesCraftingAndExcludesGathering), CookingProgressionBankForecastIncludesCraftingAndExcludesGathering),
        (nameof(CookingProgressionCreditsPreparedLotsAndNeverCreditsBankStock), CookingProgressionCreditsPreparedLotsAndNeverCreditsBankStock),
        (nameof(CookingProgressionRetainsUnassistedRouteWithEquipment), CookingProgressionRetainsUnassistedRouteWithEquipment),
        (nameof(CookingProgressionPreparationReuseChecksLosingDependencies), CookingProgressionPreparationReuseChecksLosingDependencies),
        (nameof(CookingProgressionDispositionsKeepAdmissionCountersIndependent), CookingProgressionDispositionsKeepAdmissionCountersIndependent),
        (nameof(FishingLevelsCountWholeCastsAcrossAllSixTargets), FishingLevelsCountWholeCastsAcrossAllSixTargets),
        (nameof(FishingLevelsRetainCapturedUnbaitedRoute), FishingLevelsRetainCapturedUnbaitedRoute),
        (nameof(FishingLevelsRetainCapturedRewardOnlyBaitRoute), FishingLevelsRetainCapturedRewardOnlyBaitRoute),
        (nameof(FishingLevelsUseProjectedUnlocksAndKeepLockedManualAlternatives), FishingLevelsUseProjectedUnlocksAndKeepLockedManualAlternatives),
        (nameof(FishingLevelsShareBaitThroughTheLastBoostedCast), FishingLevelsShareBaitThroughTheLastBoostedCast),
        (nameof(FishingLevelsApplyProjectedStatsAfterTheFinishingCast), FishingLevelsApplyProjectedStatsAfterTheFinishingCast),
        (nameof(FishingLevelsFindAdaptiveFallbackAndKeepStableTies), FishingLevelsFindAdaptiveFallbackAndKeepStableTies),
        (nameof(RequestCatalogReuseKeepsStockAllocationsIndependent), RequestCatalogReuseKeepsStockAllocationsIndependent),
        (nameof(DependencyCollectionRetainsEffectiveAndRecursiveAlternatives), DependencyCollectionRetainsEffectiveAndRecursiveAlternatives),
        (nameof(FarmingHerbFoundationReplaysCapturedOxilymeLots), FarmingHerbFoundationReplaysCapturedOxilymeLots),
        (nameof(FarmingHerbFoundationUsesMatchingAndOccupiedPatchesTogether), FarmingHerbFoundationUsesMatchingAndOccupiedPatchesTogether),
        (nameof(FarmingHerbIntegrationSchedulesExpertShortagesAboveTheOldLimit), FarmingHerbIntegrationSchedulesExpertShortagesAboveTheOldLimit),
        (nameof(FarmingHerbFoundationWateringAndCoalmpostUseNativeModifiers), FarmingHerbFoundationWateringAndCoalmpostUseNativeModifiers),
        (nameof(FarmingHerbIntegrationBudgetsMixedCompostAndSharesStock), FarmingHerbIntegrationBudgetsMixedCompostAndSharesStock),
        (nameof(FarmingHerbFoundationSchedulesConcurrentGrowthAndSeedDependencies), FarmingHerbFoundationSchedulesConcurrentGrowthAndSeedDependencies),
        (nameof(FarmingHerbFoundationAllocatesMixedHerbsWithoutClearingUnrelatedCrops), FarmingHerbFoundationAllocatesMixedHerbsWithoutClearingUnrelatedCrops),
        (nameof(FarmingHerbIntegrationGrowsWithBankedSeedsDuringRemainingPreparation), FarmingHerbIntegrationGrowsWithBankedSeedsDuringRemainingPreparation),
        (nameof(FarmingHerbIntegrationSharesSurplusAcrossRecursiveIngredients), FarmingHerbIntegrationSharesSurplusAcrossRecursiveIngredients),
        (nameof(FarmingHerbIntegrationRanksAlternativesAndRollsBackSeedStock), FarmingHerbIntegrationRanksAlternativesAndRollsBackSeedStock),
        (nameof(FarmingHerbIntegrationPreservesPartialAndUnavailableSeedRoutes), FarmingHerbIntegrationPreservesPartialAndUnavailableSeedRoutes),
        (nameof(FarmingHerbIntegrationSharesShopLimitsAndWallet), FarmingHerbIntegrationSharesShopLimitsAndWallet),
        (nameof(FarmingHerbIntegrationReconstructsPenrilSourweedAndOxilyme), FarmingHerbIntegrationReconstructsPenrilSourweedAndOxilyme),
        (nameof(FarmingHerbIntegrationRetainsSeedNeedsForAllEightNativeDefinitions), FarmingHerbIntegrationRetainsSeedNeedsForAllEightNativeDefinitions),
        (nameof(FarmingHerbIntegrationPlansLockedPlantingsConditionally), FarmingHerbIntegrationPlansLockedPlantingsConditionally),
        (nameof(RecipeRankingAndProductionExcludeQuestGatheringRoutes), RecipeRankingAndProductionExcludeQuestGatheringRoutes),
        (nameof(RecipeRankingUsesCompleteRecursiveTimeAndNativeTieOrder), RecipeRankingUsesCompleteRecursiveTimeAndNativeTieOrder),
        (nameof(RecipeRankingIncludesFundedAstralStardust), RecipeRankingIncludesFundedAstralStardust),
        (nameof(CookingGoldRankingUsesRemainingValueAndCompletePreparation), CookingGoldRankingUsesRemainingValueAndCompletePreparation),
        (nameof(RecipeRankingExcludesLockedAndUntimedRoutesUntilStockCoversThem), RecipeRankingExcludesLockedAndUntimedRoutesUntilStockCoversThem),
        (nameof(RecipeRankingBenchmarksSmallMediumAndLarge), RecipeRankingBenchmarksSmallMediumAndLarge),
        (nameof(AgilityTechniqueTrainingCreditsCompletionAndMarkTargets), AgilityTechniqueTrainingCreditsCompletionAndMarkTargets),
        (nameof(AgilityOptimizerFundsWholeHealingOrRejectsTheCandidate), AgilityOptimizerFundsWholeHealingOrRejectsTheCandidate),
        (nameof(AgilityOptimizerComparesTimedSupplyAndRetainsManualPath), AgilityOptimizerComparesTimedSupplyAndRetainsManualPath),
        (nameof(AgilityFiniteFinalDoseChangesSkipAndCompletionXp), AgilityFiniteFinalDoseChangesSkipAndCompletionXp),
        (nameof(AgilityFiniteFoodReportsTheFullHealingShortage), AgilityFiniteFoodReportsTheFullHealingShortage),
        (nameof(AgilityFiniteFoodReportsLethalHitsDespiteStock), AgilityFiniteFoodReportsLethalHitsDespiteStock),
        (nameof(AgilityArenaProgressionChoosesFastestRouteWithoutStockLimit), AgilityArenaProgressionChoosesFastestRouteWithoutStockLimit),
        (nameof(AgilityArenaProgressionBudgetsRestartsPreservationAndWholeEntries), AgilityArenaProgressionBudgetsRestartsPreservationAndWholeEntries),
        (nameof(AgilityManualArenaForecastShowsFullRequirementsDespiteShortage), AgilityManualArenaForecastShowsFullRequirementsDespiteShortage),
        (nameof(AgilityArenaProgressionAppliesGuaranteedSuccessFilter), AgilityArenaProgressionAppliesGuaranteedSuccessFilter),
        (nameof(AgilityOverallLevelForecastUsesCompletionXpAndProjectedUnlocks), AgilityOverallLevelForecastUsesCompletionXpAndProjectedUnlocks),
        (nameof(AgilityOverallLongHorizonRetainsCompletedRoutes), AgilityOverallLongHorizonRetainsCompletedRoutes),
        (nameof(AgilityGuaranteedRouteChecksBridgesAndProjectedSwitches), AgilityGuaranteedRouteChecksBridgesAndProjectedSwitches),
        (nameof(AgilitySuccessRequirementsRespectTechniqueThresholdsAndNativeCaps), AgilitySuccessRequirementsRespectTechniqueThresholdsAndNativeCaps),
        (nameof(AgilityCappedTrapRequirementsRetainOrdinaryAndCrossTechniqueLevels), AgilityCappedTrapRequirementsRetainOrdinaryAndCrossTechniqueLevels),
        (nameof(AgilityAdaptiveSwitchesAfterSecondaryUnlockAndExcludesInvalidPaths), AgilityAdaptiveSwitchesAfterSecondaryUnlockAndExcludesInvalidPaths),
        (nameof(AgilityAdaptiveEvadingReferenceBridgesToEvadeThree), AgilityAdaptiveEvadingReferenceBridgesToEvadeThree),
        (nameof(AgilityAdaptiveBridgesProgressionCapsAndHonorsExternalPrerequisites), AgilityAdaptiveBridgesProgressionCapsAndHonorsExternalPrerequisites),
        (nameof(AgilityAdaptiveTerminatesAtSearchBounds), AgilityAdaptiveTerminatesAtSearchBounds),
        (nameof(AgilityAdaptiveRepresentativePerformance), AgilityAdaptiveRepresentativePerformance),
        (nameof(AgilityProgressionMatchesNativeJumpReferencePaths), AgilityProgressionMatchesNativeJumpReferencePaths),
        (nameof(AgilityProgressionBatchesSimultaneousXpAndUnlocks), AgilityProgressionBatchesSimultaneousXpAndUnlocks),
        (nameof(AgilityProgressionReconstructsFutureTimingAndRejectsNativeMismatch), AgilityProgressionReconstructsFutureTimingAndRejectsNativeMismatch),
        (nameof(AgilityCourseModelsRestartsRetriesAndPaidEntries), AgilityCourseModelsRestartsRetriesAndPaidEntries),
        (nameof(AgilityMarksCollectBeforeLaterFailureAndRetainAcrossRestarts), AgilityMarksCollectBeforeLaterFailureAndRetainAcrossRestarts),
        (nameof(AgilityMarksCollectThroughSkipsAndCanBeLostOnRetries), AgilityMarksCollectThroughSkipsAndCanBeLostOnRetries),
        (nameof(AgilityMarksResolveJumpingAtThresholdWithoutDoubleCounting), AgilityMarksResolveJumpingAtThresholdWithoutDoubleCounting),
        (nameof(AgilityMarksWeightMixedPlacementQuantitiesByCollectionChance), AgilityMarksWeightMixedPlacementQuantitiesByCollectionChance),
        (nameof(AgilityArenaTokensUseDeterministicNativeLots), AgilityArenaTokensUseDeterministicNativeLots),
        (nameof(AgilityArenaRankingPrefersCompleteEligibleTiming), AgilityArenaRankingPrefersCompleteEligibleTiming),
        (nameof(AgilityArenaTicketBudgetIsInvariantToXpBatches), AgilityArenaTicketBudgetIsInvariantToXpBatches),
        (nameof(AgilityTicketBudgetCoversMixedCostsAndBoundedFallback), AgilityTicketBudgetCoversMixedCostsAndBoundedFallback),
        (nameof(AgilityArenaRefreshCreditsFundedEntryOnlyOnce), AgilityArenaRefreshCreditsFundedEntryOnlyOnce),
        (nameof(AgilityAdaptivePreservesOpeningFallbackAndCancellation), AgilityAdaptivePreservesOpeningFallbackAndCancellation),
        (nameof(AgilityNativeRoundsIntervalsAndUsesDestinationSkip), AgilityNativeRoundsIntervalsAndUsesDestinationSkip),
        (nameof(AgilityArenaTokensRequireEffectiveRewardAndRefreshWhenItChanges), AgilityArenaTokensRequireEffectiveRewardAndRefreshWhenItChanges),
        (nameof(AgilityCourseUses95PercentTicketsWithoutChangingTime), AgilityCourseUses95PercentTicketsWithoutChangingTime),
        (nameof(AgilityCourseSkipsBypassIntervalsAndPreservedEntriesNeedStartingStock), AgilityCourseSkipsBypassIntervalsAndPreservedEntriesNeedStartingStock),
        (nameof(AgilityCourseKeepsUnknownTimingAndRefreshInputsDistinct), AgilityCourseKeepsUnknownTimingAndRefreshInputsDistinct),
        (nameof(ThievingEstimatesAttemptsStunsAndFiniteLockpicks), ThievingEstimatesAttemptsStunsAndFiniteLockpicks),
        (nameof(ThievingValuesIndependentLootGatesAndRoundedFortune), ThievingValuesIndependentLootGatesAndRoundedFortune),
        (nameof(ThievingShowsLemonOddsWithoutTiming), ThievingShowsLemonOddsWithoutTiming),
        (nameof(ThievingItemStatisticUsesExactOrdinaryRareSources), ThievingItemStatisticUsesExactOrdinaryRareSources),
        (nameof(ThievingItemStatisticRefreshesAcquisitionOnlyProgress), ThievingItemStatisticRefreshesAcquisitionOnlyProgress),
        (nameof(ThievingHeistCountsCompletionsWithPartialProgressSkipsAndStuns), ThievingHeistCountsCompletionsWithPartialProgressSkipsAndStuns),
        (nameof(ThievingHeistValuesOrdinaryAndCompletionLootSeparately), ThievingHeistValuesOrdinaryAndCompletionLootSeparately),
        (nameof(ThievingHeistCompletionItemShowsWeightedOddsWithoutTiming), ThievingHeistCompletionItemShowsWeightedOddsWithoutTiming),
        (nameof(ThievingKoSharesOneProcAndUsesEachSecondaryRewardProfile), ThievingKoSharesOneProcAndUsesEachSecondaryRewardProfile),
        (nameof(ThievingKoSecondaryOnlySourceCompetesInRecursiveRanking), ThievingKoSecondaryOnlySourceCompetesInRecursiveRanking),
        (nameof(RecursiveThievingYieldsUseWeightedStageAndCompletionRewards), RecursiveThievingYieldsUseWeightedStageAndCompletionRewards),
        (nameof(RecursiveThievingPreservesAccessAlternativesAndFiniteSupplies), RecursiveThievingPreservesAccessAlternativesAndFiniteSupplies),
        (nameof(RecursiveThievingRollsBackSharedPicksAndRejectsCircularSupply), RecursiveThievingRollsBackSharedPicksAndRejectsCircularSupply),
        (nameof(RecursiveThievingSharesModifierFood), RecursiveThievingSharesModifierFood),
        (nameof(ThievingPresentationUsesCapturedFoodStockAndPreparation), ThievingPresentationUsesCapturedFoodStockAndPreparation),
        (nameof(ThievingOptimizerComparesOwnedCompatibleFoodAndGear), ThievingOptimizerComparesOwnedCompatibleFoodAndGear),
        (nameof(ThievingOptimizerUsesPartialBankFundedFoodAndRejectsSlowAcquisition), ThievingOptimizerUsesPartialBankFundedFoodAndRejectsSlowAcquisition),
        (nameof(ThievingOptimizerCreditsPreparationXp), ThievingOptimizerCreditsPreparationXp),
        (nameof(ThievingPreparationXpUnlocksRemainingRoute), ThievingPreparationXpUnlocksRemainingRoute),
        (nameof(ThievingHeistFirstDropCreditsCompletedRuns), ThievingHeistFirstDropCreditsCompletedRuns),
        (nameof(RecursiveThievingFirstDropBudgetsAttemptsAndRetainsBulkYield), RecursiveThievingFirstDropBudgetsAttemptsAndRetainsBulkYield),
        (nameof(RecursiveThievingFirstDropUsesHeistStageAndCompletionChances), RecursiveThievingFirstDropUsesHeistStageAndCompletionChances),
        (nameof(EquipmentUpgradeUsesFixedBatchesAndDependencyModifiersOnly), EquipmentUpgradeUsesFixedBatchesAndDependencyModifiersOnly),
        (nameof(EquipmentUpgradeKeepsCombatUntimedAndSharesStock), EquipmentUpgradeKeepsCombatUntimedAndSharesStock),
        (nameof(EquipmentUpgradeNestedRouteSwitchReallocatesStockAndClearsPreparation), EquipmentUpgradeNestedRouteSwitchReallocatesStockAndClearsPreparation),
        (nameof(EquipmentUpgradeKeyUsesLiveChestAccessAndSharedLockpicks), EquipmentUpgradeKeyUsesLiveChestAccessAndSharedLockpicks),
        (nameof(EquipmentUpgradeRollsBackRejectedRoutesAndPreventsCycles), EquipmentUpgradeRollsBackRejectedRoutesAndPreventsCycles),
        (nameof(BeastcraftingItemStatisticUsesExactRecipeAndEffectiveOutput), BeastcraftingItemStatisticUsesExactRecipeAndEffectiveOutput),
        (nameof(MasteryObjectiveHeaderUsesNativeActivityNames), MasteryObjectiveHeaderUsesNativeActivityNames),
        (nameof(ArtisanGoldValueRoundsProductsAndUsesDoubledOutput), ArtisanGoldValueRoundsProductsAndUsesDoubledOutput),
        (nameof(SmithingLevelReservesCompetingPotionForFasterCompletion), SmithingLevelReservesCompetingPotionForFasterCompletion),
        (nameof(SmithingLevelCreditsBarPreparationAndLocksFutureRecipes), SmithingLevelCreditsBarPreparationAndLocksFutureRecipes),
        (nameof(SmithingLevelComparesDistantUnlockBeyondTheBeam), SmithingLevelComparesDistantUnlockBeyondTheBeam),
        (nameof(SmithingLevelBankToggleChangesAllocatedStockAndPreparation), SmithingLevelBankToggleChangesAllocatedStockAndPreparation),
        (nameof(SmithingLevelSharesCoalAcrossPreparedBarsAndStages), SmithingLevelSharesCoalAcrossPreparedBarsAndStages),
        (nameof(SmithingRankingRejectsChangedCandidateStockOrEquippedDoses), SmithingRankingRejectsChangedCandidateStockOrEquippedDoses),
        (nameof(SmithingRankingWithoutBankedItemsStillChecksWalletAndPotions), SmithingRankingWithoutBankedItemsStillChecksWalletAndPotions),
        (nameof(SmithingEquippedPotionHasFiniteStepCoverage), SmithingEquippedPotionHasFiniteStepCoverage),
        (nameof(SmithingLevelBudgetsPostDepletionPreservation), SmithingLevelBudgetsPostDepletionPreservation),
        (nameof(CraftingOptimizerComparesOwnedAndProcuredCombinations), CraftingOptimizerComparesOwnedAndProcuredCombinations),
        (nameof(CraftingOptimizerCreditsPreparationXpAndSingleStepPreservation), CraftingOptimizerCreditsPreparationXpAndSingleStepPreservation),
        (nameof(FletchingOptimizerUsesCombinedCoverageAndPreparationXp), FletchingOptimizerUsesCombinedCoverageAndPreparationXp),
        (nameof(FletchingFinalDoseOutputAndIndependentCarver), FletchingFinalDoseOutputAndIndependentCarver),
        (nameof(CraftingSingleStepPreservationAndRecursiveDepletion), CraftingSingleStepPreservationAndRecursiveDepletion),
        (nameof(CraftingGemFinalDoseAndChiselCombination), CraftingGemFinalDoseAndChiselCombination),
        (nameof(CraftingLevelCreditsPreparationAndFiniteStepPotions), CraftingLevelCreditsPreparationAndFiniteStepPotions),
        (nameof(ArtisanLevelCreditsExpectedPreparationWithoutRelaxingConfidence), ArtisanLevelCreditsExpectedPreparationWithoutRelaxingConfidence),
        (nameof(FletchingForecastChangesWithEffectiveStatsAndStock), FletchingForecastChangesWithEffectiveStatsAndStock),
        (nameof(SmithingStepTimingUsesEveryEligibleTick), SmithingStepTimingUsesEveryEligibleTick),
        (nameof(SmithingGoldAnvilUsesSyntheticItemCreditWithoutInventory), SmithingGoldAnvilUsesSyntheticItemCreditWithoutInventory),
        (nameof(SmithingGoldRepairKitConvertsNativeGpToFiveItemLots), SmithingGoldRepairKitConvertsNativeGpToFiveItemLots),
        (nameof(SmithingCompletionPotionPreservesTheFinalSkipAndContinues), SmithingCompletionPotionPreservesTheFinalSkipAndContinues),
        (nameof(SmithingPreparationSharesPotionDosesWithTheFinalRecipe), SmithingPreparationSharesPotionDosesWithTheFinalRecipe),
        (nameof(SmithingGpPotionUsesPostSpendRewardAndKeepsAnvilCredit), SmithingGpPotionUsesPostSpendRewardAndKeepsAnvilCredit),
        (nameof(SmithingScarstoneRetainsFinalRewardAndTimer), SmithingScarstoneRetainsFinalRewardAndTimer),
        (nameof(SmithingScarstoneAndPotionShareIndependentDepletion), SmithingScarstoneAndPotionShareIndependentDepletion),
        (nameof(SmithingScarstoneLevelCreditsFinitePreparationXp), SmithingScarstoneLevelCreditsFinitePreparationXp),
        (nameof(SmithingOptimizerComparesOwnedVariantsAndScarstone), SmithingOptimizerComparesOwnedVariantsAndScarstone),
        (nameof(SmithingOptimizerProcuresPotionsAndRejectsCircularInputs), SmithingOptimizerProcuresPotionsAndRejectsCircularInputs),
        (nameof(SmithingOptimizerUsesPartialCoverageAndSharesPreparationStock), SmithingOptimizerUsesPartialCoverageAndSharesPreparationStock),
        (nameof(RecursiveFiniteRewardBudgetsShareArtisanAndGatheringPhases), RecursiveFiniteRewardBudgetsShareArtisanAndGatheringPhases),
        (nameof(RecursiveCoveredArtisanDoublingBudgetsOutputAndRespectsFinalDose), RecursiveCoveredArtisanDoublingBudgetsOutputAndRespectsFinalDose),
        (nameof(SmithingCombinedOutputForecastCreditsSequentialDoublingPhases), SmithingCombinedOutputForecastCreditsSequentialDoublingPhases),
        (nameof(SmithingLargeCoverageDoesNotAssumeFullBoostAtMeanDepletion), SmithingLargeCoverageDoesNotAssumeFullBoostAtMeanDepletion),
        (nameof(SmithingOptimizerLevelUsesBankedScarstonesAndKeepsFixedRecipe), SmithingOptimizerLevelUsesBankedScarstonesAndKeepsFixedRecipe),
        (nameof(CopperArrowsResolvesTheFullChainAgainstInventory), CopperArrowsResolvesTheFullChainAgainstInventory),
        (nameof(StoneArrowsResolvesFletchingAndRanksGathering), StoneArrowsResolvesFletchingAndRanksGathering),
        (nameof(SharedIntermediatesReuseStockAndBatchSurplus), SharedIntermediatesReuseStockAndBatchSurplus),
        (nameof(SharedRawShortagesDoNotReuseBankStock), SharedRawShortagesDoNotReuseBankStock),
        (nameof(SharedMaterialRowsShowRemainingStock), SharedMaterialRowsShowRemainingStock),
        (nameof(ExpectedFractionalDemandKeepsCorrectCraftCounts), ExpectedFractionalDemandKeepsCorrectCraftCounts),
        (nameof(ConfidenceReservesTheFinalCraftAndMeetsTheSelectedThreshold), ConfidenceReservesTheFinalCraftAndMeetsTheSelectedThreshold),
        (nameof(ConfidenceBudgetsDoublingWithoutChangingExpectedTiming), ConfidenceBudgetsDoublingWithoutChangingExpectedTiming),
        (nameof(ConfidenceJointMithrilArrowBudgetIsMinimalAndRetainsExpectedTiming), ConfidenceJointMithrilArrowBudgetIsMinimalAndRetainsExpectedTiming),
        (nameof(ConfidenceSeparatesCookingPreservationOnSuccessAndFailure), ConfidenceSeparatesCookingPreservationOnSuccessAndFailure),
        (nameof(ConfidenceBudgetsBottlesAndCountsMultiStageRecipesOnce), ConfidenceBudgetsBottlesAndCountsMultiStageRecipesOnce),
        (nameof(ConfidenceSharesOnlyDependableRecursiveSurplus), ConfidenceSharesOnlyDependableRecursiveSurplus),
        (nameof(ConfidenceIdentifiesUnsupportedAcquisition), ConfidenceIdentifiesUnsupportedAcquisition),
        (nameof(ConfidenceNoPreservationBudgetsFailedCookingAttemptsRecursively), ConfidenceNoPreservationBudgetsFailedCookingAttemptsRecursively),
        (nameof(ConfidenceNoPreservationDoesNotChangeAnIndependentRecipeRisk), ConfidenceNoPreservationDoesNotChangeAnIndependentRecipeRisk),
        (nameof(RecursiveStartingStockIsRequiredAndPreservedStockIsReused), RecursiveStartingStockIsRequiredAndPreservedStockIsReused),
        (nameof(NoPreservationSpendsFullCostsThroughoutSharedBranches), NoPreservationSpendsFullCostsThroughoutSharedBranches),
        (nameof(NoPreservationRefreshTracksOnlyRelevantModifiers), NoPreservationRefreshTracksOnlyRelevantModifiers),
        (nameof(NativeBankBalancesDriveShortagesAndRefresh), NativeBankBalancesDriveShortagesAndRefresh),
        (nameof(ShopBucketOfSandAllocatesGoldAndHasNoPurchaseTime), ShopBucketOfSandAllocatesGoldAndHasNoPurchaseTime),
        (nameof(CrossMethodShopRanksSandPurchaseAndBoundedCombinations), CrossMethodShopRanksSandPurchaseAndBoundedCombinations),
        (nameof(ChainmailGearRanksBankFundedLeatherAndPreservesCowhideAllocation), ChainmailGearRanksBankFundedLeatherAndPreservesCowhideAllocation),
        (nameof(MixedAcquisitionCraftsNestedBankFundedIntermediates), MixedAcquisitionCraftsNestedBankFundedIntermediates),
        (nameof(CrossMethodShopIncludesRecursiveCostsAndRestoresRejectedAllocations), CrossMethodShopIncludesRecursiveCostsAndRestoresRejectedAllocations),
        (nameof(FiremakingOptimizationCombinesThreeSlotsAndBuysPartialCoverage), FiremakingOptimizationCombinesThreeSlotsAndBuysPartialCoverage),
        (nameof(FiremakingOptimizationCreditsTimedPreparationXp), FiremakingOptimizationCreditsTimedPreparationXp),
        (nameof(FiremakingFiniteSuppliesRetainTheirFinalBurn), FiremakingFiniteSuppliesRetainTheirFinalBurn),
        (nameof(FiremakingFiniteRewardKeepsWholeLotStoppingTime), FiremakingFiniteRewardKeepsWholeLotStoppingTime),
        (nameof(FiremakingFiniteFireflyLotsFollowTheCompletedTimer), FiremakingFiniteFireflyLotsFollowTheCompletedTimer),
        (nameof(FiremakingBurnRecipeCountsBurnsAndGathersMissingLogs), FiremakingBurnRecipeCountsBurnsAndGathersMissingLogs),
        (nameof(GatheringMasteryCountsCompletedActionsWithoutRewardStock), GatheringMasteryCountsCompletedActionsWithoutRewardStock),
        (nameof(GatheringMasteryFishingCountsAnyCatchAndBudgetsBait), GatheringMasteryFishingCountsAnyCatchAndBudgetsBait),
        (nameof(GatheringMasteryHuntingUsesCapturesAndFiniteTraps), GatheringMasteryHuntingUsesCapturesAndFiniteTraps),
        (nameof(FiremakingItemGainedUsesEffectiveChanceOnce), FiremakingItemGainedUsesEffectiveChanceOnce),
        (nameof(FiremakingEventAcquisitionUsesNativeLotsAndDoesNotCreditSurplus), FiremakingEventAcquisitionUsesNativeLotsAndDoesNotCreditSurplus),
        (nameof(FiremakingRewardTimingStopsOnWholeLots), FiremakingRewardTimingStopsOnWholeLots),
        (nameof(CookingLevelSwitchesAtSupplyDepletion), CookingLevelSwitchesAtSupplyDepletion),
        (nameof(StepArtisanLevelsComparePreparationAtDepletion), StepArtisanLevelsComparePreparationAtDepletion),
        (nameof(FiremakingLevelSwitchesAtConsumableDepletion), FiremakingLevelSwitchesAtConsumableDepletion),
        (nameof(FiremakingLevelCarriesXpAndCraftsFromSharedBankedInputs), FiremakingLevelCarriesXpAndCraftsFromSharedBankedInputs),
        (nameof(FiremakingLevelBankedForecastExcludesShopsAndExternalSources), FiremakingLevelBankedForecastExcludesShopsAndExternalSources),
        (nameof(FiremakingLevel80RetainsFasterUnlockRouteWithBankedLogs), FiremakingLevel80RetainsFasterUnlockRouteWithBankedLogs),
        (nameof(FiremakingLevel99RetainsFasterUnlockRouteWithBankedLogs), FiremakingLevel99RetainsFasterUnlockRouteWithBankedLogs),
        (nameof(BlessedLogPrefersAccessibleUntimedCombatOverLockedCarpenter), BlessedLogPrefersAccessibleUntimedCombatOverLockedCarpenter),
        (nameof(NoPreservationOrDoublingBudgetsRecursivelyAndRetainsTheNativeEta), NoPreservationOrDoublingBudgetsRecursivelyAndRetainsTheNativeEta),
        (nameof(FiremakingRecommendationRespondsToAlternatesAndUsesCompleteRoutes), FiremakingRecommendationRespondsToAlternatesAndUsesCompleteRoutes),
        (nameof(FiremakingLockedRecipesUseBaseAndMissingLiveRewardsStayUnavailable), FiremakingLockedRecipesUseBaseAndMissingLiveRewardsStayUnavailable),
        (nameof(ShopPackOfVialsResolvesTheWoodcuttingPotionChain), ShopPackOfVialsResolvesTheWoodcuttingPotionChain),
        (nameof(ShopBatchesAndWalletAreSharedBetweenBranches), ShopBatchesAndWalletAreSharedBetweenBranches),
        (nameof(ShopRankingRollsBackFailedCostsAndRespectsPinnedRecipes), ShopRankingRollsBackFailedCostsAndRespectsPinnedRecipes),
        (nameof(CyclesAreReportedWithoutCreditingOutputs), CyclesAreReportedWithoutCreditingOutputs),
        (nameof(LockedRecipesUseEffectiveStatsAndMissingUnlockedWrappersStayUnavailable), LockedRecipesUseEffectiveStatsAndMissingUnlockedWrappersStayUnavailable),
        (nameof(LockedHeadlessBoltPackUsesBaseDataAndShowsOnlyNeededPrerequisites), LockedHeadlessBoltPackUsesBaseDataAndShowsOnlyNeededPrerequisites),
        (nameof(LockedBaseCookingAndBrewingLeaveUnknownMechanicsUnavailable), LockedBaseCookingAndBrewingLeaveUnknownMechanicsUnavailable),
        (nameof(DependencyFallbackRestoresAllSharedAllocations), DependencyFallbackRestoresAllSharedAllocations),
        (nameof(DependencyFallbackWithNoViableRouteKeepsFirstFailureAndSelectedObjective), DependencyFallbackWithNoViableRouteKeepsFirstFailureAndSelectedObjective),
        (nameof(DependencyFallbackPrefersResolvedInputsButKeepsConditionalPlans), DependencyFallbackPrefersResolvedInputsButKeepsConditionalPlans),
        (nameof(HeadlessBoltPackRequiresSmithing50AndIridanMajor2), HeadlessBoltPackRequiresSmithing50AndIridanMajor2),
        (nameof(LockedSelectedRecipeDoesNotSwitchToAnUnlockedAlternative), LockedSelectedRecipeDoesNotSwitchToAnUnlockedAlternative),
        (nameof(UnavailableInputsAndBalancesAreNotZero), UnavailableInputsAndBalancesAreNotZero),
        (nameof(WoodcuttingShortageAddsExpectedAndConservativePreparation), WoodcuttingShortageAddsExpectedAndConservativePreparation),
        (nameof(WoodcuttingGoldValuesPrimaryAndAllIncidentalRewards), WoodcuttingGoldValuesPrimaryAndAllIncidentalRewards),
        (nameof(WoodcuttingGoldRanksTheWholeTargetWithFiniteOvergrowth), WoodcuttingGoldRanksTheWholeTargetWithFiniteOvergrowth),
        (nameof(WoodcuttingSticksRankTheFullTargetWithFiniteBoosts), WoodcuttingSticksRankTheFullTargetWithFiniteBoosts),
        (nameof(WoodcuttingSticksDoubleTheFinalBoostedHitOnce), WoodcuttingSticksDoubleTheFinalBoostedHitOnce),
        (nameof(WoodcuttingSticksSpendOvergrowthEvenWhenTheFinishingHitMisses), WoodcuttingSticksSpendOvergrowthEvenWhenTheFinishingHitMisses),
        (nameof(WoodcuttingSticksUseEffectiveChanceTimingAndOrdinaryDoubling), WoodcuttingSticksUseEffectiveChanceTimingAndOrdinaryDoubling),
        (nameof(WoodcuttingSticksBoundLargeForecastsAndPreserveScope), WoodcuttingSticksBoundLargeForecastsAndPreserveScope),
        (nameof(WoodcuttingLevelsCarryWholeCutXpAcrossUnlocks), WoodcuttingLevelsCarryWholeCutXpAcrossUnlocks),
        (nameof(WoodcuttingLevelSwitchesAtDepletion), WoodcuttingLevelSwitchesAtDepletion),
        (nameof(WoodcuttingLevelsPreserveExternalGatesAndFixedFallback), WoodcuttingLevelsPreserveExternalGatesAndFixedFallback),
        (nameof(WoodcuttingLevelGatesRespectNativeAlternatives), WoodcuttingLevelGatesRespectNativeAlternatives),
        (nameof(WoodcuttingLastOvergrowthStackBoostsTheFinishingHitAndCut), WoodcuttingLastOvergrowthStackBoostsTheFinishingHitAndCut),
        (nameof(WoodcuttingOvergrowthIsPerBushAndSharedAcrossDependencies), WoodcuttingOvergrowthIsPerBushAndSharedAcrossDependencies),
        (nameof(WoodcuttingFutureOvergrowthFollowsScheduledTreeWork), WoodcuttingFutureOvergrowthFollowsScheduledTreeWork),
        (nameof(WoodcuttingRejectedTreeWorkDoesNotGenerateOvergrowth), WoodcuttingRejectedTreeWorkDoesNotGenerateOvergrowth),
        (nameof(WoodcuttingRejectedDependencyRouteRestoresOvergrowth), WoodcuttingRejectedDependencyRouteRestoresOvergrowth),
        (nameof(WoodcuttingWeakSpotUsesRoundedDownTotalDamage), WoodcuttingWeakSpotUsesRoundedDownTotalDamage),
        (nameof(WoodcuttingCombinesNativeDamageRolls), WoodcuttingCombinesNativeDamageRolls),
        (nameof(WoodcuttingFiniteSuppliesCarryHpAndAllocateAcrossStages), WoodcuttingFiniteSuppliesCarryHpAndAllocateAcrossStages),
        (nameof(WoodcuttingFiniteFinalHitRetainsOvergrowthButExpiresBeforeCutReward), WoodcuttingFiniteFinalHitRetainsOvergrowthButExpiresBeforeCutReward),
        (nameof(WoodcuttingOptimizerComparesOwnedAndProcurement), WoodcuttingOptimizerComparesOwnedAndProcurement),
        (nameof(RecursiveWoodcuttingComparesWholeParent), RecursiveWoodcuttingComparesWholeParent),
        (nameof(RecursiveFishingUsesOwnedPotionAndPreservesPriority), RecursiveFishingUsesOwnedPotionAndPreservesPriority),
        (nameof(RecursiveFishingRetainsFiniteCookingParentSupply), RecursiveFishingRetainsFiniteCookingParentSupply),
        (nameof(RecursiveFireflyComparesEventSupply), RecursiveFireflyComparesEventSupply),
        (nameof(RecursiveArtisanUsesBankedRunePotionAndSharesStock), RecursiveArtisanUsesBankedRunePotionAndSharesStock),
        (nameof(RecursiveThievingComparesItemYieldWithOwnedPotion), RecursiveThievingComparesItemYieldWithOwnedPotion),
        (nameof(WoodcuttingOptimizerCreditsProcurementXpAndOvergrowth), WoodcuttingOptimizerCreditsProcurementXpAndOvergrowth),
        (nameof(WoodcuttingDistinguishesMissingChancesFromZero), WoodcuttingDistinguishesMissingChancesFromZero),
        (nameof(MiningUsesEarlyBreakChanceAndMinimumProgress), MiningUsesEarlyBreakChanceAndMinimumProgress),
        (nameof(MiningTopazVeinStacksExtraProductsDoublingAndShatter), MiningTopazVeinStacksExtraProductsDoublingAndShatter),
        (nameof(MiningGoldValuesBreaksAndAllKnownHitRewards), MiningGoldValuesBreaksAndAllKnownHitRewards),
        (nameof(MiningSightingsLogsBudgetEveryHitAndRefreshBothBalances), MiningSightingsLogsBudgetEveryHitAndRefreshBothBalances),
        (nameof(MiningSightingsLogsAreSharedAcrossDependenciesAndRollback), MiningSightingsLogsAreSharedAcrossDependenciesAndRollback),
        (nameof(MiningInsufficientLogsAllowAnotherGatheringRoute), MiningInsufficientLogsAllowAnotherGatheringRoute),
        (nameof(MiningDistinguishesMissingModifiersFromZero), MiningDistinguishesMissingModifiersFromZero),
        (nameof(MiningGeodesUsePerHitStoppingTimeAndIgnoreExistingStock), MiningGeodesUsePerHitStoppingTimeAndIgnoreExistingStock),
        (nameof(MiningGeodeRecommendationUsesCapturedHitRate), MiningGeodeRecommendationUsesCapturedHitRate),
        (nameof(MiningRecommendationRejectsInsufficientLogsAndLockedRocks), MiningRecommendationRejectsInsufficientLogsAndLockedRocks),
        (nameof(MiningRetainsProspectingAcrossFinalDoseAndSightingsRefill), MiningRetainsProspectingAcrossFinalDoseAndSightingsRefill),
        (nameof(MiningTrainingProjectsUnlocksAndRetainsManualRock), MiningTrainingProjectsUnlocksAndRetainsManualRock),
        (nameof(MiningBankedLogsFundSeparateRoutesAndStopAtExhaustion), MiningBankedLogsFundSeparateRoutesAndStopAtExhaustion),
        (nameof(MiningLevelKeepsLateUnlockWhenSearchBudgetIsCrowded), MiningLevelKeepsLateUnlockWhenSearchBudgetIsCrowded),
        (nameof(MiningGoldRanksFundedSightingsPrefixesAgainstOrdinaryRoute), MiningGoldRanksFundedSightingsPrefixesAgainstOrdinaryRoute),
        (nameof(MiningRankingIdentifiesUntimedRocksOnly), MiningRankingIdentifiesUntimedRocksOnly),
        (nameof(MiningTrainingUsesFinalDoseAndEffectiveShatterXp), MiningTrainingUsesFinalDoseAndEffectiveShatterXp),
        (nameof(MiningConsumableBalancesAreSharedAcrossAcquisition), MiningConsumableBalancesAreSharedAcrossAcquisition),
        (nameof(MiningFiniteCombinationRetainsFinalRewardsAndTimer), MiningFiniteCombinationRetainsFinalRewardsAndTimer),
        (nameof(MiningFiniteNailsCarryFinalProspectingAndShareLogs), MiningFiniteNailsCarryFinalProspectingAndShareLogs),
        (nameof(MiningFiniteCombinationCarriesAcrossLevelAndAcquisition), MiningFiniteCombinationCarriesAcrossLevelAndAcquisition),
        (nameof(MiningLevelSwitchesAtDepletion), MiningLevelSwitchesAtDepletion),
        (nameof(MiningFiniteGeodeRewardStopsWhenEffectExpires), MiningFiniteGeodeRewardStopsWhenEffectExpires),
        (nameof(MiningOptimizerProbesLowerFundedBatch), MiningOptimizerProbesLowerFundedBatch),
        (nameof(WoodcuttingOptimizerProbesLowerFundedBatch), WoodcuttingOptimizerProbesLowerFundedBatch),
        (nameof(CookingOptimizerProbesIntermediateFundedStock), CookingOptimizerProbesIntermediateFundedStock),
        (nameof(RecursivePilotComparesRabbitFurParentDuration), RecursivePilotComparesRabbitFurParentDuration),
        (nameof(RecursivePilotComparesSushiParentDuration), RecursivePilotComparesSushiParentDuration),
        (nameof(RecursivePilotComparesRuniteParentDuration), RecursivePilotComparesRuniteParentDuration),
        (nameof(SmithingOptimizerProbesIntermediateFundedStock), SmithingOptimizerProbesIntermediateFundedStock),
        (nameof(MiningOptimizerComparesProcurementAndPartialCoverage), MiningOptimizerComparesProcurementAndPartialCoverage),
        (nameof(MiningOptimizerCombinesOwnedSuppliesForLevelAndGold), MiningOptimizerCombinesOwnedSuppliesForLevelAndGold),
        (nameof(MiningOptimizerUsesSuperPotionForGeodes), MiningOptimizerUsesSuperPotionForGeodes),
        (nameof(MiningOptimizerCreditsProcurementXp), MiningOptimizerCreditsProcurementXp),
        (nameof(CookingOptimizerCreditsProcurementXp), CookingOptimizerCreditsProcurementXp),
        (nameof(GatheredSurplusAndBankStockAreSharedAcrossBranches), GatheredSurplusAndBankStockAreSharedAcrossBranches),
        (nameof(ExpectedGatheringExcessIsNotAvailableToSiblings), ExpectedGatheringExcessIsNotAvailableToSiblings),
        (nameof(FiremakingLedgerCarriesDependableBatchExcessAcrossUnlock), FiremakingLedgerCarriesDependableBatchExcessAcrossUnlock),
        (nameof(WoodcuttingInstantCutReducesExpectedHits), WoodcuttingInstantCutReducesExpectedHits),
        (nameof(WoodcuttingDamageCapsOverkillAndStopsOnPartialTree), WoodcuttingDamageCapsOverkillAndStopsOnPartialTree),
        (nameof(UnsupportedGatheringDataDoesNotBecomeAnEstimate), UnsupportedGatheringDataDoesNotBecomeAnEstimate),
        (nameof(GatheringCatalogPrefersDedicatedSourcesAndKeepsTheirIdentity), GatheringCatalogPrefersDedicatedSourcesAndKeepsTheirIdentity),
        (nameof(GatheringCatalogSeparatesUnlocksWrappersAndPassiveFallback), GatheringCatalogSeparatesUnlocksWrappersAndPassiveFallback),
        (nameof(HuntingFeathersIncludesSurveyTrappingAndRetracking), HuntingFeathersIncludesSurveyTrappingAndRetracking),
        (nameof(HuntingUsesEffectiveMinimumAndRefreshesAtLevelChange), HuntingUsesEffectiveMinimumAndRefreshesAtLevelChange),
        (nameof(HuntingProgressionKeepsTargetsAndCreditsSkipActionsOnce), HuntingProgressionKeepsTargetsAndCreditsSkipActionsOnce),
        (nameof(HuntingProgressionScratchResetsAfterCancellation), HuntingProgressionScratchResetsAfterCancellation),
        (nameof(HuntingItemMemoKeepsFundingAndCaptureCountsSeparate), HuntingItemMemoKeepsFundingAndCaptureCountsSeparate),
        (nameof(HuntingItemMemoReplacesOldestEntryAtCapacity), HuntingItemMemoReplacesOldestEntryAtCapacity),
        (nameof(HuntingItemCutoffProofPreservesBoundaryAndOtherSolverModes), HuntingItemCutoffProofPreservesBoundaryAndOtherSolverModes),
        (nameof(HuntingItemCutoffProofRejectsTerminalCapturesAndFixedTails), HuntingItemCutoffProofRejectsTerminalCapturesAndFixedTails),
        (nameof(HuntingProgressionTracksDiscoveryAndBaitThroughFailure), HuntingProgressionTracksDiscoveryAndBaitThroughFailure),
        (nameof(HuntingProgressionBoundsWorkAndRefreshesOnXp), HuntingProgressionBoundsWorkAndRefreshesOnXp),
        (nameof(SkillLevelMaterialsConsolidateWithoutCountingTransfers), SkillLevelMaterialsConsolidateWithoutCountingTransfers),
        (nameof(RunecraftingLevelMaterialsAttributeTrainingAndPreparation), RunecraftingLevelMaterialsAttributeTrainingAndPreparation),
        (nameof(HuntingLevelSkullButterflyLateGameForecast), HuntingLevelSkullButterflyLateGameForecast),
        (nameof(HuntingLevelReturnsToTrainedAnimalAndSharesStock), HuntingLevelReturnsToTrainedAnimalAndSharesStock),
        (nameof(HuntingFailureFreeFixedLevelUsesTimeAndSuppliesFromAllHunts), HuntingFailureFreeFixedLevelUsesTimeAndSuppliesFromAllHunts),
        (nameof(HuntingFailureFreeRabbitMatchesCapturedSetupAndOptionalBait), HuntingFailureFreeRabbitMatchesCapturedSetupAndOptionalBait),
        (nameof(HuntingFailureFreeNonqualifyingHuntsAdvanceDiscoveryAndJournal), HuntingFailureFreeNonqualifyingHuntsAdvanceDiscoveryAndJournal),
        (nameof(HuntingFailureFreeBoundedApproximationBatchesExpectedCredits), HuntingFailureFreeBoundedApproximationBatchesExpectedCredits),
        (nameof(HuntingBaitRequiredPricesEveryAttemptWithBaitIndependentOfStock), HuntingBaitRequiredPricesEveryAttemptWithBaitIndependentOfStock),
        (nameof(HuntingBaitRequiredUsesProgressionInExactAndBoundedForecasts), HuntingBaitRequiredUsesProgressionInExactAndBoundedForecasts),
        (nameof(HuntingRankingEvaluatesEligibleMethodsWithFiniteBaitAndTrapShortages), HuntingRankingEvaluatesEligibleMethodsWithFiniteBaitAndTrapShortages),
        (nameof(HuntingPreparationBudgetsBaitAndSharesRecursiveStock), HuntingPreparationBudgetsBaitAndSharesRecursiveStock),
        (nameof(HuntingPotionFinishesTheFinalBoostedCapture), HuntingPotionFinishesTheFinalBoostedCapture),
        (nameof(HuntingFiniteEquipmentDepletesIndependently), HuntingFiniteEquipmentDepletesIndependently),
        (nameof(HuntingOptimizerComparesCompatibleOwnedEquipment), HuntingOptimizerComparesCompatibleOwnedEquipment),
        (nameof(HuntingOptimizerCreditsPreparationXpAndAnimalJournal), HuntingOptimizerCreditsPreparationXpAndAnimalJournal),
        (nameof(HuntingRankingRequiresCurrentRecursiveAccessForTrapShortages), HuntingRankingRequiresCurrentRecursiveAccessForTrapShortages),
        (nameof(HuntingRankingCancelsAndRejectsObsoleteOpenings), HuntingRankingCancelsAndRejectsObsoleteOpenings),
        (nameof(HuntingGoldIntegratesRoundedPrimaryQuantities), HuntingGoldIntegratesRoundedPrimaryQuantities),
        (nameof(HuntingGoldIncludesCappedSurveyAndOrdinaryAndRareDoubling), HuntingGoldIncludesCappedSurveyAndOrdinaryAndRareDoubling),
        (nameof(HuntingGoldRetainsRareSelectionAndUpdatesRewardsDuringRetries), HuntingGoldRetainsRareSelectionAndUpdatesRewardsDuringRetries),
        (nameof(HuntingGoldWeightsBlackSpiritBoxDoublingByFailureStreak), HuntingGoldWeightsBlackSpiritBoxDoublingByFailureStreak),
        (nameof(HuntingCapsSurveysAndAveragesInclusiveSkipRolls), HuntingCapsSurveysAndAveragesInclusiveSkipRolls),
        (nameof(HuntingReattemptsSkipRetrackingWithoutChangingTrapBudget), HuntingReattemptsSkipRetrackingWithoutChangingTrapBudget),
        (nameof(HuntingUndiscoveredKeepsSupplyButLeavesTimingUnavailable), HuntingUndiscoveredKeepsSupplyButLeavesTimingUnavailable),
        (nameof(HuntingBasicTrapDefinitionsRestoreEstimates), HuntingBasicTrapDefinitionsRestoreEstimates),
        (nameof(HuntingNormalizesActiveFailureStreakForTheWholePlan), HuntingNormalizesActiveFailureStreakForTheWholePlan),
        (nameof(HuntingRebuildsCappedChanceFromUnclampedTotals), HuntingRebuildsCappedChanceFromUnclampedTotals),
        (nameof(HuntingSetupSelectionPrefersManualNativeThenBasic), HuntingSetupSelectionPrefersManualNativeThenBasic),
        (nameof(HuntingBasicTrapWorksWithoutNativeSelectionOrStock), HuntingBasicTrapWorksWithoutNativeSelectionOrStock),
        (nameof(HuntingSetupSubstitutesBeforeClampingAndSupportsTrapless), HuntingSetupSubstitutesBeforeClampingAndSupportsTrapless),
        (nameof(HuntingSetupPreservesAnimalFamilyInBothDirections), HuntingSetupPreservesAnimalFamilyInBothDirections),
        (nameof(HuntingSetupRejectsNativeStatMismatches), HuntingSetupRejectsNativeStatMismatches),
        (nameof(HuntingShowsAcquisitionPrerequisitesOnlyForMissingTraps), HuntingShowsAcquisitionPrerequisitesOnlyForMissingTraps),
        (nameof(HuntingFailureBonusSeparatesMissingAndUnrelatedModifiers), HuntingFailureBonusSeparatesMissingAndUnrelatedModifiers),
        (nameof(HuntingAccumulatesFailureBonusAndBudgetsFiniteBait), HuntingAccumulatesFailureBonusAndBudgetsFiniteBait),
        (nameof(HuntingBaitIntervalsComposeAndMatchNativeEndpoints), HuntingBaitIntervalsComposeAndMatchNativeEndpoints),
        (nameof(HuntingBaitExhaustionUsesAttemptDistribution), HuntingBaitExhaustionUsesAttemptDistribution),
        (nameof(HuntingBaitSharesStockWithIngredientsAndFishing), HuntingBaitSharesStockWithIngredientsAndFishing),
        (nameof(HuntingPreservationRespectsStartingSupplyAndNoPreservation), HuntingPreservationRespectsStartingSupplyAndNoPreservation),
        (nameof(HuntingLeavesUnresolvedInputsUntimed), HuntingLeavesUnresolvedInputsUntimed),
        (nameof(HuntingSharesFiniteTrapsAcrossBranchesAndRefreshesWithStock), HuntingSharesFiniteTrapsAcrossBranchesAndRefreshesWithStock),
        (nameof(HuntingRecursiveSetupRanksCompletePreparationFromSharedStock), HuntingRecursiveSetupRanksCompletePreparationFromSharedStock),
        (nameof(FishingWeightsYieldAndUsesTheEffectiveIntervalRange), FishingWeightsYieldAndUsesTheEffectiveIntervalRange),
        (nameof(FishingPriorityRetriesNonPriorityOutcomesOnce), FishingPriorityRetriesNonPriorityOutcomesOnce),
        (nameof(FishingJunkRerollSelectsFishDirectly), FishingJunkRerollSelectsFishDirectly),
        (nameof(FishingGoldValuesTheFinalDrawAndOrderedSpecials), FishingGoldValuesTheFinalDrawAndOrderedSpecials),
        (nameof(FishingOptimizerRanksOwnedAndTimedPartialSupplies), FishingOptimizerRanksOwnedAndTimedPartialSupplies),
        (nameof(FishingOptimizerConsidersIntermediateBankFundedRockyShoresBait), FishingOptimizerConsidersIntermediateBankFundedRockyShoresBait),
        (nameof(FishingOptimizerCreditsPreparationXpAndUnlocks), FishingOptimizerCreditsPreparationXpAndUnlocks),
        (nameof(FishingFinitePotionAndBaitDepleteIndependently), FishingFinitePotionAndBaitDepleteIndependently),
        (nameof(FishingLevelPotionExpiresBeforeNextCast), FishingLevelPotionExpiresBeforeNextCast),
        (nameof(FishingLevelSwitchesAtDepletion), FishingLevelSwitchesAtDepletion),
        (nameof(FishingGoldUsesFiniteBaitAndRefreshesBothRewardTables), FishingGoldUsesFiniteBaitAndRefreshesBothRewardTables),
        (nameof(FishingGoldRecommendationComparesTheCompleteFiniteBaitTrip), FishingGoldRecommendationComparesTheCompleteFiniteBaitTrip),
        (nameof(FishingBaitReconstructionChecksNativeChanceWithClamps), FishingBaitReconstructionChecksNativeChanceWithClamps),
        (nameof(FishingBaitSelectorKeepsCompatibleOverridesAndDefaultsToNative), FishingBaitSelectorKeepsCompatibleOverridesAndDefaultsToNative),
        (nameof(FishingBaitCreditsOnlyGuaranteedCoverage), FishingBaitCreditsOnlyGuaranteedCoverage),
        (nameof(FishingBaitCoverageIsSharedAcrossIngredients), FishingBaitCoverageIsSharedAcrossIngredients),
        (nameof(FishingAcquisitionRanksTheMackerelShortageInHerblore), FishingAcquisitionRanksTheMackerelShortageInHerblore),
        (nameof(FishingFirstArrivalCanChangeRecursiveRecommendation), FishingFirstArrivalCanChangeRecursiveRecommendation),
        (nameof(FishingAcquisitionRefinesOverlappingBounds), FishingAcquisitionRefinesOverlappingBounds),
        (nameof(FishingAcquisitionRanksUnroundedDurationsAndKeepsDeterministicTies), FishingAcquisitionRanksUnroundedDurationsAndKeepsDeterministicTies),
        (nameof(FishingAcquisitionRanksWithSharedBaitAndReservesOnlyTheWinner), FishingAcquisitionRanksWithSharedBaitAndReservesOnlyTheWinner),
        (nameof(FishingAcquisitionRollsBackRejectedDependencyBait), FishingAcquisitionRollsBackRejectedDependencyBait),
        (nameof(FishingAcquisitionPreservesManualLockedAndUntimedAlternatives), FishingAcquisitionPreservesManualLockedAndUntimedAlternatives),
        (nameof(LockedAcquisitionPrefersRecursiveBasicSnare), LockedAcquisitionPrefersRecursiveBasicSnare),
        (nameof(LockedAcquisitionPrefersTunaRunToSunlitStretch), LockedAcquisitionPrefersTunaRunToSunlitStretch),
        (nameof(LockedAcquisitionWeighsTrainingAgainstTheFullShortage), LockedAcquisitionWeighsTrainingAgainstTheFullShortage),
        (nameof(LockedAcquisitionComparesProductionGatheringAndShops), LockedAcquisitionComparesProductionGatheringAndShops),
        (nameof(GuaranteedFishingUsesMinimumYieldAndMaximumInterval), GuaranteedFishingUsesMinimumYieldAndMaximumInterval),
        (nameof(FishingLeavesUnsupportedOutcomesAndMissingIntervalsUnavailable), FishingLeavesUnsupportedOutcomesAndMissingIntervalsUnavailable),
        (nameof(ShimmeringDepthsFishingUsesTheOrdinaryCatchTable), ShimmeringDepthsFishingUsesTheOrdinaryCatchTable),
        (nameof(CookingAttemptsIncludeFishingPreparationAndFailurePreservation), CookingAttemptsIncludeFishingPreparationAndFailurePreservation),
        (nameof(GlowfinMasteryTargetsCookedOutputAndUsesFishingForShortages), GlowfinMasteryTargetsCookedOutputAndUsesFishingForShortages),
        (nameof(CookingCategoryPlansUseSelectedRecipeAndKeepLockedChoices), CookingCategoryPlansUseSelectedRecipeAndKeepLockedChoices),
        (nameof(HerblorePlansPartialBatchesAndRecursivePerBottleCosts), HerblorePlansPartialBatchesAndRecursivePerBottleCosts),
        (nameof(HerbloreLevelSizesProductionUnlockFromDependableOutput), HerbloreLevelSizesProductionUnlockFromDependableOutput),
        (nameof(HerbloreLevelSwitchesAfterAssistedBatch), HerbloreLevelSwitchesAfterAssistedBatch),
        (nameof(HerbloreLevelUsesProducedGatesAndCarriesFinalDose), HerbloreLevelUsesProducedGatesAndCarriesFinalDose),
        (nameof(HerbloreRankingPrefersCompletePreparationAndFiniteBrewing), HerbloreRankingPrefersCompletePreparationAndFiniteBrewing),
        (nameof(HerbloreOptimizerCreditsSequentialBrewingAndPreparationXp), HerbloreOptimizerCreditsSequentialBrewingAndPreparationXp),
        (nameof(HerbloreCatalystFinalDoseAndIndependentBatchTiming), HerbloreCatalystFinalDoseAndIndependentBatchTiming),
        (nameof(HerblorePreparationTimesCapturedDawnsteelBarRoute), HerblorePreparationTimesCapturedDawnsteelBarRoute),
        (nameof(HerblorePreparationAcquiresRabbitTraps), HerblorePreparationAcquiresRabbitTraps),
        (nameof(HerbloreUsesKnownInputsWithoutInventingBatchTiming), HerbloreUsesKnownInputsWithoutInventingBatchTiming),
        (nameof(HerbloreRecipeEligibilityMatchesCategoryGroupAndPotency), HerbloreRecipeEligibilityMatchesCategoryGroupAndPotency),
        (nameof(EquipmentMasteryPlansOneCraftOrShopPurchase), EquipmentMasteryPlansOneCraftOrShopPurchase),
        (nameof(ArtisanCreateRecipeMasteryAppliesAllFiltersAndCountsCompletions), ArtisanCreateRecipeMasteryAppliesAllFiltersAndCountsCompletions),
        (nameof(ArtisanCreateRecipeMasteryCanCountProducedItems), ArtisanCreateRecipeMasteryCanCountProducedItems),
        (nameof(TaggedRunecraftingMasteryUsesTagMembershipAndEffectiveRuneOutput), TaggedRunecraftingMasteryUsesTagMembershipAndEffectiveRuneOutput),
        (nameof(TaggedRunecraftingMasteryKeepsEquipmentCreditAndRunePacksDistinct), TaggedRunecraftingMasteryKeepsEquipmentCreditAndRunePacksDistinct),
        (nameof(RunecraftingPotionRetainsBoostedFinalDoseAndDoublesOutput), RunecraftingPotionRetainsBoostedFinalDoseAndDoublesOutput),
        (nameof(RunecraftingPackUsesFinalDoseAndCountsOnlyTargetRune), RunecraftingPackUsesFinalDoseAndCountsOnlyTargetRune),
        (nameof(RunecraftingRunegrafterSharesFinalRewardAndDepletesIndependently), RunecraftingRunegrafterSharesFinalRewardAndDepletesIndependently),
        (nameof(RunecraftingOptimizerCombinesOwnedToolAndProcurementXp), RunecraftingOptimizerCombinesOwnedToolAndProcurementXp),
        (nameof(RunecraftingWizardHatAndBootsBreakTiesByXpThenGp), RunecraftingWizardHatAndBootsBreakTiesByXpThenGp),
        (nameof(RunecraftingPreparationSharesOneEquippedRuneDose), RunecraftingPreparationSharesOneEquippedRuneDose),
        (nameof(BeastcraftingMasteryUsesCreditedItemAndSelectedRecipe), BeastcraftingMasteryUsesCreditedItemAndSelectedRecipe),
        (nameof(BeastcraftingMasteryStepsUseFullCreditForEachCompletedCraft), BeastcraftingMasteryStepsUseFullCreditForEachCompletedCraft),
        (nameof(BeastcraftingShieldUsesFiniteStepPotionAndNativeCredit), BeastcraftingShieldUsesFiniteStepPotionAndNativeCredit),
        (nameof(BeastcraftingFinitePreservationUsesOneLedger), BeastcraftingFinitePreservationUsesOneLedger),
        (nameof(BeastcraftingOptimizerUsesPartialSupplyAndPreparationXp), BeastcraftingOptimizerUsesPartialSupplyAndPreparationXp),
        (nameof(AstrologyOptimizerComparesOwnedAndTimedPartialCoverage), AstrologyOptimizerComparesOwnedAndTimedPartialCoverage),
        (nameof(BeastcraftingRankRecipesIncludesHuntingAndPreparation), BeastcraftingRankRecipesIncludesHuntingAndPreparation),
        (nameof(BeastcraftingLevelProjectsShieldUnlockAndBankedProgress), BeastcraftingLevelProjectsShieldUnlockAndBankedProgress),
        (nameof(BeastcraftingLevelReplenishesHuntingTrapsForProjectedTraining), BeastcraftingLevelReplenishesHuntingTrapsForProjectedTraining),
        (nameof(StrawberryCakeExpandsPassiveIngredientsWithoutAcquisitionTimers), StrawberryCakeExpandsPassiveIngredientsWithoutAcquisitionTimers),
        (nameof(MasteryTargetRestrictsOnlyTheFinalProductionStep), MasteryTargetRestrictsOnlyTheFinalProductionStep),
        (nameof(RunecraftingMasteryUsesTheFirstEligibleRecipe), RunecraftingMasteryUsesTheFirstEligibleRecipe),
        (nameof(RefreshInputsCompareRelevantSnapshotValues), RefreshInputsCompareRelevantSnapshotValues)
    ];

    private static void CopperArrowsResolvesTheFullChainAgainstInventory()
    {
        var result = Calculate("MelvorBase:CopperArrows", 17, Inventory(
            ("MelvorBase:CopperArrows", 100), ("MelvorBase:CopperArrowtips", 3), ("MelvorBase:CopperBar", 1),
            ("MelvorBase:CopperOre", 1), ("MelvorBase:HeadlessArrows", 2), ("MelvorBase:ArrowShaft", 7),
            ("MelvorBase:NormalLog", 1), ("MelvorBase:Feathers", 3)),
            Recipe("MelvorBase:CopperArrows", "MelvorBase:CopperArrows", 4,
                [new("MelvorBase:CopperArrowtips", 4), new("MelvorBase:HeadlessArrows", 4)],
                interval: 2_000, steps: 2, doubling: 0.25, preservation: 0.25, skip: 0.5),
            Recipe("MelvorBase:CopperArrowtips", "MelvorBase:CopperArrowtips", 10,
                [new("MelvorBase:CopperBar", 1)], interval: 2_000, steps: 2),
            Recipe("MelvorBase:CopperBar", "MelvorBase:CopperBar", 1,
                [new("MelvorBase:CopperOre", 1)], interval: 2_500),
            Recipe("MelvorBase:HeadlessArrows", "MelvorBase:HeadlessArrows", 10,
                [new("MelvorBase:ArrowShaft", 10), new("MelvorBase:Feathers", 1)], interval: 2_000),
            Recipe("MelvorBase:ArrowShaft", "MelvorBase:ArrowShaft", 20,
                [new("MelvorBase:NormalLog", 1)], interval: 2_000));

        var conservative = result.Conservative;
        Equal<decimal?>(0, conservative.InventoryUsed);
        Equal<decimal?>(17, conservative.ShortageQuantity);
        Equal<long?>(5, conservative.CraftsRequired);
        Equal<decimal?>(20, conservative.Outputs!.Single().Quantity);
        var tips = Child(conservative, "MelvorBase:CopperArrowtips");
        Equal<decimal?>(3, tips.InventoryUsed);
        Equal<decimal?>(17, tips.ShortageQuantity);
        Equal<long?>(2, tips.CraftsRequired);
        var bar = Child(tips, "MelvorBase:CopperBar");
        Equal<decimal?>(1, bar.InventoryUsed);
        Equal<long?>(1, bar.CraftsRequired);
        Equal<decimal?>(1, Child(bar, "MelvorBase:CopperOre").InventoryUsed);
        var headless = Child(conservative, "MelvorBase:HeadlessArrows");
        Equal<long?>(2, headless.CraftsRequired);
        var shafts = Child(headless, "MelvorBase:ArrowShaft");
        Equal<decimal?>(7, shafts.InventoryUsed);
        Equal<long?>(1, shafts.CraftsRequired);
        Equal<decimal?>(1, Child(shafts, "MelvorBase:NormalLog").InventoryUsed);
        Equal<decimal?>(2, Child(headless, "MelvorBase:Feathers").InventoryUsed);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(20), conservative.ProductionDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(16.5), conservative.PreparationDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(36.5), conservative.TotalDuration);

        var expected = result.Expected;
        Equal<long?>(5, expected.CraftsRequired);
        Equal<decimal?>(16, Child(expected, "MelvorBase:CopperArrowtips").RequiredQuantity);
        Equal<long?>(1, Child(Child(expected, "MelvorBase:CopperArrowtips"), "MelvorBase:CopperBar").CraftsRequired);
        Equal<long?>(2, Child(expected, "MelvorBase:HeadlessArrows").CraftsRequired);
        Equal<TimeSpan?>(TimeSpan.FromTicks(289_804_688), expected.TotalDuration);
    }

    private static void StoneArrowsResolvesFletchingAndRanksGathering()
    {
        const string fletching = "MelvorBase:Fletching";
        const string arrows = "MelvorBase:StoneArrows";
        const string tips = "MelvorBase:StoneArrowtips";
        const string headless = "MelvorBase:HeadlessArrows";
        const string shafts = "MelvorBase:ArrowShaft";
        const string stone = "MelvorBase:Stone";
        const string log = "MelvorBase:NormalLog";
        const string feathers = "MelvorBase:Feathers";

        var stoneArrows = Recipe(arrows, arrows, 4, [new(tips, 4), new(headless, 4)], interval: 2_000, steps: 2);
        var wrongSkill = Recipe("AOtherSkill", arrows, 8, []);
        var otherFletchingRecipe = Recipe("AOtherFletchingRecipe", arrows, 8, []);
        var preparations = new[]
        {
            Recipe(tips, tips, 10, [new(stone, 2)], interval: 2_000, steps: 2),
            Recipe(headless, headless, 10, [new(shafts, 10), new(feathers, 1)], interval: 2_000),
            Recipe(shafts, shafts, 20, [new(log, 1)], interval: 2_000)
        };
        var request = new ProductionPlanRequest(new ProductionTarget(arrows, 8) { SourceSkillId = fletching, SourceRecipeId = arrows },
            Inventory((arrows, 5_000), (stone, 1), (feathers, 1)),
            preparations.Select(recipe => recipe.Wrapper).Append(wrongSkill.Wrapper)
                .Append(otherFletchingRecipe.Wrapper with { EntityId = fletching })
                .Append(stoneArrows.Wrapper with { EntityId = fletching }),
            preparations.Select(recipe => recipe.Definition).Append(wrongSkill.Definition)
                .Append(otherFletchingRecipe.Definition).Append(stoneArrows.Definition),
            [new(stone, stone, true, 1_500, 1, null, 0, new MiningCycle(0.4, 0, 0, 0)),
                new("AIncidentalStone", stone, true, 1_000, 1, null, 0, new MiningCycle(1, 0, 0, 0)) { IsIncidental = true },
                new("MelvorBase:NormalTree", log, true, 1_000, 1, null, 0, new WoodcuttingCycle(3, 0, 0, 0))]);

        var result = ProductionChainCalculator.Calculate(request).Expected;
        Equal(arrows, result.RecipeId);
        Equal<decimal?>(0, result.InventoryUsed);
        Equal<long?>(2, result.CraftsRequired);
        var stoneNode = Child(Child(result, tips), stone);
        Equal<decimal?>(1, stoneNode.ShortageQuantity);
        Equal(new GatheringActivityEstimate("AIncidentalStone", 1), stoneNode.Gathering);
        var headlessNode = Child(result, headless);
        Equal<decimal?>(0, Child(headlessNode, feathers).ShortageQuantity);
        Equal(new GatheringActivityEstimate("MelvorBase:NormalTree", 1), Child(Child(headlessNode, shafts), log).Gathering);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(12), result.PreparationDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(8), result.ProductionDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(20), result.TotalDuration);
    }

    private static void SharedIntermediatesReuseStockAndBatchSurplus()
    {
        var result = Calculate("Kit", 1, Inventory(("Part", 2), ("Ore", 1)),
            Recipe("KitRecipe", "Kit", 1, [new("Left", 1), new("Right", 1)]),
            Recipe("LeftRecipe", "Left", 1, [new("Part", 3)]),
            Recipe("RightRecipe", "Right", 1, [new("Part", 3)]),
            Recipe("PartRecipe", "Part", 5, [new("Ore", 1)])).Conservative;

        var left = Child(Child(result, "Left"), "Part");
        var right = Child(Child(result, "Right"), "Part");
        Equal<decimal?>(2, left.AvailableStock);
        Equal<decimal?>(2, left.InventoryUsed);
        Equal<long?>(1, left.CraftsRequired);
        Equal<decimal?>(4, right.AvailableStock);
        Equal<decimal?>(0, right.InventoryUsed);
        Equal(3m, right.ProjectedSurplusUsed);
        Equal<long?>(0, right.CraftsRequired);
        Equal<decimal?>(1, Child(left, "Ore").InventoryUsed);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(4), result.TotalDuration);
    }

    private static void SharedRawShortagesDoNotReuseBankStock()
    {
        var result = Calculate("Kit", 1, Inventory(("Ore", 4)),
            Recipe("KitRecipe", "Kit", 1, [new("Left", 1), new("Right", 1)]),
            Recipe("LeftRecipe", "Left", 1, [new("Ore", 3)]),
            Recipe("RightRecipe", "Right", 1, [new("Ore", 3)])).Conservative;
        var left = Child(Child(result, "Left"), "Ore");
        var right = Child(Child(result, "Right"), "Ore");

        Equal<decimal?>(3, left.InventoryUsed);
        Equal<decimal?>(1, right.InventoryUsed);
        Equal<decimal?>(2, right.UnresolvedQuantity);
        Equal(true, right.DataGaps.Single().Reason.Contains("externally", StringComparison.Ordinal));
        Equal<TimeSpan?>(TimeSpan.FromSeconds(1), result.ProductionDuration);
        Equal<TimeSpan?>(null, result.PreparationDuration);
        Equal<TimeSpan?>(null, result.TotalDuration);
    }

    private static void SharedMaterialRowsShowRemainingStock()
    {
        var plan = Calculate("Kit", 1, Inventory(("Ore", 8)),
            Recipe("KitRecipe", "Kit", 1, [new("Left", 1), new("Right", 1), new("Last", 1)]),
            Recipe("LeftRecipe", "Left", 1, [new("Ore", 3)]),
            Recipe("RightRecipe", "Right", 1, [new("Ore", 3)]),
            Recipe("LastRecipe", "Last", 1, [new("Ore", 3)])).Expected;

        var left = Child(Child(plan, "Left"), "Ore");
        var right = Child(Child(plan, "Right"), "Ore");
        var last = Child(Child(plan, "Last"), "Ore");
        Equal<decimal?>(8, left.AvailableStock);
        Equal<decimal?>(5, right.AvailableStock);
        Equal<decimal?>(3, right.InventoryUsed);
        Equal<decimal?>(0, right.ShortageQuantity);
        Equal<decimal?>(2, last.AvailableStock);
        Equal<decimal?>(1, last.ShortageQuantity);
    }

    private static void ExpectedFractionalDemandKeepsCorrectCraftCounts()
    {
        var result = Calculate("Kit", 2, Inventory(),
            Recipe("KitRecipe", "Kit", 1, [new("Part", 1)], preservation: 0.25),
            Recipe("PartRecipe", "Part", 1, [], chance: 0.4));
        var part = Child(result.Expected, "Part");

        Equal<decimal?>(1.75m, part.RequiredQuantity);
        Equal<long?>(5, part.CraftsRequired);
        Equal<decimal?>(2m, part.Outputs!.Single().Quantity);
        Equal<long?>(null, Child(result.Conservative, "Part").CraftsRequired);
    }

    private static void ConfidenceReservesTheFinalCraftAndMeetsTheSelectedThreshold()
    {
        var recipe = Recipe("Craft", "Product", 1, [new("Input", 100)], preservation: 0.99);
        var target = new ProductionTarget("Product", 2);
        var stock = Inventory(("Input", 100));
        var expected = Budget(target, CalculationModel.Expected, stock, recipe);
        var conservative = Budget(target, CalculationModel.Conservative, stock, recipe);
        Equal<decimal?>(100, Child(expected, "Input").RequiredQuantity);
        Equal<decimal?>(200, Child(conservative, "Input").RequiredQuantity);
        Equal<decimal?>(100, Child(conservative, "Input").ShortageQuantity);
        Equal(false, expected.HasConfidenceFallback);

        var lowPreservation = recipe.Wrapper with { Stats = recipe.Wrapper.Stats! with { RawPreservation = 0.02 } };
        var direct = SingleRecipeCalculator.Calculate(target, lowPreservation, Inventory(("Input", 196))).Expected;
        Equal<decimal?>(198, direct.Materials!.Single().RequiredQuantity);
        Equal<decimal?>(2, direct.Materials!.Single().ShortageQuantity);
    }

    private static void ConfidenceBudgetsDoublingWithoutChangingExpectedTiming()
    {
        var recipe = Recipe("Craft", "Product", 1, [new("Input", 1)], interval: 1_000, doubling: 0.5);
        var target = new ProductionTarget("Product", 15);
        var stock = Inventory(("Input", 12));
        var expected = Budget(target, CalculationModel.Expected, stock, recipe);
        var conservative = Budget(target, CalculationModel.Conservative, stock, recipe);
        var fullCost = Budget(target, CalculationModel.NoPreservation, stock, recipe);
        Equal<decimal?>(12, Child(expected, "Input").RequiredQuantity);
        Equal<decimal?>(13, Child(conservative, "Input").RequiredQuantity);
        Equal<decimal?>(13, Child(fullCost, "Input").RequiredQuantity);
        Equal<TimeSpan?>(TimeSpan.FromTicks(102_222_291), conservative.ProductionDuration);
        Equal(conservative.ProductionDuration, fullCost.ProductionDuration);

        var crafts = Budget(target with { Unit = ProductionTargetUnit.CompletedCrafts },
            CalculationModel.Expected, stock, recipe);
        Equal<long?>(15, crafts.CraftsRequired);
        Equal<decimal?>(15, Child(crafts, "Input").RequiredQuantity);
    }

    private static void ConfidenceJointMithrilArrowBudgetIsMinimalAndRetainsExpectedTiming()
    {
        var arrows = Recipe("Mithril Arrows", "Arrows", 6, [new("Heads", 4), new("Headless Arrows", 4)],
            interval: 2_000, steps: 2, doubling: .11, preservation: .04);
        var target = new ProductionTarget("Arrows", 4_094);
        var stock = Inventory(("Heads", 3_000), ("Headless Arrows", 3_000));
        var expected = Budget(target, CalculationModel.Expected, stock, arrows);
        var conservative = Budget(target, CalculationModel.Conservative, stock, arrows);
        var noPreservation = Budget(target, CalculationModel.NoPreservation, stock, arrows);
        var noBonuses = Budget(target, CalculationModel.NoPreservationOrDoubling, stock, arrows);

        int Sets(ProductionChainNode plan)
        {
            var heads = Child(plan, "Heads").RequiredQuantity!.Value;
            Equal<decimal?>(heads, Child(plan, "Headless Arrows").RequiredQuantity);
            Equal(0m, heads % 4);
            return (int)(heads / 4);
        }
        var typical = Sets(expected);
        var strict = Sets(conservative);
        Equal(2_448, strict * 4);
        Equal(2_532, Sets(noPreservation) * 4);
        Equal(2_732, Sets(noBonuses) * 4);
        Equal(true, typical < strict);
        foreach (var (sets, confidence, preservation) in new[]
        {
            (typical, .975, .04), (strict, .995, .04), (Sets(noPreservation), .995, 0d)
        })
        {
            Equal(true, IndependentConfidence(sets - 1, preservation) < confidence);
            Equal(true, IndependentConfidence(sets, preservation) >= confidence);
            Equal(true, IndependentConfidence(sets + 1, preservation) >= IndependentConfidence(sets, preservation));
        }
        Equal(expected.ProductionDuration, conservative.ProductionDuration);
        Equal(expected.ProductionDuration, noPreservation.ProductionDuration);
        Equal(expected.ProductionDuration, noBonuses.ProductionDuration);
        var parent = Recipe("Bundle", "Bundle", 1, [new("Arrows", 4_094)]);
        TimeSpan? Preparation(CalculationModel model) =>
            Budget(new("Bundle", 1), model, stock, parent, arrows).PreparationDuration;
        Equal(expected.ProductionDuration, Preparation(CalculationModel.Expected));
        Equal(expected.ProductionDuration, Preparation(CalculationModel.Conservative));
        var largeTarget = new ProductionTarget("Arrows", 24_000);
        var largeConservative = Budget(largeTarget, CalculationModel.Conservative, stock, arrows);
        var largeNoPreservation = Budget(largeTarget, CalculationModel.NoPreservation, stock, arrows);
        Equal(false, largeConservative.HasProductionConfidenceFallback);
        Equal(true, Sets(largeConservative) <= Sets(largeNoPreservation));
        Equal(largeConservative.ProductionDuration, largeNoPreservation.ProductionDuration);

        // Independent check: distribute the stopping craft by propagating output
        // forward in time, then condition on the number of prior preserved sets.
        static double IndependentConfidence(int sets, double preservation)
        {
            const int needed = 683;
            var distribution = new double[needed];
            var next = new double[needed];
            distribution[0] = 1;
            var probability = 0d;
            for (var craft = 1; craft <= needed; craft++)
            {
                var stop = distribution[^1] + .11 * distribution[^2];
                probability += stop * CanStartLast(craft - 1);
                for (var lots = 1; lots < needed; lots++)
                    next[lots] = .89 * distribution[lots - 1] + (lots >= 2 ? .11 * distribution[lots - 2] : 0);
                (distribution, next) = (next, distribution);
                next[0] = 0;
            }
            return probability;

            double CanStartLast(int priorCrafts)
            {
                var neededPreserved = priorCrafts - (sets - 1);
                if (neededPreserved <= 0) return 1;
                if (preservation == 0) return 0;
                var weight = Math.Pow(1 - preservation, priorCrafts);
                var cdf = weight;
                for (var preserved = 1; preserved < neededPreserved; preserved++)
                {
                    weight *= (priorCrafts - preserved + 1) * preservation / (preserved * (1 - preservation));
                    cdf += weight;
                }
                return Math.Max(0, 1 - cdf);
            }
        }
    }

    private static void ConfidenceSeparatesCookingPreservationOnSuccessAndFailure()
    {
        var recipe = Recipe("Cook", "Meal", 1, [new("Raw", 1)], interval: 1_000, preservation: 1);
        ProductionChainNode Cook(double? failurePreservation)
        {
            var stats = recipe.Wrapper.Stats! with { Cooking = new CookingOutcomeSnapshot(0.5, failurePreservation) };
            return Budget(new("Meal", 1), CalculationModel.Expected, Inventory(("Raw", 10)),
                (recipe.Definition, recipe.Wrapper with { Stats = stats }));
        }

        Equal<decimal?>(7, Child(Cook(0), "Raw").RequiredQuantity);
        Equal<decimal?>(1, Child(Cook(1), "Raw").RequiredQuantity);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(2), Cook(0).ProductionDuration);
        Equal(true, Cook(null).HasConfidenceFallback);
    }

    private static void ConfidenceBudgetsBottlesAndCountsMultiStageRecipesOnce()
    {
        var recipe = Recipe("Brew", "Potion", 1, [new("Herb", 1)], preservation: 0.99);
        var brew = recipe.Wrapper with
        {
            Stats = recipe.Wrapper.Stats! with { Herblore = new HerbloreBrewingSnapshot(2, 1_000, 2_000, 3_000, 1_000) }
        };
        var target = Recipe("Mix", "Mix", 1, [new("Potion", 5)], interval: 1_000);
        var stocked = Inventory(("Herb", 5), ("Potion", 0));
        var mix = Budget(new("Mix", 1), CalculationModel.Expected, stocked, target, (recipe.Definition, brew));
        var potion = Child(mix, "Potion");
        Equal(new BrewingEstimate(5, 3), potion.Brewing);
        Equal<decimal?>(2, Child(potion, "Herb").RequiredQuantity);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(23), mix.PreparationDuration);

        var hat = Recipe("Hat", "Hat", 1, [new("Lining", 2)], interval: 1_000, steps: 4,
            doubling: 1, preservation: 0.99, skip: 1);
        var plan = Budget(new("Hat", 7) { Unit = ProductionTargetUnit.CreditedSteps },
            CalculationModel.Expected, Inventory(("Lining", 2)), hat);
        Equal<long?>(2, plan.CraftsRequired);
        Equal<decimal?>(2, Child(plan, "Lining").RequiredQuantity);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(6), plan.ProductionDuration);
    }

    private static void ConfidenceSharesOnlyDependableRecursiveSurplus()
    {
        var kit = Recipe("Kit", "Kit", 1, [new("Left", 1), new("Right", 1)]);
        var left = Recipe("Left", "Left", 1, [new("Part", 1)]);
        var right = Recipe("Right", "Right", 1, [new("Part", 1)]);
        var stock = Inventory(("Ore", 2));
        ProductionChainNode Plan(double doubling, double preservation, CalculationModel model) =>
            Budget(new("Kit", 1), model, stock, kit, left, right,
                Recipe("Part", "Part", 1, [new("Ore", 2)], doubling: doubling, preservation: preservation));

        var random = Child(Child(Plan(0.5, 0, CalculationModel.Expected), "Right"), "Part");
        Equal<decimal?>(0, random.ProjectedSurplusUsed);
        Equal<decimal?>(2, Child(random, "Ore").ShortageQuantity);
        var fixedBatch = Child(Child(Plan(1, 0, CalculationModel.Expected), "Right"), "Part");
        Equal(1m, fixedBatch.ProjectedSurplusUsed);
        var preserved = Child(Child(Plan(0, 1, CalculationModel.Expected), "Right"), "Part");
        Equal<decimal?>(0, Child(preserved, "Ore").ShortageQuantity);
        var fullCost = Child(Child(Plan(0, 1, CalculationModel.NoPreservation), "Right"), "Part");
        Equal<decimal?>(2, Child(fullCost, "Ore").ShortageQuantity);

        var part = Recipe("Part", "Part", 2, [new("Fish", 1)]);
        var sources = new[] { FishingSource("Spot", "Fish", new(1_000, 1_000, .5, 0)) };
        var uncertain = ProductionChainCalculator.Calculate(new ProductionPlanRequest(new("Kit", 1), Inventory(),
            [kit.Wrapper, left.Wrapper, right.Wrapper, part.Wrapper],
            [kit.Definition, left.Definition, right.Definition, part.Definition], sources)
            { Model = CalculationModel.Expected }).Expected;
        Equal(true, uncertain.HasConfidenceFallback);
        var laterPart = Child(Child(uncertain, "Right"), "Part");
        Equal(0m, laterPart.ProjectedSurplusUsed);
        Equal<decimal?>(1, Child(laterPart, "Fish").ShortageQuantity);
    }

    private static void ConfidenceNoPreservationBudgetsFailedCookingAttemptsRecursively()
    {
        var meal = Recipe("Cook", "Meal", 1, [new("Raw", 2)], interval: 1_000, preservation: 1);
        var cooking = meal.Wrapper.Stats! with { Cooking = new CookingOutcomeSnapshot(0.5, 1) };
        var kit = Recipe("Kit", "Kit", 1, [new("Meal", 1)], interval: 5_000);
        var stock = Inventory(("Raw", 4));
        var conservative = Budget(new("Kit", 1), CalculationModel.Conservative, stock, kit,
            (meal.Definition, meal.Wrapper with { Stats = cooking }));
        var fullCost = Budget(new("Kit", 1), CalculationModel.NoPreservation, stock, kit,
            (meal.Definition, meal.Wrapper with { Stats = cooking }));

        var fullCostMeal = Child(fullCost, "Meal");
        Equal<long?>(9, fullCostMeal.CraftsRequired);
        Equal(Child(conservative, "Meal").CraftsRequired, fullCostMeal.CraftsRequired);
        Equal<decimal?>(2, Child(Child(conservative, "Meal"), "Raw").RequiredQuantity);
        Equal<decimal?>(18, Child(fullCostMeal, "Raw").RequiredQuantity);
        Equal<decimal?>(14, Child(fullCostMeal, "Raw").ShortageQuantity);
        Equal(true, fullCost.HasConfidenceFallback);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(5), fullCost.ProductionDuration);
        Equal(conservative.ProductionDuration, fullCost.ProductionDuration);

        var direct = Budget(new("Meal", 1), CalculationModel.NoPreservation, stock,
            (meal.Definition, meal.Wrapper with { Stats = cooking }));
        Equal<decimal?>(16, Child(direct, "Raw").RequiredQuantity);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(2), direct.ProductionDuration);
    }

    private static void ConfidenceNoPreservationDoesNotChangeAnIndependentRecipeRisk()
    {
        var kit = Recipe("Kit", "Kit", 1, [new("Part", 1), new("Meal", 1)], preservation: 1);
        var part = Recipe("Part", "Part", 1, [new("Ore", 2)]);
        var meal = Recipe("Cook", "Meal", 1, [new("Raw", 1)]);
        var cooking = meal.Wrapper.Stats! with { Cooking = new CookingOutcomeSnapshot(0.5, 0) };
        ProductionChainNode Plan(CalculationModel model) =>
            Budget(new("Kit", 2), model, Inventory(("Part", 1), ("Raw", 20)), kit, part,
                (meal.Definition, meal.Wrapper with { Stats = cooking }));

        var conservative = Plan(CalculationModel.Conservative);
        var fullCost = Plan(CalculationModel.NoPreservation);
        Equal<decimal?>(0, Child(conservative, "Part").ShortageQuantity);
        Equal<decimal?>(2, Child(Child(fullCost, "Part"), "Ore").RequiredQuantity);
        // Compare the same remaining meal target so the independent recipe gets the same risk allowance.
        var singleKit = kit.Wrapper.Stats! with { RawPreservation = 0 };
        var sameMeals = Budget(new("Kit", 2), CalculationModel.Conservative,
            Inventory(("Part", 2), ("Raw", 20)), (kit.Definition, kit.Wrapper with { Stats = singleKit }), part,
            (meal.Definition, meal.Wrapper with { Stats = cooking }));
        Equal(Child(sameMeals, "Meal").CraftsRequired, Child(fullCost, "Meal").CraftsRequired);
    }

    private static void ConfidenceIdentifiesUnsupportedAcquisition()
    {
        var recipe = Recipe("Craft", "Product", 1, [new("Input", 1)]);
        var gathering = new GatheringActivitySnapshot("Spot", "Input", true, null, null, null, 0,
            new FishingCycle(new(1_000, 1_000, 1, 0), [new("Input", 1, 1, 1)]));
        var request = new ProductionPlanRequest(new("Product", 2), Inventory(), [recipe.Wrapper],
            [recipe.Definition], [gathering]) { Model = CalculationModel.Expected };
        var plan = ProductionChainCalculator.Calculate(request).Expected;
        Equal(true, plan.HasConfidenceFallback);
        Equal(new GatheringActivityEstimate("Spot", 2), Child(plan, "Input").Gathering);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(2), plan.PreparationDuration);

        var fullCost = ProductionChainCalculator.Calculate(new ProductionPlanRequest(new("Product", 2), Inventory(),
            [recipe.Wrapper], [recipe.Definition], [gathering]) { Model = CalculationModel.NoPreservation }).Expected;
        Equal(true, fullCost.HasConfidenceFallback);
        Equal(Child(plan, "Input").Gathering, Child(fullCost, "Input").Gathering);
        Equal(plan.PreparationDuration, fullCost.PreparationDuration);

        var rock = new GatheringActivitySnapshot("Rock", "Input", true, 1_000, 1, 1, 1,
            new MiningCycle(1, 0, 0, 0));
        var dependable = ProductionChainCalculator.Calculate(new ProductionPlanRequest(new("Product", 2), Inventory(),
            [recipe.Wrapper], [recipe.Definition], [rock]) { Model = CalculationModel.Expected }).Expected;
        Equal(false, dependable.HasConfidenceFallback);
        Equal(new GatheringActivityEstimate("Rock", 2), Child(dependable, "Input").Gathering);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(2), dependable.PreparationDuration);
    }

    private static ProductionChainNode Budget(ProductionTarget target, CalculationModel model, ProductionInventory stock,
        params (ArtisanRecipeSnapshot Definition, EffectiveArtisanRecipeSnapshot Wrapper)[] recipes) =>
        ProductionChainCalculator.Calculate(new ProductionPlanRequest(target, stock,
            recipes.Select(recipe => recipe.Wrapper), recipes.Select(recipe => recipe.Definition)) { Model = model }).Expected;

    private static void RecursiveStartingStockIsRequiredAndPreservedStockIsReused()
    {
        ProductionChainNode Plan(double preservation) => CalculateWithGathering("Kit", 1, Inventory(("Ore", 3)),
            [new("Rock", "Ore", true, 1_000, 1, 1, 0, new MiningCycle(1, 0, 0, 0))],
            Recipe("KitRecipe", "Kit", 1, [new("Left", 1), new("Right", 1)]),
            Recipe("LeftRecipe", "Left", 1, [new("Ore", 4)], preservation: preservation),
            Recipe("RightRecipe", "Right", 1, [new("Ore", 4)], preservation: preservation)).Expected;

        var preserved = Plan(1);
        var firstOre = Child(Child(preserved, "Left"), "Ore");
        var secondOre = Child(Child(preserved, "Right"), "Ore");
        Equal<decimal?>(3, firstOre.AvailableStock);
        Equal<decimal?>(4, firstOre.RequiredQuantity);
        Equal<decimal?>(3, firstOre.InventoryUsed);
        Equal<decimal?>(1, firstOre.ShortageQuantity);
        Equal(new GatheringActivityEstimate("Rock", 1), firstOre.Gathering);
        Equal<decimal?>(4, secondOre.RequiredQuantity);
        Equal<decimal?>(4, secondOre.AvailableStock);
        Equal<decimal?>(3, secondOre.InventoryUsed);
        Equal(1m, secondOre.ProjectedSurplusUsed);
        Equal<decimal?>(0, secondOre.ShortageQuantity);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(4), preserved.TotalDuration);

        var partial = Plan(0.75);
        var laterOre = Child(Child(partial, "Right"), "Ore");
        Equal<decimal?>(0, laterOre.AvailableStock);
        Equal<decimal?>(0, laterOre.InventoryUsed);
        Equal(0m, laterOre.ProjectedSurplusUsed);
        Equal<decimal?>(4, laterOre.ShortageQuantity);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(8), partial.TotalDuration);
    }

    private static void NoPreservationSpendsFullCostsThroughoutSharedBranches()
    {
        var kit = Recipe("Kit", "Kit", 1, [new("Left", 1), new("Right", 1)], steps: 2,
            doubling: 0.5, preservation: 0.5, skip: 0.5);
        var left = Recipe("Left", "Left", 1, [new("Ore", 4)], steps: 2, doubling: 1, preservation: 0.75, skip: 0.5);
        var right = Recipe("Right", "Right", 1, [new("Ore", 4)], steps: 2, doubling: 1, preservation: 0.75, skip: 0.5);
        var rock = new GatheringActivitySnapshot("Rock", "Ore", true, 1_000, 1, 1, 0, new MiningCycle(1, 0, 0, 0));
        ProductionPlanRequest Request(bool enabled) => new(new("Kit", 3), Inventory(("Ore", 5)),
            [kit.Wrapper, left.Wrapper, right.Wrapper], [kit.Definition, left.Definition, right.Definition], [rock])
        { NoPreservation = enabled };

        var baseline = ProductionChainCalculator.Calculate(Request(false));
        var enabled = ProductionChainCalculator.Calculate(Request(true));
        Equal<long?>(3, baseline.Expected.CraftsRequired);
        Equal(baseline.Expected.CraftsRequired, enabled.Expected.CraftsRequired);
        Equal(baseline.Expected.ProductionDuration, enabled.Expected.ProductionDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(3.375), enabled.Expected.ProductionDuration);
        Equal<decimal?>(2, Child(baseline.Expected, "Left").RequiredQuantity);
        Equal<decimal?>(3, Child(enabled.Expected, "Left").RequiredQuantity);
        Equal<long?>(2, Child(enabled.Expected, "Left").CraftsRequired);

        var defaultOre = Child(Child(baseline.Expected, "Right"), "Ore");
        var fullCostOre = Child(Child(enabled.Expected, "Right"), "Ore");
        Equal<decimal?>(1, defaultOre.AvailableStock);
        Equal<decimal?>(3, defaultOre.ShortageQuantity);
        Equal<decimal?>(5, Child(Child(enabled.Expected, "Left"), "Ore").AvailableStock);
        Equal<decimal?>(0, fullCostOre.AvailableStock);
        Equal<decimal?>(8, fullCostOre.ShortageQuantity);
        Equal<long?>(8, fullCostOre.Gathering!.CyclesRequired);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(17), enabled.Expected.PreparationDuration);
        Equal(baseline.Conservative.TotalDuration, enabled.Conservative.TotalDuration);
        Equal(Child(Child(baseline.Conservative, "Right"), "Ore").ShortageQuantity,
            Child(Child(enabled.Conservative, "Right"), "Ore").ShortageQuantity);
    }

    private static void NoPreservationRefreshTracksOnlyRelevantModifiers()
    {
        var recipe = Recipe("Meal", "Meal", 1, [new("Fish", 1)], preservation: 0.25);
        IReadOnlyList<object?> Capture(bool enabled, double preserve = 0.25, double failurePreserve = 0.5,
            double success = 0.8)
        {
            var stats = recipe.Wrapper.Stats! with
            {
                RawPreservation = preserve,
                Cooking = new CookingOutcomeSnapshot(success, failurePreserve)
            };
            return ProductionChainCalculator.CaptureInputs(new ProductionPlanRequest(new("Meal", 10), Inventory(),
                [recipe.Wrapper with { Stats = stats }], [recipe.Definition]) { NoPreservation = enabled });
        }

        Equal(false, Capture(false).SequenceEqual(Capture(true)));
        Equal(false, Capture(false).SequenceEqual(Capture(false, preserve: 0.75)));
        Equal(false, Capture(false).SequenceEqual(Capture(false, failurePreserve: 0.75)));
        Equal(true, Capture(true).SequenceEqual(Capture(true, preserve: 0.75, failurePreserve: 0.75)));
        Equal(false, Capture(true).SequenceEqual(Capture(true, success: 0.9)));
    }

    private static void CyclesAreReportedWithoutCreditingOutputs()
    {
        var a = Recipe("ARecipe", "A", 1, [new("B", 1)]);
        var b = Recipe("BRecipe", "B", 5, [new("A", 1)]);
        var result = Calculate("A", 1, Inventory(), a, b).Expected;
        var cycle = Child(Child(result, "B"), "A");

        Equal("Production dependency cycle.", cycle.DataGaps.Single().Reason);
        Equal<decimal?>(1, result.UnresolvedQuantity);
        Equal<TimeSpan?>(null, result.TotalDuration);
        var withSeed = Calculate("A", 1, Inventory(("A", 1)), a, b).Expected;
        Equal<decimal?>(0, withSeed.InventoryUsed);
        Equal<decimal?>(1, Child(Child(withSeed, "B"), "A").InventoryUsed);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(2), withSeed.TotalDuration);
    }

    private static void LockedRecipesUseEffectiveStatsAndMissingUnlockedWrappersStayUnavailable()
    {
        var root = Recipe("KitRecipe", "Kit", 1, [new("Locked", 1), new("NoWrapper", 1), new("Alternate", 1)]);
        var locked = Recipe("LockedRecipe", "Locked", 1, [], unlocked: false);
        var noWrapper = Recipe("NoWrapperRecipe", "NoWrapper", 1, []);
        var lockedAlternate = Recipe("AAlternative", "Alternate", 1, [], unlocked: false);
        var openAlternate = Recipe("BAlternative", "Alternate", 1, []);
        var result = ProductionChainCalculator.Calculate(new(new("Kit", 1), Inventory(),
            [root.Wrapper, locked.Wrapper, lockedAlternate.Wrapper, openAlternate.Wrapper],
            [root.Definition, locked.Definition, noWrapper.Definition, lockedAlternate.Definition, openAlternate.Definition])).Expected;

        var future = Child(result, "Locked");
        Equal(true, future.IsLocked);
        Equal(false, future.UsesBaseStats);
        Equal<long?>(1, future.CraftsRequired);
        Equal(true, Child(result, "NoWrapper").DataGaps.Single().Reason.Contains("statistics", StringComparison.Ordinal));
        Equal("BAlternative", Child(result, "Alternate").RecipeId);
        Equal<TimeSpan?>(null, result.PreparationDuration);
    }

    private static void LockedHeadlessBoltPackUsesBaseDataAndShowsOnlyNeededPrerequisites()
    {
        const string boltId = "MelvorBase:HeadlessBolts";
        const string packId = "MelvorBase:HeadlessBoltPack";
        const string ironsteel = "MelvorBase:IronsteelBar";
        const string smithing = "MelvorBase:Smithing";
        var pack = Recipe(packId, boltId, 25, [new(ironsteel, 1)], steps: 2, interval: 2_000);
        var level = new RecipeRequirement("Smithing 50", false, false, smithing);
        var iridan = new RecipeRequirement("Iridan Major 2", false, false, "MelvorBase:Astrology");
        var definition = pack.Definition with
        {
            SkillId = smithing,
            Requirements = new RecipeRequirementGroup(false, [level, new("One path", false, false), new("Other path", true, true)]),
            DisplayRequirements = new RecipeRequirementGroup(false, [iridan])
        };
        var target = new ProductionTarget(boltId, 100) { SourceSkillId = smithing, SourceRecipeId = packId };
        var current = pack.Wrapper with
        {
            EntityId = smithing,
            Stats = pack.Wrapper.Stats! with { RawDoubling = 1, RawPreservation = 0.5, ItemCosts = [new(ironsteel, 3)] }
        };
        ProductionPlanRequest Request(ArtisanRecipeSnapshot recipe, EffectiveArtisanRecipeSnapshot? wrapper = null, bool noPreservation = false) =>
            new(target, Inventory((ironsteel, 6)), wrapper is null ? [] : [wrapper], [recipe]) { NoPreservation = noPreservation };

        var basePlan = ProductionChainCalculator.Calculate(Request(definition)).Expected;
        Equal(packId, basePlan.RecipeId);
        Equal(true, basePlan.IsLocked && basePlan.UsesBaseStats);
        Equal(true, basePlan.Prerequisites.SequenceEqual([level, iridan]));
        Equal<long?>(4, basePlan.CraftsRequired);
        Equal<decimal?>(4, Child(basePlan, ironsteel).RequiredQuantity);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(16), basePlan.ProductionDuration);

        var effective = ProductionChainCalculator.Calculate(Request(definition, current)).Expected;
        var noPreservationPlan = ProductionChainCalculator.Calculate(Request(definition, current, noPreservation: true)).Expected;
        Equal(true, effective.IsLocked && !effective.UsesBaseStats);
        Equal<long?>(2, effective.CraftsRequired);
        Equal(effective.CraftsRequired, noPreservationPlan.CraftsRequired);
        Equal<decimal?>(4.5m, Child(effective, ironsteel).RequiredQuantity);
        Equal<decimal?>(6, Child(noPreservationPlan, ironsteel).RequiredQuantity);
        var smithingMet = definition with { Requirements = new RecipeRequirementGroup(true, [level with { IsMet = true }]) };
        Equal(false, ProductionChainCalculator.CaptureInputs(Request(definition))
            .SequenceEqual(ProductionChainCalculator.CaptureInputs(Request(smithingMet))));
        Equal(iridan, ProductionChainCalculator.Calculate(Request(smithingMet)).Expected.Prerequisites.Single());

        var root = Recipe("TopazBolts", "TopazBolts", 1, [new(boltId, 100)]);
        ProductionChainNode DependencyPlan(int stockedBolts, params GatheringActivitySnapshot[] gathering) => Child(
            ProductionChainCalculator.Calculate(new(new("TopazBolts", 1), Inventory((boltId, stockedBolts), (ironsteel, 6)),
                [root.Wrapper], [root.Definition, definition], gathering)).Expected, boltId);
        Equal(true, DependencyPlan(0).UsesBaseStats);
        var stocked = DependencyPlan(100);
        Equal(false, stocked.IsLocked);
        Equal(0, stocked.Prerequisites.Count);
        Equal<string?>(null, stocked.RecipeId);
        var openSource = new GatheringActivitySnapshot("Open", boltId, true, 1_000, 1, 1, 0, new MiningCycle(1, 0, 0, 0));
        Equal("Open", DependencyPlan(0, openSource).Gathering!.ActivityId);
    }

    private static void LockedBaseCookingAndBrewingLeaveUnknownMechanicsUnavailable()
    {
        var dish = Recipe("Dish", "Dish", 1, [new("Fish", 1)], unlocked: false);
        var potion = Recipe("Potion", "Potion", 3, [new("Vial", 2)], unlocked: false);
        ProductionChainNode Plan(ArtisanRecipeSnapshot definition, int target) => ProductionChainCalculator.Calculate(new(
            new(definition.Products[0].ItemId, target) { SourceRecipeId = definition.RecipeId },
            Inventory(("Fish", 20), ("Vial", 20)), [], [definition])).Expected;

        var cooking = Plan(dish.Definition with { IsCookingRecipe = true }, 5);
        Equal(true, cooking.IsLocked && cooking.UsesBaseStats);
        Equal<long?>(null, cooking.CraftsRequired);
        Equal<TimeSpan?>(null, cooking.TotalDuration);
        Equal(true, cooking.DataGaps.Any(gap => gap.Reason == "Cooking success chance is unavailable."));

        var brewing = Plan(potion.Definition with { BaseBrewing = new(null, 1_000, 2_000, 3_000, 500) }, 7);
        Equal(true, brewing.IsLocked && brewing.UsesBaseStats);
        Equal(new BrewingEstimate(3, null), brewing.Brewing);
        Equal<decimal?>(6, Child(brewing, "Vial").RequiredQuantity);
        Equal<TimeSpan?>(null, brewing.ProductionDuration);

        var rank = new RecipeRequirement("Skilled Runecrafter", false, false, "Runecrafting");
        var multiOutput = dish.Definition with
        {
            Products = [new("Dish", 1, 1), new("Byproduct", 1, 1)],
            Requirements = new RecipeRequirementGroup(false, [rank])
        };
        var unsupportedCredit = ProductionChainCalculator.Calculate(new(
            new("Dish", 1) { SourceRecipeId = multiOutput.RecipeId, Unit = ProductionTargetUnit.SingleProductItems },
            Inventory(), [], [multiOutput])).Expected;
        Equal<long?>(null, unsupportedCredit.CraftsRequired);
        Equal(rank, unsupportedCredit.Prerequisites.Single());
    }

    private static void DependencyFallbackRestoresAllSharedAllocations()
    {
        var root = Recipe("Kit", "Kit", 1, [new("Seed", 1), new("Part", 2)]);
        var seed = WithByproduct(Recipe("Seed", "Seed", 1, []), "Shared");
        var temporary = WithByproduct(Recipe("Temporary", "Temporary", 1, [new("Flux", 1)]), "Byproduct");
        var first = Recipe("APart", "Part", 1,
            [new("Token", 1), new("Shared", 1), new("Temporary", 1), new("Trout", 1), new("Feathers", 1), new("Voucher", 1), new("Locked", 1)]);
        var second = Recipe("BPart", "Part", 1,
            [new("Token", 1), new("Shared", 1), new("Byproduct", 1), new("Perch", 1), new("Meat", 1), new("Voucher", 1)]);
        var slower = Recipe("CPart", "Part", 1, [], interval: 60_000);
        var locked = Recipe("Locked", "Locked", 1, [], unlocked: false);
        var recipes = new[] { root, seed, temporary, slower, second, first, locked };
        var bait = new FishingBaitSupply("Bait", 1, MaximumUnitsPerCast: 1,
            UnbaitedRates: new FishingRates(2_000, 2_000, 1, 0));
        GatheringActivitySnapshot Fish(string item) => new(item + "Spot", item, true, null, null, null, null,
            new FishingCycle(new(1_000, 1_000, 1, 0), [new(item, 1, 1, 1)]) { Bait = bait });
        GatheringActivitySnapshot Hunt(string item) => new(item + "Hunt", item, true, null, 1, null, null,
            ChickenHunt with { RawSurveySuccessChance = 1, RawTrappingSuccessChance = 1 });
        var voucher = new ShopPurchaseSnapshot("Voucher", "Voucher", null, [new("Voucher", 1)], [], [new("Gold", 3)],
            true, RemainingPurchases: 1);
        // One existing Part covers the first unit. Trial routes should all see the same one-unit shortage.
        var inventory = new ProductionInventory(Inventory(("Part", 1), ("Token", 1), ("Flux", 1), ("Snare", 1), ("Bait", 1)).Bank,
            currencyBalances: new Dictionary<string, long> { ["Gold"] = 3 });
        var request = new ProductionPlanRequest(new("Kit", 1), inventory, recipes.Select(recipe => recipe.Wrapper),
            recipes.Select(recipe => recipe.Definition), [Fish("Trout"), Fish("Perch"), Hunt("Feathers"), Hunt("Meat")],
            shopPurchases: [voucher]) { NoPreservation = true };

        var results = ProductionChainCalculator.Calculate(request);
        foreach (var plan in new[] { results.Expected, results.Conservative })
        {
            var part = Child(plan, "Part");
            Equal("BPart", part.RecipeId);
            Equal<decimal?>(1, part.InventoryUsed);
            Equal<decimal?>(0, part.UnresolvedQuantity);
            Equal<decimal?>(1, Child(part, "Token").InventoryUsed);
            Equal(1m, Child(part, "Shared").ProjectedSurplusUsed);
            var byproduct = Child(part, "Byproduct");
            Equal(0m, byproduct.ProjectedSurplusUsed);
            Equal("Temporary", byproduct.RecipeId);
            Equal<decimal?>(1, Child(byproduct, "Flux").InventoryUsed);
            Equal<long?>(1, Child(part, "Perch").Gathering!.CyclesRequired);
            Equal<TimeSpan?>(TimeSpan.FromSeconds(1), Child(part, "Perch").ProductionDuration);
            Equal<long?>(1, Child(part, "Meat").Gathering!.CyclesRequired);
            Equal<long?>(1, Child(part, "Voucher").ShopPurchase!.Batches);
            Equal<decimal?>(3, Child(Child(part, "Voucher"), "Gold").InventoryUsed);
        }

        static (ArtisanRecipeSnapshot Definition, EffectiveArtisanRecipeSnapshot Wrapper) WithByproduct(
            (ArtisanRecipeSnapshot Definition, EffectiveArtisanRecipeSnapshot Wrapper) recipe, string item)
        {
            RecipeProduct[] products = [.. recipe.Definition.Products, new(item, 1, 1)];
            return (recipe.Definition with { Products = products }, recipe.Wrapper with { Stats = recipe.Wrapper.Stats! with { Products = products } });
        }
    }

    private static void DependencyFallbackWithNoViableRouteKeepsFirstFailureAndSelectedObjective()
    {
        var root = Recipe("Selected", "Product", 1, [new("Part", 1), new("Token", 1)]);
        var unselected = Recipe("Unselected", "Product", 1, []);
        var first = Recipe("APart", "Part", 1, [new("Token", 1), new("NoStats", 1)]);
        var second = Recipe("BPart", "Part", 1, [new("Token", 1), new("Part", 1)]);
        var noStats = Recipe("NoStats", "NoStats", 1, []);
        var recipes = new[] { unselected, root, second, first };
        ProductionPlanRequest Request(params GatheringActivitySnapshot[] gathering) =>
            new(new("Product", 1) { SourceRecipeId = "Selected" }, Inventory(("Token", 1)),
                recipes.Select(recipe => recipe.Wrapper), recipes.Select(recipe => recipe.Definition).Append(noStats.Definition), gathering);

        var result = ProductionChainCalculator.Calculate(Request()).Expected;
        Equal("Selected", result.RecipeId);
        Equal<decimal?>(1, result.UnresolvedQuantity);
        Equal<TimeSpan?>(null, result.TotalDuration);
        var part = Child(result, "Part");
        Equal("APart", part.RecipeId);
        Equal<decimal?>(1, part.UnresolvedQuantity);
        Equal("No dependency route could resolve all required ingredients.", part.DataGaps.Single().Reason);
        Equal("Effective recipe statistics are unavailable.", Child(part, "NoStats").DataGaps.Single().Reason);
        Equal<decimal?>(1, Child(result, "Token").InventoryUsed);

        var spot = new GatheringActivitySnapshot("Spot", "Part", true, 1_000, 1, 1, 0, new MiningCycle(1, 0, 0, 0));
        var gathered = ProductionChainCalculator.Calculate(Request(spot)).Expected;
        Equal("Spot", Child(gathered, "Part").Gathering!.ActivityId);
        Equal<decimal?>(0, gathered.UnresolvedQuantity);
        Equal<decimal?>(1, Child(gathered, "Token").InventoryUsed);
    }

    private static void DependencyFallbackPrefersResolvedInputsButKeepsConditionalPlans()
    {
        var root = Recipe("Root", "Product", 1, [new("Part", 1)]);
        var first = Recipe("APart", "Part", 1, [new("Sand", 1)]);
        var second = Recipe("BPart", "Part", 1, [new("Vial", 1)]);
        var sand = new ShopPurchaseSnapshot("Sand", "Sand", null, [new("Sand", 1)], [], [new("Gold", 5)], true);
        var vial = new ShopPurchaseSnapshot("Vial", "Vial", null, [new("Vial", 1)], [], [new("Gold", 2)], true);
        ProductionChainNode Plan(long gold, params ShopPurchaseSnapshot[] shops)
        {
            var recipes = new[] { root, first, second };
            var inventory = new ProductionInventory(Inventory().Bank, currencyBalances: new Dictionary<string, long> { ["Gold"] = gold });
            return ProductionChainCalculator.Calculate(new(new("Product", 1), inventory, recipes.Select(recipe => recipe.Wrapper),
                recipes.Select(recipe => recipe.Definition), [], shopPurchases: shops)).Expected;
        }

        var fallback = Child(Plan(2, sand, vial), "Part");
        Equal("BPart", fallback.RecipeId);
        Equal<decimal?>(2, Child(Child(fallback, "Vial"), "Gold").InventoryUsed);
        Equal("APart", Child(Plan(5, sand, vial), "Part").RecipeId);
        var conditional = Child(Plan(1, sand, vial), "Part");
        Equal("APart", conditional.RecipeId);
        Equal<decimal?>(4, Child(Child(conditional, "Sand"), "Gold").UnresolvedQuantity);
    }

    private static void HeadlessBoltPackRequiresSmithing50AndIridanMajor2()
    {
        const string packId = "MelvorBase:HeadlessBoltPack";
        const string bolts = "MelvorBase:HeadlessBolts";
        const string iron = "MelvorBase:IronBar";
        const string ironsteel = "MelvorBase:IronsteelBar";
        var topazBolts = Recipe("MelvorBase:TopazBolts", "MelvorBase:TopazBolts", 3,
            [new("MelvorBase:Topaz", 1), new(bolts, 3)]);
        var standard = Recipe(bolts, bolts, 10, [new(iron, 1)]);
        var pack = Recipe(packId, bolts, 25, [new(ironsteel, 1)], interval: 2_000, steps: 2);

        ProductionPlanRequest Request(bool smithing50, bool iridanMajor2, int boltStock = 0)
        {
            // Match the snapshot of the native recipe and category groups. Effective stats are present even when locked.
            var definition = pack.Definition with
            {
                Requirements = new RecipeRequirementGroup(smithing50 && iridanMajor2,
                    [new("Smithing 50", false, smithing50), new("Iridan Major 2", false, iridanMajor2)])
            };
            return new(new("MelvorBase:TopazBolts", 12),
                Inventory(("MelvorBase:Topaz", 4), (iron, 2), (ironsteel, 1), (bolts, boltStock)),
                [topazBolts.Wrapper, standard.Wrapper, pack.Wrapper], [topazBolts.Definition, standard.Definition, definition]);
        }

        foreach (var (smithing50, iridanMajor2) in new[] { (false, false), (true, false), (false, true), (true, true) })
        {
            var estimates = ProductionChainCalculator.Calculate(Request(smithing50, iridanMajor2));
            foreach (var plan in new[] { estimates.Expected, estimates.Conservative })
            {
                var headlessBolts = Child(plan, bolts);
                var packUnlocked = smithing50 && iridanMajor2 && ReferenceEquals(plan, estimates.Conservative);
                Equal(packUnlocked ? packId : bolts, headlessBolts.RecipeId);
                Equal<long?>(packUnlocked ? 1 : 2, headlessBolts.CraftsRequired);
                Equal<decimal?>(packUnlocked ? 1 : 2, Child(headlessBolts, packUnlocked ? ironsteel : iron).InventoryUsed);
            }
        }

        var locked = ProductionChainCalculator.CaptureInputs(Request(true, false));
        Equal(false, locked.SequenceEqual(ProductionChainCalculator.CaptureInputs(Request(true, true))));
        var stocked = Child(ProductionChainCalculator.Calculate(Request(true, false, boltStock: 12)).Expected, bolts);
        Equal<decimal?>(12, stocked.InventoryUsed);
        Equal<string?>(null, stocked.RecipeId);
        Equal(0, stocked.DataGaps.Count);
    }

    private static void LockedSelectedRecipeDoesNotSwitchToAnUnlockedAlternative()
    {
        var selected = Recipe("ASelected", "Product", 1, []);
        var alternative = Recipe("BAlternative", "Product", 1, []);
        var inheritedDisplayGate = new RecipeRequirementGroup(false, []);
        var target = new ProductionTarget("Product", 1) { SourceRecipeId = selected.Definition.RecipeId };
        var request = new ProductionPlanRequest(target, Inventory(), [selected.Wrapper, alternative.Wrapper],
            [selected.Definition with { DisplayRequirements = inheritedDisplayGate }, alternative.Definition]);
        var plan = ProductionChainCalculator.Calculate(request).Expected;

        Equal("ASelected", plan.RecipeId);
        Equal<long?>(1, plan.CraftsRequired);
        Equal(true, plan.IsLocked);
        Equal(false, plan.UsesBaseStats);
    }

    private static void UnavailableInputsAndBalancesAreNotZero()
    {
        var recipe = Recipe("BarRecipe", "Bar", 1, [new("Ore", 1)]);
        var unknownStock = Calculate("Bar", 1, new(null), recipe).Expected;
        Equal<decimal?>(null, Child(unknownStock, "Ore").InventoryUsed);
        Equal<decimal?>(null, Child(unknownStock, "Ore").ShortageQuantity);
        Equal<decimal?>(1, unknownStock.UnresolvedQuantity);
        var unknownCost = recipe.Wrapper with { Stats = recipe.Wrapper.Stats! with { ItemCosts = null } };
        var result = ProductionChainCalculator.Calculate(new(new("Bar", 1), Inventory(),
            [unknownCost], [recipe.Definition])).Expected;
        Equal<TimeSpan?>(null, result.PreparationDuration);
        Equal<decimal?>(1, result.UnresolvedQuantity);
        Equal(true, result.DataGaps.Any(gap => gap.Reason == "Item costs are unavailable."));
        var unknownRequirements = ProductionChainCalculator.Calculate(new(new("Bar", 1), Inventory(), [recipe.Wrapper])).Expected;
        Equal<long?>(null, unknownRequirements.CraftsRequired);
        Equal("Recipe requirements are unavailable.", unknownRequirements.DataGaps.Single().Reason);
        var zero = ProductionChainCalculator.Calculate(new(new("Bar", 0), new(null), null)).Expected;
        Equal<long?>(0, zero.CraftsRequired);
        Equal<TimeSpan?>(TimeSpan.Zero, zero.TotalDuration);
    }

    private static void WoodcuttingShortageAddsExpectedAndConservativePreparation()
    {
        var result = CalculateWithGathering("Shaft", 1, Inventory(("Log", 1)),
            [new("Tree", "Log", true, 2_000, 3, 2, 0.5, new WoodcuttingCycle(3, 0.5, 0, 0))],
            Recipe("ShaftRecipe", "Shaft", 1, [new("Log", 11)]));

        var log = Child(result.Expected, "Log");
        Equal<decimal?>(1, log.InventoryUsed);
        Equal<decimal?>(10, log.ShortageQuantity);
        Equal(new GatheringActivityEstimate("Tree", 3), log.Gathering);
        Equal<long?>(null, log.CraftsRequired);
        Equal<decimal?>(12, log.Outputs!.Single().Quantity);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(13.5), result.Expected.PreparationDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(14.5), result.Expected.TotalDuration);

        var conservative = Child(result.Conservative, "Log");
        Equal(new GatheringActivityEstimate("Tree", 4), conservative.Gathering);
        Equal<decimal?>(12, conservative.Outputs!.Single().Quantity);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(24), result.Conservative.PreparationDuration);
    }

    private static void WoodcuttingGoldValuesPrimaryAndAllIncidentalRewards()
    {
        var cycle = new WoodcuttingCycle(2, 0, 0, 0)
        {
            Rewards = new(0,
            [
                new("Log", GatheringRewardCadence.PrimaryProduct, 2, 1, 10),
                new("Stick", GatheringRewardCadence.OnHit, 2, 0.5, 1),
                new("Nest", GatheringRewardCadence.OnHit, 1, 0.25, 20),
                new("Seed", GatheringRewardCadence.OnCompletion, 1, 0.25, 80)
            ])
        };
        var tree = new GatheringActivitySnapshot("Tree", "Log", true, 1_000, 2, 1, 1, cycle)
            { Identity = new("Woodcutting", "Woodcutting", "Tree") };
        var target = new GatheringObjectiveTarget("Woodcutting", "Tree", 94) { CountGoldValue = true };
        var inventory = Inventory(("Log", 200), ("Nest", 200));
        var plan = ProductionChainCalculator.Calculate(target, tree, inventory);
        // 30 GP logs + (2 GP sticks + 10 GP nests) per hit + 40 GP seeds = 94 GP per cut.
        Equal<long?>(1, plan.Expected.Gathering!.CyclesRequired);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(2), plan.Expected.TotalDuration);
        Equal<decimal?>(0, plan.Expected.InventoryUsed);
        Equal<long?>(5, plan.Conservative.Gathering!.CyclesRequired);
        Equal(true, plan.Expected.Gathering!.IsApproximate);
        Equal(false, plan.Conservative.Gathering.IsApproximate);
        var noDoubling = ProductionChainCalculator.Calculate(target, tree with { RawDoubling = 0 }, inventory);
        Equal<long?>(2, noDoubling.Expected.Gathering!.CyclesRequired);
        var unavailable = ProductionChainCalculator.Calculate(target, tree with { RawDoubling = null }, inventory);
        Equal<TimeSpan?>(null, unavailable.Expected.TotalDuration);
    }

    private static void WoodcuttingGoldRanksTheWholeTargetWithFiniteOvergrowth()
    {
        var tree = WoodcuttingMethod("Tree", interval: 2_000, value: 9);
        var bush = WoodcuttingMethod("Bush", interval: 1_000, value: 3, overgrowth: 1);
        var nest = WoodcuttingMethod("Nest tree", interval: 2_000, value: 9);
        var cycle = (WoodcuttingCycle)nest.Cycle!;
        nest = nest with
        {
            Cycle = cycle with
            {
                Rewards = cycle.Rewards! with
                {
                    Entries = [.. cycle.Rewards.Entries, new("Nest", GatheringRewardCadence.OnHit, 1, 0.5, 10)]
                }
            }
        };
        var locked = tree with { ActivityId = "Locked", RawHitInterval = 100, IsAvailable = false };
        var quest = tree with { ActivityId = "Quest", RawHitInterval = 100, IsQuestOnly = true };
        GatheringActivitySnapshot[] methods = [quest, locked, tree, bush, nest];

        Equal("Bush", WoodcuttingRoutes.Gold(methods, 6, null)?.ActivityId);
        Equal("Nest tree", WoodcuttingRoutes.Gold(methods, 60, null)?.ActivityId);
        Equal("Tree", WoodcuttingRoutes.Gold(methods, 60, "Tree")?.ActivityId);
        Equal("Locked", WoodcuttingRoutes.Gold(methods, 60, "Locked")?.ActivityId);
        Equal<WoodcuttingRoutes.Route?>(null, WoodcuttingRoutes.Gold(methods, 60, "Quest"));
        Equal("Tree", WoodcuttingRoutes.Gold([tree, nest], 8, null)?.ActivityId);

        var depleted = WoodcuttingMethod("Bush", interval: 1_000, value: 3);
        Equal("Tree", WoodcuttingRoutes.Gold([tree, depleted], 6, null)?.ActivityId);
    }

    private static void WoodcuttingSticksRankTheFullTargetWithFiniteBoosts()
    {
        var boosted = StickBush("Boosted", stacks: 1, bonus: 1);
        var steady = StickBush("Steady", interval: 1_500, quantity: 2);
        Equal(new WoodcuttingRoutes.Route("Boosted", TimeSpan.FromSeconds(2)),
            WoodcuttingRoutes.Sticks([boosted, steady], 4, null));
        Equal(new WoodcuttingRoutes.Route("Steady", TimeSpan.FromSeconds(15)),
            WoodcuttingRoutes.Sticks([boosted, steady], 20, null));
        Equal(new WoodcuttingRoutes.Route("Boosted", TimeSpan.FromSeconds(18)),
            WoodcuttingRoutes.Sticks([boosted, steady], 20, "Boosted"));
    }

    private static void WoodcuttingSticksDoubleTheFinalBoostedHitOnce()
    {
        var bush = StickBush("Bush", quantity: 2, stacks: 1, bonus: 1, doubling: 1);
        // Three boosted sticks double to six on both hits. Later hits give four.
        Equal(new WoodcuttingRoutes.Route("Bush", TimeSpan.FromSeconds(2)),
            WoodcuttingRoutes.Sticks([bush], 12, null));
        Equal(new WoodcuttingRoutes.Route("Bush", TimeSpan.FromSeconds(3)),
            WoodcuttingRoutes.Sticks([bush], 16, null));
    }

    private static void WoodcuttingSticksSpendOvergrowthEvenWhenTheFinishingHitMisses()
    {
        var bush = StickBush("Bush", health: 1, chance: 0.5, stacks: 1, bonus: 1);
        // One boosted attempt either obtains both sticks or consumes the stack with no drop.
        // In the latter case, ordinary drops need four more hits on average.
        Equal(new WoodcuttingRoutes.Route("Bush", TimeSpan.FromSeconds(3)),
            WoodcuttingRoutes.Sticks([bush], 2, null));
    }

    private static void WoodcuttingSticksUseEffectiveChanceTimingAndOrdinaryDoubling()
    {
        var bush = StickBush("Bush", interval: 2_000, chance: 0.5, doubling: 0.5);
        // Each successful drop yields one or two Sticks. The target needs 1.5 drops on average.
        Equal(new WoodcuttingRoutes.Route("Bush", TimeSpan.FromSeconds(6)),
            WoodcuttingRoutes.Sticks([bush], 2, null));
        var cycle = (WoodcuttingCycle)bush.Cycle!;
        var instant = bush with { Cycle = cycle with { RawInstantCut = 1 }, RawDoubling = 0 };
        Equal(new WoodcuttingRoutes.Route("Bush", TimeSpan.FromSeconds(8)),
            WoodcuttingRoutes.Sticks([instant], 2, null));
        var boosted = StickBush("Fast cut", stacks: 1, bonus: 1);
        var boostedCycle = (WoodcuttingCycle)boosted.Cycle!;
        boosted = boosted with { Cycle = boostedCycle with { RawInstantCut = 1 } };
        Equal(new WoodcuttingRoutes.Route("Fast cut", TimeSpan.FromSeconds(3)),
            WoodcuttingRoutes.Sticks([boosted], 4, null));
    }

    private static void WoodcuttingSticksBoundLargeForecastsAndPreserveScope()
    {
        var bush = StickBush("Bush", stacks: 100, bonus: 1, doubling: 1);
        var quest = bush with { ActivityId = "Quest", RawHitInterval = 1, IsQuestOnly = true };
        var locked = bush with { ActivityId = "Locked", RawHitInterval = 1, IsAvailable = false };
        var unknown = bush with { ActivityId = "Missing chance", RawDoubling = null };
        var nonSource = WoodcuttingMethod("No sticks");
        GatheringActivitySnapshot[] activities = [quest, locked, unknown, nonSource, bush];
        Equal(new WoodcuttingRoutes.Route("Bush", TimeSpan.FromSeconds(49_800)),
            WoodcuttingRoutes.Sticks(activities, 100_000, null));
        Equal<WoodcuttingRoutes.Route?>(null, WoodcuttingRoutes.Sticks(activities, 100, "Quest"));
        Equal("Locked", WoodcuttingRoutes.Sticks(activities, 100, "Locked")?.ActivityId);
        Equal<WoodcuttingRoutes.Route?>(null, WoodcuttingRoutes.Sticks(activities, 100, "No sticks"));
    }

    private static GatheringActivitySnapshot StickBush(string id, int interval = 1_000, int health = 2,
        int quantity = 1, double chance = 1, int stacks = 0, int bonus = 0, double doubling = 0) =>
        WoodcuttingMethod(id, interval) with
        {
            RawDoubling = doubling,
            Cycle = new WoodcuttingCycle(health, 0, 0, 0)
            {
                Rewards = new(stacks, [new(WoodcuttingRoutes.StickItemId, GatheringRewardCadence.OnHit,
                    quantity + bonus, chance, 0, OvergrowthQuantity: bonus)])
            }
        };

    private static void WoodcuttingLevelSwitchesAtDepletion()
    {
        var ordinary = new WoodcuttingCycle(2, 0, 0, 0);
        var boosted = ordinary with { RawDoubleDamage = 1 };
        var fast = WoodcuttingMethod("Fast") with
        {
            Cycle = boosted with { FiniteSupplies = new([new("Potion", 4, 0)], [ordinary, boosted]) }
        };
        var steady = WoodcuttingMethod("Steady", 1500);
        WoodcuttingRoutes.LevelMethod[] methods = [new(fast, 10, 0), new(steady, 10, 0)];
        var route = WoodcuttingRoutes.Level(methods, 0, 100, null)!;
        Equal(TimeSpan.FromSeconds(13), route.Duration);
        Equal(true, route.LevelSteps!.SequenceEqual([new("Fast", 4, 0, 40), new("Steady", 6, 40, 100)]));
        Equal(4L, route.FiniteSpent!["Potion"]);
        Equal(TimeSpan.FromSeconds(16), WoodcuttingRoutes.Level(methods, 0, 100, "Fast")!.Duration);
    }

    private static void WoodcuttingLevelsCarryWholeCutXpAcrossUnlocks()
    {
        var early = new WoodcuttingRoutes.LevelMethod(WoodcuttingMethod("Early"), 6, 0);
        var next = new WoodcuttingRoutes.LevelMethod(
            WoodcuttingMethod("Next") with { IsAvailable = false, IsHidden = true }, 10, 10);
        var route = WoodcuttingRoutes.Level([early, next], 1, 23, null);
        // Two early cuts raise XP to 13, so one cut of the newly unlocked method completes the target.
        Equal(new WoodcuttingRoutes.Route("Early", TimeSpan.FromSeconds(3)), route! with { LevelSteps = null });
        Equal(true, route.LevelSteps!.SequenceEqual([new("Early", 2, 1, 13), new("Next", 1, 13, 23)]));
        Equal(new WoodcuttingRoutes.Route("Early", TimeSpan.FromSeconds(4)),
            WoodcuttingRoutes.Level([early, next], 1, 23, "Early"));
        Equal(new WoodcuttingRoutes.Route("Next", TimeSpan.FromSeconds(2)),
            WoodcuttingRoutes.Level([early, next], 13, 26, null)! with { LevelSteps = null });
    }

    private static void WoodcuttingLevelsPreserveExternalGatesAndFixedFallback()
    {
        var ordinary = new WoodcuttingRoutes.LevelMethod(WoodcuttingMethod("Ordinary"), 6, 0);
        var locked = new WoodcuttingRoutes.LevelMethod(WoodcuttingMethod("External") with { IsAvailable = false }, 500, null);
        var unreadable = new WoodcuttingRoutes.LevelMethod(WoodcuttingMethod("No XP"), null, 0);
        var noWrapper = new WoodcuttingRoutes.LevelMethod(WoodcuttingMethod("No wrapper") with { HasLiveWrapper = false }, 500, 8);
        var quest = new WoodcuttingRoutes.LevelMethod(WoodcuttingMethod("Quest") with { IsQuestOnly = true }, 500, 0);
        Equal(new WoodcuttingRoutes.Route("Ordinary", TimeSpan.FromSeconds(4)),
            WoodcuttingRoutes.Level([ordinary, locked, unreadable, quest, noWrapper], 0, 24, null)! with { LevelSteps = null });
        Equal<WoodcuttingRoutes.Route?>(null, WoodcuttingRoutes.Level([locked, unreadable], 0, 24, null));
        Equal<WoodcuttingRoutes.Route?>(null, WoodcuttingRoutes.Level([ordinary], 24, 24, null));
        Equal(new WoodcuttingRoutes.Route("External", TimeSpan.FromSeconds(1)),
            WoodcuttingRoutes.Level([ordinary, locked], 0, 24, "External"));
    }

    private static void WoodcuttingLevelGatesRespectNativeAlternatives()
    {
        Equal<double?>(null, WoodcuttingRoutes.UnlockXp([new(false, false, 12), new(false, false)]));
        Equal<double?>(12, WoodcuttingRoutes.UnlockXp([new(false, false), new(true, false, 12), new(false, true)]));
        Equal<double?>(20, WoodcuttingRoutes.UnlockXp([new(false, false, 12), new(true, true), new(false, false, 20)]));
    }

    private static GatheringActivitySnapshot WoodcuttingMethod(string id, int interval = 1_000, int value = 1, int overgrowth = 0) =>
        new(id, "Product", true, interval, 1 + overgrowth, 1, 0, new WoodcuttingCycle(1, 0, 0, 0)
        {
            Rewards = new(overgrowth, [new("Product", GatheringRewardCadence.PrimaryProduct, 1 + overgrowth,
                1, value, OvergrowthQuantity: overgrowth)])
        })
        {
            Identity = new("Woodcutting", "Woodcutting", id),
            HasLiveWrapper = true
        };

    private static void WoodcuttingLastOvergrowthStackBoostsTheFinishingHitAndCut()
    {
        var rewards = new WoodcuttingRewards(1,
        [
            new("Flax", GatheringRewardCadence.PrimaryProduct, 2, 1, 1, 1),
            new("Stick", GatheringRewardCadence.OnHit, 2, 1, 1, 1),
            new("Seed", GatheringRewardCadence.OnCompletion, 2, 1, 1, 1)
        ]);
        var cycle = new WoodcuttingCycle(5, 0, 1, 0) { Rewards = rewards };
        var bush = new GatheringActivitySnapshot("Bush", "Flax", true, 1_000, 2, 1, 0, cycle)
            { Identity = new("Woodcutting", "Woodcutting", "Bush") };
        var target = new GatheringObjectiveTarget("Woodcutting", "Bush", 9) { CountGoldValue = true };
        var plan = ProductionChainCalculator.Calculate(target, bush, Inventory()).Expected;
        // Instant Cut takes one hit. The last stack earns 6 GP, and the next cut earns 3 GP.
        Equal<long?>(2, plan.Gathering!.CyclesRequired);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(2), plan.TotalDuration);

        var freshCopy = bush with { Cycle = cycle with { Rewards = rewards with { Entries = rewards.Entries.ToArray() } } };
        var moreStacks = bush with { Cycle = cycle with { Rewards = rewards with { OvergrowthStacks = 2 } } };
        var inputs = ProductionChainCalculator.CaptureInputs(target, bush, Inventory());
        Equal(true, inputs.SequenceEqual(ProductionChainCalculator.CaptureInputs(target, freshCopy, Inventory())));
        Equal(false, inputs.SequenceEqual(ProductionChainCalculator.CaptureInputs(target, moreStacks, Inventory())));
    }

    private static void WoodcuttingOvergrowthIsPerBushAndSharedAcrossDependencies()
    {
        var first = new GatheringActivitySnapshot("FlaxBush", "Flax", true, 1_000, 2, 1, 0,
            new WoodcuttingCycle(1, 0, 0, 0)
            {
                Rewards = new(1,
                [
                    new("Flax", GatheringRewardCadence.PrimaryProduct, 2, 1, 1, 1),
                    new("Stick", GatheringRewardCadence.OnHit, 2, 1, 1, 1)
                ])
            });
        var second = first with
        {
            ActivityId = "OtherBush", ItemId = "Leaf",
            Cycle = new WoodcuttingCycle(1, 0, 0, 0)
                { Rewards = new(1, [new("Leaf", GatheringRewardCadence.PrimaryProduct, 2, 1, 1, 1)]) }
        };
        var plan = CalculateWithGathering("Kit", 1, Inventory(),
            [first, first with { ItemId = "Stick", IsIncidental = true }, second],
            Recipe("Kit", "Kit", 1, [new("Flax", 2), new("Stick", 2), new("Leaf", 2)])).Expected;
        Equal<long?>(1, Child(plan, "Flax").Gathering!.CyclesRequired);
        Equal<long?>(2, Child(plan, "Stick").Gathering!.CyclesRequired);
        Equal<long?>(1, Child(plan, "Leaf").Gathering!.CyclesRequired);
    }

    private static GatheringActivitySnapshot OvergrowthTree() =>
        new("Tree", "Log", true, 1_000, 1, 1, 0, new WoodcuttingCycle(2, 0, 0, 0)
        {
            Rewards = new(0, [new("Log", GatheringRewardCadence.PrimaryProduct, 1, 1, 1)]),
            OvergrowthGeneration = new(.1, ["Bush", "OtherBush"])
        });

    private static GatheringActivitySnapshot OvergrowthBush(string activity, string item, int opening = 0) =>
        new(activity, item, true, 1_000, 1 + opening, 1, 0, new WoodcuttingCycle(1, 0, 0, 0)
        {
            Rewards = new(opening, [new(item, GatheringRewardCadence.PrimaryProduct, 1 + opening, 1, 1, opening)
                { NewOvergrowthQuantity = 1 },
                new("Stick", GatheringRewardCadence.OnHit, 1 + opening, 1, 1, opening) { NewOvergrowthQuantity = 1 }])
        });

    private static void WoodcuttingFutureOvergrowthFollowsScheduledTreeWork()
    {
        var bush = OvergrowthBush("Bush", "Flax", opening: 1);
        var other = OvergrowthBush("OtherBush", "Leaf");
        var third = OvergrowthBush("IneligibleBush", "Herb");
        var recipe = Recipe("Kit", "Kit", 1, [new("Log", 10), new("Flax", 6), new("Stick", 2),
            new("Leaf", 4), new("Herb", 2)]);
        var plan = CalculateWithGathering("Kit", 1, Inventory(),
            [OvergrowthTree(), bush, bush with { ItemId = "Stick", IsIncidental = true }, other, third], recipe);
        Equal<long?>(10, Child(plan.Expected, "Log").Gathering!.CyclesRequired);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(20), Child(plan.Expected, "Log").TotalDuration);
        Equal<long?>(3, Child(plan.Expected, "Flax").Gathering!.CyclesRequired);
        Equal<long?>(2, Child(plan.Expected, "Stick").Gathering!.CyclesRequired);
        Equal<long?>(2, Child(plan.Expected, "Leaf").Gathering!.CyclesRequired);
        Equal<long?>(2, Child(plan.Expected, "Herb").Gathering!.CyclesRequired);
        Equal<long?>(5, Child(plan.Conservative, "Flax").Gathering!.CyclesRequired);
        Equal<long?>(4, Child(plan.Conservative, "Leaf").Gathering!.CyclesRequired);

        var request = new ProductionPlanRequest(new("Kit", 1), Inventory(), [recipe.Wrapper], [recipe.Definition],
            [OvergrowthTree(), bush, bush with { ItemId = "Stick", IsIncidental = true }, other, third])
            { Model = CalculationModel.Expected };
        Equal<long?>(3, Child(ProductionChainCalculator.Calculate(request).Expected, "Flax").Gathering!.CyclesRequired);
    }

    private static void WoodcuttingRejectedTreeWorkDoesNotGenerateOvergrowth()
    {
        var plan = CalculateWithGathering("Kit", 1, Inventory(),
            [OvergrowthTree(), OvergrowthBush("OtherBush", "Leaf")],
            Recipe("Kit", "Kit", 1, [new("Part", 1), new("Leaf", 4)]),
            Recipe("ATreeAttempt", "Part", 1, [new("Log", 10), new("Unavailable", 1)]),
            Recipe("BFallback", "Part", 1, [])).Expected;
        Equal("BFallback", Child(plan, "Part").RecipeId);
        Equal<long?>(4, Child(plan, "Leaf").Gathering!.CyclesRequired);
    }

    private static void WoodcuttingRejectedDependencyRouteRestoresOvergrowth()
    {
        var bush = new GatheringActivitySnapshot("Bush", "Flax", true, 1_000, 2, 1, 0,
            new WoodcuttingCycle(1, 0, 0, 0)
                { Rewards = new(2, [new("Flax", GatheringRewardCadence.PrimaryProduct, 2, 1, 1, 1)]) });
        var plan = CalculateWithGathering("Kit", 1, Inventory(), [bush],
            Recipe("Kit", "Kit", 1, [new("First", 1), new("Part", 1), new("Last", 1)]),
            Recipe("First", "First", 1, [new("Flax", 2)]),
            Recipe("AAttempt", "Part", 1, [new("Flax", 2), new("Unavailable", 1)]),
            Recipe("BFallback", "Part", 1, [new("Flax", 2)]),
            Recipe("Last", "Last", 1, [new("Flax", 2)])).Expected;
        Equal<long?>(1, Child(Child(plan, "First"), "Flax").Gathering!.CyclesRequired);
        var part = Child(plan, "Part");
        Equal("BFallback", part.RecipeId);
        Equal<long?>(1, Child(part, "Flax").Gathering!.CyclesRequired);
        Equal<long?>(2, Child(Child(plan, "Last"), "Flax").Gathering!.CyclesRequired);
    }

    private static void MiningUsesEarlyBreakChanceAndMinimumProgress()
    {
        var result = CalculateWithGathering("Bar", 1, Inventory(),
            [new("CopperRock", "Ore", true, 2_500, 2, 2, 0.5, new MiningCycle(0.25, 0.25, 0, 0))],
            Recipe("Smelt", "Bar", 1, [new("Ore", 5)]));

        var ore = Child(result.Expected, "Ore");
        Equal(new GatheringActivityEstimate("CopperRock", 2), ore.Gathering);
        Equal<decimal?>(6, ore.Outputs!.Single().Quantity);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(11.5625), result.Expected.PreparationDuration);
        Equal(new GatheringActivityEstimate("CopperRock", 3), Child(result.Conservative, "Ore").Gathering);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(22.5), result.Conservative.PreparationDuration);

        var oneHit = CalculateWithGathering("Ore", 1, Inventory(),
            [new("CopperRock", "Ore", true, 2_500, 1, null, 0, new MiningCycle(0.25, 0.75, 0, 0))]);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(2.5), oneHit.Expected.TotalDuration);
    }

    private static void MiningTopazVeinStacksExtraProductsDoublingAndShatter()
    {
        const string uncut = "MelvorBase:UncutTopaz";
        var topaz = new GatheringActivitySnapshot("MelvorBase:Topaz", uncut, true, 1_500, 1, 1, 0.10,
            new MiningCycle(0.08, 0.20, 0.03, 0.20));
        var result = CalculateWithGathering("Gem", 1, Inventory((uncut, 1)), [topaz],
            Recipe("Cut", "Gem", 1, [new(uncut, 16)]));

        var expected = Child(result.Expected, uncut);
        Equal<decimal?>(15, expected.ShortageQuantity);
        Equal(new GatheringActivityEstimate("MelvorBase:Topaz", 11), expected.Gathering);
        Equal<decimal?>(15.3912m, expected.Outputs!.Single().Quantity);
        Equal<TimeSpan?>(TimeSpan.FromTicks(1_166_573_814), result.Expected.PreparationDuration);
        Equal<TimeSpan?>(TimeSpan.FromTicks(1_176_573_814), result.Expected.TotalDuration);

        var conservative = Child(result.Conservative, uncut);
        Equal(new GatheringActivityEstimate("MelvorBase:Topaz", 15), conservative.Gathering);
        Equal<decimal?>(15, conservative.Outputs!.Single().Quantity);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(225), result.Conservative.PreparationDuration);

        var flatBonus = topaz with { EffectiveYield = 3, DoublableYield = 2, RawDoubling = 0.25,
            Cycle = new MiningCycle(1, 0, 0.10, 0.20) };
        var flat = CalculateWithGathering(uncut, 4, Inventory(), [flatBonus]);
        Equal<decimal?>(4.8m, flat.Expected.Outputs!.Single().Quantity);
        Equal<decimal?>(6, flat.Conservative.Outputs!.Single().Quantity);

        var guaranteedProcs = flatBonus with { RawDoubling = 1, Cycle = new MiningCycle(1, 0, 1, 1) };
        var stacked = CalculateWithGathering(uncut, 19, Inventory(), [guaranteedProcs]).Expected;
        Equal<decimal?>(24, stacked.Outputs!.Single().Quantity); // (3 effective units + 1) Ãƒâ€” 2 Ãƒâ€” 3.
    }

    private static void MiningDistinguishesMissingModifiersFromZero()
    {
        var cycle = new MiningCycle(0.1, 0.7, 0, 0);
        var rock = new GatheringActivitySnapshot("Rock", "Ore", true, 1_000, 1, null, 0, cycle);
        var confirmed = CalculateWithGathering("Ore", 1, Inventory(), [rock]);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(2.71), confirmed.Expected.TotalDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(3), confirmed.Conservative.TotalDuration);

        foreach (var (unknown, modifier) in new[]
        {
            (rock with { RawDoubling = null }, "doubling"),
            (rock with { Cycle = cycle with { RawShatterChance = null } }, "Shatter"),
            (rock with { Cycle = cycle with { RawExtraProductChance = null } }, "extra-product")
        })
        {
            var result = CalculateWithGathering("Ore", 1, Inventory(), [unknown]);
            Equal<TimeSpan?>(null, result.Expected.TotalDuration);
            Equal<long?>(null, result.Expected.Gathering!.CyclesRequired);
            Equal(true, result.Expected.DataGaps.Single().Reason.Contains(modifier, StringComparison.Ordinal));
            Equal<TimeSpan?>(TimeSpan.FromSeconds(3), result.Conservative.TotalDuration);
        }

        var unknownStart = CalculateWithGathering("Ore", 1, Inventory(),
            [rock with { Cycle = cycle with { RawMinimumProspecting = null } }]);
        Equal(new GatheringActivityEstimate("Rock", 1), unknownStart.Expected.Gathering);
        Equal<TimeSpan?>(null, unknownStart.Expected.TotalDuration);
        var stopped = rock with { Cycle = cycle with { RawBreakChance = 0 } };
        Equal<TimeSpan?>(null, CalculateWithGathering("Ore", 1, Inventory(), [stopped]).Expected.TotalDuration);
        var nearlyFull = rock with { Cycle = new MiningCycle(7e-17, Math.BitDecrement(1), 0, 0) };
        Equal<TimeSpan?>(TimeSpan.FromSeconds(1), CalculateWithGathering("Ore", 1, Inventory(), [nearlyFull]).Conservative.TotalDuration);

        var clay = rock with { Cycle = new MiningCycle(0.3333, 0, 0, 0) };
        var clayPlan = CalculateWithGathering("Ore", 1, Inventory(), [clay]);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(3), clayPlan.Conservative.TotalDuration);
        Equal<TimeSpan?>(TimeSpan.FromTicks(21_111_889), clayPlan.Expected.TotalDuration);

        var before = new ProductionPlanRequest(new("Ore", 1), Inventory(), [], [], [rock]);
        var after = new ProductionPlanRequest(new("Ore", 1), Inventory(), [], [],
            [rock with { Cycle = cycle with { RawShatterChance = 0.03 } }]);
        Equal(false, ProductionChainCalculator.CaptureInputs(before).SequenceEqual(ProductionChainCalculator.CaptureInputs(after)));
    }

    private static void MiningGoldValuesBreaksAndAllKnownHitRewards()
    {
        var rewards = new MiningRewards(3,
        [
            new("Geode", GatheringRewardCadence.OnHit, 1, 0.5, 28),
            new("Stone", GatheringRewardCadence.OnHit, 1, 0.5, 2),
            new("Bar", GatheringRewardCadence.OnCompletion, 1, 0.5, 7)
        ]);
        var cycle = new MiningCycle(0.5, 0.25, 1, 1) { Rewards = rewards };
        var rock = new GatheringActivitySnapshot("Rock", "Ore", true, 1_000, 1, 1, 1, cycle)
            { Identity = new("Mining", "Mining", "Rock") };
        var inventory = Inventory(("Ore", 100), ("Geode", 200));
        ProductionChainNode Plan(long gp, GatheringActivitySnapshot source) => ProductionChainCalculator.Calculate(
            new GatheringObjectiveTarget("Mining", "Rock", gp) { CountGoldValue = true }, source, inventory).Expected;

        // Each hit independently rolls 56 GP of doubled Geodes and 4 GP of doubled Stone.
        // A breaking hit adds 36 GP plus a separate 50% chance at a doubled 14 GP bar.
        var plan = Plan(84, rock);
        Equal<TimeSpan?>(TimeSpan.FromTicks(20_073_243), plan.TotalDuration);
        Equal<decimal?>(0, plan.InventoryUsed);
        Equal<TimeSpan?>(TimeSpan.FromTicks(20_120_240), Plan(85, rock).TotalDuration);

        var essence = rock with { Cycle = cycle with { Rewards = rewards with { Limitation = "Bonus Essence is unverified." } } };
        Equal("Bonus Essence is unverified.", Plan(84, essence).DataGaps.Single().Reason);
        Equal<TimeSpan?>(null, Plan(84, essence).TotalDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(1.5), CalculateWithGathering("Ore", 1, inventory, [essence]).Expected.TotalDuration);
    }

    private static void MiningGeodesUsePerHitStoppingTimeAndIgnoreExistingStock()
    {
        var cycle = new MiningCycle(.05, 0, 0, 0)
        {
            RewardItemId = "Geode", SightingsLogs = new("Log", 1, .5),
            Rewards = new(3, [new("Geode", GatheringRewardCadence.OnHit, 1, .25, 10)])
        };
        var rock = new GatheringActivitySnapshot("Rock", "Geode", true, 1000, 1, 1, 1, cycle)
            { Identity = new("Mining", "Mining", "Rock") };
        var estimate = ProductionChainCalculator.Calculate(new GatheringObjectiveTarget("Mining", "Rock", 3),
            rock, Inventory(("Geode", 500), ("Log", 4)));
        Equal<TimeSpan?>(TimeSpan.FromSeconds(8), estimate.Expected.TotalDuration);
        Equal<decimal?>(0, estimate.Expected.InventoryUsed);
        Equal(new MiningLogEstimate(5, 1, 4), Child(estimate.Expected, "Log").MiningLogs);
        Equal<TimeSpan?>(null, estimate.Conservative.TotalDuration);
    }

    private static void MiningGeodeRecommendationUsesCapturedHitRate()
    {
        var cycle = new MiningCycle(.1, 0, 0, 0) { RewardItemId = "Geode",
            Rewards = new(0, [new("Geode", GatheringRewardCadence.OnHit, 1, .0036, 10)]) };
        var observed = new GatheringActivitySnapshot("Mithril", "Geode", true, 1500, 1, 1, .12, cycle)
            { Identity = new("Mining", "Mining", "Mithril") };
        var copper = observed with { ActivityId = "Copper", Cycle = cycle with { Rewards = new(0, []) } };
        Equal<decimal?>(.0036m, ProductionChainCalculator.MiningPerHitDropChance(observed));
        Equal<decimal?>(null, ProductionChainCalculator.MiningPerHitDropChance(copper));
        var winner = ProductionChainCalculator.RecommendMiningReward([copper, observed], 1160, Inventory(), gold: false);
        Equal("Mithril", winner?.ActivityId);
        Equal(true, ProductionChainCalculator.Calculate(new GatheringObjectiveTarget("Mining", "Mithril", 1160),
            observed, Inventory()).Expected.TotalDuration is { Ticks: > 0 });
    }
    private static void MiningRecommendationRejectsInsufficientLogsAndLockedRocks()
    {
        var cycle = new MiningCycle(1, 0, 0, 0) { Rewards = new(10, []) };
        var slow = new GatheringActivitySnapshot("Slow", "Ore", true, 1000, 1, 1, 0, cycle);
        var fast = slow with
        {
            ActivityId = "Fast", RawHitInterval = 200,
            Cycle = cycle with { SightingsLogs = new("Log", 1) }
        };
        var locked = fast with { ActivityId = "Locked", IsAvailable = false, RawHitInterval = 100 };
        var unreconciled = fast with { ActivityId = "Unknown", Cycle = cycle with { Rewards = new(10, [], "Missing") } };
        Equal("Fast", ProductionChainCalculator.RecommendMiningReward([slow, fast, locked, unreconciled], 10,
            Inventory(("Log", 0)), gold: true)?.ActivityId);
        Equal("Slow", ProductionChainCalculator.RecommendMiningReward([slow, fast, locked, unreconciled], 50,
            Inventory(("Log", 0)), gold: true)?.ActivityId);
        Equal("Fast", ProductionChainCalculator.RecommendMiningReward([slow, fast, locked, unreconciled], 50,
            Inventory(("Log", 4)), gold: true)?.ActivityId);
    }

    private static void MiningRetainsProspectingAcrossFinalDoseAndSightingsRefill()
    {
        var cycle = new MiningCycle(.25, 0, 0, 0)
        {
            InitialProspecting = .5, SightingsLogs = new("Log", 1),
            Consumable = new("Potion", 1, 1)
            {
                Preservation = 0,
                Depleted = new(2000, 5, 1, 0, new MiningCycle(.25, 0, 0, 0))
            }
        };
        var rock = new GatheringActivitySnapshot("Rock", "Ore", true, 1000, 1, 1, 0, cycle)
            { Identity = new("Mining", "Mining", "Rock") };
        // The first hit has a .25 chance to finish. Otherwise retained progress is .75 and forces the next hit.
        var goldRock = rock with { Cycle = cycle with { Rewards = new(1, []), Consumable = null } };
        var result = ProductionChainCalculator.Calculate(
            new GatheringObjectiveTarget("Mining", "Rock", 1) { CountGoldValue = true }, goldRock,
            Inventory(("Log", 1))).Expected;
        Equal<TimeSpan?>(TimeSpan.FromSeconds(1.75), result.TotalDuration);

        // A one-hit rock uses its final dose before the ordinary phase and budgets manual log refills.
        rock = rock with { Cycle = cycle with { RawBreakChance = 1, Consumable = cycle.Consumable with
            { Depleted = new(2000, 5, 1, 0, new MiningCycle(1, 0, 0, 0)) } } };
        var forecast = ProductionChainCalculator.Calculate(new GatheringObjectiveTarget("Mining", "Rock", 3),
            rock, Inventory(("Log", 2))).Expected;
        Equal<TimeSpan?>(TimeSpan.FromSeconds(5), forecast.TotalDuration);
        Equal(new MiningRewardPhases("Potion", TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(4)), forecast.Gathering!.MiningPhases);
        Equal(new MiningLogEstimate(3, 1, 2), Child(forecast, "Log").MiningLogs);

        var mixed = ProductionChainCalculator.Calculate(new GatheringObjectiveTarget("Mining", "Rock", 1),
            rock with { Cycle = cycle }, Inventory(("Log", 5))).Expected;
        Equal<TimeSpan?>(TimeSpan.FromSeconds(4.5), mixed.TotalDuration);
    }

    private static void MiningTrainingProjectsUnlocksAndRetainsManualRock()
    {
        foreach (var level in new[] { 10, 30, 60, 80, 92, 99 })
            Equal(true, ProductionChainCalculator.IsMiningLevelObjective(level));
        Equal(false, ProductionChainCalculator.IsMiningLevelObjective(50));
        var cycle = new MiningCycle(1, 0, 0, 0);
        ProgressionMethod<ProductionChainCalculator.MiningLevelStats>[] methods =
        [
            new("Copper", 0, new(4, new(2000, cycle))),
            new("Iron", 8, new(10, new(1000, cycle))),
            new("External", null, new(100, new(100, cycle)))
        ];
        var result = ProductionChainCalculator.ForecastMiningLevel(methods, Inventory(), 0, 28, 100)!;
        Equal(TimeSpan.FromSeconds(6), result.Duration);
        Equal(new TrainingStep<double>("Copper", 2, 0, 8), result.Steps[0]);
        Equal(new TrainingStep<double>("Iron", 2, 8, 28), result.Steps[1]);
        var manual = ProductionChainCalculator.ForecastMiningLevel(methods, Inventory(), 0, 28, 100, "Iron")!;
        Equal(TimeSpan.FromSeconds(3), manual.Duration);
        Equal("Iron", manual.Steps.Single().ActivityId);
    }

    private static void MiningBankedLogsFundSeparateRoutesAndStopAtExhaustion()
    {
        const string starfall = "MelvorBase:StarfallSightingsLog";
        const string golden = "MelvorBase:GoldenStarfallSightingsLog";
        const string meteorite = "MelvorBase:MeteoriteSightingsLog";
        var inventory = Inventory((starfall, 1), (golden, 1), (meteorite, 1));
        var normal = new MiningCycle(1, 0, 0, 0) { Rewards = new(3, []) };
        var method = new ProgressionMethod<ProductionChainCalculator.MiningLevelStats>("Ordinary", 0, new(1, new(1000, normal)));
        var methods = new[] { starfall, golden, meteorite }.Select(log =>
            new ProgressionMethod<ProductionChainCalculator.MiningLevelStats>(log, 0,
                new(1, new(100, normal with { SightingsLogs = new(log, 0) })))).Append(method).ToArray();
        var route = ProductionChainCalculator.ForecastMiningLevel(methods, inventory, 0, 4, 100)!;
        Equal(TimeSpan.FromMilliseconds(1300), route.Duration);
        Equal(3, route.Logs.Count);
        foreach (var log in route.Logs.Values)
        {
            Equal(new MiningLogEstimate(1, 0, 1), log);
            Equal(true, log.RequiresManualReplenishment);
        }
        Equal("Ordinary", route.Steps.Last().ActivityId);

        var meteor = new GatheringActivitySnapshot("Meteorite", "Ore", true, 1000, 1, 1, 0,
            normal with { SightingsLogs = new(meteorite, 0) }) { Identity = new("Mining", "Mining", "Meteorite") };
        var target = new GatheringObjectiveTarget("Mining", "Meteorite", 2);
        var ordinary = ProductionChainCalculator.Calculate(target, meteor, inventory).Expected;
        Equal(new MiningLogEstimate(2, 0, 1), Child(ordinary, meteorite).MiningLogs);
        var gold = ProductionChainCalculator.Calculate(target with { Remaining = 3, CountGoldValue = true }, meteor, inventory).Expected;
        Equal(new MiningLogEstimate(1, 0, 1), Child(gold, meteorite).MiningLogs);
        var geode = meteor with { Cycle = normal with { RewardItemId = "ScorchedGeode", SightingsLogs = new(meteorite, 0),
            Rewards = new(0, [new("ScorchedGeode", GatheringRewardCadence.OnHit, 1, .25, 0)]) } };
        Equal(new MiningLogEstimate(4, 0, 1),
            Child(ProductionChainCalculator.Calculate(target with { Remaining = 1 }, geode, inventory).Expected, meteorite).MiningLogs);
    }

    private static void MiningLevelKeepsLateUnlockWhenSearchBudgetIsCrowded()
    {
        var rock = new MiningCycle(1, 0, 0, 0);
        foreach (var effect in new MiningConsumableLimit?[] { null, new("P2-B", 1, 1)
            { Preservation = 0, Depleted = new(1000, 1, 1, 0, rock) } })
        {
            var methods = new List<ProgressionMethod<ProductionChainCalculator.MiningLevelStats>>
            {
                new("Dawnsteel", 0, new(1, new(1000, rock with { Consumable = effect }))),
                new("Dragonite", 80, new(1, new(500, rock)))
            };
            methods.AddRange(Enumerable.Range(0, 80).Select(index =>
                new ProgressionMethod<ProductionChainCalculator.MiningLevelStats>($"Alternative{index}", index % 7 * 10,
                    new(1, new(1300, rock)))));
            var route = ProductionChainCalculator.ForecastMiningLevel(methods, Inventory(), 0, 100, 100)!;
            Equal(TimeSpan.FromSeconds(90), route.Duration);
            Equal("Dawnsteel", route.Steps.First().ActivityId);
            Equal(new TrainingStep<double>("Dragonite", 20, 80, 100), route.Steps.Last());
        }
    }

    private static void MiningGoldRanksFundedSightingsPrefixesAgainstOrdinaryRoute()
    {
        var rock = new MiningCycle(1, 0, 0, 0) { Rewards = new(2, []) };
        var ordinary = new GatheringActivitySnapshot("Dawnsteel", "Ore", true, 1000, 1, 1, 0, rock)
            { Identity = new("Mining", "Mining", "Dawnsteel") };
        GatheringActivitySnapshot Sightings(string id, string log, long equipped, decimal reward, double interval) =>
            ordinary with { ActivityId = id, RawHitInterval = interval,
                Cycle = rock with { SightingsLogs = new(log, equipped), Rewards = new(reward, []) } };
        var star = Sightings("Starfall", "Star", 0, 5, 1000);
        var golden = Sightings("Golden Starfall", "Gold", 1, 5, 1000);
        var meteor = Sightings("Meteorite", "Meteor", 0, 7, 1000);
        var poor = Sightings("Slow alternative using Starfall", "Star", 0, 1, 3000);
        var candidates = new[] { ordinary, star, golden, meteor, poor };
        var inventory = Inventory(("Star", 2), ("Gold", 1), ("Meteor", 1));
        var route = ProductionChainCalculator.RankMiningReward(candidates, 31, inventory, gold: true).Mixed!;
        Equal(TimeSpan.FromSeconds(7), route.Duration);
        Equal("Dawnsteel", route.Steps.Last().ActivityId);
        Equal(31m, route.Steps.Sum(step => step.EstimatedCredit));
        Equal(new MiningLogEstimate(2, 1, 1), route.Logs["Gold"]);
        Equal(new MiningLogEstimate(2, 0, 2), route.Logs["Star"]);
        Equal(new MiningLogEstimate(1, 0, 1), route.Logs["Meteor"]);
        Equal(true, route.Logs.Values.All(log => log.RequiresManualReplenishment));
        var unchanged = ProductionChainCalculator.RankMiningReward([ordinary, poor], 31, inventory, gold: true);
        Equal<ProductionChainCalculator.MiningGoldRoute?>(null, unchanged.Mixed);
        Equal("Dawnsteel", unchanged.Winner?.ActivityId);
    }
    private static void MiningRankingIdentifiesUntimedRocksOnly()
    {
        var ordinary = new MiningCycle(1, 0, 0, 0) { Rewards = new(3, []) };
        var effect = new MiningConsumableLimit("MiningPotionP2B", 1, 1)
            { Preservation = 0, Depleted = new(2000, 1, 1, 0, ordinary) };
        var supported = new GatheringActivitySnapshot("Supported", "Ore", true, 1000, 1, 1, 0, ordinary with { Consumable = effect });
        var unknown = supported with { ActivityId = "Unknown", Cycle = ordinary with { Consumable = effect with { Depleted = null } } };
        var shortStock = supported with { ActivityId = "Unfunded", Cycle = ordinary with { SightingsLogs = new("Log", 0) } };
        var ranking = ProductionChainCalculator.RankMiningReward([supported, unknown, shortStock], 6,
            Inventory(("Log", 0)), gold: true);
        Equal("Supported", ranking.Winner?.ActivityId);
        Equal("Unknown", ranking.Untimed.Single());
    }
    private static GatheringActivitySnapshot MiningOptimizationRock(params string[] options)
    {
        var ordinary = new MiningCycle(.25, 0, 0, 0) { Rewards = new(1, []) };
        var basis = new MiningOptimizationProfile("MelvorBase:Ore", new(1000, 10, 1, 0, ordinary),
            .25, 0, 1000, 0, 0, 1, 100, 2,
            options.Select(id => new MiningFiniteSupply(id, 0, 0, id == ProductionChainCalculator.MiningNails)).ToArray());
        return new("Rock", "Ore", true, 1000, 1, 1, 0, ordinary with { Optimization = basis })
            { Identity = new("MelvorBase:Mining", "Mining", "Rock") };
    }

    private static void MiningOptimizerProbesLowerFundedBatch()
    {
        var potion = ProductionChainCalculator.MiningPotionIds[1];
        var rock = MiningOptimizationRock(potion);
        var brew = Recipe("Brew", potion, 25, [new("Herb", 1)], interval: 4000);
        var request = new ProductionPlanRequest(new("Ore", 100), Inventory((potion, 100), ("Herb", 6)),
            [brew.Wrapper], [brew.Definition]) { Model = CalculationModel.Expected };
        var plan = ProductionChainCalculator.OptimizeMiningReward(request, [rock], 100, false, "Rock").Plan!;
        Equal(true, plan.TotalDuration <= TimeSpan.FromSeconds(218.313));
        Equal<decimal?>(200, Child(plan, potion).RequiredQuantity);
    }

    private static void WoodcuttingOptimizerProbesLowerFundedBatch()
    {
        var potion = ProductionChainCalculator.WoodcuttingSupplyIds[1];
        var tree = WoodcuttingOptimizationTree("Tree", potion);
        var brew = Recipe("Brew", potion, 25, [new("Herb", 1)], interval: 3000);
        var request = new ProductionPlanRequest(new("Log", 1), Inventory((potion, 65), ("Herb", 6)),
            [brew.Wrapper], [brew.Definition]) { Model = CalculationModel.Expected };
        var route = ProductionChainCalculator.OptimizeWoodcuttingReward(request, [tree], 10, "GP", "Tree")!;
        Equal(true, route.Duration <= TimeSpan.FromSeconds(97.657));
        Equal<decimal?>(90, route.Supplies!.Single().RequiredQuantity);
    }

    private static void CookingOptimizerProbesIntermediateFundedStock()
    {
        var mitts = new ProductionChainCalculator.CookingSupply(ProductionChainCalculator.CookingMitts, 0, 30);
        var meal = Recipe("Cook", "Meal", 1, [new("Raw", 1)], interval: 1000);
        var craft = Recipe("MakeMitts", mitts.Id, 25, [new("Fur", 1)], interval: 7000);
        var effective = meal.Wrapper with { Stats = meal.Wrapper.Stats! with
        {
            Cooking = new(.5, 0) { Optimization = new(0, 69, [mitts]) }
        } };
        var request = new ProductionPlanRequest(new("Meal", 100) { SourceRecipeId = "Cook" },
            Inventory(("Raw", 2000), ("Fur", 8), (mitts.Id, 60)), [effective, craft.Wrapper],
            [meal.Definition, craft.Definition]) { Model = CalculationModel.Expected };
        var result = ProductionChainCalculator.Calculate(request).Expected;
        Equal(true, result.TotalDuration <= TimeSpan.FromSeconds(164.479));
        Equal(true, Child(result, mitts.Id).ShortageQuantity > 0);
    }

    private static void RecursivePilotComparesRabbitFurParentDuration()
    {
        const string fur = "Test:HuntingMaterial";
        const string potion = "MelvorBase:HuntingPotionP2A";
        var mitts = ProductionChainCalculator.CookingMitts;
        var (meal, cooking) = Recipe("Meal", "Meal", 1, [new("Ingredients", 1)], interval: 3000);
        var stats = cooking.Stats! with { Cooking = new(ProductionChainCalculator.CookingSuccess(236, 340), .5)
            { Optimization = new(236, 340, [new(mitts, 0, 30)]) } };
        var mittRecipe = Recipe("MakeMitts", mitts, 25, [new(fur, 1)], interval: 100);
        var furRow = new GatheringReward(fur, GatheringRewardCadence.OnCompletion, 10, 1, 1);
        var cycle = ChickenHunt with
        {
            RawSurveyInterval = 0, RawSurveySuccessChance = 1, RawTrappingSuccessChance = .5, RawFreshTrappingChance = .5,
            RawConsecutiveFailureBonus = 0, RawTrappingReattemptChance = 0, TrackingSteps = (1, 1),
            TrackingInterval = (1000, 1000), TrappingInterval = (1000, 1000), TrapItemId = null, TraplessEnabled = true,
            JournalLevel = 25, Journal = new(0, 0, 10, []),
            Rewards = new([furRow], [], new(25, 0, 0), 0)
        };
        ProductionChainNode Forecast(bool pilot)
        {
            var hunt = cycle with { Optimization = pilot ? new([new(potion, 0, 0)], 0, 0, [furRow], []) : null };
            var target = new ProductionTarget("Meal", 1500) { SourceRecipeId = meal.RecipeId, SourceSkillId = "MelvorBase:Cooking" };
            var request = new ProductionPlanRequest(target, Inventory(("Ingredients", 10_000), (fur, 0), (mitts, 0), (potion, 100)),
                [cooking with { EntityId = "MelvorBase:Cooking", Stats = stats }, mittRecipe.Wrapper],
                [meal, mittRecipe.Definition],
                [new("BushlandRabbit", fur, true, null, 10, null, null, hunt)
                    { Identity = new("MelvorBase:Hunting", "Hunting", "Bushland Rabbit") }]) { Model = CalculationModel.Expected };
            return ProductionChainCalculator.Calculate(request).Expected;
        }
        var control = Forecast(false);
        var assisted = Forecast(true);
        Equal(true, assisted.TotalDuration < control.TotalDuration);
        var supply = Child(Child(Child(assisted, mitts), fur), potion);
        Equal(supply.RequiredQuantity, supply.InventoryUsed);
        Equal<decimal?>(0, supply.ShortageQuantity);
    }

    private static void RecursivePilotComparesSushiParentDuration()
    {
        const string sushi = "MelvorBase:TunaSharkSushi";
        var mitts = ProductionChainCalculator.CookingMitts;
        var food = new ThievingTraining.Food(sushi, 0, 20, 20, 19, 20, 1, 0, true);
        var method = ThievingOptimizationMethod([new(new(sushi, 0, 1), food)], damage: 1);
        var activity = ThievingOptimizationActivity(method);
        var target = new GatheringObjectiveTarget("MelvorBase:Thieving", "NPC", 500);
        var (recipe, wrapper) = Recipe("Sushi", sushi, 4, [new("Ingredient", 1)], 1000);
        ProductionChainNode Forecast(int availableMitts)
        {
            var stats = wrapper.Stats! with { Cooking = new(ProductionChainCalculator.CookingSuccess(25, 100), 0)
                { Optimization = new(25, 100, [new(mitts, availableMitts, 30)]) } };
            var request = new ProductionPlanRequest(new(sushi, 1), Inventory(("Ingredient", 1000), (sushi, 0)),
                [wrapper with { Stats = stats }], [recipe]);
            return ProductionChainCalculator.OptimizeThievingObjective(request, target, activity);
        }
        var ordinary = Forecast(0);
        var assisted = Forecast(1000);
        Equal(true, assisted.TotalDuration < ordinary.TotalDuration);
        Equal(true, Child(assisted, sushi).Ingredients!.Any(row => row.Id == mitts));
    }

    private static void RecursivePilotComparesRuniteParentDuration()
    {
        const string ore = "Test:MiningMaterial";
        const string smithing = "MelvorBase:Smithing";
        var potion = ProductionChainCalculator.MiningPotionIds[1];
        var second = ProductionChainCalculator.MiningPotionIds[2];
        var rock = MiningOptimizationRock(potion, second) with { ItemId = ore };
        var (forge, wrapper) = Recipe("ForgeRunite", "Bar", 1, [new(ore, 1)]);
        var stats = wrapper.Stats! with { Steps = 3, RawStepSkipping = 0, SkipOnEachStep = true,
            SmithingOptimization = new([new(ProductionChainCalculator.SmithingPotionIds[0], 0, 0, 1)], new(0, 0, 1000, 800, 0, 10, 11)) };
        ProductionChainNode Forecast(int brewInterval, bool compete = false, int owned = 0, int crafts = 100, int weakerOwned = 0)
        {
            var brew = Recipe("RuniteBrew", potion, 100, [new("Herb", 1)], interval: brewInterval);
            var costs = compete ? stats with { ItemCosts = [new(ore, 1), new("Herb", 1)] } : stats;
            var target = new ProductionTarget("Bar", crafts)
            { SourceSkillId = smithing, SourceRecipeId = forge.RecipeId, Unit = ProductionTargetUnit.CompletedCrafts };
            var request = new ProductionPlanRequest(target, Inventory((ore, 0), ("Herb", compete ? 100 : 20), (potion, owned), (second, weakerOwned)),
                [wrapper with { EntityId = smithing, Stats = costs }, brew.Wrapper],
                [forge with { SkillId = smithing }, brew.Definition], [rock]) { Model = CalculationModel.Expected };
            return ProductionChainCalculator.Calculate(request).Expected;
        }
        var slow = Forecast(1_000_000);
        var fast = Forecast(1000);
        if (fast.TotalDuration >= slow.TotalDuration || fast.TotalDuration is null)
            throw new InvalidOperationException($"Expected the inexpensive Mining potion to win. Cheap: {fast.TotalDuration}, expensive: {slow.TotalDuration}.");
        Equal(true, Child(fast, ore).Ingredients!.Any(row => row.Id == potion));
        Equal(false, Child(slow, ore).Ingredients!.Any(row => row.Id == potion));
        var competing = Forecast(1000, compete: true);
        Equal(false, Child(competing, ore).Ingredients!.Any(row => row.Id == potion));
        Equal<decimal?>(0, Child(competing, "Herb").ShortageQuantity);
        var largeOwned = Forecast(1_000_000, owned: 750, crafts: 1000);
        var unassisted = Forecast(1_000_000, crafts: 1000);
        Equal<decimal?>(750, Child(Child(largeOwned, ore), potion).RequiredQuantity);
        Equal(Child(unassisted, ore).RequiredQuantity, Child(largeOwned, ore).RequiredQuantity);
        Equal(true, largeOwned.TotalDuration < unassisted.TotalDuration);
        var switchRoute = Forecast(1000, crafts: 1000, weakerOwned: 750);
        var noSwitch = Forecast(1_000_000, crafts: 1000, weakerOwned: 750);
        var miningSupplies = Child(switchRoute, ore).Ingredients!;
        Equal(true, miningSupplies.Select(row => row.Id).SequenceEqual([second, potion]));
        Equal<decimal?>(750, miningSupplies[0].InventoryUsed);
        Equal(true, switchRoute.TotalDuration < noSwitch.TotalDuration);
    }

    private static void SmithingOptimizerProbesIntermediateFundedStock()
    {
        const string skill = "MelvorBase:Smithing";
        var potion = ProductionChainCalculator.SmithingPotionIds[0];
        var (recipe, wrapper) = Recipe("Forge", "Dagger", 1, [new("Bar", 1)]);
        var target = new ProductionTarget("Dagger", 100) { SourceSkillId = skill, SourceRecipeId = recipe.RecipeId, Unit = ProductionTargetUnit.CompletedCrafts };
        var stats = wrapper.Stats! with { Steps = 3, RawStepSkipping = 0, SkipOnEachStep = true,
            SmithingOptimization = new([new(potion, 0, 0, 1)], new(0, 0, 1000, 800, 0, 10, 11)) };
        var brew = Recipe("Brew", potion, 25, [new("Herb", 1)], interval: 10000);
        var request = new ProductionPlanRequest(target, Inventory(("Bar", 100), ("Herb", 6), (potion, 100)),
            [wrapper with { EntityId = skill, Stats = stats }, brew.Wrapper], [recipe with { SkillId = skill }, brew.Definition])
            { Model = CalculationModel.Expected };
        var result = ProductionChainCalculator.Calculate(request).Expected;
        Equal(true, result.TotalDuration <= TimeSpan.FromSeconds(242));
        Equal(true, Child(result, potion).ShortageQuantity > 0);
    }

    private static void MiningOptimizerComparesProcurementAndPartialCoverage()
    {
        var potion = ProductionChainCalculator.MiningPotionIds[1];
        var rock = MiningOptimizationRock(potion);
        var baseline = ProductionChainCalculator.Calculate(new("MelvorBase:Mining", "Rock", 100), rock, Inventory()).Expected;
        var cheap = Recipe("Brew", potion, 100, [new("Herb", 1)]);
        var expensive = Recipe("Brew", potion, 100, [new("Herb", 1)], interval: 1000000);
        var partial = Recipe("Brew", potion, 1, [new("Herb", 1)], interval: 100);
        ProductionChainNode Forecast((ArtisanRecipeSnapshot Definition, EffectiveArtisanRecipeSnapshot Wrapper) recipe, int herbs)
        {
            var request = new ProductionPlanRequest(new("Ore", 100), Inventory(("Herb", herbs)), [recipe.Wrapper], [recipe.Definition]);
            return ProductionChainCalculator.OptimizeMiningReward(request, [rock], 100, false, "Rock").Plan!;
        }
        var winner = Forecast(cheap, 10);
        Equal(true, winner.TotalDuration < baseline.TotalDuration);
        Equal(true, winner.PreparationDuration > TimeSpan.Zero);
        Equal(true, winner.Ingredients!.Any(row => row.Id == potion));
        Equal(baseline.TotalDuration, Forecast(expensive, 10).TotalDuration);
        var limited = Forecast(partial, 10);
        Equal(true, limited.TotalDuration < baseline.TotalDuration);
        Equal(true, limited.Ingredients!.Any(row => row.Id == potion));
    }

    private static void MiningOptimizerCombinesOwnedSuppliesForLevelAndGold()
    {
        var potion = ProductionChainCalculator.MiningPotionIds[1];
        var splint = ProductionChainCalculator.MiningSplint;
        var rock = MiningOptimizationRock(potion, splint);
        var inventory = Inventory((potion, 1000), (splint, 1000));
        var request = new ProductionPlanRequest(new("Ore", 100), inventory, [], []);
        var baseline = ProductionChainCalculator.ForecastMiningLevel([new("Rock", 0, new(10, new(1000, (MiningCycle)rock.Cycle!)))],
            inventory, 0, 1000, 10000, "Rock")!;
        var level = ProductionChainCalculator.OptimizeMiningLevel(request, [new(rock, 0, 10)], 0, 1000, 10000, "Rock")!;
        Equal(true, level.Duration < baseline.Duration);
        Equal("Rock", level.Steps[0].ActivityId);
        Equal(true, level.Steps[0].Materials.Any(row => row.Id == potion));
        Equal(true, level.Steps[0].Materials.Any(row => row.Id == splint));
        var gold = ProductionChainCalculator.OptimizeMiningReward(request, [rock], 100, true).Plan!;
        Equal(true, gold.Ingredients!.Any(row => row.Id == potion));
        Equal(true, gold.Ingredients!.Any(row => row.Id == splint));
    }

    private static void MiningOptimizerCreditsProcurementXp()
    {
        var potion = ProductionChainCalculator.MiningPotionIds[1];
        var rock = MiningOptimizationRock(potion);
        var brew = Recipe("Brew", potion, 100, [new("IngredientOre", 1)]);
        ProductionChainCalculator.MiningLevelRoute Forecast(double target, double award, bool unlock = false, bool shatter = false)
        {
            var source = new GatheringActivitySnapshot("IngredientRock", "IngredientOre", true, 1000, 1, 1, shatter ? 1 : 0,
                new MiningCycle(1, 0, shatter ? 1 : 0, 0) { BreakXp = award })
                { Identity = new("MelvorBase:Mining", "Mining", "IngredientRock") };
            var request = new ProductionPlanRequest(new("Ore", 1), Inventory(), [brew.Wrapper], [brew.Definition], [source])
                { Model = CalculationModel.Expected };
            var cycle = (MiningCycle)rock.Cycle!;
            var fast = rock with { ActivityId = "FastRock", IsAvailable = false,
                Cycle = cycle with { Optimization = cycle.Optimization! with { Ordinary = cycle.Optimization.Ordinary with { BreakXp = 100 } } } };
            return ProductionChainCalculator.OptimizeMiningLevel(request, unlock ? [new(rock, 0, 10), new(fast, 150, 100)] : [new(rock, 0, 10)],
                0, target, 10000, unlock ? null : "Rock")!;
        }
        var baseline = Forecast(1000, 0);
        var credited = Forecast(1000, 50);
        Equal(true, credited.Duration < baseline.Duration);
        Equal(true, credited.Steps[0].StartXp > 0);
        Equal(true, credited.Steps.Sum(step => step.Actions) < baseline.Steps.Sum(step => step.Actions));
        var completed = Forecast(100, 100);
        Equal(TimeSpan.FromSeconds(2), completed.Duration);
        Equal(0d, completed.Steps.Sum(step => step.Actions));
        Equal(true, completed.Steps[0].Materials.Any(row => row.Id == potion));
        var unlocked = Forecast(1000, 200, unlock: true);
        Equal("FastRock", unlocked.Steps[0].ActivityId);
        Equal(true, unlocked.Steps[0].StartXp >= 150);
        var shatter = Forecast(1000, 50, shatter: true);
        var acquired = shatter.Steps[0].Materials.Single(row => row.Id == potion).Ingredients!.Single(row => row.Id == "IngredientOre");
        Equal(100d * acquired.Gathering!.CyclesRequired!.Value, shatter.Steps[0].StartXp);
        Console.WriteLine($"Mining procurement XP fixture: {baseline.Duration} -> {credited.Duration}; preparation-only {completed.Duration}");
    }

    private static void CookingOptimizerCreditsProcurementXp()
    {
        var mitts = new ProductionChainCalculator.CookingSupply(ProductionChainCalculator.CookingMitts, 0, 30);
        var train = CookLevel("Train", "Raw", 10, 0, 0, 69) with { OptionalSupplies = [mitts] };
        var make = Recipe("Make", mitts.Id, 10, [new("Ingredient", 1)]);
        ProductionChainCalculator.LevelForecast Forecast(double target, double award, bool unlock = false)
        {
            var prep = CookLevel("Make", "Ingredient", award, null, 0, 69);
            var wrapper = make.Wrapper with { Stats = make.Wrapper.Stats! with { Cooking = new(.5, 0) } };
            var request = new ProductionPlanRequest(new("Cooked", 1), Inventory(("Raw", 1000), ("Ingredient", 1000)),
                [wrapper], [make.Definition]) { Model = CalculationModel.Expected };
            var fast = CookLevel("Fast", "Raw", 10, 40, 0, 69, 100) with { OptionalSupplies = [mitts] };
            return ProductionChainCalculator.ForecastCookingLevel(request, unlock ? [train, prep, fast] : [train, prep],
                [new(1, 0)], 0, target, 10000, unlock ? null : "Train")!;
        }
        var ordinary = Forecast(100, 0);
        var credited = Forecast(100, 20);
        Equal(true, credited.Plan.TotalDuration < ordinary.Plan.TotalDuration);
        Equal(40d, credited.Steps[0].StartXp);
        Equal(6L, credited.Steps.Sum(step => step.Actions));
        var completed = Forecast(30, 30);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(2), completed.Plan.TotalDuration);
        Equal(0L, completed.Steps.Sum(step => step.Actions));
        Equal(30d, completed.Steps[0].EndXp);
        Equal(true, completed.Steps[0].Materials.Any(row => row.Id == mitts.Id));
        var unlocked = Forecast(100, 40, true);
        Equal("Fast", unlocked.Steps[0].RecipeId);
        Equal(true, unlocked.Steps[0].StartXp >= 40);
        Equal(false, unlocked.Plan.IsLocked);
        Console.WriteLine($"Cooking procurement XP fixture: {ordinary.Plan.TotalDuration} -> {credited.Plan.TotalDuration}; preparation-only {completed.Plan.TotalDuration}");
    }

    private static void MiningOptimizerUsesSuperPotionForGeodes()
    {
        var potion = ProductionChainCalculator.MiningPotionIds[5];
        var rock = MiningOptimizationRock(potion);
        var cycle = (MiningCycle)rock.Cycle!;
        var ordinary = cycle.Optimization!.Ordinary.Cycle with
        {
            RewardItemId = "MelvorBase:Geode",
            Rewards = new(1, [new("MelvorBase:Geode", GatheringRewardCadence.OnHit, 1, .005, 0)])
        };
        rock = rock with { Cycle = ordinary with { Optimization = cycle.Optimization with { Ordinary = cycle.Optimization.Ordinary with { Cycle = ordinary } } } };
        var inventory = Inventory((potion, 1000));
        var request = new ProductionPlanRequest(new("MelvorBase:Geode", 5), inventory, [], []);
        var result = ProductionChainCalculator.OptimizeMiningReward(request, [rock], 5, false);
        Equal(true, result.Plan!.Ingredients!.Any(row => row.Id == potion));
        Equal(true, result.Plan.TotalDuration < ProductionChainCalculator.Calculate(new("MelvorBase:Mining", "Rock", 5), rock, inventory).Expected.TotalDuration);
    }

    private static MiningFiniteProfile MiningCombinationProfile()
    {
        MiningFiniteSupply[] supplies = [new("Potion", 1, 0, false), new("Splint", 1, 0, false), new("Nails", 2, 0, true)];
        var profiles = Enumerable.Range(0, 8).Select(mask => new MiningDepletedStats((mask & 2) != 0 ? 900 : 1000,
            10, (mask & 1) != 0 ? 2 : 1, 0, new MiningCycle(1, (mask & 4) != 0 ? .03 : 0, 0, 0)
                { Rewards = new(1, []) })).ToArray();
        return new(supplies, profiles);
    }

    private static void MiningFiniteCombinationRetainsFinalRewardsAndTimer()
    {
        var profile = MiningCombinationProfile();
        var rock = profile.Profiles[7].Cycle with { FiniteSupplies = profile, SightingsLogs = new("Log", 3) };
        var source = new GatheringActivitySnapshot("Rock", "Ore", true, 900, 2, 2, 0, rock);
        var estimate = GatheringCalculator.Calculate(source, 4, false);
        Equal<TimeSpan?>(TimeSpan.FromMilliseconds(2800), estimate.Duration);
        Equal<decimal?>(4, estimate.Output);
        Equal<long?>(3, estimate.MiningHitsRequired);
        Equal(1L, estimate.MiningSupplyDosesUsed!["Potion"]);
        Equal(1L, estimate.MiningSupplyDosesUsed["Splint"]);
        Equal(2L, estimate.MiningSupplyDosesUsed["Nails"]);
        var refill = GatheringCalculator.Calculate(source with { Cycle = rock with { SightingsLogs = new("Log", 1) } }, 4, false);
        Equal<TimeSpan?>(TimeSpan.FromMilliseconds(2900), refill.Duration);
        var gold = GatheringCalculator.Calculate(source, 4, false, countGoldValue: true, countActions: true);
        Equal<TimeSpan?>(estimate.Duration, gold.Duration);
        var prefix = GatheringCalculator.ForecastMiningGoldPrefix(source, 2, default);
        Equal<TimeSpan?>(TimeSpan.FromMilliseconds(1800), prefix.Duration);
        Equal<decimal?>(3, prefix.Output);
        var preserved = profile with { Supplies = [profile.Supplies[0] with { Preservation = .5 }, profile.Supplies[1], profile.Supplies[2]] };
        var withPreservation = GatheringCalculator.Calculate(source with { Cycle = rock with { FiniteSupplies = preserved } }, 5, false);
        Equal<TimeSpan?>(TimeSpan.FromMilliseconds(2800), withPreservation.Duration);
        Equal(1L, withPreservation.MiningSupplyDosesUsed!["Potion"]);
    }

    private static void MiningFiniteNailsCarryFinalProspectingAndShareLogs()
    {
        var ordinary = new MiningCycle(.5, 0, 0, 0);
        var assisted = ordinary with { RawMinimumProspecting = .5 };
        var profile = new MiningFiniteProfile([new("Nails", 1, 0, true)],
            [new(1000, 10, 1, 0, ordinary), new(1000, 10, 1, 0, assisted)]);
        var source = new GatheringActivitySnapshot("Rock", "Ore", true, 1000, 1, 1, 0,
            assisted with { FiniteSupplies = profile, SightingsLogs = new("Log", 4) });
        var result = GatheringCalculator.Calculate(source, 3, true, countActions: true);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(4), result.Duration);
        Equal<long?>(4, result.MiningHitsRequired);
        Equal(1L, result.MiningSupplyDosesUsed!["Nails"]);
    }

    private static void MiningLevelSwitchesAtDepletion()
    {
        var ordinary = new MiningCycle(1, 0, 0, 0);
        var finite = new MiningFiniteProfile([new("Potion", 4, 0, true)],
            [new(2000, 10, 1, 0, ordinary), new(1000, 10, 1, 0, ordinary)]);
        var fast = new ProgressionMethod<ProductionChainCalculator.MiningLevelStats>(
            "Fast", 0, new(10, new(1000, ordinary with { FiniteSupplies = finite })));
        var steady = new ProgressionMethod<ProductionChainCalculator.MiningLevelStats>(
            "Steady", 0, new(10, new(1500, ordinary)));
        var route = ProductionChainCalculator.ForecastMiningLevel([fast, steady], Inventory(), 0, 100, 100)!;
        Equal(TimeSpan.FromSeconds(13), route.Duration);
        Equal(true, route.Steps.SequenceEqual([new("Fast", 4, 0, 40), new("Steady", 6, 40, 100)]));
        Equal(4d, route.FiniteSpent["Potion"]);
    }

    private static void MiningFiniteCombinationCarriesAcrossLevelAndAcquisition()
    {
        var profile = MiningCombinationProfile();
        var cycle = profile.Profiles[7].Cycle with { FiniteSupplies = profile, SightingsLogs = new("Log", 3) };
        var method = new ProgressionMethod<ProductionChainCalculator.MiningLevelStats>("Rock", 0, new(10, new(900, cycle)),
            [new(10, new(10, new(900, cycle)))]);
        var route = ProductionChainCalculator.ForecastMiningLevel([method], Inventory(), 0, 30, 100, "Rock")!;
        Equal(TimeSpan.FromMilliseconds(2800), route.Duration);
        Equal(3L, route.Logs["Log"].Required);
        var source = new GatheringActivitySnapshot("Rock", "Ore", true, 900, 2, 2, 0,
            cycle with { SightingsLogs = null });
        var plan = CalculateWithGathering("Kit", 1, Inventory(), [source],
            Recipe("Kit", "Kit", 1, [new("PartA", 1), new("PartB", 1)]),
            Recipe("PartA", "PartA", 1, [new("Ore", 2)]), Recipe("PartB", "PartB", 1, [new("Ore", 2)])).Expected;
        var first = Child(Child(plan, "PartA"), "Ore");
        var second = Child(Child(plan, "PartB"), "Ore");
        Equal<TimeSpan?>(TimeSpan.FromMilliseconds(900), first.ProductionDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(2), second.ProductionDuration);
    }

    private static void MiningFiniteGeodeRewardStopsWhenEffectExpires()
    {
        var ordinary = new MiningCycle(1, 0, 0, 0) { Rewards = new(1,
            [new("Geode", GatheringRewardCadence.OnHit, 1, 0, 1)]) };
        var assisted = ordinary with { Rewards = new(1, [new("Geode", GatheringRewardCadence.OnHit, 1, 1, 1)]) };
        var profile = new MiningFiniteProfile([new("SuperMiningPotionP2B", 1, 0, false)],
            [new(1000, 10, 1, 0, ordinary), new(1000, 10, 1, 0, assisted)]);
        var source = new GatheringActivitySnapshot("Rock", "Geode", true, 1000, 1, 1, 0,
            assisted with { RewardItemId = "Geode", FiniteSupplies = profile });
        Equal<TimeSpan?>(TimeSpan.FromSeconds(1), GatheringCalculator.Calculate(source, 1, false).Duration);
        Equal<TimeSpan?>(null, GatheringCalculator.Calculate(source, 2, false).Duration);
    }

    private static void MiningTrainingUsesFinalDoseAndEffectiveShatterXp()
    {
        var ordinary = new MiningCycle(1, 0, 0, 0);
        var effect = new MiningConsumableLimit("Potion", 1, 1)
        {
            ConsumedOnBreak = true, Preservation = 0, Depleted = new(2000, 4, 1, 0, ordinary)
        };
        var boosted = ordinary with { RawShatterChance = 1, Consumable = effect };
        var method = new ProgressionMethod<ProductionChainCalculator.MiningLevelStats>("Rock", 0, new(4, new(1000, boosted)));
        var result = ProductionChainCalculator.ForecastMiningLevel([method], Inventory(), 0, 12, 100)!;
        Equal(TimeSpan.FromSeconds(3), result.Duration);
        Equal(new TrainingStep<double>("Rock", 2, 0, 12), result.Steps.Single());

        var preserved = new ProgressionMethod<ProductionChainCalculator.MiningLevelStats>("Rock", 0,
            new(4, new(1000, boosted with { Consumable = effect with { Preservation = .5 } })));
        Equal(TimeSpan.FromSeconds(2),
            ProductionChainCalculator.ForecastMiningLevel([preserved], Inventory(), 0, 12, 100)!.Duration);
    }

    private static void MiningConsumableBalancesAreSharedAcrossAcquisition()
    {
        var ordinary = new MiningCycle(1, 0, 0, 0);
        var boosted = ordinary with
        {
            Consumable = new("Potion", 1, 1) { Preservation = 0, Depleted = new(2000, 4, 1, 0, ordinary) }
        };
        var ore = new GatheringActivitySnapshot("Ore", "Ore", true, 1000, 1, 1, 0, boosted);
        var coal = ore with { ActivityId = "Coal", ItemId = "Coal" };
        var kit = Recipe("Kit", "Kit", 1, [new("Ore", 1), new("Coal", 1)]);
        var plan = CalculateWithGathering("Kit", 1, Inventory(), [ore, coal], kit).Expected;
        Equal<TimeSpan?>(TimeSpan.FromSeconds(3), plan.PreparationDuration);
    }
    private static void MiningSightingsLogsBudgetEveryHitAndRefreshBothBalances()
    {
        var cycle = new MiningCycle(0.5, 0.25, 0, 0) { SightingsLogs = new("Log", 1), Rewards = new(3, []) };
        var rock = new GatheringActivitySnapshot("Rock", "Ore", true, 1_000, 1, 1, 0, cycle)
            { Identity = new("Mining", "Mining", "Rock") };
        var inventory = Inventory(("Log", 2));
        var target = new GatheringObjectiveTarget("Mining", "Rock", 2);
        var plan = ProductionChainCalculator.Calculate(target, rock, inventory);
        var expected = Child(plan.Expected, "Log").MiningLogs!;
        var conservative = Child(plan.Conservative, "Log").MiningLogs!;
        Equal(new MiningLogEstimate(3, 1, 2), expected);
        Equal(1L, expected.EquippedUsed);
        Equal(2L, expected.BankUsed);
        Equal(true, expected.RequiresManualReplenishment);
        Equal<long?>(0, expected.Shortage);
        Equal(new MiningLogEstimate(4, 1, 2), conservative);
        Equal<long?>(1, conservative.Shortage);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(3), plan.Expected.TotalDuration);

        var oneHit = rock with { Cycle = cycle with { RawBreakChance = 1 } };
        var finalLog = ProductionChainCalculator.Calculate(target with { Remaining = 3, CountGoldValue = true },
            oneHit, Inventory()).Expected;
        Equal<TimeSpan?>(TimeSpan.FromSeconds(1), finalLog.TotalDuration);
        Equal(new MiningLogEstimate(1, 1, 0), Child(finalLog, "Log").MiningLogs);

        var inputs = ProductionChainCalculator.CaptureInputs(target, rock, inventory);
        Equal(false, inputs.SequenceEqual(ProductionChainCalculator.CaptureInputs(target, rock, Inventory(("Log", 1)))));
        Equal(false, inputs.SequenceEqual(ProductionChainCalculator.CaptureInputs(target,
            rock with { Cycle = cycle with { SightingsLogs = new("Log", 0) } }, inventory)));
    }

    private static void MiningSightingsLogsAreSharedAcrossDependenciesAndRollback()
    {
        var rock = new GatheringActivitySnapshot("Rock", "Ore", true, 1_000, 1, 1, 0,
            new MiningCycle(1, 0, 0, 0) { SightingsLogs = new("Log", 2) });
        var plan = CalculateWithGathering("Kit", 1, Inventory(("Log", 2)), [rock],
            Recipe("Kit", "Kit", 1, [new("First", 1), new("Part", 1), new("Last", 1)]),
            Recipe("First", "First", 1, [new("Ore", 1)]),
            Recipe("AAttempt", "Part", 1, [new("Ore", 2), new("Unavailable", 1)]),
            Recipe("BFallback", "Part", 1, [new("Ore", 2)]),
            Recipe("Last", "Last", 1, [new("Ore", 2)])).Expected;

        Equal(new MiningLogEstimate(1, 2, 2), Child(Child(Child(plan, "First"), "Ore"), "Log").MiningLogs);
        var part = Child(plan, "Part");
        Equal("BFallback", part.RecipeId);
        Equal(new MiningLogEstimate(2, 1, 2), Child(Child(part, "Ore"), "Log").MiningLogs);
        var last = Child(Child(Child(plan, "Last"), "Ore"), "Log");
        Equal(new MiningLogEstimate(2, 0, 1), last.MiningLogs);
        Equal<decimal?>(1, last.ShortageQuantity);
    }

    private static void MiningInsufficientLogsAllowAnotherGatheringRoute()
    {
        var cycle = new MiningCycle(1, 0, 0, 0);
        var finite = new GatheringActivitySnapshot("A", "Ore", true, 1_000, 1, 1, 0,
            cycle with { SightingsLogs = new("Log", 1) });
        var ordinary = finite with { ActivityId = "B", RawHitInterval = 5_000, Cycle = cycle };
        var later = finite with { ActivityId = "C", ItemId = "OtherOre" };
        var shared = CalculateWithGathering("Kit", 1, Inventory(), [finite, ordinary, later],
            Recipe("Kit", "Kit", 1, [new("Ore", 2), new("OtherOre", 1)])).Expected;
        Equal("B", Child(shared, "Ore").Gathering!.ActivityId);
        Equal(new MiningLogEstimate(1, 1, 0), Child(Child(shared, "OtherOre"), "Log").MiningLogs);
    }

    private static void GatheredSurplusAndBankStockAreSharedAcrossBranches()
    {
        var result = CalculateWithGathering("Kit", 1, Inventory(("Log", 1)),
            [new("Tree", "Log", true, 1_000, 4, null, 0, new WoodcuttingCycle(2, 0, 0, 0))],
            Recipe("KitRecipe", "Kit", 1, [new("Left", 1), new("Right", 1)]),
            Recipe("LeftRecipe", "Left", 1, [new("Log", 2)]),
            Recipe("RightRecipe", "Right", 1, [new("Log", 2)])).Expected;

        var left = Child(Child(result, "Left"), "Log");
        var right = Child(Child(result, "Right"), "Log");
        Equal<decimal?>(1, left.InventoryUsed);
        Equal(new GatheringActivityEstimate("Tree", 1), left.Gathering);
        Equal<decimal?>(0, right.InventoryUsed);
        Equal(2m, right.ProjectedSurplusUsed);
        Equal<GatheringActivityEstimate?>(null, right.Gathering);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(5), result.TotalDuration);
    }

    private static void ExpectedGatheringExcessIsNotAvailableToSiblings()
    {
        var tree = new GatheringActivitySnapshot("Tree", "Log", true, 1000, 1, 1, .5, new WoodcuttingCycle(2, 0, 0, 0));
        var result = CalculateWithGathering("Meal", 1, Inventory(("Log", 0)), [tree],
            Recipe("Meal", "Meal", 1, [new("Left", 1), new("Right", 1)]),
            Recipe("Left", "Left", 1, [new("Log", 1)]),
            Recipe("Right", "Right", 1, [new("Log", 1)])).Expected;
        var first = Child(Child(result, "Left"), "Log");
        var second = Child(Child(result, "Right"), "Log");
        Equal(true, first.Outputs!.Single().Quantity > first.ShortageQuantity);
        Equal(0m, second.ProjectedSurplusUsed);
        Equal<decimal?>(1, second.ShortageQuantity);
        Equal(first.ProductionDuration, second.ProductionDuration);

        var fish = FishingSource("Shoal", "Log", new(1000, 1000, 1, 0), [new("Log", 1, 2, 2)]);
        var fishing = CalculateWithGathering("Meal", 1, Inventory(("Log", 0)), [fish],
            Recipe("Meal", "Meal", 1, [new("Left", 1), new("Right", 1)]),
            Recipe("Left", "Left", 1, [new("Log", 1)]),
            Recipe("Right", "Right", 1, [new("Log", 1)])).Expected;
        Equal(1m, Child(Child(fishing, "Right"), "Log").ProjectedSurplusUsed);
    }

    private static void FiremakingLedgerCarriesDependableBatchExcessAcrossUnlock()
    {
        var batch = Recipe("Split kindling", "Kindling", 2, [new("Log", 1)]);
        var burn = Recipe("Burn", "Ash", 1, [new("Kindling", 1)]);
        var request = new ProductionPlanRequest(new("Kindling", 1), Inventory(("Log", 1)),
            [batch.Wrapper], [batch.Definition]) { Model = CalculationModel.Expected };
        ProductionChainCalculator.LevelRecipe[] methods =
        [
            new("Early burn", "Kindling", 1, 0, burn.Wrapper.Stats!, []),
            new("Unlocked burn", "Kindling", 2, 1, burn.Wrapper.Stats!, [])
        ];
        var result = ProductionChainCalculator.ForecastLevel(request, methods, 0, 3, 3)!;
        Equal(true, result.Steps.Select(step => step.RecipeId).SequenceEqual(["Early burn", "Unlocked burn"]));
        Equal<decimal?>(1, Child(result.Plan.Ingredients![0], "Log").InventoryUsed);
        Equal(1m, result.Plan.Ingredients![1].ProjectedSurplusUsed);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(3), result.Plan.TotalDuration);
        Equal<double?>(3, result.BankedXp);
    }

    private static void WoodcuttingDamageCapsOverkillAndStopsOnPartialTree()
    {
        var prerequisite = new RecipeRequirement("Woodcutting 10", false, false);
        var tree = new GatheringActivitySnapshot("Tree", "Log", false, 1_000, 1, 1, 0, new WoodcuttingCycle(5, 1, 0, 0))
        {
            Identity = new("Woodcutting", "Woodcutting", "Tree"), Prerequisites = [prerequisite]
        };
        ProductionChainEstimates Plan(long damage, WoodcuttingCycle cycle) =>
            ProductionChainCalculator.Calculate(new GatheringObjectiveTarget("Woodcutting", "Tree", damage)
                { CountWoodcuttingDamage = true }, tree with { Cycle = cycle }, Inventory(("Log", 100)));

        var doubled = Plan(6, new(5, 1, 0, 0));
        Equal<TimeSpan?>(TimeSpan.FromSeconds(4), doubled.Expected.TotalDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(6), doubled.Conservative.TotalDuration);
        Equal<decimal?>(0, doubled.Expected.UnresolvedQuantity);
        Equal(true, doubled.Expected.IsLocked);
        Equal(prerequisite, doubled.Expected.Prerequisites.Single());
        Equal<TimeSpan?>(TimeSpan.FromSeconds(6), Plan(21, new(19, 0, 0, 1)).Expected.TotalDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(2.75), Plan(4, new(3, 0, 0.5, 0)).Expected.TotalDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(2), Plan(2, new(5, 0, 0, 0)).Expected.TotalDuration);
        Equal<TimeSpan?>(null, Plan(6, new(5, 0, null, 0)).Expected.TotalDuration);
    }

    private static void WoodcuttingInstantCutReducesExpectedHits()
    {
        var result = CalculateWithGathering("Log", 1, Inventory(),
            [new("Tree", "Log", true, 1_000, 1, null, 0, new WoodcuttingCycle(3, 0, 0.5, 0))]);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(1.75), result.Expected.TotalDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(3), result.Conservative.TotalDuration);
    }

    private static void WoodcuttingWeakSpotUsesRoundedDownTotalDamage()
    {
        var tree = new GatheringActivitySnapshot("Tree", "Log", true, 1_000, 1, null, 0,
            new WoodcuttingCycle(9, 0, 0, 0.5));
        var weakSpot = CalculateWithGathering("Log", 1, Inventory(), [tree]);
        Equal<TimeSpan?>(TimeSpan.FromTicks(48_710_938), weakSpot.Expected.TotalDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(9), weakSpot.Conservative.TotalDuration);

        var guaranteedWeakSpot = CalculateWithGathering("Log", 1, Inventory(),
            [tree with { Cycle = new WoodcuttingCycle(19, 0, 0, 1) }]);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(5), guaranteedWeakSpot.Expected.TotalDuration);
    }

    private static void WoodcuttingCombinesNativeDamageRolls()
    {
        ProductionChainEstimates Plan(double doubleDamage, double instantCut, double weakSpot) =>
            CalculateWithGathering("Log", 4, Inventory(),
                [new("Tree", "Log", true, 1_000, 3, 2, 0.5, new WoodcuttingCycle(9, doubleDamage, instantCut, weakSpot))]);

        var combined = Plan(0.5, 0.125, 0.5);
        Equal(true, combined.Expected.TotalDuration < Plan(0, 0, 0.5).Expected.TotalDuration);
        Equal(new GatheringActivityEstimate("Tree", 1), combined.Expected.Gathering);
        Equal<decimal?>(4, combined.Expected.Outputs!.Single().Quantity);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(18), combined.Conservative.TotalDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(2), Plan(1, 0, 1).Expected.TotalDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(1), Plan(1, 1, 1).Expected.TotalDuration);
        Equal<double?>(1.265625, GatheringCalculator.HitsPerTree(new WoodcuttingCycle(3, .5, .5, .5), false));
    }

    private static GatheringActivitySnapshot WoodcuttingFiniteFixture(string id, string output)
    {
        var ordinary = new WoodcuttingCycle(5, 0, 0, 0);
        var assisted = ordinary with { RawDoubleDamage = 1 };
        var profile = new WoodcuttingFiniteProfile([new("Potion", 1, 0), new("Stake", 2, 0)],
            [ordinary, assisted, assisted, assisted]);
        return new(id, output, true, 1000, 1, 1, 0, assisted with { FiniteSupplies = profile });
    }

    private static void WoodcuttingFiniteSuppliesCarryHpAndAllocateAcrossStages()
    {
        var first = WoodcuttingFiniteFixture("First", "FirstLog");
        var second = WoodcuttingFiniteFixture("Second", "SecondLog");
        var estimate = GatheringCalculator.Calculate(first, 2, false, countActions: true);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(8), estimate.Duration);
        Equal(1L, estimate.WoodcuttingSupplyDosesUsed!["Potion"]);
        Equal(2L, estimate.WoodcuttingSupplyDosesUsed["Stake"]);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(10), GatheringCalculator.Calculate(first, 2, true, countActions: true).Duration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(4), GatheringCalculator.Calculate(first, 6, false,
            countActions: true, countWoodcuttingDamage: true).Duration);
        var combined = Recipe("Combine", "Result", 1, [new("FirstLog", 1), new("SecondLog", 1)]);
        var plan = CalculateWithGathering("Result", 1, Inventory(), [first, second], combined).Expected;
        Equal<TimeSpan?>(TimeSpan.FromSeconds(9), plan.TotalDuration);
        var route = WoodcuttingRoutes.Level([new(first, 1, 0), new(second, 10, 1)], 0, 11, null)!;
        Equal(TimeSpan.FromSeconds(8), route.Duration);
        Equal(true, route.LevelSteps!.Select(step => step.ActivityId).SequenceEqual(["First", "Second"]));
        var current = (WoodcuttingCycle)first.Cycle!;
        var preserved = first with { Cycle = current with { FiniteSupplies = current.FiniteSupplies! with
            { Supplies = [new("Potion", 1, 1), new("Stake", 2, 0)] } } };
        var extended = GatheringCalculator.Calculate(preserved, 2, false, countActions: true);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(6), extended.Duration);
        Equal(0L, extended.WoodcuttingSupplyDosesUsed!["Potion"]);
    }

    private static void WoodcuttingFiniteFinalHitRetainsOvergrowthButExpiresBeforeCutReward()
    {
        var rows = new GatheringReward[]
        {
            new("Log", GatheringRewardCadence.PrimaryProduct, 2, 1, 1, 1) { NewOvergrowthQuantity = 1 },
            new("Stick", GatheringRewardCadence.OnHit, 2, 0, 1, 1) { NewOvergrowthQuantity = 1 },
            new("Nest", GatheringRewardCadence.OnCompletion, 1, 0, 1, 0) { NewOvergrowthQuantity = 0 }
        };
        var ordinary = new WoodcuttingCycle(1, 0, 0, 0) { Rewards = new(1, rows) };
        var assisted = ordinary with { Rewards = new(1, [rows[0], rows[1] with { Chance = 1 }, rows[2] with { Chance = 1 }]) };
        var source = new GatheringActivitySnapshot("Bush", "Log", true, 1000, 2, 1, 0,
            assisted with { FiniteSupplies = new([new("Potion", 1, 0)], [ordinary, assisted]) });
        var final = GatheringCalculator.Calculate(source, 4, false, countGoldValue: true);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(1), final.Duration);
        Equal(1L, final.OvergrowthSpent);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(2), GatheringCalculator.Calculate(source, 5, false, countGoldValue: true).Duration);
    }

    private static GatheringActivitySnapshot WoodcuttingOptimizationTree(string id, params string[] ids)
    {
        var ordinary = new WoodcuttingCycle(10, 0, 0, 0) { Rewards = new(0, [new("Log", GatheringRewardCadence.PrimaryProduct, 1, 1, 1)]) };
        return new(id, "Log", true, 1000, 1, 1, 0, ordinary with { Optimization = new(ordinary,
            ids.Select(id => new WoodcuttingSupply(id, 0, 0)).ToArray(), [0]) });
    }

    private static void RecursiveFishingRetainsFiniteCookingParentSupply()
    {
        const string bait = "MelvorBase:BasicBait";
        const string potion = "MelvorBase:CookingPotionP2B";
        var rates = new FishingRates(1000, 1000, .7, 0, .3, 0);
        var baitOption = new FishingSupplyOption(bait, false, 0, 0, FlatFish: .25);
        var cycle = new FishingCycle(rates, [new("Fish", 1, 1, 1)])
        {
            Optimization = new(rates, [baitOption], .7, 0, 0, 0, 0, [], 1000, 0, 0, 1000, 0, 0)
        };
        var source = new GatheringActivitySnapshot("Spot", "Fish", true, null, null, null, null, cycle);
        var other = source with
        {
            ItemId = "OtherFish", ActivityId = "OtherSpot",
            Cycle = cycle with { Catches = [new("OtherFish", 1, 1, 1)], Optimization = null }
        };
        var (recipe, wrapper) = Recipe("Cook", "Meal", 1, [new("Fish", 1), new("OtherFish", 1)], interval: 2000);
        wrapper = wrapper with { EntityId = "MelvorBase:Cooking", Stats = wrapper.Stats! with
        {
            Cooking = new(ProductionChainCalculator.CookingSuccess(320, 340), 0)
            { Optimization = new(300, 340, [new(potion, 1000, 20)]) }
        } };
        var target = new ProductionTarget("Meal", 100) { SourceSkillId = "MelvorBase:Cooking", SourceRecipeId = "Cook" };
        ProductionChainNode Forecast(int stock) => ProductionChainCalculator.Calculate(
            new ProductionPlanRequest(target, Inventory((bait, stock)), [wrapper], [recipe],
                gatheringActivities: [source, other]) { Model = CalculationModel.Expected }).Expected;
        var baseline = Forecast(0);
        var combined = Forecast(1000);
        Equal(true, Child(baseline, "OtherFish").HasConfidenceFallback);
        Equal(true, Child(combined, "OtherFish").HasConfidenceFallback);
        Equal(true, combined.TotalDuration < baseline.TotalDuration);
        Equal(Child(baseline, potion).RequiredQuantity, Child(combined, potion).RequiredQuantity);
        Equal(true, Child(combined, "Fish").Ingredients!.Any(row => row.Id == bait));
    }

    private static void RecursiveFishingUsesOwnedPotionAndPreservesPriority()
    {
        var potion = ProductionChainCalculator.FishingPotionIds[1];
        const string bait = "MelvorBase:BasicBait";
        var rates = new FishingRates(1000, 1000, .7, 0, .3, 0);
        var option = new FishingSupplyOption(potion, true, 0, 0, Doubling: .10);
        var baitOption = new FishingSupplyOption(bait, false, 0, 0, FlatFish: .25);
        var profile = new FishingOptimizationProfile(rates, [option, baitOption], .7, 0, 0, 0, 0, [], 1000, 0, 0, 1000, 0, 0);
        var cycle = new FishingCycle(rates, [new("Fish", 5, 1, 1), new("Other", 5, 1, 1)])
        { PriorityItemId = "Fish", Optimization = profile };
        var source = new GatheringActivitySnapshot("Spot", "Fish", true, null, null, null, null, cycle);
        var (recipe, wrapper) = Recipe("Make", "Product", 1, [new("Fish", 10)]);
        var target = new ProductionTarget("Product", 10) { SourceRecipeId = wrapper.RecipeId };
        ProductionChainNode Forecast(int doses, int baitStock) => ProductionChainCalculator.Calculate(
            new ProductionPlanRequest(target, Inventory((potion, doses), (bait, baitStock)), [wrapper], [recipe],
                gatheringActivities: [source])).Expected;

        var ordinary = Forecast(0, 0);
        var assisted = Forecast(1000, 0);
        var combined = Forecast(1000, 1000);
        Equal(true, assisted.TotalDuration < ordinary.TotalDuration);
        Equal(true, combined.TotalDuration < assisted.TotalDuration);
        var supplies = Child(combined, "Fish").Ingredients!;
        Equal(1, supplies.Count(row => row.Id == potion));
        Equal(1, supplies.Count(row => row.Id == bait));
    }

    private static void RecursiveArtisanUsesBankedRunePotionAndSharesStock()
    {
        const string potion = "MelvorBase:RunecraftingPotionP2B";
        const string rune = "WaterRune";
        var (definition, wrapper) = Recipe(rune, rune, 1, [new("Essence", 1)], interval: 2000);
        var option = new ProductionChainCalculator.SmithingStepSupply(potion, 0, 0, 0)
        { OrdinaryProduct = new(rune, 1, 1), BoostedQuantity = 2 };
        wrapper = wrapper with { EntityId = "MelvorBase:Runecrafting", Stats = wrapper.Stats! with
            { SmithingOptimization = new([option], null) { Runecrafting = true, Crafting = true } } };
        var (parent, parentWrapper) = Recipe("Parent", "Product", 1, [new(rune, 20), new(potion, 4)]);
        var target = new ProductionTarget("Product", 1) { SourceRecipeId = parentWrapper.RecipeId };
        ProductionChainNode Forecast(int stock) => ProductionChainCalculator.Calculate(new ProductionPlanRequest(target,
            Inventory(("Essence", 100), (potion, stock)), [parentWrapper, wrapper], [parent, definition])).Expected;
        var competing = Forecast(4);
        var assisted = Forecast(24);
        Equal(true, assisted.TotalDuration < competing.TotalDuration);
        Equal<decimal?>(0, Child(assisted, potion).ShortageQuantity);
        Equal(true, Child(assisted, rune).Ingredients!.Any(row => row.Id == potion));
        Equal(false, Child(competing, rune).Ingredients!.Any(row => row.Id == potion));
    }

    private static void RecursiveFireflyComparesEventSupply()
    {
        const string firefly = "MelvorBase:Firefly";
        var potion = ProductionChainCalculator.FiremakingSupplyIds[0];
        var (burn, eventWrapper) = Recipe("Burn/event/Firefly", firefly, 1, [new("Log", 1)], interval: 1000);
        burn = burn with { IsFiremakingEventAcquisition = true, SkillId = "MelvorBase:Firemaking" };
        var profile = new FiremakingOptimizationSnapshot(1000, 100, 0, 0, 0, 0, [],
            [new(new(potion, 0, 0, true), Flat: -200)]) { EventItem = firefly, EventQuantity = 1, EventChance = 1 };
        eventWrapper = eventWrapper with { Stats = eventWrapper.Stats! with
        { SmithingOptimization = new([], null) { Firemaking = profile } } };
        var (parent, wrapper) = Recipe("Make", "Jar", 1, [new(firefly, 10)]);
        var target = new ProductionTarget("Jar", 1) { SourceRecipeId = wrapper.RecipeId };
        ProductionChainNode Forecast(int stock) => ProductionChainCalculator.Calculate(new ProductionPlanRequest(target,
            Inventory(("Log", 100), (potion, stock)), [wrapper, eventWrapper], [parent, burn])).Expected;
        var ordinary = Forecast(0);
        var assisted = Forecast(100);
        Equal(true, assisted.TotalDuration < ordinary.TotalDuration);
        Equal(true, Child(assisted, firefly).Ingredients!.Any(row => row.Id == potion));
    }

    private static void RecursiveThievingComparesItemYieldWithOwnedPotion()
    {
        var potion = ProductionChainCalculator.ThievingSupplyIds[0];
        var method = ThievingOptimizationMethod([new(new(potion, 0, 1))]);
        var basis = method.Optimization!;
        method = method with
        {
            Optimization = basis with { Gold = false, Primary = basis.Primary with
            { Loot = basis.Primary.Loot with { CommonChance = 1, Common = [new("Loot", 1, 1, 1, 0)] } } },
            Phases = method.Phases.Select(rate => rate with { ItemYield = 1, Receipt = 1 }).ToArray()
        };
        var source = ThievingOptimizationActivity(method) with { ItemId = "Loot", IsIncidental = true };
        source = source with { Cycle = (ThievingCycle)source.Cycle! with { ItemYield = new(1, 0) } };
        var (recipe, wrapper) = Recipe("Make", "Kit", 1, [new("Loot", 10)]);
        var target = new ProductionTarget("Kit", 1) { SourceRecipeId = wrapper.RecipeId };
        ProductionChainNode Forecast(int stock) => ProductionChainCalculator.Calculate(
            new ProductionPlanRequest(target, Inventory((potion, stock)), [wrapper], [recipe], gatheringActivities: [source])).Expected;
        var ordinary = Forecast(0);
        var assisted = Forecast(100);
        Equal(true, assisted.TotalDuration < ordinary.TotalDuration);
        Equal(1, Child(assisted, "Loot").Ingredients!.Count(row => row.Id == potion));
    }

    private static void RecursiveWoodcuttingComparesWholeParent()
    {
        var potion = ProductionChainCalculator.WoodcuttingSupplyIds[1];
        var tree = WoodcuttingOptimizationTree("Tree", potion);
        var (recipe, wrapper) = Recipe("Make", "Product", 1, [new(tree.ItemId, 10)]);
        var target = new ProductionTarget("Product", 10) { SourceRecipeId = wrapper.RecipeId };
        ProductionChainNode Forecast(int? supply)
        {
            var request = new ProductionPlanRequest(target, Inventory((potion, supply ?? 0)), [wrapper], [recipe],
                gatheringActivities: [tree]);
            return ProductionChainCalculator.Calculate(request).Expected;
        }
        var ordinary = Forecast(null);
        var assisted = Forecast(1000);
        Equal(true, assisted.TotalDuration < ordinary.TotalDuration);
        Equal(true, Child(assisted, tree.ItemId).Ingredients!.Any(row => row.Id == potion));
    }

    private static void WoodcuttingOptimizerComparesOwnedAndProcurement()
    {
        var potion = ProductionChainCalculator.WoodcuttingSupplyIds[1];
        var stake = ProductionChainCalculator.WoodcuttingStake;
        var tree = WoodcuttingOptimizationTree("Tree", potion, stake);
        var baseline = WoodcuttingRoutes.Gold([tree], 100, "Tree")!;
        var owned = new ProductionPlanRequest(new("Log", 1), Inventory((potion, 1000), (stake, 1000)), [], []);
        var combined = ProductionChainCalculator.OptimizeWoodcuttingReward(owned, [tree], 100, "GP", "Tree")!;
        Equal(true, combined.Duration < baseline.Duration);
        Equal(true, combined.Supplies!.Any(row => row.Id == potion));
        Equal(true, combined.Supplies!.Any(row => row.Id == stake));
        var all = ProductionChainCalculator.WoodcuttingSupplyIds.ToArray();
        var allOwned = new ProductionPlanRequest(new("Log", 1), Inventory(all.Select(id => (id, 1000)).ToArray()), [], []);
        var ranking = ProductionChainCalculator.OptimizeWoodcuttingReward(allOwned, [WoodcuttingOptimizationTree("Tree", all)], 100, "cuts", "Tree")!;
        Equal(true, ranking.Supplies!.Any(row => row.Id == ProductionChainCalculator.WoodcuttingSupplyIds[4]));
        Equal(2, ranking.Supplies!.Count);
        Equal("Tree", ranking.ActivityId);

        WoodcuttingRoutes.Route Forecast(int interval, int lot, int stock)
        {
            var brew = Recipe("Brew", potion, lot, [new("Herb", 1)], interval: interval);
            var request = new ProductionPlanRequest(new("Log", 1), Inventory(("Herb", stock)), [brew.Wrapper], [brew.Definition]);
            return ProductionChainCalculator.OptimizeWoodcuttingReward(request, [tree], 100, "GP", "Tree")!;
        }
        var cheap = Forecast(1000, 1000, 2);
        Equal(true, cheap.Duration < baseline.Duration);
        Equal(true, cheap.Supplies!.Single().ShortageQuantity > 0);
        Equal(baseline.Duration, Forecast(1000000, 1000, 2).Duration);
        var partial = Forecast(10, 1, 30);
        Equal(true, partial.Duration < baseline.Duration);
        Equal(true, partial.Supplies!.Single().RequiredQuantity <= 30);
    }

    private static void WoodcuttingOptimizerCreditsProcurementXpAndOvergrowth()
    {
        var potion = ProductionChainCalculator.WoodcuttingSupplyIds[1];
        var tree = WoodcuttingOptimizationTree("Tree", potion);
        var brew = Recipe("Brew", potion, 1000, [new("IngredientLog", 1)]);
        var source = new GatheringActivitySnapshot("IngredientTree", "IngredientLog", true, 1000, 1, 1, 0,
            new WoodcuttingCycle(1, 0, 0, 0) { CutXp = 100, OvergrowthGeneration = new(1, ["Bush"]) });
        var request = new ProductionPlanRequest(new("Log", 1) { SourceSkillId = "MelvorBase:Woodcutting" }, Inventory(),
            [brew.Wrapper], [brew.Definition], [source]) { Model = CalculationModel.Expected };
        var completed = ProductionChainCalculator.OptimizeWoodcuttingLevel(request, [new(tree, 10, 0)], 0, 100, 1000, "Tree")!;
        Equal(TimeSpan.FromSeconds(2), completed.Duration);
        Equal(0d, completed.LevelSteps!.Single().Cuts);
        Equal(100d, completed.LevelSteps!.Single().EndXp);
        Equal(true, completed.Supplies!.Any(row => row.Id == potion));

        var bushOrdinary = new WoodcuttingCycle(1, 0, 0, 0) { Rewards = new(0,
            [new("Log", GatheringRewardCadence.PrimaryProduct, 1, 1, 100, 0) { NewOvergrowthQuantity = 1 }]) };
        var bush = new GatheringActivitySnapshot("Bush", "Log", true, 10000, 1, 1, 0,
            bushOrdinary with { Optimization = new(bushOrdinary, [new(potion, 0, 0)], [0]) });
        var baseline = WoodcuttingRoutes.Gold([bush], 200, "Bush")!;
        var boosted = ProductionChainCalculator.OptimizeWoodcuttingReward(request, [bush], 200, "GP", "Bush")!;
        Equal(true, boosted.Duration < baseline.Duration);
        Equal(TimeSpan.FromSeconds(12), boosted.Duration);
    }

    private static void WoodcuttingDistinguishesMissingChancesFromZero()
    {
        var cycle = new WoodcuttingCycle(4, 0, 0, 0);
        var tree = new GatheringActivitySnapshot("Tree", "Log", true, 1_000, 2, null, 0, cycle);
        var confirmed = CalculateWithGathering("Log", 2, Inventory(), [tree]);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(4), confirmed.Expected.TotalDuration);

        foreach (var unknown in new[] { cycle with { RawDoubleDamage = null }, cycle with { RawInstantCut = null },
                     cycle with { RawWeakSpot = null } })
        {
            var result = CalculateWithGathering("Log", 2, Inventory(), [tree with { Cycle = unknown }]);
            Equal<decimal?>(2, result.Expected.Outputs!.Single().Quantity);
            Equal<TimeSpan?>(null, result.Expected.TotalDuration);
            Equal<TimeSpan?>(TimeSpan.FromSeconds(4), result.Conservative.TotalDuration);
        }

        var unknownDoubling = CalculateWithGathering("Log", 2, Inventory(), [tree with { RawDoubling = null }]);
        Equal<long?>(null, unknownDoubling.Expected.Gathering!.CyclesRequired);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(4), unknownDoubling.Conservative.TotalDuration);
        var unknownFlat = CalculateWithGathering("Log", 2, Inventory(), [tree with { RawDoubling = 0.5 }]);
        Equal<long?>(null, unknownFlat.Expected.Gathering!.CyclesRequired);
    }

    private static void UnsupportedGatheringDataDoesNotBecomeAnEstimate()
    {
        var mine = new GatheringActivitySnapshot("Rock", "Ore", true, 2_000, 2, 2, 0.5,
            new MiningCycle(1, 0, 0, 0), "The Mining reward table is unavailable.");
        var mining = CalculateWithGathering("Ore", 3, Inventory(), [mine]);
        Equal(new GatheringActivityEstimate("Rock", null), mining.Expected.Gathering);
        Equal<decimal?>(3, mining.Expected.UnresolvedQuantity);
        Equal<TimeSpan?>(null, mining.Expected.TotalDuration);
        Equal("The Mining reward table is unavailable.", mining.Expected.DataGaps.Single().Reason);
        Equal(new GatheringActivityEstimate("Rock", 2), mining.Conservative.Gathering);

        var tree = new GatheringActivitySnapshot("Tree", "Log", true, 1_000, 1, null, 0,
            new WoodcuttingCycle(3, 0.5, 0.5, null));
        var missingTiming = CalculateWithGathering("Log", 1, Inventory(), [tree]).Expected;
        Equal<decimal?>(1, missingTiming.Outputs!.Single().Quantity);
        Equal<TimeSpan?>(null, missingTiming.TotalDuration);
        var prerequisite = new RecipeRequirement("Woodcutting 10", false, false, "Woodcutting");
        var lockedTree = tree with { IsAvailable = false, Prerequisites = [prerequisite] };
        var locked = CalculateWithGathering("Log", 1, Inventory(), [lockedTree]).Expected;
        Equal(new GatheringActivityEstimate("Tree", 1), locked.Gathering);
        Equal(true, locked.IsLocked);
        Equal(prerequisite, locked.Prerequisites.Single());
        Equal<TimeSpan?>(null, locked.TotalDuration);
        var unwrapped = CalculateWithGathering("Log", 1, Inventory(), [lockedTree with { Cycle = null, HasLiveWrapper = false }]).Expected;
        Equal<long?>(null, unwrapped.Gathering!.CyclesRequired);
        Equal(prerequisite, unwrapped.Prerequisites.Single());
        var unsupported = CalculateWithGathering("Feather", 1, Inventory(), []).Expected;
        Equal<decimal?>(1, unsupported.UnresolvedQuantity);
        Equal<TimeSpan?>(null, unsupported.TotalDuration);
        Equal(true, unsupported.DataGaps.Single().Reason.Contains("No supported", StringComparison.Ordinal));
    }

    private static void GatheringCatalogPrefersDedicatedSourcesAndKeepsTheirIdentity()
    {
        var hunting = new GatheringActivitySnapshot("ZAnimal", "Hide", true, null, null, null, null, null)
        {
            Identity = new GatheringSourceIdentity("Hunting", "Hunting", "Wild Animal"),
            TimingLimitation = "Hunting duration is unavailable."
        };
        var incidental = new GatheringActivitySnapshot("ABonus", "Hide", true, 1_000, 1, 1, 0, new MiningCycle(1, 0, 0, 0))
        {
            IsIncidental = true
        };

        var request = new ProductionPlanRequest(new("Hide", 1), Inventory(), [], [], [incidental, hunting]);
        Equal("ZAnimal", request.GatheringSources!["Hide"].First().ActivityId);
        Equal(0, request.GatheringSources["Other"].Count());
        var result = ProductionChainCalculator.Calculate(request).Expected;
        Equal("ZAnimal", result.Gathering!.ActivityId);
        Equal(hunting.Identity, result.Gathering.Identity);
        Equal<TimeSpan?>(null, result.TotalDuration);
        Equal("Hunting duration is unavailable.", result.DataGaps.Single().Reason);

        var locked = CalculateWithGathering("Hide", 1, Inventory(), [hunting with { IsAvailable = false }, incidental]).Expected;
        Equal("ABonus", locked.Gathering!.ActivityId);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(1), locked.TotalDuration);
    }

    private static void GatheringCatalogSeparatesUnlocksWrappersAndPassiveFallback()
    {
        var definitionOnly = new GatheringActivitySnapshot("Vein", "Gem", true, null, null, null, null, null)
        {
            HasLiveWrapper = false
        };
        var result = CalculateWithGathering("Gem", 1, Inventory(), [definitionOnly]).Expected;
        Equal("Vein", result.Gathering!.ActivityId);
        Equal("The activity has no live statistics wrapper.", result.DataGaps.Single().Reason);
        var hidden = CalculateWithGathering("Gem", 1, Inventory(), [definitionOnly with { IsHidden = true }]).Expected;
        Equal("Gathering activity is hidden.", hidden.DataGaps.Single().Reason);

        var passive = ProductionChainCalculator.Calculate(new ProductionPlanRequest(new("Gem", 1), Inventory(), [], [],
            [definitionOnly with { IsIncidental = true }], new Dictionary<string, string> { ["Gem"] = "Farming" })).Expected;
        Equal<GatheringActivityEstimate?>(null, passive.Gathering);
        Equal("Farming", passive.PassiveAcquisitionSource);
        Equal<TimeSpan?>(null, passive.TotalDuration);
    }

    private static readonly HuntingCycle ChickenHunt = new(4_000, (4_000, 6_000), (3, 6), 0.5,
        (7_000, 11_000), 0.4, 1, "Snare")
    {
        IsDiscovered = true,
        RawSkipTrackingStepChance = 0,
        RawTrappingReattemptChance = 0
    };

    private static void HuntingFeathersIncludesSurveyTrappingAndRetracking()
    {
        var chicken = new GatheringActivitySnapshot("WildChicken", "Feathers", true, null, 15, 15, 1, ChickenHunt);
        var result = CalculateWithGathering("Arrows", 1, Inventory(("Feathers", 1), ("Snare", 5)), [chicken],
            Recipe("Arrows", "Arrows", 1, [new("Feathers", 31)]));

        // Each capture averages 1.75 surveys, 4.5 initial steps, 2.5 attempts, and 1.5 retries of 3 steps.
        var feathers = Child(result.Expected, "Feathers");
        Equal<decimal?>(1, feathers.InventoryUsed);
        Equal<long?>(2, feathers.Gathering!.CyclesRequired);
        Equal<decimal?>(30, feathers.Outputs!.Single().Quantity);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(149), result.Expected.PreparationDuration);
        Equal<TimeSpan?>(null, result.Conservative.PreparationDuration);

        var oneFewerTrap = CalculateWithGathering("Feathers", 30, Inventory(("Snare", 4)), [chicken]).Expected;
        Equal<long?>(null, oneFewerTrap.Gathering!.CyclesRequired);
        Equal<TimeSpan?>(null, oneFewerTrap.TotalDuration);
        Equal("The selected trap stock does not cover the expected trap requirement.", oneFewerTrap.DataGaps.Single().Reason);

        var uncertainReward = chicken with { Cycle = ChickenHunt with { RawRewardChance = 0.5, TrapItemId = null, TraplessEnabled = true } };
        var expected = CalculateWithGathering("Feathers", 15, Inventory(), [uncertainReward]).Expected;
        Equal<long?>(2, expected.Gathering!.CyclesRequired);
        Equal<decimal?>(15, expected.Outputs!.Single().Quantity);
    }

    private static void HuntingGoldIntegratesRoundedPrimaryQuantities()
    {
        var rewards = new HuntingRewards(
            [new("Spikes", GatheringRewardCadence.OnCompletion, 10, 1, 24),
                new("Bones", GatheringRewardCadence.OnCompletion, 2, 1, 2)],
            [], new(11, 0, 0), 0);
        var hunt = ChickenHunt with
        {
            Rewards = rewards, Journal = new(0, 1, 10, []), RawTrappingSuccessChance = 1,
            TraplessEnabled = true, TrapItemId = null
        };
        // The rounded distribution averages 9.6 spikes and 1.5246875 bones, or 233.449375 GP.
        Equal<long?>(1, PlanHuntingGold(hunt, 233).Gathering!.CyclesRequired);
        Equal<long?>(2, PlanHuntingGold(hunt, 234).Gathering!.CyclesRequired);
    }

    private static void HuntingGoldIncludesCappedSurveyAndOrdinaryAndRareDoubling()
    {
        var rewards = new HuntingRewards([new("Product", GatheringRewardCadence.OnCompletion, 1, 1, 100)],
            [new("Finding", GatheringRewardCadence.OnCompletion, 1, 0.1, 100)], new(1, 0.2, 1), 0);
        var hunt = ChickenHunt with
        {
            Rewards = rewards, Journal = new(0, 1, 10, []), RawTrappingSuccessChance = 1,
            TraplessEnabled = true, TrapItemId = null, RawSurveySuccessChance = 0.5
        };
        // Primary GP is 100 Ãƒâ€” 1.2 Ãƒâ€” 2; surveys add 100 Ãƒâ€” .1 Ãƒâ€” (1 + .45 + .45Ã‚Â²) Ãƒâ€” 1.2.
        Equal<long?>(1, PlanHuntingGold(hunt, 259).Gathering!.CyclesRequired);
        Equal<long?>(2, PlanHuntingGold(hunt, 260).Gathering!.CyclesRequired);
    }

    private static void HuntingGoldRetainsRareSelectionAndUpdatesRewardsDuringRetries()
    {
        var hunt = ChickenHunt with
        {
            TrackingSteps = (1, 1), TrackingInterval = (1_000, 1_000), TrappingInterval = (1_000, 1_000),
            RawTrappingSuccessChance = 0.5, RawConsecutiveFailureBonus = 0.5, RawTrappingReattemptChance = 0,
            RawSurveySuccessChance = 1, TraplessEnabled = true, TrapItemId = null,
            Rewards = new([new("Product", GatheringRewardCadence.OnCompletion, 1, 1, 10)], [], new(1, 0, 0), 0),
            Journal = new(0, 1, 10,
            [
                new(2, (1, 1), (1_000, 1_000), (1_000, 1_000), null, 0.5) { Rewards = new(2, 1, 1) }
            ])
        };
        // First attempt is worth 10 GP. After the retry step levels the journal, it doubles to 20 GP,
        // but the old (zero) rare chance is retained. The second hunt starts at 40 GP per capture.
        Equal<long?>(1, PlanHuntingGold(hunt, 15).Gathering!.CyclesRequired);
        Equal<long?>(2, PlanHuntingGold(hunt, 16).Gathering!.CyclesRequired);
        Equal<long?>(2, PlanHuntingGold(hunt, 55).Gathering!.CyclesRequired);
        Equal<long?>(3, PlanHuntingGold(hunt, 56).Gathering!.CyclesRequired);
    }

    private static void HuntingGoldWeightsBlackSpiritBoxDoublingByFailureStreak()
    {
        var hunt = ChickenHunt with
        {
            RawTrappingSuccessChance = 0.5, RawConsecutiveFailureBonus = 0.5,
            TrapItemId = "BlackSpiritBox", Journal = new(0, 1, 10, []),
            Rewards = new([new("Product", GatheringRewardCadence.OnCompletion, 1, 1, 1000)], [], new(1, 0.06, 0), -0.01),
            Bait = new("Bait", (1_000, 1_000))
        };
        var stock = Inventory(("BlackSpiritBox", 20), ("Bait", 1));
        // Half of captures have 6% doubling and the other half 5%.
        var plan = PlanHuntingGold(hunt, 1054, stock);
        Equal<long?>(1, plan.Gathering!.CyclesRequired);
        Equal<decimal?>(1, Child(plan, "Bait").RequiredQuantity);
        Equal<long?>(2, PlanHuntingGold(hunt, 1056, stock).Gathering!.CyclesRequired);
    }

    private static ProductionChainNode PlanHuntingGold(HuntingCycle cycle, long value, ProductionInventory? stock = null)
    {
        var source = new GatheringActivitySnapshot("Animal", "", true, null, null, null, null, cycle)
            { Identity = new("Hunting", "Hunting", "Animal"), IsObjectiveOnly = true };
        return ProductionChainCalculator.Calculate(new GatheringObjectiveTarget("Hunting", "Animal", value) { CountGoldValue = true },
            source, stock ?? Inventory()).Expected;
    }

    private static void HuntingUsesEffectiveMinimumAndRefreshesAtLevelChange()
    {
        var cycle = ChickenHunt with { TrackingSteps = (4, 7), JournalLevel = 7, RawTrappingSuccessChance = 0.5 };
        var higherLevel = cycle with { TrackingSteps = (3, 6), JournalLevel = 9 };
        var activity = new GatheringActivitySnapshot("ThornbackLizard", "Spike", true, null, 1, null, null, cycle)
            { Identity = new("Hunting", "Hunting", "Thornback Lizard") };
        var inventory = Inventory(("Snare", 2));
        var target = new GatheringObjectiveTarget("Hunting", activity.ActivityId, 1);
        var updated = activity with { Cycle = higherLevel };

        // The journal reduction removes one initial step on average and one step from each retry.
        Equal<TimeSpan?>(TimeSpan.FromSeconds(72.5), ProductionChainCalculator.Calculate(target, activity, inventory).Expected.TotalDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(62.5), ProductionChainCalculator.Calculate(target, updated, inventory).Expected.TotalDuration);
        Equal(false, ProductionChainCalculator.CaptureInputs(target, activity, inventory).SequenceEqual(
            ProductionChainCalculator.CaptureInputs(target, activity with { Cycle = cycle with { JournalLevel = 8 } }, inventory)));

        ProductionPlanRequest Request(GatheringActivitySnapshot source) => new(new("Spike", 1), inventory, [], [], [source]);
        Equal(false, ProductionChainCalculator.CaptureInputs(Request(activity)).SequenceEqual(
            ProductionChainCalculator.CaptureInputs(Request(updated))));
        Equal<TimeSpan?>(TimeSpan.FromSeconds(62.5), ProductionChainCalculator.Calculate(Request(updated)).Expected.TotalDuration);
    }

    private static void HuntingProgressionScratchResetsAfterCancellation()
    {
        var journal = new HuntingJournalForecast(0, 1, 10,
            [new(20, (1, 3), (2_000, 4_000), (4_000, 5_000), null, .65)]);
        var hunt = ChickenHunt with { RawSurveySuccessChance = 1, RawConsecutiveFailureBonus = .02 };
        var scratch = new HuntingProgressionForecaster.Scratch();
        var expected = HuntingProgressionForecaster.Calculate(hunt, journal, 6, 0, false);
        Equal(true, expected.HasValue);
        Equal(expected, HuntingProgressionForecaster.Calculate(hunt, journal, 6, 0, false, scratch: scratch));
        var cancelled = false;
        try
        {
            HuntingProgressionForecaster.Calculate(hunt, journal, 5, 0, false,
                cancellationToken: new CancellationToken(canceled: true), scratch: scratch);
        }
        catch (OperationCanceledException) { cancelled = true; }
        Equal(true, cancelled);
        Equal(expected, HuntingProgressionForecaster.Calculate(hunt, journal, 6, 0, false, scratch: scratch));
    }

    private static void HuntingItemMemoKeepsFundingAndCaptureCountsSeparate()
    {
        var scratch = new HuntingProgressionForecaster.Scratch();
        var hunt = ChickenHunt with
        {
            RawSurveySuccessChance = 1, RawConsecutiveFailureBonus = .02, RawTrapPreservation = 0,
            Journal = new(0, 1, 10, [new(20, (1, 3), (2_000, 4_000), (4_000, 5_000), null, .65)])
        };
        var source = new GatheringActivitySnapshot("Chicken", "Feathers", true, null, 3, null, null, hunt)
            { HuntingScratch = scratch };
        var first = GatheringCalculator.Calculate(source, 4, false, availableTraps: 100);
        Equal<long?>(2, first.Cycles);
        Equal(first.Duration, GatheringCalculator.Calculate(source, 6, false, availableTraps: 90).Duration);
        Equal(1, scratch.MemoHits);
        Equal<TimeSpan?>(null, GatheringCalculator.Calculate(source, 6, false, availableTraps: 0).Duration);
        Equal<long?>(3, GatheringCalculator.Calculate(source, 7, false, availableTraps: 100).Cycles);
        GatheringCalculator.Calculate(source with { Cycle = hunt with { Journal = hunt.Journal! with { Experience = 1 } } },
            6, false, availableTraps: 100);
        Equal(3, scratch.MemoMisses);
        var cancelled = false;
        try
        {
            GatheringCalculator.Calculate(source, 6, false, availableTraps: 100,
                cancellationToken: new CancellationToken(canceled: true));
        }
        catch (OperationCanceledException) { cancelled = true; }
        Equal(true, cancelled);
        Equal(1, scratch.MemoHits);
    }

    private static void HuntingItemMemoReplacesOldestEntryAtCapacity()
    {
        var scratch = new HuntingProgressionForecaster.Scratch();
        var hunt = ChickenHunt with { RawSurveySuccessChance = null };
        var journal = new HuntingJournalForecast(0, 1, 10, []);
        void Forecast(int captures) => Equal<HuntingProgressionForecaster.Forecast?>(null,
            scratch.ItemForecast(hunt, journal, captures, 0, false, false, false, default));

        for (var captures = 1; captures <= 4096; captures++)
            Forecast(captures);
        Forecast(1);
        Equal(1, scratch.MemoHits);
        var cancelled = false;
        try
        {
            scratch.ItemForecast(hunt, journal, 4097, 0, false, false, false, new CancellationToken(canceled: true));
        }
        catch (OperationCanceledException) { cancelled = true; }
        Equal(true, cancelled);
        Forecast(1);
        Equal(2, scratch.MemoHits);
        Forecast(4097);
        Forecast(4097);
        Forecast(2);
        Equal(4, scratch.MemoHits);
        Forecast(1);
        Equal(4098, scratch.MemoMisses);
    }

    private static void HuntingItemCutoffProofPreservesBoundaryAndOtherSolverModes()
    {
        var rewards = new HuntingRewards([new("Fur", GatheringRewardCadence.OnCompletion, 1, 1, 10)], [],
            new(1, 0, 0), 0);
        var journal = new HuntingJournalForecast(0, 1, 1,
            [new(1_000_000, (1, 1), (1_000, 1_000), (1_000, 1_000), (500, 500), 1)
                { Rewards = rewards.Current }]);
        var hunt = ChickenHunt with
        {
            IsDiscovered = true, TrackingSteps = (1, 1), RawSkipTrackingStepChance = 0,
            RawTrappingSuccessChance = 1, Rewards = rewards
        };
        var scratch = new HuntingProgressionForecaster.Scratch();
        HuntingProgressionForecaster.Forecast? Item(long count, bool conservative = false) =>
            scratch.ItemForecast(hunt, journal, count, 0, conservative, false, false, default);

        // A survey, its target assignment, one tracking action and one trap take four units.
        Equal(true, Item(10_000)!.Value.Approximate);
        Equal(false, Item(8_750)!.Value.Approximate);
        Equal(HuntingProgressionForecaster.Calculate(hunt, journal, 8_751, 0, false), Item(8_751));
        Equal(1, scratch.CutoffProofHits);
        Item(8_752, conservative: true);
        Equal(1, scratch.CutoffProofHits);
        Equal(HuntingProgressionForecaster.Calculate(hunt, journal, 8_753, 0, true), Item(8_753, conservative: true));
        Equal(2, scratch.CutoffProofHits);

        var cancelled = false;
        try
        {
            scratch.ItemForecast(hunt, journal, 8_754, 0, false, false, false, new CancellationToken(canceled: true));
        }
        catch (OperationCanceledException) { cancelled = true; }
        Equal(true, cancelled);

        foreach (var (cycle, bait, failureFree, required) in new[]
        {
            (hunt with { Bait = new("Bait", (500, 500)) }, 0L, false, false),
            (hunt with { Bait = new("Bait", (500, 500)) }, 100L, false, false),
            (hunt with { Bait = new("Bait", (500, 500)) }, 0L, false, true),
            (hunt, 0L, true, false)
        })
        foreach (var count in new[] { 8_755L, 8_756L })
            Equal(HuntingProgressionForecaster.Calculate(cycle, journal, count, bait, false,
                    requireFailureFree: failureFree, requireBait: required),
                scratch.ItemForecast(cycle, journal, count, bait, false, failureFree, required, default));

        Equal(HuntingProgressionForecaster.Calculate(hunt, journal, 8_757, 0, false, goldTarget: 100),
            HuntingProgressionForecaster.Calculate(hunt, journal, 8_757, 0, false, goldTarget: 100, scratch: scratch));
        Equal(HuntingProgressionForecaster.Calculate(hunt, journal, 8_757, 0, false, skillXpTarget: 100, baseAward: 10),
            HuntingProgressionForecaster.Calculate(hunt, journal, 8_757, 0, false, skillXpTarget: 100, baseAward: 10, scratch: scratch));
        Equal(2, scratch.CutoffProofHits);
    }

    private static void HuntingItemCutoffProofRejectsTerminalCapturesAndFixedTails()
    {
        var terminal = ChickenHunt with
        {
            IsDiscovered = true, TrackingSteps = (0, 0), RawSkipTrackingStepChance = 0,
            RawTrappingSuccessChance = .01, RawTrappingReattemptChance = 1, RawConsecutiveFailureBonus = 0
        };
        var distant = new HuntingJournalForecast(0, 1, 1,
            [new(1_000_000, (1, 1), (1_000, 1_000), (1_000, 1_000), null, 1)]);
        var tail = terminal with { TrackingSteps = (0, 1), RawTrappingSuccessChance = .5 };
        var early = new HuntingJournalForecast(0, 1, 0,
            [new(1, (1, 1), (1_000, 1_000), (1_000, 1_000), null, 1)]);
        var scratch = new HuntingProgressionForecaster.Scratch();

        // Successful branches can finish while repeated failures still exhaust the work allowance.
        foreach (var count in new[] { 1L, 2L })
        {
            var expected = HuntingProgressionForecaster.Calculate(terminal, distant, count, 0, false);
            Equal(true, expected!.Value.Approximate);
            Equal(expected, scratch.ItemForecast(terminal, distant, count, 0, false, false, false, default));
        }
        // Tracking reaches a fixed-stat tail at different remaining quantities.
        foreach (var count in new[] { 1_000L, 1_001L })
            Equal(HuntingProgressionForecaster.Calculate(tail, early, count, 0, false),
                scratch.ItemForecast(tail, early, count, 0, false, false, false, default));
        Equal(0, scratch.CutoffProofHits);
    }

    private static void HuntingProgressionKeepsTargetsAndCreditsSkipActionsOnce()
    {
        var level = new HuntingJournalTiming(1, (1, 1), (2_000, 2_000), (4_000, 4_000), null, 1);
        var hunt = ChickenHunt with
        {
            TrackingSteps = (2, 2), RawTrappingSuccessChance = 1, TrackingInterval = (5_000, 5_000),
            Journal = new(0, 1, 10, [level])
        };
        var inventory = Inventory(("Snare", 2));
        var activity = new GatheringActivitySnapshot("Chicken", "Feathers", true, null, 1, null, null, hunt);
        ProductionChainNode Plan(HuntingCycle cycle) =>
            CalculateWithGathering("Feathers", 1, inventory, [activity with { Cycle = cycle }]).Expected;

        // Level up after the first action. Keep the two-step target but use the shorter interval on action two.
        Equal<TimeSpan?>(TimeSpan.FromSeconds(18), Plan(hunt).TotalDuration);
        var skip = hunt with { RawSkipTrackingStepChance = 1, Journal = new(0, 1, 10, [level with { Experience = 2 }]) };
        Equal<TimeSpan?>(TimeSpan.FromSeconds(21), Plan(skip).TotalDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(16), Plan(skip with { Journal = hunt.Journal }).TotalDuration);
        var mixed = hunt with
        {
            RawSkipTrackingStepChance = 0.5,
            Journal = new(0, 1, 10, [level with { Experience = 2, TrappingInterval = (2_000, 2_000) }])
        };
        Equal<TimeSpan?>(TimeSpan.FromSeconds(20), Plan(mixed).TotalDuration);
    }

    private static void HuntingProgressionTracksDiscoveryAndBaitThroughFailure()
    {
        var activity = new GatheringActivitySnapshot("Chicken", "Feathers", true, null, 1, null, null, ChickenHunt);
        var stock = Inventory(("Snare", 4), ("Bait", 1));
        ProductionChainNode Plan(HuntingCycle cycle, int captures) =>
            CalculateWithGathering("Feathers", captures, stock, [activity with { Cycle = cycle }]).Expected;
        var hunt = ChickenHunt with { TrackingSteps = (1, 1), RawTrappingSuccessChance = 1, TrackingInterval = (5_000, 5_000) };
        // First capture uses four initial steps. The remaining capture uses the fixed discovered rate.
        Equal<TimeSpan?>(TimeSpan.FromSeconds(57),
            Plan(hunt with { IsDiscovered = false, Journal = new(0, 1, 10, []) }, 2).TotalDuration);
        var baited = hunt with
        {
            RawTrappingSuccessChance = 0.5, RawConsecutiveFailureBonus = 0.5,
            Bait = new("Bait", (5_000, 5_000)),
            Journal = new(0, 1, 10, [new(2, (1, 1), (5_000, 5_000), (3_000, 3_000), (2_000, 2_000), 1)])
        };
        Equal<TimeSpan?>(TimeSpan.FromSeconds(21), Plan(baited, 1).TotalDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(21.5), Plan(baited with { RawTrappingReattemptChance = 1 }, 1).TotalDuration);
    }

    private static void HuntingProgressionBoundsWorkAndRefreshesOnXp()
    {
        var level = new HuntingJournalTiming(1, (1, 1), (2_000, 2_000), (4_000, 4_000), null, 1);
        var hunt = ChickenHunt with
        {
            TrackingSteps = (40_000, 40_000), RawTrappingSuccessChance = 1, TrackingInterval = (5_000, 5_000),
            Journal = new(0, 1, 10, [level])
        };
        var inventory = Inventory(("Snare", 2));
        var activity = new GatheringActivitySnapshot("Chicken", "Feathers", true, null, 1, null, null, hunt);
        ProductionPlanRequest Request(HuntingCycle cycle) => new(new("Feathers", 2), inventory, [], [], [activity with { Cycle = cycle }]);
        var plan = ProductionChainCalculator.Calculate(Request(hunt)).Expected;
        Equal(true, plan.Gathering!.IsApproximate);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(200_029), plan.TotalDuration);
        Equal(false, plan.DataGaps.Any(gap => gap.Reason == "Approximate estimate"));
        Equal(true, ProductionChainCalculator.CaptureInputs(Request(hunt)).SequenceEqual(
            ProductionChainCalculator.CaptureInputs(Request(hunt with { Journal = new(0, 1, 10, [level]) }))));
        Equal(false, ProductionChainCalculator.CaptureInputs(Request(hunt)).SequenceEqual(
            ProductionChainCalculator.CaptureInputs(Request(hunt with { Journal = new(0.5, 1, 10, [level]) }))));
    }

    private static void SkillLevelMaterialsConsolidateWithoutCountingTransfers()
    {
        ProductionChainNode Material(string id, int starting, int available, int required, int used,
            int transferred, params ProductionChainNode[] children) =>
            new(ProductionMaterialKind.Item, id, required, used, transferred, required - used - transferred, 0,
                children.Length > 0 ? id : null, null, null, null, null, null, children, [])
            { AvailableStock = available, StartingStock = starting };
        var first = Material("Bar", 1, 1, 4, 1, 0, Material("Coal", 10, 10, 3, 3, 0));
        var second = Material("Bar", 1, 2, 2, 0, 2);
        var coal = Material("Coal", 10, 7, 5, 5, 0);
        var stage = ProductionPlanLabels.ConsolidateLevelMaterials([first, second, coal]);
        Equal<decimal?>(6, stage.Single(row => row.Id == "Bar").RequiredQuantity);
        Equal<decimal?>(7, stage.Single(row => row.Id == "Coal").AvailableStock);
        var total = ProductionPlanLabels.TotalLevelMaterials([first, second, coal]);
        var bar = total.Single(row => row.Id == "Bar");
        Equal<decimal?>(4, bar.RequiredQuantity);
        Equal<decimal?>(1, bar.AvailableStock);
        Equal(0m, bar.ProjectedSurplusUsed);
        Equal<decimal?>(3, Child(bar, "Coal").RequiredQuantity);
        Equal<decimal?>(5, total.Single(row => row.Id == "Coal").RequiredQuantity);
        Equal<decimal?>(5, total.Single(row => row.Id == "Coal").AvailableStock);

        var made = Material("Bar", 0, 0, 2, 0, 0, Material("Coal", 10, 10, 2, 2, 0)) with { CraftsRequired = 1 };
        var bought = Material("Bar", 0, 0, 3, 0, 0) with { ShopPurchase = new("ShopBars", "Bars", null, 1) };
        var mixed = Material("Bar", 1, 1, 6, 1, 0, made, bought) with { RecipeId = null, CraftsRequired = null };
        var consolidated = ProductionPlanLabels.TotalLevelMaterials([mixed, made])[0];
        Equal<decimal?>(8, consolidated.RequiredQuantity);
        Equal<decimal?>(1, consolidated.InventoryUsed);
        Equal<long?>(null, consolidated.CraftsRequired);
        Equal(2, consolidated.Ingredients!.Count);
        var production = consolidated.Ingredients.Single(row => row.RecipeId == "Bar");
        Equal<long?>(2, production.CraftsRequired);
        Equal<decimal?>(4, production.RequiredQuantity);
        Equal<decimal?>(4, Child(production, "Coal").RequiredQuantity);
        Equal<long?>(1, consolidated.Ingredients.Single(row => row.ShopPurchase is not null).ShopPurchase!.Batches);
    }

    private static void RunecraftingLevelMaterialsAttributeTrainingAndPreparation()
    {
        ProductionChainNode Cost(string id, int need, int allocated, int supplied = 0, long? crafts = null,
            params ProductionChainNode[] ingredients) =>
            new(ProductionMaterialKind.Item, id, need, allocated, supplied, need - allocated - supplied,
                crafts is null ? need - allocated - supplied : 0, crafts is null ? null : id, crafts,
                null, null, null, null, ingredients, []);

        var battlewandFireRunes = Cost("FireRune", 76, 76) with { AvailableStock = 100 };
        var chaosRuneEssence = Cost("RuneEssence", 383, 383) with { StartingStock = 18976, AvailableStock = 18976 };
        var battlewandChaosRunes = Cost("ChaosRune", 1096, 313, crafts: 377, ingredients: [chaosRuneEssence]);
        var directEssence = Cost("RuneEssence", 100000, 18593) with { StartingStock = 18976, AvailableStock = 18593 };
        var laterDirectEssence = Cost("RuneEssence", 50341, 0) with { StartingStock = 18976, AvailableStock = 0 };
        var fireRuneEssence = Cost("RuneEssence", 100000, 0) with { StartingStock = 18976, AvailableStock = 0 };
        var moreFireRuneEssence = Cost("RuneEssence", 49527, 0) with { StartingStock = 18976, AvailableStock = 0 };
        var staffFireRunes = Cost("FireRune", 750024, 24, crafts: 149527, ingredients: [fireRuneEssence, moreFireRuneEssence]);
        var extraDeathRuneEssence = Cost("RuneEssence", 51761, 0) with { StartingStock = 18976, AvailableStock = 0 };
        var staffDeathRunes = Cost("DeathRune", 410031, 95, supplied: 300652, crafts: 52541, ingredients: [extraDeathRuneEssence])
            with { StartingStock = 95, AvailableStock = 300747 };
        var total = ProductionPlanLabels.TotalLevelMaterialTree([
            new(null, "Fire Battlewand", 76) { Materials = [battlewandFireRunes, battlewandChaosRunes] },
            new(null, "Death Rune", 100000) { Materials = [directEssence] },
            new(null, "Death Rune", 50341) { Materials = [laterDirectEssence] },
            new(null, "Mystic Fire Staff", 27222) { Materials = [staffFireRunes, staffDeathRunes] }
        ]);
        var trainingEssence = total.Single(row => row.Id == "RuneEssence");
        Equal<decimal?>(150341, trainingEssence.RequiredQuantity);
        Equal<decimal?>(18593, trainingEssence.AvailableStock);
        Equal<decimal?>(383, Child(total.Single(row => row.Id == "ChaosRune"), "RuneEssence").AvailableStock);
        var fireRunes = total.Single(row => row.Id == "FireRune");
        Equal<decimal?>(100, fireRunes.AvailableStock);
        Equal<long?>(149527, fireRunes.CraftsRequired);
        var nestedEssence = Child(fireRunes, "RuneEssence");
        Equal<decimal?>(149527, nestedEssence.RequiredQuantity);
        Equal<decimal?>(0, nestedEssence.AvailableStock);
        var deathRunes = total.Single(row => row.Id == "DeathRune");
        Equal<decimal?>(109379, deathRunes.RequiredQuantity);
        Equal<decimal?>(95, deathRunes.AvailableStock);
        Equal<decimal?>(95, deathRunes.InventoryUsed);
        Equal<decimal?>(109284, deathRunes.ShortageQuantity);
        Equal<long?>(52541, deathRunes.CraftsRequired);
        var deathRuneEssence = deathRunes.Ingredients!.Single();
        Equal("RuneEssence", deathRuneEssence.Id);
        Equal<decimal?>(51761, deathRuneEssence.RequiredQuantity);
        Equal<decimal?>(0, deathRuneEssence.AvailableStock);
        Equal<decimal?>(18976, trainingEssence.AvailableStock + deathRuneEssence.AvailableStock +
            Child(total.Single(row => row.Id == "ChaosRune"), "RuneEssence").AvailableStock + nestedEssence.AvailableStock);
        Equal(((decimal?)95, (decimal?)109284),
            ProductionPlanLabels.ChecklistAvailability(deathRunes.AvailableStock, deathRunes.RequiredQuantity));

        var covered = ProductionPlanLabels.TotalLevelMaterials([Cost("DeathRune", 427968, 95, supplied: 427873)]).Single();
        Equal<decimal?>(95, covered.RequiredQuantity);
        Equal(((decimal?)95, (decimal?)0),
            ProductionPlanLabels.ChecklistAvailability(covered.AvailableStock, covered.RequiredQuantity));
        Equal(((decimal?)4, (decimal?)0.1m), ProductionPlanLabels.ChecklistAvailability(4.9m, 5m));
        Equal(((decimal?)null, (decimal?)null), ProductionPlanLabels.ChecklistAvailability(null, 5m));
    }

    private static void HuntingLevelSkullButterflyLateGameForecast()
    {
        var skull = new HuntingCycle(3920, (7680, 11616), (3, 7), .5, (9000, 12600), .66, null, null)
        {
            IsDiscovered = true, JournalLevel = 25, TraplessEnabled = true,
            RawSkipTrackingStepChance = .08, RawTrappingReattemptChance = .06,
            Bait = new("HoneyBarkBait", (8000, 11200)), Journal = new(11275, 1, 10, [])
        };
        var bait = Recipe("CookBait", "HoneyBarkBait", 4, [new("OakLog", 1), new("Honey", 2)]);
        var inventory = Inventory(("OakLog", 10000), ("Honey", 20000));
        var request = new ProductionPlanRequest(new("HoneyBarkBait", 1), inventory, [bait.Wrapper], [bait.Definition]);
        var method = new ProductionChainCalculator.HuntingLevelMethod("Skull Butterfly", 0, 661 * 1.12,
            new("SkullButterfly", "", true, null, null, null, null, skull));
        var result = ProductionChainCalculator.ForecastHuntingLevel(request, [method], 737627, 13034431, true, default)!;
        Equal(1, result.Stages.Count);
        Equal(13.38, Math.Round(result.Stages[0].Hunting.TotalDays, 2));
        Equal<decimal?>(21885, Child(result.Plan, "HoneyBarkBait").RequiredQuantity);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(5472), result.Plan.PreparationDuration);
        Equal(13034431d, result.BankedXp);
        var methodWithoutBait = method with { Activity = method.Activity with { Cycle = skull with { Bait = null } } };
        var emptyBank = new ProductionPlanRequest(new("HoneyBarkBait", 1), Inventory(), [], []);
        var unbaited = ProductionChainCalculator.ForecastHuntingLevel(emptyBank, [methodWithoutBait],
            737627, 13034431, true, default)!;
        Equal(13034431d, unbaited.BankedXp);
        Equal(13034431d <= unbaited.BankedRoute!.EndXp, true);
        Equal(1, unbaited.BankedRoute.Stages.Count);
        Equal(0, unbaited.BankedRoute.Stages[0].Materials.Count);
        Equal<TimeSpan?>(TimeSpan.Zero, unbaited.Plan.PreparationDuration);
        Equal(13.68, Math.Round(unbaited.Plan.ProductionDuration!.Value.TotalDays, 2));

    }

    private static void HuntingLevelReturnsToTrainedAnimalAndSharesStock()
    {
        var starter = ChickenHunt with
        {
            RawSurveyInterval = 0, RawSurveySuccessChance = 1, TrackingSteps = (0, 0), RawTrappingSuccessChance = 1,
            TrapItemId = null, TraplessEnabled = true, TrappingInterval = (10000, 10000), JournalLevel = 1,
            Journal = new(5, 0, 10, [new(10, (0, 0), (0, 0), (9000, 9000), null, 1) { Level = 2 }])
        };
        var faster = starter with { TrapItemId = "Snare", TraplessEnabled = false, RawTrapPreservation = 0,
            TrappingInterval = (1000, 1000), Journal = new(0, 0, 10, []) };
        ProductionChainCalculator.HuntingLevelMethod Method(string id, double unlock, HuntingCycle cycle) =>
            new(id, unlock, 100, new(id, "", true, null, null, null, null, cycle));
        var methods = new[] { Method("A", 0, starter), Method("B", 100, faster),
            Method("C", 300, starter with { TrappingInterval = (100000, 100000), Journal = new(0, 0, 10, []) }) };
        var inventory = Inventory(("Snare", 2));
        var request = new ProductionPlanRequest(new("Snare", 1), inventory, [], []);
        var result = ProductionChainCalculator.ForecastHuntingLevel(request, methods, 0, 500, true, default)!;
        Equal("A,B,A", string.Join(",", result.Stages.Select(stage => stage.Name)));
        Equal(TimeSpan.FromSeconds(18), result.Stages[2].Hunting);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(39), result.Plan.TotalDuration);
        Equal(500d, result.BankedXp);
        var noBank = ProductionChainCalculator.ForecastHuntingLevel(request, methods, 0, 500, false, default)!;
        Equal(false, noBank.Stages.Any(stage => stage.Name == "B"));
        Equal<ProductionChainCalculator.HuntingLevelBankedRoute?>(null, noBank.BankedRoute);
    }

    private static void HuntingFailureFreeRabbitMatchesCapturedSetupAndOptionalBait()
    {
        var hunt = new HuntingCycle(3920, (6720, 10848), (1, 4), .5, (6300, 9900), .5, null, "Snare")
        {
            IsDiscovered = true, RawSkipTrackingStepChance = .1, RawTrappingReattemptChance = .06,
            RawConsecutiveFailureBonus = .02, RawTrapPreservation = .03, SelectedBaitItemId = "VeggieBait",
            Journal = new(2816, 1, 10,
            [
                new(3388, (1, 4), (6720, 10752), (6300, 9900), (5600, 8800), .5),
                new(4146, (1, 4), (6720, 10656), (6300, 9900), (5600, 8800), .51)
            ])
        };
        var target = new GatheringObjectiveTarget("Hunting", "Rabbit", 302) { RequireFailureFreeCapture = true };
        ProductionChainNode Plan(HuntingCycle cycle, int bait, bool budget = false) => ProductionChainCalculator.Calculate(
            target with { BudgetSelectedHuntingBait = budget },
            new GatheringActivitySnapshot("Rabbit", "", true, null, null, null, null, cycle)
                { Identity = new("Hunting", "Hunting", "Rabbit"), IsObjectiveOnly = true },
            Inventory(("Snare", 45), ("VeggieBait", bait))).Expected;

        var depleted = Plan(hunt, 0);
        Equal<long?>(302, depleted.Gathering!.CyclesRequired);
        Equal(true, depleted.Gathering.IsApproximate);
        Equal("8h 16m 53s", ProductionPlanLabels.Duration(depleted.ProductionDuration));
        Equal<decimal?>(1098, Child(depleted, "Snare").RequiredQuantity);
        Equal<decimal?>(1053, Child(depleted, "Snare").ShortageQuantity);
        Equal<decimal?>(0, Child(depleted, "VeggieBait").RequiredQuantity);
        Equal(0, depleted.DataGaps.Count);

        var baited = Plan(hunt with { Bait = new("VeggieBait", (5600, 8800)) }, 1);
        Equal<decimal?>(1, Child(baited, "VeggieBait").RequiredQuantity);
        Equal<decimal?>(0, Child(baited, "VeggieBait").ShortageQuantity);
        Equal(true, baited.Gathering!.UsesHuntingBait);
        Equal(depleted.ProductionDuration - TimeSpan.FromMilliseconds(900), baited.ProductionDuration);
        Equal(depleted.ProductionDuration, Plan(hunt with { SelectedBaitItemId = null }, 0).ProductionDuration);
        Equal(false, Plan(hunt with { SelectedBaitItemId = null }, 0).Ingredients!.Any(node => node.Id == "VeggieBait"));
        var fullyBaited = Plan(hunt with { Bait = new("VeggieBait", (5600, 8800)) }, 1, budget: true);
        Equal<decimal?>(1132, Child(fullyBaited, "VeggieBait").RequiredQuantity);
        Equal<decimal?>(1131, Child(fullyBaited, "VeggieBait").ShortageQuantity);
        Equal<decimal?>(1098, Child(fullyBaited, "Snare").RequiredQuantity);
        Equal("7h 59m 55s", ProductionPlanLabels.Duration(fullyBaited.ProductionDuration));

        var unbaited = new GatheringActivitySnapshot("Rabbit", "", true, null, null, null, null, hunt with { SelectedBaitItemId = null })
            { Identity = new("Hunting", "Hunting", "Rabbit"), IsObjectiveOnly = true };
        var inventory = Inventory(("Snare", 45));
        var snare = Recipe("MakeSnare", "Snare", 1, []);
        var fixture = new ProductionPlanRequest(new("Snare", 1), inventory, [snare.Wrapper], [snare.Definition]);
        var prepared = ProductionChainCalculator.CalculateHuntingPlan(target with { BudgetSelectedHuntingBait = true },
            unbaited, inventory, fixture);
        Equal(depleted.ProductionDuration, prepared.ProductionDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(1053), prepared.PreparationDuration);
        Equal("8h 34m 26s", ProductionPlanLabels.Duration(prepared.TotalDuration));
    }

    private static void HuntingFailureFreeFixedLevelUsesTimeAndSuppliesFromAllHunts()
    {
        var hunt = ChickenHunt with
        {
            TrackingSteps = (1, 1), TrackingInterval = (2_000, 2_000), TrappingInterval = (4_000, 4_000),
            RawTrappingSuccessChance = 0.5, RawConsecutiveFailureBonus = 0.5, RawTrapPreservation = 0.5,
            Bait = new("Bait", (2_000, 2_000)), Journal = new(0, 1, 10, [])
        };
        var source = new GatheringActivitySnapshot("Animal", "", true, null, null, null, null, hunt)
            { Identity = new("Hunting", "Hunting", "Animal"), IsObjectiveOnly = true };
        var ordinary = new GatheringObjectiveTarget("Hunting", "Animal", 1);
        var clean = ordinary with { RequireFailureFreeCapture = true };
        var stock = Inventory(("Snare", 1), ("Bait", 2));
        var plan = ProductionChainCalculator.Calculate(clean, source, stock);
        // Two physical hunts per credit. Three attempts on average, with 1.5 covered by bait.
        Equal<TimeSpan?>(TimeSpan.FromSeconds(29), plan.Expected.TotalDuration);
        Equal<decimal?>(2, Child(plan.Expected, "Snare").RequiredQuantity);
        Equal<decimal?>(1, Child(plan.Expected, "Snare").ShortageQuantity);
        Equal<decimal?>(2, Child(plan.Expected, "Bait").RequiredQuantity);
        Equal<TimeSpan?>(null, plan.Conservative.TotalDuration);
        Equal(false, plan.Expected.Gathering!.IsApproximate);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(13), ProductionChainCalculator.Calculate(ordinary, source, stock).Expected.TotalDuration);
        Equal(false, ProductionChainCalculator.CaptureInputs(clean, source, stock).SequenceEqual(
            ProductionChainCalculator.CaptureInputs(ordinary, source, stock)));
        // A third bait can be spent in the next hunt after an ineligible retry capture.
        Equal<TimeSpan?>(TimeSpan.FromSeconds(28), ProductionChainCalculator.Calculate(clean, source,
            Inventory(("Snare", 1), ("Bait", 3))).Expected.TotalDuration);

        // Reattempts remove retracking time while keeping the failed hunt ineligible.
        Equal<TimeSpan?>(TimeSpan.FromSeconds(27), ProductionChainCalculator.Calculate(clean,
            source with { Cycle = hunt with { RawTrappingReattemptChance = 1 } }, stock).Expected.TotalDuration);
        var trapless = ProductionChainCalculator.Calculate(clean, source with
        {
            Cycle = hunt with { TrapItemId = null, TraplessEnabled = true, RawTrappingSuccessChance = 1, Bait = null }
        }, Inventory());
        Equal<TimeSpan?>(TimeSpan.FromSeconds(13), trapless.Expected.TotalDuration); // Survey misses do not invalidate credit.
        Equal<TimeSpan?>(TimeSpan.FromSeconds(18), trapless.Conservative.TotalDuration);
        Equal(0, trapless.Expected.Ingredients!.Count);
    }

    private static void HuntingFailureFreeNonqualifyingHuntsAdvanceDiscoveryAndJournal()
    {
        var hunt = ChickenHunt with
        {
            IsDiscovered = false, TrackingSteps = (1, 1), TrackingInterval = (2_000, 2_000), TrappingInterval = (4_000, 4_000),
            RawSurveySuccessChance = 1, RawTrappingSuccessChance = 0.5, RawConsecutiveFailureBonus = 0.5,
            RawTrappingReattemptChance = 1, RawTrapPreservation = 0, Bait = new("Bait", (2_000, 2_000)),
            Journal = new(0, 1, 10, [new(14, (1, 1), (1_000, 1_000), (2_000, 2_000), (1_000, 1_000), 1)])
        };
        var forecast = PlanFailureFreeHunting(hunt, 1);
        // The first capture always discovers the animal and earns 14 XP. Only the failed
        // first-attempt branch carries a credit into a second, faster hunt.
        Equal<TimeSpan?>(TimeSpan.FromSeconds(19.5), forecast.TotalDuration);
        Equal<decimal?>(2, Child(forecast, "Snare").RequiredQuantity);
        Equal<decimal?>(1, Child(forecast, "Bait").RequiredQuantity);
        Equal(false, forecast.Gathering!.IsApproximate);
    }

    private static void HuntingFailureFreeBoundedApproximationBatchesExpectedCredits()
    {
        var hunt = ChickenHunt with
        {
            TrackingSteps = (40_000, 40_000), TrackingInterval = (1, 1), TrappingInterval = (1_000, 1_000),
            RawSurveySuccessChance = 1, RawTrappingSuccessChance = 0.5, RawConsecutiveFailureBonus = 0.5,
            RawTrappingReattemptChance = 1, RawTrapPreservation = 0, Bait = new("Bait", (500, 500)),
            Journal = new(0, 1, 10, [new(1, (1, 1), (1_000, 1_000), (2_000, 2_000), (1_000, 1_000), 1)])
        };
        var forecast = PlanFailureFreeHunting(hunt, 2);
        // A batch of one hunt crosses the journal threshold and contributes half a credit.
        // The remaining 1.5 credits use the improved stats. One bait is spent in the first batch.
        Equal<TimeSpan?>(TimeSpan.FromSeconds(55.5), forecast.TotalDuration);
        Equal<decimal?>(3, Child(forecast, "Snare").RequiredQuantity);
        Equal<decimal?>(1, Child(forecast, "Bait").RequiredQuantity);
        Equal(true, forecast.Gathering!.IsApproximate);
    }

    private static void HuntingBaitRequiredPricesEveryAttemptWithBaitIndependentOfStock()
    {
        var hunt = ChickenHunt with
        {
            TrackingSteps = (0, 0), RawSurveySuccessChance = 1, RawTrappingSuccessChance = 0.5,
            RawConsecutiveFailureBonus = 0.5, RawTrapPreservation = 0.5, TrappingInterval = (4_000, 4_000),
            Bait = new("SeedBait", (2_000, 2_000)), Journal = new(0, 1, 10, [])
        };
        var source = new GatheringActivitySnapshot("Chicken", "", true, null, null, null, null, hunt)
            { Identity = new("Hunting", "Hunting", "Chicken"), IsObjectiveOnly = true };
        var target = new GatheringObjectiveTarget("Hunting", "Chicken", 2) { RequiredHuntingBaitId = "SeedBait" };
        ProductionChainNode Plan(int traps, int bait) => ProductionChainCalculator.Calculate(target, source,
            Inventory(("Snare", traps), ("SeedBait", bait))).Expected;
        foreach (var (stock, shortage) in new[] { (0, 3), (2, 1), (3, 0) })
        {
            var plan = Plan(2, stock);
            Equal<TimeSpan?>(TimeSpan.FromSeconds(14), plan.TotalDuration);
            Equal<decimal?>(3, Child(plan, "SeedBait").RequiredQuantity);
            Equal<decimal?>(shortage, Child(plan, "SeedBait").ShortageQuantity);
            Equal<decimal?>(2, Child(plan, "Snare").RequiredQuantity);
            Equal(shortage > 0, plan.DataGaps.Any(gap => gap.Reason == "Time to obtain bait not included."));
        }
        Equal("Time to obtain bait not included.", Plan(0, 0).DataGaps.Single().Reason);
        var ordinary = ProductionChainCalculator.Calculate(target with { RequiredHuntingBaitId = null }, source,
            Inventory(("Snare", 2), ("SeedBait", 0))).Expected;
        Equal<TimeSpan?>(TimeSpan.FromSeconds(20), ordinary.TotalDuration);
        var unsupported = ProductionChainCalculator.Calculate(target, source with { Cycle = hunt with { Bait = null } }, Inventory()).Expected;
        Equal<TimeSpan?>(null, unsupported.TotalDuration);
        Equal<decimal?>(null, Child(unsupported, "SeedBait").RequiredQuantity);

        var trapless = ProductionChainCalculator.Calculate(target, source with
        {
            Cycle = hunt with { TraplessEnabled = true, TrapItemId = null, RawConsecutiveFailureBonus = 0, RawTrapPreservation = null }
        }, Inventory(("SeedBait", 0))).Expected;
        Equal<TimeSpan?>(TimeSpan.FromSeconds(16), trapless.TotalDuration);
        Equal<long?>(2, trapless.Gathering!.CyclesRequired);
        Equal(1, trapless.Ingredients!.Count);
        Equal<decimal?>(4, Child(trapless, "SeedBait").RequiredQuantity);
        Equal<decimal?>(4, Child(trapless, "SeedBait").ShortageQuantity);
        Equal("Time to obtain bait not included.", trapless.DataGaps.Single().Reason);
        Equal("Wild Chicken - Bushlands", ProductionPlanLabels.HuntingAnimalHeading("Wild Chicken", "Bushlands"));
        Equal("Raptor - Highlands", ProductionPlanLabels.HuntingAnimalHeading("Raptor", "Highlands"));
    }

    private static void HuntingBaitRequiredUsesProgressionInExactAndBoundedForecasts()
    {
        var hunt = ChickenHunt with
        {
            IsDiscovered = false, TrackingSteps = (1, 1), TrackingInterval = (2_000, 2_000), TrappingInterval = (4_000, 4_000),
            RawSurveySuccessChance = 1, RawTrappingSuccessChance = 0.5, RawConsecutiveFailureBonus = 0.5,
            RawTrappingReattemptChance = 1, RawTrapPreservation = 0, Bait = new("SeedBait", (2_000, 2_000)),
            Journal = new(0, 1, 10, [new(14, (1, 1), (1_000, 1_000), (2_000, 2_000), (1_000, 1_000), 1)])
        };
        ProductionChainNode Plan(HuntingCycle cycle) => ProductionChainCalculator.Calculate(
            new GatheringObjectiveTarget("Hunting", "Chicken", 2) { RequiredHuntingBaitId = "SeedBait" },
            new GatheringActivitySnapshot("Chicken", "", true, null, null, null, null, cycle)
                { Identity = new("Hunting", "Hunting", "Chicken"), IsObjectiveOnly = true },
            Inventory(("Snare", 10), ("SeedBait", 0))).Expected;
        var exact = Plan(hunt);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(21), exact.TotalDuration);
        Equal<decimal?>(3, Child(exact, "SeedBait").RequiredQuantity);
        Equal(false, exact.Gathering!.IsApproximate);
        var approximate = Plan(hunt with { IsDiscovered = true, TrackingSteps = (40_000, 40_000), TrackingInterval = (1, 1) });
        Equal<TimeSpan?>(TimeSpan.FromSeconds(53), approximate.TotalDuration);
        Equal<decimal?>(3, Child(approximate, "SeedBait").RequiredQuantity);
        Equal(true, approximate.Gathering!.IsApproximate);
    }

    private static void HuntingRankingEvaluatesEligibleMethodsWithFiniteBaitAndTrapShortages()
    {
        var cycle = ChickenHunt with
        {
            RawSurveySuccessChance = 1, RawTrappingSuccessChance = 1, TrackingSteps = (0, 0),
            TrappingInterval = (4_000, 4_000), Journal = new(0, 1, 10, []),
            Rewards = new([new("Loot", GatheringRewardCadence.OnCompletion, 1, 1, 100)], [], new(25, 0, 0), 0)
        };
        var activity = new GatheringActivitySnapshot("Animal", "", true, null, null, null, null, cycle)
            { Identity = new("Hunting", "Hunting", "Animal"), IsObjectiveOnly = true };
        var stock = Inventory(("Snare", 0), ("Bait", 1));
        HuntingRanking.Candidate Candidate(int index, HuntingCycle stats, bool bait = false) =>
            new(index, stats.TrapItemId ?? "trapless", bait, activity with { Cycle = stats });

        var ordinary = Candidate(0, cycle);
        var fasterButLocked = Candidate(1, cycle with { TrappingInterval = (0, 0) });
        fasterButLocked = fasterButLocked with { Activity = fasterButLocked.Activity with { IsAvailable = false } };
        var unresolved = Candidate(2, cycle with { TrappingInterval = (0, 0), JournalLimitation = "Test limitation" });
        var baited = Candidate(3, cycle with { Bait = new("Bait", (1_000, 1_000)) }, true);
        var tie = baited with { AnimalIndex = 4 };
        var trapless = Candidate(5, cycle with { TraplessEnabled = true, TrapItemId = null });
        var acquisition = new ProductionPlanRequest(new("Snare", 1), stock, [], [], shopPurchases:
            [new("SnareShop", "Snare", null, [new("Snare", 1)], [], [], true)]);
        var result = HuntingRanking.FindBest([ordinary, fasterButLocked, unresolved, baited, tie, trapless], stock, 200,
            default, acquisition)!;
        Equal(trapless, result.Setup);
        Equal(false, result.Estimate.Gathering!.HuntingPreparationPartial);
        var stocked = Inventory(("Snare", 2), ("Bait", 2));
        result = HuntingRanking.FindBest([ordinary, baited, tie, trapless], stocked, 200, default, null)!;
        Equal(baited, result.Setup);
        var target = new GatheringObjectiveTarget("Hunting", activity.ActivityId, 200) { CountGoldValue = true };
        var expected = ProductionChainCalculator.Calculate(target, baited.Activity, stocked).Expected;
        Equal(expected.TotalDuration, result.Estimate.TotalDuration);
        Equal<decimal?>(2, Child(result.Estimate, "Bait").RequiredQuantity);
        Equal<decimal?>(0, Child(result.Estimate, "Snare").ShortageQuantity);
        Equal<HuntingRanking.Result?>(null, HuntingRanking.FindBest([fasterButLocked, unresolved], stock, 200,
            default, acquisition));

        var progression = new HuntingJournalTiming(10, (0, 0), (4_000, 6_000), (100, 100), null, 1)
            { Rewards = new(25, 0, 0) };
        var future = Candidate(6, cycle with { Journal = new(0, 1, 10, [progression]) });
        Equal(future, HuntingRanking.FindBest([baited, future], stock, 2_000, default, acquisition)!.Setup);
    }

    private static void HuntingPreparationBudgetsBaitAndSharesRecursiveStock()
    {
        const string gp = "MelvorBase:GoldPieces";
        var cycle = ChickenHunt with
        {
            RawSurveySuccessChance = 1, RawTrappingSuccessChance = 1, TrackingSteps = (0, 0),
            TrappingInterval = (4000, 4000), Bait = new("Bait", (1000, 1000)), Journal = new(0, 1, 10, [])
        };
        var activity = new GatheringActivitySnapshot("Animal", "", true, null, null, null, null, cycle)
            { Identity = new("Hunting", "Hunting", "Animal") };
        var target = new GatheringObjectiveTarget("Hunting", "Animal", 2) { BudgetSelectedHuntingBait = true };
        var snare = Recipe("MakeSnare", "Snare", 1, [new("Fiber", 1)]);
        var bait = Recipe("MakeBait", "Bait", 1, [new("Fiber", 1)]);
        ProductionPlanRequest Setup(int fiber, int wallet)
        {
            var stock = new ProductionInventory(null, new Dictionary<string, long> { [gp] = wallet },
                new Dictionary<string, long> { ["Snare"] = 0, ["Bait"] = 0, ["Fiber"] = fiber });
            return new(new("Snare", 1), stock, [snare.Wrapper, bait.Wrapper], [snare.Definition, bait.Definition],
                shopPurchases: [new("ShopFiber", "Fiber", null, [new("Fiber", 1)], [], [new(gp, 7)], true)]);
        }
        var funded = Setup(4, 0);
        var complete = ProductionChainCalculator.CalculateHuntingPlan(target, activity, funded.Inventory, funded);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(4), complete.PreparationDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(10), complete.ProductionDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(14), complete.TotalDuration);
        Equal("Total", ProductionPlanLabels.SummarizeTimings(complete).TotalHeading);
        Equal<decimal?>(4, Child(Child(complete, "Snare"), "Fiber").AvailableStock);
        Equal<decimal?>(2, Child(Child(complete, "Bait"), "Fiber").AvailableStock);
        Equal<decimal?>(2, Child(complete, "Bait").ShortageQuantity);

        var shortShop = Setup(3, 0);
        var partial = ProductionChainCalculator.CalculateHuntingPlan(target, activity, shortShop.Inventory, shortShop);
        Equal(false, partial.IsAcquisitionBlocked);
        Equal("Known total", ProductionPlanLabels.SummarizeTimings(partial).TotalHeading);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(14), partial.TotalDuration);
        var funding = Child(Child(Child(partial, "Bait"), "Fiber"), gp);
        Equal(true, funding.IsGoldFundingShortage);
        Equal<decimal?>(7, funding.ShortageQuantity);
        var wallet = Setup(0, 21);
        var walletPlan = ProductionChainCalculator.CalculateHuntingPlan(target, activity, wallet.Inventory, wallet);
        Equal<decimal?>(21, Child(Child(Child(walletPlan, "Snare"), "Fiber"), gp).AvailableStock);
        Equal<decimal?>(7, Child(Child(Child(walletPlan, "Bait"), "Fiber"), gp).AvailableStock);
        Equal<decimal?>(7, Child(Child(Child(walletPlan, "Bait"), "Fiber"), gp).ShortageQuantity);

        var candidate = new HuntingRanking.Candidate(0, "Snare", true, activity);
        var trapless = new HuntingRanking.Candidate(1, "trapless", false, activity with
        {
            Cycle = cycle with { TrapItemId = null, TraplessEnabled = true, Bait = null }
        });
        Equal(candidate, HuntingRanking.FindBest([candidate, trapless], funded.Inventory, 2, default, funded, countGoldValue: false)!.Setup);
        Equal(trapless, HuntingRanking.FindBest([candidate, trapless], shortShop.Inventory, 2, default, shortShop, countGoldValue: false)!.Setup);
    }

    private static void HuntingOptimizerComparesCompatibleOwnedEquipment()
    {
        var potion = "MelvorBase:SuperHuntingPotionP2B";
        var knife = ProductionChainCalculator.HuntingKnife;
        var net = ProductionChainCalculator.HuntingNet;
        var reward = new GatheringReward("Loot", GatheringRewardCadence.OnCompletion, 10, 1, 100);
        var cycle = ChickenHunt with
        {
            RawSurveyInterval = 0, RawSurveySuccessChance = 1, RawTrappingSuccessChance = .5, RawFreshTrappingChance = .5,
            RawConsecutiveFailureBonus = 0, RawTrappingReattemptChance = 0, TrackingSteps = (1, 1),
            TrackingInterval = (1000, 1000), TrappingInterval = (1000, 1000), TrapItemId = null, TraplessEnabled = true,
            JournalLevel = 25, Journal = new(0, 0, 10, []),
            Rewards = new([reward], [], new(25, 0, .2), 0) { HasRareSpecies = true, RawRareChance = .2, RareBaseChance = .2 },
            Optimization = new([new(potion, 0, 0), new(knife, 0, 0), new(net, 0, 0)], 0, 0, [reward], [])
        };
        var activity = new GatheringActivitySnapshot("Animal", "", true, null, null, null, null, cycle)
            { Identity = new("Hunting", "Hunting", "Animal") };
        var target = new GatheringObjectiveTarget("Hunting", "Animal", 100000) { CountGoldValue = true };
        var stock = Inventory((potion, 200), (knife, 200), (net, 200));
        var request = new ProductionPlanRequest(new(potion, 1), stock, [], []);
        var baseline = ProductionChainCalculator.CalculateHuntingPlan(target, activity with
            { Cycle = cycle with { Optimization = null } }, stock, request);
        var optimized = ProductionChainCalculator.CalculateHuntingPlan(target, activity, stock, request);
        Equal(true, optimized.TotalDuration < baseline.TotalDuration);
        foreach (var id in new[] { potion, knife, net })
            Equal(true, Child(optimized, id).ManualCookingSupply);
        Equal(true, Child(optimized, potion).RequiredQuantity is > 0 and < 200);
        var limitedStock = Inventory((potion, 2));
        var limitedRequest = new ProductionPlanRequest(new(potion, 1), limitedStock, [], []);
        var limited = ProductionChainCalculator.CalculateHuntingPlan(target, activity, limitedStock, limitedRequest);
        Equal(true, limited.TotalDuration < baseline.TotalDuration);
        Equal<decimal?>(2, Child(limited, potion).RequiredQuantity);

        var expensive = Recipe("SlowBrew", potion, 1, [new("CostlyIngredient", 1)]);
        var noStock = new ProductionPlanRequest(new(potion, 1), Inventory(), [expensive.Wrapper], [expensive.Definition]);
        Equal(baseline.TotalDuration, ProductionChainCalculator.CalculateHuntingPlan(target, activity, Inventory(), noStock).TotalDuration);

        var brew = Recipe("Brew", potion, 12, [new("Herb", 1)], interval: 4000);
        var intermediateStock = Inventory((potion, 30), ("Herb", 6));
        var intermediateRequest = new ProductionPlanRequest(new(potion, 1), intermediateStock, [brew.Wrapper], [brew.Definition])
            { Model = CalculationModel.Expected };
        var intermediateActivity = activity with { Cycle = cycle with { Optimization = cycle.Optimization! with { Options = [new(potion, 0, 0)] } } };
        var intermediate = ProductionChainCalculator.CalculateHuntingPlan(target, intermediateActivity, intermediateStock, intermediateRequest);
        Equal(true, intermediate.TotalDuration <= TimeSpan.FromSeconds(244.667));
        Equal(true, Child(intermediate, potion).ShortageQuantity > 0);

        var incompatible = ProductionChainCalculator.ConfiguredHunting(activity,
            [new(potion, 5, 1), new("MelvorBase:HuntingPotionP1A", 5, 1)]);
        Equal<GatheringActivitySnapshot?>(null, incompatible);
    }

    private static void HuntingOptimizerCreditsPreparationXpAndAnimalJournal()
    {
        var potion = "MelvorBase:SuperHuntingPotionP2B";
        var reward = new GatheringReward("Loot", GatheringRewardCadence.OnCompletion, 10, 1, 1);
        var future = new HuntingJournalTiming(10, (0, 0), (0, 0), (1000, 1000), null, 1)
            { Level = 2, RawFreshTrappingChance = 1, Rewards = new(2, 0, 0) };
        var cycle = ChickenHunt with
        {
            RawSurveyInterval = 0, RawSurveySuccessChance = 1, RawTrappingSuccessChance = .9, RawFreshTrappingChance = .9,
            RawConsecutiveFailureBonus = 0, RawTrappingReattemptChance = 0, TrackingSteps = (0, 0),
            TrackingInterval = (0, 0), TrappingInterval = (10000, 10000), TrapItemId = null, TraplessEnabled = true,
            JournalLevel = 1, Journal = new(0, 0, 10, [future]),
            Rewards = new([reward], [], new(1, 0, 0), 0),
            Optimization = new([new(potion, 0, 0)], 0, 0, [reward], [])
        };
        var activity = new GatheringActivitySnapshot("Animal", "", true, null, null, null, null, cycle);
        var method = new ProductionChainCalculator.HuntingLevelMethod("Animal", 0, 100, activity);
        var source = new GatheringActivitySnapshot("Animal", "Loot", true, null, 10, null, null,
            cycle with { Optimization = null, PreparationAward = 100, RawTrappingSuccessChance = 1,
                RawFreshTrappingChance = 1, TrappingInterval = (1000, 1000), RawRewardChance = 1 });
        var brew = Recipe("Brew", potion, 10, [new("Loot", 1)]);
        var request = new ProductionPlanRequest(new(potion, 1), Inventory(), [brew.Wrapper], [brew.Definition], [source]);
        var baseline = ProductionChainCalculator.ForecastHuntingLevel(request, [method with
            { Activity = activity with { Cycle = cycle with { Optimization = null } } }], 0, 450, true, default)!;
        var optimized = ProductionChainCalculator.ForecastHuntingLevel(request, [method], 0, 450, true, default)!;
        Equal(true, optimized.Plan.TotalDuration < baseline.Plan.TotalDuration);
        Equal(true, Child(optimized.Plan, potion).ManualCookingSupply);
        Equal(4L, optimized.Stages.Sum(stage => stage.Captures));
        Equal<TimeSpan?>(TimeSpan.FromSeconds(4), optimized.Plan.ProductionDuration);

        // A different animal's preparation journal must never accelerate this animal's production.
        var other = new ProductionPlanRequest(new(potion, 1), Inventory(), [brew.Wrapper], [brew.Definition],
            [source with { ActivityId = "Other" }]);
        var otherPlan = ProductionChainCalculator.ForecastHuntingLevel(other, [method], 0, 450, true, default)!;
        Equal(true, otherPlan.Plan.TotalDuration >= optimized.Plan.TotalDuration);

        var highXp = new ProductionPlanRequest(new(potion, 1), Inventory(), [brew.Wrapper], [brew.Definition],
            [source with { Cycle = ((HuntingCycle)source.Cycle!) with { PreparationAward = 1000 } }]);
        var completed = ProductionChainCalculator.ForecastHuntingLevel(highXp, [method], 0, 450, true, default) ?? throw new Exception("Preparation-only plan unavailable");
        Equal(0L, completed.Stages.Sum(stage => stage.Captures));
        Equal<TimeSpan?>(TimeSpan.Zero, completed.Plan.ProductionDuration);
        Equal(true, completed.Plan.PreparationDuration > TimeSpan.Zero);

        var baited = method with { Activity = activity with { Cycle = cycle with
            { Optimization = null, Bait = new("Loot", (10000, 10000)), Journal = cycle.Journal! with
                { FutureLevels = [future with { BaitedInterval = (1000, 1000) }] } } } };
        var baitPlan = ProductionChainCalculator.ForecastHuntingLevel(request, [baited], 0, 450, true, default) ?? throw new Exception("Bait preparation plan unavailable");
        Equal(4L, baitPlan.Stages.Sum(stage => stage.Captures));
    }

    private static void HuntingFiniteEquipmentDepletesIndependently()
    {
        var reward = new GatheringReward("Loot", GatheringRewardCadence.OnCompletion, 2, 1, 100);
        var cycle = ChickenHunt with
        {
            RawSurveySuccessChance = 1, RawTrappingSuccessChance = 1, RawFreshTrappingChance = 1,
            TrackingSteps = (0, 0), TrappingInterval = (4000, 4000),
            TrapItemId = null, TraplessEnabled = true, JournalLevel = 25, Journal = new(0, 1, 10, []),
            Rewards = new([reward], [], new(25, .04, 0), 0),
            FiniteEquipment = new([new("Potion", 1, 0), new("Knife", 2, 0), new("Net", 3, 1)],
                Enumerable.Range(0, 8).Select(mask => new HuntingFinitePhase(
                    (mask & 1) == 0 ? -.05 : 0, (mask & 4) == 0 ? -.02 : 0,
                    (mask & 2) == 0 ? -.04 : 0, 0,
                    [reward with { Quantity = (mask & 1) == 0 ? 1 : 2 }], [])).ToArray())
        };
        var forecast = HuntingProgressionForecaster.Calculate(cycle, cycle.Journal!, 4, 0, false);
        if (forecast is not { } result) throw new Exception("Finite Hunting forecast unavailable");
        Equal(4L, result.Hunts);
        Equal(1L, result.FiniteSpent!["Potion"]);
        Equal(2L, result.FiniteSpent["Knife"]);
        Equal(0L, result.FiniteSpent["Net"]);
        var training = HuntingProgressionForecaster.Calculate(cycle, cycle.Journal!, long.MaxValue, 0, false,
            skillXpTarget: 340, baseAward: 100);
        Equal<long?>(3, training?.Hunts);
        Equal<double?>(345, Math.Round(training!.Value.SkillXp, 8));
        var item = HuntingProgressionForecaster.Calculate(cycle, cycle.Journal!, long.MaxValue, 0, false,
            finiteItemId: "Loot", finiteItemTarget: 3);
        var gold = HuntingProgressionForecaster.Calculate(cycle, cycle.Journal!, long.MaxValue, 0, false, goldTarget: 300);
        Equal(item!.Value.Hunts, gold!.Value.Hunts);
        Equal(Math.Round(item.Value.ItemOutput * 100, 8), Math.Round(gold.Value.Gold, 8));
        Equal(1L, gold.Value.FiniteSpent!["Potion"]);
        var first = new GatheringActivitySnapshot("Animal", "Loot", true, null, 2, null, null, cycle);
        var second = first with { ItemId = "Second", Cycle = cycle with
        {
            FiniteEquipment = cycle.FiniteEquipment! with
            {
                Profiles = cycle.FiniteEquipment.Profiles.Select(phase => phase with
                { Products = phase.Products.Select(product => product with { ItemId = "Second" }).ToArray() }).ToArray()
            }
        } };
        var chain = CalculateWithGathering("Kit", 1, Inventory(), [first, second],
            Recipe("Kit", "Kit", 1, [new("Loot", 1), new("Second", 1)])).Expected;
        Equal<decimal?>(1, Child(Child(chain, "Loot"), "Potion").RequiredQuantity);
        Equal(false, Child(chain, "Second").Ingredients!.Any(node => node.Id == "Potion"));
        var capped = HuntingFailureBonusResolver.FreshChance(1, .4, .4, 2, .1, .5);
        Equal<double?>(.8, Math.Round(capped.Value!.Value, 8));
    }

    private static void HuntingPotionFinishesTheFinalBoostedCapture()
    {
        var baseReward = new GatheringReward("Loot", GatheringRewardCadence.OnCompletion, 1, 1, 80);
        var cycle = ChickenHunt with
        {
            RawSurveySuccessChance = 1, RawTrappingSuccessChance = 1, TrackingSteps = (0, 0),
            TrappingInterval = (4000, 4000), TrapItemId = null, TraplessEnabled = true, Journal = new(0, 1, 10, []),
            Rewards = new([baseReward with { Quantity = 2 }], [], new(25, 0, 0), 0)
                { Potion = new("Potion", 1, 0, [baseReward], []) }
        };
        var activity = new GatheringActivitySnapshot("Animal", "", true, null, null, null, null, cycle)
            { Identity = new("Hunting", "Hunting", "Animal") };
        var target = new GatheringObjectiveTarget("Hunting", "Animal", 300) { CountGoldValue = true };
        var stock = Inventory(("Potion", 66));
        var plan = ProductionChainCalculator.CalculateHuntingPlan(target, activity, stock, null);
        Equal<long?>(3, plan.Gathering!.CyclesRequired);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(24), plan.TotalDuration);
        Equal<decimal?>(1, Child(plan, "Potion").AvailableStock);
        Equal<decimal?>(1, Child(plan, "Potion").RequiredQuantity);
        var ordinary = activity with { Cycle = cycle with { Rewards = cycle.Rewards! with { Products = [baseReward], Potion = null } } };
        Equal<long?>(4, ProductionChainCalculator.CalculateHuntingPlan(target, ordinary, stock, null).Gathering!.CyclesRequired);
        var preserved = activity with { Cycle = cycle with
            { Rewards = cycle.Rewards! with { Potion = cycle.Rewards.Potion! with { Preservation = .08 } } } };
        Equal<long?>(4, ProductionChainCalculator.CalculateHuntingPlan(
            target with { Remaining = 310 }, activity, stock, null).Gathering!.CyclesRequired);
        Equal<long?>(3, ProductionChainCalculator.CalculateHuntingPlan(
            target with { Remaining = 310 }, preserved, stock, null).Gathering!.CyclesRequired);
    }

    private static void HuntingRankingRequiresCurrentRecursiveAccessForTrapShortages()
    {
        var cycle = ChickenHunt with
        {
            RawSurveySuccessChance = 1, RawTrappingSuccessChance = 1, TrackingSteps = (0, 0),
            TrappingInterval = (1_000, 1_000), Journal = new(0, 1, 10, []),
            Rewards = new([new("Loot", GatheringRewardCadence.OnCompletion, 1, 1, 100)], [], new(25, 0, 0), 0)
        };
        var activity = new GatheringActivitySnapshot("Animal", "", true, null, null, null, null, cycle)
            { Identity = new("Hunting", "Hunting", "Animal") };
        var physical = new HuntingRanking.Candidate(0, "Snare", false, activity);
        var trapless = new HuntingRanking.Candidate(0, "trapless", false, activity with
        {
            Cycle = cycle with { TrapItemId = null, TraplessEnabled = true, TrappingInterval = (3_000, 3_000) }
        });
        var trap = Recipe("CraftSnare", "Snare", 1, [new("Cord", 1)]);
        var cord = Recipe("CraftCord", "Cord", 1, [new("Fiber", 2)]);
        var inheritedLock = new RecipeRequirementGroup(false, [new("Crafting level 92", false, false)]);

        HuntingRanking.Result? Rank(int snares, int cords, int fiber, bool trapUnlocked = true, bool cordUnlocked = true,
            bool traplessEligible = true)
        {
            var stock = Inventory(("Snare", snares), ("Cord", cords), ("Fiber", fiber));
            var request = new ProductionPlanRequest(new("Snare", 1), stock, [trap.Wrapper, cord.Wrapper],
            [
                trapUnlocked ? trap.Definition : trap.Definition with { DisplayRequirements = inheritedLock },
                cordUnlocked ? cord.Definition : cord.Definition with { Requirements = inheritedLock }
            ]);
            return HuntingRanking.FindBest([physical, trapless with
                { Activity = trapless.Activity with { IsAvailable = traplessEligible } }], stock, 200, default, request);
        }

        // The objective needs two traps. Owned stock bypasses acquisition locks, while a shortage must resolve.
        Equal(physical, Rank(2, 0, 0, trapUnlocked: false)!.Setup);
        Equal(trapless, Rank(1, 1, 0, trapUnlocked: false)!.Setup);
        Equal(physical, Rank(1, 0, 2)!.Setup);
        Equal(trapless, Rank(1, 0, 1)!.Setup);
        Equal(trapless, Rank(0, 0, 4, cordUnlocked: false)!.Setup);
        Equal(physical, Rank(0, 2, 0, cordUnlocked: false)!.Setup);
        Equal(physical, Rank(0, 0, 4)!.Setup);
        Equal<HuntingRanking.Result?>(null, Rank(0, 0, 0, traplessEligible: false));
        Equal<TimeSpan?>(TimeSpan.FromSeconds(14), Rank(0, 0, 4)!.Estimate.TotalDuration);
    }

    private static void HuntingRankingCancelsAndRejectsObsoleteOpenings()
    {
        var opening = new object();
        Equal(true, HuntingRanking.CanApplyResult(opening, opening, 500, 500));
        Equal(false, HuntingRanking.CanApplyResult(opening, null, 500, 500));
        Equal(false, HuntingRanking.CanApplyResult(opening, new object(), 500, 500));
        Equal(true, HuntingRanking.CanApplyResult(opening, opening, 500, 499));
        Equal(false, HuntingRanking.CanApplyResult(opening, opening, 500, 501));
        Equal(false, HuntingRanking.CanApplyResult(opening, opening, 500, 0));
        Equal(false, HuntingRanking.CanApplyResult(opening, opening, 500, null));

        using var cancellation = new CancellationTokenSource();
        var candidate = new HuntingRanking.Candidate(0, "trapless", false,
            new("Animal", "", false, null, null, null, null, null));
        IEnumerable<HuntingRanking.Candidate> Candidates()
        {
            yield return candidate;
            cancellation.Cancel();
            yield return candidate;
        }
        try
        {
            HuntingRanking.FindBest(Candidates(), Inventory(), 500, cancellation.Token, acquisition: null);
            throw new InvalidOperationException("Ranking must stop after cancellation.");
        }
        catch (OperationCanceledException exception)
        {
            Equal(cancellation.Token, exception.CancellationToken);
        }
    }

    private static ProductionChainNode PlanFailureFreeHunting(HuntingCycle hunt, long captures)
    {
        var activity = new GatheringActivitySnapshot("Animal", "", true, null, null, null, null, hunt)
            { Identity = new("Hunting", "Hunting", "Animal"), IsObjectiveOnly = true };
        return ProductionChainCalculator.Calculate(
            new GatheringObjectiveTarget("Hunting", "Animal", captures) { RequireFailureFreeCapture = true },
            activity, Inventory(("Snare", 10), ("Bait", 1))).Expected;
    }

    private static void HuntingCapsSurveysAndAveragesInclusiveSkipRolls()
    {
        var hunt = ChickenHunt with
        {
            TrackingSteps = (1, 3), TrackingInterval = (6_000, 6_000),
            RawSkipTrackingStepChance = 0.5, RawTrappingSuccessChance = 1
        };
        var activity = new GatheringActivitySnapshot("Chicken", "", true, null, null, null, null, hunt)
            { Identity = new("Hunting", "Hunting", "Chicken"), IsObjectiveOnly = true };
        var target = new GatheringObjectiveTarget("Hunting", "Chicken", 1);
        ProductionChainEstimates Plan(double surveyChance) => ProductionChainCalculator.Calculate(target,
            activity with { Cycle = hunt with { RawSurveySuccessChance = surveyChance } }, Inventory(("Snare", 1)));

        // The three equally likely initial rolls need 1, 1.5, and 2.25 actions on average.
        Equal<TimeSpan?>(TimeSpan.FromSeconds(25.5), Plan(0.5).Expected.TotalDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(30.5), Plan(0).Expected.TotalDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(22.5), Plan(1).Expected.TotalDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(41), Plan(0.5).Conservative.TotalDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(33), Plan(1).Conservative.TotalDuration);
    }

    private static void HuntingReattemptsSkipRetrackingWithoutChangingTrapBudget()
    {
        var hunt = ChickenHunt with
        {
            TrackingSteps = (3, 4), TrackingInterval = (4_000, 4_000),
            RawSkipTrackingStepChance = 1, RawTrappingSuccessChance = 0.5
        };
        var activity = new GatheringActivitySnapshot("Chicken", "", true, null, null, null, null, hunt)
            { Identity = new("Hunting", "Hunting", "Chicken"), IsObjectiveOnly = true };
        var target = new GatheringObjectiveTarget("Hunting", "Chicken", 1);
        ProductionChainNode Plan(double reattempt) => ProductionChainCalculator.Calculate(target,
            activity with { Cycle = hunt with { RawTrappingReattemptChance = reattempt } }, Inventory(("Snare", 2))).Expected;

        // Both initial rolls need two tracking actions. The three-step retry also needs two.
        Equal<TimeSpan?>(TimeSpan.FromSeconds(41), Plan(0).TotalDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(39), Plan(0.25).TotalDuration);
        var immediate = Plan(1);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(33), immediate.TotalDuration);
        Equal<decimal?>(2, Child(immediate, "Snare").RequiredQuantity);
        Equal<decimal?>(2, Child(Plan(0), "Snare").RequiredQuantity);
    }

    private static void HuntingUndiscoveredKeepsSupplyButLeavesTimingUnavailable()
    {
        var activity = new GatheringActivitySnapshot("Chicken", "", true, null, null, null, null,
            ChickenHunt with { IsDiscovered = false, RawTrappingSuccessChance = 0.5 })
            { Identity = new("Hunting", "Hunting", "Chicken"), IsObjectiveOnly = true };
        var target = new GatheringObjectiveTarget("Hunting", "Chicken", 2);
        var inventory = Inventory(("Snare", 3));
        var plan = ProductionChainCalculator.Calculate(target, activity, inventory).Expected;
        Equal<TimeSpan?>(null, plan.TotalDuration);
        Equal<decimal?>(4, Child(plan, "Snare").RequiredQuantity);
        Equal<decimal?>(1, Child(plan, "Snare").ShortageQuantity);
        Equal("Hunting timing is unavailable until the animal is discovered. The first-discovery transition is unverified.",
            plan.DataGaps.First().Reason);
    }

    private static void HuntingAccumulatesFailureBonusAndBudgetsFiniteBait()
    {
        var hunt = ChickenHunt with
        {
            RawTrappingSuccessChance = 0.5,
            RawConsecutiveFailureBonus = 0.25,
            Bait = new("Bait", (4_000, 6_000))
        };
        var activity = new GatheringActivitySnapshot("Chicken", "", true, null, null, null, null, hunt)
            { Identity = new("Hunting", "Hunting", "Chicken"), IsObjectiveOnly = true };
        var target = new GatheringObjectiveTarget("Hunting", "Chicken", 2);
        var stock = Inventory(("Snare", 4), ("Bait", 2));
        ProductionChainNode Plan(HuntingCycle cycle) =>
            ProductionChainCalculator.Calculate(target, activity with { Cycle = cycle }, stock).Expected;

        // Fresh captures each average 1 + .5 + (.5 Ãƒâ€” .25) attempts. Both have a guaranteed first attempt.
        var plan = Plan(hunt);
        Equal<decimal?>(4, Child(plan, "Snare").RequiredQuantity);
        Equal<decimal?>(2, Child(plan, "Bait").RequiredQuantity);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(99), plan.TotalDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(107), Plan(hunt with { Bait = null }).TotalDuration);
        var unreadable = Plan(hunt with
        {
            RawConsecutiveFailureBonus = null,
            ConsecutiveFailureBonusLimitation = "Increased trapping success chance and its modifier sources are unreadable."
        });
        Equal<TimeSpan?>(null, unreadable.TotalDuration);
        Equal("Increased trapping success chance and its modifier sources are unreadable.", unreadable.DataGaps.Single().Reason);
    }

    private static void HuntingBaitIntervalsComposeAndMatchNativeEndpoints()
    {
        var unbaited = HuntingBaitRates.Reconstruct(new(8_000, -100, -0.10), new(12_000, -400, -0.15),
            (7_110, 9_860), activeBait: 0, bait: -0.10);
        Equal(true, unbaited.HasValue);
        Equal((6_320d, 8_700d), unbaited!.Value.Baited);
        var baited = HuntingBaitRates.Reconstruct(new(8_000, -100, -0.20), new(12_000, -400, -0.25),
            (6_320, 8_700), activeBait: -0.10, bait: -0.10);
        Equal(unbaited, baited);
        Equal(false, HuntingBaitRates.Reconstruct(new(8_000, -100, -0.10), new(12_000, -400, -0.15),
            (7_110, 9_859), activeBait: 0, bait: -0.10).HasValue);
    }

    private static void HuntingBaitExhaustionUsesAttemptDistribution()
    {
        var hunt = ChickenHunt with
        {
            RawTrappingSuccessChance = 0.5, RawConsecutiveFailureBonus = 0.25,
            Bait = new("Bait", (4_000, 6_000))
        };
        var activity = new GatheringActivitySnapshot("Chicken", "", true, null, null, null, null, hunt)
            { Identity = new("Hunting", "Hunting", "Chicken"), IsObjectiveOnly = true };
        ProductionChainNode Plan(int captures, int bait, HuntingCycle cycle) => ProductionChainCalculator.Calculate(
            new GatheringObjectiveTarget("Hunting", "Chicken", captures), activity with { Cycle = cycle },
            Inventory(("Snare", 8), ("Bait", bait))).Expected;

        // A first failure uses the final bait. Later attempts are unbaited whether or not tracking is skipped.
        var noBait = Plan(1, 0, hunt);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(53.5), noBait.TotalDuration);
        Equal(false, noBait.Gathering!.UsesHuntingBait);
        Equal(0, noBait.DataGaps.Count);
        var limited = Plan(1, 1, hunt);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(49.5), limited.TotalDuration);
        Equal(true, limited.Gathering!.UsesHuntingBait);
        Equal("Hunting continues when bait runs out.", limited.DataGaps.Single().Reason);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(40.125), Plan(1, 1, hunt with { RawTrappingReattemptChance = 1 }).TotalDuration);
        // One capture clips at 1.5 expected baited attempts, not 1.625 expected attempts.
        Equal<TimeSpan?>(TimeSpan.FromSeconds(47.5), Plan(1, 2, hunt).TotalDuration);
        var stocked = Plan(1, 3, hunt);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(47), stocked.TotalDuration);
        Equal(true, stocked.Gathering!.UsesHuntingBait);
        Equal(0, stocked.DataGaps.Count);
        Equal<string?>(null, ProductionPlanLabels.HuntingCompletionTooltip(true));
        Equal<string?>(null, ProductionPlanLabels.HuntingCompletionTooltip(false));
        // With two captures and three bait, early completion on attempt two has probability .25.
        var two = Plan(2, 3, hunt);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(96), two.TotalDuration);
        Equal<decimal?>(3, Child(two, "Bait").RequiredQuantity);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(56.5), Plan(1, 2, hunt with { RawConsecutiveFailureBonus = 0 }).TotalDuration);
        var ample = Plan(1_000, 30_000, hunt with { RawConsecutiveFailureBonus = 0 });
        Equal<decimal?>(2_000, Child(ample, "Bait").RequiredQuantity);
        Equal(54_500d, Math.Round(ample.TotalDuration!.Value.TotalSeconds, 6));
    }

    private static void HuntingBaitSharesStockWithIngredientsAndFishing()
    {
        var hunt = new GatheringActivitySnapshot("Chicken", "Feathers", true, null, 1, null, null, ChickenHunt with
        {
            RawTrappingSuccessChance = 0.5, RawConsecutiveFailureBonus = 0.25,
            RawTrapPreservation = 0.5, Bait = new("Bait", (4_000, 6_000))
        });
        var unbaited = new FishingRates(2_000, 2_000, 1, 0);
        var fish = new GatheringActivitySnapshot("Spot", "Trout", true, null, null, null, null,
            new FishingCycle(new(1_000, 1_000, 1, 0), [new("Trout", 1, 1, 1)])
                { Bait = new("Bait", 2, 1, unbaited) });
        var recipe = Recipe("Kit", "Kit", 1, [new("Bait", 1), new("Feathers", 1), new("Trout", 1)]);
        foreach (var noPreservation in new[] { false, true })
        {
            var request = new ProductionPlanRequest(new("Kit", 1), Inventory(("Snare", 2), ("Bait", 2)),
                [recipe.Wrapper], [recipe.Definition], [hunt, fish]) { NoPreservation = noPreservation };
            var plan = ProductionChainCalculator.Calculate(request).Expected;
            Equal<TimeSpan?>(TimeSpan.FromSeconds(49.5), Child(plan, "Feathers").TotalDuration);
            Equal<TimeSpan?>(TimeSpan.FromSeconds(2), Child(plan, "Trout").TotalDuration);
        }
    }

    private static readonly (string ClassId, string Name) FlatHuntingChance = ("MelvorBase:HuntingAction", "FlatTrappingSuccessChance");
    private static readonly (string ClassId, string Name) IncreasedHuntingChance = ("MelvorBase:HuntingAction", "IncreasedTrappingSuccessChance");

    private static void HuntingBasicTrapDefinitionsRestoreEstimates()
    {
        // The 0.11.7.0 Basic Small Bird Catcher and Basic Net definitions both have one unconditional flat +2 pp entry.
        foreach (var (animal, trap, hunt, count, seconds, traps) in new[]
        {
            ("GreentailBird", "BasicSmallBirdCatcher",
                ChickenHunt with { TrackingInterval = (6_000, 10_000) },
                2, 194, 5),
            ("ThornbackLizard", "BasicNet", ChickenHunt with
            {
                TrackingInterval = (5_940, 7_720), TrackingSteps = (4, 7),
                TrappingInterval = (8_000, 12_000), RawTrappingSuccessChance = 0.43
            }, 371, 37_004, 821)
        })
        {
            var (increment, reason) = HuntingFailureBonusResolver.Resolve([(FlatHuntingChance, 0.02, false)],
                FlatHuntingChance, IncreasedHuntingChance, increasedTotal: null, increasedSourceCount: 0);
            Equal<double?>(0.02, increment);
            Equal<string?>(null, reason);
            var activity = new GatheringActivitySnapshot(animal, "", true, null, null, null, null,
                hunt with { TrapItemId = trap, RawConsecutiveFailureBonus = increment })
                { Identity = new("Hunting", "Hunting", animal), IsObjectiveOnly = true };
            var estimate = ProductionChainCalculator.Calculate(new GatheringObjectiveTarget("Hunting", animal, count),
                activity, Inventory((trap, traps))).Expected;
            Equal<long?>((long)count, estimate.Gathering!.CyclesRequired);
            Equal((double)seconds, Math.Ceiling(estimate.TotalDuration!.Value.TotalSeconds));
            Equal<decimal?>(traps, Child(estimate, trap).RequiredQuantity);
        }
    }

    private static void HuntingFailureBonusSeparatesMissingAndUnrelatedModifiers()
    {
        // Black Spirit Box defines +3 pp trapping chance and -1 pp doubling per failure.
        var modifiers = new[]
        {
            (FlatHuntingChance, 0.03, false),
            (("MelvorBase:HuntingAction", "DoublingChance"), -0.01, false),
            (("Other:Action", FlatHuntingChance.Name), 0.10, true)
        };
        var (bonus, reason) = HuntingFailureBonusResolver.Resolve(modifiers, FlatHuntingChance, IncreasedHuntingChance, null, 0);
        Equal<double?>(0.03, bonus);
        Equal<string?>(null, reason);
        var unreadable = HuntingFailureBonusResolver.Resolve(modifiers, FlatHuntingChance, IncreasedHuntingChance, null, null);
        Equal<double?>(null, unreadable.Value);
        Equal("Increased trapping success chance and its modifier sources are unreadable.", unreadable.Reason);
        var conditional = HuntingFailureBonusResolver.Resolve([(FlatHuntingChance, 0.02, true)],
            FlatHuntingChance, IncreasedHuntingChance, 0, 1);
        Equal<double?>(null, conditional.Value);
        Equal("The selected trap has a conditional or scaled failure chance modifier.", conditional.Reason);
        Equal<double?>(0.03, HuntingFailureBonusResolver.Resolve(modifiers, FlatHuntingChance, IncreasedHuntingChance, 0.1, 1).Value);
        Equal<double?>(0, HuntingFailureBonusResolver.Resolve([], FlatHuntingChance, IncreasedHuntingChance, null, null).Value);
        Equal<double?>(0, HuntingFailureBonusResolver.ReadTotal(null, 0));
        Equal<double?>(null, HuntingFailureBonusResolver.ReadTotal(null, 1));
    }

    private static void HuntingNormalizesActiveFailureStreakForTheWholePlan()
    {
        var fresh = ChickenHunt with { RawTrappingSuccessChance = 0.45, RawConsecutiveFailureBonus = 0.02 };
        var activity = new GatheringActivitySnapshot("ThornbackLizard", "Spike", true, null, 1, null, null, fresh)
            { Identity = new("Hunting", "Hunting", "Thornback Lizard") };
        var target = new GatheringObjectiveTarget("Hunting", activity.ActivityId, 371);
        var inventory = Inventory(("Snare", 1_000));
        var baseline = ProductionChainCalculator.Calculate(target, activity, inventory).Expected;
        foreach (var (failures, activeChance, flatTotal) in new[]
        {
            (1, 0.47, (double?)0.07),
            (3, 0.51, (double?)0.11),
            (3, 0.51, (double?)null)
        })
        {
            var (chance, reason) = HuntingFailureBonusResolver.FreshChance(activeChance, 0.4, flatTotal, failures, 0.02);
            Equal<string?>(null, reason);
            Equal(0.45, Math.Round(chance!.Value, 10));
            var current = activity with { Cycle = fresh with { RawTrappingSuccessChance = chance } };
            var plan = ProductionChainCalculator.Calculate(target, current, inventory).Expected;
            Equal(baseline.TotalDuration, plan.TotalDuration);
            Equal(Child(baseline, "Snare").RequiredQuantity, Child(plan, "Snare").RequiredQuantity);
            var acquisition = CalculateWithGathering("Spike", 371, inventory, [current]).Expected;
            Equal(baseline.TotalDuration, acquisition.TotalDuration);
        }
    }

    private static void HuntingRebuildsCappedChanceFromUnclampedTotals()
    {
        // A fresh 85% chance gets a two-failure bonus of 20 pp. The native display caps at 100%.
        var capped = HuntingFailureBonusResolver.FreshChance(1, 0.4, 0.65, 2, 0.10);
        Equal<string?>(null, capped.Reason);
        Equal(0.85, Math.Round(capped.Value!.Value, 10));

        var missing = HuntingFailureBonusResolver.FreshChance(1, 0.4, null, 2, 0.10);
        Equal<double?>(null, missing.Value);
        Equal("The flat trapping success chance total is unreadable, so the capped chance cannot be reversed.", missing.Reason);
        var mismatch = HuntingFailureBonusResolver.FreshChance(0.47, 0.4, 0.05, 1, 0.02);
        Equal<double?>(null, mismatch.Value);
        Equal("Trapping success chance during the failure streak does not match its native modifier totals.", mismatch.Reason);
        Equal<double?>(1, HuntingFailureBonusResolver.FreshChance(1, 0.4, null, 1, 0).Value);
    }

    private static void HuntingSetupSelectionPrefersManualNativeThenBasic()
    {
        string[] traps = ["MelvorBase:FortifiedNet", "MelvorBase:BasicNet", "trapless"];
        Equal(2, HuntingSetupResolver.Select(traps, "trapless", traps[0]));
        Equal(0, HuntingSetupResolver.Select(traps, null, traps[0]));
        Equal(1, HuntingSetupResolver.Select(traps, null, null));
        Equal(1, HuntingSetupResolver.Select(traps, "missing", "MelvorBase:BasicSnare"));
        Equal(0, HuntingSetupResolver.Select(["MelvorBase:WeightedRockNet"], null, null));
        string[] butterfly = ["MelvorBase:ReinforcedButterflyKit", "MelvorBase:BasicButterflyKit", HuntingSetupResolver.TraplessChoice];
        Equal(2, HuntingSetupResolver.Select(butterfly, null, butterfly[0], nativeTrapless: true, traplessEligible: true));
        Equal(1, HuntingSetupResolver.Select(butterfly, butterfly[1], butterfly[0], nativeTrapless: true, traplessEligible: true));
        Equal(1, HuntingSetupResolver.Select(butterfly, null, butterfly[0], nativeTrapless: true, traplessEligible: false));
        Equal(1, HuntingSetupResolver.Select(butterfly[..2], null, butterfly[0], nativeTrapless: true, traplessEligible: true));
        Equal(0, HuntingSetupResolver.Select(butterfly, null, butterfly[0], nativeTrapless: false, traplessEligible: true));
    }

    private static void HuntingBasicTrapWorksWithoutNativeSelectionOrStock()
    {
        const string trap = "MelvorBase:BasicButterflyKit";
        var cycle = ChickenHunt with
        {
            TrapItemId = null, Limitation = "No compatible trap is selected and Trapless Hunting is disabled."
        };
        var basic = HuntingSetupResolver.Substitute(cycle, new(0.4, 0, 0, 0, 0.4, 0),
            new(null, false, 0, 0, 0), new(trap, false, 0, 0, 0.02));
        Equal<string?>(null, basic.Limitation);
        Equal<double?>(0.02, basic.RawConsecutiveFailureBonus);
        Equal(cycle.TrackingSteps, basic.TrackingSteps);
        Equal(cycle.TrappingInterval, basic.TrappingInterval);
        var activity = new GatheringActivitySnapshot("GreenButterfly", "", true, null, null, null, null, basic)
            { Identity = new("Hunting", "Hunting", "Green Butterfly"), IsObjectiveOnly = true };
        var target = new GatheringObjectiveTarget("Hunting", activity.ActivityId, 2);
        var bootstrap = ProductionChainCalculator.Calculate(target, activity, Inventory()).Expected;
        Equal(true, bootstrap.TotalDuration.HasValue);
        Equal<decimal?>(5, Child(bootstrap, trap).RequiredQuantity);
        Equal<decimal?>(5, Child(bootstrap, trap).ShortageQuantity);
    }

    private static void HuntingSetupSubstitutesBeforeClampingAndSupportsTrapless()
    {
        var cycle = ChickenHunt with { RawTrappingSuccessChance = 0.85, RawTrapPreservation = 0.50, JournalLevel = 9 };
        var native = new HuntingSetupResolver.Setup("FortifiedNet", false, 0.10, 0.40, 0.10);
        var nativeStats = new HuntingSetupResolver.NativeStats(0.4, 0.59, 0.15, 0.50, 1, 2);
        var alternate = HuntingSetupResolver.Substitute(cycle, nativeStats, native, new("ReinforcedNet", false, 0.05, 0.20, 0.05));
        Equal<string?>(null, alternate.Limitation);
        Equal(0.80, Math.Round(alternate.RawTrappingSuccessChance!.Value, 10));
        Equal(0.30, Math.Round(alternate.RawTrapPreservation!.Value, 10));
        Equal<double?>(0.05, alternate.RawConsecutiveFailureBonus);
        Equal(cycle.JournalLevel, alternate.JournalLevel);

        var trapless = HuntingSetupResolver.Substitute(cycle, nativeStats, native, new(null, true, 0.15, 0, 0));
        Equal<string?>(null, trapless.Limitation);
        Equal(0.90, Math.Round(trapless.RawTrappingSuccessChance!.Value, 10));
        Equal<double?>(0, trapless.RawConsecutiveFailureBonus);
        var activity = new GatheringActivitySnapshot("Thornback", "", true, null, null, null, null, trapless)
            { Identity = new("Hunting", "Hunting", "Thornback Lizard"), IsObjectiveOnly = true };
        var plan = ProductionChainCalculator.Calculate(new GatheringObjectiveTarget("Hunting", activity.ActivityId, 2),
            activity, Inventory()).Expected;
        Equal(true, plan.TotalDuration.HasValue);
        Equal(0, plan.Ingredients!.Count);
    }

    private static void HuntingSetupPreservesAnimalFamilyInBothDirections()
    {
        const string family = "ButterflyKit";
        const string item = "BasicButterflyKit";
        var nativeTrapless = new HuntingSetupResolver.Setup(null, true, 0.15, 0, 0);
        var nativeKit = new HuntingSetupResolver.Setup(item, false, 0, 0, 0.02);
        var timing = ChickenHunt with { TrackingInterval = (4_000, 5_400), TrappingInterval = (8_000, 12_000) };
        Equal<string?>(null, HuntingSetupResolver.UnverifiedScope(family, null, family, null, item));
        Equal<string?>(null, HuntingSetupResolver.UnverifiedScope(family, null, family, item, null));
        Equal<string?>(null, HuntingSetupResolver.UnverifiedScope(family, item, family, item, item));
        Equal(true, HuntingSetupResolver.UnverifiedScope(family, item, family, item, null)!.Contains(item));
        Equal(true, HuntingSetupResolver.UnverifiedScope(family, item, family, null, item)!.Contains(item));
        Equal(true, HuntingSetupResolver.UnverifiedScope("Net", null, family, null, item)!.Contains("Net"));
        Equal(true, HuntingSetupResolver.UnverifiedScope(family, null, null, null, item)!.Contains(family));

        var kit = HuntingSetupResolver.Substitute(timing with
        {
            TraplessEnabled = true, TrapItemId = null, RawTrappingSuccessChance = 0.55
        }, new(0.4, 0.15, 0, 0, 0.55, 0), nativeTrapless, nativeKit);
        Equal<string?>(null, kit.Limitation);
        Equal<double?>(0.4, kit.RawTrappingSuccessChance);
        Equal<double?>(0.02, kit.RawConsecutiveFailureBonus);
        var trapless = HuntingSetupResolver.Substitute(kit, new(0.4, 0.02, 0, 0, 0.42, 1), nativeKit, nativeTrapless);
        Equal<string?>(null, trapless.Limitation);
        Equal<double?>(0.55, trapless.RawTrappingSuccessChance);
        Equal<double?>(0, trapless.RawConsecutiveFailureBonus);
        Equal(timing.TrackingInterval, kit.TrackingInterval);
        Equal(timing.TrackingInterval, trapless.TrackingInterval);
        Equal(timing.TrappingInterval, trapless.TrappingInterval);
    }

    private static void HuntingSetupRejectsNativeStatMismatches()
    {
        var native = new HuntingSetupResolver.Setup("BasicNet", false, 0, 0, 0.02);
        var desired = new HuntingSetupResolver.Setup("ReinforcedNet", false, 0.05, 0.20, 0.05);
        var stats = new HuntingSetupResolver.NativeStats(0.4, 0.07, 0, 0, 0.48, 1);
        var cycle = ChickenHunt with { RawTrappingSuccessChance = 0.45 };
        Equal("Reconstructed Hunting statistics do not match the native setup.",
            HuntingSetupResolver.Substitute(cycle, stats, native, desired).Limitation);
        Equal("Native flat or increased trapping chance totals are unreadable.",
            HuntingSetupResolver.Substitute(cycle, stats with { FlatChance = null }, native, desired).Limitation);
        Equal("Native trap preservation is missing or outside the supported range.",
            HuntingSetupResolver.Substitute(cycle, stats with { Preservation = null }, native, desired).Limitation);
    }

    private static void HuntingShowsAcquisitionPrerequisitesOnlyForMissingTraps()
    {
        const string trap = "MelvorBase:FortifiedNet";
        var crafting = new RecipeRequirement("Crafting Level 84", IsOr: false, IsMet: false, SkillId: "MelvorBase:Crafting");
        var acquisition = HuntingTrapAcquisition.FromRoutes([(false, []), (false, [crafting])]);
        var activity = new GatheringActivitySnapshot("Thornback", "", true, null, null, null, null,
            ChickenHunt with { TrapItemId = trap, RawTrappingSuccessChance = 0.5 })
        {
            Identity = new("Hunting", "Hunting", "Thornback Lizard"),
            TrapAcquisition = acquisition
        };
        var target = new GatheringObjectiveTarget("Hunting", activity.ActivityId, 1);
        ProductionChainNode Plan(int stock, HuntingTrapAcquisition? route) =>
            ProductionChainCalculator.Calculate(target, activity with { TrapAcquisition = route }, Inventory((trap, stock))).Expected;

        var shortPlan = Plan(1, acquisition);
        var shortTraps = Child(shortPlan, trap);
        Equal(false, shortPlan.IsLocked);
        Equal(false, shortTraps.IsLocked);
        Equal(true, shortTraps.IsAcquisitionBlocked);
        Equal(crafting, shortTraps.Prerequisites.Single());
        Equal<decimal?>(1, shortTraps.InventoryUsed);
        Equal<decimal?>(1, shortTraps.ShortageQuantity);
        var stocked = Plan(2, acquisition);
        Equal(shortPlan.TotalDuration, stocked.TotalDuration);
        Equal(false, Child(stocked, trap).IsAcquisitionBlocked);
        Equal(0, Child(stocked, trap).Prerequisites.Count);

        var open = HuntingTrapAcquisition.FromRoutes([(false, [crafting]), (true, [])]);
        Equal<HuntingTrapAcquisition?>(null, open);
        Equal(false, Child(Plan(0, open), trap).IsAcquisitionBlocked);
        var unknown = Child(Plan(0, HuntingTrapAcquisition.FromRoutes([])), trap);
        Equal(true, unknown.IsAcquisitionBlocked);
        Equal(0, unknown.Prerequisites.Count);

        var inventory = Inventory();
        Equal(false, ProductionChainCalculator.CaptureInputs(target, activity, inventory).SequenceEqual(
            ProductionChainCalculator.CaptureInputs(target, activity with { TrapAcquisition = open }, inventory)));
        Equal(true, ProductionChainCalculator.CaptureInputs(target, activity, inventory).SequenceEqual(
            ProductionChainCalculator.CaptureInputs(target, activity with { TrapAcquisition = new([crafting]) }, inventory)));
    }

    private static void HuntingPreservationRespectsStartingSupplyAndNoPreservation()
    {
        var activity = new GatheringActivitySnapshot("Chicken", "Feathers", true, null, 1, null, null,
            ChickenHunt with { RawTrapPreservation = 1 });
        var recipe = Recipe("Pillow", "Pillow", 1, [new("Feathers", 1), new("Snare", 1)]);
        ProductionChainNode Plan(int stock, bool noPreservation) => ProductionChainCalculator.Calculate(
            new ProductionPlanRequest(new("Pillow", 1), Inventory(("Snare", stock)),
                [recipe.Wrapper], [recipe.Definition], [activity]) { NoPreservation = noPreservation }).Expected;

        var preserved = Plan(1, false);
        Equal<long?>(1, Child(preserved, "Feathers").Gathering!.CyclesRequired);
        Equal<decimal?>(1, Child(preserved, "Snare").InventoryUsed);
        Equal<TimeSpan?>(null, Child(Plan(0, false), "Feathers").TotalDuration);
        Equal<TimeSpan?>(null, Child(Plan(1, true), "Feathers").TotalDuration);
        Equal<long?>(1, Child(Plan(3, true), "Feathers").Gathering!.CyclesRequired);
    }
    private static void HuntingLeavesUnresolvedInputsUntimed()
    {
        var chicken = new GatheringActivitySnapshot("WildChicken", "Feathers", true, null, 15, null, null, ChickenHunt);
        ProductionChainEstimates Estimate(HuntingCycle cycle) =>
            CalculateWithGathering("Feathers", 15, Inventory(("Snare", 3)), [chicken with { Cycle = cycle }]);

        var noStepRange = Estimate(ChickenHunt with { TrackingSteps = null }).Expected;
        Equal<TimeSpan?>(null, noStepRange.TotalDuration);
        Equal("The effective tracking step range is missing or invalid.", noStepRange.DataGaps.Single().Reason);
        var noReattemptChance = Estimate(ChickenHunt with { RawTrappingReattemptChance = null }).Expected;
        Equal("Effective trapping reattempt chance is missing or invalid.", noReattemptChance.DataGaps.Single().Reason);
        Equal<TimeSpan?>(null, Estimate(ChickenHunt with { Limitation = "Baited hunting is unavailable." }).Expected.TotalDuration);
        Equal<TimeSpan?>(null, Estimate(ChickenHunt with { RawSurveyInterval = null }).Expected.TotalDuration);
        Equal<TimeSpan?>(null, Estimate(ChickenHunt with { RawSurveySuccessChance = null }).Expected.TotalDuration);
        Equal<TimeSpan?>(null, Estimate(ChickenHunt with { RawTrappingSuccessChance = 0 }).Expected.TotalDuration);

        var guaranteed = Estimate(ChickenHunt with
        {
            RawSurveySuccessChance = 1, RawTrappingSuccessChance = 1, TrapItemId = null, TraplessEnabled = true
        });
        Equal<TimeSpan?>(TimeSpan.FromSeconds(35.5), guaranteed.Expected.TotalDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(51), guaranteed.Conservative.TotalDuration);
    }

    private static void HuntingSharesFiniteTrapsAcrossBranchesAndRefreshesWithStock()
    {
        var hunt = ChickenHunt with { RawTrappingSuccessChance = 0.6 };
        var chicken = new GatheringActivitySnapshot("WildChicken", "Feathers", true, null, 15, null, null, hunt);
        var meat = chicken with { ItemId = "RawChicken", EffectiveYield = 9 };
        var recipe = Recipe("Meal", "Meal", 1, [new("Feathers", 15), new("RawChicken", 9), new("Snare", 1)]);
        ProductionPlanRequest Request(int traps) => new(new("Meal", 1), Inventory(("Snare", traps)),
            [recipe.Wrapper], [recipe.Definition], [chicken, meat]);

        var planned = ProductionChainCalculator.Calculate(Request(4)).Expected;
        Equal<long?>(1, Child(planned, "Feathers").Gathering!.CyclesRequired);
        Equal<long?>(1, Child(planned, "RawChicken").Gathering!.CyclesRequired);
        Equal<decimal?>(0, Child(planned, "Snare").InventoryUsed);
        Equal<decimal?>(1, Child(ProductionChainCalculator.Calculate(Request(5)).Expected, "Snare").InventoryUsed);

        var shortOnTraps = ProductionChainCalculator.Calculate(Request(3)).Expected;
        Equal<long?>(1, Child(shortOnTraps, "Feathers").Gathering!.CyclesRequired);
        Equal<TimeSpan?>(null, Child(shortOnTraps, "RawChicken").TotalDuration);

        ProductionPlanRequest Direct(int traps) => new(new("Feathers", 45), Inventory(("Snare", traps)), [], [], [chicken]);
        Equal<long?>(3, ProductionChainCalculator.Calculate(Direct(5)).Expected.Gathering!.CyclesRequired);
        Equal(false, ProductionChainCalculator.CaptureInputs(Direct(4))
            .SequenceEqual(ProductionChainCalculator.CaptureInputs(Direct(5))));
    }

    private static void FishingWeightsYieldAndUsesTheEffectiveIntervalRange()
    {
        var cycle = new FishingCycle(new(1_200, 2_800, 0.5, 0.25, RawJunkRerollChance: 0), [new("Trout", 1, 2, 4), new("Perch", 3, 1, 1)]);
        var result = CalculateWithGathering("Meal", 1, Inventory(),
            [new("FishingSpot", "Trout", true, null, null, null, 0.25, cycle)],
            Recipe("MealRecipe", "Meal", 1, [new("Trout", 2)]));

        var trout = Child(result.Expected, "Trout");
        Equal(new GatheringActivityEstimate("FishingSpot", 8), trout.Gathering);
        Equal<decimal?>(2m, trout.Outputs!.Single().Quantity);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(16), result.Expected.PreparationDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(17), result.Expected.TotalDuration);
        Equal<long?>(null, Child(result.Conservative, "Trout").Gathering!.CyclesRequired);
        Equal<TimeSpan?>(null, result.Conservative.TotalDuration);
    }

    private static void GuaranteedFishingUsesMinimumYieldAndMaximumInterval()
    {
        var cycle = new FishingCycle(new(1_000, 3_000, 1, 0), [new("Trout", 1, 1, 3), new("Trout", 1, 2, 2)]);
        var result = CalculateWithGathering("Trout", 5, Inventory(),
            [new("FishingSpot", "Trout", true, null, null, null, 0, cycle)]);

        Equal(new GatheringActivityEstimate("FishingSpot", 3), result.Expected.Gathering);
        Equal<decimal?>(5, result.Expected.Outputs!.Single().Quantity);
        Equal<TimeSpan?>(TimeSpan.FromTicks(56_219_136), result.Expected.TotalDuration);
        Equal(new GatheringActivityEstimate("FishingSpot", 5), result.Conservative.Gathering);
        Equal<decimal?>(5, result.Conservative.Outputs!.Single().Quantity);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(15), result.Conservative.TotalDuration);
    }

    private static void FishingPriorityRetriesNonPriorityOutcomesOnce()
    {
        var cycle = new FishingCycle(new(1_000, 1_000, 0.8, 0, 0.2, 1),
            [new("Trout", 1, 1, 1), new("Perch", 1, 1, 1)]) { PriorityItemId = "Trout" };
        var trout = new GatheringActivitySnapshot("Spot", "Trout", true, null, null, null, null, cycle);
        var priority = CalculateWithGathering("Trout", 1, Inventory(), [trout]).Expected;
        Equal<long?>(2, priority.Gathering!.CyclesRequired);
        Equal<decimal?>(1m, priority.Outputs!.Single().Quantity);
        Equal<TimeSpan?>(TimeSpan.FromTicks(14_285_715), priority.TotalDuration);

        var other = CalculateWithGathering("Perch", 1, Inventory(), [trout with { ItemId = "Perch" }]).Expected;
        Equal<long?>(4, other.Gathering!.CyclesRequired);
        Equal<decimal?>(1m, other.Outputs!.Single().Quantity);

        var singleSpecies = cycle with { Rates = new(1_000, 1_000, 0.5, 0, 0.5, 0), Catches = [new("Trout", 1, 1, 1)] };
        var single = CalculateWithGathering("Trout", 3, Inventory(), [trout with { Cycle = singleSpecies }]);
        Equal<long?>(4, single.Expected.Gathering!.CyclesRequired);
        Equal<decimal?>(3m, single.Expected.Outputs!.Single().Quantity);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(4), single.Expected.TotalDuration);
        Equal<long?>(null, single.Conservative.Gathering!.CyclesRequired);
    }

    private static void FishingJunkRerollSelectsFishDirectly()
    {
        var rates = new FishingRates(1_000, 1_000, 0.5, 0, 0.5, 0.5);
        var cycle = new FishingCycle(rates, [new("Trout", 1, 1, 1)]);
        var activity = new GatheringActivitySnapshot("Spot", "Trout", true, null, null, null, null, cycle);

        ProductionChainNode Estimate(FishingRates effectiveRates) =>
            CalculateWithGathering("Trout", 1, Inventory(), [activity with { Cycle = cycle with { Rates = effectiveRates } }]).Expected;

        var reroll = Estimate(rates);
        Equal<long?>(2, reroll.Gathering!.CyclesRequired);
        Equal<decimal?>(1m, reroll.Outputs!.Single().Quantity);
        Equal<TimeSpan?>(TimeSpan.FromTicks(13_333_334), reroll.TotalDuration);
        Equal<decimal?>(1m, Estimate(rates with { RawJunkChance = null, RawJunkRerollChance = 0 }).Outputs!.Single().Quantity);
        Equal<decimal?>(1m, Estimate(rates with { RawJunkChance = 0, RawJunkRerollChance = null }).Outputs!.Single().Quantity);
        Equal<long?>(null, Estimate(rates with { RawJunkRerollChance = null }).Gathering!.CyclesRequired);
        Equal<long?>(null, Estimate(rates with { RawJunkChance = null }).Gathering!.CyclesRequired);
    }

    private static void FishingGoldValuesTheFinalDrawAndOrderedSpecials()
    {
        var rates = new FishingRates(1_000, 1_000, 0.8, 1, 0.2, 0.2)
        {
            RawJunkConversion = 0,
            RawSecondSpecialChance = 0.2,
            SpecialRewards =
            [
                new("Common", GatheringRewardCadence.OnCompletion, 2, 1, 5),
                new("Rare", GatheringRewardCadence.OnCompletion, 1, 0.25, 50)
            ]
        };
        var cycle = new FishingCycle(rates, [new("A", 1, 2, 4, 10), new("B", 3, 1, 1, 20)])
            { PriorityItemId = "A", JunkSellValueGp = 5 };
        var spot = new GatheringActivitySnapshot("Spot", "", true, null, null, null, null, cycle)
            { Identity = new("Fishing", "Fishing", "Spot"), IsObjectiveOnly = true };
        ProductionChainNode Plan(int target, FishingCycle forecast) => ProductionChainCalculator.Calculate(
            new GatheringObjectiveTarget("Fishing", "Spot", target) { CountGoldValue = true },
            spot with { Cycle = forecast }, Inventory(("A", 100), ("B", 100))).Expected;

        // Priority retains .20 A and sends .80 into an ordinary draw with .84 fish probability.
        Equal<long?>(1, Plan(91, cycle).Gathering!.CyclesRequired);
        Equal<long?>(2, Plan(92, cycle).Gathering!.CyclesRequired);
        Equal<long?>(1, Plan(87, cycle with { PriorityItemId = null }).Gathering!.CyclesRequired);
        Equal<long?>(2, Plan(88, cycle with { PriorityItemId = null }).Gathering!.CyclesRequired);
        var converted = cycle with { Rates = rates with { RawJunkConversion = 13.8 } };
        Equal<long?>(1, Plan(107, converted).Gathering!.CyclesRequired);
        Equal<long?>(2, Plan(108, converted).Gathering!.CyclesRequired);
        Equal<long?>(1, Plan(107, converted with { Rates = rates with { RawJunkConversion = 13.9 } }).Gathering!.CyclesRequired);
    }

    private static GatheringActivitySnapshot FishingOptimizationSpot(string id, double interval, params FishingSupplyOption[] options)
    {
        var ordinary = new FishingRates(interval, interval, 1, 0, 0, 0)
            { SpecialRewards = [], RawSecondSpecialChance = 0, RawJunkConversion = 0 };
        return new(id, "Fish", true, null, null, null, null, new FishingCycle(ordinary, [new("Fish", 1, 1, 1, 1)])
        {
            Optimization = new(ordinary, options, 1, 0, 0, 0, 0, [], interval, 0, 0, interval, 0, 0)
        });
    }

    private static void FishingOptimizerRanksOwnedAndTimedPartialSupplies()
    {
        var potion = ProductionChainCalculator.FishingPotionIds[4];
        var bait = "GiantBait";
        var options = ProductionChainCalculator.FishingPotionIds.Select(id =>
        {
            var effect = ProductionChainCalculator.FishingPotionEffect(id);
            return new FishingSupplyOption(id, true, 0, 0, effect.Doubling, effect.Special, effect.Minimum);
        }).Append(new(bait, false, 0, 0, Doubling: .08)).ToArray();
        var spot = FishingOptimizationSpot("Spot", 10_000, options);
        ProductionChainCalculator.FishingRewardRoute Forecast(ProductionPlanRequest request, string? manual = null) =>
            ProductionChainCalculator.OptimizeFishingReward(request, [spot], 100, true, "Spot", manual)!;
        var baseline = Forecast(new(new("Fish", 1), Inventory(), [], []));
        Equal<TimeSpan?>(TimeSpan.FromSeconds(1000), baseline.Plan.TotalDuration);
        var owned = Forecast(new(new("Fish", 1), Inventory(options.Select(option => (option.ItemId, 1000)).ToArray()), [], []));
        Equal(potion, owned.Loadout!.PotionId);
        Equal(bait, owned.Loadout.BaitId);
        Equal(true, owned.Plan.TotalDuration < baseline.Plan.TotalDuration);
        Equal(2, owned.Plan.Ingredients!.Count);
        var manualNone = Forecast(new(new("Fish", 1), Inventory((potion, 1000), (bait, 1000)), [], []), "");
        Equal<string?>(null, manualNone.Loadout!.BaitId);
        Equal(true, owned.Plan.TotalDuration < manualNone.Plan.TotalDuration);

        ProductionChainCalculator.FishingRewardRoute Brew(int interval, int lot, int stock)
        {
            var brew = Recipe("Brew", potion, lot, [new("Herb", 1)], interval: interval);
            return Forecast(new(new("Fish", 1), Inventory(("Herb", stock)), [brew.Wrapper], [brew.Definition]));
        }
        var cheap = Brew(10, 1000, 1);
        Equal(true, cheap.Plan.TotalDuration < baseline.Plan.TotalDuration);
        Equal(true, Child(cheap.Plan, potion).ShortageQuantity > 0);
        Equal(baseline.Plan.TotalDuration, Brew(1_000_000, 1000, 1).Plan.TotalDuration);
        var partial = Brew(10, 1, 30);
        Equal(true, partial.Plan.TotalDuration < baseline.Plan.TotalDuration);
        Equal(true, Child(partial.Plan, potion).RequiredQuantity <= 30);

        var potionRecipe = Recipe("Potion", potion, 1000, [new("Shared", 1)], interval: 10);
        var baitRecipe = Recipe("Bait", bait, 1000, [new("Shared", 1)], interval: 10);
        var shared = Forecast(new(new("Fish", 1), Inventory(("Shared", 1)), [potionRecipe.Wrapper, baitRecipe.Wrapper],
            [potionRecipe.Definition, baitRecipe.Definition]));
        Equal(true, shared.Plan.TotalDuration < baseline.Plan.TotalDuration);
        Equal(1, shared.Plan.Ingredients!.Count);

        var basic = new FishingSupplyOption("BasicBait", false, 0, 0, FlatFish: .03);
        var chanceSpot = FishingOptimizationSpot("Chance", 1000, options[4], basic);
        var chanceCycle = (FishingCycle)chanceSpot.Cycle!;
        var chanceRate = chanceCycle.Rates with { RawFishChance = .5, RawJunkChance = .5 };
        chanceSpot = chanceSpot with { Cycle = chanceCycle with { Rates = chanceRate,
            Optimization = chanceCycle.Optimization! with { Ordinary = chanceRate, BaseFish = .5 } } };
        var catchRequest = new ProductionPlanRequest(new("Fish", 1), Inventory((potion, 1000), (basic.ItemId, 1000)), [], []);
        var catches = ProductionChainCalculator.OptimizeFishingReward(catchRequest, [chanceSpot], 100, false, "Chance", basic.ItemId)!;
        var noBait = ProductionChainCalculator.OptimizeFishingReward(catchRequest, [chanceSpot], 100, false, "Chance", "")!;
        Equal(basic.ItemId, catches.Loadout!.BaitId);
        Equal<string?>(null, noBait.Loadout!.BaitId);
        Equal(true, catches.Plan.TotalDuration < noBait.Plan.TotalDuration);
    }

    private static void FishingOptimizerConsidersIntermediateBankFundedRockyShoresBait()
    {
        const string bait = "MelvorBase:BasicBait";
        const string shrimp = "MelvorBase:RawShrimp";
        const string sardine = "MelvorBase:RawSardine";
        const string lobster = "MelvorBase:RawLobster";
        const string rocky = "MelvorBase:RockyShores";
        var ordinary = new FishingRates(5580, 14879, .92, .27, .08, .2)
        {
            SpecialRewards = [], RawSecondSpecialChance = .2, RawJunkConversion = 0
        };
        var option = new FishingSupplyOption(bait, false, 0, .16, FlatFish: .03);
        var profile = new FishingOptimizationProfile(ordinary, [option], .9, .02, 0, 0, .55,
            [], 6000, 0, -.07, 22000, -6000, -.07);
        var baited = profile.Rates(null, option);
        var cycle = new FishingCycle(baited, [new(sardine, 4, 1, 1, 13), new(lobster, 5, 1, 1, 80)])
        {
            Bait = new(bait, 1916, 1, ordinary, .16), Optimization = profile
        };
        var activity = new GatheringActivitySnapshot(rocky, "", true, null, null, null, null, cycle)
            { Identity = new("MelvorBase:Fishing", "Fishing", "Rocky Shores") };
        var recipe = Recipe(bait, bait, 12, [new(shrimp, 1), new(sardine, 1)], interval: 3000, doubling: .05, preservation: .11);
        var definition = recipe.Definition with { IsCookingRecipe = true, Products = [new(bait, 8, 1)] };
        var wrapper = recipe.Wrapper with
        {
            EntityId = "MelvorBase:Cooking", Stats = recipe.Wrapper.Stats! with { Cooking = new(1, .5) }
        };
        var request = new ProductionPlanRequest(new(bait, 1), Inventory((bait, 1916), (shrimp, 214), (sardine, 1642)),
            [wrapper], [definition]) { Model = CalculationModel.Expected };
        var unassisted = ProductionChainCalculator.OptimizeFishingReward(request, [activity], 4500, false, rocky)!;
        var ownedDuration = TimeSpan.FromSeconds(48_582.2574477);
        var supply = Child(unassisted.Plan, bait);
        Equal(true, supply.RequiredQuantity > 1916 && supply.RequiredQuantity < 4484);
        Equal(true, supply.ShortageQuantity > 0);
        Equal(true, unassisted.Plan.PreparationDuration > TimeSpan.Zero);
        Equal(true, unassisted.Plan.TotalDuration < ownedDuration);
        Equal(true, supply.Ingredients!.All(material => material.ShortageQuantity == 0));

        var prioritized = ProductionChainCalculator.OptimizeFishingReward(request,
            [activity with { Cycle = cycle with { PriorityItemId = lobster } }], 4500, false, rocky)!;
        Equal<decimal?>(1916, Child(prioritized.Plan, bait).RequiredQuantity);
        Equal<TimeSpan?>(TimeSpan.Zero, prioritized.Plan.PreparationDuration);
        Equal<long?>(4617, prioritized.Plan.Gathering!.CyclesRequired);
        Equal(true, Math.Abs(prioritized.Plan.TotalDuration!.Value.TotalSeconds - 47_221.0356143) < .01);
    }

    private static void FishingOptimizerCreditsPreparationXpAndUnlocks()
    {
        var potion = ProductionChainCalculator.FishingPotionIds[4];
        var option = new FishingSupplyOption(potion, true, 0, 0, .10, MinimumInterval: -.08);
        var spot = FishingOptimizationSpot("Spot", 10_000, option);
        var brew = Recipe("Brew", potion, 1000, [new("IngredientFish", 1)]);
        var source = new GatheringActivitySnapshot("Gather", "IngredientFish", true, null, null, null, null,
            new FishingCycle(new(1000, 1000, .8, 0, .2, 0), [new("IngredientFish", 1, 1, 1)]) { XpPerCast = 80 });
        var request = new ProductionPlanRequest(new("Fish", 1), Inventory(), [brew.Wrapper], [brew.Definition], [source])
            { Model = CalculationModel.Expected };
        var result = ProductionChainCalculator.OptimizeFishingLevel(request,
            [new(spot, 0, 10, new(10_000))], 0, 100, 1000, "Spot")!;
        Equal(TimeSpan.FromMilliseconds(2250), result.Duration);
        Equal(0L, result.Steps.Single().Actions);
        Equal(100d, result.Steps.Single().EndXp);
        Equal(potion, result.Supplies!.Single().Id);

        var unlocked = FishingOptimizationSpot("Unlocked", 2000, option);
        var projected = ProductionChainCalculator.OptimizeFishingLevel(request,
            [new(spot, 0, 10, new(10_000)), new(unlocked, 100, 20, new(2000))], 0, 120, 1000)!;
        Equal("Unlocked", projected.Steps.Single().ActivityId);
        Equal(100d, projected.Steps.Single().StartXp);
        Equal(TimeSpan.FromMilliseconds(4170), projected.Duration);
    }

    private static void FishingFinitePotionAndBaitDepleteIndependently()
    {
        var ordinary = new FishingRates(2_000, 2_000, 1, 0, 0, 0)
            { SpecialRewards = [], RawSecondSpecialChance = 0 };
        var potionOnly = ordinary with { RawMinimumInterval = 1_000, RawMaximumInterval = 1_000 };
        var baitOnly = ordinary with { RawDoubling = 1 };
        var both = potionOnly with { RawDoubling = 1 };
        var cycle = new FishingCycle(both, [new("Fish", 1, 1, 1, 3)])
        {
            Bait = new("Bait", 2, 1, potionOnly, 0),
            Potion = new("Potion", 1, 0, baitOnly, ordinary)
        };
        var spot = new GatheringActivitySnapshot("Spot", "Fish", true, null, null, null, null, cycle);
        var expected = GatheringCalculator.Calculate(spot, 5, false);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(5), expected.Duration);
        Equal<long?>(3, expected.Cycles);
        Equal(2L, expected.BaitRequired);
        Equal(1L, expected.FishingDosesUsed);
        var preserved = cycle with { Potion = cycle.Potion! with { Preservation = 0.5 } };
        Equal<TimeSpan?>(TimeSpan.FromSeconds(4),
            GatheringCalculator.Calculate(spot with { Cycle = preserved }, 5, false).Duration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(5),
            GatheringCalculator.Calculate(spot with { Cycle = preserved }, 5, false, noPreservation: true).Duration);
        var other = cycle with { Bait = cycle.Bait! with { Stock = 1 }, Potion = cycle.Potion! with { Equipped = 2 } };
        Equal<TimeSpan?>(TimeSpan.FromSeconds(6),
            GatheringCalculator.Calculate(spot with { Cycle = other }, 5, false).Duration);

        // Junk still spends the last dose; a guaranteed special award uses the active rates.
        var junk = both with { RawFishChance = 0, RawJunkChance = 1, RawJunkConversion = 0,
            SpecialRewards = [new("Special", GatheringRewardCadence.OnCompletion, 1, 1, 10)] };
        var junkCycle = cycle with { Rates = junk, JunkSellValueGp = 0 };
        var gold = GatheringCalculator.Calculate(spot with { Cycle = junkCycle }, 10, false, countGoldValue: true);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(1), gold.Duration);
        Equal(1L, gold.FishingDosesUsed);
        Equal(1L, gold.BaitRequired);

        Equal<double?>(0.825, Math.Round(FishingBaitRates.ChangeFishChance(0.5, 0.1, 0.5, 0.9, -0.05)!.Value, 3));
        Equal<double?>(0.7, Math.Round(FishingBaitRates.ChangeSpecialChance(0.5, 0.1, 0.5, 0.85, -0.3)!.Value, 3));
    }

    private static void FishingLevelSwitchesAtDepletion()
    {
        var fast = new ProgressionMethod<ProductionChainCalculator.FishingLevelStats>(
            "Fast", 0, new(10, new(1000) { Potion = new("Potion", 4, 0, 2000) }));
        var steady = new ProgressionMethod<ProductionChainCalculator.FishingLevelStats>(
            "Steady", 0, new(10, new(1500)));
        var route = ProductionChainCalculator.ForecastFishingLevel([fast, steady], Inventory(), 0, 100, 100)!;
        Equal(TimeSpan.FromSeconds(13), route.Duration);
        Equal(true, route.Steps.SequenceEqual([new("Fast", 4, 0, 40), new("Steady", 6, 40, 100)]));
        Equal(4L, route.FiniteSpent!["Potion"]);
    }

    private static void FishingLevelPotionExpiresBeforeNextCast()
    {
        var start = new ProgressionMethod<ProductionChainCalculator.FishingLevelStats>("Start", 0,
            new(3, new(500, "Bait", 500) { Potion = new("Potion", 2, 0, 1_000) }));
        var next = new ProgressionMethod<ProductionChainCalculator.FishingLevelStats>("Next", 3,
            new(5, new(400, "Bait", 400) { Potion = new("Potion", 2, 0, 800) }));
        var route = ProductionChainCalculator.ForecastFishingLevel([start, next], Inventory(("Bait", 3)), 0, 13, 20)!;
        Equal(TimeSpan.FromMilliseconds(1700), route.Duration);
        Equal(3L, route.BaitUsed["Bait"]);
        Equal(true, route.Steps.Select(step => step.ActivityId).SequenceEqual(["Start", "Next"]));
    }

    private static void FishingGoldUsesFiniteBaitAndRefreshesBothRewardTables()
    {
        var unbaited = new FishingRates(2_000, 2_000, 1, 0, 0, 0)
        {
            RawSecondSpecialChance = 0,
            SpecialRewards = [new("Special", GatheringRewardCadence.OnCompletion, 1, 1, 2)]
        };
        var baited = unbaited with { RawDoubling = 1, RawMinimumInterval = 3_000, RawMaximumInterval = 3_000 };
        var cycle = new FishingCycle(baited, [new("Fish", 1, 1, 1, 3)]) { Bait = new("Bait", 1, 1, unbaited) };
        var spot = new GatheringActivitySnapshot("Spot", "", true, null, null, null, null, cycle)
            { Identity = new("Fishing", "Fishing", "Spot"), IsObjectiveOnly = true };
        var target = new GatheringObjectiveTarget("Fishing", "Spot", 15) { CountGoldValue = true };
        var plan = ProductionChainCalculator.Calculate(target, spot, Inventory()).Expected;
        Equal<long?>(2, plan.Gathering!.CyclesRequired); // 10 GP on the final bait, then 5 GP without bait.
        Equal<TimeSpan?>(TimeSpan.FromSeconds(5), plan.TotalDuration);
        Equal<decimal?>(1, Child(plan, "Bait").RequiredQuantity);
        var copy = unbaited with { SpecialRewards = unbaited.SpecialRewards!.ToArray() };
        var copied = spot with { Cycle = cycle with { Bait = cycle.Bait! with { UnbaitedRates = copy } } };
        var changed = spot with { Cycle = cycle with { Bait = cycle.Bait! with { UnbaitedRates = unbaited with { SpecialRewards = [] } } } };
        var inputs = ProductionChainCalculator.CaptureInputs(target, spot, Inventory());
        Equal(true, inputs.SequenceEqual(ProductionChainCalculator.CaptureInputs(target, copied, Inventory())));
        Equal(false, inputs.SequenceEqual(ProductionChainCalculator.CaptureInputs(target, changed, Inventory())));
    }

    private static void FishingGoldRecommendationComparesTheCompleteFiniteBaitTrip()
    {
        var plain = new FishingRates(1_000, 1_000, 1, 0, 0, 0) { RawSecondSpecialChance = 0, SpecialRewards = [] };
        var finite = Spot("Finite", plain with { RawDoubling = 1 },
            new("Bait", 1, 1, plain with { RawMinimumInterval = 5_000, RawMaximumInterval = 5_000 }));
        var steady = Spot("Steady", plain with { RawMinimumInterval = 2_000, RawMaximumInterval = 2_000 });
        var other = steady with { ActivityId = "Exact tie" };
        var instant = Spot("Instant", plain with { RawMinimumInterval = 1, RawMaximumInterval = 1 });
        var untimed = Spot("Unverified", plain, new("Bait", 1, 1, null));
        GatheringActivitySnapshot[] candidates = [instant with { IsAvailable = false }, instant with { IsQuestOnly = true },
            untimed, finite, steady, other];

        Equal(finite, ProductionChainCalculator.RecommendFishingGold(candidates, 20));
        Equal(steady, ProductionChainCalculator.RecommendFishingGold(candidates, 100));
        Equal<GatheringActivitySnapshot?>(null, ProductionChainCalculator.RecommendFishingGold([untimed], 100));
        var noBait = finite with { Cycle = new FishingCycle(plain with
            { RawMinimumInterval = 5_000, RawMaximumInterval = 5_000 }, [new("Fish", 1, 1, 1, 10)]) };
        Equal(steady, ProductionChainCalculator.RecommendFishingGold([noBait, steady], 20));

        static GatheringActivitySnapshot Spot(string id, FishingRates rates, FishingBaitSupply? bait = null) =>
            new(id, "", true, null, null, null, null, new FishingCycle(rates, [new("Fish", 1, 1, 1, 10)]) { Bait = bait })
            { Identity = new("Fishing", "Fishing", id), IsObjectiveOnly = true, HasLiveWrapper = true };
    }

    private static void FishingBaitReconstructionChecksNativeChanceWithClamps()
    {
        Equal<double?>(0.8, FishingBaitRates.ChangeChance(0.8, 0.03, 0, 0.83, -0.03, 0));
        Equal<double?>(0.99, FishingBaitRates.ChangeChance(0.99, 0.03, 0, 1, -0.03, 0));
        Equal<double?>(null, FishingBaitRates.ChangeChance(0.8, 0.03, 0, 0.9, -0.03, 0));
        Equal<double?>(null, FishingBaitRates.ChangeChance(0.5, 0.5, 0.5, 1, -0.45, 0));
        Equal<double?>(1, FishingBaitRates.ChangeChance(0.99, 0, 0, 0.99, 0.03, 0));
        Equal<double?>(0.625, FishingBaitRates.ChangeChance(0.5, 0, 0, 0.5, 0, 0.25));
        Equal<double?>(null, FishingBaitRates.ChangeChance(0.5, 0, 0.25, 0.625, 0.25, 0));
    }

    private static void FishingBaitSelectorKeepsCompatibleOverridesAndDefaultsToNative()
    {
        string[] options = ["", "Basic", "Giant"];
        Equal(2, FishingBaitRates.Select(options, null, "Giant"));
        Equal(1, FishingBaitRates.Select(options, "Basic", "Giant"));
        Equal(0, FishingBaitRates.Select(options, "", "Giant"));
        Equal(1, FishingBaitRates.Select(["", "Basic"], "Giant", "Basic"));
        Equal(0, FishingBaitRates.Select(["", "Basic"], "Giant", null));
    }

    private static void FishingBaitCreditsOnlyGuaranteedCoverage()
    {
        var withBait = new FishingRates(1_000, 1_000, 1, 1);
        var withoutBait = new FishingRates(2_000, 2_000, 1, 0);
        var bait = new FishingBaitSupply("Bait", 5, 2, withoutBait);
        var cycle = new FishingCycle(withBait, [new("Trout", 1, 1, 1)]) { Bait = bait };
        var activity = new GatheringActivitySnapshot("Spot", "Trout", true, null, null, null, null, cycle);
        var result = CalculateWithGathering("Trout", 7, Inventory(("Bait", 5)), [activity]);
        Equal<long?>(5, result.Expected.Gathering!.CyclesRequired);
        Equal<decimal?>(7m, result.Expected.Outputs!.Single().Quantity);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(8), result.Expected.TotalDuration);
        Equal<long?>(7, result.Conservative.Gathering!.CyclesRequired);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(12), result.Conservative.TotalDuration);

        ProductionChainNode Estimate(int target, FishingCycle snapshot) =>
            CalculateWithGathering("Trout", target, Inventory(("Bait", (int)(snapshot.Bait?.Stock ?? 0))), [activity with { Cycle = snapshot }]).Expected;

        var noUnbaitedStats = cycle with { Bait = bait with { UnbaitedRates = null } };
        Equal<TimeSpan?>(null, Estimate(4, noUnbaitedStats).TotalDuration);
        Equal<long?>(null, Estimate(7, noUnbaitedStats).Gathering!.CyclesRequired);
        Equal("Maximum bait consumption per cast is unavailable.",
            Estimate(1, cycle with { Bait = bait with { MaximumUnitsPerCast = null } }).DataGaps.Single().Reason);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(14),
            Estimate(7, cycle with { Rates = withoutBait, Bait = bait with { Stock = 0 } }).TotalDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(12.4),
            Estimate(7, cycle with { Rates = withBait with { RawMinimumInterval = 3_200, RawMaximumInterval = 3_200 } }).TotalDuration);
    }

    private static void FishingBaitCoverageIsSharedAcrossIngredients()
    {
        var bait = new FishingBaitSupply("Bait", 2, 1, new(2_000, 2_000, 1, 0));
        var trout = new GatheringActivitySnapshot("TroutSpot", "Trout", true, null, null, null, null,
            new FishingCycle(new(1_000, 1_000, 1, 1), [new("Trout", 1, 1, 1)]) { Bait = bait });
        var perch = trout with
        {
            ActivityId = "PerchSpot", ItemId = "Perch", Cycle = ((FishingCycle)trout.Cycle!) with { Catches = [new("Perch", 1, 1, 1)] }
        };
        var recipe = Recipe("Meal", "Meal", 1, [new("Trout", 4), new("Perch", 4)]);
        var potionRate = new FishingRates(500, 500, 1, 0);
        var ordinary = new FishingRates(2_000, 2_000, 1, 0);
        GatheringActivitySnapshot WithPotion(GatheringActivitySnapshot source)
        {
            var cycle = (FishingCycle)source.Cycle!;
            return source with { Cycle = cycle with { Rates = cycle.Rates with
                { RawMinimumInterval = 500, RawMaximumInterval = 500 },
                Bait = bait with { UnbaitedRates = potionRate },
                Potion = new("Potion", 3, 0, cycle.Rates, ordinary) } };
        }
        var combined = ProductionChainCalculator.Calculate(new ProductionPlanRequest(new("Meal", 1),
            Inventory(("Bait", 2)), [recipe.Wrapper], [recipe.Definition], [WithPotion(trout), WithPotion(perch)])).Expected;
        Equal<TimeSpan?>(TimeSpan.FromMilliseconds(7500), combined.PreparationDuration);
        foreach (var enabled in new[] { false, true })
        {
            var request = new ProductionPlanRequest(new("Meal", 1), Inventory(("Bait", 2)), [recipe.Wrapper],
                [recipe.Definition], [trout, perch]) { NoPreservation = enabled };
            var result = ProductionChainCalculator.Calculate(request).Expected;
            Equal<long?>(2, Child(result, "Trout").Gathering!.CyclesRequired);
            Equal<long?>(4, Child(result, "Perch").Gathering!.CyclesRequired);
            Equal<TimeSpan?>(TimeSpan.FromSeconds(10), result.PreparationDuration);
        }
    }

    private static void FishingAcquisitionRanksTheMackerelShortageInHerblore()
    {
        const string fish = "Raw Mackerel";
        var gusty = FishingSource("Gusty Cliffside", fish, new(9_500, 12_350, .92, .25, .08, .20),
            [new(fish, 2, 1, 1), new("Cod", 4, 1, 1), new("Sea Bass", 3, 1, 1)]);
        var windy = FishingSource("Windy Bay", fish, new(4_750, 9_500, .92, .25, .08, .20),
            [new(fish, 4, 1, 1), new("Other fish", 5, 1, 1)]);
        var windswept = FishingSource("Windswept Shores", fish, new(1_900, 4_750, .92, .25, .08, .20));
        var potion = Recipe("Fishing Potion P2-B", "Fishing Potion", 1, [new(fish, 3)]);
        var brew = potion.Wrapper with
        {
            Stats = potion.Wrapper.Stats! with { Herblore = new HerbloreBrewingSnapshot(11, 1_000, 2_000, 3_000, 500) }
        };

        foreach (var model in Enum.GetValues<CalculationModel>())
        {
            var plan = ProductionChainCalculator.Calculate(new ProductionPlanRequest(
                new("Fishing Potion", 917), Inventory((fish, 32)), [brew], [potion.Definition], [gusty, windy, windswept])
                { Model = model }).Expected;
            var mackerel = Child(plan, fish);
            Equal<decimal?>(2_751, mackerel.RequiredQuantity);
            Equal<decimal?>(2_719, mackerel.ShortageQuantity);
            var casts = model == CalculationModel.NoPreservationOrDoubling ? 2_905 : 2_325;
            Equal(new GatheringActivityEstimate("Windswept Shores", casts), mackerel.Gathering);
            var chance = .92 + .08 * .20;
            var expectedCasts = model == CalculationModel.NoPreservationOrDoubling ? 2719 / chance
                : (2719 / 1.25 + .25 / (1.25 * 1.25)) / chance;
            Equal(true, Math.Abs(plan.PreparationDuration!.Value.TotalMilliseconds - expectedCasts * 3_325) < .001);
            Equal(true, plan.HasConfidenceFallback);
        }
    }

    private static void FishingFirstArrivalCanChangeRecursiveRecommendation()
    {
        var lumpy = FishingSource("Fast casts", "Fish", new(1000, 1000, .5, 0, .5, 0), [new("Fish", 1, 2, 2)]);
        var guaranteed = FishingSource("Fast first fish", "Fish", new(1500, 1500, 1, 0));
        var recipe = Recipe("Meal", "Meal", 1, [new("Fish", 1)]);
        var plan = CalculateWithGathering("Meal", 1, Inventory(), [lumpy, guaranteed], recipe).Expected;
        Equal("Fast first fish", Child(plan, "Fish").Gathering!.ActivityId);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(1.5), plan.PreparationDuration);
    }

    private static void FishingAcquisitionRefinesOverlappingBounds()
    {
        const int target = 500;
        const int stock = 140;
        DiscreteRewardStoppingTime.Payout[] ordinary = [new(1, .2), new(2, .2), new(3, .2)];
        DiscreteRewardStoppingTime.Payout[] boosted = [new(1, .3), new(2, .3), new(3, .3)];
        var bounded = DiscreteRewardStoppingTime.Estimate(target, ordinary, boosted, stock)!.Value;
        var exact = DiscreteRewardStoppingTime.Estimate(target, ordinary, boosted, stock, 1_000_000)!.Value;
        double Time(DiscreteRewardStoppingTime.Result result) => result.Boosted.Midpoint * 1000 + result.Ordinary.Midpoint * 3000;
        var competitorInterval = (Time(bounded) + Time(exact)) / (2 * target);
        Equal(false, bounded.Ordinary.IsExact);
        Equal(true, exact.Ordinary.IsExact);
        Equal(true, Math.Abs(Time(exact) - Time(bounded)) > 1);

        var varied = FishingSource("Varied", "Fish", new(1000, 1000, .9, 0, .1, 0),
            [new("Fish", 1, 1, 3)], new("Bait", stock, 1, new(3000, 3000, .6, 0, .4, 0)));
        var stable = FishingSource("Stable", "Fish", new(competitorInterval, competitorInterval, 1, 0));
        var plan = CalculateWithGathering("Fish", target, Inventory(("Bait", stock)), [varied, stable]).Expected;
        Equal(Time(exact) < competitorInterval * target ? "Varied" : "Stable", plan.Gathering!.ActivityId);
        Equal(false, plan.Gathering.IsApproximate);
    }

    private static void FishingAcquisitionRanksUnroundedDurationsAndKeepsDeterministicTies()
    {
        var dedicated = FishingSource("A Dedicated", "Fish", new(1_900, 1_900, 1, 0));
        var mixed = FishingSource("B Mixed", "Fish", new(900, 900, 1, 0),
            [new("Fish", 1, 1, 1), new("Other fish", 1, 1, 1)]);
        var tied = dedicated with { ActivityId = "C Tied", Cycle = new FishingCycle(new(1_800, 1_800, 1, 0), [new("Fish", 1, 1, 1)]) };
        var plan = CalculateWithGathering("Fish", 1, Inventory(), [tied, mixed, dedicated]).Expected;
        Equal(new GatheringActivityEstimate("B Mixed", 2), plan.Gathering);
        Equal<TimeSpan?>(TimeSpan.FromMilliseconds(1_800), plan.TotalDuration);

        var otherMethod = new GatheringActivitySnapshot("AA Other method", "Fish", true, 100, 1, 1, 0,
            new WoodcuttingCycle(1, 0, 0, 0));
        var withOtherMethod = CalculateWithGathering("Fish", 1, Inventory(), [dedicated, otherMethod, mixed]).Expected;
        Equal("B Mixed", withOtherMethod.Gathering!.ActivityId);
        var legacyPriority = CalculateWithGathering("Fish", 1, Inventory(),
            [dedicated, otherMethod with { ActivityId = "A Another method", RawHitInterval = 4_000 }, mixed]).Expected;
        Equal("A Another method", legacyPriority.Gathering!.ActivityId);
    }

    private static void FishingAcquisitionRanksWithSharedBaitAndReservesOnlyTheWinner()
    {
        var unbaited = new FishingRates(6_000, 6_000, 1, 0);
        var bait = new FishingBaitSupply("Bait", 3, 1, unbaited);
        var baited = new FishingRates(1_000, 1_000, 1, 0);
        var early = FishingSource("Early Spot", "Early Fish", baited, bait: bait);
        var slow = FishingSource("A Slow", "Target Fish", baited with { RawDoubling = 1 }, bait: bait);
        var fast = FishingSource("B Fast", "Target Fish", baited, [new("Target Fish", 1, 4, 4)], bait);
        var later = FishingSource("Later Spot", "Later Fish", baited, bait: bait);
        var plan = CalculateWithGathering("Meal", 1, Inventory(("Bait", 3)), [early, slow, fast, later],
            Recipe("Meal", "Meal", 1, [new("Early Fish", 1), new("Target Fish", 4), new("Later Fish", 1)])).Expected;

        Equal(new GatheringActivityEstimate("B Fast", 1), Child(plan, "Target Fish").Gathering);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(1), Child(plan, "Early Fish").TotalDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(1), Child(plan, "Later Fish").TotalDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(3), plan.PreparationDuration);

        var plain = FishingSource("C Plain", "Target Fish", new(1_000, 1_000, 1, 0));
        var depleted = CalculateWithGathering("Meal", 1, Inventory(("Bait", 1)), [early, fast, plain],
            Recipe("Meal", "Meal", 1, [new("Early Fish", 1), new("Target Fish", 4)])).Expected;
        Equal(new GatheringActivityEstimate("C Plain", 4), Child(depleted, "Target Fish").Gathering);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(5), depleted.PreparationDuration);
    }

    private static void FishingAcquisitionRollsBackRejectedDependencyBait()
    {
        var bait = new FishingBaitSupply("Bait", 2, 1, new(5_000, 5_000, 1, 0));
        var slow = FishingSource("A Slow", "Fish", new(8_000, 8_000, 1, 0));
        var fast = FishingSource("B Fast", "Fish", new(1_000, 1_000, 1, 0), bait: bait);
        var unknown = FishingSource("Unavailable", "Unavailable", new(1_000, 1_000, 0, 0));
        var plan = CalculateWithGathering("Meal", 1, Inventory(("Bait", 2)), [slow, fast, unknown],
            Recipe("Meal", "Meal", 1, [new("First", 1), new("Part", 1), new("Last", 1)]),
            Recipe("First", "First", 1, [new("Fish", 1)]),
            Recipe("AFailed", "Part", 1, [new("Fish", 1), new("Unavailable", 1)]),
            Recipe("BFallback", "Part", 1, [new("Fish", 1)]),
            Recipe("Last", "Last", 1, [new("Fish", 1)])).Expected;
        var part = Child(plan, "Part");
        Equal("BFallback", part.RecipeId);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(1), Child(Child(plan, "First"), "Fish").TotalDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(1), Child(part, "Fish").TotalDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(5), Child(Child(plan, "Last"), "Fish").TotalDuration);
    }

    private static void FishingAcquisitionPreservesManualLockedAndUntimedAlternatives()
    {
        var untimed = FishingSource("A Untimed", "Fish", new(null, 1_000, 1, 0));
        var slow = FishingSource("B Slow", "Fish", new(4_000, 4_000, 1, 0));
        var fast = FishingSource("C Fast", "Fish", new(2_000, 2_000, 1, 0));
        var locked = FishingSource("D Locked", "Fish", new(500, 500, 1, 0)) with
        {
            IsAvailable = false,
            Prerequisites = [new("Fishing Level 50", false, false)]
        };
        var quest = FishingSource("E Quest", "Fish", new(100, 100, 1, 0)) with { IsQuestOnly = true };
        var hidden = quest with { ActivityId = "F Hidden", IsQuestOnly = false, IsHidden = true };
        var meal = Recipe("Meal", "Meal", 1, [new("Fish", 1)]);
        string? retained = null;
        var routing = new UpgradeRouteSelection(_ => [], _ => retained);
        ProductionChainNode Plan(params GatheringActivitySnapshot[] choices) => Child(ProductionChainCalculator.Calculate(
            new ProductionPlanRequest(new("Meal", 1), Inventory(), [meal.Wrapper], [meal.Definition], choices,
                upgradeRoutes: routing)).Expected, "Fish");

        var best = Plan(untimed, slow, fast, locked, quest, hidden);
        Equal("C Fast", best.Gathering!.ActivityId);
        Equal(4, best.AcquisitionRoutes!.Count);
        retained = "Gathering:B Slow";
        Equal<TimeSpan?>(TimeSpan.FromSeconds(4), Plan(slow, fast).TotalDuration);
        retained = "Gathering:D Locked";
        var manualLocked = Plan(fast, locked);
        Equal(true, manualLocked.IsLocked);
        Equal("Fishing Level 50", manualLocked.Prerequisites.Single().Description);
        retained = null;
        var fallback = Plan(untimed, locked, quest, hidden);
        Equal(new GatheringActivityEstimate("A Untimed", 1), fallback.Gathering);
        Equal<TimeSpan?>(null, fallback.TotalDuration);
        Equal(true, Plan(locked, quest).IsLocked);
    }

    private static RecipeRequirement FishingGate(int level, double? xp = null) =>
        new($"Fishing Level {level}", false, false, "MelvorBase:Fishing")
        {
            ConjunctiveMinimumLevel = level,
            ConditionIdentity = new("LevelCondition", "MelvorBase:Fishing", "Experience", Value: level),
            FishingUnlockXp = xp
        };

    private static void LockedAcquisitionPrefersRecursiveBasicSnare()
    {
        var crafting = Gate("Crafting", 3);
        var (snare, _) = Recipe("Basic Snare", "Snare", 1, [new("Stick", 2), new("String", 3), new("Stone", 1)],
            interval: 2_000, unlocked: false);
        var (thread, _) = Recipe("Spin String", "String", 3, [new("Flax", 1)], interval: 2_000, unlocked: false);
        snare = snare with { Requirements = new(false, [crafting]) };
        thread = thread with { Requirements = new(false, [crafting]) };
        var flax = new GatheringActivitySnapshot("Flax Bush", "Flax", false, 1_000, 1, 1, 0, new WoodcuttingCycle(1, 0, 0, 0))
            { Prerequisites = [Gate("Woodcutting", 5)], UsesBaseStats = true };
        var hunter = new GatheringActivitySnapshot("Hunter", "Snare", false, 100_000, 1, 1, 0, new WoodcuttingCycle(1, 0, 0, 0))
            { Prerequisites = [Gate("Thieving", 94), Gate("Hunting", 80)] };
        ProductionChainNode Plan(GatheringActivitySnapshot flaxSource) => ProductionChainCalculator.Calculate(new ProductionPlanRequest(
            new("Snare", 46), Inventory(("Stick", 92), ("Stone", 46)), [], [snare, thread], [hunter, flaxSource])).Expected;

        Equal("Hunter", Plan(flax with { RawHitInterval = null, EffectiveYield = null }).Gathering!.ActivityId);
        var result = Plan(flax);
        Equal("Basic Snare", result.RecipeId);
        Equal("Spin String", Child(result, "String").RecipeId);
        Equal("Flax Bush", Child(Child(result, "String"), "Flax").Gathering!.ActivityId);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(230), result.TotalDuration);
        Equal<TimeSpan?>(null, result.UnlockDuration);

        var sticks = flax with
        {
            ItemId = "Stick", EffectiveYield = null, DoublableYield = null, IsIncidental = true,
            Cycle = new WoodcuttingCycle(2, 0, 0, 0)
                { Rewards = new(0, [new("Stick", GatheringRewardCadence.OnHit, 1, .25, 0)]) }
        };
        var combat = new Dictionary<string, string> { ["Stick"] = "Combat Ã‚Â· Golbin Scout (Golbin Forest)" };
        var fresh = new ProductionPlanRequest(new("Snare", 46), Inventory(("Stone", 46)), [], [snare, thread], [hunter, flax, sticks],
            accessibleUntimedSources: combat);
        var crafted = ProductionChainCalculator.Calculate(fresh).Expected;
        Equal("Basic Snare", crafted.RecipeId);
        Equal("Flax Bush", Child(crafted, "Stick").Gathering!.ActivityId);
        Equal<decimal?>(92, Child(crafted, "Stick").RequiredQuantity);
        Equal<decimal?>(138, Child(crafted, "String").RequiredQuantity);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(598), crafted.TotalDuration);
        var direct = ProductionChainCalculator.Calculate(new ProductionPlanRequest(new("Stick", 92),
            fresh.Inventory, [], [], [sticks], accessibleUntimedSources: combat)).Expected;
        Equal(combat["Stick"], direct.UntimedAcquisitionSource);

        static RecipeRequirement Gate(string skill, int level) => new($"{skill} {level}", false, false, skill)
            { ConjunctiveMinimumLevel = level, ConditionIdentity = new("Level", skill, "Experience", Value: level) };
    }

    private static void LockedAcquisitionPrefersTunaRunToSunlitStretch()
    {
        const string tuna = "RawTuna";
        var sunlit = FishingSource("SunlitStretch", tuna, new(18_050, 22_800, .92, .22, .08, .20),
            [new(tuna, 2, 1, 1), new("MantaRay", 7, 1, 1)]) with
            { IsAvailable = false, Prerequisites = [FishingGate(82), FishingGate(96)] };
        var tunaRun = FishingSource("TunaRun", tuna, new(11_400, 16_150, .82, .22, .18, .20)) with
            { IsAvailable = false, Prerequisites = [FishingGate(82)] };
        var result = CalculateWithGathering(tuna, 3_256, Inventory(), [sunlit, tunaRun]).Expected;
        Equal("TunaRun", result.Gathering!.ActivityId);
        Equal<long?>(3_118, result.Gathering.CyclesRequired);
        Equal(true, result.IsLocked && result.UnlockDuration is null);
        Equal(true, result.UnlockTimingExclusion?.Contains("unlock requirements") == true);

        // Even at equal rates the source with the lower structured gate wins.
        var equalOdds = tunaRun with { ActivityId = "A Farther", Prerequisites = [FishingGate(96)] };
        Equal("TunaRun", CalculateWithGathering(tuna, 3_256, Inventory(), [equalOdds, tunaRun]).Expected.Gathering!.ActivityId);
    }

    private static void LockedAcquisitionWeighsTrainingAgainstTheFullShortage()
    {
        var near = FishingSource("A Nearby", "Fish", new(30_000, 30_000, 1, 0)) with
            { IsAvailable = false, Prerequisites = [FishingGate(80, 110)] };
        var far = FishingSource("Z Distant", "Fish", new(1_000, 1_000, 1, 0)) with
            { IsAvailable = false, Prerequisites = [FishingGate(90, 200)] };
        var longTraining = new FishingTrainingMethod("Currently eligible", 100, 300, 0, 1, 5_000);
        ProductionChainNode Plan(int quantity, bool estimateUnlock) => ProductionChainCalculator.Calculate(
            new ProductionPlanRequest(new("Fish", quantity), Inventory(), [], [], [near, far])
            { FishingUnlockTraining = estimateUnlock ? [longTraining] : [] }).Expected;

        var full = Plan(100, true);
        Equal("Z Distant", full.Gathering!.ActivityId);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(500), full.UnlockDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(100), full.TotalDuration);
        var few = Plan(2, true);
        Equal("A Nearby", few.Gathering!.ActivityId);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(50), few.UnlockDuration);
        Equal("Z Distant", Plan(100, false).Gathering!.ActivityId);
    }

    private static void LockedAcquisitionComparesProductionGatheringAndShops()
    {
        var gate = FishingGate(82);
        var (meal, cook) = Recipe("Meal", "Meal", 1, [new("Fish", 10), new("Ore", 10)]);
        var (recipe, wrapper) = Recipe("Fallback", "Fish", 1, [new("Ore", 1)], unlocked: false, interval: 10_000);
        recipe = recipe with { Requirements = new(false, [gate]) };
        var spot = FishingSource("Locked fishing spot", "Fish", new(1_000, 1_000, 1, 0)) with
            { IsAvailable = false, Prerequisites = [gate] };
        var shop = new ShopPurchaseSnapshot("Locked shop", "Fish shop", null, [new("Fish", 10)], [], [], false)
            { Prerequisites = [gate] };
        ProductionChainNode Plan(bool includeShop) => ProductionChainCalculator.Calculate(new ProductionPlanRequest(
            new("Meal", 1), Inventory(("Ore", 10)), [cook, wrapper], [meal, recipe], [spot],
            shopPurchases: includeShop ? [shop] : [])).Expected;
        var fishing = Plan(false);
        Equal("Locked fishing spot", Child(fishing, "Fish").Gathering!.ActivityId);
        Equal<decimal?>(10, Child(fishing, "Ore").InventoryUsed);
        Equal("Locked shop", Child(Plan(true), "Fish").ShopPurchase!.PurchaseId);
    }

    private static GatheringActivitySnapshot FishingSource(string id, string item, FishingRates rates,
        IReadOnlyList<FishingCatch>? catches = null, FishingBaitSupply? bait = null) =>
        new(id, item, true, null, null, null, null,
            new FishingCycle(rates, catches ?? [new(item, 1, 1, 1)]) { Bait = bait });

    private static void FishingLeavesUnsupportedOutcomesAndMissingIntervalsUnavailable()
    {
        var cycle = new FishingCycle(new(null, 3_000, 1, 0), [new("Trout", 1, 2, 2)]);
        var activity = new GatheringActivitySnapshot("FishingSpot", "Trout", true, null, null, null, 0, cycle);
        var noInterval = CalculateWithGathering("Trout", 3, Inventory(), [activity]).Expected;
        Equal(new GatheringActivityEstimate("FishingSpot", 2), noInterval.Gathering);
        Equal<TimeSpan?>(null, noInterval.TotalDuration);

        var bait = activity with { Cycle = cycle with { Limitation = "Bait costs are unavailable." } };
        var unsupported = CalculateWithGathering("Trout", 3, Inventory(), [bait]).Expected;
        Equal<decimal?>(3, unsupported.UnresolvedQuantity);
        Equal<long?>(null, unsupported.Gathering!.CyclesRequired);
        Equal("Bait costs are unavailable.", unsupported.DataGaps.Single().Reason);
    }

    private static void ShimmeringDepthsFishingUsesTheOrdinaryCatchTable()
    {
        const string raw = "MelvorBase:RawGlowfin";
        const string bonus = "MelvorBase:GlowSpore";
        var cycle = new FishingCycle(new(4_000, 10_000, 1, 0), [new(raw, 1, 1, 1)]);
        var fish = new GatheringActivitySnapshot("MelvorBase:ShimmeringDepths", raw, true, null, null, null, 0, cycle);
        var special = fish with
        {
            ItemId = bonus,
            Cycle = cycle with { Limitation = "Fishing yield for junk or special products is unavailable." }
        };

        var result = CalculateWithGathering(raw, 10, Inventory(), [fish, special]).Expected;
        Equal(new GatheringActivityEstimate("MelvorBase:ShimmeringDepths", 10), result.Gathering);
        Equal<decimal?>(10, result.Outputs!.Single().Quantity);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(70), result.TotalDuration);
        Equal<TimeSpan?>(null, CalculateWithGathering(bonus, 10, Inventory(), [fish, special]).Expected.TotalDuration);
    }

    private static void CookingAttemptsIncludeFishingPreparationAndFailurePreservation()
    {
        var recipe = Recipe("CookedTrout", "Meal", 2, [new("Trout", 2)], interval: 3_000,
            doubling: 0.25, preservation: 0.2);
        var stats = recipe.Wrapper.Stats! with { Cooking = new CookingOutcomeSnapshot(0.75, 0.6) };
        var result = CalculateWithGathering("Meal", 10, Inventory(),
            [new("FishingSpot", "Trout", true, null, null, null, 0,
                new FishingCycle(new(1_000, 3_000, 1, 0), [new("Trout", 1, 2, 2)]))],
            (recipe.Definition, recipe.Wrapper with { Stats = stats }));

        Equal<long?>(6, result.Expected.CraftsRequired);
        Equal<decimal?>(10.400390625m, result.Expected.Outputs!.Single().Quantity);
        var trout = Child(result.Expected, "Trout");
        Equal<decimal?>(9m, trout.RequiredQuantity);
        Equal(new GatheringActivityEstimate("FishingSpot", 5), trout.Gathering);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(10), result.Expected.PreparationDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(16.640625), result.Expected.ProductionDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(26.640625), result.Expected.TotalDuration);
        Equal<long?>(null, result.Conservative.CraftsRequired);
        Equal(true, result.Conservative.DataGaps.Any(gap => gap.Reason.Contains("Cooking can fail", StringComparison.Ordinal)));
    }

    private static void GlowfinMasteryTargetsCookedOutputAndUsesFishingForShortages()
    {
        const string cooked = "MelvorBase:Glowfin";
        const string raw = "MelvorBase:RawGlowfin";
        const string cooking = "MelvorBase:Cooking";
        var recipe = Recipe(cooked, cooked, 1, [new(raw, 1)], interval: 3_000, doubling: 0.25, preservation: 0.25);
        var alternative = Recipe("AAlternative", cooked, 4, []);
        var wrapper = recipe.Wrapper with
        {
            EntityId = cooking,
            Stats = recipe.Wrapper.Stats! with { Cooking = new CookingOutcomeSnapshot(0.8, 0.5) }
        };
        var target = new ProductionTarget(cooked, 2_000) { SourceSkillId = cooking, SourceRecipeId = cooked };
        var gathering = new GatheringActivitySnapshot("Spot", raw, true, null, null, null, 0,
            new FishingCycle(new(1_000, 3_000, 1, 0), [new(raw, 1, 1, 1)]));
        var request = new ProductionPlanRequest(target, Inventory((cooked, 3_000), (raw, 200)),
            [wrapper, alternative.Wrapper with { EntityId = cooking }], [recipe.Definition, alternative.Definition], [gathering]);
        var result = ProductionChainCalculator.Calculate(request).Expected;

        Equal(cooked, result.RecipeId);
        Equal<long?>(2_001, result.CraftsRequired);
        Equal<decimal?>(2_000.2m, result.Outputs!.Single().Quantity);
        var fish = Child(result, raw);
        Equal<decimal?>(1_401m, fish.RequiredQuantity);
        Equal<decimal?>(1_201m, fish.ShortageQuantity);
        Equal(new GatheringActivityEstimate("Spot", 1_201), fish.Gathering);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(2_402), result.PreparationDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(6_000.6), result.ProductionDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(8_402.6), result.TotalDuration);

        var missing = new ProductionPlanRequest(target, request.Inventory,
            [alternative.Wrapper with { EntityId = cooking }], [alternative.Definition], [gathering]);
        Equal<long?>(null, ProductionChainCalculator.Calculate(missing).Expected.CraftsRequired);
    }

    private static void CookingCategoryPlansUseSelectedRecipeAndKeepLockedChoices()
    {
        const string cooking = "Cooking";
        const string baking = "Baking";
        const string cakes = "CookingCakes";
        var strawberry = Recipe("StrawberryCake", "StrawberryCake", 1, [new("Strawberry", 2)],
            interval: 3_000, doubling: 1);
        var carrot = Recipe("CarrotCake", "CarrotCake", 1, [new("Carrot", 3)], interval: 3_000);
        var orange = Recipe("OrangeCake", "OrangeCake", 1, [new("Orange", 4)], unlocked: false);
        var pancake = Recipe("ApplePancake", "ApplePancake", 1, []);
        var recipes = new[] { strawberry, carrot, orange, pancake };
        var category = new RecipeEligibility(null, baking, cakes);
        var eligible = recipes.Where(recipe => category.Matches(recipe.Definition.RecipeId, baking,
            recipe.Definition.RecipeId == "ApplePancake" ? "CookingPancakes" : cakes)).ToArray();
        Equal(true, category.IsCategoryWide);
        Equal(3, eligible.Length);
        Equal("OrangeCake", eligible.Single(recipe => recipe.Definition.Requirements?.AreMet == false).Definition.RecipeId);
        Equal(false, category.Matches("StrawberryCake", "Other", cakes));
        Equal(true, new RecipeEligibility(null, null, cakes).Matches("StrawberryCake", baking, cakes));
        var exact = new RecipeEligibility("StrawberryCake", baking, cakes);
        Equal(false, exact.IsCategoryWide);
        Equal(true, exact.Matches("StrawberryCake", baking, cakes));
        Equal(false, exact.Matches("CarrotCake", baking, cakes));

        ProductionChainNode Plan(string recipeId) =>
            ProductionChainCalculator.Calculate(new ProductionPlanRequest(
                new ProductionTarget(recipeId, 6) { SourceSkillId = cooking, SourceRecipeId = recipeId },
                Inventory(("StrawberryCake", 100), ("CarrotCake", 100), ("Strawberry", 20), ("Carrot", 20)),
                eligible.Select(recipe => recipe.Wrapper with
                {
                    EntityId = cooking,
                    Stats = recipe.Wrapper.Stats! with { Cooking = new CookingOutcomeSnapshot(1, 0) }
                }),
                eligible.Select(recipe => recipe.Definition))).Expected;

        var strawberryPlan = Plan("StrawberryCake");
        var carrotPlan = Plan("CarrotCake");
        Equal<decimal?>(6, strawberryPlan.RequiredQuantity);
        Equal<decimal?>(6, carrotPlan.RequiredQuantity);
        Equal<long?>(3, strawberryPlan.CraftsRequired);
        Equal<long?>(6, carrotPlan.CraftsRequired);
        Equal<decimal?>(6, Child(strawberryPlan, "Strawberry").RequiredQuantity);
        Equal<decimal?>(18, Child(carrotPlan, "Carrot").RequiredQuantity);
        Equal<long?>(6, Plan("OrangeCake").CraftsRequired);
        Equal(true, Plan("OrangeCake").IsLocked);
    }

    private static void EquipmentMasteryPlansOneCraftOrShopPurchase()
    {
        var amulet = Recipe("Amulet", "Amulet", 1, [new("Pendant", 1)]);
        var pendant = Recipe("Pendant", "Pendant", 1, [new("Bar", 1)]);
        var inventory = new ProductionInventory(null, currencyBalances: new Dictionary<string, long> { ["SlayerCoins"] = 12_067 },
            itemBalances: new Dictionary<string, long> { ["Pendant"] = 0, ["Bar"] = 1, ["SteelGloves"] = 1 });
        var craft = ProductionChainCalculator.Calculate(new ProductionPlanRequest(
            new("Amulet", 1) { SourceRecipeId = "Amulet" }, inventory,
            [amulet.Wrapper, pendant.Wrapper], [amulet.Definition, pendant.Definition])).Expected;
        Equal<decimal?>(1, craft.RequiredQuantity);
        Equal<long?>(1, craft.CraftsRequired);
        Equal<decimal?>(1, Child(Child(craft, "Pendant"), "Bar").InventoryUsed);

        var requirement = new RecipeRequirement("15 Allevia tasks", false, false);
        var shop = new ShopPurchaseSnapshot("GauntletShop", "Gauntlet", "Slayer", [new("Gauntlet", 1)],
            [new("SteelGloves", 1)], [new("SlayerCoins", 12_067)], false) { Prerequisites = [requirement] };
        var purchase = ProductionChainCalculator.Calculate(new ProductionPlanRequest(new("Gauntlet", 1), inventory,
            [], [], shopPurchases: [shop])).Expected;
        Equal<long?>(1, purchase.ShopPurchase?.Batches);
        Equal(true, purchase.IsLocked);
        Equal(requirement, purchase.Prerequisites.Single());
        Equal<decimal?>(12_067, Child(purchase, "SlayerCoins").RequiredQuantity);
        Equal<decimal?>(1, Child(purchase, "SteelGloves").InventoryUsed);
        Equal<TimeSpan?>(null, purchase.TotalDuration);
        Equal(false, purchase.CanUsePreservation);
        Equal(false, purchase.HasProductionEstimate);

        var gloves = Recipe("CraftGloves", "SteelGloves", 1, [new("Bar", 1)], preservation: 0.5);
        var shopWithCraftedCost = shop with { ItemCosts = [new("SteelGloves", 5)], IsUnlocked = true };
        ProductionChainNode PlanShop(bool noPreservation) => ProductionChainCalculator.Calculate(new ProductionPlanRequest(
            new("Gauntlet", 1), inventory, [gloves.Wrapper], [gloves.Definition], shopPurchases: [shopWithCraftedCost])
            { NoPreservation = noPreservation }).Expected;
        var withPreservation = PlanShop(false);
        var withoutPreservation = PlanShop(true);
        Equal(true, withPreservation.CanUsePreservation);
        Equal(true, withoutPreservation.CanUsePreservation);
        Equal(true, withPreservation.HasProductionEstimate);
        foreach (var plan in new[] { withPreservation, withoutPreservation })
        {
            Equal<decimal?>(5, Child(plan, "SteelGloves").RequiredQuantity);
            Equal<decimal?>(12_067, Child(plan, "SlayerCoins").RequiredQuantity);
        }
        Equal<decimal?>(2.5m, Child(Child(withPreservation, "SteelGloves"), "Bar").RequiredQuantity);
        Equal<decimal?>(4, Child(Child(withoutPreservation, "SteelGloves"), "Bar").RequiredQuantity);
    }

    private static void HerblorePlansPartialBatchesAndRecursivePerBottleCosts()
    {
        var recipe = Recipe("Potion", "Potion", 2, [new("Vial", 2)], doubling: 0.5, preservation: 0.25);
        var stats = recipe.Wrapper.Stats! with
        {
            RawInterval = null, Steps = null, RawStepSkipping = null,
            Herblore = new HerbloreBrewingSnapshot(4, 1_000, 2_000, 3_000, 500)
        };
        var vial = Recipe("VialRecipe", "Vial", 2, [], interval: 500);
        ProductionPlanRequest Request(bool enabled) => new(new("Potion", 21) { SourceSkillId = "Herblore", SourceRecipeId = "Potion" },
            Inventory(("Potion", 100), ("Vial", 3)),
            [recipe.Wrapper with { EntityId = "Herblore", Stats = stats }, vial.Wrapper], [recipe.Definition, vial.Definition])
        { NoPreservation = enabled };

        var result = ProductionChainCalculator.Calculate(Request(false));
        Equal(new BrewingEstimate(8, 2), result.Expected.Brewing);
        Equal<decimal?>(0, result.Expected.InventoryUsed);
        Equal<decimal?>(22.6669921875m, result.Expected.Outputs!.Single().Quantity);
        Equal<decimal?>(12.5m, Child(result.Expected, "Vial").RequiredQuantity);
        Equal<decimal?>(9.5m, Child(result.Expected, "Vial").ShortageQuantity);
        Equal<long?>(5, Child(result.Expected, "Vial").CraftsRequired);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(2.5), result.Expected.PreparationDuration);
        Equal<TimeSpan?>(TimeSpan.FromTicks(166_450_196), result.Expected.ProductionDuration);
        Equal<TimeSpan?>(TimeSpan.FromTicks(191_450_196), result.Expected.TotalDuration);
        Equal(new BrewingEstimate(11, 3), result.Conservative.Brewing);
        Equal<decimal?>(22, Child(result.Conservative, "Vial").RequiredQuantity);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(23.5), result.Conservative.ProductionDuration);

        var fullCost = ProductionChainCalculator.Calculate(Request(true)).Expected;
        Equal(result.Expected.Brewing, fullCost.Brewing);
        Equal(result.Expected.ProductionDuration, fullCost.ProductionDuration);
        Equal<decimal?>(16, Child(fullCost, "Vial").RequiredQuantity);
        Equal<decimal?>(13, Child(fullCost, "Vial").ShortageQuantity);
        Equal<long?>(7, Child(fullCost, "Vial").CraftsRequired);
        Equal<TimeSpan?>(TimeSpan.FromTicks(201_450_196), fullCost.TotalDuration);
    }

    private static void HerbloreUsesKnownInputsWithoutInventingBatchTiming()
    {
        var recipe = Recipe("Potion", "Potion", 2, [new("Herb", 2)], preservation: 0.9);
        var brewing = new HerbloreBrewingSnapshot(4, 1_000, 2_000, 3_000, 500);
        var stats = recipe.Wrapper.Stats! with { Herblore = brewing };
        ProductionPlanRequest Request(EffectiveArtisanRecipeStats effective) =>
            new(new("Potion", 4), Inventory(("Herb", 1)),
                [recipe.Wrapper with { Stats = effective }], [recipe.Definition]);

        var baseline = Request(stats);
        var partial = ProductionChainCalculator.Calculate(baseline).Expected;
        Equal(new BrewingEstimate(2, 1), partial.Brewing);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(7), partial.ProductionDuration);
        Equal<decimal?>(2.2m, Child(partial, "Herb").RequiredQuantity);
        Equal<decimal?>(1.2m, Child(partial, "Herb").ShortageQuantity);

        var missingCount = Request(stats with { Herblore = brewing with { BottlesPerBatch = null } });
        var unknown = ProductionChainCalculator.Calculate(missingCount).Expected;
        Equal(new BrewingEstimate(2, null), unknown.Brewing);
        Equal<decimal?>(2.2m, Child(unknown, "Herb").RequiredQuantity);
        Equal<TimeSpan?>(null, unknown.ProductionDuration);
        Equal(false, ProductionChainCalculator.CaptureInputs(baseline).SequenceEqual(ProductionChainCalculator.CaptureInputs(missingCount)));

        var missingInterval = Request(stats with { Herblore = brewing with { RawHeatingInterval = null } });
        Equal<TimeSpan?>(null, ProductionChainCalculator.Calculate(missingInterval).Expected.ProductionDuration);
        var zeroInterval = Request(stats with { Herblore = brewing with { RawHeatingInterval = 0 } });
        Equal<TimeSpan?>(TimeSpan.FromSeconds(5), ProductionChainCalculator.Calculate(zeroInterval).Expected.ProductionDuration);
        Equal(new BrewingEstimate(null, null),
            ProductionChainCalculator.Calculate(Request(stats with { RawDoubling = null })).Expected.Brewing);
    }

    private static void HerbloreRecipeEligibilityMatchesCategoryGroupAndPotency()
    {
        var category = new RecipeEligibility(null, "NonCombat", null, PotencyId: "P2");
        Equal(true, category.Matches("WoodcuttingP2A", "NonCombat", null, "Woodcutting", "P2"));
        Equal(false, category.Matches("WoodcuttingP1A", "NonCombat", null, "Woodcutting", "P1"));
        Equal(false, category.Matches("WoodcuttingP2A", "SuperNonCombat", null, "Woodcutting", "P2"));
        var group = new RecipeEligibility(null, null, null, PotionGroupId: "Woodcutting", PotencyId: "P2");
        Equal(true, group.Matches("WoodcuttingP2B", "NonCombat", null, "Woodcutting", "P2"));
        Equal(false, group.Matches("WoodcuttingP1A", "NonCombat", null, "Woodcutting", "P1"));
        Equal(false, group.Matches("FishingP2B", "NonCombat", null, "Fishing", "P2"));
    }

    private static void ArtisanCreateRecipeMasteryAppliesAllFiltersAndCountsCompletions()
    {
        const string dragon = "DragonGear";
        const string weapons = "SmithingWeapons";
        const string smithing = "Smithing";
        var dagger = Recipe("DragonDagger", "DragonDagger", 1, [new("Bar", 2)], steps: 8, doubling: 1, skip: 1);
        var sword = Recipe("DragonSword", "DragonSword", 1, [new("Bar", 3)], steps: 9, unlocked: false);
        var candidates = new[]
        {
            (dagger, dragon, weapons),
            (sword, dragon, weapons),
            (Recipe("DragonThrowHammer", "DragonThrowHammer", 1, []), dragon, "RangedWeapons"),
            (Recipe("IronDagger", "IronDagger", 1, []), "IronGear", weapons)
        };
        var criteria = new RecipeEligibility(null, dragon, weapons);
        var eligible = candidates.Where(entry => criteria.Matches(entry.Item1.Definition.RecipeId, entry.Item2, entry.Item3))
            .Select(entry => entry.Item1).ToArray();
        Equal(2, eligible.Length);
        var exact = new RecipeEligibility("DragonDagger", dragon, weapons);
        Equal(false, exact.IsCategoryWide);
        Equal(false, exact.Matches("DragonDagger", dragon, "RangedWeapons"));
        Equal(false, exact.Matches("DragonSword", dragon, weapons));

        ProductionChainEstimates Plan(string recipeId, ArtisanRecipeSnapshot swordDefinition) =>
            ProductionChainCalculator.Calculate(new ProductionPlanRequest(new ProductionTarget(recipeId, 3)
            {
                SourceSkillId = smithing, SourceRecipeId = recipeId, Unit = ProductionTargetUnit.CompletedCrafts
            }, Inventory(("DragonDagger", 100), ("Bar", 20)), eligible.Select(recipe => recipe.Wrapper with { EntityId = smithing }),
                [dagger.Definition, swordDefinition]));

        var result = Plan("DragonDagger", sword.Definition);
        Equal<long?>(3, result.Expected.CraftsRequired);
        Equal<long?>(3, result.Conservative.CraftsRequired);
        Equal<decimal?>(6, result.Expected.Outputs!.Single().Quantity);
        Equal<decimal?>(0, result.Expected.InventoryUsed);
        Equal<decimal?>(6, Child(result.Expected, "Bar").RequiredQuantity);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(21), result.Expected.ProductionDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(24), result.Conservative.ProductionDuration);
        var lockedPlan = Plan("DragonSword", sword.Definition).Expected;
        Equal<long?>(3, lockedPlan.CraftsRequired);
        Equal(true, lockedPlan.IsLocked);

        var switched = Plan("DragonSword", sword.Definition with { Requirements = new RecipeRequirementGroup(true, []) }).Expected;
        Equal<long?>(3, switched.CraftsRequired);
        Equal<decimal?>(9, Child(switched, "Bar").RequiredQuantity);
    }

    private static void ArtisanCreateRecipeMasteryCanCountProducedItems()
    {
        const string runecrafting = "Runecrafting";
        var rune = Recipe("MindRune", "MindRune", 2, [new("Essence", 1)], doubling: 1);
        var target = new ProductionTarget("MindRune", 5) { SourceSkillId = runecrafting, SourceRecipeId = "MindRune" };
        var wrapper = rune.Wrapper with { EntityId = runecrafting };
        var inventory = Inventory(("MindRune", 100), ("Essence", 10));
        var outputGoal = new ProductionPlanRequest(target, inventory, [wrapper], [rune.Definition]);
        var completions = new ProductionPlanRequest(target with { Unit = ProductionTargetUnit.CompletedCrafts },
            inventory, [wrapper], [rune.Definition]);

        var result = ProductionChainCalculator.Calculate(outputGoal);
        Equal<long?>(2, result.Expected.CraftsRequired);
        Equal<long?>(3, result.Conservative.CraftsRequired);
        Equal<long?>(5, ProductionChainCalculator.Calculate(completions).Expected.CraftsRequired);
        Equal(false, ProductionChainCalculator.CaptureInputs(outputGoal)
            .SequenceEqual(ProductionChainCalculator.CaptureInputs(completions)));
    }

    private static void TaggedRunecraftingMasteryUsesTagMembershipAndEffectiveRuneOutput()
    {
        const string skill = "Runecrafting";
        const string tag = "RunecraftingRunes";
        var eligibility = new RecipeEligibility(null, null, null, GoalCategoryId: tag);
        Equal(true, eligibility.Matches("AirRune", "DifferentCategory", "DifferentSubcategory", goalCategoryIds: ["Other", tag]));
        Equal(false, eligibility.Matches("AirBattlewand", tag, tag, goalCategoryIds: ["RunecraftingBattlewands"]));
        Equal(false, eligibility.Matches("AirRune", tag, tag, goalCategoryIds: []));
        var combined = new RecipeEligibility("AirRune", "Runes", null, GoalCategoryId: tag);
        Equal(false, combined.Matches("AirRune", "Other", null, goalCategoryIds: [tag]));
        Equal(false, combined.Matches("WaterRune", "Runes", null, goalCategoryIds: [tag]));

        var rune = Recipe("AirRune", "AirRune", 1, [new("Essence", 2)], doubling: 0.25);
        var wrapper = rune.Wrapper with
        {
            EntityId = skill,
            Stats = rune.Wrapper.Stats! with { Products = [new("AirRune", 3, 1)] }
        };
        var target = new ProductionTarget("AirRune", 10)
        {
            SourceSkillId = skill, SourceRecipeId = "AirRune", Unit = ProductionTargetUnit.SingleProductItems
        };
        var result = ProductionChainCalculator.Calculate(new ProductionPlanRequest(target, Inventory(("AirRune", 100), ("Essence", 20)),
            [wrapper], [rune.Definition]));
        Equal<long?>(4, result.Expected.CraftsRequired);
        Equal<long?>(4, result.Conservative.CraftsRequired);
        Equal<decimal?>(12.59765625m, result.Expected.Outputs!.Single().Quantity);
        Equal<decimal?>(0, result.Expected.InventoryUsed);
        Equal<decimal?>(8, Child(result.Expected, "Essence").RequiredQuantity);
    }

    private static void TaggedRunecraftingMasteryKeepsEquipmentCreditAndRunePacksDistinct()
    {
        var wand = Recipe("AirBattlewand", "AirBattlewand", 1, [], doubling: 1);
        var target = new ProductionTarget("AirBattlewand", 8)
        {
            SourceRecipeId = "AirBattlewand", Unit = ProductionTargetUnit.CompletedCrafts
        };
        var expected = ProductionChainCalculator.Calculate(new ProductionPlanRequest(target, Inventory(), [wand.Wrapper], [wand.Definition])).Expected;
        Equal<long?>(8, expected.CraftsRequired);
        Equal<decimal?>(16, expected.Outputs!.Single().Quantity);
        var tagged = ProductionChainCalculator.Calculate(new ProductionPlanRequest(
            target with { Unit = ProductionTargetUnit.SingleProductItems }, Inventory(), [wand.Wrapper], [wand.Definition])).Expected;
        Equal<long?>(4, tagged.CraftsRequired);

        var pack = Recipe("DustRunePack", "AirRune", 1, []);
        RecipeProduct[] twoProducts = [new("AirRune", 1, 0.75), new("EarthRune", 1, 0.75)];
        var packTarget = new ProductionTarget("AirRune", 8)
        {
            SourceRecipeId = pack.Definition.RecipeId, Unit = ProductionTargetUnit.SingleProductItems
        };
        var configured = ProductionChainCalculator.Calculate(new ProductionPlanRequest(packTarget, Inventory(),
            [pack.Wrapper], [pack.Definition with { Products = twoProducts }])).Expected;
        var effective = ProductionChainCalculator.Calculate(new ProductionPlanRequest(packTarget, Inventory(),
            [pack.Wrapper with { Stats = pack.Wrapper.Stats! with { Products = twoProducts } }], [pack.Definition])).Expected;
        Equal<long?>(null, configured.CraftsRequired);
        Equal<long?>(null, effective.CraftsRequired);
        Equal("Mastery credit for recipes that can award multiple products is unverified.", configured.DataGaps.Single().Reason);
        Equal(configured.DataGaps.Single().Reason, effective.DataGaps.Single().Reason);
        var dust = Recipe("Dust", "Air", 5, [new("Essence", 1)]);
        RecipeProduct[] products = [new("Air", 5, .75), new("Earth", 5, .75)];
        var aggregate = new ProductionTarget("Air", 5)
            { SourceRecipeId = "Dust", Unit = ProductionTargetUnit.AggregateProductItems };
        var plan = Budget(aggregate, CalculationModel.Conservative, Inventory(("Essence", 10)),
            (dust.Definition with { Products = products }, dust.Wrapper with { Stats = dust.Wrapper.Stats! with { Products = products } }));
        Equal<long?>(2, plan.CraftsRequired);
        Equal<decimal?>(2, Child(plan, "Essence").RequiredQuantity);
        Equal(false, plan.HasConfidenceFallback);
    }

    private static void RunecraftingPackUsesFinalDoseAndCountsOnlyTargetRune()
    {
        const string potion = "MelvorBase:RunecraftingPotionP2B";
        RecipeProduct[] ordinary = [new("Air", 1, .5), new("Fire", 1, 1)];
        RecipeProduct[] boosted = [new("Air", 3, .5), new("Fire", 3, 1)];
        var (definition, wrapper) = Recipe("SmokePack", "Air", 1, [new("PureEssence", 1)], interval: 1000);
        definition = definition with { Products = ordinary };
        wrapper = wrapper with { Stats = wrapper.Stats! with
        {
            Products = boosted,
            RuneSupply = new(potion, 1, 0, ordinary[0], 3)
            { OrdinaryProducts = ordinary, BoostedProducts = boosted }
        } };
        var target = new ProductionTarget("Air", 3) { SourceRecipeId = wrapper.RecipeId };
        var estimate = Budget(target, CalculationModel.Expected, Inventory(("PureEssence", 100)), (definition, wrapper));
        Equal<TimeSpan?>(TimeSpan.FromSeconds(4), estimate.ProductionDuration);
        Equal<decimal?>(1, Child(estimate, potion).RequiredQuantity);
        Equal(true, Child(estimate, "PureEssence").RequiredQuantity > 3);
    }

    private static void RunecraftingPotionRetainsBoostedFinalDoseAndDoublesOutput()
    {
        var rune = Recipe("Fire Rune", "Fire", 6, [new("Essence", 1)], interval: 2_000);
        ProductionChainNode Plan(long target, double preservation, double doubling) =>
            Budget(new ProductionTarget("Fire", target) { SourceRecipeId = "Fire Rune" },
                CalculationModel.Conservative, Inventory(("Essence", 10)),
                (rune.Definition, rune.Wrapper with
                {
                    Stats = rune.Wrapper.Stats! with
                    {
                        RawDoubling = doubling,
                        RuneSupply = new("P1A", 1, preservation, new("Fire", 5, 1), 6)
                    }
                }));
        Equal<TimeSpan?>(TimeSpan.FromSeconds(2), Plan(6, 0, 0).ProductionDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(4), Plan(11, 0, 0).ProductionDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(2), Plan(12, 0, 1).ProductionDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(6), Plan(12, 0, 0).ProductionDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(5), Plan(12, .5, 0).ProductionDuration);
        var finite = Plan(12, .5, 0);
        Equal<decimal?>(3, Child(finite, "Essence").RequiredQuantity);
        var potion = Child(finite, "P1A");
        Equal<decimal?>(1, potion.RequiredQuantity);
        Equal<decimal?>(1, potion.AvailableStock);
        Equal(true, potion.EquippedConsumable);
    }

    private static void RunecraftingRunegrafterSharesFinalRewardAndDepletesIndependently()
    {
        var (fire, fireWrapper) = Recipe("Fire Rune", "Fire", 7, [new("Essence", 1)]);
        var (water, waterWrapper) = Recipe("Water Rune", "Water", 7, [new("Essence", 1)]);
        var kit = Recipe("Kit", "Kit", 1, [new("Fire", 14), new("Water", 12)]);
        EffectiveArtisanRecipeSnapshot WithSupplies(EffectiveArtisanRecipeSnapshot wrapper, string item, bool consumes = true) =>
            wrapper with
            {
                Stats = wrapper.Stats! with
                {
                    RawDoubling = 1,
                    RuneSupply = new("P1A", 1, 0, new(item, 5, 1), 6),
                    RuneToolSupply = new("MeteoriteRunegrafter", 1, 0, new(item, 5, 1), 6)
                        { DoublingBonus = 1, ConsumesOnRecipe = consumes }
                }
            };
        var both = Budget(new ProductionTarget("Fire", 14) { SourceRecipeId = fire.RecipeId },
            CalculationModel.Conservative, Inventory(("Essence", 10)), (fire, WithSupplies(fireWrapper, "Fire")));
        Equal<long?>(1, both.CraftsRequired);
        Equal<decimal?>(3, Child(both, "Essence").RequiredQuantity);
        var spent = Budget(new("Kit", 1), CalculationModel.Conservative, Inventory(("Essence", 10)),
            kit, (fire, WithSupplies(fireWrapper, "Fire")), (water, WithSupplies(waterWrapper, "Water")));
        Equal<long?>(1, Child(spent, "Fire").CraftsRequired);
        Equal<long?>(3, Child(spent, "Water").CraftsRequired);
        var retained = Budget(new("Kit", 1), CalculationModel.Conservative, Inventory(("Essence", 10)),
            kit, (fire, WithSupplies(fireWrapper, "Fire", false)), (water, WithSupplies(waterWrapper, "Water")));
        Equal<long?>(1, Child(retained, "Water").CraftsRequired);
        var completions = Budget(new ProductionTarget("Fire", 2)
            { SourceRecipeId = fire.RecipeId, Unit = ProductionTargetUnit.CompletedCrafts },
            CalculationModel.Conservative, Inventory(("Essence", 10)), (fire, WithSupplies(fireWrapper, "Fire")));
        Equal<long?>(2, completions.CraftsRequired);
    }

    private static void RunecraftingOptimizerCombinesOwnedToolAndProcurementXp()
    {
        const string skill = "MelvorBase:Runecrafting";
        const string potionId = "MelvorBase:RunecraftingPotionP2A";
        const string toolId = "MelvorBase:MeteoriteRunegrafter";
        var (fire, makeFire) = Recipe("Fire Rune", "Fire", 5, [new("Essence", 1)], interval: 100_000);
        var (mind, makeMind) = Recipe("Mind Rune", "Mind", 1, [new("Essence", 1)]);
        var (brew, makeBrew) = Recipe("Brew", potionId, 10, [new("Mind", 1)], interval: 100);
        var ordinary = new RecipeProduct("Fire", 5, 1);
        var potion = new ProductionChainCalculator.SmithingStepSupply(potionId, 0, 0, 0)
            { OrdinaryProduct = ordinary, BoostedQuantity = 7, CombinedRuneQuantity = 8 };
        var tool = new RuneOutputSupply(toolId, 0, 0, ordinary, 6) { DoublingBonus = 1 };
        var stats = makeFire.Stats! with
        {
            SmithingOptimization = new([potion], null) { Runecrafting = true, Crafting = true, RuneTool = tool }
        };
        var target = new ProductionTarget("Fire", 13) { SourceSkillId = skill, SourceRecipeId = fire.RecipeId };
        var request = new ProductionPlanRequest(target, Inventory(("Essence", 20), (toolId, 1)),
            [makeFire with { EntityId = skill, Stats = stats }, makeMind with { EntityId = skill }, makeBrew],
            [fire with { SkillId = skill }, mind with { SkillId = skill }, brew]) { Model = CalculationModel.Expected };
        var plan = ProductionChainCalculator.RankRecipes(request, [new(0, target)], default, allowSingleCompleteRoute: true)!.Estimate;
        Equal<long?>(1, plan.CraftsRequired);
        Equal<decimal?>(1, Child(plan, toolId).InventoryUsed);
        Equal(true, Child(plan, potionId).ShortageQuantity > 0);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(101.1), plan.TotalDuration);

        var gp = ProductionTarget.FromItemValue("Fire", 0, 130, 10, skill, fire.RecipeId)!;
        var gpPlan = ProductionChainCalculator.RankRecipes(request, [new(0, gp)], default, allowSingleCompleteRoute: true)!.Estimate;
        Equal(plan.TotalDuration, gpPlan.TotalDuration);

        ProductionChainCalculator.LevelRecipe[] methods =
        [
            new(fire.RecipeId, "Fire", 10, 0, stats, []) { StepArtisan = true, OrdinaryXp = 10 },
            new(mind.RecipeId, "Mind", 10, 0, makeMind.Stats!, []) { StepArtisan = true, OrdinaryXp = 10 }
        ];
        var level = ProductionChainCalculator.ForecastLevel(request, methods, 0, 10, 100, fire.RecipeId)!;
        Equal(0L, level.Steps.Sum(stage => stage.Actions));
        Equal(10d, level.Steps.Last().EndXp);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(1.1), level.Plan.TotalDuration);
    }

    private static void RunecraftingWizardHatAndBootsBreakTiesByXpThenGp()
    {
        var hat = Recipe("Basic Wizard Hat", "Hat", 1, [], steps: 2);
        var boots = Recipe("Basic Wizard Boots", "Boots", 1, [], steps: 2);
        var a = new ProductionChainCalculator.RecipeCandidate(0, new("Hat", 1) { SourceRecipeId = hat.Definition.RecipeId })
            { EffectiveCompletionXp = 7.42, ExpectedGpPerCraft = 10 };
        var b = new ProductionChainCalculator.RecipeCandidate(1, new("Boots", 1) { SourceRecipeId = boots.Definition.RecipeId })
            { EffectiveCompletionXp = 7.42, ExpectedGpPerCraft = 12 };
        var request = new ProductionPlanRequest(a.Target, Inventory(), [hat.Wrapper, boots.Wrapper], [hat.Definition, boots.Definition]);
        int Pick(ProductionChainCalculator.RecipeCandidate first, ProductionChainCalculator.RecipeCandidate second) =>
            ProductionChainCalculator.RankRecipes(request, [first, second], default)!.Candidate.Index;
        Equal(1, Pick(a, b));
        Equal(0, Pick(a with { EffectiveCompletionXp = 8 }, b));
        Equal(0, Pick(a, b with { ExpectedGpPerCraft = 10 }));
    }

    private static void RunecraftingPreparationSharesOneEquippedRuneDose()
    {
        var kit = Recipe("Kit", "Kit", 1, [new("Fire", 6), new("Water", 6)]);
        var (fire, fireWrapper) = Recipe("Fire Rune", "Fire", 6, [new("Essence", 1)], interval: 2_000);
        var (water, waterWrapper) = Recipe("Water Rune", "Water", 6, [new("Essence", 1)], interval: 2_000);
        EffectiveArtisanRecipeSnapshot WithPotion(EffectiveArtisanRecipeSnapshot wrapper, string item) =>
            wrapper with { Stats = wrapper.Stats! with { RuneSupply = new("P1A", 1, 0, new(item, 5, 1), 6) } };
        var plan = Budget(new("Kit", 1), CalculationModel.Conservative, Inventory(("Essence", 10)), kit,
            (fire, WithPotion(fireWrapper, "Fire")), (water, WithPotion(waterWrapper, "Water")));
        Equal<TimeSpan?>(TimeSpan.FromSeconds(2), Child(plan, "Fire").ProductionDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(4), Child(plan, "Water").ProductionDuration);
        Equal<decimal?>(9, Child(Child(plan, "Water"), "Essence").AvailableStock);
    }

    private static void BeastcraftingMasteryUsesCreditedItemAndSelectedRecipe()
    {
        const string skill = "Beastcrafting";
        const string item = "Ring";
        var alternate = Recipe("AAlternate", item, 1, []);
        var route = Recipe("RingRecipe", item, 1, [new("Material", 2)], steps: 50, doubling: 1);
        RecipeProduct[] products = [new("OtherProduct", 10, 1), new(item, 1, 1)];
        var wrapper = route.Wrapper with { EntityId = skill, Stats = route.Wrapper.Stats! with { Products = products } };
        var target = new ProductionTarget(item, 3) { SourceSkillId = skill, SourceRecipeId = route.Definition.RecipeId };
        var request = new ProductionPlanRequest(target, Inventory((item, 100), ("Material", 20)),
            [alternate.Wrapper with { EntityId = skill }, wrapper],
            [alternate.Definition, route.Definition with { Products = products }]);

        var result = ProductionChainCalculator.Calculate(request).Expected;
        Equal("RingRecipe", result.RecipeId);
        Equal<decimal?>(0, result.InventoryUsed);
        Equal<long?>(2, result.CraftsRequired);
        Equal<decimal?>(4, result.Outputs!.Single(output => output.ItemId == item).Quantity);
        Equal<decimal?>(4, Child(result, "Material").RequiredQuantity);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(100), result.ProductionDuration);
    }

    private static void BeastcraftingMasteryStepsUseFullCreditForEachCompletedCraft()
    {
        const string skill = "Beastcrafting";
        var hat = Recipe("ThornbackHat", "Hat", 1, [new("Lining", 2)], steps: 4, doubling: 1, preservation: 0.25, skip: 1);
        var other = Recipe("ThornbackHood", "Hood", 1, [], steps: 3);
        var lining = Recipe("SewLining", "Lining", 1, [], interval: 500);
        var inventory = Inventory(("Hat", 100), ("Lining", 1));
        var target = new ProductionTarget("Hat", 7)
        {
            SourceSkillId = skill, SourceRecipeId = hat.Definition.RecipeId, Unit = ProductionTargetUnit.CreditedSteps
        };

        ProductionChainEstimates Plan(ProductionTarget objective, EffectiveArtisanRecipeStats? stats,
            int baseSteps = 4, CalculationModel? model = null) =>
            ProductionChainCalculator.Calculate(new ProductionPlanRequest(objective, inventory,
                [hat.Wrapper with { EntityId = skill, Stats = stats }, other.Wrapper with { EntityId = skill }, lining.Wrapper],
                [hat.Definition with { ProductionSteps = baseSteps }, other.Definition, lining.Definition]) { Model = model });

        var plan = Plan(target, hat.Wrapper.Stats);
        Equal<long?>(2, plan.Expected.CraftsRequired);
        Equal<long?>(2, plan.Conservative.CraftsRequired);
        Equal<decimal?>(7, plan.Expected.RequiredQuantity);
        Equal<decimal?>(0, plan.Expected.InventoryUsed);
        Equal<decimal?>(4, plan.Expected.Outputs!.Single().Quantity);
        var material = Child(plan.Expected, "Lining");
        Equal<decimal?>(3.5m, material.RequiredQuantity);
        Equal<long?>(3, material.CraftsRequired);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(1.5), plan.Expected.PreparationDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(6), plan.Expected.ProductionDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(8), plan.Conservative.ProductionDuration);

        var switched = Plan(new ProductionTarget("Hood", target.Quantity)
        {
            SourceSkillId = skill, SourceRecipeId = other.Definition.RecipeId, Unit = ProductionTargetUnit.CreditedSteps
        }, hat.Wrapper.Stats).Expected;
        Equal<long?>(3, switched.CraftsRequired);
        Equal<decimal?>(7, switched.RequiredQuantity);

        var noDoubling = Plan(target, hat.Wrapper.Stats! with { RawDoubling = 0 }).Expected;
        Equal<long?>(2, noDoubling.CraftsRequired);
        Equal<decimal?>(2, noDoubling.Outputs!.Single().Quantity);
        var shorter = hat.Wrapper.Stats! with { Steps = 2, RawStepSkipping = 0 };
        var modified = Plan(target, shorter);
        Equal<long?>(2, modified.Expected.CraftsRequired);
        Equal<long?>(2, modified.Conservative.CraftsRequired);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(4), modified.Expected.ProductionDuration);
        var fullInputs = Plan(target, shorter, model: CalculationModel.NoPreservationOrDoubling).Expected;
        Equal<long?>(2, fullInputs.CraftsRequired);
        Equal<decimal?>(4, Child(fullInputs, "Lining").RequiredQuantity);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(4), fullInputs.ProductionDuration);

        var unknownTiming = Plan(target, hat.Wrapper.Stats! with { Steps = null }).Expected;
        Equal<long?>(2, unknownTiming.CraftsRequired);
        Equal<TimeSpan?>(null, unknownTiming.ProductionDuration);
        var unknownCredit = Plan(target, shorter, baseSteps: 0).Expected;
        Equal<long?>(null, unknownCredit.CraftsRequired);
        Equal(true, unknownCredit.DataGaps.Any(gap => gap.Reason == "Mastery steps credited per completed craft are unavailable."));
    }

    private static void StrawberryCakeExpandsPassiveIngredientsWithoutAcquisitionTimers()
    {
        var cake = Recipe("Cake", "Cake", 1, [new("Base", 1), new("Strawberry", 8)], interval: 3_000);
        var cakeBase = Recipe("CakeBase", "Base", 1,
            [new("Water", 1), new("Flour", 2), new("Egg", 2), new("Milk", 2), new("Sugar", 2)], interval: 3_000);
        var flour = Recipe("MillFlour", "Flour", 50, [new("Wheat", 10)], interval: 20_000);
        var sugar = Recipe("MillSugar", "Sugar", 50, [new("Sugarcane", 10)], interval: 20_000);
        var sources = new Dictionary<string, string> { ["Strawberry"] = "Farming", ["Wheat"] = "Farming",
            ["Sugarcane"] = "Farming", ["Egg"] = "Ranching", ["Milk"] = "Ranching" };
        ProductionPlanRequest Request(ProductionInventory inventory) => new(new("Cake", 10) { SourceRecipeId = "Cake" }, inventory,
            [cake.Wrapper, cakeBase.Wrapper, flour.Wrapper, sugar.Wrapper],
            [cake.Definition, cakeBase.Definition, flour.Definition with { PassiveAcquisitionSource = "Farming grain mill" },
                sugar.Definition with { PassiveAcquisitionSource = "Farming grain mill" }],
            [], sources);

        var request = Request(Inventory(("Strawberry", 30), ("Base", 4), ("Water", 6), ("Milk", 5), ("Flour", 2), ("Wheat", 3)));
        var result = ProductionChainCalculator.Calculate(request).Expected;
        Equal<TimeSpan?>(null, result.TotalDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(30), result.ProductionDuration);
        Equal<decimal?>(50, Child(result, "Strawberry").ShortageQuantity);
        Equal("Farming", Child(result, "Strawberry").PassiveAcquisitionSource);
        var baseNode = Child(result, "Base");
        Equal<long?>(6, baseNode.CraftsRequired);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(18), baseNode.ProductionDuration);
        Equal<decimal?>(7, Child(baseNode, "Milk").ShortageQuantity);
        Equal("Ranching", Child(baseNode, "Milk").PassiveAcquisitionSource);
        Equal<decimal?>(12, Child(baseNode, "Egg").ShortageQuantity);
        Equal<decimal?>(10, Child(Child(baseNode, "Sugar"), "Sugarcane").ShortageQuantity);
        var mill = Child(baseNode, "Flour");
        Equal<decimal?>(10, mill.ShortageQuantity);
        Equal<long?>(1, mill.CraftsRequired);
        Equal<TimeSpan?>(null, mill.ProductionDuration);
        Equal<decimal?>(7, Child(mill, "Wheat").ShortageQuantity);
        Equal<TimeSpan?>(null, Child(mill, "Wheat").TotalDuration);

        var stocked = ProductionChainCalculator.Calculate(Request(Inventory(("Strawberry", 80), ("Base", 4), ("Milk", 12),
            ("Flour", 12), ("Sugar", 12), ("Egg", 12), ("Water", 6)))).Expected;
        Equal<TimeSpan?>(TimeSpan.FromSeconds(48), stocked.TotalDuration);
        Equal<string?>(null, Child(stocked, "Strawberry").PassiveAcquisitionSource);
    }

    private static void MasteryTargetRestrictsOnlyTheFinalProductionStep()
    {
        var alternative = Recipe("AOtherSkill", "Arrows", 20, []);
        var final = Recipe("Fletch", "Arrows", 2, [new("Bar", 1)]);
        var prerequisite = Recipe("Smelt", "Bar", 1, []);
        var target = new ProductionTarget("Arrows", 3) { SourceSkillId = "Fletching" };
        var activity = new GatheringActivitySnapshot("Other", "Arrows", true, 1_000, 1, 1, 0, new MiningCycle(1, 1, 0, 0));
        var result = ProductionChainCalculator.Calculate(new ProductionPlanRequest(target, Inventory(("Arrows", 100)),
            [alternative.Wrapper, final.Wrapper with { EntityId = "Fletching" }, prerequisite.Wrapper],
            [alternative.Definition, final.Definition, prerequisite.Definition], [activity])).Expected;
        Equal("Fletch", result.RecipeId);
        Equal<long?>(2, result.CraftsRequired);
        Equal("Smelt", Child(result, "Bar").RecipeId);

        var missing = ProductionChainCalculator.Calculate(new ProductionPlanRequest(target, Inventory(),
            [alternative.Wrapper], [alternative.Definition], [activity])).Expected;
        Equal<long?>(null, missing.CraftsRequired);
        Equal<GatheringActivityEstimate?>(null, missing.Gathering);
    }

    private static void RunecraftingMasteryUsesTheFirstEligibleRecipe()
    {
        const string skill = "MelvorBase:Runecrafting";
        var standard = Recipe("WaterRune", "WaterRune", 1, []);
        var pack = Recipe("ElementalRunePack", "WaterRune", 2, [], chance: 0.5);
        var target = new ProductionTarget("WaterRune", 3) { SourceSkillId = skill };

        ProductionChainNode Plan(ArtisanRecipeSnapshot packDefinition) =>
            ProductionChainCalculator.Calculate(new ProductionPlanRequest(target, Inventory(("WaterRune", 100)),
                [standard.Wrapper with { EntityId = skill }, pack.Wrapper with { EntityId = skill }],
                [standard.Definition, packDefinition])).Expected;

        var unlocked = Plan(pack.Definition);
        Equal("ElementalRunePack", unlocked.RecipeId);
        Equal<long?>(4, unlocked.CraftsRequired);
        Equal<decimal?>(0, unlocked.InventoryUsed);
        Equal("WaterRune", Plan(pack.Definition with { Requirements = new RecipeRequirementGroup(false, []) }).RecipeId);
    }

    private static void RefreshInputsCompareRelevantSnapshotValues()
    {
        IReadOnlyList<object?> Capture(int targetQuantity = 5, int fishStock = 2, int unrelatedStock = 4,
            bool running = false, double preservation = 0, int fishYield = 1, bool unlocked = true, bool knownCosts = true)
        {
            var recipe = Recipe("Cook", "Meal", 1, [new("Fish", 1)], preservation: preservation, unlocked: unlocked);
            var unrelated = Recipe("Other", "OtherItem", fishYield, []);
            var wrapper = recipe.Wrapper with
            {
                IsRunning = running,
                Stats = recipe.Wrapper.Stats! with { ItemCosts = knownCosts ? [new("Fish", 1)] : null }
            };
            return ProductionChainCalculator.CaptureInputs(new ProductionPlanRequest(new("Meal", targetQuantity),
                Inventory(("Fish", fishStock), ("Unrelated", unrelatedStock), ("Meal", unrelatedStock)),
                [wrapper, unrelated.Wrapper], [recipe.Definition, unrelated.Definition],
                [new("Spot", "Fish", true, null, null, null, 0,
                    new FishingCycle(new(1_000, 3_000, 1, 0), [new("Fish", 1, 1, fishYield)]))]));
        }

        var baseline = Capture();
        Equal(true, baseline.SequenceEqual(Capture(running: true, unrelatedStock: 90)));
        Equal(false, baseline.SequenceEqual(Capture(targetQuantity: 4)));
        Equal(false, baseline.SequenceEqual(Capture(fishStock: 0)));
        Equal(false, baseline.SequenceEqual(Capture(preservation: 0.1)));
        Equal(false, baseline.SequenceEqual(Capture(fishYield: 2)));
        Equal(false, baseline.SequenceEqual(Capture(unlocked: false)));
        Equal(false, baseline.SequenceEqual(Capture(knownCosts: false)));
    }

    private static void NativeBankBalancesDriveShortagesAndRefresh()
    {
        var recipe = Recipe("KitRecipe", "Kit", 1, [new("Part", 1)], preservation: 0.25);
        var balances = new Dictionary<string, long>(StringComparer.Ordinal) { ["Part"] = 1, ["Empty"] = 0 };
        var inventory = new ProductionInventory(null, itemBalances: balances);
        ProductionPlanRequest Request(ProductionInventory stock) => new(new("Kit", 2), stock,
            [recipe.Wrapper], [recipe.Definition]);

        balances["Part"] = 2;
        Equal<long?>(1, inventory.GetItemQuantity("Part"));
        Equal<long?>(0, inventory.GetItemQuantity("Empty"));
        Equal<long?>(null, inventory.GetItemQuantity("Unknown"));

        var request = Request(inventory);
        var part = Child(ProductionChainCalculator.Calculate(request).Expected, "Part");
        Equal<decimal?>(1.75m, part.RequiredQuantity);
        Equal<decimal?>(1, part.InventoryUsed);
        Equal<decimal?>(0.75m, part.ShortageQuantity);

        var refreshed = Request(new ProductionInventory(null, itemBalances: balances));
        Equal(false, ProductionChainCalculator.CaptureInputs(request)
            .SequenceEqual(ProductionChainCalculator.CaptureInputs(refreshed)));
        Equal<decimal?>(0, Child(ProductionChainCalculator.Calculate(refreshed).Expected, "Part").ShortageQuantity);
    }

    private static readonly ShopPurchaseSnapshot SandPurchase = new("MelvorBase:BucketofSand", "Bucket of Sand", "Materials",
        [new("MelvorBase:BucketofSand", 1)], [], [new("MelvorBase:GoldPieces", 5)], true);

    private static readonly ShopPurchaseSnapshot VialPack = new("MelvorBase:PackofVials1", "Pack of Vials", "Cedric's Crafting Counter",
        [new("MelvorBase:EmptyVial", 20)], [new("MelvorBase:MoltenGlass", 2)], [], true);

    private static void ShopBucketOfSandAllocatesGoldAndHasNoPurchaseTime()
    {
        const string sand = "MelvorBase:BucketofSand";
        const string gold = "MelvorBase:GoldPieces";
        const string glass = "MelvorBase:MoltenGlass";
        var smelt = Recipe(glass, glass, 1, [new(sand, 1)], interval: 2_500);
        ProductionPlanRequest Request(long balance, long price = 5, CalculationModel? model = null) => new(new(glass, 5) { SourceRecipeId = glass },
            new ProductionInventory(Inventory((sand, 1)).Bank, currencyBalances: new Dictionary<string, long> { [gold] = balance }),
            [smelt.Wrapper], [smelt.Definition], shopPurchases: [SandPurchase with { CurrencyCosts = [new(gold, price)] }])
            { Model = model };

        var estimates = ProductionChainCalculator.Calculate(Request(16));
        foreach (var plan in new[] { estimates.Expected, estimates.Conservative })
        {
            var purchase = Child(plan, sand);
            Equal<decimal?>(1, purchase.InventoryUsed);
            Equal(new ShopPurchaseEstimate(SandPurchase.PurchaseId, SandPurchase.Name, SandPurchase.Section, 4) { GoldCost = 20 }, purchase.ShopPurchase);
            Equal<decimal?>(4, purchase.Outputs!.Single().Quantity);
            var price = Child(purchase, gold);
            Equal(ProductionMaterialKind.Currency, price.Kind);
            Equal<decimal?>(20, price.RequiredQuantity);
            Equal<decimal?>(16, price.AvailableStock);
            Equal<decimal?>(4, price.UnresolvedQuantity);
            Equal<TimeSpan?>(null, purchase.ProductionDuration);
            Equal(true, price.IsGoldFundingShortage);
            Equal<TimeSpan?>(TimeSpan.FromSeconds(12.5), plan.TotalDuration);
            var timing = ProductionPlanLabels.SummarizeTimings(plan);
            Equal("Known total", timing.TotalHeading);
            Equal(true, timing.TotalTooltip!.Contains("time to acquire the missing GP", StringComparison.Ordinal));
            Equal<TimeSpan?>(TimeSpan.FromSeconds(12.5), plan.ProductionDuration);
        }

        var inputs = ProductionChainCalculator.CaptureInputs(Request(16));
        Equal(false, inputs.SequenceEqual(ProductionChainCalculator.CaptureInputs(Request(20))));
        Equal(false, inputs.SequenceEqual(ProductionChainCalculator.CaptureInputs(Request(16, price: 6))));
        Equal<decimal?>(0, Child(Child(ProductionChainCalculator.Calculate(Request(20)).Expected, sand), gold).ShortageQuantity);
        var budgeted = ProductionChainCalculator.Calculate(Request(16, model: CalculationModel.Expected)).Expected;
        Equal(false, budgeted.HasConfidenceFallback);
    }

    private static void CrossMethodShopRanksSandPurchaseAndBoundedCombinations()
    {
        const string sand = "MelvorBase:BucketofSand";
        const string gold = "MelvorBase:GoldPieces";
        var smelt = Recipe("Glass", "Glass", 1, [new(sand, 188)]);
        var craftsman = ThievingItemSource("Craftsman", sand, 1, null);
        craftsman = craftsman with { Cycle = ((ThievingCycle)craftsman.Cycle!) with { Damage = 1 } };
        var untimed = craftsman with { ActivityId = "Untimed", Cycle = null };
        ProductionChainNode FullPlan(int gp, GatheringActivitySnapshot activity, params ShopPurchaseSnapshot[] listings) =>
            ProductionChainCalculator.Calculate(new ProductionPlanRequest(new("Glass", 1),
                new ProductionInventory(Inventory().Bank, currencyBalances: new Dictionary<string, long> { [gold] = gp }),
                [smelt.Wrapper], [smelt.Definition], [activity], shopPurchases: listings)).Expected;
        ProductionChainNode Plan(int gp, GatheringActivitySnapshot activity, params ShopPurchaseSnapshot[] listings) =>
            Child(FullPlan(gp, activity, listings), sand);

        var direct = Plan(940, craftsman, SandPurchase);
        Equal("Shop · 940 GP", ProductionPlanLabels.Shop(direct.ShopPurchase!));
        Equal<decimal?>(940, Child(direct, gold).InventoryUsed);
        Equal<TimeSpan?>(TimeSpan.Zero, direct.TotalDuration);
        var retained = new UpgradeRouteSelection(_ => [], _ => "Gathering:Craftsman");
        var manual = ProductionChainCalculator.Calculate(new ProductionPlanRequest(new("Glass", 1),
            new ProductionInventory(Inventory().Bank, currencyBalances: new Dictionary<string, long> { [gold] = 940 }),
            [smelt.Wrapper], [smelt.Definition], [craftsman], shopPurchases: [SandPurchase], upgradeRoutes: retained)).Expected;
        Equal("Craftsman", Child(manual, sand).Gathering!.ActivityId);
        var thievingGaps = Child(manual, sand).DataGaps;
        Equal(true, thievingGaps.Any(gap => gap.Reason == ProductionPlanLabels.ThievingDamageGap));
        Equal(false, ProductionPlanLabels.WithoutThievingDamage(thievingGaps).Any());
        Equal<string?>(null, ProductionPlanLabels.SummarizeTimings(manual).TotalTooltip);
        Equal<decimal?>(936, Child(Plan(4, craftsman, SandPurchase), gold).UnresolvedQuantity);
        Equal<TimeSpan?>(TimeSpan.Zero, Plan(940, untimed, SandPurchase).TotalDuration);
        Equal<TimeSpan?>(TimeSpan.Zero, Plan(4, untimed, SandPurchase).TotalDuration);

        var capped = SandPurchase with { RemainingPurchases = 40 };
        var mixed = Plan(940, craftsman, capped);
        Equal<decimal?>(200, mixed.ShopPurchase!.GoldCost);
        Equal<decimal?>(40, mixed.Ingredients![0].RequiredQuantity);
        Equal<decimal?>(148, mixed.Ingredients[1].RequiredQuantity);
        Equal("Craftsman", mixed.Ingredients[1].Gathering!.ActivityId);
        Equal("Times exclude untimed acquisition, including manual shop transactions.",
            ProductionPlanLabels.SummarizeTimings(FullPlan(940, craftsman, capped)).TotalTooltip);
        Equal(true, mixed.TotalDuration < Plan(940, craftsman, SandPurchase with { IsUnlocked = false }).TotalDuration);
        var cappedUnfunded = Plan(4, craftsman, capped);
        Equal<decimal?>(196, Child(cappedUnfunded.Ingredients![0], gold).UnresolvedQuantity);
        Equal<decimal?>(148, cappedUnfunded.Ingredients[1].RequiredQuantity);

        var walletLimited = Plan(102, craftsman, SandPurchase);
        Equal<decimal?>(940, walletLimited.ShopPurchase!.GoldCost);
        Equal<decimal?>(838, Child(walletLimited, gold).UnresolvedQuantity);

        var bulk = SandPurchase with
        {
            PurchaseId = "Alternate Bulk Sand", RemainingPurchases = 50, Products = [new(sand, 3)], CurrencyCosts = [new(gold, 15)]
        };
        var combined = Plan(945, craftsman, capped, bulk);
        Equal<TimeSpan?>(TimeSpan.Zero, combined.TotalDuration);
        Equal("Shop · 940 GP", ProductionPlanLabels.Shop(combined.ShopPurchase!));
        Equal<long?>(50, combined.Ingredients!.Single(node => node.ShopPurchase?.PurchaseId == bulk.PurchaseId).ShopPurchase!.Batches);
        Equal<long?>(38, combined.Ingredients!.Single(node => node.ShopPurchase?.PurchaseId == capped.PurchaseId).ShopPurchase!.Batches);
    }

    private static void ChainmailGearRanksBankFundedLeatherAndPreservesCowhideAllocation()
    {
        var gear = Recipe("Chainmail Gear", "Gear", 1, [new("Leather", 6_000), new("Cowhide", 1)]);
        var tanning = Recipe("Tan Leather", "Leather", 1, [new("Cowhide", 1)], interval: 500, preservation: 0);
        var stall = ThievingItemSource("Crafting Stall", "Leather", 1, null);
        ProductionChainNode Plan(double interval, bool locked = false, bool untimed = false)
        {
            var source = stall with { Cycle = untimed ? null : ((ThievingCycle)stall.Cycle!) with
                { Interval = interval, StunInterval = 0 } };
            var definition = locked ? tanning.Definition with { Requirements = new(false, []) } : tanning.Definition;
            return ProductionChainCalculator.Calculate(new ProductionPlanRequest(new("Gear", 1),
                Inventory(("Leather", 100), ("Cowhide", 4_871)), [gear.Wrapper, tanning.Wrapper],
                [gear.Definition, definition], [source]) { Model = CalculationModel.Expected }).Expected;
        }

        var mixed = Plan(2_000);
        var leather = Child(mixed, "Leather");
        Equal<decimal?>(100, leather.InventoryUsed);
        Equal<decimal?>(4_871, leather.Ingredients![0].RequiredQuantity);
        Equal<decimal?>(1_029, leather.Ingredients[1].RequiredQuantity);
        Equal("Crafting Stall", leather.Ingredients[1].Gathering!.ActivityId);
        Equal<decimal?>(0, Child(mixed, "Cowhide").AvailableStock);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(6_551.5), leather.TotalDuration);

        var faster = Plan(100);
        Equal("Crafting Stall", Child(faster, "Leather").Gathering!.ActivityId);
        Equal<decimal?>(4_871, Child(faster, "Cowhide").AvailableStock);
        Equal("Crafting Stall", Child(Plan(2_000, locked: true), "Leather").Gathering!.ActivityId);
        Equal<TimeSpan?>(null, Child(Plan(2_000, untimed: true), "Leather").TotalDuration);
    }

    private static void CrossMethodShopIncludesRecursiveCostsAndRestoresRejectedAllocations()
    {
        const string gold = "MelvorBase:GoldPieces";
        var root = Recipe("Root", "Root", 1, [new("First", 1), new("Second", 1)]);
        var token = Recipe("Token", "Token", 1, [], interval: 5_000);
        var first = new ShopPurchaseSnapshot("First listing", "First", null, [new("First", 1)], [new("Token", 1)], [new(gold, 4)], true);
        var second = new ShopPurchaseSnapshot("Second listing", "Second", null, [new("Second", 1)], [], [new(gold, 5)], true);
        var fishing = FishingSource("Fishing spot", "First", new(1_000, 1_000, 1, 0));
        ProductionChainNode Plan(params GatheringActivitySnapshot[] gathering) => ProductionChainCalculator.Calculate(new(
            new("Root", 1), new ProductionInventory(Inventory().Bank, currencyBalances: new Dictionary<string, long> { [gold] = 5 }),
            [root.Wrapper, token.Wrapper], [root.Definition, token.Definition], gathering, shopPurchases: [first, second])).Expected;

        var discarded = Plan(fishing);
        Equal("Fishing spot", Child(discarded, "First").Gathering!.ActivityId);
        Equal<decimal?>(5, Child(Child(discarded, "Second"), gold).InventoryUsed);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(1), discarded.PreparationDuration);

        var purchased = Plan(fishing with { Cycle = null });
        var selected = Child(purchased, "First");
        Equal<TimeSpan?>(TimeSpan.FromSeconds(5), selected.TotalDuration);
        Equal<decimal?>(1, Child(Child(purchased, "Second"), gold).AvailableStock);
        var funding = Child(Child(purchased, "Second"), gold);
        Equal<decimal?>(1, funding.InventoryUsed);
        Equal<decimal?>(4, funding.UnresolvedQuantity);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(5), purchased.PreparationDuration);
        Equal("Known total", ProductionPlanLabels.SummarizeTimings(purchased).TotalHeading);
    }

    private static void MixedAcquisitionCraftsNestedBankFundedIntermediates()
    {
        var staff = Recipe("Staff", "Staff", 1, [new("Orb", 10), new("Sand", 1)]);
        var orb = Recipe("Orb", "Orb", 1, [new("Glass", 3)], interval: 1_000);
        var glass = Recipe("Glass", "Glass", 1, [new("Sand", 1)], interval: 1_000);
        var craftsman = ThievingItemSource("Craftsman", "Orb", 1, null);
        var recipes = new[] { staff, orb, glass };
        ProductionChainNode Plan(double interval) => ProductionChainCalculator.Calculate(new ProductionPlanRequest(
            new("Staff", 1), Inventory(("Sand", 9)), recipes.Select(row => row.Wrapper), recipes.Select(row => row.Definition),
            [craftsman with { Cycle = ((ThievingCycle)craftsman.Cycle!) with { Interval = interval, StunInterval = 0 } }])
            { Model = CalculationModel.Expected }).Expected;

        var mixed = Plan(12_000);
        var orbs = Child(mixed, "Orb").Ingredients!;
        Equal<decimal?>(3, orbs[0].RequiredQuantity);
        Equal<decimal?>(9, Child(Child(orbs[0], "Glass"), "Sand").InventoryUsed);
        Equal<decimal?>(7, orbs[1].RequiredQuantity);
        Equal<decimal?>(0, Child(mixed, "Sand").AvailableStock);
        var fast = Plan(100);
        Equal("Craftsman", Child(fast, "Orb").Gathering!.ActivityId);
        Equal<decimal?>(9, Child(fast, "Sand").AvailableStock);
    }

    private static void ShopPackOfVialsResolvesTheWoodcuttingPotionChain()
    {
        const string potion = "MelvorBase:WoodcuttingPotionP1A";
        const string vial = "MelvorBase:EmptyVial";
        const string glass = "MelvorBase:MoltenGlass";
        const string sand = "MelvorBase:BucketofSand";
        const string gold = "MelvorBase:GoldPieces";
        const string herb = "MelvorBase:PenrilHerb";
        const string stick = "MelvorBase:Stick";
        var brew = Recipe(potion, potion, 15, [new(vial, 1), new(herb, 1), new(stick, 1)]);
        var stats = brew.Wrapper.Stats! with { Herblore = new HerbloreBrewingSnapshot(20, 1_000, 2_000, 3_000, 500) };
        var smelt = Recipe(glass, glass, 1, [new(sand, 1)], interval: 2_500);
        var craftVials = Recipe(vial, vial, 20, [new(glass, 2)], steps: 2, interval: 2_000, preservation: 0.5);

        ProductionPlanRequest Request(bool rankMet, bool craftUnlocked = false, bool noPreservation = false, bool includeCraftRoute = true) => new(
            new(potion, 645) { SourceRecipeId = potion },
            new ProductionInventory(Inventory((vial, 2), (glass, 1), (sand, 1), (herb, 43), (stick, 43)).Bank,
                currencyBalances: new Dictionary<string, long> { [gold] = 20 }),
            [brew.Wrapper with { Stats = stats }, smelt.Wrapper, craftVials.Wrapper],
            includeCraftRoute ? [brew.Definition, smelt.Definition, craftVials.Definition with { Requirements = new(craftUnlocked, []) }]
                : [brew.Definition, smelt.Definition],
            shopPurchases: [SandPurchase, VialPack with
            {
                IsUnlocked = rankMet,
                Prerequisites = rankMet ? [] : [new("Skilled Crafter", false, false, "MelvorBase:Crafting")]
            }])
        { NoPreservation = noPreservation };

        foreach (var noPreservation in new[] { false, true })
        {
            var plan = ProductionChainCalculator.Calculate(Request(true, noPreservation: noPreservation)).Expected;
            var vials = Child(plan, vial);
            Equal<long?>(3, vials.ShopPurchase!.Batches);
            Equal(true, vials.ShopPurchase.IsPack);
            Equal<decimal?>(60, vials.Outputs!.Single().Quantity);
            Equal<decimal?>(41, vials.ShortageQuantity);
            var moltenGlass = Child(vials, glass);
            Equal<decimal?>(6, moltenGlass.RequiredQuantity);
            Equal<long?>(5, moltenGlass.CraftsRequired);
            Equal<long?>(4, Child(moltenGlass, sand).ShopPurchase!.Batches);
            Equal<decimal?>(20, Child(Child(moltenGlass, sand), gold).InventoryUsed);
            Equal<TimeSpan?>(TimeSpan.FromSeconds(12.5), moltenGlass.ProductionDuration);
            Equal<TimeSpan?>(TimeSpan.FromSeconds(12.5), plan.PreparationDuration);
        }

        var locked = Child(ProductionChainCalculator.Calculate(Request(false, includeCraftRoute: false)).Expected, vial);
        Equal<long?>(3, locked.ShopPurchase!.Batches);
        Equal(true, locked.IsLocked);
        Equal("Skilled Crafter", locked.Prerequisites.Single().Description);
        Equal(false, ProductionChainCalculator.CaptureInputs(Request(false)).SequenceEqual(ProductionChainCalculator.CaptureInputs(Request(true))));
        var crafted = Child(ProductionChainCalculator.Calculate(Request(true, craftUnlocked: true)).Expected, vial);
        Equal(VialPack.PurchaseId, crafted.ShopPurchase!.PurchaseId);
    }

    private static void ShopBatchesAndWalletAreSharedBetweenBranches()
    {
        const string sand = "MelvorBase:BucketofSand";
        const string vial = "MelvorBase:EmptyVial";
        const string glass = "MelvorBase:MoltenGlass";
        const string gold = "MelvorBase:GoldPieces";
        var kit = Recipe("Kit", "Kit", 1, [new("Left", 1), new("Right", 1)]);
        var left = Recipe("Left", "Left", 1, [new(vial, 13), new(sand, 1)]);
        var right = Recipe("Right", "Right", 1, [new(vial, 7), new(sand, 2)]);
        ProductionPlanRequest Request(long cap) => new(new("Kit", 1), new ProductionInventory(Inventory((glass, 2)).Bank,
            currencyBalances: new Dictionary<string, long> { [gold] = 11 }), [kit.Wrapper, left.Wrapper, right.Wrapper],
            [kit.Definition, left.Definition, right.Definition], shopPurchases: [VialPack with { RemainingPurchases = cap }, SandPurchase]);

        var plan = ProductionChainCalculator.Calculate(Request(1)).Expected;
        var leftBranch = Child(plan, "Left");
        var rightBranch = Child(plan, "Right");
        Equal<long?>(1, Child(leftBranch, vial).ShopPurchase!.Batches);
        Equal<decimal?>(2, Child(Child(leftBranch, vial), glass).InventoryUsed);
        Equal<decimal?>(7, Child(rightBranch, vial).ProjectedSurplusUsed);
        Equal<ShopPurchaseEstimate?>(null, Child(rightBranch, vial).ShopPurchase);
        Equal<decimal?>(5, Child(Child(leftBranch, sand), gold).InventoryUsed);
        Equal<decimal?>(6, Child(Child(rightBranch, sand), gold).AvailableStock);
        Equal<decimal?>(4, Child(Child(rightBranch, sand), gold).ShortageQuantity);

        var exhausted = Child(Child(ProductionChainCalculator.Calculate(Request(0)).Expected, "Left"), vial);
        Equal<long?>(null, exhausted.ShopPurchase!.Batches);
        Equal(true, exhausted.DataGaps.Single().Reason.Contains("Shop purchase limit", StringComparison.Ordinal));
    }

    private static void ShopRankingRollsBackFailedCostsAndRespectsPinnedRecipes()
    {
        var root = Recipe("Root", "Product", 1, [new("Part", 1)]);
        var cyclic = new ShopPurchaseSnapshot("A", "Cyclic listing", null, [new("Part", 1)], [new("Token", 1), new("Part", 1)], [], true);
        var alternate = cyclic with { PurchaseId = "B", Name = "Valid listing", ItemCosts = [new("Token", 1)] };
        var gathering = new GatheringActivitySnapshot("Spot", "Part", true, 1_000, 1, 1, 0, new MiningCycle(1, 0, 0, 0));
        ProductionPlanRequest Request(GatheringActivitySnapshot? activity = null, IReadOnlyDictionary<string, string>? passive = null) =>
            new(new("Product", 1), Inventory(("Token", 1)), [root.Wrapper], [root.Definition],
                activity is null ? [] : [activity], passive, [alternate, cyclic]);

        var shop = Child(ProductionChainCalculator.Calculate(Request()).Expected, "Part");
        Equal("B", shop.ShopPurchase!.PurchaseId);
        Equal<decimal?>(1, Child(shop, "Token").InventoryUsed);
        var gathered = Child(ProductionChainCalculator.Calculate(Request(gathering)).Expected, "Part");
        Equal("B", gathered.ShopPurchase!.PurchaseId);
        var passive = Child(ProductionChainCalculator.Calculate(Request(passive: new Dictionary<string, string> { ["Part"] = "Farming" })).Expected, "Part");
        Equal("B", passive.ShopPurchase!.PurchaseId);
        var pinned = ProductionChainCalculator.Calculate(new(new("Part", 1) { SourceRecipeId = "MissingRecipe" },
            Inventory(("Token", 1)), [], [], shopPurchases: [alternate])).Expected;
        Equal<ShopPurchaseEstimate?>(null, pinned.ShopPurchase);
    }

    private static void FiremakingOptimizationCombinesThreeSlotsAndBuysPartialCoverage()
    {
        const string skill = "MelvorBase:Firemaking";
        const string potion = "MelvorBase:FiremakingPotionP1A";
        const string stone = ProductionChainCalculator.FiremakingBlackstone;
        const string tool = ProductionChainCalculator.FiremakingTinderbox;
        var (definition, wrapper) = FiremakingLog("Log", "Log");
        var profile = new FiremakingOptimizationSnapshot(3000, 1, 0, 0, 0, 0, [],
            [new(new(potion, 0, 0, true), Percent: -.25), new(new(stone, 0, 0, true), Flat: -300),
                new(new(tool, 0, 0, true), Percent: -.125)]);
        wrapper = wrapper with { Stats = wrapper.Stats! with
        { SmithingOptimization = new([], null) { Firemaking = profile, Crafting = true } } };
        var brew = Recipe("Brew", potion, 2, [new("Herb", 1)], interval: 100);
        var target = new ProductionTarget("Log", 6) { SourceSkillId = skill, SourceRecipeId = "Log", Unit = ProductionTargetUnit.CompletedCrafts };
        var plan = Budget(target, CalculationModel.NoPreservation, Inventory(("Log", 20), ("Herb", 1), (stone, 6), (tool, 6)),
            (definition, wrapper), brew);
        Equal<TimeSpan?>(TimeSpan.FromMilliseconds(100), plan.PreparationDuration);
        Equal<TimeSpan?>(TimeSpan.FromMilliseconds(12822), plan.ProductionDuration);
        Equal<decimal?>(2, Child(plan, potion).RequiredQuantity);
        Equal<decimal?>(6, Child(plan, stone).RequiredQuantity);
        Equal<decimal?>(6, Child(plan, tool).RequiredQuantity);
        var slowBrew = Recipe("Brew", potion, 2, [new("Herb", 1)], interval: 10_000);
        var ownedOnly = Budget(target, CalculationModel.NoPreservation, Inventory(("Log", 20), ("Herb", 1), (stone, 6), (tool, 6)),
            (definition, wrapper), slowBrew);
        Equal<TimeSpan?>(TimeSpan.Zero, ownedOnly.PreparationDuration);
        Equal<TimeSpan?>(TimeSpan.FromMilliseconds(14172), ownedOnly.TotalDuration);
        Equal(false, ownedOnly.Ingredients!.Any(row => row.Id == potion));
    }

    private static void FiremakingOptimizationCreditsTimedPreparationXp()
    {
        const string skill = "MelvorBase:Firemaking";
        const string potion = "MelvorBase:FiremakingPotionP1A";
        var ash = Recipe("AshBurn", "Ash", 1, [new("SpareLog", 1)], interval: 100);
        ash = (ash.Definition with { SkillId = skill }, ash.Wrapper with { EntityId = skill,
            Stats = ash.Wrapper.Stats! with { FiremakingXp = 20 } });
        var brew = Recipe("Brew", potion, 2, [new("Ash", 1)], interval: 100);
        var (definition, wrapper) = FiremakingLog("Log", "Log");
        var profile = new FiremakingOptimizationSnapshot(3000, 1, 0, 0, 0, 0, [],
            [new(new(potion, 0, 0, true), Percent: -.2)]);
        var stats = wrapper.Stats! with { SmithingOptimization = new([], null) { Firemaking = profile, Crafting = true } };
        wrapper = wrapper with { Stats = stats };
        var request = new ProductionPlanRequest(new("Log", 1) { SourceSkillId = skill },
            Inventory(("Log", 20), ("Ash", 0), ("SpareLog", 10), (potion, 0)), [wrapper, ash.Wrapper, brew.Wrapper],
            [definition, ash.Definition, brew.Definition]) { Model = CalculationModel.NoPreservation };
        var forecast = ProductionChainCalculator.ForecastLevel(request, [new("Log", "Log", 10, 0, stats, [])], 0, 20, 100)!;
        Equal<long?>(0, forecast.Plan.CraftsRequired);
        Equal<TimeSpan?>(TimeSpan.FromMilliseconds(200), forecast.Plan.TotalDuration);
    }

    private static void FiremakingFiniteSuppliesRetainTheirFinalBurn()
    {
        var (definition, wrapper) = FiremakingLog("Log", "Log");
        var phases = Enumerable.Range(0, 8).Select(mask => new FiremakingPhase(
            3000 - ((mask & 1) != 0 ? 600 : 0) - ((mask & 2) != 0 ? 500 : 0) - ((mask & 4) != 0 ? 100 : 0),
            (mask & 1) != 0 ? 1 : 0, 0, [])).ToArray();
        var supply = new FiremakingSupplySnapshot(
            [new("MelvorBase:FiremakingPotionP2B", 1, 0, true), new("MelvorBase:Blackstone", 1, .5, true),
                new("MelvorBase:ShadowflameTinderbox", 3, 0, true)], phases);
        wrapper = wrapper with { Stats = wrapper.Stats! with { FiremakingSupply = supply } };
        var target = new ProductionTarget("Log", 4)
        { Unit = ProductionTargetUnit.CompletedCrafts, SourceSkillId = "MelvorBase:Firemaking", SourceRecipeId = "Log" };
        var inventory = Inventory(("Log", 100));
        var plan = Budget(target, CalculationModel.Expected, inventory, (definition, wrapper));
        Equal<long?>(4, plan.CraftsRequired);
        Equal<TimeSpan?>(TimeSpan.FromMilliseconds(10100), plan.ProductionDuration);
        Equal<decimal?>(3, Child(plan, "Log").RequiredQuantity);
        var method = new ProductionChainCalculator.LevelRecipe("Log", "Log", 10, 0, wrapper.Stats, []);
        var level = ProductionChainCalculator.ForecastLevel(
            new(target, inventory, [wrapper], [definition]), [method], 0, 40, 100);
        Equal<TimeSpan?>(TimeSpan.FromMilliseconds(10100), level?.Plan.ProductionDuration);
    }

    private static void FiremakingFiniteRewardKeepsWholeLotStoppingTime()
    {
        Check("Cinder", 1, 16, .005, .08, 16000, 15520, 50);
        Check("Cinder", 5, 16, .005, .08, 16000, 15520, 100);
        Check("Soot", 1094, 6, .25, .08, 14000, 13580, 2);
        // A longer mixed setup must still retain the whole-lot stationary count
        // when only the timer and the depletion boundaries change.
        Check("Soot", 1094, 6, .25, .08, 14000, 13580, 400, twoSlots: true);

        static void Check(string item, int target, int lot, double chance, double doubling,
            int interval, int assisted, long charges, bool twoSlots = false)
        {
            var (definition, wrapper) = Recipe("Burn", item, lot, [new("Log", 1)], interval: interval, chance: chance);
            var ordinary = wrapper.Stats! with { RawDoubling = doubling };
            var products = ordinary.Products!;
            var phases = twoSlots
                ? new FiremakingPhase[] { new(interval, 0, doubling, products), new(assisted, 0, doubling, products),
                    new(interval - 100, 0, doubling, products), new(assisted - 100, 0, doubling, products) }
                : [new(interval, 0, doubling, products), new(assisted, 0, doubling, products)];
            FiremakingCharge[] supplies = twoSlots
                ? [new("Potion", charges, .08, true), new("Tool", 200, 0, true)]
                : [new("Potion", charges, .08, true)];
            var finite = ordinary with { FiremakingSupply = new(supplies, phases) };
            var inventory = Inventory(("Log", 100_000));
            var objective = new ProductionTarget(item, target) { SourceRecipeId = definition.RecipeId };
            var baseline = Budget(objective, CalculationModel.NoPreservation, inventory, (definition, wrapper with { Stats = ordinary }));
            var result = Budget(objective, CalculationModel.NoPreservation, inventory, (definition, wrapper with { Stats = finite }));
            Equal(baseline.CraftsRequired, result.CraftsRequired);
            Equal(true, result.ProductionDuration < baseline.ProductionDuration);
            var maximumSaving = TimeSpan.FromMilliseconds(Math.Ceiling(charges / .92) * (interval - assisted) +
                (twoSlots ? 200 * 100 : 0));
            Equal(true, baseline.ProductionDuration - result.ProductionDuration <= maximumSaving);
            if (target <= lot)
            {
                var coverage = Math.Ceiling(charges / .92);
                var expectedBoosted = (1 - Math.Pow(1 - chance, coverage)) / chance;
                Equal<long?>(200, result.CraftsRequired);
                Equal(true, Math.Abs(result.ProductionDuration!.Value.TotalMilliseconds -
                    (interval / chance - expectedBoosted * (interval - assisted))) < .001);
            }
        }
    }

    private static void FiremakingFiniteFireflyLotsFollowTheCompletedTimer()
    {
        var (definition, wrapper) = Recipe("Willow/event/Fireflies", "Firefly", 16, [new("Willow Log", 1)],
            interval: 8000, chance: .5);
        definition = definition with { IsFiremakingEventAcquisition = true };
        var finite = new FiremakingSupplySnapshot([new("Potion", 1, 0, true)],
            [new(8000, 0, 0, [new("Firefly", 16, .5)]), new(7000, 0, 0, [new("Firefly", 14, .5)])], true);
        wrapper = wrapper with { Stats = wrapper.Stats! with { FiremakingSupply = finite } };
        var plan = Budget(new("Firefly", 16), CalculationModel.Expected, Inventory(("Willow Log", 100)), (definition, wrapper));
        Equal<TimeSpan?>(TimeSpan.FromSeconds(23), plan.ProductionDuration);

        var ash = Recipe("AshBurn", "Ash", 1, [new("Log", 1)], interval: 3000);
        var blackstone = new FiremakingSupplySnapshot([new("Blackstone", 1, 0, true)],
            [new(3000, 0, 0, [new("Ash", 1, 1)]), new(2500, 0, 1, [new("Ash", 1, 1)])]);
        ash = (ash.Definition, ash.Wrapper with { Stats = ash.Wrapper.Stats! with { FiremakingSupply = blackstone } });
        var reward = Budget(new("Ash", 2), CalculationModel.Expected, Inventory(("Log", 100)), ash);
        Equal<TimeSpan?>(TimeSpan.FromMilliseconds(2500), reward.ProductionDuration);
        Equal<long?>(1, reward.CraftsRequired);
    }

    private static void FiremakingBurnRecipeCountsBurnsAndGathersMissingLogs()
    {
        const string log = "MelvorBase:NormalLog";
        const string firemaking = "MelvorBase:Firemaking";
        var (definition, wrapper) = FiremakingLog(log, "Normal Log");
        var tree = new GatheringActivitySnapshot("MelvorBase:NormalTree", log, true, 1_000, 1, 1, 0,
            new WoodcuttingCycle(3, 0, 0, 0));
        var target = new ProductionTarget(log, 4)
        {
            Unit = ProductionTargetUnit.CompletedCrafts, SourceSkillId = firemaking, SourceRecipeId = log
        };
        ProductionPlanRequest Request(bool noPreservation) => new(target, Inventory((log, 1)), [wrapper], [definition], [tree])
        { NoPreservation = noPreservation };

        var plan = ProductionChainCalculator.Calculate(Request(false)).Expected;
        Equal(log, plan.Id);
        Equal(log, plan.RecipeId);
        Equal<long?>(4, plan.CraftsRequired);
        Equal<decimal?>(0, plan.InventoryUsed);
        var logs = Child(plan, log);
        Equal<decimal?>(2.5m, logs.RequiredQuantity);
        Equal<decimal?>(1, logs.InventoryUsed);
        Equal<long?>(2, logs.Gathering!.CyclesRequired);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(6), plan.PreparationDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(12), plan.ProductionDuration);
        Equal("Remaining 4 burns", ProductionPlanLabels.RemainingBurns(4));
        Equal("Remaining 1 burn", ProductionPlanLabels.RemainingBurns(1));

        var fullCost = ProductionChainCalculator.Calculate(Request(true)).Expected;
        Equal(plan.CraftsRequired, fullCost.CraftsRequired);
        Equal(plan.ProductionDuration, fullCost.ProductionDuration);
        Equal<decimal?>(4, Child(fullCost, log).RequiredQuantity);
        Equal<long?>(3, Child(fullCost, log).Gathering!.CyclesRequired);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(21), fullCost.TotalDuration);
    }

    private static void FiremakingItemGainedUsesEffectiveChanceOnce()
    {
        const string ash = "MelvorBase:Ash";
        var normal = FiremakingLog("MelvorBase:NormalLog", "Normal Log");
        var oak = FiremakingLog("MelvorBase:OakLog", "Oak Log");
        var target = new ProductionTarget(ash, 6) { SourceSkillId = "MelvorBase:Firemaking", SourceRecipeId = oak.Definition.RecipeId };
        ProductionPlanRequest Request(double effectiveAshChance)
        {
            var effective = oak.Wrapper.Stats! with { Products = [new(ash, 2, effectiveAshChance), new("MelvorBase:Charcoal", 2, 0.1)] };
            return new(target, Inventory((ash, 1_000), (oak.Definition.RecipeId, 100)),
                [normal.Wrapper, oak.Wrapper with { Stats = effective }], [normal.Definition, oak.Definition]);
        }

        var unmodified = Request(0.25);
        // Change only the effective snapshot chance. The planner does not infer its modifier source.
        var boosted = Request(0.5);
        Equal(false, ProductionChainCalculator.CaptureInputs(unmodified).SequenceEqual(ProductionChainCalculator.CaptureInputs(boosted)));
        Equal<long?>(9, ProductionChainCalculator.Calculate(unmodified).Expected.CraftsRequired);
        var result = ProductionChainCalculator.Calculate(boosted);
        Equal(oak.Definition.RecipeId, result.Expected.RecipeId);
        Equal<long?>(5, result.Expected.CraftsRequired);
        Equal<decimal?>(0, result.Expected.InventoryUsed);
        Equal<decimal?>(6.75m, result.Expected.Outputs!.Single(output => output.ItemId == ash).Quantity);
        Equal<decimal?>(1.35m, result.Expected.Outputs!.Single(output => output.ItemId == "MelvorBase:Charcoal").Quantity);
        Equal<decimal?>(3m, Child(result.Expected, oak.Definition.RecipeId).RequiredQuantity);
        Equal<long?>(null, result.Conservative.CraftsRequired);
    }

    private static void DependencyCollectionRetainsEffectiveAndRecursiveAlternatives()
    {
        var ordinary = Recipe("Soup", "Soup", 1, [new("Fish", 1), new("Pack", 1)]);
        var unusual = Recipe("Alternative", "Other", 1, [new("Oil", 1)]);
        var changed = unusual.Wrapper with
        {
            Stats = unusual.Wrapper.Stats! with { Products = [new("Soup", 1, 1)] }
        };
        var token = Recipe("Make token", "Token", 1, [new("Ore", 1)]);
        var unrelated = Recipe("Unrelated", "Cloth", 1, [new("Thread", 1)]);
        var fixedBurn = Recipe("Burn exactly", "Ash", 1, [new("Log", 1)]);
        var bait = new FishingBaitSupply("Bait", 2, 1, new(2_000, 2_000, 1, 0));
        var fish = FishingSource("Fish spot", "Fish", new(1_000, 1_000, 1, 0), bait: bait);
        var locked = fish with { ActivityId = "Locked spot", IsAvailable = false };
        ShopPurchaseSnapshot[] shops = [new("Buy pack", "Pack", null, [new("Pack", 1)], [new("Token", 1)], [new("GP", 3)], true, 2)];
        var balances = new Dictionary<string, long> { ["Ore"] = 2, ["Bait"] = 2, ["Fish"] = 0, ["Pack"] = 0,
            ["Token"] = 0, ["Oil"] = 0, ["Thread"] = 1 };
        var wallet = new Dictionary<string, long> { ["GP"] = 6, ["Other Currency"] = 1 };
        var broad = new ProductionPlanRequest(new("Soup", 2), new(null, wallet, balances),
            [ordinary.Wrapper, changed, token.Wrapper, unrelated.Wrapper, fixedBurn.Wrapper],
            [ordinary.Definition, unusual.Definition, token.Definition, unrelated.Definition, fixedBurn.Definition],
            [fish, locked], shopPurchases: shops);
        var deps = ProductionChainCalculator.CollectDependencies(broad,
            [new("Action counter", 1) { Unit = ProductionTargetUnit.CompletedCrafts, SourceRecipeId = "Burn exactly" }],
            ["Future ingredient"], ["Prayer"])!;
        Equal(true, deps.Recipes.SetEquals(["Soup", "Alternative", "Make token", "Burn exactly"]));
        Equal(true, deps.Items.SetEquals(["Soup", "Action counter", "Log", "Fish", "Pack", "Oil", "Token", "Ore", "Bait", "Future ingredient"]));
        Equal(true, deps.Currencies.SetEquals(["GP", "Prayer"]));
        var sliced = ProductionChainCalculator.ScanDependencies(
            [broad.Target, new("Action counter", 1) { Unit = ProductionTargetUnit.CompletedCrafts, SourceRecipeId = "Burn exactly" }],
            ["Future ingredient"], ["Prayer"], broad.RecipeDefinitions!, broad.Recipes!, [fish, locked], shops).ToArray();
        Equal(true, sliced.Take(sliced.Length - 1).All(step => step is null));
        Equal(true, sliced.Length > broad.RecipeDefinitions!.Count + broad.Recipes!.Count);
        Equal(true, sliced[^1]!.Items.SetEquals(deps.Items));
        Equal(true, sliced[^1]!.Currencies.SetEquals(deps.Currencies));
        Equal(true, sliced[^1]!.Recipes.SetEquals(deps.Recipes));
        var targeted = new ProductionPlanRequest(broad.Target,
            new(null, wallet.Where(x => deps.Currencies.Contains(x.Key)).ToDictionary(),
                balances.Where(x => deps.Items.Contains(x.Key)).ToDictionary()),
            broad.Recipes!.Where(x => deps.Recipes.Contains(x.RecipeId)),
            broad.RecipeDefinitions!.Where(x => deps.Recipes.Contains(x.RecipeId)),
            broad.GatheringSources!.Where(x => deps.Items.Contains(x.Key)).SelectMany(x => x), shopPurchases: shops);
        Equal<long?>(0, targeted.Inventory.GetItemQuantity("Fish"));
        Equal<long?>(null, targeted.Inventory.GetItemQuantity("Future ingredient"));
        Equal(System.Text.Json.JsonSerializer.Serialize(ProductionChainCalculator.Calculate(broad)),
            System.Text.Json.JsonSerializer.Serialize(ProductionChainCalculator.Calculate(targeted)));
        Equal<ProductionChainCalculator.ProductionDependencies?>(null, ProductionChainCalculator.CollectDependencies(
            broad, [new("Upgrade", 1) { ItemUpgradeId = "Install" }], [], []));
    }

    private static void ProgressionThresholdsRetainWholeActionCarryover()
    {
        var thresholds = Progression.Boundaries([null, 11, 10, 10, 14, 20], 8, 20);
        Equal(true, thresholds.SequenceEqual([10d, 11, 14]));
        Equal<double?>(10, Progression.NextBoundary(thresholds, 8, 20));
        Equal(1L, Progression.ActionsToReach(8, 10, 3.5, 100));
        var carried = Progression.CarryXp(8, 3.5, 1);
        Equal(11.5, carried);
        Equal<double?>(14, Progression.NextBoundary(thresholds, carried, 20));
        Equal<double?>(null, Progression.NextBoundary(thresholds, 11, 14));
        Equal<double?>(14, Progression.UnlockXp([new(false, false, null), new(true, false, 11), new(false, false, 14)]));
        Equal<double?>(null, Progression.UnlockXp([new(false, false, null), new(false, false, 14)]));
    }

    private static void ProgressionProfilesChangeAfterCompletingBoundaryAction()
    {
        var method = new ProgressionMethod<(int Duration, int Supplies)>("Training", 8, new(3.5, (10, 1)),
            [new(11, new(4, (5, 2))), new(10, new(3, (8, 1)))]);
        Equal<TrainingBlock<(int, int)>?>(null, method.NextBlock(7, 19, 20, 100));
        var first = method.NextBlock(8, 19, 20, 100)!.Value;
        var initial = new ProgressionCheckpoint<int>(8, 3);
        var afterFirst = new ProgressionCheckpoint<int>(first.Step.EndXp, initial.Ledger - first.Effective.Supplies);
        var second = method.NextBlock(afterFirst.Xp, 19, 20, 100,
            availableActions: afterFirst.Ledger / method.At(afterFirst.Xp).Effective.Supplies)!.Value;
        var steps = new[] { first.Step, second.Step };
        Equal(true, steps.SequenceEqual([new("Training", 1, 8, 11.5), new("Training", 1, 11.5, 15.5)]));
        Equal((10, 1), first.Effective);
        Equal((5, 2), second.Effective);
        Equal(3, initial.Ledger);
        Equal<TrainingBlock<(int, int)>?>(null, method.NextBlock(second.Step.EndXp, 19, 20, 100, availableActions: 0));
        Equal(19d, method.NextBlock(second.Step.EndXp, 19, 19, 100)!.Value.Step.EndXp);
    }

    private static void CookingProgressionUsesSuccessfulXpAndProjectedProficiency()
    {
        var method = CookLevel("Fish", "Raw", 3.5, 0, 0, 69);
        var plan = ProductionChainCalculator.ForecastCookingLevel(
            new(new("Raw", 1), Inventory(("Raw", 100)), [], []), [method], [new(1, 0), new(2, 10)],
            8, 17, 30, useBankedMaterials: true)!;
        Equal(3L, plan.Steps.Single().Actions);
        Equal(18.5, plan.Steps.Single().EndXp);
        Equal(true, Math.Abs(2 + 2 / (70d / 138) - plan.Plan.ProductionDuration!.Value.TotalSeconds) < .000001);
    }

    private static void CookingOptionalConsumablesCompareCompleteRoutes()
    {
        var mitts = new ProductionChainCalculator.CookingSupply(ProductionChainCalculator.CookingMitts, 0, 30);
        var potion = new ProductionChainCalculator.CookingSupply(ProductionChainCalculator.CookingPotion, 0, 15, .2);
        var meal = Recipe("Cook", "Meal", 1, [new("Raw", 1)], interval: 1_000);
        var method = CookLevel("Cook", "Raw", 5, 0, 0, 69) with { OptionalSupplies = [mitts, potion] };
        var stock = Inventory(("Raw", 2_000), ("Fur", 100), (potion.Id, 100));
        ProductionPlanRequest Make(int craftMs, bool optional)
        {
            var craft = Recipe("MakeMitts", mitts.Id, 25, [new("Fur", 1)], interval: craftMs);
            var effective = meal.Wrapper with { Stats = meal.Wrapper.Stats! with
            {
                Cooking = new(.5, 0) { Optimization = optional ? new(0, 69, [mitts, potion]) : null }
            } };
            return new(new("Meal", 100) { SourceRecipeId = "Cook" }, stock,
                [effective, craft.Wrapper], [meal.Definition, craft.Definition]);
        }

        var baseline = ProductionChainCalculator.Calculate(Make(1_000, false)).Expected;
        var cheap = ProductionChainCalculator.Calculate(Make(1_000, true)).Expected;
        var expensive = ProductionChainCalculator.Calculate(Make(100_000, true)).Expected;
        Equal(true, cheap.TotalDuration < expensive.TotalDuration && expensive.TotalDuration < baseline.TotalDuration);
        Console.WriteLine($"Cooking procurement fixture: {baseline.TotalDuration} / {cheap.TotalDuration} / {expensive.TotalDuration}; " +
            string.Join(", ", cheap.Ingredients!.Where(node => node.ManualCookingSupply).Select(node => node.Id)));
        Equal(2, cheap.Ingredients!.Count(node => node.ManualCookingSupply));
        Equal(false, expensive.Ingredients!.Any(node => node.Id == mitts.Id));
        var noPotion = method with { OptionalSupplies = [mitts] };
        var ordinary = ProductionChainCalculator.ForecastCookingLevel(Make(1_000, false), [method with { OptionalSupplies = [] }],
            [new(1, 0)], 0, 500, 1_000)!;
        var level = ProductionChainCalculator.ForecastCookingLevel(Make(1_000, true), [noPotion],
            [new(1, 0)], 0, 500, 1_000)!;
        Equal(true, level.Plan.TotalDuration < ordinary.Plan.TotalDuration);
        Equal(ordinary.BankedXp, level.BankedXp);
        Equal(true, level.Steps.SelectMany(step => step.Materials).Any(node => node.Id == mitts.Id && node.ManualCookingSupply));

        var rabbit = new GatheringActivitySnapshot("Rabbit", "Fur", true, null, 50, null, null,
            ChickenHunt with { RawSurveySuccessChance = 1, RawTrappingSuccessChance = 1, TrapItemId = null, TraplessEnabled = true });
        ProductionPlanRequest HuntingRequest(int count, bool enabled, Action<int, int, int>? measured = null)
        {
            var source = Make(1_000, enabled);
            return new(new("Meal", count) { SourceRecipeId = "Cook" }, Inventory(("Raw", 100_000), (potion.Id, 100)),
                source.Recipes, source.RecipeDefinitions, [rabbit]) { CookingOptimizationMeasured = measured };
        }
        var hunting = ProductionChainCalculator.Calculate(HuntingRequest(1000, true)).Expected;
        Equal(true, Child(hunting, mitts.Id).Ingredients?.Any(node => node.Id == "Fur" && node.Gathering is not null) == true);

        foreach (var count in new[] { 100, 1000 })
        foreach (var enabled in new[] { false, true })
        {
            (int Candidates, int ResolverCalls, int CacheHits) stats = default;
            var request = HuntingRequest(count, enabled, (candidates, resolves, hits) => stats = (candidates, resolves, hits));
            Measure(() => ProductionChainCalculator.Calculate(request), $"synthetic production {count}, optional={enabled}", () => stats);
        }

        var fish = method with { Recipe = method.Recipe with { Xp = 1000 } };
        const double level99 = 13_034_431;
        var thresholds = Enumerable.Range(1, 99).Select(rank =>
            new ProductionChainCalculator.CookingLevelThreshold(rank, (rank - 1) * level99 / 98)).ToArray();
        foreach (var enabled in new[] { false, true })
        {
            (int Candidates, int ResolverCalls, int CacheHits) stats = default;
            var request = HuntingRequest(1000, enabled, (candidates, resolves, hits) => stats = (candidates, resolves, hits));
            var training = enabled ? fish : fish with { OptionalSupplies = [] };
            Measure(() => ProductionChainCalculator.ForecastCookingLevel(request, [training], thresholds, 0, level99,
                level99), $"synthetic Level 99, optional={enabled}", () => stats);
        }

        var cash = new ProductionInventory(null, currencyBalances: new Dictionary<string, long> { ["GP"] = 0 },
            itemBalances: new Dictionary<string, long> { ["Raw"] = 2000 });
        var offered = Make(1_000, true);
        var unfunded = new ProductionPlanRequest(offered.Target, cash, offered.Recipes, offered.RecipeDefinitions,
            shopPurchases: [new("PotionShop", "Potion", null, [new(potion.Id, 100)], [], [new("GP", 5)], true)]);
        Equal(baseline.TotalDuration, ProductionChainCalculator.Calculate(unfunded).Expected.TotalDuration);

        static void Measure(Action calculate, string name, Func<(int Candidates, int ResolverCalls, int CacheHits)> stats)
        {
            calculate();
            var start = Stopwatch.GetTimestamp();
            var bytes = GC.GetAllocatedBytesForCurrentThread();
            for (var sample = 0; sample < 7; sample++)
                calculate();
            var elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds / 7;
            var allocated = (GC.GetAllocatedBytesForCurrentThread() - bytes) / (7 * 1024d);
            Console.WriteLine($"Cooking {name}: {elapsed:F2} ms, {allocated:F1} KiB/evaluation, optional work {stats()}.");
        }
    }

    private static void CookingOptionalBudgetRetainsCompleteIncumbent()
    {
        var work = new ProductionChainCalculator.OptionalSearchLimit(2);
        string? Evaluate(string candidate)
        {
            work.Visit();
            return candidate;
        }
        var winner = ProductionChainCalculator.CompareOptional("baseline",
            new Func<string, string?>[] { _ => Evaluate("fast"), _ => Evaluate("slower"), _ => Evaluate("x") },
            result => TimeSpan.FromSeconds(result.Length));
        Equal("fast", winner);
        Equal(2, work.ResolverCalls);
    }

    private static void CookingAdaptiveBudgetReservesCompletionAndSharesWork()
    {
        var work = ProductionChainCalculator.OptionalSearchLimit.Adaptive(default);
        work.Resume();
        Equal(true, work.TryBeginCandidate(false, .20));
        for (var i = 0; i < 240; i++)
            work.GatheringMiss();
        work.EndCandidate(true, true);
        Equal(false, work.TryBeginCandidate(false, .20));
        Equal(true, work.TryBeginCandidate(true, .20));
        work.NumericalMiss(100_000);
        work.Visit();
        work.EndCandidate(true, true);
        Equal(false, work.TryBeginCandidate(true, .001));
        work.Pause();
        var initial = work.Measurement();
        work.Resume();
        work.CacheMiss();
        work.Pause();
        var aggregate = work.Measurement();
        Equal(initial.Units + 1, aggregate.Units);
        Equal(2, aggregate.Completed);
        Equal(2, aggregate.Improved);
        Equal(2, aggregate.Deferred);
        Equal(1, aggregate.NumericalMisses);
        Equal(240, aggregate.GatheringMisses);
        Equal(true, aggregate.AllocatedBytes >= initial.AllocatedBytes);
    }

    private static void CookingCarrotCakeCreditsFiniteMittsWithPartialPreparation()
    {
        const string mitts = ProductionChainCalculator.CookingMitts;
        var cake = Recipe("CarrotCake", "CarrotCake", 1, [new("CakeBase", 1), new("Carrot", 8)],
            interval: 3000, doubling: .05, preservation: .11);
        var cakeBase = Recipe("MakeBase", "CakeBase", 1, [new("Flour", 1)], interval: 1000);
        ProductionChainNode Forecast(int equipped, int bank, bool profile, double bonus = 30, double slotPreservation = 0,
            int fur = 0, int mittInterval = 3000, bool competing = false, int baseInterval = 1000,
            bool recursive = false, int backgroundProficiency = 0)
        {
            var stats = cake.Wrapper.Stats! with
            {
                Cooking = new(ProductionChainCalculator.CookingSuccess(236 + backgroundProficiency + (equipped > 0 ? bonus : 0), 340), .50)
                { Optimization = profile ? new(236 + backgroundProficiency, 340, [new(mitts, equipped, bonus, slotPreservation)]) : null }
            };
            var mittRecipe = Recipe("MakeMitts", mitts, 25, [new("RabbitFur", 1)], interval: mittInterval,
                steps: 2, doubling: .04, preservation: .02, skip: .06);
            var baseRecipe = competing ? Recipe("MakeBase", "CakeBase", 1000, [new("RabbitFur", 1)]) :
                baseInterval == 1000 ? cakeBase : Recipe("MakeBase", "CakeBase", 1, [new("Flour", 1)], interval: baseInterval);
            var request = new ProductionPlanRequest(new("CarrotCake", 6679) { SourceRecipeId = "CarrotCake", SourceSkillId = "MelvorBase:Cooking" },
                Inventory(("Flour", 30_000), (mitts, bank), ("Carrot", 0), ("RabbitFur", fur), ("ReinforcedSnare", 40)),
                [cake.Wrapper with { EntityId = "MelvorBase:Cooking", Stats = stats }, baseRecipe.Wrapper, mittRecipe.Wrapper],
                [cake.Definition, baseRecipe.Definition, mittRecipe.Definition],
                gatheringActivities: recursive ? [new("BushlandRabbit", "RabbitFur", true, null, 5, null, null,
                    ChickenHunt with
                    {
                        RawSurveyInterval = 0, RawSurveySuccessChance = 1, TrackingSteps = (0, 0),
                        RawTrappingSuccessChance = 1, TrappingInterval = (40_000, 40_000),
                        TrapItemId = "ReinforcedSnare", RawTrapPreservation = 0
                    })] : null,
                passiveSources: new Dictionary<string, string> { ["Carrot"] = "Farming" })
            { Model = CalculationModel.Expected };
            return ProductionChainCalculator.Calculate(request).Expected;
        }

        var ordinary = Forecast(0, 0, false);
        var legacy = Forecast(3650, 0, false);
        var equipped = Forecast(3650, 0, true);
        var owned = Forecast(0, 3650, true);
        // Independently enumerated binomial tails: 8,722 ordinary attempts reserve 6,983
        // sets, while the two fixed phases need 8,423 attempts and 6,893 sets.
        Equal<decimal?>(6983, Child(ordinary, "CakeBase").RequiredQuantity);
        Equal<decimal?>(6893, Child(equipped, "CakeBase").RequiredQuantity);
        Equal<decimal?>(6893, Child(owned, "CakeBase").RequiredQuantity);
        Equal<decimal?>(6983, Child(Forecast(0, 0, true), "CakeBase").RequiredQuantity);
        Equal<decimal?>(6983, Child(Forecast(3650, 0, true, bonus: 0), "CakeBase").RequiredQuantity);
        // Independent binomial tails with 8% charge preservation bound coverage to
        // 3,914Ã¢â‚¬â€œ4,024 attempts and require 6,888 sets after reserving coverage risk.
        Equal<decimal?>(6888, Child(Forecast(3650, 0, true, slotPreservation: .08), "CakeBase").RequiredQuantity);
        Equal<TimeSpan?>(null, equipped.TotalDuration);
        Equal(true, equipped.ProductionDuration > legacy.ProductionDuration && equipped.ProductionDuration < ordinary.ProductionDuration);
        Equal(equipped.ProductionDuration, owned.ProductionDuration);
        Equal(3650L, Child(equipped, mitts).CookingEquipped);
        Equal<decimal?>(3650, Child(owned, mitts).InventoryUsed);
        Equal<decimal?>(0, Child(owned, mitts).ShortageQuantity);
        Equal(Child(equipped, "Carrot").RequiredQuantity, Child(owned, "Carrot").RequiredQuantity);
        var extra = Forecast(0, 3650, true, fur: 61);
        Equal<decimal?>(5175, Child(extra, mitts).RequiredQuantity);
        Equal<decimal?>(1525, Child(extra, mitts).ShortageQuantity);
        Equal<decimal?>(61, Child(Child(extra, mitts), "RabbitFur").InventoryUsed);
        Equal<decimal?>(3650, Child(Forecast(0, 3650, true, fur: 61, mittInterval: 30_000), mitts).RequiredQuantity);
        var sharedFur = Forecast(0, 3650, true, fur: 61, competing: true);
        var sharedOwned = Forecast(0, 3650, true, fur: 61, competing: true, mittInterval: 30_000);
        var sharedMitts = Child(sharedFur, mitts);
        var sharedBases = Child(sharedFur, "CakeBase");
        Equal<decimal?>(4794, sharedMitts.RequiredQuantity);
        Equal<decimal?>(46, Child(sharedMitts, "RabbitFur").InventoryUsed);
        Equal<decimal?>(7, Child(sharedBases, "RabbitFur").InventoryUsed);
        Equal<decimal?>(3650, Child(sharedOwned, mitts).RequiredQuantity);
        Equal(true, sharedFur.ProductionDuration + sharedMitts.TotalDuration + sharedBases.TotalDuration <
            sharedOwned.ProductionDuration + Child(sharedOwned, "CakeBase").TotalDuration);
        Equal(true, Child(sharedFur, "Carrot").RequiredQuantity <= Child(sharedOwned, "Carrot").RequiredQuantity);
        var expensiveBase = Forecast(3650, 0, true, fur: 61, baseInterval: 120_000);
        Equal<decimal?>(5175, Child(expensiveBase, mitts).RequiredQuantity);
        var fullBanked = Forecast(0, 3650, true, fur: 61, baseInterval: 120_000, recursive: true);
        var fullEquipped = Forecast(3650, 0, true, fur: 61, baseInterval: 120_000, recursive: true);
        foreach (var route in new[] { fullBanked, fullEquipped })
        {
            Equal<decimal?>(7935, Child(route, mitts).RequiredQuantity);
            Equal<long?>(7767, route.CraftsRequired);
            Equal<decimal?>(4285, Child(route, mitts).ShortageQuantity);
            Equal("BushlandRabbit", Child(Child(route, mitts), "RabbitFur").Gathering?.ActivityId);
        }
        var duplicate = ProductionChainCalculator.CookingCoverage([new(mitts, 0, 30)], Inventory((mitts, 3650)),
            5175, (_, _) => 1525).Select(setup => setup.Single().Equipped).ToArray();
        Equal(true, duplicate.Take(2).SequenceEqual([3650, 5175]));
        Equal(true, duplicate.Skip(2).Any(count => count > 3650 && count < 5175));
        Equal(duplicate.Length, duplicate.Distinct().Count());
        var potionBanked = Forecast(0, 3650, true, backgroundProficiency: 20);
        var potionEquipped = Forecast(3650, 0, true, backgroundProficiency: 20);
        foreach (var route in new[] { potionBanked, potionEquipped })
        {
            Equal<decimal?>(3650, Child(route, mitts).RequiredQuantity);
            Equal<long?>(7669, route.CraftsRequired);
        }
        Equal(potionBanked.ProductionDuration, potionEquipped.ProductionDuration);
        Equal(Child(potionBanked, "Carrot").RequiredQuantity, Child(potionEquipped, "Carrot").RequiredQuantity);
    }

    private static void CookingPotionFamilySharesSlotsAndUsesOwnedStock()
    {
        const string mitts = ProductionChainCalculator.CookingMitts;
        const string p2b = "MelvorBase:CookingPotionP2B";
        var ids = ProductionChainCalculator.CookingPotionIds;
        int[][] bonuses = [[15, 0, 0], [30, 0, 0], [15, 20, 0], [30, 20, 0], [30, 40, 0], [30, 20, 50]];
        var stock = Inventory(ids.Select(id => (id, 25_359)).Append((mitts, 3650)).ToArray());
        for (var category = 0; category < 3; category++)
        {
            var options = ids.Select((id, index) => new ProductionChainCalculator.CookingSupply(id, 0, bonuses[index][category]))
                .Where(option => option.Proficiency > 0).Append(new(mitts, 0, 30)).ToArray();
            var setups = ProductionChainCalculator.CookingCoverage(options, stock, 8530).ToArray();
            Equal(category == 0 ? 6 : category == 1 ? 4 : 1, setups.Where(setup => setup.Length == 2)
                .Select(setup => setup.Single(supply => ProductionChainCalculator.IsCookingPotion(supply.Id)).Id).Distinct().Count());
            Equal(true, setups.All(setup => setup.Count(supply => ProductionChainCalculator.IsCookingPotion(supply.Id)) <= 1));
        }

        var cake = Recipe("CarrotCake", "CarrotCake", 1, [new("Flour", 1)],
            interval: 3000, doubling: .05, preservation: .11);
        var potion = Recipe("BrewP2B", p2b, 15, [new("CarrotCake", 1)], unlocked: false);
        ProductionChainNode Plan(int bankedPotion, bool locked, int equippedMitts = 0, int equippedPotion = 0,
            bool competing = false)
        {
            var stats = cake.Wrapper.Stats! with
            {
                Cooking = new(ProductionChainCalculator.CookingSuccess(236 + (equippedMitts > 0 ? 30 : 0) +
                    (equippedPotion > 0 ? 20 : 0), 340), .50)
                {
                    Optimization = new(236, 340, [new(mitts, equippedMitts, 30), new(p2b, equippedPotion, 20, equippedPotion > 0 ? .08 : 0)])
                }
            };
            if (competing)
                stats = stats with { ItemCosts = [.. stats.ItemCosts!, new(p2b, 1)] };
            return ProductionChainCalculator.Calculate(new ProductionPlanRequest(new("CarrotCake", 6679)
                { SourceRecipeId = "CarrotCake", SourceSkillId = "MelvorBase:Cooking" },
                Inventory(("Flour", 30_000), ("CarrotCake", 0), (mitts, equippedMitts > 0 ? 0 : 3650), (p2b, bankedPotion)),
                [cake.Wrapper with { Stats = stats, EntityId = "MelvorBase:Cooking" }, potion.Wrapper],
                [cake.Definition, potion.Definition with { Requirements = new(!locked, []) }])
            { Model = CalculationModel.Expected }).Expected;
        }

        var banked = Plan(25_359, locked: true);
        var equipped = Plan(0, locked: true, equippedMitts: 3650, equippedPotion: 25_359);
        Equal<long?>(7669, banked.CraftsRequired);
        Equal(banked.ProductionDuration, equipped.ProductionDuration);
        Equal(Child(banked, "Flour").RequiredQuantity, Child(equipped, "Flour").RequiredQuantity);
        Equal<decimal?>(25_359, Child(banked, p2b).AvailableStock);
        Equal<decimal?>(7883, Child(banked, p2b).InventoryUsed);
        Equal<decimal?>(7883, Child(equipped, p2b).RequiredQuantity);
        Equal<decimal?>(6607, Child(banked, "Flour").RequiredQuantity);
        Equal<decimal?>(3650, Child(banked, mitts).InventoryUsed);
        Equal(false, banked.HasProductionConfidenceFallback);
        var shared = Plan(25_359, locked: true, competing: true);
        Equal<long?>(7669, shared.CraftsRequired);
        var potionRows = shared.Ingredients!.Where(row => row.Id == p2b).ToArray();
        Equal<decimal?>(7883, potionRows.Single(row => row.ManualCookingSupply).InventoryUsed);
        Equal<decimal?>(6607, potionRows.Single(row => !row.ManualCookingSupply).InventoryUsed);
        Equal<decimal?>(0, potionRows.Single(row => !row.ManualCookingSupply).ShortageQuantity);
        Equal(false, Plan(0, locked: false).Ingredients!.Any(row => row.Id == p2b));
        var finite = Plan(1000, locked: true);
        Equal(true, finite.CraftsRequired > banked.CraftsRequired && finite.CraftsRequired < 8171);

        var super = ids[4];
        ProductionChainCalculator.CookingSupply[] owned = [new(mitts, 3650, 30), new(p2b, 7883, 20)];
        var scheduled = ProductionChainCalculator.CookingCoverage(
            [new(mitts, 0, 30), new(p2b, 0, 20), new(super, 0, 40)], stock, 8530,
            bankProduction: (supply, limit) => supply.Id == mitts ? limit : 0,
            bestOwned: () => owned, attemptsWith: held => held is [{ Id: p2b }] ? 8006 : 8530).ToArray();
        var firstFunded = Array.FindIndex(scheduled, setup => setup.Any(supply => supply.Id == mitts && supply.Equipped > 3650));
        Equal(true, firstFunded > 0);
        var firstExtension = scheduled[firstFunded];
        Equal(2, scheduled[0].Length);
        Equal(true, scheduled.Take(firstFunded).Any(setup => setup is [{ Id: p2b }]));
        Equal(8006, firstExtension.Single(supply => supply.Id == mitts).Equipped);
        Equal(p2b, firstExtension.Single(supply => supply.Id != mitts).Id);
        Equal(true, scheduled.Skip(firstFunded + 1).Any(setup => setup is [{ Id: mitts, Equipped: 8530 }]));
        Equal(true, scheduled.Any(setup => setup.Any(supply => supply.Id == super)));
        var replacement = CookLevel("CarrotCake", "Flour", 5, 0, 236, 340) with
        {
            Supplies = [new(p2b, 1, 20)],
            OptionalSupplies = [new(p2b, 1, 20), new(super, 0, 40), new(mitts, 0, 30)]
        };
        var levelRequest = new ProductionPlanRequest(new("Flour", 1),
            Inventory(("Flour", 3000), (super, 1000), (mitts, 1000)), [], []);
        var level = ProductionChainCalculator.ForecastCookingLevel(levelRequest, [replacement],
            [new(1, 0), new(2, 200)], 0, 500, 1000, "CarrotCake")!;
        Equal(true, level.Plan.Ingredients!.Any(row => row.Id == super));
        Equal(true, level.Plan.Ingredients!.Any(row => row.Id == mitts));
        Equal(false, level.Plan.Ingredients!.Any(row => row.Id == p2b));
    }

    private static void MixedSourceAvailabilityPreservesParentStock()
    {
        var cake = Recipe("Cake", "Cake", 1, [new("CakeBase", 110)]);
        ShopPurchaseSnapshot Listing(string id, int limit) =>
            new(id, id, null, [new("CakeBase", 1)], [], [new("MelvorBase:GoldPieces", 1)], true, limit);
        var inventory = new ProductionInventory(Inventory(("CakeBase", 10)).Bank,
            currencyBalances: new Dictionary<string, long> { ["MelvorBase:GoldPieces"] = 100 });
        var plan = ProductionChainCalculator.Calculate(new ProductionPlanRequest(new("Cake", 1), inventory,
            [cake.Wrapper], [cake.Definition], shopPurchases: [Listing("First", 25), Listing("Second", 75)])).Expected;
        var split = Child(plan, "CakeBase");
        Equal<decimal?>(10, split.AvailableStock);
        Equal(true, split.Ingredients!.Select(node => node.RequiredQuantity).Order().SequenceEqual([25m, 75m]));
        Equal(true, split.Ingredients!.All(node => node.AvailableStock == 0));
    }

    private static void CookingProgressionRanksCompleteUnlockRoutesAndIsolatesStock()
    {
        var intermediate = Recipe("Prep", "Raw B", 3, [new("Base", 1)], interval: 1_000);
        var request = new ProductionPlanRequest(new("Raw A", 1), Inventory(("Raw A", 20), ("Base", 2)),
            [intermediate.Wrapper], [intermediate.Definition]);
        var first = CookLevel("Start", "Raw A", 4, 0, 69, 69, 3_000);
        var next = CookLevel("Next", "Raw B", 10, 10, 69, 69);
        var locked = CookLevel("Other gate", "Raw A", 100, null, 69, 69);
        var methods = new[] { first, next, locked };
        var plan = ProductionChainCalculator.ForecastCookingLevel(request, methods, [new(1, 0), new(2, 10)],
            7, 28, 40)!;
        Equal(true, plan.Steps.Select(s => (s.RecipeId, s.Actions)).SequenceEqual([("Start", 1L), ("Next", 2L)]));
        Equal(11d, plan.Steps[0].EndXp);
        Equal(TimeSpan.FromSeconds(6), plan.Plan.TotalDuration);
        Equal(TimeSpan.FromSeconds(1), plan.Plan.PreparationDuration);
        var manual = ProductionChainCalculator.ForecastCookingLevel(request, methods, [new(1, 0)], 7, 28, 40, "Other gate")!;
        Equal(true, manual.Plan.IsLocked);
        Equal("Other gate", manual.Steps.Single().RecipeId);
    }

    private static void CookingProgressionAccountsForFiniteEquippedSupplies()
    {
        var method = CookLevel("Cook", "Raw", 5, 0, 0, 69) with
        { Supplies = [new("Mitts", 1, 39), new("Potion", 2, 30)] };
        var request = new ProductionPlanRequest(new("Raw", 1), Inventory(("Raw", 100), ("Mitts", 500)), [], []);
        var plan = ProductionChainCalculator.ForecastCookingLevel(request, [method], [new(1, 0)], 0, 15, 30)!;
        Equal(3L, plan.Steps.Single().Actions);
        Equal(true, Math.Abs(2 + (2 - 99d / 138) / .5 - plan.Plan.ProductionDuration!.Value.TotalSeconds) < .000001);
        Equal(0, plan.Plan.Ingredients!.Count(node => node.Id == "Mitts"));
    }

    private static void CookingProgressionBudgetsFailurePreservationAndFinalInputs()
    {
        var method = CookLevel("Cook", "Raw", 5, 0, 0, 69);
        var recipe = method.Recipe with { Stats = method.Recipe.Stats with { RawPreservation = 1, Cooking = new(.5, 1) } };
        method = method with { Recipe = recipe };
        var request = new ProductionPlanRequest(new("Raw", 1), Inventory(("Raw", 100)), [], []);
        var expected = ProductionChainCalculator.ForecastCookingLevel(request, [method], [new(1, 0)], 0, 5, 30)!;
        Equal<decimal?>(1, expected.Plan.Ingredients!.Single().RequiredQuantity);
        var noPreserve = new ProductionPlanRequest(new("Raw", 1), request.Inventory, [], []) { Model = CalculationModel.NoPreservation };
        var full = ProductionChainCalculator.ForecastCookingLevel(noPreserve, [method], [new(1, 0)], 0, 5, 30)!;
        Equal(true, full.Plan.Ingredients!.Single().RequiredQuantity > 1);
        Equal(expected.Plan.ProductionDuration, full.Plan.ProductionDuration);
    }

    private static void CookingProgressionBankForecastIncludesCraftingAndExcludesGathering()
    {
        var method = CookLevel("Cook", "Dough", 5, 0, 69, 69);
        var dough = Recipe("Mix", "Dough", 2, [new("Grain", 1)]);
        var request = new ProductionPlanRequest(new("Dough", 1), Inventory(("Grain", 1)),
            [dough.Wrapper], [dough.Definition],
            [FishingSource("Gather", "Grain", new(500, 500, 1, 0))]) { Model = CalculationModel.Expected };
        var plan = ProductionChainCalculator.ForecastCookingLevel(request, [method], [new(1, 0)], 0, 20, 30)!;
        Equal<double?>(10, plan.BankedXp);
        Equal(TimeSpan.FromMilliseconds(2500), plan.Plan.PreparationDuration);
        var ignored = ProductionChainCalculator.ForecastCookingLevel(request, [method], [new(1, 0)], 0, 20, 30,
            useBankedMaterials: false)!;
        Equal<double?>(null, ignored.BankedXp);
        Equal(TimeSpan.FromMilliseconds(3000), ignored.Plan.PreparationDuration);
    }

    private static void CookingProgressionCreditsPreparedLotsAndNeverCreditsBankStock()
    {
        var cook = CookLevel("Cook", "Dough", 10, 0, 69, 69);
        var prep = CookLevel("Prep", "Grain", 5, 0, 69, 69);
        var dough = Recipe("Prep", "Dough", 2, [new("Grain", 1)]);
        var wrapper = dough.Wrapper with { Stats = dough.Wrapper.Stats! with { Cooking = new(1, 0) } };
        ProductionChainCalculator.LevelForecast Forecast(ProductionInventory inventory) =>
            ProductionChainCalculator.ForecastCookingLevel(
                new(new("Dough", 1), inventory, [wrapper], [dough.Definition]) { Model = CalculationModel.Expected },
                [cook, prep], [new(1, 0)], 0, 40, 50, "Cook")!;
        var made = Forecast(Inventory(("Grain", 100)));
        Equal(3L, made.Steps.Single().Actions);
        Equal(40d, made.Steps.Single().EndXp);
        Equal(TimeSpan.FromSeconds(2), made.Plan.PreparationDuration);
        Equal(TimeSpan.FromSeconds(5), made.Plan.TotalDuration);
        var owned = Forecast(Inventory(("Dough", 4)));
        Equal(4L, owned.Steps.Single().Actions);
        Equal(TimeSpan.Zero, owned.Plan.PreparationDuration);
    }

    private static void CookingProgressionRetainsUnassistedRouteWithEquipment()
    {
        var recipe = CookLevel("Cook", "Raw", 5, 0, 0, 69);
        recipe = recipe with { Recipe = recipe.Recipe with { Stats = recipe.Recipe.Stats with
            { RawPreservation = 0, Cooking = new(.5, 1) } } };
        var acquisition = FishingSource("Fish", "Raw", new(50_000, 50_000, 1, 0));
        var request = new ProductionPlanRequest(new("Raw", 1), Inventory(), [], [], [acquisition])
        { Model = CalculationModel.Expected };
        var boosted = recipe with { Supplies = [new("Mitts", 1, 69)] };
        ProductionChainCalculator.LevelForecast Forecast(ProductionChainCalculator.CookingLevelRecipe method) =>
            ProductionChainCalculator.ForecastCookingLevel(request, [method], [new(1, 0)], 0, 100, 120)!;
        var unassisted = Forecast(recipe);
        var equipped = Forecast(boosted);
        Equal(unassisted.Plan.TotalDuration, equipped.Plan.TotalDuration);
        Equal("This route uses no consumable Cooking equipment.", equipped.Plan.DataGaps.Single().Reason);

        var stocked = new ProductionPlanRequest(new("Raw", 1), Inventory(("Raw", 50)), [], [], [acquisition])
        { Model = CalculationModel.Expected };
        var bankedUnassisted = ProductionChainCalculator.ForecastCookingLevel(stocked, [recipe], [new(1, 0)], 0, 100, 500)!;
        var bankedEquipped = ProductionChainCalculator.ForecastCookingLevel(stocked, [boosted], [new(1, 0)], 0, 100, 500)!;
        Equal(true, bankedUnassisted.BankedXp > 0);
        Equal(bankedUnassisted.BankedXp, bankedEquipped.BankedXp);
        Equal(true, bankedUnassisted.BankedSteps.SequenceEqual(bankedEquipped.BankedSteps));
    }

    private static void CookingProgressionPreparationReuseChecksLosingDependencies()
    {
        var training = CookLevel("Training", "Dough", 5, 0, 69, 69);
        var prep = CookLevel("Changeable", "Grain", 1, null, 0, 69) with { Supplies = [new("Mitts", 1, 69)] };
        var primary = Recipe("Primary", "Dough", 1, [new("Grain", 1)]);
        var alternate = Recipe("Alternate", "Dough", 1, [new("Starter", 1)], interval: 10_000);
        var starter = Recipe("Changeable", "Starter", 1, [new("Grain", 1)]);
        ProductionChainCalculator.LevelForecast Forecast(bool includeAlternate, double success, out int hits)
        {
            var rows = includeAlternate ? new[] { primary, alternate, starter } : [primary, starter];
            var measured = -1;
            var request = new ProductionPlanRequest(new("Training", 1), Inventory(("Grain", 100)),
                rows.Select(row => row.Wrapper.RecipeId == "Changeable"
                    ? row.Wrapper with { Stats = row.Wrapper.Stats! with { Cooking = new(success, 0) } }
                    : row.Wrapper), rows.Select(row => row.Definition))
            {
                Model = CalculationModel.Expected,
                CookingPreparationReused = reused => measured = reused
            };
            var result = ProductionChainCalculator.ForecastCookingLevel(request, [training, prep], [new(1, 0)], 0, 25, 40)!;
            hits = measured;
            return result;
        }

        var equivalent = Forecast(false, 1, out var equivalentHits);
        var sameStats = Forecast(true, .5, out var sameStatsHits);
        var changedAlternative = Forecast(true, 1, out var changedHits);
        Equal(true, equivalentHits > 0);
        Equal(true, sameStatsHits > 0);
        Equal(0, changedHits);
        Equal("Primary", changedAlternative.Plan.Ingredients!.Single().RecipeId);
        Equal(equivalent.Plan.TotalDuration, changedAlternative.Plan.TotalDuration);
        Equal(equivalent.BankedXp, changedAlternative.BankedXp);
    }

    private static void CookingProgressionDispositionsKeepAdmissionCountersIndependent()
    {
        var work = new ProductionChainCalculator.OptionalSearchLimit(1);
        Equal(true, work.TryBeginCandidate(false, .2));
        work.Visit();
        work.EndCandidate(true, true);
        work.RecordLevelComparison(completed: true, improved: true);
        work.RecordLevelComparison(completed: true, improved: false);
        work.RecordLevelComparison(completed: false, improved: false);
        Equal(true, work.TryBeginCandidate(true, .1));
        try { work.Visit(); }
        catch (ProductionChainCalculator.OptionalSearchLimit.Exhausted) { work.RecordLevelInterruption(); }
        var result = work.Measurement();
        Equal(1, result.LevelWins);
        Equal(1, result.LevelLosses);
        Equal(1, result.LevelEarlyRejections);
        Equal(1, result.LevelInterruptions);
        Equal(1, result.Completed);
        Equal(1, result.Improved);
        Equal(1, result.ResolverCalls);
    }

    private static ProductionChainCalculator.CookingLevelRecipe CookLevel(string id, string input, double xp,
        double? unlock, double proficiency, double difficulty, int milliseconds = 1000)
    {
        var stats = Recipe(id, "Cooked", 1, [new(input, 1)], interval: milliseconds).Wrapper.Stats! with
        { Cooking = new(ProductionChainCalculator.CookingSuccess(proficiency, difficulty), 0) };
        return new(new(id, input, xp, unlock, stats, []), proficiency, difficulty, []);
    }

    private static void FishingLevelsRetainCapturedUnbaitedRoute() => CheckCapturedFishingLevel(0);

    private static void FishingLevelsRetainCapturedRewardOnlyBaitRoute() => CheckCapturedFishingLevel(20);

    private static void CheckCapturedFishingLevel(int stock)
    {
        (string Spot, double? Unlock, double Xp, double Milliseconds)[] spots =
        [
            ("ShallowPools", 0, 9.6, 3800),
            ("CalmShallows", 0, 15.6, 5225),
            ("RockyShores", 0, 81.6, 10925),
            ("QuietBend", 0, 20.4, 6175),
            ("PebbleBank", 0, 42, 9025),
            ("RapidRuns", 0, 64.8, 9975),
            ("DockWaters", 0, 30, 8075),
            ("PierWalk", 0, 50.4, 9025),
            ("SeaEdge", 0, 115.19999999999999, 10925),
            ("WindsweptShores", 0, 19.2, 3325),
            ("WindyBay", 0, 92.39999999999999, 7125),
            ("GustyCliffside", 0, 160.79999999999998, 10925),
            ("ShimmeringDepths", 0, 40.8, 4275),
            ("GlowingRift", 0, 248.39999999999998, 14725),
            ("LuminousAbyss", 7195626, 342, 16625),
            ("VibrantShallows", 0, 182.4, 11875),
            ("SharkCove", 4385773, 338.4, 17575),
            ("BountifulCorals", 8771555, 378, 18525),
            ("TunaRun", 2421084, 250.79999999999998, 13775),
            ("SunlitStretch", 9684574, 429.59999999999997, 20425),
            ("DeepBlue", 11805603, 490.79999999999995, 22325),
            ("MoonlitStream", 0, 26.4, 6175),
            ("MidnightCove", null, 154.79999999999998, 10450),
        ];
        const double start = 1931692.28000022, target = 13034427;
        const string bait = "MackerelBait";
        var methods = spots.Select(row => new ProgressionMethod<ProductionChainCalculator.FishingLevelStats>(
            row.Spot, row.Unlock, new(row.Xp, stock == 0 ? new(row.Milliseconds) : new(row.Milliseconds, bait, row.Milliseconds))))
            .ToArray();
        var result = ProductionChainCalculator.ForecastFishingLevel(methods, Inventory((bait, stock)), start, target, target)!;
        var feasibleTime = TimeSpan.FromMilliseconds(560583600);
        if (result.Duration > feasibleTime)
            throw new InvalidOperationException($"Route took {result.Duration} against feasible {feasibleTime}.");
        Equal((long)stock, result.BaitUsed.GetValueOrDefault(bait));
        var xp = start;
        var time = 0d;
        foreach (var step in result.Steps)
        {
            var method = methods.Single(method => method.ActivityId == step.ActivityId);
            Equal(true, method.UnlockXp <= xp);
            xp = Progression.CarryXp(xp, method.At(xp).XpPerAction, step.Actions, target);
            time += step.Actions * method.At(xp).Effective.UnbaitedMilliseconds!.Value;
        }
        Equal(target, xp);
        Equal(TimeSpan.FromMilliseconds(time), result.Duration);
    }

    private static void FishingLevelsCountWholeCastsAcrossAllSixTargets()
    {
        Equal(true, Enumerable.Range(1, 100).Where(ProductionChainCalculator.IsFishingLevelObjective)
            .SequenceEqual([10, 30, 60, 80, 92, 99]));
        // Each completed cast pays the same XP. Payout types and payout multipliers are absent from the progression profile.
        var spot = new ProgressionMethod<ProductionChainCalculator.FishingLevelStats>("Spot", 0,
            new(15.6, new(FishingBaitRates.CastInterval(1_900, 4_750))));
        var plan = ProductionChainCalculator.ForecastFishingLevel([spot], Inventory(), 1, 40, 100)!;
        Equal(new TrainingStep<long>("Spot", 3, 1, 1 + 3 * 15.6), plan.Steps.Single());
        Equal(TimeSpan.FromMilliseconds(9_975), plan.Duration);
        Equal(0, plan.BaitUsed.Count);
    }

    private static void FishingLevelsUseProjectedUnlocksAndKeepLockedManualAlternatives()
    {
        var start = new ProgressionMethod<ProductionChainCalculator.FishingLevelStats>("Start", 0, new(3.5, new(1_000)));
        var next = new ProgressionMethod<ProductionChainCalculator.FishingLevelStats>("Next", 10, new(6, new(600)));
        var locked = new ProgressionMethod<ProductionChainCalculator.FishingLevelStats>("Locked", null, new(100, new(100)));
        var plan = ProductionChainCalculator.ForecastFishingLevel([start, next, locked], Inventory(), 8, 20, 30)!;
        Equal(true, plan.Steps.SequenceEqual([new("Start", 1, 8, 11.5), new("Next", 2, 11.5, 23.5)]));
        Equal(TimeSpan.FromMilliseconds(2_200), plan.Duration);
        Equal("Locked", ProductionChainCalculator.ForecastFishingLevel([start, next, locked], Inventory(), 8, 20, 30,
            "Locked")!.Steps.Single().ActivityId);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        Throws<OperationCanceledException>(() =>
            ProductionChainCalculator.ForecastFishingLevel([start, next], Inventory(), 8, 20, 30, token: cancelled.Token));
    }

    private static void FishingLevelsShareBaitThroughTheLastBoostedCast()
    {
        var start = new ProgressionMethod<ProductionChainCalculator.FishingLevelStats>("Start", 0, new(3.5, new(1_000, "Bait", 500)));
        var next = new ProgressionMethod<ProductionChainCalculator.FishingLevelStats>("Next", 11, new(6, new(800, "Bait", 300)));
        var inventory = Inventory(("Bait", 2));
        var plan = ProductionChainCalculator.ForecastFishingLevel([start, next], inventory, 8, 20, 30)!;
        Equal(TimeSpan.FromMilliseconds(1_600), plan.Duration);
        Equal(true, plan.Steps.Select(step => step.Actions).SequenceEqual([1L, 2L]));
        Equal(2L, plan.BaitUsed["Bait"]);
        Equal(2L, ProductionChainCalculator.ForecastFishingLevel([start, next], inventory, 8, 20, 30)!.BaitUsed["Bait"]);
        Equal(TimeSpan.FromMilliseconds(2_600),
            ProductionChainCalculator.ForecastFishingLevel([start, next], Inventory(("Bait", 0)), 8, 20, 30)!.Duration);
        Equal<ProductionChainCalculator.FishingLevelRoute?>(null,
            ProductionChainCalculator.ForecastFishingLevel([start, next], new ProductionInventory(null), 8, 20, 30));
    }

    private static void FishingLevelsApplyProjectedStatsAfterTheFinishingCast()
    {
        var spot = new ProgressionMethod<ProductionChainCalculator.FishingLevelStats>("Spot", 0, new(3.5, new(1_000, "Bait", 600)),
            [new(10, new(6, new(800, "Bait", 300)))]);
        var plan = ProductionChainCalculator.ForecastFishingLevel([spot], Inventory(("Bait", 2)), 8, 20, 22)!;
        Equal(new TrainingStep<long>("Spot", 3, 8, 22), plan.Steps.Single());
        Equal(TimeSpan.FromMilliseconds(1_700), plan.Duration);
        Equal(2L, plan.BaitUsed["Bait"]);
    }

    private static void FishingLevelsFindAdaptiveFallbackAndKeepStableTies()
    {
        var fastestWhileBaited = new ProgressionMethod<ProductionChainCalculator.FishingLevelStats>("First", 0,
            new(3, new(null, "Bait", 100)));
        var tie = new ProgressionMethod<ProductionChainCalculator.FishingLevelStats>("Second", 0,
            new(3, new(null, "Bait", 100)));
        var unlockedByBaitedCast = new ProgressionMethod<ProductionChainCalculator.FishingLevelStats>("Third", 3,
            new(5, new(200)));
        var plan = ProductionChainCalculator.ForecastFishingLevel([fastestWhileBaited, tie, unlockedByBaitedCast],
            Inventory(("Bait", 1)), 0, 8, 20)!;
        Equal(TimeSpan.FromMilliseconds(300), plan.Duration);
        Equal(true, plan.Steps.SequenceEqual([new("First", 1, 0, 3), new("Third", 1, 3, 8)]));
        Equal(1L, plan.BaitUsed["Bait"]);
    }

    private static void RequestCatalogReuseKeepsStockAllocationsIndependent()
    {
        var recipe = Recipe("Make plank", "Plank", 1, [new("Log", 1)]);
        ProductionPlanRequest Request(int stock) => new(new("Plank", 3), Inventory(("Log", stock)),
            [recipe.Wrapper], [recipe.Definition]);
        var full = Request(3);
        var partial = Request(1);
        var inputs = ProductionChainCalculator.CaptureInputs(full);
        var otherInputs = ProductionChainCalculator.CaptureInputs(partial);
        Equal(false, inputs.SequenceEqual(otherInputs));
        var results = Enumerable.Range(0, 16).AsParallel().Select(_ =>
            Child(ProductionChainCalculator.Calculate(full).Expected, "Log").InventoryUsed).ToArray();
        Equal(true, results.All(used => used == 3));
        Equal<decimal?>(1, Child(ProductionChainCalculator.Calculate(partial).Expected, "Log").InventoryUsed);
        Equal(true, inputs.SequenceEqual(ProductionChainCalculator.CaptureInputs(full)));
    }

    private static void CookingLevelSwitchesAtSupplyDepletion()
    {
        var assisted = CookLevel("Assisted", "A", 10, 0, 0, 69) with { Supplies = [new("Potion", 4, 69)] };
        var steady = CookLevel("Steady", "B", 10, 0, 0, 0, milliseconds: 1500);
        var request = new ProductionPlanRequest(new("A", 1) { SourceSkillId = "MelvorBase:Cooking" },
            Inventory(("A", 40), ("B", 40)), [], []);
        var route = ProductionChainCalculator.ForecastCookingLevel(request, [assisted, steady], [new(1, 0)], 0, 100, 100)!;
        Equal(true, route.Steps.Select(step => (step.RecipeId, step.Actions)).SequenceEqual([("Assisted", 4L), ("Steady", 6L)]));
        Equal(40d, route.Steps[1].StartXp);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(13), route.Plan.TotalDuration);
    }

    private static void StepArtisanLevelsComparePreparationAtDepletion()
    {
        var brew = Recipe("Make A", "A", 1, [new("Raw", 1)], interval: 500);
        var assisted = Recipe("Assisted", "Product", 1, [new("A", 1)], interval: 2000, steps: 2, skip: 1);
        var steady = Recipe("Steady", "Product", 1, [new("B", 1)], interval: 3000);
        foreach (var skill in new[] { "Smithing", "Crafting", "Beastcrafting", "Fletching" })
        {
            ProductionChainCalculator.LevelRecipe[] methods =
            [
                new("Assisted", "Product", 10, 0, assisted.Wrapper.Stats!, [])
                {
                    StepArtisan = true, OrdinaryXp = 10,
                    SmithingSupply = new("Potion", 4, 0, 1) { IsCrafting = skill == "Crafting" }
                },
                new("Steady", "Product", 10, 0, steady.Wrapper.Stats!, []) { StepArtisan = true, OrdinaryXp = 10 }
            ];
            var request = new ProductionPlanRequest(new("Product", 1) { SourceSkillId = "MelvorBase:" + skill },
                Inventory(("Raw", 4), ("B", 10)), [brew.Wrapper], [brew.Definition]) { Model = CalculationModel.NoPreservation };
            var route = ProductionChainCalculator.ForecastLevel(request, methods, 0, 100, 100)!;
            Equal(true, route.Steps.Select(step => (step.RecipeId, step.Actions)).SequenceEqual([("Assisted", 4L), ("Steady", 6L)]));
            Equal(40d, route.Steps[1].StartXp);
            Equal<TimeSpan?>(TimeSpan.FromSeconds(2), route.Plan.PreparationDuration);
            Equal<TimeSpan?>(TimeSpan.FromSeconds(28), route.Plan.TotalDuration);

            var slower = Recipe("Make A", "A", 1, [new("Raw", 1)], interval: 1250);
            var slowerSupply = new ProductionPlanRequest(request.Target, request.Inventory, [slower.Wrapper], [slower.Definition])
                { Model = request.Model };
            var incumbent = ProductionChainCalculator.ForecastLevel(slowerSupply, methods, 0, 100, 100)!;
            Equal("Steady", incumbent.Steps.Single().RecipeId);
            Equal<TimeSpan?>(TimeSpan.FromSeconds(30), incumbent.Plan.TotalDuration);
        }
    }

    private static void FiremakingLevelSwitchesAtConsumableDepletion()
    {
        var assisted = Recipe("Assisted", "Ash", 1, [new("Log A", 1)], interval: 2_000);
        var steady = Recipe("Steady", "Ash", 1, [new("Log B", 1)], interval: 1_500);
        var ordinaryStats = assisted.Wrapper.Stats!;
        var supply = new FiremakingSupplySnapshot([new("Potion", 2, 0, true), new("Tinderbox", 4, 0, true)],
            [new(2_000, 0, 0, ordinaryStats.Products!), new(1_000, 0, 0, ordinaryStats.Products!),
                new(1_000, 0, 0, ordinaryStats.Products!), new(1_000, 0, 0, ordinaryStats.Products!)]);
        ProductionChainCalculator.LevelRecipe[] methods =
        [
            new("Assisted", "Log A", 10, 0, ordinaryStats with { FiremakingSupply = supply }, []),
            new("Steady", "Log B", 10, 0, steady.Wrapper.Stats!, [])
        ];
        var request = new ProductionPlanRequest(new("Log A", 1), Inventory(("Log A", 10), ("Log B", 10)),
            [], []) { Model = CalculationModel.Expected };

        var route = ProductionChainCalculator.ForecastLevel(request, methods, 0, 100, 100)!;
        Equal(true, route.Steps.Select(step => (step.RecipeId, step.Actions)).SequenceEqual([("Assisted", 4L), ("Steady", 6L)]));
        Equal(40d, route.Steps[1].StartXp);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(13), route.Plan.TotalDuration);
        var pinned = ProductionChainCalculator.ForecastLevel(request, methods, 0, 100, 100, "Assisted")!;
        Equal<TimeSpan?>(TimeSpan.FromSeconds(16), pinned.Plan.TotalDuration);
    }

    private static void FiremakingLevelCarriesXpAndCraftsFromSharedBankedInputs()
    {
        var normal = Recipe("NormalBurn", "Ash", 1, [new("Normal Log", 1)], interval: 4_000);
        var oak = Recipe("OakBurn", "Ash", 1, [new("Oak Log", 1)], interval: 1_000);
        var plank = Recipe("MakeNormal", "Normal Log", 1, [new("Wood", 1)], interval: 500);
        var methods = new ProductionChainCalculator.LevelRecipe[]
        {
            new("NormalBurn", "Normal Log", 6.32, 0, normal.Wrapper.Stats!, []),
            new("OakBurn", "Oak Log", 10, 1_154, oak.Wrapper.Stats!, [new("Firemaking Level 10", false, false)])
        };
        var request = new ProductionPlanRequest(new("Normal Log", 1), Inventory(("Wood", 1), ("Oak Log", 1)),
            [plank.Wrapper], [plank.Definition]) { Model = CalculationModel.Expected };
        var result = ProductionChainCalculator.ForecastLevel(request, methods, 1_151, 1_167, 1_200)!;
        Equal(true, result.Steps.Select(step => (step.RecipeId, step.Actions)).SequenceEqual([("NormalBurn", 1L), ("OakBurn", 1L)]));
        Equal(1_151d, result.Steps[0].StartXp);
        Equal(1_157.32, Math.Round(result.Steps[0].EndXp, 2));
        Equal(result.Steps[0].EndXp, result.Steps[1].StartXp);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(5.5), result.Plan.TotalDuration);
        Equal(1_167.32, Math.Round(result.BankedXp!.Value, 2));
        Equal<decimal?>(1, Child(result.Plan, "Normal Log").Ingredients!.Single().InventoryUsed);
        var pinned = ProductionChainCalculator.ForecastLevel(request, methods, 1_151, 1_167, 1_200, "OakBurn")!;
        Equal(true, pinned.Plan.IsLocked);
        Equal("Firemaking Level 10", pinned.Plan.Prerequisites.Single().Description);
        Equal<double?>(1_151, pinned.BankedXp);

        var makeOak = Recipe("MakeOak", "Oak Log", 1, [new("Wood", 1)], interval: 500);
        var shared = new ProductionPlanRequest(new("Normal Log", 1), Inventory(("Wood", 1)),
            [plank.Wrapper, makeOak.Wrapper], [plank.Definition, makeOak.Definition]) { Model = CalculationModel.Expected };
        var sharedResult = ProductionChainCalculator.ForecastLevel(shared, methods, 1_151, 1_167, 1_200)!;
        Equal(1_157.32, Math.Round(sharedResult.BankedXp!.Value, 2));
        Equal<TimeSpan?>(null, sharedResult.Plan.TotalDuration);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        Throws<OperationCanceledException>(() => ProductionChainCalculator.ForecastLevel(request, methods, 1_151, 1_167, 1_200, token: cancelled.Token));
    }

    private static void FiremakingLevelBankedForecastExcludesShopsAndExternalSources()
    {
        var burn = Recipe("Burn", "Ash", 1, [new("Log", 1)], interval: 1_000, preservation: 1);
        var methods = new ProductionChainCalculator.LevelRecipe[] { new("Burn", "Log", 10, 0, burn.Wrapper.Stats!, []) };
        var source = FishingSource("Gathering", "Log", new(1_000, 1_000, 1, 0));
        var offer = new ShopPurchaseSnapshot("Shop", "Log", null, [new("Log", 1)], [], [], true);
        ProductionChainCalculator.LevelForecast Plan(CalculationModel model, bool stocked) => ProductionChainCalculator.ForecastLevel(
            new ProductionPlanRequest(new("Log", 1), stocked ? Inventory(("Log", 1)) : Inventory(), [], [], [source],
                shopPurchases: [offer]) { Model = model }, methods, 0, 100, 200)!;
        Equal<double?>(0, Plan(CalculationModel.Expected, false).BankedXp);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(10), Plan(CalculationModel.Expected, false).Plan.TotalDuration);
        Equal<double?>(200, Plan(CalculationModel.Expected, true).BankedXp);
        Equal<double?>(10, Plan(CalculationModel.NoPreservationOrDoubling, true).BankedXp);
        Equal(54.3, ProductionPlanLabels.FractionalLevel(54, 130, 100, 200));

        var walletOffer = offer with { CurrencyCosts = [new("GP", 5)] };
        var inventory = new ProductionInventory(Inventory(("Log", 10)).Bank, new Dictionary<string, long> { ["GP"] = 50 });
        var request = new ProductionPlanRequest(new("Log", 1), inventory, [], [], [source], shopPurchases: [walletOffer])
            { Model = CalculationModel.NoPreservation };
        var disabled = ProductionChainCalculator.ForecastLevel(request, methods, 0, 100, 200,
            useBankedMaterials: false)!;
        Equal<double?>(null, disabled.BankedXp);
        Equal(0, disabled.BankedSteps.Count);
        var logs = Child(disabled.Plan, "Log");
        Equal<decimal?>(0, logs.InventoryUsed);
        Equal<decimal?>(50, Child(logs, "GP").InventoryUsed);
        Equal<TimeSpan?>(TimeSpan.Zero, disabled.Plan.PreparationDuration);
    }

    private static void FiremakingLevel80RetainsFasterUnlockRouteWithBankedLogs() =>
        CheckFiremakingUnlockRoute(1_986_065, 9_303, TimeSpan.Parse("3.08:01:52.3901592"), 8_602);

    private static void FiremakingLevel99RetainsFasterUnlockRouteWithBankedLogs() =>
        CheckFiremakingUnlockRoute(13_034_427, 69_322, TimeSpan.Parse("21.19:04:21.4095127"), 65_734);

    private static void CheckFiremakingUnlockRoute(double target, long yewBurns, TimeSpan expectedTotal, decimal yewShortage)
    {
        // Large stocks of early logs compete with short unlock stages for the same bounded frontier.
        var logs = new (string Id, double Xp, double Unlock, int Interval, int Stock, int Health)[]
        {
            ("Normal", 6.24, 0, 4_000, 16_222, 3),
            ("Oak", 15.60, 0, 6_000, 8_236, 4),
            ("Willow", 34.32, 0, 8_000, 9_891, 5),
            ("Teak", 48.88, 0, 10_000, 107, 6),
            ("Maple", 85.28, 61_510, 12_000, 59, 8),
            ("Mahogany", 135.20, 166_634, 14_000, 485, 10),
            ("Yew", 184.08, 273_740, 16_000, 300, 14),
            ("Magic", 273.52, 1_210_418, 18_000, 0, 20),
            ("Ashen", 417.04, 1_986_065, 17_000, 0, 14),
            ("Hard Oak", 353.60, 3_258_591, 20_000, 0, 22),
            ("Redwood", 416.00, 6_517_250, 22_000, 0, 26)
        };
        var otherUnlocks = new[] { 101_331d, 449_426, 5_346_329, 8_771_555 };
        var methods = logs.Select(log => Method(log.Id, log.Xp, log.Unlock, log.Interval))
            .Concat(otherUnlocks.Select((xp, i) => Method($"Special {i}", 100, xp, 4_000))).ToArray();
        var sources = logs.Select((log, index) => new GatheringActivitySnapshot($"{log.Id} tree", log.Id,
            index < 7, 1_000, 1, 1, .12, new WoodcuttingCycle(log.Health, .28, 0, .04))).ToArray();
        var request = new ProductionPlanRequest(new("Normal", 1), Inventory(logs.Select(log => (log.Id, log.Stock)).ToArray()),
            [], [], sources) { Model = CalculationModel.Expected };
        const double current = 38_893.200000000266;
        const double cap = 13_034_427;
        var independent = ProductionChainCalculator.ForecastLevel(request, methods, current, target, cap, useBankedMaterials: false)!;
        var stocked = ProductionChainCalculator.ForecastLevel(request, methods, current, target, cap)!;

        var steps = new[] { ("Willow", 659L), ("Teak", 815L), ("Maple", 766L), ("Mahogany", 792L), ("Yew", yewBurns) };
        Equal(true, independent.Steps.Select(step => (step.RecipeId, step.Actions)).SequenceEqual(steps));
        Equal(true, stocked.Steps.SequenceEqual(independent.Steps));
        Equal(true, stocked.Plan.TotalDuration < independent.Plan.TotalDuration);
        // Woodcutting now doubles Weak Spot damage independently. Verify every
        // acquisition against the native per-hit recurrence, then the complete route.
        var projected = TimeSpan.Zero;
        foreach (var log in logs.Take(7))
        {
            var cost = stocked.Plan.Ingredients!.FirstOrDefault(row => row.Id == log.Id);
            if (cost?.ShortageQuantity is not (> 0 and var shortage))
                continue;
            var hits = new double[log.Health + 1];
            var weakDamage = 3 + log.Health / 10;
            for (var hp = 1; hp <= log.Health; hp++)
                hits[hp] = 1 + .96 * .72 * hits[hp - 1] +
                    .96 * .28 * hits[Math.Max(0, hp - 2)] +
                    .04 * .72 * hits[Math.Max(0, hp - weakDamage)] +
                    .04 * .28 * hits[Math.Max(0, hp - 2 * weakDamage)];
            var cycles = (long)decimal.Ceiling(shortage); // Dependable floor is one log per cut.
            Equal<long?>(cycles, cost.Gathering?.CyclesRequired);
            var ticks = (long)Math.Ceiling(hits[log.Health] * cycles * TimeSpan.TicksPerSecond);
            Equal(true, Math.Abs(cost.TotalDuration!.Value.Ticks - ticks) <= 1);
            projected += TimeSpan.FromTicks(ticks);
        }
        var training = TimeSpan.FromMilliseconds(steps.Sum(step => step.Item2 * logs.Single(log => log.Id == step.Item1).Interval));
        Equal<TimeSpan?>(training, stocked.Plan.ProductionDuration);
        Equal(true, Math.Abs((training + projected - stocked.Plan.TotalDuration!.Value).Ticks) <= logs.Length);
        Equal(true, stocked.Plan.TotalDuration < expectedTotal);
        Equal(independent.Plan.ProductionDuration, stocked.Plan.ProductionDuration);
        Equal<decimal?>(642, Child(stocked.Plan, "Willow").InventoryUsed);
        Equal<decimal?>(300, Child(stocked.Plan, "Yew").InventoryUsed);
        Equal<decimal?>(yewShortage, Child(stocked.Plan, "Yew").ShortageQuantity);
        Equal(true, stocked.Steps[^1].EndXp >= target);
        Equal(701_023.76, Math.Round(stocked.BankedXp!.Value, 2));
        Equal(true, stocked.BankedSteps.Select(step => (step.RecipeId, step.Actions))
            .SequenceEqual([("Willow", 10_340L), ("Oak", 8_604L), ("Normal", 16_984L), ("Mahogany", 496L)]));

        static ProductionChainCalculator.LevelRecipe Method(string id, double xp, double unlock, int interval) =>
            new(id, id, xp, unlock, new([new(id, 1)], [], [], interval, 1, 0, .05, 0), []);
    }

    private static void BlessedLogPrefersAccessibleUntimedCombatOverLockedCarpenter()
    {
        const string blessed = "MelvorBase:BlessedLog";
        const string treant = "Combat Ã‚Â· Treant (Misty Thicket)";
        var burn = Recipe("Burn", "Ash", 1, [new(blessed, 2)], interval: 5_000);
        var carpenter = ThievingItemSource("Carpenter", blessed, 1, null) with
        {
            IsAvailable = false,
            Prerequisites = [new("Thieving Level 72", false, false)]
        };
        ProductionPlanRequest Request(GatheringActivitySnapshot source, bool combat) => new(new("Ash", 1),
            Inventory((blessed, 1)), [burn.Wrapper], [burn.Definition], [source],
            accessibleUntimedSources: combat ? new Dictionary<string, string> { [blessed] = treant } : null);
        var plan = ProductionChainCalculator.Calculate(Request(carpenter, true)).Expected;
        var material = Child(plan, blessed);
        Equal(treant, material.UntimedAcquisitionSource);
        Equal<decimal?>(1, material.InventoryUsed);
        Equal<decimal?>(1, material.UnresolvedQuantity);
        Equal(false, material.IsLocked);
        var timing = ProductionPlanLabels.SummarizeTimings(plan);
        Equal("Known total", timing.TotalHeading);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(5), timing.Total);
        Equal("Known times exclude untimed acquisition.", timing.TotalTooltip);
        Equal("Carpenter", Child(ProductionChainCalculator.Calculate(Request(carpenter with { IsAvailable = true }, true)).Expected, blessed)
            .Gathering!.ActivityId);
        var locked = Child(ProductionChainCalculator.Calculate(Request(carpenter, false)).Expected, blessed);
        Equal(true, locked.IsLocked);
        Equal("Thieving Level 72", locked.Prerequisites.Single().Description);
        Equal(false, ProductionChainCalculator.CaptureInputs(Request(carpenter, true)).SequenceEqual(
            ProductionChainCalculator.CaptureInputs(Request(carpenter, false))));
    }

    private static void NoPreservationOrDoublingBudgetsRecursivelyAndRetainsTheNativeEta()
    {
        var main = Recipe("Product", "Product", 1, [new("Part", 1)], doubling: 1, preservation: 1);
        var part = Recipe("Part", "Part", 1, [new("Ore", 1)], doubling: 1, preservation: 1);
        var result = Budget(new("Product", 10), CalculationModel.NoPreservationOrDoubling, Inventory(("Ore", 10)), main, part);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(5), result.ProductionDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(10), result.PreparationDuration);
        Equal<decimal?>(10, Child(Child(result, "Part"), "Ore").RequiredQuantity);
        Equal(false, result.HasConfidenceFallback);
        var stochastic = Recipe("Rare", "Rare", 1, [new("Input", 1)], doubling: 1, chance: .01);
        var rare = Budget(new("Rare", 1), CalculationModel.NoPreservationOrDoubling, Inventory(("Input", 1_000)), stochastic);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(100), rare.ProductionDuration);
        Equal(true, Child(rare, "Input").RequiredQuantity >= 459);
    }

    private static void FiremakingEventAcquisitionUsesNativeLotsAndDoesNotCreditSurplus()
    {
        Equal(16, FiremakingEventYield.Read(8000, 1000d / 60, 2, .5)!.Value.Quantity);
        Equal<(int, double)?>((691, 166 * (1000d / 60)), FiremakingEventYield.Read(2760, 1000d / 60, 250, .00025));
        Equal<(int, double)?>((1, 500), FiremakingEventYield.Read(500, 50, 1, .5));
        Equal<(int, double)?>(null, FiremakingEventYield.Read(double.NaN, 50, 1, .5));

        var fireflies = Recipe("Willow/event/Fireflies", "Firefly", 16, [new("Willow Log", 1)],
            interval: 8000, chance: .5, preservation: .25);
        fireflies = (fireflies.Definition with { IsFiremakingEventAcquisition = true }, fireflies.Wrapper);
        var first = Recipe("A", "A", 1, [new("Firefly", 1)]);
        var second = Recipe("B", "B", 1, [new("Firefly", 17)]);
        var kit = Recipe("Kit", "Kit", 1, [new("A", 1), new("B", 1)]);
        var plan = Budget(new("Kit", 1), CalculationModel.Expected, Inventory(("Willow Log", 1000)), kit, first, second, fireflies);
        var firefly = Child(Child(plan, "B"), "Firefly");
        Equal<decimal?>(17, firefly.ShortageQuantity);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(32), firefly.ProductionDuration);
        Equal<decimal?>(0, firefly.ProjectedSurplusUsed);
        Equal(true, Child(firefly, "Willow Log").RequiredQuantity > 0);

        var locked = fireflies.Definition with { Requirements = new(false, [new("Ameria Major 4", false, false)]) };
        var conditional = Calculate("Firefly", 1, Inventory(("Willow Log", 1000)), (locked, fireflies.Wrapper)).Expected;
        Equal(true, conditional.IsLocked);
        Equal(true, conditional.Prerequisites.Any(requirement => requirement.Description == "Ameria Major 4"));
    }

    private static void FiremakingRewardTimingStopsOnWholeLots()
    {
        var magic = Recipe("Magic Log", "Cinder", 18, [new("Magic Log", 1)], interval: 18_000, chance: .01);
        var doubled = (magic.Definition, magic.Wrapper with { Stats = magic.Wrapper.Stats! with { RawDoubling = .5 } });
        ProductionChainNode Plan(int quantity, CalculationModel model, bool canDouble) =>
            Budget(new("Cinder", quantity) { SourceRecipeId = "Magic Log" }, model,
                Inventory(("Magic Log", 50_000)), canDouble ? doubled : magic);
        var first = Plan(1, CalculationModel.Expected, true);
        Equal<TimeSpan?>(TimeSpan.FromMinutes(30), first.ProductionDuration);
        Equal<TimeSpan?>(first.ProductionDuration, Plan(18, CalculationModel.Expected, true).ProductionDuration);
        Equal<TimeSpan?>(TimeSpan.FromMinutes(45), Plan(19, CalculationModel.Expected, true).ProductionDuration);
        Equal<TimeSpan?>(TimeSpan.FromMinutes(60), Plan(19, CalculationModel.Expected, false).ProductionDuration);
        Equal<TimeSpan?>(TimeSpan.FromMinutes(180), Plan(100, CalculationModel.Expected, false).ProductionDuration);
        var conservative = Plan(1, CalculationModel.Conservative, true);
        Equal(first.ProductionDuration, conservative.ProductionDuration);
        Equal(true, Child(conservative, "Magic Log").RequiredQuantity > Child(first, "Magic Log").RequiredQuantity);

        var huge = Plan(18_001, CalculationModel.Expected, false);
        Equal(true, huge.HasProductionConfidenceFallback);
        Equal(false, ProductionPlanLabels.UsesAverageGatheringYields(huge));
    }

    private static void FiremakingRecommendationRespondsToAlternatesAndUsesCompleteRoutes()
    {
        var slow = Recipe("Normal", "Ash", 2, [new("Normal Log", 1)], interval: 4_000, chance: .25);
        var fast = Recipe("Ashen", "Ash", 17, [new("Ashen Log", 1)], interval: 17_000, chance: .8);
        var candidates = new[]
        {
            new ProductionChainCalculator.RecipeCandidate(0, new("Ash", 17) { SourceRecipeId = "Normal" }),
            new ProductionChainCalculator.RecipeCandidate(1, new("Ash", 17) { SourceRecipeId = "Ashen" })
        };
        ProductionPlanRequest Request(int ashStock, int ashenInterval = 17_000) => new(
            candidates[0].Target, Inventory(("Normal Log", 100), ("Ashen Log", ashStock)),
            [slow.Wrapper, fast.Wrapper with { Stats = fast.Wrapper.Stats! with { RawInterval = ashenInterval } }],
            [slow.Definition, fast.Definition],
            [FishingSource("Test acquisition", "Ashen Log", new(180_000, 180_000, 1, 0))]);
        var stocked = Request(2);
        var missing = Request(0);
        ProductionChainCalculator.RankedRecipe Rank(ProductionPlanRequest request) =>
            ProductionChainCalculator.RankRecipes(request, candidates, CancellationToken.None, candidates[0], allowSingleCompleteRoute: true)!;
        Equal(1, Rank(stocked).Candidate.Index);
        Equal(0, Rank(missing).Candidate.Index);
        var missingDefinition = new ProductionPlanRequest(candidates[0].Target, missing.Inventory,
            [slow.Wrapper, fast.Wrapper], [slow.Definition, fast.Definition],
            passiveSources: new Dictionary<string, string> { ["Ashen Log"] = "Farming" });
        Equal(true, Rank(missingDefinition).IsRecommended);
        Equal(0, Rank(missingDefinition).Candidate.Index);
        var targets = candidates.Select(candidate => candidate.Target).ToArray();
        var inputs = ProductionChainCalculator.CaptureInputs(stocked, targets);
        Equal(false, inputs.SequenceEqual(ProductionChainCalculator.CaptureInputs(missing, targets)));
        Equal(false, inputs.SequenceEqual(ProductionChainCalculator.CaptureInputs(Request(2, ashenInterval: 18_000), targets)));
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        Throws<OperationCanceledException>(() => ProductionChainCalculator.CaptureInputs(stocked, targets, cancelled.Token));
        Throws<OperationCanceledException>(() => ProductionChainCalculator.RankRecipes(stocked, candidates, cancelled.Token));
    }

    private static void FiremakingLockedRecipesUseBaseAndMissingLiveRewardsStayUnavailable()
    {
        const string ash = "MelvorBase:Ash";
        const string log = "MelvorBase:NormalLog";
        var (definition, wrapper) = FiremakingLog(log, "Normal Log");
        var requirement = new RecipeRequirement("Firemaking unlock", false, false, definition.SkillId);
        var target = new ProductionTarget(ash, 5) { SourceRecipeId = log, SourceSkillId = definition.SkillId };
        var locked = definition with { Requirements = new RecipeRequirementGroup(false, [requirement]) };
        var plan = ProductionChainCalculator.Calculate(new(target, Inventory((log, 10)), [], [locked])).Expected;
        Equal(true, plan.IsLocked && plan.UsesBaseStats);
        Equal(requirement, plan.Prerequisites.Single());
        Equal<long?>(12, plan.CraftsRequired);
        Equal<decimal?>(12, Child(plan, log).RequiredQuantity);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(48), plan.ProductionDuration);

        var incomplete = wrapper with { Stats = wrapper.Stats! with { Products = null } };
        var unavailable = ProductionChainCalculator.Calculate(new(target, Inventory((log, 10)), [incomplete], [definition])).Expected;
        Equal<long?>(null, unavailable.CraftsRequired);
        Equal<TimeSpan?>(null, unavailable.ProductionDuration);
        Equal(false, unavailable.UsesBaseStats);
    }

    private static (ArtisanRecipeSnapshot Definition, EffectiveArtisanRecipeSnapshot Wrapper) FiremakingLog(string log, string name)
    {
        const string firemaking = "MelvorBase:Firemaking";
        RecipeItemIngredient[] inputs = [new(log, 1)];
        RecipeProduct[] rewards = [new("MelvorBase:Ash", 2, 0.25), new("MelvorBase:Charcoal", 2, 0.1)];
        var definition = new ArtisanRecipeSnapshot(log, name, inputs, [], rewards, 4_000, 1, null, null)
        { SkillId = firemaking };
        var stats = new EffectiveArtisanRecipeStats(inputs, [], rewards, 3_000, 1, 0.5, 0.5, 0);
        return (definition, new EffectiveArtisanRecipeSnapshot(firemaking, log, false, false, stats));
    }

    private static void GatheringMasteryCountsCompletedActionsWithoutRewardStock()
    {
        var tree = new GatheringActivitySnapshot("Tree", "Log", true, 1_000, 99, null, 1,
            new WoodcuttingCycle(4, 0, 1, 0)) { Identity = new("Woodcutting", "Woodcutting", "Tree") };
        var rock = new GatheringActivitySnapshot("Rock", "Ore", true, 1_000, null, null, null,
            new MiningCycle(1, 0, null, null)) { Identity = new("Mining", "Mining", "Rock") };
        foreach (var activity in new[] { tree, rock })
        {
            var target = new GatheringObjectiveTarget(activity.Identity!.SkillId!, activity.ActivityId, 5);
            var plan = ProductionChainCalculator.Calculate(target, activity, Inventory((activity.ItemId, 999))).Expected;
            Equal<long?>(5, plan.Gathering!.CyclesRequired);
            Equal<TimeSpan?>(TimeSpan.FromSeconds(5), plan.ProductionDuration);
            Equal<long?>(null, ProductionChainCalculator.Calculate(target with { ActivityId = "Other" }, activity, Inventory()).Expected.Gathering!.CyclesRequired);
        }
    }

    private static void GatheringMasteryFishingCountsAnyCatchAndBudgetsBait()
    {
        var fishing = new FishingCycle(new(1_000, 3_000, 0.5, null, 0.5, 1),
            [new("A", 1, 2, 4), new("B", 3, 1, 3)]);
        var activity = new GatheringActivitySnapshot("Spot", "", true, null, null, null, null, fishing)
        { Identity = new("Fishing", "Fishing", "Spot"), IsObjectiveOnly = true };
        var target = new GatheringObjectiveTarget("Fishing", "Spot", 9);
        ProductionChainNode Plan(FishingCycle cycle) => ProductionChainCalculator.Calculate(target, activity with { Cycle = cycle }, Inventory()).Expected;
        Equal<long?>(9, Plan(fishing).Gathering!.CyclesRequired); // Every Junk roll is converted to a fish.
        Equal<long?>(9, Plan(fishing with { PriorityItemId = "A" }).Gathering!.CyclesRequired);
        var baited = fishing with { Rates = new(1_000, 1_000, 1, null), Bait = new("Bait", 3, 1, fishing.Rates) };
        var plan = Plan(baited);
        Equal<long?>(9, plan.Gathering!.CyclesRequired);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(15), plan.ProductionDuration);
        Equal<decimal?>(3, Child(plan, "Bait").RequiredQuantity);
        var preserved = Plan(baited with { Bait = baited.Bait! with { Preservation = .5 } });
        Equal<TimeSpan?>(TimeSpan.FromSeconds(12), preserved.ProductionDuration);
        Equal<decimal?>(3, Child(preserved, "Bait").RequiredQuantity);
        Equal(true, preserved.Gathering!.IsApproximate);
        var noContinuation = baited with
        {
            Bait = baited.Bait! with { Stock = 5, Preservation = .5, UnbaitedRates = new(1_000, 1_000, 0, 0, 1, 0) }
        };
        Equal<long?>(null, Plan(noContinuation).Gathering!.CyclesRequired);
        Equal<long?>(null, Plan(baited with { Bait = new("Bait", 3) }).Gathering!.CyclesRequired);
    }

    private static void GatheringMasteryHuntingUsesCapturesAndFiniteTraps()
    {
        var hunt = ChickenHunt with { RawRewardChance = null, RawTrappingSuccessChance = 0.5 };
        var activity = new GatheringActivitySnapshot("Chicken", "", true, null, null, null, null, hunt)
        { Identity = new("Hunting", "Hunting", "Chicken"), IsObjectiveOnly = true };
        var target = new GatheringObjectiveTarget("Hunting", "Chicken", 2);
        var plan = ProductionChainCalculator.Calculate(target, activity, Inventory(("Snare", 4))).Expected;
        Equal<long?>(2, plan.Gathering!.CyclesRequired);
        Equal<decimal?>(4, Child(plan, "Snare").RequiredQuantity);
        var shortPlan = ProductionChainCalculator.Calculate(target, activity, Inventory(("Snare", 3))).Expected;
        Equal(plan.ProductionDuration, shortPlan.ProductionDuration);
        Equal<decimal?>(1, Child(shortPlan, "Snare").ShortageQuantity);
        Equal(0, shortPlan.DataGaps.Count);
        Equal(0, plan.DataGaps.Count);
        var baited = ProductionChainCalculator.Calculate(target, activity with
        {
            Cycle = hunt with { Limitation = "Hunting timing with bait enabled or applied is unavailable." }
        }, Inventory(("Snare", 4))).Expected;
        Equal<TimeSpan?>(null, baited.ProductionDuration);
        var noTrap = ProductionChainCalculator.Calculate(target, activity with { Cycle = hunt with { TrapItemId = null } }, Inventory()).Expected;
        Equal<long?>(null, noTrap.Gathering!.CyclesRequired);
        var trapless = ProductionChainCalculator.Calculate(target, activity with
        {
            Cycle = hunt with { TrapItemId = null, TraplessEnabled = true }
        }, Inventory()).Expected;
        Equal<long?>(2, trapless.Gathering!.CyclesRequired);
        Equal(0, trapless.Ingredients!.Count);
    }

    private static void ArtisanGoldValueRoundsProductsAndUsesDoubledOutput()
    {
        var (definition, wrapper) = Recipe("Chosen", "Product", 2, [new("Input", 3)], doubling: 1);
        var target = ProductionTarget.FromItemValue("Product", 1, 38, 10, wrapper.EntityId, definition.RecipeId)!;
        Equal(4L, target.Quantity);
        Equal(ProductionTargetUnit.SingleProductItems, target.Unit);
        var inventory = Inventory(("Product", 100), ("Input", 6));
        var plan = ProductionChainCalculator.Calculate(new(target, inventory, [wrapper], [definition]));
        Equal<long?>(1, plan.Expected.CraftsRequired);
        Equal<long?>(2, plan.Conservative.CraftsRequired);
        Equal<decimal?>(3, Child(plan.Expected, "Input").RequiredQuantity);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(1), plan.Expected.TotalDuration);

        var multiproduct = wrapper with { Stats = wrapper.Stats! with { Products = [new("Product", 2, 1), new("Incidental", 1, 1)] } };
        var unsupported = ProductionChainCalculator.Calculate(new(target, inventory, [multiproduct], [definition])).Expected;
        Equal<long?>(null, unsupported.CraftsRequired);
        Equal<ProductionTarget?>(null, ProductionTarget.FromItemValue("Product", 0, 38, 0, wrapper.EntityId, "Chosen"));
        Equal(0L, ProductionTarget.FromItemValue("Product", 38, 38, 10, wrapper.EntityId, "Chosen")!.Quantity);
    }

    private static void BeastcraftingShieldUsesFiniteStepPotionAndNativeCredit()
    {
        const string skill = "MelvorBase:Beastcrafting";
        const string item = "SnakeskinMageShield";
        // Captures 212704 and 213542: the Shield has four base steps, and the
        // final charge still assists its step roll. A doubled Shield is worth 542 GP.
        var (recipe, wrapper) = Recipe(item, item, 1, [new("SwampSnakeskin", 1), new("String", 3), new("MindRune", 10)],
            interval: 3000, steps: 4, doubling: .04, preservation: .02, skip: .11);
        var stats = wrapper.Stats! with
        {
            SkipOnEachStep = true, SmithingSupply = new("BeastcraftingPotionP1A", 1, .08, .05)
        };
        var stock = Inventory(("SwampSnakeskin", 10), ("String", 30), ("MindRune", 100), (item, 100));
        var steps = new ProductionTarget(item, 8)
            { SourceRecipeId = item, SourceSkillId = skill, Unit = ProductionTargetUnit.CreditedSteps };

        ProductionChainNode Plan(ProductionTarget target, EffectiveArtisanRecipeStats effective, CalculationModel model) =>
            ProductionChainCalculator.Calculate(new ProductionPlanRequest(target, stock,
                [wrapper with { EntityId = skill, Stats = effective }], [recipe with { SkillId = skill }]) { Model = model }).Expected;

        var plan = Plan(steps, stats, CalculationModel.NoPreservationOrDoubling);
        Equal<long?>(2, plan.CraftsRequired);
        Equal<decimal?>(0, plan.InventoryUsed);
        Equal<decimal?>(20, Child(plan, "MindRune").RequiredQuantity);
        // Independent enumeration of skip/spend outcomes over two whole four-step crafts.
        Equal<TimeSpan?>(TimeSpan.FromTicks(228_082_058), plan.ProductionDuration);
        var ordinary = Plan(steps, stats with { SmithingSupply = null, RawStepSkipping = .06 },
            CalculationModel.NoPreservationOrDoubling);
        Equal(true, plan.ProductionDuration < ordinary.ProductionDuration);
        var credit = ProductionTarget.FromItemValue(item, 0, 542, 271, skill, item)!;
        var doubled = Plan(credit, stats with { RawDoubling = 1 }, CalculationModel.Expected);
        Equal<long?>(1, doubled.CraftsRequired);
        Equal<decimal?>(2, doubled.Outputs!.Single().Quantity);
        Equal<TimeSpan?>(TimeSpan.FromTicks(113_272_924), doubled.ProductionDuration);
    }

    private static void BeastcraftingFinitePreservationUsesOneLedger()
    {
        const string skill = "MelvorBase:Beastcrafting";
        var (shield, makeShield) = Recipe("Shield", "Shield", 1, [new("Part", 1)]);
        var (part, makePart) = Recipe("MakePart", "Part", 1, [new("Raw", 1)]);
        // Guaranteed preservation isolates completion ordering from the chance model.
        var potion = new ProductionChainCalculator.SmithingStepSupply(
            "MelvorBase:SuperBeastcraftingPotionP2B", 2, 0, .1, MaterialPreservationBonus: 1);
        var shieldStats = makeShield.Stats! with
        {
            Steps = 1, RawStepSkipping = .1, RawPreservation = 1,
            SkipOnEachStep = true, SmithingSupply = potion
        };
        var partStats = makePart.Stats! with
        {
            Steps = 1, RawStepSkipping = .1, RawPreservation = 1,
            SkipOnEachStep = true, SmithingSupply = potion
        };
        var target = new ProductionTarget("Shield", 2)
        {
            SourceSkillId = skill, SourceRecipeId = shield.RecipeId, Unit = ProductionTargetUnit.CompletedCrafts
        };

        ProductionChainNode Plan(ProductionInventory inventory, long doses) =>
            ProductionChainCalculator.Calculate(new ProductionPlanRequest(target, inventory,
                [makeShield with { EntityId = skill, Stats = shieldStats with { SmithingSupply = potion with { Quantity = doses } } },
                 makePart with { EntityId = skill, Stats = partStats with { SmithingSupply = potion with { Quantity = doses } } }],
                [shield with { SkillId = skill }, part with { SkillId = skill }])).Expected;

        Equal<decimal?>(2, Child(Plan(Inventory(("Part", 2)), 1), "Part").RequiredQuantity);
        Equal<decimal?>(1, Child(Plan(Inventory(("Part", 2)), 2), "Part").RequiredQuantity);
        var recursive = Plan(Inventory(("Raw", 2)), 2);
        Equal<decimal?>(2, Child(recursive, "Part").RequiredQuantity);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(2), recursive.ProductionDuration);
        var levelTarget = new ProductionPlanRequest(target, Inventory(("Part", 2)),
            [makeShield with { EntityId = skill, Stats = shieldStats }], [shield with { SkillId = skill }]);
        var method = new ProductionChainCalculator.LevelRecipe(shield.RecipeId, "Shield", 1, 0, shieldStats, [])
            { StepArtisan = true, OrdinaryXp = 1, SmithingSupply = potion };
        var level = ProductionChainCalculator.ForecastLevel(levelTarget, [method], 0, 2, 1000, "Shield")!;
        Equal<decimal?>(1, Child(level.Plan, "Part").RequiredQuantity);

    }

    private static void BeastcraftingOptimizerUsesPartialSupplyAndPreparationXp()
    {
        const string skill = "MelvorBase:Beastcrafting";
        const string potionId = "MelvorBase:BeastcraftingPotionP2A";
        var (shield, craft) = Recipe("Shield", "Shield", 1, [new("Hide", 1)], interval: 100000, steps: 4);
        var (arrow, fletch) = Recipe("Arrow", "Arrow", 1, [new("Feather", 1)]);
        var (brew, brewing) = Recipe("Brew", potionId, 10, [new("Arrow", 1)], interval: 100);
        var option = new ProductionChainCalculator.SmithingStepSupply(potionId, 0, 0, 1);
        var stats = craft.Stats! with
        {
            Steps = 3, SkipOnEachStep = true, SmithingOptimization = new([option], null) { Crafting = true }
        };
        var steps = new ProductionTarget("Shield", 80)
        {
            SourceSkillId = skill, SourceRecipeId = shield.RecipeId, Unit = ProductionTargetUnit.CreditedSteps
        };
        var request = new ProductionPlanRequest(steps, Inventory(("Hide", 20), ("Feather", 1), (potionId, 1)),
            [craft with { EntityId = skill, Stats = stats }, fletch with { EntityId = skill }, brewing],
            [shield with { SkillId = skill }, arrow with { SkillId = skill }, brew]) { Model = CalculationModel.Expected };
        var ranked = ProductionChainCalculator.RankRecipes(request, [new(0, steps)], default, allowSingleCompleteRoute: true)!;
        Equal(true, ranked.IsRecommended);
        Equal<long?>(20, ranked.Estimate.CraftsRequired);
        Equal<decimal?>(11, Child(ranked.Estimate, potionId).RequiredQuantity);
        Equal<decimal?>(10, Child(ranked.Estimate, potionId).ShortageQuantity);
        Equal(true, ranked.Estimate.TotalDuration < TimeSpan.FromSeconds(6000));
        Equal<decimal?>(20, Child(ranked.Estimate, "Hide").RequiredQuantity);

        var gp = ProductionTarget.FromItemValue("Shield", 0, 200, 10, skill, shield.RecipeId)!;
        var gpRoute = ProductionChainCalculator.RankRecipes(request, [new(0, gp)], default,
            allowSingleCompleteRoute: true)!;
        Equal<decimal?>(11, Child(gpRoute.Estimate, potionId).RequiredQuantity);

        var methods = new ProductionChainCalculator.LevelRecipe[]
        {
            new(shield.RecipeId, "Shield", 10, 0, stats, []) { StepArtisan = true, OrdinaryXp = 10 },
            new(arrow.RecipeId, "Arrow", 10, 0, fletch.Stats!, []) { StepArtisan = true, OrdinaryXp = 10 }
        };
        var level = ProductionChainCalculator.ForecastLevel(request, methods, 0, 10, 100, shield.RecipeId)!;
        Equal(0L, level.Steps.Sum(stage => stage.Actions));
        Equal(10d, level.Steps.Last().EndXp);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(1.1), level.Plan.TotalDuration);
    }

    private static void AstrologyOptimizerComparesOwnedAndTimedPartialCoverage()
    {
        const string potion = ProductionChainCalculator.AstrologyIntervalPotion;
        AstrologyLevelForecast.Method[] methods = [new("opening", 0, 1, 60, 58), new("later", 50, 2, 60, 58)];
        AstrologyLevelForecast.Route Forecast(int interval, bool routeAvailable)
        {
            var (definition, recipe) = Recipe("Brew", potion, 10, [new("Ingredient", 1)], interval);
            var request = new ProductionPlanRequest(new(potion, 1), Inventory((potion, 1), ("Ingredient", 2)),
                routeAvailable ? [recipe] : [], routeAvailable ? [definition] : []) { Model = CalculationModel.Expected };
            return ProductionChainCalculator.OptimizeAstrologyLevel(request, methods, 0, 100, 100, 50, 1, 0)!;
        }
        var owned = Forecast(100, false);
        Equal(2L, owned.Stages.Where(stage => stage.Boosted).Sum(stage => stage.Study.Actions));
        Equal(TimeSpan.Zero, owned.Preparation);
        var funded = Forecast(100, true);
        Equal(22L, funded.Stages.Where(stage => stage.Boosted).Sum(stage => stage.Study.Actions));
        Equal(true, funded.Preparation > TimeSpan.Zero);
        Equal(true, funded.Duration < owned.Duration);
        Equal(50d, funded.Stages.First(stage => stage.Study.ActivityId == "later").Study.StartXp);
        Equal(owned.Duration, Forecast(100_000, true).Duration);
    }

    private static void BeastcraftingRankRecipesIncludesHuntingAndPreparation()
    {
        const string skill = "MelvorBase:Beastcrafting";
        var shield = Recipe("Shield", "Shield", 1, [new("Snakeskin", 1)], interval: 250, steps: 4);
        var other = Recipe("OtherShield", "OtherShield", 1, [new("Hide", 1)], interval: 1000, steps: 4);
        var hunting = new GatheringActivitySnapshot("Snake", "Snakeskin", true, null, 1, null, null,
            ChickenHunt with { RawTrappingSuccessChance = 1, RawSurveySuccessChance = 1, TrappingInterval = (10_000, 10_000) })
        {
            Identity = new("Hunting", "Hunting", "Snake")
        };
        ProductionChainCalculator.RankedRecipe Rank(ProductionInventory bank, ProductionTargetUnit unit)
        {
            ProductionTarget Target(string recipeId) => unit == ProductionTargetUnit.CreditedSteps
                ? new(recipeId, 8) { SourceRecipeId = recipeId, SourceSkillId = skill, Unit = unit }
                : ProductionTarget.FromItemValue(recipeId, 0, 542, 271, skill, recipeId)!;
            var first = Target("Shield");
            var second = Target("OtherShield");
            return ProductionChainCalculator.RankRecipes(new(first, bank,
                    [shield.Wrapper with { EntityId = skill }, other.Wrapper with { EntityId = skill }],
                    [shield.Definition with { SkillId = skill }, other.Definition with { SkillId = skill }], [hunting]),
                [new(0, first), new(1, second)], default, allowSingleCompleteRoute: true)!;
        }

        foreach (var unit in new[] { ProductionTargetUnit.CreditedSteps, ProductionTargetUnit.SingleProductItems })
        {
            var funded = Rank(Inventory(("Snakeskin", 2), ("Hide", 2), ("Snare", 20)), unit);
            Equal("Shield", funded.Estimate.RecipeId);
            Equal<TimeSpan?>(TimeSpan.FromSeconds(2), funded.Estimate.TotalDuration);
            var unfunded = Rank(Inventory(("Hide", 2), ("Snare", 20)), unit);
            Equal("OtherShield", unfunded.Estimate.RecipeId);
            Equal<TimeSpan?>(TimeSpan.FromSeconds(8), unfunded.Estimate.TotalDuration);
            var hunt = Rank(Inventory(("Snare", 20)), unit);
            Equal(true, hunt.IsRecommended);
            Equal("Shield", hunt.Estimate.RecipeId);
            Equal("Snake", Child(hunt.Estimate, "Snakeskin").Gathering!.ActivityId);
            Equal(true, hunt.Estimate.PreparationDuration > TimeSpan.FromSeconds(8));
        }
    }

    private static void BeastcraftingLevelProjectsShieldUnlockAndBankedProgress()
    {
        const string skill = "MelvorBase:Beastcrafting";
        var hat = Recipe("Hat", "Hat", 1, [new("Spike", 2)], interval: 3000, steps: 4, skip: .06);
        var shield = Recipe("Shield", "Shield", 1, [new("Skin", 1)], interval: 3000, steps: 4, skip: .11, unlocked: false);
        var potion = new ProductionChainCalculator.SmithingStepSupply("BeastcraftingPotionP1A", 1, .08, .05);
        var hatStats = hat.Wrapper.Stats! with { SkipOnEachStep = true };
        var shieldStats = shield.Wrapper.Stats! with { SkipOnEachStep = true, SmithingSupply = potion };
        var methods = new ProductionChainCalculator.LevelRecipe[]
        {
            new("Hat", "Hat", 31.2, 0, hatStats, []) { StepArtisan = true, OrdinaryXp = 31.2 },
            new("Shield", "Shield", 35.36, 31, shieldStats, []) { StepArtisan = true, OrdinaryXp = 35.36, SmithingSupply = potion }
        };
        var request = new ProductionPlanRequest(new("Hat", 1), Inventory(("Spike", 2), ("Skin", 5)),
            [hat.Wrapper with { EntityId = skill, Stats = hatStats }, shield.Wrapper with { EntityId = skill, Stats = shieldStats }],
            [hat.Definition with { SkillId = skill }, shield.Definition with { SkillId = skill }]);
        var result = ProductionChainCalculator.ForecastLevel(request, methods, 0, 99, 250)!;
        Equal("Hat,Shield", string.Join(",", result.Steps.Select(step => step.RecipeId)));
        Equal(1L, result.Steps[0].Actions);
        Equal(2L, result.Steps[1].Actions);
        Equal(true, result.Steps[1].StartXp >= 31);
        Equal(true, result.BankedXp >= 31.2 + 5 * 35.36);
        Equal<TimeSpan?>(TimeSpan.Zero, result.Plan.PreparationDuration);
    }

    private static void HuntingRecursiveSetupRanksCompletePreparationFromSharedStock()
    {
        // Representative Carrot Cake procurement shortage and Basic Snare stock. Alternate rates are controlled inputs.
        var mitts = Recipe("MakeMitts", "Mitts", 25, [new("RabbitFur", 192), new("Stick", 1)]);
        var basic = Recipe("MakeBasic", "BasicSnare", 1, [new("Stick", 1)]);
        var reinforced = Recipe("MakeReinforced", "ReinforcedSnare", 1, [new("Stick", 1)]);
        var baseCycle = ChickenHunt with
        {
            RawSurveyInterval = 0, RawSurveySuccessChance = 1, TrackingSteps = (0, 0),
            RawTrappingSuccessChance = 44d / 48, TrappingInterval = (28_000, 28_000),
            TrapItemId = "BasicSnare", RawTrapPreservation = 0
        };
        var native = new GatheringActivitySnapshot("BushlandRabbit", "RabbitFur", true, null, 3, null, null, baseCycle)
            { Identity = new("Hunting", "Hunting", "Bushland Rabbit") };
        var alternative = native with
        {
            IsAlternateHuntingSetup = true,
            Cycle = baseCycle with { TrapItemId = "ReinforcedSnare", RawTrappingSuccessChance = 1, RawTrapPreservation = .5 }
        };

        ProductionChainNode Run(int stick, int reinforcedStock = 21, bool unlocked = true, int interval = 1000,
            bool compare = true)
        {
            var request = new ProductionPlanRequest(new("Mitts", 25) { SourceSkillId = "MelvorBase:Beastcrafting" },
                Inventory(("RabbitFur", 61), ("BasicSnare", 44), ("ReinforcedSnare", reinforcedStock), ("Stick", stick)),
                [mitts.Wrapper with { EntityId = "MelvorBase:Beastcrafting" }, basic.Wrapper,
                    reinforced.Wrapper with { Stats = reinforced.Wrapper.Stats! with { RawInterval = interval } }],
                [mitts.Definition, basic.Definition, reinforced.Definition with { Requirements = new(unlocked, []) }],
                compare ? [native, alternative] : [native]);
            return ProductionChainCalculator.Calculate(request).Expected;
        }

        var baseline = Child(Run(5, compare: false), "RabbitFur");
        Equal<decimal?>(131, baseline.ShortageQuantity);
        Equal<decimal?>(48, Child(baseline, "BasicSnare").RequiredQuantity);
        var winner = Run(5);
        var fur = Child(winner, "RabbitFur");
        Equal(true, fur.TotalDuration < baseline.TotalDuration);
        Equal<decimal?>(1, Child(Child(fur, "ReinforcedSnare"), "Stick").InventoryUsed);
        Equal<decimal?>(1, Child(winner, "Stick").InventoryUsed);
        Equal(true, Child(Run(5, reinforcedStock: 0), "RabbitFur").Ingredients!.Any(row => row.Id == "BasicSnare"));
        Equal(true, Child(Run(5, unlocked: false), "RabbitFur").Ingredients!.Any(row => row.Id == "BasicSnare"));
        Equal(true, Child(Run(5, interval: 120_000), "RabbitFur").Ingredients!.Any(row => row.Id == "BasicSnare"));
    }

    private static void BeastcraftingLevelReplenishesHuntingTrapsForProjectedTraining()
    {
        const string skill = "MelvorBase:Beastcrafting";
        var hat = Recipe("FurCamoHat", "Hat", 1, [new("RabbitFur", 1)], interval: 8_000);
        var cape = Recipe("SnakeskinCape", "Cape", 1, [new("Snakeskin", 1)], unlocked: false);
        var snare = Recipe("MakeSnare", "Snare", 2, [new("Stick", 1)]);
        var cycle = ChickenHunt with
        {
            RawSurveyInterval = 0, RawSurveySuccessChance = 1, TrackingSteps = (0, 0),
            RawTrappingSuccessChance = 1, TrappingInterval = (1_000, 1_000), RawRewardChance = 1
        };
        GatheringActivitySnapshot Hunt(string id, string item) => new(id, item, true, null, 1, null, null, cycle)
            { Identity = new("Hunting", "Hunting", id) };
        var methods = new ProductionChainCalculator.LevelRecipe[]
        {
            new("FurCamoHat", "Hat", 1, 0, hat.Wrapper.Stats!, []) { StepArtisan = true, OrdinaryXp = 1 },
            new("SnakeskinCape", "Cape", 2, 2, cape.Wrapper.Stats!, []) { StepArtisan = true, OrdinaryXp = 2 }
        };
        ProductionPlanRequest Request(bool locked = false) =>
            new(new("Hat", 1) { SourceSkillId = skill }, Inventory(("Snare", 1), ("Stick", 10)),
                [hat.Wrapper with { EntityId = skill }, cape.Wrapper with { EntityId = skill }, snare.Wrapper],
                [hat.Definition with { SkillId = skill }, cape.Definition with { SkillId = skill },
                    snare.Definition with { Requirements = locked ? new(false, []) : null }],
                [Hunt("Rabbit", "RabbitFur"), Hunt("Snake", "Snakeskin")]);

        var forecast = ProductionChainCalculator.ForecastLevel(Request(), methods, 0, 8, 8)!;
        Equal("FurCamoHat,SnakeskinCape", string.Join(",", forecast.Steps.Select(step => step.RecipeId)));
        Equal<TimeSpan?>(TimeSpan.FromSeconds(7), forecast.Plan.PreparationDuration);
        var first = Child(forecast.Plan, "RabbitFur");
        var next = Child(forecast.Plan, "Snakeskin");
        Equal<decimal?>(1, Child(first, "Snare").InventoryUsed);
        Equal<decimal?>(0, Child(next, "Snare").InventoryUsed);
        Equal(1m, Child(next, "Snare").ProjectedSurplusUsed);
        Equal<TimeSpan?>(null, ProductionChainCalculator.ForecastLevel(Request(locked: true), methods, 0, 8, 8)!.Plan.TotalDuration);

        // An animal cannot provide the material needed to create its own first trap.
        var self = Recipe("MakeSnare", "Snare", 1, [new("RabbitFur", 1)]);
        var circular = new ProductionPlanRequest(new("Hat", 1) { SourceSkillId = skill }, Inventory(),
            [hat.Wrapper with { EntityId = skill }, self.Wrapper],
            [hat.Definition with { SkillId = skill }, self.Definition], [Hunt("Rabbit", "RabbitFur")]);
        Equal<TimeSpan?>(null, ProductionChainCalculator.ForecastLevel(circular, [methods[0]], 0, 8, 8)!.Plan.TotalDuration);
    }

    private static void SmithingStepTimingUsesEveryEligibleTick()
    {
        var (definition, wrapper) = Recipe("Forge", "Dagger", 1, [new("Bar", 1)]);
        var effective = wrapper.Stats! with { Steps = 5, RawInterval = 2000, RawStepSkipping = 1, SkipOnEachStep = true };
        var request = new ProductionPlanRequest(new("Dagger", 1) { Unit = ProductionTargetUnit.CompletedCrafts },
            Inventory(("Bar", 10)), [wrapper with { Stats = effective }], [definition]);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(6), ProductionChainCalculator.Calculate(request).Expected.ProductionDuration);
    }

    private static void SmithingEquippedPotionHasFiniteStepCoverage()
    {
        var (definition, wrapper) = Recipe("Forge", "Dagger", 1, [new("Bar", 1)]);
        var stats = wrapper.Stats! with { Steps = 5, RawInterval = 2000, RawStepSkipping = .1, SkipOnEachStep = true };
        var method = new ProductionChainCalculator.LevelRecipe("Forge", "Dagger", 10, 0, stats, [])
            { Smithing = true, OrdinaryXp = 10, SmithingSupply = new("Potion", 1, .08, .1) };
        var request = new ProductionPlanRequest(new("Dagger", 1), Inventory(("Bar", 100)), [wrapper], [definition]);
        var timed = ProductionChainCalculator.ForecastLevel(request, [method], 0, 100, 100, "Forge")!.Plan.ProductionDuration;
        var always = ProductionChainCalculator.ForecastLevel(request, [method with { SmithingSupply = null }], 0, 100, 100, "Forge")!.Plan.ProductionDuration;
        Equal(true, timed > always && timed < TimeSpan.FromSeconds(100));
    }

    private static void SmithingLevelBudgetsPostDepletionPreservation()
    {
        var (definition, wrapper) = Recipe("Forge", "Dagger", 1, [new("Bar", 1)]);
        var stats = wrapper.Stats! with { Steps = 5, RawInterval = 2000, RawStepSkipping = .1,
            RawPreservation = .1, RawDoubling = .1, SkipOnEachStep = true };
        var method = new ProductionChainCalculator.LevelRecipe("Forge", "Dagger", 10, 0, stats, [])
            { Smithing = true, OrdinaryXp = 10, SmithingSupply = new("Potion", 1, 0, .1, .1, .1) };
        var request = new ProductionPlanRequest(new("Dagger", 1), Inventory(("Bar", 100)), [wrapper], [definition])
            { Model = CalculationModel.Conservative };
        var ordinary = method with { SmithingSupply = null,
            Stats = stats with { RawPreservation = 0, RawDoubling = 0, RawStepSkipping = 0 } };
        var assistedPlan = ProductionChainCalculator.ForecastLevel(request, [method], 0, 100, 100, "Forge")!.Plan;
        var ordinaryPlan = ProductionChainCalculator.ForecastLevel(request, [ordinary], 0, 100, 100, "Forge")!.Plan;
        Equal(ordinaryPlan.Ingredients!.Single().RequiredQuantity, assistedPlan.Ingredients!.Single().RequiredQuantity);
        Equal(true, assistedPlan.ProductionDuration < ordinaryPlan.ProductionDuration);
    }
    private static void FletchingForecastChangesWithEffectiveStatsAndStock()
    {
        const string skill = "MelvorBase:Fletching";
        var (recipe, wrapper) = Recipe("Arrows", "Arrows", 6, [new("Shaft", 4)]);
        var definition = recipe with { SkillId = skill };
        var target = new ProductionTarget("Arrows", 120) { SourceRecipeId = recipe.RecipeId, SourceSkillId = skill };
        var baseline = wrapper.Stats! with { Steps = 2, RawInterval = 2_000, SkipOnEachStep = true };
        ProductionPlanRequest Request(EffectiveArtisanRecipeStats stats, int stock = 80) =>
            new(target, Inventory(("Shaft", stock)), [wrapper with { EntityId = skill, Stats = stats }], [definition]);
        ProductionChainNode Plan(EffectiveArtisanRecipeStats stats) =>
            ProductionChainCalculator.Calculate(Request(stats)).Expected;
        var plain = Plan(baseline);
        var preserved = baseline with { RawPreservation = .4 };
        Equal(true, Child(Plan(preserved), "Shaft").RequiredQuantity < Child(plain, "Shaft").RequiredQuantity);
        Equal(true, Plan(baseline with { RawDoubling = .5 }).CraftsRequired < plain.CraftsRequired);
        Equal(true, Plan(baseline with { Products = [new("Arrows", 8, 1)] }).CraftsRequired < plain.CraftsRequired);
        var assisted = baseline with { RawStepSkipping = .3, SmithingSupply = new("Potion", 1, 0, .3) };
        Equal(true, Plan(assisted).ProductionDuration < plain.ProductionDuration);
        var keys = ProductionChainCalculator.CaptureInputs(Request(baseline));
        Equal(false, keys.SequenceEqual(ProductionChainCalculator.CaptureInputs(Request(preserved))));
        Equal(false, keys.SequenceEqual(ProductionChainCalculator.CaptureInputs(Request(assisted))));
        Equal(false, keys.SequenceEqual(ProductionChainCalculator.CaptureInputs(Request(baseline, 79))));
        var method = new ProductionChainCalculator.LevelRecipe(recipe.RecipeId, "Arrows", 5, 0, baseline, [])
            { StepArtisan = true, OrdinaryXp = 5 };
        var normal = ProductionChainCalculator.ForecastLevel(Request(baseline), [method], 0, 40, 100)!;
        var boosted = ProductionChainCalculator.ForecastLevel(Request(baseline), [method with { Xp = 10 }], 0, 40, 100)!;
        Equal(8L, normal.Steps.Sum(step => step.Actions));
        Equal(4L, boosted.Steps.Sum(step => step.Actions));
    }

    private static void CraftingOptimizerComparesOwnedAndProcuredCombinations()
    {
        const string skill = "MelvorBase:Crafting";
        const string potion = "MelvorBase:CraftingPotionP2A";
        const string chisel = "MelvorBase:ElkAntlerChisel";
        var (recipe, wrapper) = Recipe("Craft", "Product", 1, [new("Raw", 1)]);
        var (brew, brewing) = Recipe("Brew", potion, 25, [new("Herb", 1)], interval: 100);
        var (carve, carving) = Recipe("Carve", chisel, 25, [new("Antler", 1)], interval: 100);
        var stats = wrapper.Stats! with { Steps = 3, RawStepSkipping = 0, SkipOnEachStep = true,
            SmithingOptimization = new([new(potion, 0, 0, 1) { IsCrafting = true }], null)
            { Crafting = true, Chisels = [new(0, 0, 1000, 1000, 1, 5, 5) { SupplyId = chisel }] } };
        var target = new ProductionTarget("Product", 100) { SourceSkillId = skill, SourceRecipeId = recipe.RecipeId,
            Unit = ProductionTargetUnit.SingleProductItems };
        ProductionChainNode Forecast(ProductionInventory inventory) => ProductionChainCalculator.Calculate(
            new ProductionPlanRequest(target, inventory,
                [wrapper with { EntityId = skill, Stats = stats }, brewing, carving],
                [recipe with { SkillId = skill }, brew, carve]) { Model = CalculationModel.Expected }).Expected;
        var owned = Forecast(Inventory(("Raw", 100), (potion, 300), (chisel, 100)));
        Equal(true, owned.TotalDuration < TimeSpan.FromSeconds(150));
        Equal(true, Child(owned, potion).RequiredQuantity > 0);
        Equal(true, Child(owned, chisel).RequiredQuantity > 0);
        var procured = Forecast(Inventory(("Raw", 100), ("Herb", 12), ("Antler", 4)));
        Equal(true, procured.TotalDuration < TimeSpan.FromSeconds(150));
        Equal(true, Child(procured, potion).ShortageQuantity > 0);
        Equal(true, Child(procured, chisel).ShortageQuantity > 0);
        Equal(true, procured.PreparationDuration > TimeSpan.Zero);

        var slowBrew = brewing with { Stats = brewing.Stats! with { RawInterval = 10000 } };
        var partial = ProductionChainCalculator.Calculate(new ProductionPlanRequest(
            target with { Unit = ProductionTargetUnit.CompletedCrafts },
            Inventory(("Raw", 100), ("Herb", 6), (potion, 100)),
            [wrapper with { EntityId = skill, Stats = stats with
                { SmithingOptimization = stats.SmithingOptimization! with { Chisels = [] } } }, slowBrew],
            [recipe with { SkillId = skill }, brew]) { Model = CalculationModel.Expected }).Expected;
        Equal(true, partial.TotalDuration <= TimeSpan.FromSeconds(242));
        Equal(true, Child(partial, potion).RequiredQuantity is > 100 and < 250);
    }

    private static void CraftingOptimizerCreditsPreparationXpAndSingleStepPreservation()
    {
        const string skill = "MelvorBase:Crafting";
        const string potion = "MelvorBase:CraftingPotionP2B";
        var (recipe, wrapper) = Recipe("Trap", "Trap", 1, [new("Raw", 1)], interval: 100000);
        var (stringRecipe, stringWrapper) = Recipe("String", "String", 1, [new("Flax", 1)]);
        var (brew, brewing) = Recipe("Brew", potion, 10, [new("String", 1)], interval: 100);
        var supply = new ProductionChainCalculator.SmithingStepSupply(potion, 0, 0, .05, 0, .1)
            { IsCrafting = true, ConsumesOnRecipe = false };
        var stats = wrapper.Stats! with { Steps = 1, SkipOnEachStep = true,
            SmithingOptimization = new([supply], null) { Crafting = true } };
        var request = new ProductionPlanRequest(new("Trap", 1) { SourceSkillId = skill }, Inventory(("Raw", 100), ("Flax", 10)),
            [wrapper with { EntityId = skill, Stats = stats }, stringWrapper with { EntityId = skill }, brewing],
            [recipe with { SkillId = skill }, stringRecipe with { SkillId = skill }, brew]) { Model = CalculationModel.Expected };
        var methods = new ProductionChainCalculator.LevelRecipe[]
        {
            new("Trap", "Trap", 10, 0, stats, []) { StepArtisan = true, OrdinaryXp = 10 },
            new("String", "String", 10, 0, stringWrapper.Stats!, []) { StepArtisan = true, OrdinaryXp = 10 }
        };
        var level = ProductionChainCalculator.ForecastLevel(request, methods, 0, 10, 100, "Trap")!;
        Equal(true, level.Plan.TotalDuration < TimeSpan.FromSeconds(100));
        Equal(0L, level.Steps.Sum(step => step.Actions));
        Equal(true, Child(level.Plan, potion).RequiredQuantity > 0);

        // The non-consuming dose reduces a repeated single-step recipe's preparation.
        var (raw, rawWrapper) = Recipe("Raw", "Raw", 1, [new("Source", 1)], interval: 1000);
        var completion = new ProductionTarget("Trap", 101) { SourceSkillId = skill, SourceRecipeId = recipe.RecipeId,
            Unit = ProductionTargetUnit.CompletedCrafts };
        var funded = ProductionChainCalculator.Calculate(new ProductionPlanRequest(completion,
            Inventory(("Source", 101), ("Flax", 10)), [wrapper with { EntityId = skill, Stats = stats }, rawWrapper,
                stringWrapper with { EntityId = skill }, brewing],
            [recipe with { SkillId = skill }, raw, stringRecipe with { SkillId = skill }, brew])
            { Model = CalculationModel.Expected }).Expected;
        Equal<decimal?>(1, Child(funded, potion).RequiredQuantity);
        Equal(true, Child(funded, "Raw").RequiredQuantity < 101);
        var rankingRequest = new ProductionPlanRequest(completion, Inventory(("Raw", 100), (potion, 1)),
            [wrapper with { EntityId = skill, Stats = stats }], [recipe with { SkillId = skill }])
            { Model = CalculationModel.Expected };
        var ranked = ProductionChainCalculator.RankRecipes(rankingRequest, [new(0, completion)],
            default, allowSingleCompleteRoute: true)!;
        Equal(true, ranked.IsRecommended);
        Equal(true, Child(ranked.Estimate, "Raw").RequiredQuantity <= 100);
    }

    private static void FletchingOptimizerUsesCombinedCoverageAndPreparationXp()
    {
        const string skill = "MelvorBase:Fletching";
        const string potionId = "MelvorBase:FletchingPotionP2B";
        const string carverId = "MelvorBase:ElkAntlerCarver";
        var (arrow, craft) = Recipe("Arrow", "Arrow", 1, [new("Raw", 1)], interval: 100_000);
        var (shaft, makeShaft) = Recipe("Shaft", "Shaft", 1, [new("Wood", 1)]);
        var (brew, brewing) = Recipe("Brew", potionId, 10, [new("Shaft", 1)], interval: 100);
        var potion = new ProductionChainCalculator.SmithingStepSupply(potionId, 0, 0, .05)
            { ConsumesOnRecipe = false, OrdinaryProduct = new("Arrow", 1, 1), BoostedQuantity = 2 };
        var carver = new SmithingScarstoneSupply(0, 0, 100_000, 100_000, 1, 10, 10)
            { SupplyId = carverId };
        var stats = craft.Stats! with { SkipOnEachStep = true,
            SmithingOptimization = new([potion], null) { Crafting = true, Chisels = [carver] } };
        var target = new ProductionTarget("Arrow", 9)
            { SourceSkillId = skill, SourceRecipeId = arrow.RecipeId, Unit = ProductionTargetUnit.SingleProductItems };
        ProductionPlanRequest Request(ProductionInventory inventory, EffectiveArtisanRecipeSnapshot brewer) =>
            new(target, inventory, [craft with { EntityId = skill, Stats = stats }, makeShaft with { EntityId = skill }, brewer],
                [arrow with { SkillId = skill }, shaft with { SkillId = skill }, brew]) { Model = CalculationModel.Expected };
        var owned = Request(Inventory(("Raw", 20), (carverId, 2), (potionId, 1)), brewing);
        Equal<long?>(3, ProductionChainCalculator.Calculate(owned).Expected.CraftsRequired);
        var request = Request(Inventory(("Raw", 20), ("Wood", 1), (carverId, 2)), brewing);
        var ranked = ProductionChainCalculator.RankRecipes(request, [new(0, target)], default, allowSingleCompleteRoute: true)!;
        Equal(true, ranked.IsRecommended);
        Equal<long?>(3, ranked.Estimate.CraftsRequired);
        Equal<decimal?>(1, Child(ranked.Estimate, potionId).RequiredQuantity);
        Equal<decimal?>(2, Child(ranked.Estimate, carverId).RequiredQuantity);
        Equal(true, ranked.Estimate.PreparationDuration > TimeSpan.Zero);

        ProductionChainCalculator.LevelRecipe[] methods =
        [
            new(arrow.RecipeId, "Arrow", 10, 0, stats, []) { StepArtisan = true, OrdinaryXp = 10 },
            new(shaft.RecipeId, "Shaft", 10, 0, makeShaft.Stats!, []) { StepArtisan = true, OrdinaryXp = 10 }
        ];
        var level = ProductionChainCalculator.ForecastLevel(request, methods, 0, 10, 100, arrow.RecipeId)!;
        Equal(0L, level.Steps.Sum(stage => stage.Actions));
        Equal(10d, level.Steps.Last().EndXp);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(1.1), level.Plan.TotalDuration);
    }

    private static void FletchingFinalDoseOutputAndIndependentCarver()
    {
        const string skill = "MelvorBase:Fletching";
        var (recipe, wrapper) = Recipe("Arrow", "Arrow", 1, [new("Shaft", 1)], steps: 2);
        var potion = new ProductionChainCalculator.SmithingStepSupply("MelvorBase:FletchingPotionP2B", 2, 0, 0)
            { OrdinaryProduct = new("Arrow", 1, 1) };
        var tool = new SmithingScarstoneSupply(1, 0, 1000, 1000, 1, 5, 5)
            { SupplyId = "MelvorBase:ElkAntlerCarver" };
        var stats = wrapper.Stats! with
        {
            Products = [new("Arrow", 2, 1)], RawDoubling = 1, SkipOnEachStep = true,
            SmithingSupply = potion, SmithingScarstone = tool
        };
        var target = new ProductionTarget("Arrow", 3)
            { SourceSkillId = skill, SourceRecipeId = recipe.RecipeId, Unit = ProductionTargetUnit.SingleProductItems };

        ProductionChainNode Plan(EffectiveArtisanRecipeStats effective) =>
            ProductionChainCalculator.Calculate(new ProductionPlanRequest(target, Inventory(("Shaft", 10)),
                [wrapper with { EntityId = skill, Stats = effective }], [recipe with { SkillId = skill }])).Expected;

        Equal<long?>(2, Plan(stats).CraftsRequired); // Final potion dose drops the lot to one before the Carver doubles it.
        Equal<long?>(1, Plan(stats with { SmithingSupply = potion with { Quantity = 3 } }).CraftsRequired);
        Equal<long?>(1, Plan(stats with { Steps = 1, SmithingSupply = potion with { Quantity = 1, ConsumesOnRecipe = false } }).CraftsRequired);
        Equal<long?>(3, Plan(stats with { RawDoubling = 0, SmithingScarstone = null }).CraftsRequired);

        var (part, makePart) = Recipe("MakeShaft", "Shaft", 1, [new("Raw", 1)]);
        var prepared = ProductionChainCalculator.Calculate(new ProductionPlanRequest(target, Inventory(("Raw", 10)),
            [wrapper with { EntityId = skill, Stats = stats },
             makePart with { EntityId = skill, Stats = makePart.Stats! with { RawDoubling = 1, SmithingScarstone = tool } }],
            [recipe with { SkillId = skill }, part with { SkillId = skill }])).Expected;
        Equal<long?>(3, prepared.CraftsRequired); // Shaft preparation spends the only Carver.
    }

    private static void CraftingSingleStepPreservationAndRecursiveDepletion()
    {
        const string skill = "MelvorBase:Crafting";
        var potion = new ProductionChainCalculator.SmithingStepSupply("MelvorBase:CraftingPotionP2B", 1, 0, .05, 0, .10)
            { IsCrafting = true, ConsumesOnRecipe = false };
        var (trap, makeTrap) = Recipe("Trap", "Trap", 1, [new("Part", 1)]);
        var effective = makeTrap.Stats! with { Steps = 1, RawPreservation = .10, RawStepSkipping = .05,
            SkipOnEachStep = true, SmithingSupply = potion };
        var target = new ProductionTarget("Trap", 101) { SourceSkillId = skill, SourceRecipeId = trap.RecipeId,
            Unit = ProductionTargetUnit.CompletedCrafts };
        var owned = ProductionChainCalculator.Calculate(new ProductionPlanRequest(target, Inventory(("Part", 101)),
            [makeTrap with { EntityId = skill, Stats = effective }], [trap with { SkillId = skill }])).Expected;
        Equal<decimal?>(91, Child(owned, "Part").RequiredQuantity);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(101), owned.ProductionDuration);

        var (part, makePart) = Recipe("MakePart", "Part", 1, [new("Raw", 1)]);
        var partStats = makePart.Stats! with { Steps = 2, SkipOnEachStep = true, RawStepSkipping = .05,
            SmithingSupply = potion with { ConsumesOnRecipe = true, MaterialPreservationBonus = 0 } };
        var recursive = ProductionChainCalculator.Calculate(new ProductionPlanRequest(target, Inventory(("Part", 90), ("Raw", 100)),
            [makeTrap with { EntityId = skill, Stats = effective }, makePart with { EntityId = skill, Stats = partStats }],
            [trap with { SkillId = skill }, part with { SkillId = skill }])).Expected;
        Equal<decimal?>(101, Child(recursive, "Part").RequiredQuantity);
        Equal(true, recursive.PreparationDuration > TimeSpan.Zero);

        var lvl = new ProductionChainCalculator.LevelRecipe("Trap", "Trap", 1, 0, effective with { RawPreservation = 0 }, [])
            { StepArtisan = true, OrdinaryXp = 1, SmithingSupply = potion };
        var level = ProductionChainCalculator.ForecastLevel(new ProductionPlanRequest(target, Inventory(("Part", 101)),
            [makeTrap with { EntityId = skill, Stats = effective }], [trap with { SkillId = skill }])
            { Model = CalculationModel.Expected }, [lvl], 0, 101, 1000, "Trap")!;
        Equal(true, Child(level.Plan, "Part").RequiredQuantity < 101);
    }

    private static void CraftingGemFinalDoseAndChiselCombination()
    {
        const string skill = "MelvorBase:Crafting";
        var (gem, cut) = Recipe("Gem", "Gem", 1, [new("Uncut", 1)]);
        // Deterministic preservation makes the final-dose ordering observable.
        var potion = new ProductionChainCalculator.SmithingStepSupply("MelvorBase:SuperCraftingPotionP2B", 1, 0, .1, 0, 1)
            { IsCrafting = true };
        var stats = cut.Stats! with { Steps = 1, RawStepSkipping = .1, RawPreservation = 1,
            SkipOnEachStep = true, SmithingSupply = potion };
        ProductionChainNode Plan(EffectiveArtisanRecipeStats effective, ProductionTargetUnit unit, int target) =>
            ProductionChainCalculator.Calculate(new ProductionPlanRequest(new("Gem", target)
                { SourceSkillId = skill, SourceRecipeId = gem.RecipeId, Unit = unit },
                Inventory(("Uncut", 100)), [cut with { EntityId = skill, Stats = effective }], [gem with { SkillId = skill }])).Expected;
        Equal<decimal?>(2, Child(Plan(stats, ProductionTargetUnit.CompletedCrafts, 2), "Uncut").RequiredQuantity);
        Equal<decimal?>(1, Child(Plan(stats with { SmithingSupply = potion with { Quantity = 2 } },
            ProductionTargetUnit.CompletedCrafts, 2), "Uncut").RequiredQuantity);

        var chisel = new SmithingScarstoneSupply(1, 0, 1000, 1000, 1, 5, 5)
            { SupplyId = "MelvorBase:ElkAntlerChisel" };
        var combined = stats with { Steps = 3, RawStepSkipping = 1, RawPreservation = 0, RawDoubling = 1,
            SmithingSupply = potion with { SkipBonus = 1, MaterialPreservationBonus = 0 },
            SmithingScarstone = chisel };
        var result = Plan(combined, ProductionTargetUnit.SingleProductItems, 3);
        Equal<decimal?>(2, result.ExpectedCrafts);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(5), result.ProductionDuration);
        var real = Plan(stats with { SmithingSupply = null, RawPreservation = 0, RawStepSkipping = 0,
            RawDoubling = .04, SmithingScarstone = chisel with { DoublingBonus = .04 } },
            ProductionTargetUnit.SingleProductItems, 2);
        Equal<decimal?>(1.96m, real.ExpectedCrafts);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(1.96), real.ProductionDuration);
    }

    private static void CraftingLevelCreditsPreparationAndFiniteStepPotions()
    {
        const string skill = "MelvorBase:Crafting";
        var (leather, tanning) = Recipe("Tan", "Leather", 1, [new("Cowhide", 1)]);
        var (boots, crafting) = Recipe("Boots", "Boots", 1, [new("Leather", 1)]);
        var potion = new ProductionChainCalculator.SmithingStepSupply("CraftingPotion", 1, 0, 1);
        var effective = crafting.Stats! with { Steps = 5, RawInterval = 1_000,
            RawStepSkipping = 1, SkipOnEachStep = true, SmithingSupply = potion };
        var request = new ProductionPlanRequest(new("Boots", 1), Inventory(("Cowhide", 10)),
            [tanning with { EntityId = skill }, crafting with { EntityId = skill, Stats = effective }],
            [leather with { SkillId = skill }, boots with { SkillId = skill }], [])
            { Model = CalculationModel.NoPreservation };
        var tan = new ProductionChainCalculator.LevelRecipe("Tan", "Leather", 2, 0, tanning.Stats!, [])
            { StepArtisan = true, OrdinaryXp = 2 };
        var make = new ProductionChainCalculator.LevelRecipe("Boots", "Boots", 3, 0, effective, [])
            { StepArtisan = true, OrdinaryXp = 3, SmithingSupply = potion };
        var forecast = ProductionChainCalculator.ForecastLevel(request, [tan, make], 0, 10, 100, "Boots")!;
        Equal(2L, forecast.Steps.Sum(step => step.Actions));
        Equal<TimeSpan?>(TimeSpan.FromSeconds(9), forecast.Plan.ProductionDuration);
        Equal(true, forecast.BankedXp >= 10);
        var sized = ProductionChainCalculator.ForecastLevel(request,
            [tan, make with { Xp = 10, OrdinaryXp = 10 }], 0, 100, 100, "Boots")!;
        Equal(9L, sized.Steps.Single().Actions);
        var plannedLeather = Child(sized.Plan, "Leather");
        Equal<decimal?>(9, plannedLeather.RequiredQuantity);
        Equal<decimal?>(9, Child(plannedLeather, "Cowhide").InventoryUsed);
        Equal(true, sized.Steps.Single().EndXp >= 100);
        var locked = ProductionChainCalculator.ForecastLevel(request, [tan, make with { UnlockXp = 20 }], 0, 10, 100)!;
        Equal(true, locked.Steps.All(step => step.RecipeId == "Tan"));
    }

    private static void SmithingLevelReservesCompetingPotionForFasterCompletion()
    {
        const string skill = "MelvorBase:Smithing";
        const string potionId = "MelvorBase:SmithingPotionP2B";
        var potion = new ProductionChainCalculator.SmithingStepSupply(potionId, 4, 0, 1);
        var forge = Recipe("Forge", "Product", 1, [new("Bar", 1)], steps: 3, skip: 1);
        foreach (var prepSteps in new[] { 1, 2 })
        {
            var smelt = Recipe("Smelt", "Bar", 1, [new("Ore", 1)], interval: 5_000, steps: prepSteps, skip: 1);
            var smelting = smelt.Wrapper with { EntityId = skill, Stats = smelt.Wrapper.Stats! with { SmithingSupply = potion } };
            var forging = forge.Wrapper with { EntityId = skill, Stats = forge.Wrapper.Stats! with { SmithingSupply = potion } };
            ProductionChainCalculator.LevelRecipe[] methods =
            [
                new("Smelt", "Bar", 1, 0, smelting.Stats!, []) { Smithing = true, OrdinaryXp = 1, SmithingSupply = potion },
                new("Forge", "Product", 10, 0, forging.Stats!, []) { Smithing = true, OrdinaryXp = 10, SmithingSupply = potion }
            ];
            var request = new ProductionPlanRequest(new("Product", 1) { SourceSkillId = skill }, Inventory(("Ore", 8)),
                [smelting, forging], [smelt.Definition with { SkillId = skill }, forge.Definition with { SkillId = skill }])
                { Model = CalculationModel.Expected };
            var route = ProductionChainCalculator.ForecastLevel(request, methods, 0, 44, 100, "Forge")!;
            Equal(4L, route.Steps.Single().Actions);
            Equal<TimeSpan?>(TimeSpan.FromSeconds(20), route.Plan.PreparationDuration);
            Equal<TimeSpan?>(TimeSpan.FromSeconds(prepSteps == 1 ? 30 : 32), route.Plan.TotalDuration);
            var bars = Child(route.Plan, "Bar");
            Equal<decimal?>(4, Child(bars, "Ore").RequiredQuantity);
            var holder = prepSteps == 1 ? route.Plan : bars;
            Equal<decimal?>(4, Child(holder, potionId).RequiredQuantity);
            Equal(false, (prepSteps == 1 ? bars : route.Plan).Ingredients!.Any(row => row.Id == potionId));
        }
    }

    private static void SmithingLevelCreditsBarPreparationAndLocksFutureRecipes()
    {
        const string skill = "MelvorBase:Smithing";
        var (bar, smelting) = Recipe("Smelt", "Bar", 1, [new("Ore", 1)]);
        var (dagger, forging) = Recipe("Forge", "Dagger", 1, [new("Bar", 1)]);
        var external = new ProductionPlanRequest(new("Dagger", 1), Inventory(("Ore", 10)),
            [smelting with { EntityId = skill }, forging with { EntityId = skill }],
            [bar with { SkillId = skill }, dagger with { SkillId = skill }], []) { Model = CalculationModel.NoPreservation };
        var smelt = new ProductionChainCalculator.LevelRecipe("Smelt", "Bar", 2, 0, smelting.Stats!, [])
            { Smithing = true, OrdinaryXp = 2 };
        var forge = new ProductionChainCalculator.LevelRecipe("Forge", "Dagger", 3, 0, forging.Stats!, [])
            { Smithing = true, OrdinaryXp = 3 };
        var result = ProductionChainCalculator.ForecastLevel(external, [smelt, forge], 0, 12, 100, "Forge")!;
        Equal(true, result.Steps.Sum(step => step.Actions) < 4);
        Equal(true, result.Steps.Last().EndXp >= 12);
        Equal(true, result.Plan.PreparationDuration is { Ticks: > 0 });
        Equal(true, result.BankedXp >= 12);

        var gated = ProductionChainCalculator.ForecastLevel(external, [smelt, forge with { UnlockXp = 20 }], 0, 12, 100)!;
        Equal(true, gated.Steps.All(step => step.RecipeId == "Smelt"));
    }

    private static void ArtisanLevelCreditsExpectedPreparationWithoutRelaxingConfidence()
    {
        const string skill = "MelvorBase:Runecrafting";
        var (rune, makeRune) = Recipe("Rune", "Rune", 2, [new("Essence", 1)], doubling: .25);
        var (staff, makeStaff) = Recipe("Staff", "Staff", 1, [new("Rune", 3)]);
        var request = new ProductionPlanRequest(new("Staff", 1), Inventory(("Essence", 50)),
            [makeRune with { EntityId = skill }, makeStaff with { EntityId = skill }],
            [rune with { SkillId = skill }, staff with { SkillId = skill }])
            { Model = CalculationModel.NoPreservation };
        var methods = new ProductionChainCalculator.LevelRecipe[]
        {
            new("Rune", "Rune", 4, 0, makeRune.Stats!, []) { StepArtisan = true, OrdinaryXp = 4 },
            new("Staff", "Staff", 5, 0, makeStaff.Stats!, []) { StepArtisan = true, OrdinaryXp = 5 }
        };
        var forecast = ProductionChainCalculator.ForecastLevel(request, methods, 0, 70, 100, "Staff")!;
        Equal(7L, forecast.Steps.Single().Actions);
        Equal(true, forecast.Steps.Single().EndXp >= 70);
        var runes = Child(forecast.Plan, "Rune");
        Equal<decimal?>(21, runes.RequiredQuantity);
        Equal<decimal?>(11, Child(runes, "Essence").RequiredQuantity);
        Equal(false, runes.HasProductionConfidenceFallback);
    }
    private static void SmithingLevelComparesDistantUnlockBeyondTheBeam()
    {
        var (definition, wrapper) = Recipe("Forge", "Product", 1, [new("Ore", 1)]);
        var stats = wrapper.Stats!;
        var first = new ProductionChainCalculator.LevelRecipe("Forge", "Product", 1, 0, stats, []) { Smithing = true, OrdinaryXp = 1 };
        var later = Enumerable.Range(1, 20).Select(level => first with { Id = $"Forge{level}", UnlockXp = level * 10 }).ToArray();
        later[^1] = later[^1] with { Xp = 20, OrdinaryXp = 20 };
        var request = new ProductionPlanRequest(new("Product", 1), Inventory(("Ore", 1000)), [wrapper], [definition]);
        var forecast = ProductionChainCalculator.ForecastLevel(request, [first, .. later], 0, 300, 300)!;
        Equal("Forge20", forecast.Steps[^1].RecipeId);
        Equal<long?>(205, forecast.Plan.CraftsRequired);
    }

    private static void SmithingLevelBankToggleChangesAllocatedStockAndPreparation()
    {
        var (definition, wrapper) = Recipe("Forge", "Product", 1, [new("Ore", 1)]);
        var method = new ProductionChainCalculator.LevelRecipe("Forge", "Product", 1, 0, wrapper.Stats!, [])
            { Smithing = true, OrdinaryXp = 1 };
        var ore = new GatheringActivitySnapshot("Vein", "Ore", true, 1000, 1, 0, 1, new MiningCycle(1, 0, 0, 0));
        var request = new ProductionPlanRequest(new("Product", 1), Inventory(("Ore", 5)), [wrapper], [definition], [ore]);
        var bank = ProductionChainCalculator.ForecastLevel(request, [method], 0, 10, 10)!;
        var noBank = ProductionChainCalculator.ForecastLevel(request, [method], 0, 10, 10, useBankedMaterials: false)!;
        Equal(Child(bank.Plan, "Ore").RequiredQuantity, Child(noBank.Plan, "Ore").RequiredQuantity);
        Equal<decimal?>(5, Child(bank.Plan, "Ore").InventoryUsed);
        Equal<decimal?>(0, Child(noBank.Plan, "Ore").InventoryUsed);
        Equal(true, bank.Plan.PreparationDuration < noBank.Plan.PreparationDuration);
    }

    private static void SmithingLevelSharesCoalAcrossPreparedBarsAndStages()
    {
        var barIds = new[] { "Runite Bar", "Ironsteel Bar", "Dawnsteel Bar" };
        var coalCosts = new[] { 642, 2_929, 444_968 };
        var bars = barIds.Select((id, index) => Recipe($"Smelt {id}", id, 1, [new("Coal", coalCosts[index])])).ToArray();
        var methods = barIds.Select((id, index) =>
        {
            var forge = Recipe($"Work {id}", $"Product {index}", 1, [new(id, 1)]);
            double[] awards = [10, 40, 100];
            double[] unlocks = [0, 10, 50];
            double[] intervals = [1_000_000, 400_000, 1_000];
            return new ProductionChainCalculator.LevelRecipe(forge.Item1.RecipeId, $"Product {index}",
                awards[index], unlocks[index], forge.Item2.Stats! with { RawInterval = intervals[index] }, [])
                { Smithing = true, OrdinaryXp = awards[index] };
        }).ToArray();
        var coal = new GatheringActivitySnapshot("Coal Vein", "Coal", true, 1, 1, 0, 0, new MiningCycle(1, 0, 0, 0));
        var request = new ProductionPlanRequest(new("Product 2", 1),
            Inventory(("Coal", 6_438), (barIds[0], 0), (barIds[1], 0), (barIds[2], 0)),
            bars.Select(bar => bar.Item2).ToArray(), bars.Select(bar => bar.Item1).ToArray(), [coal]);
        var bank = ProductionChainCalculator.ForecastLevel(request, methods, 0, 150, 150)!;
        var noBank = ProductionChainCalculator.ForecastLevel(request, methods, 0, 150, 150, useBankedMaterials: false)!;
        Equal(true, bank.Steps.Select(step => step.RecipeId).SequenceEqual(methods.Select(method => method.Id)));
        Equal(true, noBank.Steps.Select(step => step.RecipeId).SequenceEqual(bank.Steps.Select(step => step.RecipeId)));
        var allocations = barIds.Select(id => Child(Child(bank.Plan, id), "Coal")).ToArray();
        Equal(true, allocations.Select(node => node.AvailableStock).SequenceEqual(new decimal?[] { 6_438, 5_796, 2_867 }));
        Equal(true, allocations.Select(node => node.InventoryUsed).SequenceEqual(new decimal?[] { 642, 2_929, 2_867 }));
        Equal<decimal?>(442_101, allocations.Sum(node => node.ShortageQuantity));
        Equal<TimeSpan?>(TimeSpan.FromMilliseconds(6_438), noBank.Plan.PreparationDuration - bank.Plan.PreparationDuration);
        foreach (var id in barIds)
            Equal<decimal?>(0, Child(Child(noBank.Plan, id), "Coal").InventoryUsed);
        Equal<long?>(6_438, request.Inventory.GetItemQuantity("Coal"));
        Equal(true, allocations.Select(node => node.RequiredQuantity).SequenceEqual(new decimal?[] { 642, 2_929, 444_968 }));
        Equal(true, allocations.Select(node => node.ShortageQuantity).SequenceEqual(new decimal?[] { 0, 0, 442_101 }));
    }

    private static void SmithingRankingRejectsChangedCandidateStockOrEquippedDoses()
    {
        var items = new Dictionary<string, long> { ["Coal"] = 6_438, ["AlternativeBar"] = 0 };
        var wallet = new Dictionary<string, long> { ["GP"] = 100 };
        var captured = new SmithingRankingStock(new ProductionInventory(null, wallet, items), [("Potion", 8, .08)]);
        var currentEquipment = captured.Equipped;
        bool IsCurrent() => captured.IsCurrent(currentEquipment,
            id => items.TryGetValue(id, out var quantity) ? quantity : null,
            id => wallet.TryGetValue(id, out var quantity) ? quantity : null);

        Equal(true, IsCurrent());
        items["Unrelated"] = 15;
        Equal(true, IsCurrent());
        items["AlternativeBar"] = 1;
        Equal(false, IsCurrent());
        items["AlternativeBar"] = 0;
        items["Coal"]--;
        Equal(false, IsCurrent());
        items["Coal"]++;
        wallet["GP"]--;
        Equal(false, IsCurrent());
        wallet["GP"]++;
        currentEquipment = [("Potion", 7, .08)];
        Equal(false, IsCurrent());
        currentEquipment = [("OtherPotion", 8, .08)];
        Equal(false, IsCurrent());
        currentEquipment = [];
        Equal(false, IsCurrent());
    }

    private static void SmithingRankingWithoutBankedItemsStillChecksWalletAndPotions()
    {
        var inventory = new ProductionInventory(null, new Dictionary<string, long> { ["GP"] = 100 },
            new Dictionary<string, long> { ["Coal"] = 6_438 });
        var captured = new SmithingRankingStock(inventory, [("Potion", 8, .08)]);
        Equal(true, captured.IsCurrent(captured.Equipped, _ => 0, _ => 100, useBankedItems: false));
        Equal(false, captured.IsCurrent(captured.Equipped, _ => 0, _ => 99, useBankedItems: false));
        Equal(false, captured.IsCurrent(captured.Equipped, _ => 0, _ => null, useBankedItems: false));
        Equal(false, captured.IsCurrent([("Potion", 7, .08)], _ => 0, _ => 100, useBankedItems: false));
        Equal(false, captured.IsCurrent([("Potion", 8, .10)], _ => 0, _ => 100, useBankedItems: false));
    }

    private static void SmithingGoldAnvilUsesSyntheticItemCreditWithoutInventory()
    {
        var (definition, wrapper) = Recipe("Forge", "Product", 6, [new("Input", 3)], doubling: 0.5);
        var target = ProductionTarget.FromItemValue("Product", 0, 46, 1, wrapper.EntityId, definition.RecipeId)!;
        var inventory = Inventory(("Input", 100), ("Product", 100));
        ProductionChainEstimates Plan(ProductionTarget choice) =>
            ProductionChainCalculator.Calculate(new(choice, inventory, [wrapper], [definition]));

        var plain = Plan(target);
        Equal<long?>(6, plain.Expected.CraftsRequired);
        var anvil = target with { SacrificialAnvil = new(46, 1) };
        var sacrificed = Plan(anvil);
        Equal<long?>(8, sacrificed.Expected.CraftsRequired);
        Equal<long?>(8, sacrificed.Conservative.CraftsRequired);
        Equal<decimal?>(24, Child(sacrificed.Expected, "Input").RequiredQuantity);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(8), sacrificed.Expected.TotalDuration);
        Equal(0, sacrificed.Expected.Outputs!.Count);
        Equal(true, plain.Expected.Outputs!.Count > 0);
        // Seven six-unit synthetic credits are needed irrespective of wallet payout.
        Equal<long?>(7, Plan(anvil with { SacrificialAnvil = anvil.SacrificialAnvil! with { RemainingGp = 37 } })
            .Expected.CraftsRequired);
    }

    private static void SmithingGoldRepairKitConvertsNativeGpToFiveItemLots()
    {
        var (definition, wrapper) = Recipe("RepairKit", "Kit", 5, [new("Spike", 30), new("String", 30)], doubling: .14);
        var target = ProductionTarget.FromItemValue("Kit", 2_044_500, 84_000_000, 535, wrapper.EntityId, definition.RecipeId)!;
        Equal(153_188L, target.Quantity);
        var request = new ProductionPlanRequest(target, Inventory(("Spike", 1_000_000), ("String", 1_000_000)), [wrapper], [definition]);
        Equal<long?>(26_876, ProductionChainCalculator.Calculate(request).Expected.CraftsRequired);
        var anvil = new ProductionPlanRequest(target with { SacrificialAnvil = new(81_955_500, 535) },
            request.Inventory, [wrapper], [definition]);
        Equal<long?>(30_638, ProductionChainCalculator.Calculate(anvil).Expected.CraftsRequired);
    }

    private static void SmithingCompletionPotionPreservesTheFinalSkipAndContinues()
    {
        var (recipe, wrapper) = Recipe("Forge", "Dagger", 1, [new("Bar", 1)]);
        var target = new ProductionTarget("Dagger", 1) { SourceRecipeId = recipe.RecipeId, Unit = ProductionTargetUnit.CompletedCrafts };
        TimeSpan? Forecast(double preservation)
        {
            var stats = wrapper.Stats! with
            {
                Steps = 5, RawStepSkipping = 1, SkipOnEachStep = true,
                SmithingSupply = new("Potion", 1, preservation, 1)
            };
            return ProductionChainCalculator.Calculate(new(target, Inventory(("Bar", 1)), [wrapper with { Stats = stats }], [recipe]))
                .Expected.ProductionDuration;
        }
        Equal<TimeSpan?>(TimeSpan.FromSeconds(4), Forecast(0));
        Equal<TimeSpan?>(TimeSpan.FromSeconds(3.5), Forecast(.5));
        Equal<TimeSpan?>(TimeSpan.FromSeconds(3), Forecast(1));
    }

    private static void SmithingPreparationSharesPotionDosesWithTheFinalRecipe()
    {
        var (smelt, smelting) = Recipe("Smelt", "Bar", 1, [new("Ore", 1)]);
        var (forge, forging) = Recipe("Forge", "Dagger", 1, [new("Bar", 2)]);
        var supply = new ProductionChainCalculator.SmithingStepSupply("Potion", 1, 0, 1);
        smelting = smelting with { Stats = smelting.Stats! with { SmithingSupply = supply } };
        forging = forging with { Stats = forging.Stats! with { Steps = 3, RawStepSkipping = 1, SkipOnEachStep = true, SmithingSupply = supply } };
        var target = new ProductionTarget("Dagger", 1) { SourceRecipeId = forge.RecipeId, Unit = ProductionTargetUnit.CompletedCrafts };
        ProductionChainNode Forecast(int bars) => ProductionChainCalculator.Calculate(
            new(target, Inventory(("Ore", 2), ("Bar", bars)), [smelting, forging], [smelt, forge])).Expected;
        var prepareBars = Forecast(0);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(2), prepareBars.PreparationDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(3), prepareBars.ProductionDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(2), Forecast(2).ProductionDuration);
    }

    private static void SmithingGpPotionUsesPostSpendRewardAndKeepsAnvilCredit()
    {
        var (recipe, wrapper) = Recipe("Smelt", "Bar", 1, [new("Ore", 1)], doubling: 1);
        var target = ProductionTarget.FromItemValue("Bar", 0, 100, 50, wrapper.EntityId, recipe.RecipeId)!;
        ProductionChainNode Forecast(long doses, double preservation, bool anvil = false)
        {
            var stats = wrapper.Stats! with
            {
                RawPreservation = .1, SmithingSupply = new("Potion", doses, preservation, 0, 1, .1)
            };
            var objective = anvil ? target with { SacrificialAnvil = new(100, 50) } : target;
            return ProductionChainCalculator.Calculate(new ProductionPlanRequest(objective, Inventory(("Ore", 2)),
                [wrapper with { Stats = stats }], [recipe]) { Model = CalculationModel.Expected }).Expected;
        }
        Equal<TimeSpan?>(TimeSpan.FromSeconds(2), Forecast(1, 0).ProductionDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(1.5), Forecast(1, .5).ProductionDuration);
        Equal<long?>(1, Forecast(2, 0).CraftsRequired);
        Equal<decimal?>(2, Child(Forecast(1, 0), "Ore").RequiredQuantity);
        Equal<long?>(2, Forecast(2, 0, anvil: true).CraftsRequired);
    }

    private static void SmithingScarstoneRetainsFinalRewardAndTimer()
    {
        var (recipe, wrapper) = Recipe("Smelt", "Bar", 1, [new("Ore", 1)]);
        var stone = new SmithingScarstoneSupply(1, 0, 1000, 900, 1, 10, 11);
        var stats = wrapper.Stats! with { RawInterval = 900, Steps = 1, RawDoubling = 1, SmithingScarstone = stone };
        var target = ProductionTarget.FromItemValue("Bar", 0, 100, 50, wrapper.EntityId, recipe.RecipeId)!;
        ProductionChainNode Forecast(ProductionTarget objective, SmithingScarstoneSupply supply) =>
            ProductionChainCalculator.Calculate(new ProductionPlanRequest(objective, Inventory(("Ore", 20)),
                [wrapper with { Stats = stats with { SmithingScarstone = supply } }], [recipe])
                { Model = CalculationModel.Expected }).Expected;
        var rewarded = Forecast(target, stone);
        Equal<long?>(1, rewarded.CraftsRequired);
        Equal<TimeSpan?>(TimeSpan.FromMilliseconds(900), rewarded.ProductionDuration);
        var anvil = Forecast(target with { SacrificialAnvil = new(100, 50) }, stone);
        Equal<long?>(2, anvil.CraftsRequired);
        Equal<TimeSpan?>(TimeSpan.FromMilliseconds(1800), anvil.ProductionDuration);
        Equal(0, anvil.Outputs!.Count);
        var crafts = new ProductionTarget("Bar", 3) { SourceRecipeId = recipe.RecipeId, Unit = ProductionTargetUnit.CompletedCrafts };
        Equal<TimeSpan?>(TimeSpan.FromMilliseconds(2800), Forecast(crafts, stone).ProductionDuration);
        Equal<TimeSpan?>(TimeSpan.FromMilliseconds(2750), Forecast(crafts, stone with { Preservation = .5 }).ProductionDuration);
        Equal<TimeSpan?>(TimeSpan.FromMilliseconds(2700), Forecast(crafts, stone with { Preservation = 1 }).ProductionDuration);

        ProductionChainNode Combined(long doses) => ProductionChainCalculator.Calculate(new ProductionPlanRequest(target,
            Inventory(("Ore", 20)), [wrapper with { Stats = stats with { SmithingScarstone = stone with { DoublingBonus = .5 },
                SmithingSupply = new("Potion", doses, 0, 0, .5) } }], [recipe]) { Model = CalculationModel.Expected }).Expected;
        // Scarstone retains its final charge's doubling, but the final potion charge expires first.
        Equal<TimeSpan?>(TimeSpan.FromMilliseconds(1350), Combined(1).ProductionDuration);
        Equal<TimeSpan?>(TimeSpan.FromMilliseconds(900), Combined(2).ProductionDuration);
    }

    private static void SmithingScarstoneAndPotionShareIndependentDepletion()
    {
        var (smelt, smelting) = Recipe("Smelt", "Bar", 1, [new("Ore", 1)]);
        var (forge, forging) = Recipe("Forge", "Dagger", 1, [new("Bar", 1)]);
        var stone = new SmithingScarstoneSupply(1, 0, 1000, 900, 0, 10, 11);
        var potion = new ProductionChainCalculator.SmithingStepSupply("Potion", 2, 0, 1);
        smelting = smelting with { Stats = smelting.Stats! with { RawInterval = 900, Steps = 1, SmithingScarstone = stone, SmithingSupply = potion } };
        forging = forging with { Stats = forging.Stats! with { RawInterval = 900, Steps = 3, RawStepSkipping = 1,
            SkipOnEachStep = true, SmithingScarstone = stone, SmithingSupply = potion } };
        var target = new ProductionTarget("Dagger", 2) { SourceRecipeId = forge.RecipeId, Unit = ProductionTargetUnit.CompletedCrafts };
        ProductionChainNode Forecast(int bars) => ProductionChainCalculator.Calculate(new(target,
            Inventory(("Ore", 2), ("Bar", bars)), [smelting, forging], [smelt, forge])).Expected;
        var prepared = Forecast(0);
        Equal<TimeSpan?>(TimeSpan.FromMilliseconds(1800), prepared.PreparationDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(6), prepared.ProductionDuration);
        // Both supplies survive the first skipped step; the potion ends on the first completion.
        // Scarstone retains both accelerated steps and the next timer interval.
        Equal<TimeSpan?>(TimeSpan.FromMilliseconds(4700), Forecast(2).ProductionDuration);

        var preserved = forging with { Stats = forging.Stats! with
        {
            SmithingScarstone = stone with { Preservation = .5 }, SmithingSupply = potion with { Quantity = 3 }
        } };
        var three = new ProductionTarget("Dagger", 3) { SourceRecipeId = forge.RecipeId, Unit = ProductionTargetUnit.CompletedCrafts };
        var stochastic = ProductionChainCalculator.Calculate(new(three, Inventory(("Bar", 3)), [preserved], [forge])).Expected;
        // Conditional on the Scarstone depleting on crafts one, two, or later, the accelerated
        // prefix takes two, four, or seven ticks respectively. Carryover adds 0.75 ticks.
        Equal<TimeSpan?>(TimeSpan.FromMilliseconds(6550), stochastic.ProductionDuration);
    }

    private static void SmithingScarstoneLevelCreditsFinitePreparationXp()
    {
        const string skill = "MelvorBase:Smithing";
        var (smelt, smelting) = Recipe("Smelt", "Bar", 1, [new("Ore", 1)]);
        var (forge, forging) = Recipe("Forge", "Dagger", 1, [new("Bar", 1)]);
        var stone = new SmithingScarstoneSupply(1, 0, 1000, 900, 0, 10, 11);
        var barStats = smelting.Stats! with { RawInterval = 900, Steps = 1, SmithingScarstone = stone };
        var daggerStats = forging.Stats! with { RawInterval = 900, Steps = 1, SmithingScarstone = stone };
        var methods = new ProductionChainCalculator.LevelRecipe[]
        {
            new("Smelt", "Bar", 11, 0, barStats, []) { Smithing = true, OrdinaryXp = 10 },
            new("Forge", "Dagger", 11, 0, daggerStats, []) { Smithing = true, OrdinaryXp = 10 }
        };
        var request = new ProductionPlanRequest(new("Dagger", 1), Inventory(("Ore", 10)),
            [smelting with { EntityId = skill, Stats = barStats }, forging with { EntityId = skill, Stats = daggerStats }],
            [smelt with { SkillId = skill }, forge with { SkillId = skill }]) { Model = CalculationModel.NoPreservation };
        var forecast = ProductionChainCalculator.ForecastLevel(request, methods, 0, 21, 100, "Forge")!;
        Equal(1L, forecast.Steps.Single().Actions);
        Equal(21d, forecast.Steps.Single().EndXp);
        Equal<TimeSpan?>(TimeSpan.FromMilliseconds(900), forecast.Plan.PreparationDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(1), forecast.Plan.ProductionDuration);
        var anvil = ProductionChainCalculator.ForecastLevel(request,
            [methods[0], methods[1] with { Xp = 22, Sacrificed = true }], 0, 31, 100, "Forge")!;
        Equal(1L, anvil.Steps.Single().Actions);
        Equal(31d, anvil.Steps.Single().EndXp);
    }

    private static void SmithingOptimizerComparesOwnedVariantsAndScarstone()
    {
        const string skill = "MelvorBase:Smithing";
        var (recipe, wrapper) = Recipe("Forge", "Dagger", 1, [new("Bar", 1)]);
        var first = ProductionChainCalculator.SmithingPotionIds[5];
        var second = ProductionChainCalculator.SmithingPotionIds[0];
        var stone = new SmithingScarstoneSupply(0, 0, 1000, 800, 0, 10, 11);
        var stats = wrapper.Stats! with
        {
            Steps = 3, RawInterval = 1000, RawStepSkipping = 0, SkipOnEachStep = true,
            SmithingOptimization = new(ProductionChainCalculator.SmithingPotionIds.Select((id, index) =>
                new ProductionChainCalculator.SmithingStepSupply(id, 0, 0, index == 5 ? 1 : .1 * (index + 1))).ToArray(), stone)
        };
        var target = new ProductionTarget("Dagger", 4) { SourceSkillId = skill, SourceRecipeId = recipe.RecipeId, Unit = ProductionTargetUnit.CompletedCrafts };
        var stock = ProductionChainCalculator.SmithingPotionIds.Select(id => (id, id == first ? 8 : 12))
            .Concat([("Bar", 4), (SmithingScarstoneSupply.ItemId, 4)]).ToArray();
        var request = new ProductionPlanRequest(target, Inventory(stock),
            [wrapper with { EntityId = skill, Stats = stats }], [recipe with { SkillId = skill }]);
        var plan = ProductionChainCalculator.Calculate(request).Expected;
        Equal<TimeSpan?>(TimeSpan.FromMilliseconds(6400), plan.TotalDuration);
        Equal<decimal?>(8, Child(plan, first).InventoryUsed);
        Equal<decimal?>(4, Child(plan, SmithingScarstoneSupply.ItemId).InventoryUsed);
        Equal(false, plan.Ingredients!.Any(child => child.Id == second));
        var ranked = ProductionChainCalculator.RankRecipes(request, [new(0, target)], default, allowSingleCompleteRoute: true)!;
        Equal(plan.TotalDuration, ranked.Estimate.TotalDuration);
    }

    private static void SmithingOptimizerProcuresPotionsAndRejectsCircularInputs()
    {
        const string skill = "MelvorBase:Smithing";
        var potion = ProductionChainCalculator.SmithingPotionIds[0];
        var (recipe, wrapper) = Recipe("Forge", "Dagger", 1, [new("Bar", 1)]);
        var stats = wrapper.Stats! with { Steps = 3, RawStepSkipping = 0, SkipOnEachStep = true,
            SmithingOptimization = new([new(potion, 0, 0, 1)], null) };
        var target = new ProductionTarget("Dagger", 10) { SourceSkillId = skill, SourceRecipeId = recipe.RecipeId, Unit = ProductionTargetUnit.CompletedCrafts };
        ProductionChainNode Forecast(string ingredient)
        {
            var (brew, brewing) = Recipe("Brew", potion, 5, [new(ingredient, 1)]);
            var request = new ProductionPlanRequest(target, Inventory(("Bar", 10), ("Herb", 10), ("Dagger", 0), (potion, 0)),
                [wrapper with { EntityId = skill, Stats = stats }, brewing with { Stats = brewing.Stats! with { RawInterval = 100 } }],
                [recipe with { SkillId = skill }, brew]);
            return ProductionChainCalculator.Calculate(request).Expected;
        }
        var assisted = Forecast("Herb");
        Equal(true, assisted.TotalDuration < TimeSpan.FromSeconds(30));
        Equal(true, Child(assisted, potion).ShortageQuantity > 0);
        Equal(true, Child(Child(assisted, potion), "Herb").RequiredQuantity > 0);
        var circular = Forecast("Dagger");
        Equal<TimeSpan?>(TimeSpan.FromSeconds(30), circular.TotalDuration);
        Equal(false, circular.Ingredients!.Any(child => child.Id == potion));
    }

    private static void SmithingOptimizerUsesPartialCoverageAndSharesPreparationStock()
    {
        const string skill = "MelvorBase:Smithing";
        var potion = ProductionChainCalculator.SmithingPotionIds[0];
        var (recipe, wrapper) = Recipe("Forge", "Dagger", 1, [new("Bar", 1)]);
        var target = new ProductionTarget("Dagger", 10) { SourceSkillId = skill, SourceRecipeId = recipe.RecipeId, Unit = ProductionTargetUnit.CompletedCrafts };
        var stone = new SmithingScarstoneSupply(0, 0, 1000, 800, 0, 10, 11);
        var stats = wrapper.Stats! with { Steps = 3, RawStepSkipping = 0, SkipOnEachStep = true,
            SmithingOptimization = new([new(potion, 0, 0, 1)], stone) };
        ProductionChainNode Forecast(string input)
        {
            var (brew, brewing) = Recipe("Brew", potion, 1, [new(input, 1)]);
            return ProductionChainCalculator.Calculate(new ProductionPlanRequest(target,
                Inventory(("Bar", 10), ("Herb", 4), (potion, 0), (SmithingScarstoneSupply.ItemId, 0)),
                [wrapper with { EntityId = skill, Stats = stats }, brewing with { Stats = brewing.Stats! with { RawInterval = 100 } }],
                [recipe with { SkillId = skill }, brew], accessibleUntimedSources: new Dictionary<string, string>
                { [SmithingScarstoneSupply.ItemId] = "Combat" })).Expected;
        }
        var partial = Forecast("Herb");
        Equal(true, Child(partial, potion).RequiredQuantity is > 0 and <= 4);
        Equal(true, partial.TotalDuration < TimeSpan.FromSeconds(30));
        Equal(false, partial.Ingredients!.Any(row => row.Id == SmithingScarstoneSupply.ItemId));
        var shared = Forecast("Bar");
        Equal<TimeSpan?>(TimeSpan.FromSeconds(30), shared.TotalDuration);
        Equal(false, shared.Ingredients!.Any(row => row.Id == potion));
    }

    private static void RecursiveFiniteRewardBudgetsShareArtisanAndGatheringPhases()
    {
        var parent = Recipe("Final", "Final", 1, [new("Part", 8)]);
        var part = Recipe("Part", "Part", 1, [new("Ore", 1)]);
        var ordinary = part.Wrapper.Stats!;
        var product = new RecipeProduct("Part", 1, 1);
        (string Skill, EffectiveArtisanRecipeStats Stats)[] sources =
        [
            ("Fletching", ordinary with { RawDoubling = 1, SmithingScarstone = new(2, 0, 1000, 1000, 1, 1, 1)
                { SupplyId = "MelvorBase:ElkAntlerCarver" } }),
            ("Runecrafting", ordinary with { Products = [product with { Quantity = 2 }], RuneSupply = new("RunePotion", 2, 0, product, 2) }),
            ("Herblore", ordinary with { Products = [product with { Quantity = 2 }], Herblore = new(10, 0, 0, 0, 1000),
                HerbloreSupply = new("BrewPotion", 2, 0, product, 0, 0) }),
            ("Firemaking", ordinary with { FiremakingSupply = new([new("Blackstone", 2, 0, true)],
                [new(1000, 0, 0, [product]), new(1000, 0, 1, [product])]) })
        ];
        foreach (var (skill, stats) in sources)
        {
            var request = new ProductionPlanRequest(new("Final", 1), Inventory(("Ore", 8)),
                [parent.Wrapper, part.Wrapper with { EntityId = "MelvorBase:" + skill, Stats = stats }],
                [parent.Definition, part.Definition with { SkillId = "MelvorBase:" + skill }])
                { Model = CalculationModel.Expected };
            var plan = Child(ProductionChainCalculator.Calculate(request).Expected, "Part");
            Equal<long?>(6, plan.CraftsRequired);
            Equal<decimal?>(6, Child(plan, "Ore").RequiredQuantity);
            Equal(false, plan.HasConfidenceFallback);
        }

        var fishing = new FishingCycle(new(1000, 1000, 1, 1), [new("Part", 1, 1, 1)])
        {
            Potion = new("FishPotion", 2, 0, new(1000, 1000, 1, 0), new(1000, 1000, 1, 0))
        };
        var spot = new GatheringActivitySnapshot("Spot", "Part", true, null, null, null, 1, fishing);
        Equal<(long Bait, long Potion)?>( (0, 2), GatheringCalculator.BudgetFiniteFishingAcquisition(spot, 8, .05, default));
        var rock = new MiningCycle(1, 0, 0, 0);
        rock = rock with { FiniteSupplies = new([new("MiningPotion", 2, 0, false)],
            [new(1000, 1, 1, 0, rock), new(1000, 1, 2, 0, rock)]) };
        var mine = new GatheringActivitySnapshot("Rock", "Part", true, 1000, 1, 1, 0, rock);
        Equal(2L, GatheringCalculator.BudgetFiniteMiningAcquisition(mine, 8, .05, default)!["MiningPotion"]);
    }

    private static void RecursiveCoveredArtisanDoublingBudgetsOutputAndRespectsFinalDose()
    {
        var forge = Recipe("Final", "Final", 1, [new("Part", 8)]);
        var part = Recipe("Part", "Part", 1, [new("Ore", 1)]);
        ProductionChainNode Forecast(string skill, bool tool, int doses, double doubling = 1, bool nested = false)
        {
            var stats = part.Wrapper.Stats! with
            {
                RawDoubling = doubling,
                SmithingSupply = tool ? null : new("Potion", doses, 0, 0, doubling),
                SmithingScarstone = tool ? new(doses, 0, 1000, 1000, doubling, 10, 10) { SupplyId = "Chisel" } : null
            };
            var ore = Recipe("Ore", "Ore", 1, [new("Raw", 1)]);
            var wrappers = new List<EffectiveArtisanRecipeSnapshot> { forge.Wrapper, part.Wrapper with { EntityId = skill, Stats = stats } };
            var definitions = new List<ArtisanRecipeSnapshot> { forge.Definition, part.Definition with { SkillId = skill } };
            if (nested)
            {
                wrappers.Add(ore.Wrapper with { EntityId = skill, Stats = ore.Wrapper.Stats! with
                    { SmithingSupply = new("Potion", doses, 0, 0) } });
                definitions.Add(ore.Definition with { SkillId = skill });
            }
            var request = new ProductionPlanRequest(new("Final", 1), nested ? Inventory(("Raw", 8)) : Inventory(("Ore", 8)),
                wrappers, definitions) { Model = CalculationModel.Expected };
            return Child(ProductionChainCalculator.Calculate(request).Expected, "Part");
        }

        var smithing = Forecast("MelvorBase:Smithing", false, 5);
        Equal<long?>(4, smithing.CraftsRequired);
        Equal<decimal?>(4, Child(smithing, "Ore").RequiredQuantity);
        Equal<decimal?>(4, Child(smithing, "Potion").RequiredQuantity);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(4), smithing.ProductionDuration);
        var finalDose = Forecast("MelvorBase:Smithing", false, 4);
        Equal<long?>(5, finalDose.CraftsRequired);
        Equal<decimal?>(5, Child(finalDose, "Ore").RequiredQuantity);
        Equal<decimal?>(4, Child(finalDose, "Potion").RequiredQuantity);
        var crafting = Forecast("MelvorBase:Crafting", true, 4);
        Equal<long?>(4, crafting.CraftsRequired);
        Equal<decimal?>(4, Child(crafting, "Ore").RequiredQuantity);
        Equal<decimal?>(4, Child(crafting, "Chisel").RequiredQuantity);

        var stochastic = Forecast("MelvorBase:Smithing", false, 9, doubling: .5);
        var materials = Child(stochastic, "Ore").RequiredQuantity;
        Equal(true, stochastic.ExpectedCrafts < materials && materials < 8);
        Equal(materials, Child(stochastic, "Potion").RequiredQuantity);

        var rollback = Forecast("MelvorBase:Smithing", false, 5, nested: true);
        Equal<long?>(8, rollback.CraftsRequired);
        Equal<decimal?>(8, Child(Child(rollback, "Ore"), "Raw").InventoryUsed);
        Equal<decimal?>(5, Child(Child(rollback, "Ore"), "Potion").RequiredQuantity);
        Equal(false, rollback.Ingredients!.Any(row => row.Id == "Potion"));
    }

    private static void SmithingCombinedOutputForecastCreditsSequentialDoublingPhases()
    {
        var (recipe, wrapper) = Recipe("Smelt", "Bar", 1, [new("Ore", 1)], doubling: 1);
        var target = new ProductionTarget("Bar", 8) { SourceRecipeId = recipe.RecipeId, Unit = ProductionTargetUnit.SingleProductItems };
        var stats = wrapper.Stats! with { RawInterval = 900, Steps = 2, RawStepSkipping = 0, SkipOnEachStep = true,
            SmithingScarstone = new(4, 0, 1000, 900, .5, 10, 11), SmithingSupply = new("Potion", 5, 0, 0, .5) };
        var result = ProductionChainCalculator.Calculate(new ProductionPlanRequest(target, Inventory(("Ore", 8)),
            [wrapper with { Stats = stats }], [recipe]) { Model = CalculationModel.Expected }).Expected;
        // Two crafts receive both bonuses, then two more retain the Scarstone bonus.
        // A single-prefix comparison missed the second phase and estimated six crafts.
        Equal<decimal?>(5, result.ExpectedCrafts);
        Equal<TimeSpan?>(TimeSpan.FromMilliseconds(9100), result.ProductionDuration);

        const string skill = "MelvorBase:Smithing";
        var potion = ProductionChainCalculator.SmithingPotionIds[2];
        var ordinary = stats with { RawInterval = 1000, RawDoubling = 0, SmithingScarstone = null, SmithingSupply = null,
            SmithingOptimization = new([new(potion, 0, 0, 0, .5)], new(0, 0, 1000, 900, .5, 10, 11)) };
        var gp = ProductionTarget.FromItemValue("Bar", 0, 8, 1, skill, recipe.RecipeId)!;
        ProductionChainNode Optimized(ProductionTarget objective) => ProductionChainCalculator.Calculate(new ProductionPlanRequest(objective,
            Inventory(("Ore", 8), (potion, 5), (SmithingScarstoneSupply.ItemId, 4)),
            [wrapper with { EntityId = skill, Stats = ordinary }], [recipe with { SkillId = skill }]) { Model = CalculationModel.Expected }).Expected;
        Equal<decimal?>(5, Optimized(gp).ExpectedCrafts);
        Equal<decimal?>(8, Optimized(gp with { SacrificialAnvil = new(8, 1) }).ExpectedCrafts);
    }

    private static void SmithingLargeCoverageDoesNotAssumeFullBoostAtMeanDepletion()
    {
        var (recipe, wrapper) = Recipe("Forge", "Dagger", 1, [new("Bar", 1)]);
        var target = new ProductionTarget("Dagger", 1000) { SourceRecipeId = recipe.RecipeId, Unit = ProductionTargetUnit.CompletedCrafts };
        var stats = wrapper.Stats! with { RawInterval = 900, Steps = 1,
            SmithingScarstone = new(500, .5, 1000, 900, 0, 10, 11) };
        var plan = ProductionChainCalculator.Calculate(new(target, Inventory(("Bar", 1000)), [wrapper with { Stats = stats }], [recipe])).Expected;
        // The old min(N, E[T]) approximation assigned every craft the accelerated interval.
        Equal(true, plan.ProductionDuration > TimeSpan.FromSeconds(900));
        Equal(true, plan.ProductionDuration < TimeSpan.FromSeconds(905));
    }

    private static void SmithingOptimizerLevelUsesBankedScarstonesAndKeepsFixedRecipe()
    {
        const string skill = "MelvorBase:Smithing";
        var (recipe, wrapper) = Recipe("Forge", "Dagger", 1, [new("Bar", 1)]);
        var stone = new SmithingScarstoneSupply(0, 0, 1000, 800, 0, 10, 11);
        var stats = wrapper.Stats! with { Steps = 1, RawInterval = 1000, SmithingOptimization = new([], stone) };
        var method = new ProductionChainCalculator.LevelRecipe("Forge", "Dagger", 10, 0, stats, []) { Smithing = true, OrdinaryXp = 10 };
        var request = new ProductionPlanRequest(new("Dagger", 1), Inventory(("Bar", 10), (SmithingScarstoneSupply.ItemId, 10)),
            [wrapper with { EntityId = skill, Stats = stats }], [recipe with { SkillId = skill }]);
        var plan = ProductionChainCalculator.ForecastLevel(request, [method], 0, 110, 110, "Forge")!;
        Equal(10L, plan.Steps.Single().Actions);
        Equal(110d, plan.Steps.Single().EndXp);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(8), plan.Plan.TotalDuration);
        Equal<decimal?>(10, Child(plan.Plan, SmithingScarstoneSupply.ItemId).InventoryUsed);
        Equal("Forge", plan.Steps.Single().RecipeId);
        Equal(110d, plan.BankedXp);
    }

    private static void MasteryObjectiveHeaderUsesNativeActivityNames()
    {
        Equal("Cut Teak Trees", ProductionPlanLabels.CutTreeTitle("Teak Tree"));
        Equal("Cut Flax Bushes", ProductionPlanLabels.CutTreeTitle("Flax Bush"));
        Equal("Break Iron Ore Veins", ProductionPlanLabels.BreakRockTitle("Iron Ore"));
        Equal("Break Topaz Veins", ProductionPlanLabels.BreakRockTitle("Topaz Vein"));
        Equal("Catch Fish in Rapid Runs", ProductionPlanLabels.FishingTitle("Rapid Runs"));
        Equal("Trap Animals in Woodlands", ProductionPlanLabels.HuntingTitle("Woodlands"));
        Equal("Create Adamant Daggers", ProductionPlanLabels.CreateTitle("Adamant Daggers", countOutput: false));
        Equal("Produce Adamant Daggers", ProductionPlanLabels.CreateTitle("Adamant Daggers", countOutput: true));
        Equal("Dragon Gear Melee Weapons", ProductionPlanLabels.CategoryTitle("Dragon Gear", "Melee Weapons", "Gear"));
        Equal("Brew Woodcutting Potions (P2)", ProductionPlanLabels.BrewTitle("Woodcutting Potion", 2, potionGroup: true));
    }

    private static void ThievingEstimatesAttemptsStunsAndFiniteLockpicks()
    {
        var cycle = new ThievingCycle(.5, 1_000, 2_000, .25, 0, 25, 7, true, "District", null, new("Lockpick", 2));
        var source = new GatheringActivitySnapshot("Citizen", "", true, null, null, null, null, cycle)
            { Identity = new("Thieving", "Thieving", "Citizen") };
        var target = new GatheringObjectiveTarget("Thieving", "Citizen", 3);
        var stock = Inventory(("Lockpick", 3));
        var count = ProductionChainCalculator.Calculate(target, source, stock).Expected;
        Equal<long?>(6, count.Gathering!.CyclesRequired);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(10.5), count.TotalDuration);
        var picks = Child(count, "Lockpick").Lockpicks!;
        Equal(2L, picks.EquippedUsed);
        Equal(3L, picks.BankUsed);
        Equal<long?>(1, picks.Shortage);
        var gold = ProductionChainCalculator.Calculate(target with { Remaining = 14, CountGoldValue = true }, source, stock).Expected;
        Equal<long?>(4, gold.Gathering!.CyclesRequired);
        Equal(true, gold.DataGaps.Any(gap => gap.Reason.Contains("Ko")));
        var key = ProductionChainCalculator.Calculate(target, source with { Cycle = cycle with { Lockpicks = null, StunAvoidance = 1 } }, stock).Expected;
        Equal<TimeSpan?>(TimeSpan.FromSeconds(6), key.TotalDuration);
        Equal(0, key.Ingredients!.Count);
    }

    private static void ThievingValuesIndependentLootGatesAndRoundedFortune() =>
        Equal<decimal?>(7, ThievingRewards.GoldPerSuccess(.5, 2, 4,
            .5, [new("A", 1, 1, 2, 4), new("B", 3, 1, 1, 2)],
            .1, [new("Rare", 10, 1, 1, 10)], 50, 1));

    private static void ThievingShowsLemonOddsWithoutTiming()
    {
        var odds = ThievingRewards.RareOdds("Lemon", .5, .01,
            [new("Lemon", 10, 1, 1, 1), new("SilverTopazRing", 990, 1, 1, 178)]);
        Equal(new ThievingOdds(.0001m, .00005m), odds);
        var source = new GatheringActivitySnapshot("Citizen", "Lemon", true, null, null, null, null,
            new ThievingCycle(.5, 3_000, 2_000, 0, 0, 25, null, false, "Lowtown District", odds, null))
            { Identity = new("Thieving", "Thieving", "Citizen") };
        var plan = ProductionChainCalculator.Calculate(new GatheringObjectiveTarget("Thieving", "Citizen", 1)
            { AcquisitionOnly = true }, source, Inventory(("Lemon", 99))).Expected;
        Equal<TimeSpan?>(null, plan.TotalDuration);
        Equal<decimal?>(1, plan.RequiredQuantity);
    }

    private static void ThievingItemStatisticUsesExactOrdinaryRareSources()
    {
        const string boots = "MelvorBase:MinersBoots";
        Equal(true, ThievingRewards.IsOrdinarySource(1, false));
        Equal(false, ThievingRewards.IsOrdinarySource(2, false));
        Equal(false, ThievingRewards.IsOrdinarySource(1, true));
        Equal(true, ThievingRewards.HasRareItem(boots, [(boots, 1), ("MelvorBase:Lemon", 99)]));
        Equal(false, ThievingRewards.HasRareItem(boots, [("MelvorBase:Lemon", 1)]));
        Equal(false, ThievingRewards.HasRareItem(boots, [(boots, 0)]));
    }

    private static void ThievingItemStatisticRefreshesAcquisitionOnlyProgress()
    {
        const string itemId = "MelvorBase:MinersBoots";
        var source = new GatheringActivitySnapshot("Miner", itemId, true, null, null, null, null,
            new ThievingCycle(.5, 3_000, 2_000, 0, 0, 25, null, false, "Mine", new(.01m, .005m), null))
            { Identity = new("Thieving", "Thieving", "Miner") };
        var inventory = Inventory((itemId, 99));
        GatheringObjectiveTarget Target(double current) =>
            new("Thieving", "Miner", MasteryCompletion.RemainingQuantity(current, 5)!.Value) { AcquisitionOnly = true };

        var initial = ProductionChainCalculator.CaptureInputs(Target(1), source, inventory);
        Equal(true, initial.SequenceEqual(ProductionChainCalculator.CaptureInputs(Target(1), source, inventory)));
        Equal(false, initial.SequenceEqual(ProductionChainCalculator.CaptureInputs(Target(3), source, inventory)));
        var refreshed = ProductionChainCalculator.Calculate(Target(3), source, inventory).Expected;
        Equal<decimal?>(2, refreshed.RequiredQuantity);
        Equal<TimeSpan?>(null, refreshed.TotalDuration);
        Equal(0L, Target(6).Remaining);
        Equal("6 / 5", MasteryCompletion.FormatProgress(6, 5));
        Equal<long?>(null, MasteryCompletion.RemainingQuantity(null, 5));
    }

    private static void BeastcraftingItemStatisticUsesExactRecipeAndEffectiveOutput()
    {
        const string skill = "MelvorBase:Beastcrafting";
        const string item = "test:CamoHat";
        var (exact, exactWrapper) = Recipe("test:BeastHat", item, 2, [new("test:Hide", 1)], doubling: .5);
        var (other, otherWrapper) = Recipe("test:OtherHat", item, 10, []);
        var target = new ProductionTarget(item, MasteryCompletion.RemainingQuantity(3, 10)!.Value)
            { SourceSkillId = skill, SourceRecipeId = exact.RecipeId };
        var plan = ProductionChainCalculator.Calculate(new ProductionPlanRequest(target, Inventory((item, 99)),
            [otherWrapper with { EntityId = skill }, exactWrapper with { EntityId = skill }], [other, exact])).Expected;
        Equal<decimal?>(7, plan.RequiredQuantity);
        Equal(exact.RecipeId, plan.RecipeId);
        Equal<long?>(3, plan.CraftsRequired);
        Equal<decimal?>(3, Child(plan, "test:Hide").RequiredQuantity);
    }

    private static void ThievingHeistCountsCompletionsWithPartialProgressSkipsAndStuns()
    {
        var cycle = new ThievingCycle(.5, 4_000, 2_000, .5, 0, 207, null, false, "Bandit Encampment", null, null)
            { Heist = new(3, 2, .5, null) };
        var activity = ThievingHeistActivity(cycle);
        var target = new GatheringObjectiveTarget("Thieving", activity.ActivityId, 2);
        var inventory = Inventory();

        var partial = ProductionChainCalculator.Calculate(target, activity, inventory).Expected;
        // One success for the final stage, then 2.25 for the fresh run. Each success takes two attempts on average.
        Equal<long?>(7, partial.Gathering!.CyclesRequired);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(29.25), partial.TotalDuration);
        Equal<decimal?>(2, partial.RequiredQuantity);
        Equal(true, partial.DataGaps.Any(gap => gap.Reason.Contains("Failed attempts")));

        var freshActivity = activity with { Cycle = cycle with { Heist = cycle.Heist with { CurrentStage = 0 } } };
        var fresh = ProductionChainCalculator.Calculate(target, freshActivity, inventory).Expected;
        Equal<TimeSpan?>(TimeSpan.FromSeconds(40.5), fresh.TotalDuration);
        Equal(false, ProductionChainCalculator.CaptureInputs(target, activity, inventory)
            .SequenceEqual(ProductionChainCalculator.CaptureInputs(target, freshActivity, inventory)));
        var unknownSkip = activity with { Cycle = cycle with { Heist = cycle.Heist with { SkipChance = null } } };
        Equal<TimeSpan?>(null, ProductionChainCalculator.Calculate(target, unknownSkip, inventory).Expected.TotalDuration);
    }

    private static void ThievingHeistValuesOrdinaryAndCompletionLootSeparately()
    {
        var completion = ThievingRewards.CompletionGold([new("Bolts", 1, 5, 5, 2)], 20, .5);
        Equal<decimal?>(18, completion);
        var cycle = new ThievingCycle(1, 4_000, null, null, null, 0, 10, true, "Bandit Encampment", null, null)
            { Heist = new(3, 2, 1, completion) };
        var activity = ThievingHeistActivity(cycle);
        var target = new GatheringObjectiveTarget("Thieving", activity.ActivityId, 28) { CountGoldValue = true };
        var first = ProductionChainCalculator.Calculate(target, activity, Inventory()).Expected;
        Equal<TimeSpan?>(TimeSpan.FromSeconds(4), first.TotalDuration);
        Equal(true, first.DataGaps.Any(gap => gap.Reason.Contains("Ko")));
        // One additional full run takes two successes with guaranteed skips. Each gives ordinary loot once.
        var additional = ProductionChainCalculator.Calculate(target with { Remaining = 66 }, activity, Inventory()).Expected;
        Equal<TimeSpan?>(TimeSpan.FromSeconds(12), additional.TotalDuration);
    }

    private static void ThievingHeistCompletionItemShowsWeightedOddsWithoutTiming()
    {
        Equal(true, ThievingRewards.IsHeistSource(15, true, false));
        Equal(false, ThievingRewards.IsHeistSource(30, true, true));
        Equal(false, ThievingRewards.IsHeistSource(15, false, false));
        var odds = ThievingRewards.CompletionItemChance("GoldQuiver",
            [new("GoldQuiver", 10, 1, 1, 1), new("Other", 990, 1, 1, 1)]);
        Equal<decimal?>(.01m, odds);
        var activity = ThievingHeistActivity(new(null, null, null, null, null, 207, null, false, "Bandit Encampment", null, null)
            { CompletionItemOdds = odds });
        var target = new GatheringObjectiveTarget("Thieving", activity.ActivityId, 1) { AcquisitionOnly = true };
        var plan = ProductionChainCalculator.Calculate(target, activity, Inventory(("GoldQuiver", 12))).Expected;
        Equal<decimal?>(1, plan.RequiredQuantity);
        Equal<TimeSpan?>(null, plan.TotalDuration);
    }

    private static ThievingPickpocketRewards[] KoSecondaries() =>
    [
        new(.5, .5, 20, 20, .5, [new("Loot", 1, 2, 2, 4)], 0, [], 50, 1),
        new(.25, 0, 0, 0, 0, [], 1, [new("Loot", 1, 1, 1, 4)], 0, 0),
        new(0, null, 0, 0, null, [new("Loot", 1, 100, 100, 4)], null, [], null, null)
    ];

    private static void ThievingKoSharesOneProcAndUsesEachSecondaryRewardProfile()
    {
        var targets = KoSecondaries();
        var gold = ThievingRewards.WithSecondaryValue(10, .1, targets, reward => reward.Gold);
        Equal<decimal?>(11.2m, gold);
        Equal<decimal?>(.175m, ThievingRewards.WithSecondaryValue(0, .1, targets, reward => reward.Quantity("Loot", true)));
        Equal<decimal?>(.1m, ThievingRewards.WithSecondaryValue(0, .1, targets, reward => reward.Quantity("Loot", false)));
        var receipt = ThievingRewards.WithSecondaryReceipt(.2m, .1, targets, "Loot");
        Equal(new ThievingOdds(.235m, .1175m), ThievingRewards.AttemptOdds(receipt, .5));
        Equal<decimal?>(.2m, ThievingRewards.WithSecondaryReceipt(.2m, 0, targets, "Loot"));
        Equal<decimal?>(10m, ThievingRewards.WithSecondaryValue(10, 0, targets, reward => reward.Gold));

        var primary = ThievingItemSource("Primary", "Loot", null, null) with { IsIncidental = false };
        var cycle = (ThievingCycle)primary.Cycle! with { GoldPerSuccess = gold, ItemYield = null };
        var target = new GatheringObjectiveTarget("Thieving", "Primary", 5);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(20),
            ProductionChainCalculator.Calculate(target, primary with { Cycle = cycle }, Inventory()).Expected.TotalDuration);
        Equal<TimeSpan?>(TimeSpan.FromTicks(39_285_715),
            ProductionChainCalculator.Calculate(target with { Remaining = 11, CountGoldValue = true },
                primary with { Cycle = cycle }, Inventory()).Expected.TotalDuration);
        var ordinary = primary with { Cycle = cycle with { GoldPerSuccess = 10 } };
        var alternative = ordinary with { ActivityId = "Alternative", Cycle = cycle with { GoldPerSuccess = 10.5m } };
        Equal("Alternative", ProductionChainCalculator.RecommendThievingGold([ordinary, alternative], 1000)!.ActivityId);
        Equal("Primary", ProductionChainCalculator.RecommendThievingGold([primary with { Cycle = cycle }, alternative], 1000)!.ActivityId);
    }

    private static void ThievingKoSecondaryOnlySourceCompetesInRecursiveRanking()
    {
        var targets = KoSecondaries();
        var receipt = ThievingRewards.WithSecondaryReceipt(0, .1, targets, "Loot");
        Equal<decimal?>(.04375m, receipt);
        var primary = ThievingItemSource("Indirect", "Loot", null, null);
        var indirect = primary with { Cycle = (ThievingCycle)primary.Cycle! with
        {
            ItemYield = new(ThievingRewards.WithSecondaryValue(0, .1, targets, reward => reward.Quantity("Loot", true)), 0)
                { FirstDrop = new(receipt, 0) }
        } };
        var direct = ThievingItemSource("Direct", "Loot", .04m, null);
        direct = direct with { Cycle = (ThievingCycle)direct.Cycle! with { ItemYield = new(.04m, 0) { FirstDrop = new(.04m, 0) } } };
        var route = Child(CalculateWithGathering("Kit", 1, Inventory(), [direct, indirect],
            Recipe("Kit", "Kit", 1, [new("Loot", 1)])).Expected, "Loot");
        Equal("Indirect", route.Gathering!.ActivityId);
        Equal<long?>(46, route.Gathering.CyclesRequired);
    }

    private static void RecursiveThievingYieldsUseWeightedStageAndCompletionRewards()
    {
        var stage = ThievingRewards.ItemQuantity("Bolts", .5, [new("Bolts", 1, 5, 5, 100), new("Other", 3, 1, 1, 100)], 20, 1);
        var completion = ThievingRewards.ItemQuantity("Bolts", 1, [new("Bolts", 1, 3, 3, 100)], 20, 0);
        Equal<decimal?>(1.5m, stage);
        Equal<decimal?>(3, completion);
        Equal<decimal?>(0, ThievingRewards.ItemQuantity("Absent", null, [new("Other", 1, 1, 1, 0)], null, null));
        var heist = ThievingItemSource("StolenGoods", "Bolts", stage, null, new(3, 0, 1, null), completion);
        var ordinary = ThievingItemSource("Fletcher", "Arrow", 1, null);
        var result = CalculateWithGathering("Kit", 1, Inventory(), [heist, ordinary],
            Recipe("Kit", "Kit", 1, [new("Bolts", 6), new("Arrow", 2)]));
        // Two successes require four expected attempts at one second per attempt plus one second of expected stun.
        Equal<TimeSpan?>(TimeSpan.FromSeconds(8), Child(result.Expected, "Bolts").TotalDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(8), Child(result.Expected, "Arrow").TotalDuration);
        Equal<TimeSpan?>(null, Child(result.Conservative, "Bolts").TotalDuration);
        Equal<TimeSpan?>(null, Child(result.Conservative, "Arrow").TotalDuration);
    }

    private static void RecursiveThievingFirstDropBudgetsAttemptsAndRetainsBulkYield()
    {
        const double gate = .012987;
        ThievingLootRow[] rows = [new("Half", 200, 1, 1, 0), new("Other", 800, 1, 1, 0)];
        ProductionChainNode Plan(int quantity, double success, double fortune, double doubling)
        {
            var expected = ThievingRewards.ItemQuantity("Half", gate, rows, fortune, doubling);
            var receipt = ThievingRewards.ItemReceiptChance("Half", gate, rows, fortune);
            Equal<decimal?>(.0025974m, receipt);
            var source = ThievingItemSource("Chest", "Half", expected, new("Pick", 0));
            source = source with { Cycle = (ThievingCycle)source.Cycle! with
            {
                Success = success, ItemYield = new(expected, 0) { FirstDrop = new(receipt, 0) }
            } };
            return Child(CalculateWithGathering("Key", 1, Inventory(("Pick", 218)), [source],
                Recipe("Key", "Key", 1, [new("Half", quantity)])).Expected, "Half");
        }

        Equal(new MiningLogEstimate(386, 0, 218), Child(Plan(1, 1, 0, .03), "Pick").Lockpicks);
        Equal(new MiningLogEstimate(386, 0, 218), Child(Plan(1, 1, 100, .5), "Pick").Lockpicks);
        var failedAttempts = Child(Plan(1, .8, 100, .5), "Pick").Lockpicks!;
        Equal(482L, failedAttempts.Required);
        Equal<long?>(264L, failedAttempts.Shortage);
        Equal(257L, Child(Plan(2, 1, 100, .5), "Pick").Lockpicks!.Required);
        Equal<decimal?>(.25m, ThievingRewards.ItemReceiptChance("Half", 1, [new("Half", 1, 0, 3, 0)], -60));
    }

    private static void RecursiveThievingFirstDropUsesHeistStageAndCompletionChances()
    {
        var source = ThievingItemSource("Heist", "Loot", 2, new("Pick", 0), new(2, 0, 0, null), 5);
        source = source with { Cycle = (ThievingCycle)source.Cycle! with
        {
            ItemYield = new(2, 5) { FirstDrop = new(.5m, .5m) }
        } };
        var route = Child(CalculateWithGathering("Kit", 1, Inventory(), [source],
            Recipe("Kit", "Kit", 1, [new("Loot", 1)])).Expected, "Loot");
        Equal(4L, Child(route, "Pick").Lockpicks!.Required);
        Equal<decimal?>(1, route.Outputs!.Single().Quantity);
    }

    private static void RecursiveThievingPreservesAccessAlternativesAndFiniteSupplies()
    {
        var locked = ThievingItemSource("AChest", "Loot", 1, new("Pick", 0)) with
        {
            IsAvailable = false,
            Prerequisites = [new("Equip a lockpick", false, false), new("Equip the reusable key", true, false)]
        };
        var recipe = Recipe("Kit", "Kit", 1, [new("Loot", 1)]);
        var blocked = Child(CalculateWithGathering("Kit", 1, Inventory(), [locked], recipe).Expected, "Loot");
        Equal(true, blocked.IsLocked);
        Equal(true, blocked.Prerequisites[1].IsOr);
        Equal<long?>(2, Child(blocked, "Pick").Lockpicks!.Shortage);

        var key = ThievingItemSource("AChest", "Loot", 1, null);
        var keyed = Child(CalculateWithGathering("Kit", 1, Inventory(), [key], recipe).Expected, "Loot");
        Equal(false, keyed.IsLocked);
        Equal(0, keyed.Ingredients!.Count);

        var finite = ThievingItemSource("AChest", "Loot", 1, new("Pick", 1));
        var fallback = key with { ActivityId = "BChest" };
        var alternate = Child(CalculateWithGathering("Kit", 1, Inventory(), [finite, fallback], recipe).Expected, "Loot");
        Equal("BChest", alternate.Gathering!.ActivityId);
        ProductionPlanRequest Request(int picks) => new(new("Kit", 1), Inventory(("Pick", picks)),
            [recipe.Wrapper], [recipe.Definition], [finite]);
        Equal(false, ProductionChainCalculator.CaptureInputs(Request(1)).SequenceEqual(ProductionChainCalculator.CaptureInputs(Request(2))));
    }

    private static void RecursiveThievingRollsBackSharedPicksAndRejectsCircularSupply()
    {
        var source = ThievingItemSource("Chest", "Loot", 1, new("Pick", 2));
        var pickDrop = ThievingItemSource("Thug", "Pick", 1, null);
        var circular = ThievingItemSource("Chest", "Pick", 10, new("Pick", 2));
        var plan = CalculateWithGathering("Kit", 1, Inventory(("Pick", 2)), [source, pickDrop, circular],
            Recipe("Kit", "Kit", 1, [new("First", 1), new("Part", 1), new("Last", 1)]),
            Recipe("First", "First", 1, [new("Loot", 1)]),
            Recipe("AFailed", "Part", 1, [new("Loot", 1), new("Unavailable", 1)]),
            Recipe("BFallback", "Part", 1, [new("Loot", 1)]),
            Recipe("Last", "Last", 1, [new("Loot", 1)])).Expected;
        Equal(new MiningLogEstimate(2, 2, 2), Child(Child(Child(plan, "First"), "Loot"), "Pick").Lockpicks);
        var part = Child(plan, "Part");
        Equal("BFallback", part.RecipeId);
        Equal(new MiningLogEstimate(2, 0, 2), Child(Child(part, "Loot"), "Pick").Lockpicks);
        var lastSupply = Child(Child(Child(plan, "Last"), "Loot"), "Pick");
        Equal(new MiningLogEstimate(2, 0, 0), lastSupply.Lockpicks);
        Equal(0, lastSupply.Ingredients!.Count);

        var pickPlan = Child(CalculateWithGathering("Kit", 1, Inventory(), [circular, pickDrop],
            Recipe("Kit", "Kit", 1, [new("Pick", 1)])).Expected, "Pick");
        Equal("Thug", pickPlan.Gathering!.ActivityId);
    }

    private static void RecursiveThievingSharesModifierFood()
    {
        var ordinary = new ThievingTraining.Rates(.25, 1_000, 0, 1, 0, 1, null, 1);
        var boosted = ordinary with { Success = .5 };
        var method = new ThievingTraining.Method("Target", 1, 1, [], [ordinary, boosted])
        {
            SelectedFood = new("Pizza", 1, 2, 2, 1, 2, 1, 0, true)
        };
        GatheringActivitySnapshot Source(string item)
        {
            var source = ThievingItemSource("Target", item, 1, null);
            return source with { Cycle = ((ThievingCycle)source.Cycle!) with { Training = method } };
        }
        var kit = Recipe("Kit", "Kit", 1, [new("A", 2), new("B", 2)]);
        ProductionPlanRequest Request(ProductionInventory inventory) =>
            new(new("Kit", 1), inventory, [kit.Wrapper], [kit.Definition], [Source("A"), Source("B")]);
        var request = Request(Inventory(("Pizza", 1)));
        var dependencies = ProductionChainCalculator.CollectDependencies(request, [request.Target], [], []);
        Equal(true, dependencies!.Items.Contains("Pizza"));
        var plan = ProductionChainCalculator.Calculate(request).Expected;
        var missingBalance = ProductionChainCalculator.Calculate(Request(new ProductionInventory(null,
            itemBalances: new Dictionary<string, long> { ["Kit"] = 0, ["A"] = 0, ["B"] = 0 }))).Expected;
        Equal(Child(plan, "A").ProductionDuration, Child(missingBalance, "A").ProductionDuration);
        Equal(Child(plan, "B").ProductionDuration, Child(missingBalance, "B").ProductionDuration);
        Equal<decimal?>(0, Child(Child(missingBalance, "B"), "Pizza").AvailableStock);
        var depleted = ProductionChainCalculator.Calculate(Request(Inventory(("Pizza", 0)))).Expected;
        Equal(Child(plan, "B").ProductionDuration, Child(depleted, "A").ProductionDuration);
        var first = Child(plan, "A");
        var second = Child(plan, "B");
        Equal<TimeSpan?>(TimeSpan.FromSeconds(6), first.ProductionDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(8), second.ProductionDuration);
        Equal<decimal?>(1, Child(first, "Pizza").InventoryUsed);
        Equal<decimal?>(1, Child(first, "Pizza").AvailableStock);
        Equal(false, first.DataGaps.Any(gap => gap.Reason.Contains("Survival is not estimated", StringComparison.OrdinalIgnoreCase)));
        Equal(true, Child(first, "Pizza").ShortageQuantity > 0);
        Equal<decimal?>(0, Child(second, "Pizza").InventoryUsed);
        Equal<decimal?>(0, Child(second, "Pizza").AvailableStock);
        Equal(true, Child(second, "Pizza").ShortageQuantity > 0);
    }

    private static ThievingTraining.Method ThievingOptimizationMethod(
        ProductionChainCalculator.ThievingOption[] options, int damage = 0, double xp = 1)
    {
        var basic = new ThievingTraining.Rates(101d / 300, 1_000, 0, 1, 0, xp, 10);
        var loot = new ThievingPickpocketRewards(basic.Success, 1, 10, 10, 0, [], 0, [], 0, 0);
        var basis = new ProductionChainCalculator.ThievingRewardBasis(200, 0, 0, 0, 0, 0, 0, loot);
        return new("NPC", 1, damage, [], [basic, basic])
        {
            SelectedFood = new("", 0, 100, 100, 90, 100, 1, 0, false),
            Optimization = new(options, basis, [], 0, 1_000, 0, 0, 1, 0, xp, 1, 10, [], true)
        };
    }

    private static GatheringActivitySnapshot ThievingOptimizationActivity(ThievingTraining.Method method) =>
        new("NPC", "", true, null, null, null, null,
            new ThievingCycle(101d / 300, 1_000, 0, 1, 0, method.Damage, 10, false, "District", null, null)
            { Training = method }) { Identity = new("MelvorBase:Thieving", "Thieving", "NPC") };

    private static void ThievingPresentationUsesCapturedFoodStockAndPreparation()
    {
        var method = ThievingOptimizationMethod([], damage: 10) with
        {
            SelectedFood = new("MelvorBase:GlowingSushi", 500, 100, 100, 50, 100, 25, 0, true)
        };
        var inventory = Inventory(("MelvorBase:GlowingSushi", 500));
        var target = new GatheringObjectiveTarget("MelvorBase:Thieving", "NPC", 100);
        var plan = ProductionChainCalculator.Calculate(target, ThievingOptimizationActivity(method), inventory).Expected;
        var food = Child(plan, "MelvorBase:GlowingSushi");
        Equal<decimal?>(500, food.AvailableStock);
        Equal(food.RequiredQuantity, food.InventoryUsed);
        Equal<decimal?>(0, food.ShortageQuantity);
        Equal(false, ProductionPlanLabels.HasThievingLethalRisk(plan));
        Equal(false, ProductionPlanLabels.ShowThievingPreparation(plan));
        var funded = plan with { PreparationDuration = TimeSpan.FromSeconds(10),
            TotalDuration = plan.ProductionDuration + TimeSpan.FromSeconds(10) };
        Equal(true, ProductionPlanLabels.ShowThievingPreparation(funded));
        Equal<TimeSpan?>(TimeSpan.FromSeconds(10), ProductionPlanLabels.SummarizeTimings(funded).Preparation);
        Equal(funded.TotalDuration, ProductionPlanLabels.SummarizeTimings(funded).Total);
        var danger = ProductionChainCalculator.Calculate(target, ThievingOptimizationActivity(method with
        {
            SelectedFood = method.SelectedFood! with { Threshold = 10 }
        }), inventory).Expected;
        Equal(true, ProductionPlanLabels.HasThievingLethalRisk(danger));
        Equal("Warning: Failed attempts can deal lethal damage.", ProductionPlanLabels.ThievingLethalWarning);
        var unknown = ProductionChainCalculator.ThievingFoodSupply("Food", 5, null);
        Equal<decimal?>(null, unknown.AvailableStock);
        Equal<decimal?>(null, unknown.ShortageQuantity);
        var shortage = ProductionChainCalculator.ThievingFoodSupply("Food", 5, 3);
        Equal<decimal?>(3, shortage.AvailableStock);
        Equal<decimal?>(3, shortage.InventoryUsed);
        Equal<decimal?>(2, shortage.ShortageQuantity);
    }

    private static void ThievingOptimizerComparesOwnedCompatibleFoodAndGear()
    {
        const string potion = "MelvorBase:ThievingPotionP2A";
        const string pizza = "MelvorBase:CombinationPizza";
        const string hook = ProductionChainCalculator.ThievingHook;
        const string coinbag = ProductionChainCalculator.ThievingCoinbag;
        var food = new ThievingTraining.Food(pizza, 0, 100, 100, 90, 100, 184, 0, true);
        var method = ThievingOptimizationMethod([new(new(potion, 0, 1)), new(new(hook, 0, 1)),
            new(new(coinbag, 0, 1)), new(new(pizza, 0, 1), food)]);
        var inventory = Inventory((potion, 100), (hook, 100), (coinbag, 100), (pizza, 1));
        var request = new ProductionPlanRequest(new(pizza, 1), inventory, []);
        var activity = ThievingOptimizationActivity(method);
        var target = new GatheringObjectiveTarget("MelvorBase:Thieving", "NPC", 100) { CountGoldValue = true };
        var result = ProductionChainCalculator.OptimizeThievingObjective(request, target, activity);
        Equal(true, result.TotalDuration < ProductionChainCalculator.Calculate(target, activity, inventory).Expected.TotalDuration);
        Equal(true, Child(result, pizza).ManualThievingFood);
        Equal(true, Child(result, potion).ManualCookingSupply);
        Equal(true, Child(result, hook).ManualCookingSupply);
        Equal(true, Child(result, coinbag).ManualCookingSupply);
        Equal<TimeSpan?>(TimeSpan.Zero, result.PreparationDuration);
    }

    private static void ThievingOptimizerUsesPartialBankFundedFoodAndRejectsSlowAcquisition()
    {
        const string pizza = "MelvorBase:CombinationPizza";
        var food = new ThievingTraining.Food(pizza, 0, 20, 20, 19, 20, 1, 0, true);
        var method = ThievingOptimizationMethod([new(new(pizza, 0, 1), food)], damage: 1);
        var inventory = Inventory(("Ingredient", 1));
        var activity = ThievingOptimizationActivity(method);
        var target = new GatheringObjectiveTarget("MelvorBase:Thieving", "NPC", 50);
        var baseline = ProductionChainCalculator.Calculate(target, activity, inventory).Expected;
        ProductionPlanRequest Request(int interval) =>
            new(new(pizza, 1), inventory, [Recipe("Pizza", pizza, 4, [new("Ingredient", 1)], interval).Wrapper],
                [Recipe("Pizza", pizza, 4, [new("Ingredient", 1)], interval).Definition]);
        var funded = ProductionChainCalculator.OptimizeThievingObjective(Request(100), target, activity);
        Equal(true, funded.TotalDuration < baseline.TotalDuration);
        var partialFood = Child(funded, pizza);
        Equal(true, partialFood.RequiredQuantity > 4);
        Equal(true, partialFood.UnresolvedQuantity > 0);
        Equal<decimal?>(0, partialFood.AvailableStock);

        var fullInventory = Inventory(("Ingredient", 100), (pizza, 1));
        var fullRequest = new ProductionPlanRequest(new(pizza, 1), fullInventory,
            [Recipe("Pizza", pizza, 4, [new("Ingredient", 1)], 100).Wrapper],
            [Recipe("Pizza", pizza, 4, [new("Ingredient", 1)], 100).Definition]);
        var complete = ProductionChainCalculator.OptimizeThievingObjective(fullRequest, target, activity);
        Equal<decimal?>(0, Child(complete, pizza).UnresolvedQuantity);
        Equal<decimal?>(1, Child(complete, pizza).AvailableStock);
        Equal(true, complete.ProductionDuration < funded.ProductionDuration);
        Equal(true, complete.PreparationDuration > TimeSpan.Zero);
        Equal(true, complete.Gathering?.ThievingHealing is null);
        Equal(true, funded.PreparationDuration > TimeSpan.Zero);
        var rejected = ProductionChainCalculator.OptimizeThievingObjective(Request(100_000), target, activity);
        Equal(baseline.TotalDuration, rejected.TotalDuration);
    }

    private static void ThievingOptimizerCreditsPreparationXp()
    {
        const string potion = "MelvorBase:ThievingPotionP2A";
        var method = ThievingOptimizationMethod([new(new(potion, 0, 1))]);
        var sourceRate = new ThievingTraining.Rates(1, 1_000, 0, 1, 0, 100, null, 1, 1);
        var source = ThievingItemSource("Supplier", potion, 1, null);
        source = source with { Cycle = ((ThievingCycle)source.Cycle!) with { Success = 1, StunInterval = 0,
            Training = new("Supplier", 1, 0, [], [sourceRate, sourceRate]) } };
        var request = new ProductionPlanRequest(new(potion, 1), Inventory(), [], gatheringActivities: [source]);
        var result = ProductionChainCalculator.OptimizeThievingLevel(request, [method], 1, 2, 0, [0, 0, 10],
            method.SelectedFood!);
        Equal(true, result.PreparationXp >= 10);
        Equal(0, result.Stages.Count);
        Equal(result.Preparation, result.Duration);
        Equal(true, result.Duration < TimeSpan.FromSeconds(20));
    }

    private static void ThievingPreparationXpUnlocksRemainingRoute()
    {
        const string pizza = "MelvorBase:CombinationPizza";
        var food = new ThievingTraining.Food(pizza, 0, 100, 100, 90, 100, 184, 0, true);
        ProductionChainCalculator.ThievingOption[] options = [new(new(pizza, 0, 1), food)];
        var method = ThievingOptimizationMethod(options);
        method = method with { Phases = [.. method.Phases, .. method.Phases] };
        var later = ThievingOptimizationMethod(options, xp: 10) with { Id = "Unlocked", UnlockLevel = 2 };
        var sourceRate = new ThievingTraining.Rates(1, 1_000, 0, 1, 0, 20, null, 1, 1);
        var source = ThievingItemSource("Supplier", "Ingredient", 1, null);
        source = source with { Cycle = ((ThievingCycle)source.Cycle!) with { Success = 1, StunInterval = 0,
            Training = new("Supplier", 1, 0, [], [sourceRate, sourceRate]) } };
        var recipe = Recipe("CookPizza", pizza, 1, [new("Ingredient", 1)]);
        var request = new ProductionPlanRequest(new(pizza, 1), Inventory(), [recipe.Wrapper], [recipe.Definition], [source]);
        var result = ProductionChainCalculator.OptimizeThievingLevel(request, [method, later], 1, 3, 0, [0, 0, 10, 40],
            method.SelectedFood!);
        Equal(20d, result.PreparationXp);
        Equal(2, result.Stages[0].Level);
        Equal("Unlocked", result.Stages[0].Method.Id);
        Equal(40d, result.PreparationXp + result.Stages.Sum(stage => stage.Attempts * stage.Rates.Success * stage.Rates.Xp));
    }

    private static void ThievingHeistFirstDropCreditsCompletedRuns()
    {
        var rates = new ThievingTraining.Rates(1, 1_000, 0, 1, 0, 10, null, 0, 0)
            { CompletionRate = 1d / 3, CompletionYield = 1, CompletionReceipt = 1 };
        var source = ThievingItemSource("Heist", "Loot", 0, null, new(3, 0, 0, 0), 1);
        source = source with { Cycle = ((ThievingCycle)source.Cycle!) with { Success = 1, StunInterval = 0,
            Training = new("Heist", 1, 0, [], [rates, rates]),
            ItemYield = new(0, 1) { FirstDrop = new(0, 1) } } };
        var result = GatheringCalculator.Calculate(source, 1, false);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(3), result.Duration);
        Equal<double?>(30, result.ThievingXp);
    }

    private static GatheringActivitySnapshot ThievingItemSource(string id, string item, decimal? stage,
        ThievingLockpickSupply? picks, ThievingHeist? heist = null, decimal? completion = 0) =>
        new(id, item, true, null, null, null, null,
            new ThievingCycle(.5, 1_000, 2_000, 0, 0, 0, null, false, "Location", null, picks)
            { Heist = heist, ItemYield = new(stage, completion) })
        { Identity = new("Thieving", "Thieving", id), IsIncidental = true };

    private static void EquipmentUpgradeUsesFixedBatchesAndDependencyModifiersOnly()
    {
        var upgrade = Upgrade("Upgraded", [new("Base", 1), new("Extra", 2)], output: 2) with
        {
            IsUnlocked = false,
            Prerequisites = [new("Defence Level 70", false, false)]
        };
        var craft = Recipe("CraftBase", "Base", 1, [new("Ore", 4)], interval: 1_000, preservation: .5);
        var unrelated = Recipe("MakeOutput", "Upgraded", 9, [], doubling: 1);
        ProductionPlanRequest Request(bool noPreservation) => UpgradeRequest(upgrade,
            Inventory(("Extra", 4), ("Ore", 8)), [craft, unrelated], quantity: 3, noPreservation: noPreservation);
        var expected = ProductionChainCalculator.Calculate(Request(false)).Expected;
        var fullCost = ProductionChainCalculator.Calculate(Request(true)).Expected;
        Equal<long?>(2, expected.UpgradeBatches);
        Equal<decimal?>(4, expected.Outputs!.Single().Quantity);
        Equal<decimal?>(2, Child(expected, "Base").RequiredQuantity);
        Equal<decimal?>(4, Child(expected, "Extra").RequiredQuantity);
        Equal<decimal?>(6, Child(Child(expected, "Base"), "Ore").RequiredQuantity);
        Equal<decimal?>(8, Child(Child(fullCost, "Base"), "Ore").RequiredQuantity);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(2), expected.PreparationDuration);
        Equal<TimeSpan?>(null, expected.ProductionDuration);
        Equal<TimeSpan?>(null, expected.TotalDuration);
        Equal(true, expected.IsLocked);
        Equal("Defence Level 70", expected.Prerequisites.Single().Description);
        Equal(true, expected.CanUsePreservation);
        var stocked = ProductionChainCalculator.Calculate(UpgradeRequest(upgrade, Inventory(("Base", 1), ("Extra", 2)), [])).Expected;
        Equal(false, stocked.CanUsePreservation);
        Equal<TimeSpan?>(TimeSpan.Zero, stocked.PreparationDuration);
    }

    private static void EquipmentUpgradeKeepsCombatUntimedAndSharesStock()
    {
        var upgrade = Upgrade("Shield", [new("BaseShield", 1), new("Gemscale", 1)]);
        var recipe = Recipe("ShieldRecipe", "BaseShield", 1, [new("Gemscale", 1)]);
        var request = UpgradeRequest(upgrade, Inventory(("Gemscale", 1)), [recipe],
            combatItems: new HashSet<string> { "Gemscale" });
        var result = ProductionChainCalculator.Calculate(request).Expected;
        Equal<decimal?>(1, Child(Child(result, "BaseShield"), "Gemscale").InventoryUsed);
        var missing = Child(result, "Gemscale");
        Equal<decimal?>(0, missing.AvailableStock);
        Equal<decimal?>(1, missing.ShortageQuantity);
        Equal<TimeSpan?>(null, missing.TotalDuration);
        Equal("Obtain this material from the selected combat source.", missing.DataGaps.Single().Reason);
        Equal<TimeSpan?>(null, result.PreparationDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(1), Child(result, "BaseShield").ProductionDuration);
    }

    private static void EquipmentUpgradeNestedRouteSwitchReallocatesStockAndClearsPreparation()
    {
        var upgrade = Upgrade("Mallet", [new("Handle", 1), new("Ore", 1)]);
        var handle = Recipe("Handle", "Handle", 1, [new("Bar", 1)], interval: 2000, preservation: .5);
        var bar = Recipe("Bar", "Bar", 1, [new("Ore", 1)], interval: 3000);
        var paths = new Dictionary<string, string>();
        var combat = new UpgradeRoute(UpgradeRouteKind.Combat, "kill:bar", "Locked Enemy", "Area", true);
        var handleCombat = new UpgradeRoute(UpgradeRouteKind.Combat, "kill:handle", "Handle Enemy", "Area", false);
        var routing = new UpgradeRouteSelection(id => id switch
        {
            "Bar" => [combat],
            "Handle" => [handleCombat],
            _ => []
        }, paths.GetValueOrDefault);
        ProductionChainNode Plan() => ProductionChainCalculator.Calculate(UpgradeRequest(upgrade,
            Inventory(("Ore", 2)), [handle, bar], routes: routing)).Expected;

        var produced = Plan();
        var nested = Child(Child(produced, "Handle"), "Bar");
        Equal(UpgradeRouteKind.Recipe, nested.SelectedRoute!.Kind);
        Equal(2, nested.AcquisitionRoutes!.Count);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(5), produced.PreparationDuration);
        Equal<decimal?>(1, Child(produced, "Ore").AvailableStock);
        Equal(true, produced.CanUsePreservation);

        paths[nested.DependencyPath!] = combat.Key;
        var collected = Plan();
        var selected = Child(Child(collected, "Handle"), "Bar");
        Equal(combat, selected.SelectedRoute);
        Equal(true, selected.IsLocked);
        Equal(0, selected.Ingredients!.Count);
        Equal<long?>(null, selected.CraftsRequired);
        Equal<TimeSpan?>(null, collected.PreparationDuration);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(2), Child(collected, "Handle").ProductionDuration);
        Equal<decimal?>(2, Child(collected, "Ore").AvailableStock);
        Equal(nested.DependencyPath, Child(Child(Plan(), "Handle"), "Bar").DependencyPath);

        var handlePath = Child(produced, "Handle").DependencyPath!;
        paths[handlePath] = handleCombat.Key;
        var withoutCrafting = Plan();
        var combatHandle = Child(withoutCrafting, "Handle");
        Equal(handleCombat, combatHandle.SelectedRoute);
        Equal(0, combatHandle.Ingredients!.Count);
        Equal(false, withoutCrafting.CanUsePreservation);
        Equal<TimeSpan?>(null, withoutCrafting.PreparationDuration);
        paths.Remove(handlePath);
        Equal(combat, Child(Child(Plan(), "Handle"), "Bar").SelectedRoute);

        paths[nested.DependencyPath!] = nested.SelectedRoute.Key;
        var restored = Child(Child(Plan(), "Handle"), "Bar");
        Equal(false, restored.IsLocked);
        Equal(1, restored.Ingredients!.Count);
    }

    private static void EquipmentUpgradeKeyUsesLiveChestAccessAndSharedLockpicks()
    {
        var key = Upgrade("BankKey", [new("HalfA", 1), new("HalfB", 1)]);
        var access = new RecipeRequirement[]
        {
            new("Equip a lockpick", false, false),
            new("Equip the reusable key", true, false)
        };
        var sourceA = ThievingItemSource("Citizen", "HalfA", 1, null);
        var sourceB = ThievingItemSource("Chest", "HalfB", 1, new("Pick", 0)) with
        {
            IsAvailable = false, Prerequisites = access
        };
        var blocked = ProductionChainCalculator.Calculate(UpgradeRequest(key, Inventory(("Pick", 1)), [],
            gathering: [sourceA, sourceB])).Expected;
        var chest = Child(blocked, "HalfB");
        Equal(true, chest.IsLocked);
        Equal(true, chest.Prerequisites.SequenceEqual(access));
        Equal(new MiningLogEstimate(2, 0, 1), Child(chest, "Pick").Lockpicks);
        Equal(0, Child(chest, "Pick").Ingredients!.Count);

        var owned = ProductionChainCalculator.Calculate(UpgradeRequest(key, Inventory(("HalfA", 1), ("HalfB", 1)), [],
            gathering: [sourceA, sourceB])).Expected;
        Equal<decimal?>(0, Child(owned, "HalfB").ShortageQuantity);
        Equal(0, Child(owned, "HalfB").Ingredients!.Count);

        var openA = ThievingItemSource("Chest", "HalfA", 1, new("Pick", 1));
        var openB = ThievingItemSource("Chest", "HalfB", 1, new("Pick", 1));
        var shared = ProductionChainCalculator.Calculate(UpgradeRequest(key, Inventory(("Pick", 2)), [],
            gathering: [openA, openB])).Expected;
        Equal(new MiningLogEstimate(2, 1, 2), Child(Child(shared, "HalfA"), "Pick").Lockpicks);
        Equal(new MiningLogEstimate(2, 0, 1), Child(Child(shared, "HalfB"), "Pick").Lockpicks);

        var usingEquippedKey = ThievingItemSource("Chest", "HalfB", 1, null);
        var accessFromKey = ProductionChainCalculator.Calculate(UpgradeRequest(key, Inventory(("HalfA", 1)), [],
            gathering: [usingEquippedKey])).Expected;
        Equal(0, Child(accessFromKey, "HalfB").Ingredients!.Count);
        Equal(false, Child(accessFromKey, "HalfB").IsLocked);
    }

    private static void EquipmentUpgradeRollsBackRejectedRoutesAndPreventsCycles()
    {
        var upgrade = Upgrade("Key", [new("Part", 1), new("Half", 1)]);
        var cyclic = Recipe("ACycle", "Part", 1, [new("Half", 1), new("Key", 1)]);
        var fallback = Recipe("BFallback", "Part", 1, [new("Metal", 1)]);
        var chest = ThievingItemSource("Chest", "Half", 1, new("Pick", 1));
        var inventory = Inventory(("Pick", 1), ("Metal", 1));
        var result = ProductionChainCalculator.Calculate(UpgradeRequest(upgrade, inventory, [cyclic, fallback],
            gathering: [chest])).Expected;
        Equal("BFallback", Child(result, "Part").RecipeId);
        Equal(new MiningLogEstimate(2, 1, 1), Child(Child(result, "Half"), "Pick").Lockpicks);
        var cycleOnly = Child(ProductionChainCalculator.Calculate(UpgradeRequest(upgrade, inventory, [cyclic],
            gathering: [chest])).Expected, "Part");
        Equal("Production dependency cycle.", Child(cycleOnly, "Key").DataGaps.Single().Reason);
    }

    private static ShopPurchaseSnapshot Upgrade(string item, IReadOnlyList<RecipeItemIngredient> costs, int output = 1) =>
        new($"Upgrade:{item}", item, null, [new(item, output)], costs, [], true) { IsItemUpgrade = true };

    private static ProductionPlanRequest UpgradeRequest(ShopPurchaseSnapshot upgrade, ProductionInventory inventory,
        (ArtisanRecipeSnapshot Definition, EffectiveArtisanRecipeSnapshot Wrapper)[] recipes,
        long quantity = 1, bool noPreservation = false, IReadOnlyList<GatheringActivitySnapshot>? gathering = null,
        IReadOnlySet<string>? combatItems = null, UpgradeRouteSelection? routes = null) =>
        new(new(upgrade.Products.Single().ItemId, quantity) { ItemUpgradeId = upgrade.PurchaseId }, inventory,
            recipes.Select(recipe => recipe.Wrapper), recipes.Select(recipe => recipe.Definition),
            gathering, shopPurchases: [upgrade], upgradeRoutes: routes ?? (combatItems is null ? null :
                new(id => combatItems.Contains(id) ? [new(UpgradeRouteKind.Combat, id, id, null, false)] : [], _ => null)))
        { NoPreservation = noPreservation };

    private static GatheringActivitySnapshot ThievingHeistActivity(ThievingCycle cycle) =>
        new("StolenGoods", "GoldQuiver", true, null, null, null, null, cycle)
        { Identity = new("Thieving", "Thieving", "Stolen Goods") };

    private static void AgilityTechniqueTrainingCreditsCompletionAndMarkTargets()
    {
        var food = new ThievingTraining.Food("", 0, 100, 100, 40, 80, 20, 0, false);
        AgilitySupplyProfile supplies = new([], food, null, 0);
        AgilityProgressionTrack[] tracks = [new("Agility", 0, 1, 3, [10, 20], 1, []),
            new("Jumping", 0, 1, 3, [10, 20], 10, [])];
        var step = new AgilityObstacleStep(1000, .95, 0, 0, false) { MarkQuantity = 1 };
        var path = new AgilityProgressionPath("Target", tracks,
            [new(step, "Jumping", 2, 1000, 0, 0, null, 1, 0, [])], []) { Supplies = supplies };
        var course = new AgilityCycle([step], [], null);
        var completion = AgilityProgression.ForecastTechniqueTraining(path.Id, course, path, [], 20, default)!;
        Equal<long?>(20, completion.Cycles);
        Equal(2L, completion.AgilityTraining.Sum(batch => batch.Completions));
        Equal(true, completion.Duration < AgilityCourseCalculator.Calculate(path.Id, course, 20, false).Duration);
        var marks = course with { ObstacleReward = new(1, 0, 1) };
        var reward = AgilityProgression.ForecastTechniqueTraining(path.Id, marks, path, [], 20, default)!;
        Equal(2L, reward.AgilityTraining.Sum(batch => batch.Completions));
        Equal(true, reward.Duration < AgilityCourseCalculator.Calculate(path.Id, marks, 20, false).Duration);
        Equal(false, reward.AgilitySupplies!.Lethal);
    }

    private static void AgilityOptimizerFundsWholeHealingOrRejectsTheCandidate()
    {
        const string skill = "MelvorBase:Agility";
        const string meal = "MelvorBase:MulletStew";
        var opening = new ThievingTraining.Food("", 0, 70, 70, 30, 60, 10, 0, false);
        var step = new AgilityObstacleStep(1000, .5, 0, 0, true) { MaximumDamage = 20, DamageAvoidance = 0 };
        var path = new AgilityProgressionPath("Obstacle", [new(skill, 0, 1, 2, [500], 10, [])],
            [new(step, null, 1, 1000, 0, 0, .5, 1, 0, []) { DamageBasis = 20, DamagePercent = 0, RawDamageAvoidance = 0 }], [])
        {
            Supplies = new([], opening, null, 0)
            { Options = [new(new(meal, 0, 0, Retry: .02, Xp: .02), opening with { Id = meal })] }
        };
        var cycle = new AgilityCycle([step], [], null)
        { Optimization = path, Finite = new([], opening, false, [new([step], null)]) };
        var activity = new GatheringActivitySnapshot("Obstacle", "", true, null, null, null, null, cycle)
        { Identity = new(skill, "Agility", "Obstacle") };
        var objective = new GatheringObjectiveTarget(skill, "Obstacle", 50);
        var (definition, recipe) = Recipe("Stew", meal, 1, [new("FoodInput", 1)], interval: 100);

        ProductionChainNode Run(int stock) => ProductionChainCalculator.OptimizeAgilityObjective(
            new(new(meal, 1), Inventory((meal, 0), ("FoodInput", stock)), [recipe], [definition])
            { Model = CalculationModel.NoPreservation }, objective, activity);

        var funded = Run(100);
        var foodRow = Child(funded, meal);
        Equal(true, foodRow.RequiredQuantity > 1);
        Equal<decimal?>(0, foodRow.UnresolvedQuantity);
        Equal(true, funded.PreparationDuration > TimeSpan.Zero);
        Equal(0m, funded.Gathering!.AgilitySupplies!.Materials.Single().ShortageQuantity);
        Equal(false, funded.Gathering.AgilityLethalRisk);
        var unfunded = Run(1);
        Equal(false, unfunded.Ingredients!.Any(row => row.Id == meal));
        Equal(true, unfunded.Gathering!.AgilityLethalRisk);
    }

    private static void AgilityOptimizerComparesTimedSupplyAndRetainsManualPath()
    {
        const string agility = "MelvorBase:Agility";
        const string potion = "MelvorBase:SuperAgilityPotionP2B";
        const string utility = "MelvorBase:GlidingSol";
        var opening = new ThievingTraining.Food("", 0, 100, 100, 40, 80, 20, 0, false);
        var step = new AgilityObstacleStep(1000, 1, 0, 0, false);
        var path = new AgilityProgressionPath("Manual", [new(agility, 0, 1, 2, [200], 1, [])],
            [new(step, agility, 0, 1000, 0, 0, null, 1, 0, [])], [])
        {
            Supplies = new([], opening, null, 0)
            {
                Options = [new(new(potion, 0, 0, Interval: -.08)), new(new(utility, 0, 0, Xp: .03))],
                UtilityPreservations = [0]
            }
        };
        var (definition, recipe) = Recipe("Brew", potion, 50, [new("Herb", 1)], interval: 100);
        var request = new ProductionPlanRequest(new(potion, 1),
            Inventory(("Herb", 1), (potion, 0), (utility, 200)), [recipe], [definition]) { Model = CalculationModel.NoPreservation };
        var result = ProductionChainCalculator.OptimizeAgilityLevel(request, [path],
            new Dictionary<string, int> { [agility] = 2 }, manual: true);
        Equal(true, result.ExpectedDuration < TimeSpan.FromSeconds(195));
        Equal<TimeSpan?>(TimeSpan.FromMilliseconds(100), result.PreparationDuration);
        Equal(true, result.Batches.All(batch => batch.PathId == "Manual"));
        Equal(true, result.Supplies!.Materials.Any(row => row.Id == utility));
        Equal(true, result.Supplies.Materials.Any(row => row.Id == potion && row.RequiredQuantity == 50));
    }

    private static void AgilityFiniteFinalDoseChangesSkipAndCompletionXp()
    {
        var ordinary = new AgilityObstacleStep(1000, 1, 0, 0, false);
        var charged = ordinary with { Interval = 900, Skip = 1 };
        var phases = new AgilityFinitePhase[] { new([ordinary, ordinary], 0, .97), new([charged, charged], 0, 1) };
        var food = new ThievingTraining.Food("MulletStew", 10, 100, 100, 40, 80, 20, 0, false);
        var supply = new AgilityFiniteCourse([new("GlidingSol", 1, 0)], food, false, phases);
        var course = new AgilityCycle([charged, charged], [], null) { UseDestinationSkip = true, Finite = supply };
        var plan = AgilityCourseCalculator.Calculate("Course", course, 1, false);
        // The first obstacle uses the last charge. The destination no longer skips,
        // and the completion award reads the depleted state.
        Equal<TimeSpan?>(TimeSpan.FromMilliseconds(1900), plan.Duration);
        Equal(.97, plan.AgilitySupplies!.OverallXpFactor);
        Equal(0d, plan.AgilitySupplies.Balance.Doses[0]);
        Equal(10d, plan.AgilitySupplies.Balance.FoodStock);
        Equal(false, plan.AgilitySupplies.Lethal);

        var preserved = supply with { Charges = [new("GlidingSol", 2, 0)] };
        var skips = AgilityCourseCalculator.Calculate("Course", course with { Finite = preserved }, 1, false);
        Equal<TimeSpan?>(TimeSpan.FromMilliseconds(900), skips.Duration);
        Equal(1d, skips.AgilitySupplies!.Balance.Doses[0]);

        var single = new AgilityObstacleStep(900, 1, 0, 0, false);
        var track = new AgilityProgressionTrack("Agility", 0, 1, 3, [10, 20], 10.3, []);
        var path = new AgilityProgressionPath("Course", [track],
            [new(single, "Agility", 0, 1000, 0, 0, null, 1, -.1, [])], [])
        {
            Supplies = new([new("GlidingSol", 1, 0, Interval: -.1, Xp: .03)], food, null, .03)
        };
        var progression = AgilityProgression.Forecast(path, new Dictionary<string, int> { ["Agility"] = 3 });
        Equal<TimeSpan?>(TimeSpan.FromMilliseconds(1900), progression.ExpectedDuration);
        Equal(20d, Math.Round(progression.Experience["Agility"], 8));
        Equal(0d, progression.Supplies!.Balance.Doses[0]);
    }

    private static void AgilityFiniteFoodReportsTheFullHealingShortage()
    {
        var food = new ThievingTraining.Food("MulletStew", 2, 100, 100, 40, 80, 20, 0, false);
        var ordinary = new AgilityObstacleStep(1000, .5, 0, 0, true)
        { MaximumDamage = 20, DamageAvoidance = 0 };
        var selected = ordinary with { Interval = 900 };
        var finite = new AgilityFiniteCourse([], food, true, [new([ordinary], null), new([selected], null)]);
        var course = new AgilityCycle([selected], [], null) { Finite = finite };
        var plan = AgilityCourseCalculator.Calculate("Course", course, 60, false);
        var supplies = plan.AgilitySupplies!;
        var material = supplies.Materials.Single();
        Equal<decimal?>(2, material.AvailableStock);
        Equal(true, material.RequiredQuantity > 2);
        Equal(true, material.ShortageQuantity > 0);
        Equal(0d, supplies.Balance.FoodStock);
        Equal(true, plan.Duration > TimeSpan.FromSeconds(108));
        Equal(true, plan.Duration < TimeSpan.FromSeconds(120));
    }

    private static void AgilityFiniteFoodReportsLethalHitsDespiteStock()
    {
        var step = new AgilityObstacleStep(1000, .5, .1, 0, true)
        { MaximumDamage = 70, DamageAvoidance = 0 };
        var food = new ThievingTraining.Food("SharkSoup", 100, 50, 100, 45, 85, 22, 0, false);
        var course = new AgilityCycle([step], [], null) { Finite = new([], food, false, [new([step], null)]) };
        var result = AgilityCourseCalculator.Calculate("Course", course, 50, false).AgilitySupplies!;
        Equal(true, result.Lethal);
        Equal(true, result.Materials.Single().RequiredQuantity > 0);
        Equal<decimal?>(0, result.Materials.Single().ShortageQuantity);
    }

    private static void AgilityArenaProgressionChoosesFastestRouteWithoutStockLimit()
    {
        var track = new AgilityProgressionTrack("Agility", 0, 1, 5, [10, 20, 40, 60], 5, []);
        var free = AdaptivePath("Free", 1_000, [track]);
        var arena = AdaptivePath("Arena", 100, [track], [new(false, false, "Agility", 2)]) with { ArenaEntry = ArenaProgressionCost(0) };
        var target = new Dictionary<string, int> { ["Agility"] = 5 };
        var result = AgilityProgression.ForecastAdaptive([arena, free], target).Forecast;
        Equal<TimeSpan?>(TimeSpan.FromSeconds(3), result.ExpectedDuration);
        Equal<long?>(50, result.EstimatedArenaTicketRequirement);
        Equal(10L, result.Batches.Where(batch => batch.PathId == "Arena").Sum(batch => batch.Completions));
        Equal(2L, result.Batches.Where(batch => batch.PathId == "Free").Sum(batch => batch.Completions));
        Equal("Arena", result.Batches[^1].PathId);
        var freeOnly = AgilityProgression.ForecastAdaptive([free], target).Forecast;
        Equal<TimeSpan?>(TimeSpan.FromSeconds(12), freeOnly.ExpectedDuration);
        Equal<long?>(null, freeOnly.EstimatedArenaTicketRequirement);
    }

    private static void AgilityArenaProgressionBudgetsRestartsPreservationAndWholeEntries()
    {
        var track = new AgilityProgressionTrack("Agility", 0, 1, 2, [5], 5, []);
        var path = AdaptivePath("Arena", 1_000, [track]);
        var arena = path with
        {
            Obstacles = [path.Obstacles[0] with { BaseTrapSuccess = .5, TrapCap = .95,
                Native = path.Obstacles[0].Native with { Success = .5 } }],
            ArenaEntry = ArenaProgressionCost(.25)
        };
        var target = new Dictionary<string, int> { ["Agility"] = 2 };
        var plan = AgilityProgression.Forecast(arena, target);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(2), plan.ExpectedDuration);
        Equal<long?>(20, plan.EstimatedArenaTicketRequirement);
        var preserved = arena with { ArenaEntry = ArenaProgressionCost(1) };
        Equal<long?>(5, AgilityProgression.Forecast(preserved, target).EstimatedArenaTicketRequirement);
    }

    private static void AgilityManualArenaForecastShowsFullRequirementsDespiteShortage()
    {
        var track = new AgilityProgressionTrack("Agility", 0, 1, 3, [5, 10], 5, []);
        var path = AdaptivePath("Arena", 1_000, [track]);
        var arena = path with
        {
            Obstacles = [path.Obstacles[0] with { BaseTrapSuccess = .5, TrapCap = .95,
                Native = path.Obstacles[0].Native with { Success = .5 } }],
            ArenaEntry = ArenaProgressionCost(.25)
        };
        var objective = new Dictionary<string, int> { ["Agility"] = 3 };
        var manual = AgilityProgression.Forecast(arena, objective);
        var adaptive = AgilityProgression.ForecastAdaptive([arena], objective).Forecast;
        Equal<TimeSpan?>(TimeSpan.FromSeconds(4), manual.ExpectedDuration);
        Equal<long?>(30, manual.EstimatedArenaTicketRequirement);
        Equal(manual.ExpectedDuration, adaptive.ExpectedDuration);
        Equal(manual.EstimatedArenaTicketRequirement, adaptive.EstimatedArenaTicketRequirement);
        var fullPreservation = AgilityProgression.Forecast(arena with { ArenaEntry = ArenaProgressionCost(1) },
            objective);
        Equal<long?>(5, fullPreservation.EstimatedArenaTicketRequirement);
        Equal<TimeSpan?>(null, AgilityProgression.Forecast(arena, objective, guaranteedOnly: true).ExpectedDuration);

        var laterArena = AdaptivePath("LaterArena", 10, [track], [new(false, false, "Agility", 2)]) with
        {
            ArenaEntry = new(new(ProductionMaterialKind.Item, "Ticket", 20), 1)
        };
        var mixed = AgilityProgression.ForecastAdaptive([arena, laterArena], objective).Forecast;
        Equal("LaterArena", mixed.Batches[^1].PathId);
        Equal<long?>(40, mixed.EstimatedArenaTicketRequirement);
    }

    private static void AgilityArenaProgressionAppliesGuaranteedSuccessFilter()
    {
        var track = new AgilityProgressionTrack("Agility", 0, 1, 2, [10], 10, []);
        var free = AdaptivePath("Free", 1_000, [track]);
        var path = AdaptivePath("Arena", 100, [track]);
        var arena = path with
        {
            Obstacles = [path.Obstacles[0] with { BaseTrapSuccess = .95, TrapCap = .95,
                Native = path.Obstacles[0].Native with { Success = .95 } }],
            ArenaEntry = ArenaProgressionCost(0)
        };
        var target = new Dictionary<string, int> { ["Agility"] = 2 };
        Equal<long?>(5, AgilityProgression.ForecastAdaptive([free, arena], target).Forecast.EstimatedArenaTicketRequirement);
        var guaranteed = AgilityProgression.ForecastAdaptive([free, arena], target, guaranteedOnly: true).Forecast;
        Equal<string?>("Free", guaranteed.Batches.Single().PathId);
        Equal<long?>(null, guaranteed.EstimatedArenaTicketRequirement);
    }

    private static AgilityArenaEntryCost ArenaProgressionCost(double preservation) =>
        new(new(ProductionMaterialKind.Item, "Ticket", 5), preservation);

    private static void AgilityOverallLongHorizonRetainsCompletedRoutes()
    {
        double[] xp =
        [
            368_597, 407_013, 449_426, 496_252, 547_951, 605_030, 668_048, 737_625, 814_442, 899_254,
            992_892, 1_096_275, 1_210_418, 1_336_440, 1_475_578, 1_629_197, 1_798_805, 1_986_065,
            2_192_815, 2_421_084, 2_673_111, 2_951_370, 3_258_591, 3_597_789, 3_972_291, 4_385_773,
            4_842_292, 5_346_329, 5_902_828, 6_517_250, 7_195_626, 7_944_611, 8_771_555, 9_684_574,
            10_692_626, 11_805_603, 13_034_427
        ];
        string[] ids = ["Climbing", "Jumping", "Evading", "Balancing", "Rappelling"];
        // Native overall thresholds with staggered fixture technique thresholds and varied path awards.
        var paths = Enumerable.Range(0, 52).Select(index =>
        {
            var overallAward = 220 + index * 5;
            var tracks = ids.Select((id, technique) =>
            {
                var thresholds = Enumerable.Range(1, xp.Length - 1).Where(level => (level - 1) % ids.Length == technique)
                    .Select(level => (xp[level - 1] + xp[level] - 2 * xp[0]) / 20).ToArray();
                return new AgilityProgressionTrack(id, 0, 20, 20 + thresholds.Length, thresholds, overallAward / 10d, []);
            });
            return AdaptivePath($"Training{index:D2}", 17_000 + index * 510,
                [new("Agility", xp[0], 63, 99, xp[1..], overallAward, []), .. tracks]);
        }).ToArray();
        foreach (var level in new[] { 80, 92, 99 })
        {
            var started = Stopwatch.GetTimestamp();
            var target = new Dictionary<string, int> { ["Agility"] = level };
            var plan = AgilityProgression.ForecastAdaptive(paths, target, guaranteedOnly: true);
            if (plan.Forecast.ExpectedDuration is not { } duration)
                throw new InvalidOperationException($"63 to {level}: {plan.Forecast.Limitation}");
            Equal(true, plan.Forecast.Experience["Agility"] >= xp[level - 63]);
            Equal(true, plan.Forecast.GuaranteesObstacleSuccess);
            Equal(true, plan.EvaluatedTransitions <= 8_192);
            Console.WriteLine($"Agility 63 to {level}: {duration}, {plan.EvaluatedTransitions} transitions, " +
                $"{Stopwatch.GetElapsedTime(started).TotalMilliseconds:F1} ms.");
        }
    }

    private static void AgilityOverallLevelForecastUsesCompletionXpAndProjectedUnlocks()
    {
        var overall = new AgilityProgressionTrack("Agility", 0, 1, 3, [10, 30], 10, []);
        var climbing = new AgilityProgressionTrack("Climbing", 0, 1, 2, [5], 5, []);
        var training = AdaptivePath("Training", 1_000, [overall, climbing]);
        var gate = new AgilityProgressionGate(false, false, "Agility", 2);
        var night = AdaptivePath("NightSprint", 300, [overall with { Award = 20 }, climbing with { Award = 0 }], [gate]);
        var trail = AdaptivePath("MapGatedTrail", 1, night.Tracks.ToArray(), [gate, new(false, false)]);
        var target = new Dictionary<string, int> { ["Agility"] = 3 };
        var result = AgilityProgression.ForecastAdaptive([night, training, trail], target, guaranteedOnly: true).Forecast;
        Equal<TimeSpan?>(TimeSpan.FromSeconds(1.3), result.ExpectedDuration);
        Equal(true, result.Batches.Select(batch => batch.PathId).SequenceEqual(["Training", "NightSprint"]));
        Equal(30d, result.Experience["Agility"]);
        Equal(5d, result.Experience["Climbing"]);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(3), AgilityProgression.Forecast(training, target).ExpectedDuration);
    }

    private static void AgilityGuaranteedRouteChecksBridgesAndProjectedSwitches()
    {
        AgilityProgressionTrack[] tracks =
        [
            new("Agility", 0, 1, 2, [10], 10, []),
            new("Evading", 0, 21, 24, [10, 20, 30], 10, [])
        ];
        var bridge = AdaptivePath("GuaranteedBridge", 1_000, tracks);
        var riskyBridge = AdaptivePath("RiskyBridge", 10, tracks);
        riskyBridge = riskyBridge with { Obstacles = [EvadingObstacle(10, 23)] };
        var unlock = new AgilityProgressionGate(false, false, "Agility", 2);
        var fast = AdaptivePath("FutureGuaranteed", 100, [tracks[0], tracks[1] with { Award = 20 }], [unlock]);
        fast = fast with { Obstacles = [EvadingObstacle(100, 21)] };
        var riskySwitch = fast with { Id = "StillRiskyAfterUnlock", Obstacles = [EvadingObstacle(1, 23)] };
        var target = new Dictionary<string, int> { ["Evading"] = 24 };
        Equal<TimeSpan?>(null, AgilityProgression.Forecast(riskyBridge, target, guaranteedOnly: true).ExpectedDuration);
        Equal(true, AgilityProgression.Forecast(riskyBridge, target).ExpectedDuration.HasValue);
        var plan = AgilityProgression.ForecastAdaptive([riskyBridge, riskySwitch, bridge, fast], target,
            guaranteedOnly: true).Forecast;
        Equal(true, plan.Batches.Select(batch => batch.PathId).SequenceEqual(["GuaranteedBridge", "FutureGuaranteed"]));
        Equal<TimeSpan?>(TimeSpan.FromSeconds(1.1), plan.ExpectedDuration);
        Equal(true, plan.GuaranteesObstacleSuccess);
        Equal(false, AgilityProgression.Forecast(riskyBridge, target).GuaranteesObstacleSuccess);

        static AgilityProgressionObstacle EvadingObstacle(int interval, int difficulty) =>
            new(new(interval, Math.Pow(.95, (difficulty - 20) / 2d), 0, 0, true), "Evading",
                difficulty, interval, 0, 0, null, .95, 0, []);
    }

    private static void AgilitySuccessRequirementsRespectTechniqueThresholdsAndNativeCaps()
    {
        var climbing = new AgilityProgressionTrack("Climbing", 0, 25, 29, [10, 20, 30, 40], 10, []);
        var balancing = new AgilityProgressionTrack("Balancing", 0, 20, 22, [10, 20], 10, []);
        var climb = new AgilityProgressionObstacle(new(1_000, Math.Pow(.95, 1.5), 0, 0, true), "Climbing",
            27, 1_000, 0, 0, null, .95, 0, []);
        var trap = new AgilityProgressionObstacle(new(1_000, .85, 0, 0, true), null, 21, 1_000, 0, 0, .85, 1, 0,
            [new("Balancing", AgilityTimingModifier.TrapSuccess, .15)]);
        var path = new AgilityProgressionPath("TwoTechniques", [climbing, balancing], [climb, trap], []);
        var requirements = AgilityProgression.SuccessRequirements(path);
        Equal(AgilitySuccessStatus.RequiresLevels, requirements.Status);
        Equal(true, requirements.Levels.SequenceEqual([new("Climbing", 25, 28), new("Balancing", 20, 21)]));
        var capped = path with { Tracks = [climbing with { Cap = 27, FutureThresholds = [10, 20] }, balancing] };
        Equal(AgilitySuccessStatus.Unreachable, AgilityProgression.SuccessRequirements(capped).Status);
        var near = trap with { BaseTrapSuccess = .999999999, TrapCap = .999999999, Native = trap.Native with { Success = .999999999 } };
        Equal(AgilitySuccessStatus.CappedTraps, AgilityProgression.SuccessRequirements(path with { Obstacles = [near] }).Status);
        var invalid = path with { Obstacles = [near with { Native = near.Native with { Success = 1 } }] };
        Equal(AgilitySuccessStatus.Unknown, AgilityProgression.SuccessRequirements(invalid).Status);
        var already = path with { Obstacles = [climb with { Difficulty = 24, Native = climb.Native with { Success = 1 } }] };
        Equal(AgilitySuccessStatus.Guaranteed, AgilityProgression.SuccessRequirements(already).Status);
    }

    private static void AgilityCappedTrapRequirementsRetainOrdinaryAndCrossTechniqueLevels()
    {
        var tracks = new[] { Track("Climbing", 26), Track("Jumping", 26), Track("Evading", 27), Track("Balancing", 15) };
        var trap = new AgilityProgressionObstacle(new(1_000, .8, 0, 0, true), null, 18, 1_000, 0, 0, .8, .95, 0,
            [new("Balancing", AgilityTimingModifier.TrapSuccess, .15)]);
        AgilityProgressionObstacle[] ordinary = [Obstacle("Climbing", 22), Obstacle("Jumping", 22), Obstacle("Evading", 21)];
        var course = new AgilityProgressionPath("Arena", tracks, [.. ordinary, trap], []);
        var requirements = AgilityProgression.SuccessRequirements(course);
        Equal(AgilitySuccessStatus.CappedTraps, requirements.Status);
        Equal<double?>(.95, requirements.TrapCap);
        Equal(true, requirements.Levels.SequenceEqual([
            new("Climbing", 26, 23), new("Jumping", 26, 23), new("Evading", 27, 22), new("Balancing", 15, 18)
        ]));
        var objective = new Dictionary<string, int> { ["Climbing"] = 27 };
        Equal<TimeSpan?>(null, AgilityProgression.Forecast(course, objective, guaranteedOnly: true).ExpectedDuration);
        Equal(true, AgilityProgression.Forecast(course, objective).ExpectedDuration.HasValue);

        var alreadyCapped = trap with { TrapCap = .91, BaseTrapSuccess = .92, Native = trap.Native with { Success = .91 } };
        var capped = AgilityProgression.SuccessRequirements(course with { Obstacles = [.. ordinary, alreadyCapped] });
        Equal<double?>(.91, capped.TrapCap);
        Equal(false, capped.Levels.Any(level => level.TechniqueId == "Balancing"));
        var fractionalDifficulty = trap with { Difficulty = 18.5, TrapCap = .93 };
        var fractional = AgilityProgression.SuccessRequirements(course with { Obstacles = [.. ordinary, fractionalDifficulty] });
        Equal<double?>(.93, fractional.TrapCap);
        Equal(19, fractional.Levels.Single(level => level.TechniqueId == "Balancing").Required);

        static AgilityProgressionTrack Track(string id, int level) =>
            new(id, 0, level, 40, Enumerable.Range(1, 40 - level).Select(value => (double)value).ToArray(), 1, []);

        static AgilityProgressionObstacle Obstacle(string id, int difficulty) =>
            new(new(1_000, 1, 0, 0, false), id, difficulty, 1_000, 0, 0, null, .95, 0, []);
    }

    private static void AgilityAdaptiveSwitchesAfterSecondaryUnlockAndExcludesInvalidPaths()
    {
        AgilityProgressionTrack[] tracks =
        [
            new("Jumping", 0, 1, 4, [10, 20, 30], 10, []),
            new("Evading", 0, 1, 2, [10], 0, [])
        ];
        var direct = AdaptivePath("A-direct", 1_000, tracks);
        var mixed = AdaptivePath("B-mixed", 1_200, [tracks[0], tracks[1] with { Award = 10 }]);
        var fast = AdaptivePath("C-fast", 100, [tracks[0] with { Award = 20 }, tracks[1]],
            [new(false, false, "Evading", 2)]);
        var invalid = AdaptivePath("D-invalid", 10, tracks);
        invalid = invalid with { Obstacles = [invalid.Obstacles[0] with { BaseInterval = 100 }] };
        var target = new Dictionary<string, int> { ["Jumping"] = 4 };
        var plan = AgilityProgression.ForecastAdaptive([fast, invalid, mixed, direct], target).Forecast;
        Equal<TimeSpan?>(TimeSpan.FromSeconds(1.3), plan.ExpectedDuration);
        Equal(true, plan.Batches.Select(batch => batch.PathId).SequenceEqual(["B-mixed", "C-fast"]));
        Equal<TimeSpan?>(TimeSpan.FromSeconds(3), AgilityProgression.Forecast(direct, target).ExpectedDuration);
        var reordered = AgilityProgression.ForecastAdaptive([direct, mixed, fast, invalid], target).Forecast;
        Equal(true, plan.Batches.Zip(reordered.Batches).All(pair =>
            pair.First == pair.Second with { StartLevels = pair.First.StartLevels, EndLevels = pair.First.EndLevels } &&
            pair.First.StartLevels!.SequenceEqual(pair.Second.StartLevels!) &&
            pair.First.EndLevels!.SequenceEqual(pair.Second.EndLevels!)));
    }

    private static void AgilityAdaptiveEvadingReferenceBridgesToEvadeThree()
    {
        AgilityProgressionTrack[] tracks =
        [
            new("Agility", 271_422, 59, 62, [273_740, 302_286, 333_802], 85, []),
            new("Evading", 43_377, 21, 25, [45_440, 56_355, 69_864, 86_583], 49, []),
            new("Climbing", 36_620, 21, 22, [45_440], 0, [])
        ];
        var evadeTwo = new AgilityProgressionPath("Evade2Simple", tracks,
            [Obstacle(4_000, 15), Obstacle(4_000, 12), Obstacle(6_000, 14), Obstacle(5_000, 14)], []);
        var evadeThree = new AgilityProgressionPath("Evade3Advanced",
            [tracks[0] with { Award = 274 }, tracks[1] with { Award = 255 }, tracks[2] with { Award = 64 }],
            [Obstacle(8_000, 23), Obstacle(4_000, 21), Obstacle(8_000, 20, "Climbing"), Obstacle(6_000, 22), Obstacle(5_000, 22)],
            [[new(false, false, "Agility", 60)]]);
        var objective = new Dictionary<string, int> { ["Evading"] = 25 };
        var fixedCourse = AgilityProgression.Forecast(evadeTwo, objective);
        Equal(882L, fixedCourse.Batches.Sum(batch => batch.Completions));
        Equal(15_417.36, Math.Round(fixedCourse.ExpectedDuration!.Value.TotalSeconds, 2));

        var adaptive = AgilityProgression.ForecastAdaptive([evadeTwo, evadeThree], objective).Forecast;
        Equal<string?>(null, adaptive.Limitation);
        Equal("Evade2Simple", adaptive.Batches[0].PathId);
        Equal(28L, adaptive.Batches[0].Completions);
        Equal(165L, adaptive.Batches.Where(batch => batch.PathId == "Evade3Advanced").Sum(batch => batch.Completions));
        Equal(86_824d, adaptive.Experience["Evading"]);
        Equal(5_329.18, Math.Round(adaptive.ExpectedDuration!.Value.TotalSeconds, 2));

        // The supplied snapshot does not specify other techniques. This fixture uses Climbing 21
        // with no extra timing modifiers. The effective Evade 3 XP awards are scenario inputs.
        static AgilityProgressionObstacle Obstacle(int interval, int difficulty, string technique = "Evading") =>
            new(new(interval * (difficulty <= 21 ? .92 : 1), Math.Pow(.95, Math.Max(0, difficulty - 20) / 2d),
                difficulty <= 21 ? .2 : 0, 0, false), technique, difficulty, interval, 0, 0, null, .95, 0,
                [new("Evading", AgilityTimingModifier.Interval, -.08), new("Climbing", AgilityTimingModifier.Retry, .2)]);
    }

    private static void AgilityAdaptiveBridgesProgressionCapsAndHonorsExternalPrerequisites()
    {
        var agility = new AgilityProgressionTrack("Agility", 0, 1, 3, [10, 20], 10, []);
        var jumping = new AgilityProgressionTrack("Jumping", 0, 1, 2, [10, 20], 0,
            [new(false, false, "Agility", 2)]) { ProjectedCaps = [new(3, "Agility", 3)] };
        var bridge = AdaptivePath("Bridge", 1_000, [agility, jumping]);
        var trainer = AdaptivePath("Training", 100, [agility with { Award = 0 }, jumping with { Award = 10 }],
            [new(false, false, "Agility", 2)]);
        var external = AdaptivePath("External", 1, [agility with { Award = 0 }, jumping with { Award = 20 }],
            [new(false, false, "Agility", 2), new(false, false)]);
        var objective = new Dictionary<string, int> { ["Jumping"] = 3 };
        var result = AgilityProgression.ForecastAdaptive([bridge, trainer, external], objective).Forecast;
        Equal<TimeSpan?>(TimeSpan.FromSeconds(2.2), result.ExpectedDuration);
        Equal(20d, result.Experience["Agility"]);
        Equal(20d, result.Experience["Jumping"]);
        Equal(2, result.Batches.Count(batch => batch.PathId == "Bridge"));
        Equal(false, result.Batches.Any(batch => batch.PathId == "External"));
        var capped = bridge with { Tracks = [agility, jumping with { ProjectedCaps = [], FutureThresholds = [10] }] };
        Equal<TimeSpan?>(null, AgilityProgression.ForecastAdaptive([capped], objective).Forecast.ExpectedDuration);
    }

    private static void AgilityAdaptiveTerminatesAtSearchBounds()
    {
        var track = new AgilityProgressionTrack("Climbing", 0, 1, 4, [1, 2, 3], 1, []);
        var course = AdaptivePath("Training", 100, [track]);
        var target = new Dictionary<string, int> { ["Climbing"] = 4 };
        var limited = AgilityProgression.ForecastAdaptive([course], target, transitionBudget: 2);
        Equal(true, limited.SearchLimited);
        Equal(2, limited.EvaluatedTransitions);
        Equal<TimeSpan?>(null, limited.Forecast.ExpectedDuration);
        var noGains = AgilityProgression.ForecastAdaptive([course with { Tracks = [track with { Award = 0 }] }], target);
        Equal(false, noGains.SearchLimited);
        Equal(1, noGains.EvaluatedTransitions);
        Equal<TimeSpan?>(null, noGains.Forecast.ExpectedDuration);
    }

    private static void AgilityAdaptiveRepresentativePerformance()
    {
        Measure("early", 1, 5, allTechniques: false);
        Measure("mid", 15, 25, allTechniques: false);
        Measure("late", 35, 40, allTechniques: true);

        static void Measure(string name, int start, int goal, bool allTechniques)
        {
            string[] ids = ["Agility", "Climbing", "Jumping", "Evading", "Balancing", "Rappelling"];
            var paths = Enumerable.Range(0, 44).Select(index =>
            {
                var path = AdaptivePath($"Training{index:D2}", 600 + 25 * index,
                    ids.Select((id, track) => new AgilityProgressionTrack(id, start * 100, start, goal,
                        Enumerable.Range(start + 1, goal - start).Select(level => level * 100d).ToArray(),
                        track == 0 ? 24 + index : track == index % 5 + 1 ? 22 + index : track == (index + 1) % 5 + 1 ? 6 : 0,
                        [])).ToArray(), [new(false, false, "Agility", Math.Min(goal, start + index / 12))]);
                return path with { Obstacles = Enumerable.Repeat(path.Obstacles[0], 3 + index % 4).ToArray() };
            }).ToArray();
            var target = (allTechniques ? ids.Skip(1) : ids.Skip(1).Take(1)).ToDictionary(id => id, _ => goal);
            var initial = AgilityProgression.ForecastAdaptive(paths, target);
            Equal<string?>(null, initial.Forecast.Limitation);
            var elapsed = Enumerable.Range(0, 5).Select(_ =>
            {
                var started = Stopwatch.GetTimestamp();
                var run = AgilityProgression.ForecastAdaptive(paths, target);
                Equal(initial.Forecast.ExpectedDuration, run.Forecast.ExpectedDuration);
                Equal(initial.EvaluatedTransitions, run.EvaluatedTransitions);
                return Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            }).Order().ToArray();
            Console.WriteLine($"Agility {name} fixture, 44 paths: median {elapsed[2]:F1} ms, " +
                $"{initial.EvaluatedTransitions} transitions, limited={initial.SearchLimited}.");
        }
    }

    private static AgilityProgressionPath AdaptivePath(string id, double interval, AgilityProgressionTrack[] tracks,
        AgilityProgressionGate[]? requirements = null) =>
        new(id, tracks, [new(new(interval, 1, 0, 0, false), tracks[0].Id, 0, interval, 0, 0, null, .95, 0, [])],
            requirements is null ? [] : [requirements]);

    private static void AgilityProgressionMatchesNativeJumpReferencePaths()
    {
        Check("Jump2Advanced", 27, 31, 8, "Evading", 10_120,
            [(3_000, 14, "Jumping"), (3_000, 15, "Jumping"), (5_000, 12, "Evading")]);
        Check("Jump3Advanced", 106, 111, 28, "Climbing", 20_240,
            [(4_000, 19, "Jumping"), (6_000, 20, "Jumping"), (7_000, 16, "Climbing"), (5_000, 17, "Jumping")]);

        static void Check(string id, int overall, int jump, int secondary, string secondaryId, double interval,
            (int Interval, int Difficulty, string Technique)[] definition)
        {
            // Rates and the obstacle definitions are from the native references. XP thresholds are fixture values.
            var tracks = new[] { "Agility", "Climbing", "Jumping", "Evading", "Balancing", "Rappelling" }
                .Select(track => new AgilityProgressionTrack(track, 99, 25, 26, [100],
                    track == "Agility" ? overall : track == "Jumping" ? jump : track == secondaryId ? secondary : 0, [])).ToArray();
            var obstacles = definition.Select(step => new AgilityProgressionObstacle(
                new(step.Interval * .92, 1, .2, 0, false), step.Technique, step.Difficulty, step.Interval, 0, 0, null, .95, 0,
                [new("Evading", AgilityTimingModifier.Interval, -.08), new("Climbing", AgilityTimingModifier.Retry, .2)])).ToArray();
            var plan = AgilityProgression.Forecast(new(id, tracks, obstacles, []), new Dictionary<string, int> { ["Jumping"] = 26 });
            Equal<string?>(null, plan.Limitation);
            Equal(interval, Math.Round(plan.ExpectedDuration!.Value.TotalMilliseconds, 3));
            Equal(1L, plan.Batches.Single().Completions);
            Equal(99d + overall, plan.Experience["Agility"]);
            Equal(99d + jump, plan.Experience["Jumping"]);
            Equal(99d + secondary, plan.Experience[secondaryId]);
        }
    }

    private static void AgilityProgressionBatchesSimultaneousXpAndUnlocks()
    {
        AgilityProgressionTrack[] tracks =
        [
            new("Agility", 0, 1, 2, [5], 3, []),
            new("Jumping", 0, 1, 3, [8, 12], 4, []),
            new("Evading", 0, 1, 2, [2], 2, [new(false, false, "Agility", 2)])
        ];
        var obstacle = new AgilityProgressionObstacle(new(1_000, 1, 0, 0, false), "Jumping", 0, 1_000, 0, 0, null, .95, 0,
            [new("Evading", AgilityTimingModifier.Interval, -.08)]);
        var path = new AgilityProgressionPath("Training", tracks, [obstacle],
            [[new(false, false), new(true, true, "Agility", 1)]]);
        var plan = AgilityProgression.Forecast(path, new Dictionary<string, int> { ["Jumping"] = 3 });
        Equal<string?>(null, plan.Limitation);
        Equal(2, plan.Batches.Count);
        Equal(2L, plan.Batches[0].Completions);
        Equal(6d, plan.Experience["Agility"]);
        Equal(12d, plan.Experience["Jumping"]);
        Equal(2d, plan.Experience["Evading"]);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(2.92), plan.ExpectedDuration);
        var flat = obstacle with { Native = obstacle.Native with { Interval = 971 }, FlatInterval = 1.5, BaseIntervalPercent = -.03 };
        var tickPath = path with { Obstacles = [flat], TickInterval = 1000d / 60 };
        var tickPlan = AgilityProgression.Forecast(tickPath, new Dictionary<string, int> { ["Jumping"] = 2 });
        Equal<TimeSpan?>(TimeSpan.FromTicks(19_333_334), tickPlan.ExpectedDuration);
        var blocked = path with { Requirements = [[new(false, true, "Agility", 1), new(false, false)]] };
        Equal<TimeSpan?>(null, AgilityProgression.Forecast(blocked, new Dictionary<string, int> { ["Jumping"] = 3 }).ExpectedDuration);
    }

    private static void AgilityProgressionReconstructsFutureTimingAndRejectsNativeMismatch()
    {
        var track = new AgilityProgressionTrack("Technique", 0, 1, 3, [5, 10], 5, []);
        var first = new AgilityProgressionObstacle(new(1_000, .8, .1, 0, false), null, 2, 1_000, .1, 0, .8, .95,
            0, [new("Technique", AgilityTimingModifier.TrapSuccess, .2), new("Technique", AgilityTimingModifier.Retry, .2),
                new("Technique", AgilityTimingModifier.Skip, .1)]);
        var second = new AgilityProgressionObstacle(new(1_000, .95, 0, 0, false), "Technique", 2,
            1_000, 0, 0, null, .95, 0, []);
        var path = new AgilityProgressionPath("Trap", [track], [first, second], []);
        var target = new Dictionary<string, int> { ["Technique"] = 3 };
        var plan = AgilityProgression.Forecast(path, target);
        Equal<string?>(null, plan.Limitation);
        // At level 2 the trap caps at 95%, retry becomes 30%, skip 10%, and the non-trap success improves.
        var levelTwo = AgilityArena([new(1_000, .95, .3, .1, false), new(1_000, Math.Sqrt(.95), 0, 0, false)], 0);
        var expected = ProductionChainCalculator.Calculate(new("Agility", levelTwo.ActivityId, 1), levelTwo, Inventory()).Expected;
        Equal(expected.TotalDuration, plan.Batches[1].ExpectedDuration);
        var mismatch = path with { Obstacles = [first with { Native = first.Native with { Success = .9 } }, second] };
        Equal<TimeSpan?>(null, AgilityProgression.Forecast(mismatch, target).ExpectedDuration);
    }

    private static void AgilityCourseModelsRestartsRetriesAndPaidEntries()
    {
        var activity = AgilityArena([new(1_000, 1, 0, 0, false), new(2_000, .5, .5, 0, true)], .5);
        var target = new GatheringObjectiveTarget("Agility", activity.ActivityId, 2);
        var result = ProductionChainCalculator.Calculate(target, activity, Inventory(("Ticket", 7)));

        // Each entry reaches obstacle two. It completes on 2/3 of entries after accounting for retries.
        Equal<TimeSpan?>(TimeSpan.FromSeconds(11), result.Expected.TotalDuration);
        Equal<double?>(1.5, result.Expected.Gathering!.AgilityPaidEntries);
        var tickets = Child(result.Expected, "Ticket");
        Equal<decimal?>(20, tickets.RequiredQuantity);
        Equal<decimal?>(7, tickets.AvailableStock);
        Equal<decimal?>(13, tickets.ShortageQuantity);
        Equal(true, result.Expected.DataGaps.Any(gap => gap.Reason.Contains("damage")));
        Equal<TimeSpan?>(null, result.Conservative.TotalDuration);

        var noRetry = AgilityArena([new(1_000, 1, 0, 0, false), new(2_000, .5, 0, 0, true)], 0);
        var restarted = ProductionChainCalculator.Calculate(target, noRetry, Inventory()).Expected;
        Equal<TimeSpan?>(TimeSpan.FromSeconds(12), restarted.TotalDuration);
        Equal<double?>(4, restarted.Gathering!.AgilityPaidEntries);
        Equal<decimal?>(40, Child(restarted, "Ticket").RequiredQuantity);
    }

    private static void AgilityMarksCollectBeforeLaterFailureAndRetainAcrossRestarts()
    {
        var steps = new AgilityObstacleStep[] { new(1_000, 1, 0, 0, false), new(1_000, .5, 0, 0, true) };
        var lost = CalculateAgilityMarks(steps, new(1, 0, 0), 1);
        // Initial completion costs four seconds. A reward survives to collection in 3/4 of episodes.
        // Successful collection leaves an average two-second tail, which is outside the objective.
        Equal(7.333333, Math.Round(lost.TotalDuration!.Value.TotalSeconds, 6));
        Equal(4d, Math.Round(lost.Gathering!.AgilityPaidEntries!.Value, 6));
        Equal<decimal?>(null, Child(lost, "Ticket").RequiredQuantity);
        Equal<decimal?>(0, lost.UnresolvedQuantity);
        var retained = CalculateAgilityMarks(steps, new(1, 0, 1), 1);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(6.5), retained.TotalDuration);
    }

    private static void AgilityMarksCollectThroughSkipsAndCanBeLostOnRetries()
    {
        var skipped = CalculateAgilityMarks([new(1_000, 1, 0, 1, false, MarkQuantity: 2),
            new(9_000, 1, 0, 0, false, MarkQuantity: 2)], new(1, 1, 0), 4);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(2), skipped.TotalDuration);
        var retry = new AgilityObstacleStep[] { new(1_000, .5, 1, 0, false) };
        var lost = CalculateAgilityMarks(retry, new(1, 0, 0), 1);
        var retained = CalculateAgilityMarks(retry, new(1, 0, 1), 1);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(6), lost.TotalDuration);
        Equal<double?>(3, lost.Gathering!.AgilityPaidEntries);
        Equal<decimal?>(null, Child(lost, "Ticket").RequiredQuantity);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(4), retained.TotalDuration);
        Equal<TimeSpan?>(null, CalculateAgilityMarks(retry, new(1, 0, null), 1).TotalDuration);
    }

    private static void AgilityMarksResolveJumpingAtThresholdWithoutDoubleCounting()
    {
        // The third Jump 2 Advanced obstacle uses Evading. Its own technique never enters this decision.
        Equal<long?>(3, AgilityCourseCalculator.ResolveMarkQuantity(2, 2, null, 12, 12, 1, 0, 0, 0));
        Equal<long?>(2, AgilityCourseCalculator.ResolveMarkQuantity(2, 2, null, 12, 14, 1, 0, 0, 0));
        Equal<long?>(3, AgilityCourseCalculator.ResolveMarkQuantity(2, 2, 2, 12, 12, 1, 0, 0, 0));
        Equal<long?>(3, AgilityCourseCalculator.ResolveMarkQuantity(2, 2, 3, 12, 12, 1, 0, 0, 0));
        Equal<long?>(3, AgilityCourseCalculator.ResolveMarkQuantity(2, 3, 3, 12, 12, 1, 1, 1, 0));
        Equal<long?>(2, AgilityCourseCalculator.ResolveMarkQuantity(2, 3, null, 12, 14, 1, 1, 1, 0));
        Equal<long?>(6, AgilityCourseCalculator.ResolveMarkQuantity(2, 4, null, 12, 12, 1, 0, 0, 1));
        Equal<long?>(null, AgilityCourseCalculator.ResolveMarkQuantity(2, 5, null, 12, 12, 1, 0, 0, 1));
    }

    private static void AgilityMarksWeightMixedPlacementQuantitiesByCollectionChance()
    {
        var steps = new AgilityObstacleStep[]
        {
            new(1_000, 1, 0, 0, false, MarkQuantity: 3),
            new(1_000, .5, 0, 0, false, MarkQuantity: 1)
        };
        var plan = CalculateAgilityMarks(steps, new(1, 0, 0), 7);
        // Placements contribute 3 at probability 1/2 and 1 at probability 1/4. Three collections suffice.
        Equal<TimeSpan?>(TimeSpan.FromSeconds(18), plan.TotalDuration);
    }

    private static ProductionChainNode CalculateAgilityMarks(AgilityObstacleStep[] steps, AgilityObstacleReward reward, long count)
    {
        var arena = AgilityArena(steps.Select(step => step with { MarkQuantity = step.MarkQuantity ?? 1 }).ToArray(), 0);
        var cycle = (AgilityCycle)arena.Cycle!;
        return ProductionChainCalculator.Calculate(new("Agility", arena.ActivityId, count),
            arena with { ItemId = "Mark", Cycle = cycle with { ObstacleReward = reward } }, Inventory(("Mark", 1_000))).Expected;
    }

    private static void AgilityArenaTokensUseDeterministicNativeLots()
    {
        var arena = AgilityArena([new(1_000, 1, 0, 0, false)], .25);
        var cycle = (AgilityCycle)arena.Cycle!;
        var activity = arena with { ItemId = "Token", Cycle = cycle with { CompletionReward = new(22, 30) } };
        var remaining = MasteryCompletion.RemainingQuantity(10, 71)!.Value;
        var target = new GatheringObjectiveTarget("Agility", activity.ActivityId, remaining);
        var plans = ProductionChainCalculator.Calculate(target, activity, Inventory(("Token", 1_000), ("Ticket", 14)));

        // The native completion lot is 30, regardless of any obstacle-reward doubling.
        Equal<long?>(3, plans.Expected.Gathering!.CyclesRequired);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(3), plans.Expected.TotalDuration);
        Equal<double?>(2.25, plans.Expected.Gathering.AgilityPaidEntries);
        Equal<decimal?>(0, plans.Expected.InventoryUsed);
        Equal<decimal?>(15, Child(plans.Expected, "Ticket").RequiredQuantity);
        Equal<decimal?>(1, Child(plans.Expected, "Ticket").ShortageQuantity);
        Equal<long?>(3, plans.Conservative.Gathering!.CyclesRequired);
    }

    private static void AgilityArenaTokensRequireEffectiveRewardAndRefreshWhenItChanges()
    {
        var arena = AgilityArena([new(1_000, 1, 0, 0, false)], 0);
        var cycle = (AgilityCycle)arena.Cycle!;
        var target = new GatheringObjectiveTarget("Agility", arena.ActivityId, 23);
        var inventory = Inventory(("Ticket", 10));
        GatheringActivitySnapshot WithReward(long? quantity) =>
            arena with { ItemId = "Token", Cycle = cycle with { CompletionReward = new(22, quantity) } };

        var initial = WithReward(22);
        var improved = WithReward(23);
        Equal(false, ProductionChainCalculator.CaptureInputs(target, initial, inventory)
            .SequenceEqual(ProductionChainCalculator.CaptureInputs(target, improved, inventory)));
        Equal<long?>(2, ProductionChainCalculator.Calculate(target, initial, inventory).Expected.Gathering!.CyclesRequired);
        Equal<long?>(1, ProductionChainCalculator.Calculate(target, improved, inventory).Expected.Gathering!.CyclesRequired);
        Equal<TimeSpan?>(null, ProductionChainCalculator.Calculate(target, WithReward(null), inventory).Expected.TotalDuration);
    }

    private static void AgilityArenaRankingPrefersCompleteEligibleTiming()
    {
        GatheringActivitySnapshot Arena(double duration, long? lot) =>
            AgilityArena([new(duration, 1, 0, 0, false)], 0) with
            { Cycle = new AgilityCycle([new(duration, 1, 0, 0, false)], [], 0) { CompletionReward = new(22, lot) } };
        var slow = Arena(1_000, 22);
        var fast = Arena(1_500, 37);
        Equal(3, AgilityCourseCalculator.FastestEstimated([slow, Arena(1, null),
            Arena(1, 99) with { IsAvailable = false }, fast, fast], 30, 0));
        Equal(2, AgilityCourseCalculator.FastestEstimated([Arena(1, null)], 30, 2));
    }

    private static void AgilityArenaTicketBudgetIsInvariantToXpBatches()
    {
        var split = new AgilityProgressionTrack("Agility", 0, 1, 5, [5, 10, 15, 20], 5, []);
        var grouped = split with { Cap = 2, FutureThresholds = [20] };
        var first = AgilityProgression.Forecast(AdaptivePath("Arena", 100, [split]) with { ArenaEntry = ArenaProgressionCost(.5) },
            new Dictionary<string, int> { ["Agility"] = 5 });
        var second = AgilityProgression.Forecast(AdaptivePath("Arena", 100, [grouped]) with { ArenaEntry = ArenaProgressionCost(.5) },
            new Dictionary<string, int> { ["Agility"] = 2 });
        Equal(4, first.Batches.Count);
        Equal(1, second.Batches.Count);
        Equal(first.ExpectedDuration, second.ExpectedDuration);
        Equal<long?>(20, first.EstimatedArenaTicketRequirement);
        Equal(first.EstimatedArenaTicketRequirement, second.EstimatedArenaTicketRequirement);
    }

    private static void AgilityTicketBudgetCoversMixedCostsAndBoundedFallback()
    {
        var one = new AgilityTicketPhase(2, 5, 2d / 3, .5);
        var two = new AgilityTicketPhase(2, 10, .75, .75);
        // Independent rational enumeration of remaining balances gives 93.9179% at
        // 45 tickets and 96.8684% at 50, including each Arena's full entry check.
        Equal(new AgilityTicketBudget(50), AgilityTicketBudget.Calculate([one, two]));
        Equal(new AgilityTicketBudget(50), AgilityTicketBudget.Calculate(
            [one with { Completions = 1 }, one with { Completions = 1 }, two]));
        Equal(new AgilityTicketBudget(20), AgilityTicketBudget.Calculate(
            [new(1_000_000, 5, .3, 0), new(2, 20, .5, 0)]));
        var heavy = one with { Completions = 100_000 };
        var bound = AgilityTicketBudget.Calculate([heavy, two]);
        Equal(true, bound is { Required: > 375_000, UsesBound: true });
        Equal(bound, AgilityTicketBudget.Calculate([heavy with { Completions = 10 }, heavy with { Completions = 99_990 }, two]));
        Equal(new AgilityTicketBudget(null), AgilityTicketBudget.Calculate([one with { PaymentChance = double.NaN }]));
    }

    private static void AgilityArenaRefreshCreditsFundedEntryOnlyOnce()
    {
        var activity = AgilityArena([new(4_000, 1, 0, 0, false), new(1_000, 1, 0, 0, false)], 1);
        var cycle = (AgilityCycle)activity.Cycle!;
        var active = activity with
        { Cycle = cycle with { ActiveObstacleIndex = 1, ActiveAttemptRemainingMilliseconds = 350 } };
        var target = new GatheringObjectiveTarget("Agility", activity.ActivityId, 1);
        var stock = Inventory(("Ticket", 0));
        var fresh = ProductionChainCalculator.Calculate(target, activity, stock).Expected;
        var funded = ProductionChainCalculator.Calculate(target, active, stock).Expected;
        Equal<decimal?>(5, Child(fresh, "Ticket").RequiredQuantity);
        Equal<decimal?>(0, Child(funded, "Ticket").RequiredQuantity);
        Equal<TimeSpan?>(TimeSpan.FromMilliseconds(350), funded.TotalDuration);
        Equal<decimal?>(5, Child(ProductionChainCalculator.Calculate(target with { Remaining = 2 }, active, stock).Expected, "Ticket").RequiredQuantity);
        Equal(false, ProductionChainCalculator.CaptureInputs(target, activity, stock)
            .SequenceEqual(ProductionChainCalculator.CaptureInputs(target, active, stock)));

        Equal(new AgilityTicketBudget(0), AgilityTicketBudget.Calculate([new(1, 5, .75, 1, .96)]));
        Equal(new AgilityTicketBudget(5), AgilityTicketBudget.Calculate([new(1, 5, .75, 1, .94)]));
        var track = new AgilityProgressionTrack("Agility", 0, 1, 3, [5, 10], 5, []);
        var path = AdaptivePath("Arena", 1_000, [track]) with { ArenaEntry = ArenaProgressionCost(0), ActiveObstacleIndex = 0 };
        var level = AgilityProgression.Forecast(path, new Dictionary<string, int> { ["Agility"] = 3 });
        Equal<double?>(1, level.Batches[0].TicketPhase?.ActiveCompletionChance);
        Equal<double?>(null, level.Batches[1].TicketPhase?.ActiveCompletionChance);
        Equal<long?>(5, level.EstimatedArenaTicketRequirement);
        var unknown = AgilityProgression.Forecast(path with { ArenaEntry = new(path.ArenaEntry!.Cost, null) },
            new Dictionary<string, int> { ["Agility"] = 3 });
        Equal(level.ExpectedDuration, unknown.ExpectedDuration);
        Equal(new AgilityTicketBudget(null), unknown.ArenaTickets);
    }

    private static void AgilityAdaptivePreservesOpeningFallbackAndCancellation()
    {
        var target = new AgilityProgressionTrack("Target", 0, 1, 4, [10, 20, 30], 10, []);
        var trigger = new AgilityProgressionTrack("Trigger", 0, 1, 2, [1], 0, []);
        var tempting = Course("A", 100, trigger with { Award = 1 });
        var steady = Course("B", 1_000, trigger);
        var targets = new Dictionary<string, int> { ["Target"] = 4 };
        var result = AgilityProgression.ForecastAdaptive([tempting, steady], targets, beamWidth: 1,
            transitionBudget: 30, guaranteedOnly: true);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(3), result.Forecast.ExpectedDuration);
        Equal(true, result.Forecast.Batches.All(batch => batch.PathId == "B"));
        Equal(true, result.EvaluatedTransitions <= 30);

        using var cancelled = new System.Threading.CancellationTokenSource();
        cancelled.Cancel();
        var cancelledCount = 0;
        try { AgilityProgression.Forecast(steady, targets, token: cancelled.Token); }
        catch (OperationCanceledException) { cancelledCount++; }
        try { AgilityProgression.ForecastAdaptive([steady], targets, token: cancelled.Token); }
        catch (OperationCanceledException) { cancelledCount++; }
        Equal(2, cancelledCount);

        AgilityProgressionPath Course(string id, double interval, AgilityProgressionTrack other)
        {
            var path = AdaptivePath(id, interval, [target, other]);
            return path with { Obstacles = [path.Obstacles[0] with
            {
                BaseTrapSuccess = 1, TrapCap = 1, Difficulty = 2,
                Bonuses = [new("Trigger", AgilityTimingModifier.TrapSuccess, -.5)]
            }] };
        }
    }

    private static void AgilityNativeRoundsIntervalsAndUsesDestinationSkip()
    {
        var cycle = new AgilityCycle([new(113, 1, 0, 0, false), new(300, 0, 1, 1, false)], [], null)
        { TickInterval = 50, UseDestinationSkip = true };
        var forecast = AgilityCourseCalculator.Calculate("Course", cycle, 2, conservative: false);
        Equal<TimeSpan?>(TimeSpan.FromMilliseconds(200), forecast.Duration);
    }

    private static void AgilityCourseUses95PercentTicketsWithoutChangingTime()
    {
        var activity = AgilityArena([new(1_000, 100d / 187.58, 0, 0, false)], 0);
        var target = new GatheringObjectiveTarget("Agility", activity.ActivityId, 100);
        var plan = ProductionChainCalculator.Calculate(target, activity, Inventory(("Ticket", 939))).Expected;
        Equal(187.58, Math.Round(plan.Gathering!.AgilityPaidEntries!.Value, 2));
        Equal<decimal?>(1045, Child(plan, "Ticket").RequiredQuantity);
        Equal<decimal?>(106, Child(plan, "Ticket").ShortageQuantity);
        Equal(187.58, Math.Round(plan.TotalDuration!.Value.TotalSeconds, 2));
    }

    private static void AgilityCourseSkipsBypassIntervalsAndPreservedEntriesNeedStartingStock()
    {
        var activity = AgilityArena([new(5_000, 1, 0, 1, false), new(6_000, 0, 1, 0, false),
            new(6_000, 1, 0, 0, false), new(6_000, 1, 0, 0, false), new(5_000, 1, 0, 1, false),
            new(5_000, 1, 0, 0, false)], 1);
        var target = new GatheringObjectiveTarget("Agility", activity.ActivityId, 2);
        var plan = ProductionChainCalculator.Calculate(target, activity, Inventory(("Ticket", 4))).Expected;
        Equal<TimeSpan?>(TimeSpan.FromSeconds(44), plan.TotalDuration);
        Equal<double?>(0, plan.Gathering!.AgilityPaidEntries);
        Equal<decimal?>(5, Child(plan, "Ticket").RequiredQuantity);
        Equal<decimal?>(1, Child(plan, "Ticket").ShortageQuantity);
    }

    private static void AgilityCourseKeepsUnknownTimingAndRefreshInputsDistinct()
    {
        var step = new AgilityObstacleStep(5_000, 1, 0, 0, false);
        var activity = AgilityArena([step], 0);
        var target = new GatheringObjectiveTarget("Agility", activity.ActivityId, 1);
        var inventory = Inventory(("Ticket", 4));
        var inputs = ProductionChainCalculator.CaptureInputs(target, activity, inventory);
        Equal(true, inputs.SequenceEqual(ProductionChainCalculator.CaptureInputs(target, AgilityArena([step], 0), inventory)));
        Equal(false, inputs.SequenceEqual(ProductionChainCalculator.CaptureInputs(target, activity, Inventory(("Ticket", 5)))));
        Equal(false, inputs.SequenceEqual(ProductionChainCalculator.CaptureInputs(target with { Remaining = 2 }, activity, inventory)));
        Equal(false, inputs.SequenceEqual(ProductionChainCalculator.CaptureInputs(target, AgilityArena([step with { Interval = 6_000 }], 0), inventory)));

        var shortcut = AgilityArena([step with { ShortcutCreated = true }], 0) with { IsAvailable = false,
            Prerequisites = [new("Find the map", false, false)] };
        var untimed = ProductionChainCalculator.Calculate(target, shortcut, inventory).Expected;
        Equal(true, untimed.IsLocked);
        Equal("Find the map", untimed.Prerequisites.Single().Description);
        Equal<TimeSpan?>(null, untimed.TotalDuration);
        Equal<decimal?>(null, Child(untimed, "Ticket").RequiredQuantity);
        Equal<long?>(5, Child(untimed, "Ticket").AgilityStartingCost);
        Equal<decimal?>(1, Child(untimed, "Ticket").ShortageQuantity);
        var unknownPreservation = ProductionChainCalculator.Calculate(target, AgilityArena([step], null), inventory).Expected;
        Equal<TimeSpan?>(TimeSpan.FromSeconds(5), unknownPreservation.TotalDuration);
        Equal<double?>(null, unknownPreservation.Gathering!.AgilityPaidEntries);
    }

    private static GatheringActivitySnapshot AgilityArena(IReadOnlyList<AgilityObstacleStep> steps, double? preservation) =>
        new("Arena1", "", true, null, null, null, null, new AgilityCycle(steps,
            [new(ProductionMaterialKind.Item, "Ticket", 5)], preservation))
        { Identity = new("Agility", "Agility", "Arena 1"), IsObjectiveOnly = true };

    private static void RecipeRankingAndProductionExcludeQuestGatheringRoutes()
    {
        foreach (var (activity, log) in new[] { ("FortressWall1", "WillowLog"), ("FortressWall2", "WillowLog"), ("FortGate", "TeakLog") })
        {
            var quest = new GatheringActivitySnapshot(activity, log, true, 100, 20, 20, 0,
                new WoodcuttingCycle(1, 0, 0, 0)) { IsQuestOnly = true };
            var ordinary = quest with
            {
                ActivityId = "OrdinaryTree", IsQuestOnly = false, RawHitInterval = 3000,
                Prerequisites = [new("Woodcutting Level 50", false, false)]
            };
            var useLogs = Recipe("UseLogs", "Product", 1, [new(log, 1)], interval: 1000);
            var alternate = Recipe("Alternate", "Other", 1, [], interval: 2000);
            var third = Recipe("Third", "ThirdProduct", 1, [], interval: 2500);
            var recipes = new[] { useLogs, alternate, third };
            var candidates = recipes.Select((entry, index) => new ProductionChainCalculator.RecipeCandidate(index,
                new(entry.Definition.Products[0].ItemId, 1) { SourceRecipeId = entry.Definition.RecipeId })).ToArray();
            foreach (var locked in new[] { false, true })
            {
                var request = new ProductionPlanRequest(candidates[0].Target, Inventory(),
                    recipes.Select(recipe => recipe.Wrapper), recipes.Select(recipe => recipe.Definition),
                    [quest, ordinary with { IsAvailable = !locked }]);
                var sources = request.GatheringSources![log].ToArray();
                Equal(1, sources.Length);
                Equal("OrdinaryTree", sources[0].ActivityId);
                var dependency = Child(ProductionChainCalculator.Calculate(request).Expected, log);
                Equal("OrdinaryTree", dependency.Gathering!.ActivityId);
                Equal(locked, dependency.IsLocked);
                Equal(1, ProductionChainCalculator.RankRecipes(request, candidates, CancellationToken.None)!.Candidate.Index);
            }
        }
    }

    private static void CookingGoldRankingUsesRemainingValueAndCompletePreparation()
    {
        var quick = Recipe("Quick", "Meal A", 1, [new("Base", 1)], interval: 500);
        var valuable = Recipe("Valuable", "Meal B", 1, [new("Raw", 1)], interval: 1000);
        var baseRecipe = Recipe("Mix", "Base", 1, [new("Flour", 1)], interval: 2000);
        EffectiveArtisanRecipeSnapshot Cooking(EffectiveArtisanRecipeSnapshot row) => row with
        { Stats = row.Stats! with { Cooking = new(1, 0) } };
        ProductionChainCalculator.RankedRecipe Rank(double current, int bases)
        {
            ProductionChainCalculator.RecipeCandidate[] candidates =
            [
                new(0, ProductionTarget.FromItemValue("Meal A", current, 100, 25, "test:Skill", "Quick")!),
                new(1, ProductionTarget.FromItemValue("Meal B", current, 100, 100, "test:Skill", "Valuable")!)
            ];
            var request = new ProductionPlanRequest(candidates[0].Target,
                Inventory(("Base", bases), ("Raw", 10), ("Flour", 10)),
                [Cooking(quick.Wrapper), Cooking(valuable.Wrapper), baseRecipe.Wrapper],
                [quick.Definition, valuable.Definition, baseRecipe.Definition]);
            return ProductionChainCalculator.RankRecipes(request, candidates, CancellationToken.None,
                candidates[0], allowSingleCompleteRoute: true)!;
        }
        Equal(1, Rank(80, 0).Candidate.Index);
        Equal(0, Rank(80, 1).Candidate.Index);
        Equal(1, Rank(0, 1).Candidate.Index);
    }

    private static void RecipeRankingUsesCompleteRecursiveTimeAndNativeTieOrder()
    {
        var recipes = new[]
        {
            Recipe("FastCraft", "A", 1, [new("Component", 1)], interval: 200),
            Recipe("FirstTie", "B", 1, [new("Shared", 1)], interval: 1400),
            Recipe("SecondTie", "C", 1, [new("Shared", 1)], interval: 1400),
            Recipe("Component", "Component", 1, [new("Shared", 1)], interval: 3000)
        };
        var candidates = Enumerable.Range(0, 3).Select(index => new ProductionChainCalculator.RecipeCandidate(index,
            new(recipes[index].Definition.Products[0].ItemId, 3)
            { SourceRecipeId = recipes[index].Definition.RecipeId, Unit = ProductionTargetUnit.CompletedCrafts })).ToArray();
        var request = new ProductionPlanRequest(candidates[0].Target, Inventory(("Shared", 3)),
            recipes.Select(recipe => recipe.Wrapper), recipes.Select(recipe => recipe.Definition));
        var winner = ProductionChainCalculator.RankRecipes(request, candidates, CancellationToken.None);
        Equal(1, winner!.Candidate.Index);
        Equal<TimeSpan?>(TimeSpan.FromMilliseconds(4200), winner.Estimate.TotalDuration);
        Equal<decimal?>(3, Child(winner.Estimate, "Shared").InventoryUsed);
        var xpCandidates = candidates.Select((candidate, index) =>
            candidate with { EffectiveCompletionXp = index switch { 0 => 100, 1 => 60.32, _ => 63.8 } }).ToArray();
        Equal(2, ProductionChainCalculator.RankRecipes(request, xpCandidates, CancellationToken.None)!.Candidate.Index);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        Throws<OperationCanceledException>(() => ProductionChainCalculator.RankRecipes(request, candidates, cancelled.Token));
    }

    private static void RecipeRankingIncludesFundedAstralStardust()
    {
        var ordinary = Recipe("Silver Topaz Ring", "Ordinary", 1, [new("Silver Bar", 1), new("Topaz", 1)], interval: 5_500);
        var astral = Recipe("Astral Silver Topaz Ring", "Astral", 1,
            [new("Silver Bar", 1), new("Topaz", 1), new("Stardust", 1)], interval: 5_500);
        // Illustrative base sale values, for the same 400 GP objective.
        var candidates = new[]
        {
            new ProductionChainCalculator.RecipeCandidate(0, ProductionTarget.FromItemValue("Ordinary", 0, 400, 100,
                ordinary.Wrapper.EntityId, ordinary.Definition.RecipeId)!),
            new ProductionChainCalculator.RecipeCandidate(1, ProductionTarget.FromItemValue("Astral", 0, 400, 200,
                astral.Wrapper.EntityId, astral.Definition.RecipeId)!)
        };
        var rock = new GatheringActivitySnapshot("Starfall", "Stardust", true, 1_000, 1, 1, 0,
            new MiningCycle(1, 0, 0, 0) { SightingsLogs = new("Log", 1) });
        ProductionChainCalculator.RankedRecipe Rank(int logs, double interval) =>
            ProductionChainCalculator.RankRecipes(
                new ProductionPlanRequest(candidates[0].Target, Inventory(("Topaz", 4), ("Silver Bar", 4), ("Log", logs)),
                    [ordinary.Wrapper, astral.Wrapper], [ordinary.Definition, astral.Definition],
                    [rock with { RawHitInterval = interval }]), candidates, CancellationToken.None,
                allowSingleCompleteRoute: true)!;
        var funded = Rank(1, 1_000);
        Equal(1, funded.Candidate.Index);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(13), funded.Estimate.TotalDuration);
        Equal(new MiningLogEstimate(2, 1, 1), Child(Child(funded.Estimate, "Stardust"), "Log").MiningLogs);
        Equal(0, Rank(0, 1_000).Candidate.Index);
        Equal(0, Rank(1, 6_000).Candidate.Index);
        Equal<TimeSpan?>(TimeSpan.FromSeconds(22), Rank(1, 6_000).Estimate.TotalDuration);
    }

    private static void RecipeRankingExcludesLockedAndUntimedRoutesUntilStockCoversThem()
    {
        var recipes = new[]
        {
            Recipe("Slow", "A", 1, [], interval: 2000),
            Recipe("Fast", "B", 1, [new("Passive", 1)], interval: 999),
            Recipe("Locked", "C", 1, [], interval: 10, unlocked: false),
            Recipe("Almost", "D", 1, [], interval: 1000),
            Recipe("Unresolved", "E", 1, [], interval: 5)
        };
        var candidates = Enumerable.Range(0, recipes.Length).Select(index => new ProductionChainCalculator.RecipeCandidate(index,
            new(recipes[index].Definition.Products[0].ItemId, 1)
            { SourceRecipeId = recipes[index].Definition.RecipeId })).ToArray();
        ProductionPlanRequest Request(int stock) => new(candidates[0].Target, Inventory(("Passive", stock)),
            recipes.Take(4).Select(recipe => recipe.Wrapper), recipes.Select(recipe => recipe.Definition),
            passiveSources: new Dictionary<string, string> { ["Passive"] = "Farming" });
        Equal(3, ProductionChainCalculator.RankRecipes(Request(0), candidates, CancellationToken.None)!.Candidate.Index);
        Equal(1, ProductionChainCalculator.RankRecipes(Request(1), candidates, CancellationToken.None)!.Candidate.Index);
        Equal<ProductionChainCalculator.RankedRecipe?>(null,
            ProductionChainCalculator.RankRecipes(Request(0), candidates.Take(3).ToArray(), CancellationToken.None));
    }

    private static void RecipeRankingBenchmarksSmallMediumAndLarge()
    {
        foreach (var count in new[] { 3, 35, 200 })
        {
            var snapshotTimes = new List<double>();
            var calculationTimes = new List<double>();
            for (var run = 0; run < 8; run++)
            {
                var start = Stopwatch.GetTimestamp();
                var candidates = Enumerable.Range(0, count).Select(index =>
                    new ProductionChainCalculator.RecipeCandidate(index,
                        new($"Product{index}", 500) { SourceRecipeId = $"Product{index}" })).ToArray();
                var recipes = Enumerable.Range(0, 955).Select(index => Recipe($"Product{index}", $"Product{index}", 1,
                    [new("Part", 2)], interval: index == count - 1 ? 500 : 1000))
                    .Append(Recipe("Part", "Part", 2, [new("Ore", 1)], interval: 800)).ToArray();
                var request = new ProductionPlanRequest(candidates[0].Target, Inventory(("Ore", 1000)),
                    recipes.Select(recipe => recipe.Wrapper), recipes.Select(recipe => recipe.Definition));
                var captured = Stopwatch.GetTimestamp();
                var winner = ProductionChainCalculator.RankRecipes(request, candidates, CancellationToken.None);
                var calculated = Stopwatch.GetTimestamp();
                Equal(count - 1, winner!.Candidate.Index);
                if (run > 0)
                {
                    snapshotTimes.Add(Stopwatch.GetElapsedTime(start, captured).TotalMilliseconds);
                    calculationTimes.Add(Stopwatch.GetElapsedTime(captured, calculated).TotalMilliseconds);
                }
            }
            Console.WriteLine($"Recipe ranking fixture: {count} candidates; snapshot assembly median " +
                $"{snapshotTimes.Order().ElementAt(3):F2} ms; calculation median {calculationTimes.Order().ElementAt(3):F2} ms.");
        }
    }

    private static ProductionChainNode Child(ProductionChainNode node, string id) =>
        node.Ingredients!.Single(ingredient => ingredient.Id == id);

    private static ProductionInventory Inventory(params (string Id, int Quantity)[] items) => new(
        new BankSnapshot(items.Select(item => new BankStackSnapshot(item.Id, item.Id, item.Quantity, false)), items.Length, 100));

    private static ProductionChainEstimates Calculate(string target, long quantity, ProductionInventory inventory,
        params (ArtisanRecipeSnapshot Definition, EffectiveArtisanRecipeSnapshot Wrapper)[] recipes) =>
        ProductionChainCalculator.Calculate(new ProductionPlanRequest(new(target, quantity), inventory,
            recipes.Select(recipe => recipe.Wrapper), recipes.Select(recipe => recipe.Definition)));

    private static ProductionChainEstimates CalculateWithGathering(string target, long quantity, ProductionInventory inventory,
        IReadOnlyList<GatheringActivitySnapshot> gathering,
        params (ArtisanRecipeSnapshot Definition, EffectiveArtisanRecipeSnapshot Wrapper)[] recipes) =>
        ProductionChainCalculator.Calculate(new ProductionPlanRequest(new(target, quantity), inventory,
            recipes.Select(recipe => recipe.Wrapper), recipes.Select(recipe => recipe.Definition), gathering));

    private static (ArtisanRecipeSnapshot Definition, EffectiveArtisanRecipeSnapshot Wrapper) Recipe(
        string recipeId, string itemId, int quantity, IReadOnlyList<RecipeItemIngredient> inputs,
        int interval = 1_000, int steps = 1, double doubling = 0, double preservation = 0, double skip = 0,
        double chance = 1, bool unlocked = true)
    {
        RecipeProduct[] outputs = [new(itemId, quantity, chance)];
        var definition = new ArtisanRecipeSnapshot(recipeId, recipeId, inputs, [], outputs, interval, steps,
            new RecipeRequirementGroup(unlocked, []), null);
        var stats = new EffectiveArtisanRecipeStats(inputs, [], outputs, interval, steps, doubling, preservation, skip);
        return (definition, new EffectiveArtisanRecipeSnapshot("test:Skill", recipeId, false, false, stats));
    }
}
