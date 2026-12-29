// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using System.Collections.Generic;
using System.Linq;
using MasterPlanner.Core;

namespace MasterPlanner;

internal static class ProductionPlanLabels
{
    internal static int OptionIndex(int index, int count) => index >= 0 && index < count ? index : -1;
    internal static string OptionTooltip<T>(IReadOnlyList<T> options, int index, Func<T, string> label, string placeholder) =>
        OptionIndex(index, options.Count) < 0 ? placeholder : label(options[index]);
    internal static string MaterialQuantityHeading(bool estimated) => estimated ? "Available / Est. required" : "Available / Required";
    internal const string OwnedMaterialHeading = "Owned / Est. required";

    internal static string? NestedEquippedStatus(ProductionChainNode node, decimal? displayedAvailable)
    {
        if (displayedAvailable is not > 0)
            return null;
        if ((node.MiningLogs ?? node.Lockpicks) is { } charges)
            return charges.Bank == 0 && node.ShortageQuantity == 0 && charges.Equipped == displayedAvailable ? "Equipped" : null;
        if (node.ManualCookingSupply)
            return node.InventoryUsed == 0 && node.ShortageQuantity == 0 && node.CookingEquipped == displayedAvailable ? "Equipped" : null;
        return node.EquippedConsumable && node.AvailableStock == displayedAvailable ? "Equipped" : null;
    }

    internal static (float Top, float Height) MaterialDividerStroke(float center, float viewportOrigin,
        float viewportScale, int nativeThickness)
    {
        var pixels = Math.Max(1, MathF.Round(nativeThickness * viewportScale));
        var top = MathF.Round(viewportOrigin + center * viewportScale - pixels / 2);
        return ((top - viewportOrigin) / viewportScale, pixels / viewportScale);
    }
    internal const string BankedMaterialsExcluded = "Banked materials excluded from this plan.";
    internal const string CookingLevelTimingTooltip = "Cooks shown in the route are successful cooks.";
    internal static decimal? OwnedMaterialShortage(decimal? owned, decimal? required) =>
        owned is { } stock && required is { } amount ? Math.Max(0, amount - stock) : null;
    internal static (decimal? Available, decimal? Shortage) ChecklistAvailability(decimal? available, decimal? required)
    {
        var shortage = OwnedMaterialShortage(available, required);
        // The required quantity rounds up. A shortage must remain visible in the displayed pair.
        return (shortage is > 0 && available is { } stock ? decimal.Floor(stock) : available, shortage);
    }
    internal static string LevelRouteHeading(int count) => $"Recommended Route · {count:N0} {(count == 1 ? "step" : "steps")}";

    internal const string LockedPlanAssumption = "This plan assumes you meet the listed requirements.";
    internal const string WoodcuttingGoldTooltip = "The objective can finish before the last cut.";
    internal const string? WoodcuttingLevelTooltip = null;

    private const string CalculationModelTooltip = "Expected: Targets 95% completion confidence.\n" +
        "Conservative: Targets 99% completion confidence.\n" +
        "No Preservation: Assumes no ingredients are preserved.\n" +
        "No Preservation or Doubling: Targets 99% material confidence without either bonus.";

    internal static double FractionalLevel(int level, double xp, double lower, double upper) => upper > lower
        ? level + Math.Clamp((xp - lower) / (upper - lower), 0, 1) : level;

    internal static double BankedProgressFraction(double current, double target, double? banked) =>
        banked is { } xp && target > current ? Math.Clamp((xp - current) / (target - current), 0, 1) : 0;

    internal sealed record LevelRouteRow(string? Range, string Method, double Actions)
    {
        internal TimeSpan? Duration { get; init; }
        internal string? ExpansionId { get; init; }
        internal string? Detail { get; init; }
        internal IReadOnlyDictionary<string, int>? AgilityOpeningLevels { get; init; }
        internal IReadOnlyList<ProductionChainNode> Materials { get; init; } = [];
    }
    internal static string LevelRouteRange(int start, int end) => $"{start} → {end}";

    internal static IReadOnlyList<LevelRouteRow> AgilityLevelRouteRows(IReadOnlyList<AgilityProgressionBatch> batches,
        string track, int target, Func<string?, string> name, Func<string, string>? techniqueName = null)
    {
        var rows = new List<LevelRouteRow>();
        for (var first = 0; first < batches.Count;)
        {
            var opening = batches[first];
            var last = first;
            var actions = (double)opening.Completions;
            var duration = opening.ExpectedDuration;
            while (last + 1 < batches.Count && batches[last + 1] is var next &&
                   next.PathId == opening.PathId && next.GuaranteedSuccess == opening.GuaranteedSuccess &&
                   next.CanDealDamage == opening.CanDealDamage &&
                   next.EntryCompletionChance == opening.EntryCompletionChance &&
                   next.FreshCompletionMilliseconds == opening.FreshCompletionMilliseconds &&
                   next.TicketPhase?.Cost == opening.TicketPhase?.Cost &&
                   next.TicketPhase?.PaymentChance == opening.TicketPhase?.PaymentChance)
            {
                last++;
                actions += next.Completions;
                duration += next.ExpectedDuration;
            }
            var range = opening.StartLevels?.TryGetValue(track, out var start) == true &&
                batches[last].EndLevels?.TryGetValue(track, out var end) == true
                    ? LevelRouteRange(start, Math.Min(target, end)) : null;
            rows.Add(new(range, name(opening.PathId), actions)
            {
                Duration = duration,
                ExpansionId = opening.PathId,
                AgilityOpeningLevels = opening.StartLevels,
                Detail = last + 1 < batches.Count && batches[last + 1].PathId != opening.PathId &&
                    batches[last].TechniqueMilestone is { Count: > 0 } milestone && techniqueName is not null
                    ? $"Train until {string.Join(" and ", milestone.Select(goal => $"{techniqueName(goal.Key)} Level {goal.Value}"))}"
                    : null
            });
            first = last + 1;
        }
        return rows;
    }

    internal static IReadOnlyList<LevelRouteRow> LevelRouteRows(
        IReadOnlyList<(string Id, string Method, double Actions, double StartXp, double EndXp)> steps, IReadOnlyList<double> unlocks,
        Func<double, int> levelAt, int currentLevel, int targetLevel,
        IReadOnlyList<IReadOnlyList<ProductionChainNode>>? materials = null)
    {
        var grouped = new List<(string Id, string Method, double Actions, double StartXp, double EndXp)>();
        foreach (var step in steps)
        {
            if (grouped.Count > 0 && grouped[^1].Id == step.Id)
            {
                var prior = grouped[^1];
                grouped[^1] = (prior.Id, prior.Method, prior.Actions + step.Actions, prior.StartXp, step.EndXp);
            }
            else
                grouped.Add(step);
        }
        var rows = new List<LevelRouteRow>();
        if (materials is not null)
        {
            var index = 0;
            foreach (var step in grouped)
            {
                var start = index++;
                while (index < steps.Count && steps[index].Id == steps[start].Id)
                    index++;
                var end = Math.Min(targetLevel, levelAt(step.EndXp));
                rows.Add(new(LevelRouteRange(currentLevel, end), step.Method, step.Actions)
                    { Materials = materials.Skip(start).Take(index - start).SelectMany(stage => stage).ToArray() });
                currentLevel = end;
            }
            return rows;
        }
        var first = 0;
        for (var index = 0; index < grouped.Count; index++)
        {
            var step = grouped[index];
            if (index + 1 < grouped.Count && !unlocks.Any(xp => xp > step.StartXp && xp <= step.EndXp))
                continue;
            var end = Math.Min(targetLevel, levelAt(step.EndXp));
            for (var row = first; row <= index; row++)
                rows.Add(new(row == first ? LevelRouteRange(currentLevel, end) : null, grouped[row].Method, grouped[row].Actions));
            first = index + 1;
            currentLevel = end;
        }
        return rows;
    }

    internal static string? RequiredMaterialsTooltip(bool showCalculationModel, bool usesAverageGatheringYields, bool farmsHerbs = false) =>
        showCalculationModel ? CalculationModelTooltip : null;

    internal static ProductionChainNode[] ConsolidateLevelMaterials(IEnumerable<ProductionChainNode> materials) =>
        materials.GroupBy(node => (node.Kind, node.Id)).Select(group =>
        {
            var first = group.First();
            if (group.Count() == 1)
                return first;
            var routes = group.Where(node => node.CraftsRequired > 0 || node.Gathering is not null ||
                    node.ShopPurchase is not null || node.Ingredients is { Count: > 0 })
                .GroupBy(node => (node.RecipeId, node.Gathering?.ActivityId, node.ShopPurchase?.PurchaseId)).ToArray();
            var multipleRoutes = routes.Length > 1;
            var summary = routes.Length == 1 ? routes[0].First() : first;
            return summary with
            {
                AvailableStock = first.AvailableStock,
                RequiredQuantity = Sum(group.Select(node => node.RequiredQuantity)),
                InventoryUsed = Sum(group.Select(node => node.InventoryUsed)),
                ShortageQuantity = Sum(group.Select(node => node.ShortageQuantity)),
                ProjectedSurplusUsed = group.Sum(node => node.ProjectedSurplusUsed),
                CraftsRequired = multipleRoutes ? null : group.Sum(node => node.CraftsRequired ?? 0),
                RecipeId = multipleRoutes ? null : summary.RecipeId,
                Gathering = multipleRoutes ? null : summary.Gathering,
                ShopPurchase = multipleRoutes ? null : summary.ShopPurchase,
                MiningLogs = first.MiningLogs is { } logs
                    ? logs with { Required = group.Sum(node => node.MiningLogs?.Required ?? 0) }
                    : null,
                Prerequisites = group.SelectMany(node => node.Prerequisites).Distinct().ToArray(),
                DataGaps = group.SelectMany(node => node.DataGaps).Distinct().ToArray(),
                IsLocked = group.Any(node => node.IsLocked),
                IsAcquisitionBlocked = group.Any(node => node.IsAcquisitionBlocked),
                Ingredients = multipleRoutes ? routes.Select(route => ConsolidateLevelMaterials(route)[0]).ToArray()
                    : ConsolidateLevelMaterials(group.SelectMany(node => node.Ingredients ?? []))
            };
        }).ToArray();

    internal static ProductionChainNode[] TotalLevelMaterialTree(IReadOnlyList<LevelRouteRow> route) =>
        TotalLevelMaterials(route.SelectMany(stage => stage.Materials));

    internal static ProductionChainNode[] TotalLevelMaterials(IEnumerable<ProductionChainNode> materials) =>
        materials.GroupBy(node => (node.Kind, node.Id)).Select(group =>
        {
            var rows = group.ToArray();
            var sources = rows.SelectMany(AcquisitionSteps).GroupBy(node => (node.RecipeId, node.Gathering?.ActivityId,
                node.ShopPurchase?.PurchaseId, node.PassiveAcquisitionSource, node.UntimedAcquisitionSource, node.SelectedRoute?.Key))
                .Select(source => source.ToArray()).ToArray();
            var multipleSources = sources.Length > 1;
            var merged = MergeTotalMaterial(rows, multipleSources ? [] : sources.SingleOrDefault() ?? []);
            return merged with
            {
                Ingredients = multipleSources ? sources.Select(ChecklistAcquisition).ToArray() : merged.Ingredients
            };
        }).ToArray();

    private static ProductionChainNode ChecklistAcquisition(ProductionChainNode[] source)
    {
        // Same-product children are acquisition steps. Stock is shown on the parent.
        var required = Sum(source.Select(node => node.ShortageQuantity));
        return MergeTotalMaterial(source, source) with
        {
            RequiredQuantity = required, ShortageQuantity = required,
            AvailableStock = 0, InventoryUsed = 0, ProjectedSurplusUsed = 0
        };
    }

    private static ProductionChainNode MergeTotalMaterial(ProductionChainNode[] rows, ProductionChainNode[] acquisition)
    {
        var first = rows[0];
        var source = acquisition.FirstOrDefault();
        var owned = Sum(rows.Select(node => node.InventoryUsed));
        var required = Sum(rows.Select(node => node.RequiredQuantity - node.ProjectedSurplusUsed));
        return first with
        {
            RequiredQuantity = required,
            AvailableStock = owned,
            InventoryUsed = owned,
            ProjectedSurplusUsed = 0,
            ShortageQuantity = OwnedMaterialShortage(owned, required),
            UnresolvedQuantity = Sum(rows.Select(node => node.UnresolvedQuantity)),
            RecipeId = source?.RecipeId,
            CraftsRequired = source is null ? null : acquisition.Sum(node => node.CraftsRequired ?? 0),
            Gathering = source?.Gathering,
            PassiveAcquisitionSource = source?.PassiveAcquisitionSource,
            UntimedAcquisitionSource = source?.UntimedAcquisitionSource,
            SelectedRoute = source?.SelectedRoute,
            ShopPurchase = source?.ShopPurchase is { } shop ? shop with
            {
                Batches = acquisition.All(node => node.ShopPurchase?.Batches is not null)
                    ? acquisition.Sum(node => node.ShopPurchase?.Batches) : null,
                GoldCost = acquisition.Sum(node => node.ShopPurchase?.GoldCost)
            } : null,
            Brewing = source?.Brewing is { } brewing ? brewing with
            {
                Batches = acquisition.All(node => node.Brewing?.Batches is not null)
                    ? acquisition.Sum(node => node.Brewing?.Batches) : null
            } : null,
            UpgradeBatches = source?.UpgradeBatches is not null ? acquisition.Sum(node => node.UpgradeBatches) : null,
            MiningLogs = first.MiningLogs is { } logs
                ? logs with { Required = rows.Sum(node => node.MiningLogs?.Required ?? 0) } : null,
            Ingredients = TotalLevelMaterials(acquisition.SelectMany(node => node.Ingredients ?? [])),
            Prerequisites = rows.SelectMany(node => node.Prerequisites).Distinct().ToArray(),
            DataGaps = rows.SelectMany(node => node.DataGaps).Distinct().ToArray(),
            IsLocked = rows.Any(node => node.IsLocked),
            IsAcquisitionBlocked = rows.Any(node => node.IsAcquisitionBlocked)
        };
    }

    private static IEnumerable<ProductionChainNode> AcquisitionSteps(ProductionChainNode material)
    {
        // Mixed acquisitions already account for opening stock on the parent and carry actual costs on their steps.
        if (material is { RecipeId: null, Gathering: null, Ingredients: { Count: > 0 } children } &&
            string.IsNullOrEmpty(material.ShopPurchase?.PurchaseId) &&
            children.All(child => child.Kind == material.Kind && child.Id == material.Id))
            return children.SelectMany(AcquisitionSteps);
        return material.ShortageQuantity != 0 || material.Ingredients is { Count: > 0 } ? [material] : [];
    }

    private static decimal? Sum(IEnumerable<decimal?> quantities)
    {
        var total = 0m;
        foreach (var quantity in quantities)
        {
            if (quantity is null)
                return null;
            total += quantity.Value;
        }
        return total;
    }

    internal static bool UsesAverageGatheringYields(ProductionChainNode node) =>
        node.HasConfidenceFallback && node.Gathering?.CyclesRequired > 0 ||
        node.Ingredients?.Any(UsesAverageGatheringYields) == true;

    internal static bool IncludesHerbFarming(ProductionChainNode node) =>
        node.FarmingHerbs is not null || node.Ingredients?.Any(IncludesHerbFarming) == true;

    internal const string ThievingLethalWarning = "Warning: Failed attempts can deal lethal damage.";
    internal static bool HasThievingLethalRisk(ProductionChainNode node) =>
        node.Gathering?.ThievingLethalRisk == true || node.Ingredients?.Any(HasThievingLethalRisk) == true;

    internal static bool ShowThievingPreparation(ProductionChainNode node) =>
        node.Gathering?.Identity?.SkillId == "MelvorBase:Thieving" && node.PreparationDuration is { Ticks: > 0 };

    internal const string SurvivalDisclaimer = "Food and survival are not estimated.";
    internal const string ThievingDamageGap = "Failed attempts can deal damage. " + SurvivalDisclaimer;

    internal static IEnumerable<ProductionDataGap> VisibleDataGaps(IEnumerable<ProductionDataGap> gaps) =>
        WithoutThievingDamage(gaps).Where(gap => gap.Reason is not (
            "Fishing time is approximate." or
            "Fishing time is approximate for this target and bait supply." or
            "Some Fishing routes could not be separated reliably within the calculation limit." or
            "The consumable comparison was limited by the calculation budget." or
            "The material budget uses a conservative bound for finite consumable coverage."));

    internal static IEnumerable<ProductionDataGap> WithoutThievingDamage(IEnumerable<ProductionDataGap> gaps) =>
        gaps.Where(gap => gap.Reason != ThievingDamageGap && gap.Reason != "Failed attempts can deal damage. Survival is not estimated.");

    internal static string? UpgradePreparationTooltip(bool locked, string? exclusion, string? modifierNote) =>
        TooltipParagraphs(locked ? LockedPlanAssumption : null, exclusion, modifierNote);

    internal static string? TooltipParagraphs(params string?[] paragraphs)
    {
        var notes = paragraphs.OfType<string>().ToArray();
        return notes.Length == 0 ? null : string.Join("\n\n", notes);
    }

    internal static int ThievingSessionTargetIndex(IReadOnlyList<string> eligible, string? remembered, string? active)
    {
        for (var index = 0; index < eligible.Count; index++)
            if (eligible[index] == remembered)
                return index;
        for (var index = 0; index < eligible.Count; index++)
            if (eligible[index] == active)
                return index;
        return eligible.Count == 0 ? -1 : 0;
    }

    internal static string WrapTooltip(string text, Func<string, bool> fits)
    {
        var wrapped = new List<string>();
        foreach (var line in text.Split('\n'))
        {
            var current = "";
            foreach (var word in line.Split(' '))
            {
                var candidate = current.Length == 0 ? word : $"{current} {word}";
                if (current.Length > 0 && !fits(candidate))
                {
                    wrapped.Add(current);
                    current = word;
                }
                else
                    current = candidate;
            }
            wrapped.Add(current);
        }
        return string.Join("\n", wrapped);
    }

    internal sealed record TimingSummary(TimeSpan? Preparation, TimeSpan? Total, bool Partial, string? ExclusionNote)
    {
        public string TotalHeading => Partial ? "Known total" : "Total";
        public string? TotalTooltip => Preparation is not null || Total is not null ? ExclusionNote : null;
    }

    internal static TimingSummary SummarizeTimings(ProductionChainNode root)
    {
        var hasPassive = root.PassiveAcquisitionSource is not null;
        var hasShop = root.ShopPurchase is not null;
        var hasMiningSupplies = false;
        var hasLockpickSupplies = false;
        var hasUntimedSource = false;
        var hasGoldFundingShortage = root.IsGoldFundingShortage;
        var requiresPlanting = false;
        var excludesSeedAcquisition = false;
        var excludesCompostAcquisition = false;
        var excludesOtherAcquisition = false;
        var excludesUnlocks = root.UnlockTimingExclusion is not null;
        decimal? ticks = null;
        foreach (var ingredient in root.Ingredients ?? [])
            Visit(ingredient);

        var excludedSources = new List<string>();
        if (hasPassive)
            excludedSources.Add("passive Farming and Ranching");
        if (hasShop)
            excludedSources.Add("manual shop transactions");
        if (hasMiningSupplies)
            excludedSources.Add("obtaining and equipping additional sightings logs");
        if (hasLockpickSupplies)
            excludedSources.Add("obtaining and equipping additional lockpicks");
        var exclusions = new List<string>();
        if (root.Gathering?.HuntingPreparationPartial == true && excludedSources.Count == 0 && !hasGoldFundingShortage)
            exclusions.Add("untimed acquisition");
        if (excludedSources.Count > 0 || root.PreparationDuration is null || root.ShopPurchase is not null)
        {
            if (excludedSources.Count > 0)
                exclusions.Add($"untimed acquisition, including {string.Join(" and ", excludedSources)}");
            else if ((!excludesSeedAcquisition && !excludesCompostAcquisition || excludesOtherAcquisition) &&
                !exclusions.Contains("untimed acquisition"))
                exclusions.Add("untimed acquisition");
        }
        if (excludesSeedAcquisition)
            exclusions.Add("time to obtain missing seeds");
        if (excludesCompostAcquisition)
            exclusions.Add("time to obtain missing compost");
        if (excludesUnlocks)
            exclusions.Add("time to meet unlock requirements");
        if (hasGoldFundingShortage)
            exclusions.Add("time to acquire the missing GP");
        if (root.ScheduledPreparation is not null && IncludesHerbFarming(root))
            exclusions.Add(requiresPlanting ? "manual planting and harvesting" : "manual harvesting");
        var excluded = string.Join(" and ", exclusions);
        if (root.Gathering is { HasHuntingPreparation: true } hunting)
            return new(root.PreparationDuration, root.TotalDuration, hunting.HuntingPreparationPartial,
                hunting.HuntingPreparationPartial ? $"Known times exclude {excluded}." : null);

        if (root.PreparationDuration is { } preparation && (root.ShopPurchase is null || hasGoldFundingShortage) &&
            (!hasGoldFundingShortage || root.TotalDuration is not null))
            return new TimingSummary(preparation, root.TotalDuration, Partial: hasGoldFundingShortage,
                exclusions.Count > 0 ? $"{(hasGoldFundingShortage ? "Known times" : "Times")} exclude {excluded}." : null);

        if (ticks is null && hasUntimedSource && root.ProductionDuration is { } knownProduction)
            return new TimingSummary(null, knownProduction, Partial: true,
                $"Known times exclude {excluded}.");
        if ((root.ScheduledPreparation?.Ticks ?? ticks) is not { } knownTicks || knownTicks > long.MaxValue)
            return new TimingSummary(null, null, Partial: false,
                $"Preparation time is unavailable. Production excludes {excluded}.");

        var knownPreparation = root.ScheduledPreparation ?? TimeSpan.FromTicks((long)knownTicks);
        var knownTotal = knownPreparation.Ticks + (decimal?)root.ProductionDuration?.Ticks;
        return new TimingSummary(knownPreparation,
            knownTotal is { } total && total <= long.MaxValue ? TimeSpan.FromTicks((long)total) : null,
            Partial: true, $"Known times exclude {excluded}.");

        void Visit(ProductionChainNode node, bool withinFarm = false)
        {
            hasPassive |= node.PassiveAcquisitionSource is not null;
            hasShop |= node.ShopPurchase is not null;
            hasMiningSupplies |= node.MiningLogs?.RequiresManualReplenishment == true;
            hasLockpickSupplies |= node.Lockpicks?.RequiresManualReplenishment == true;
            hasUntimedSource |= node.UntimedAcquisitionSource is not null;
            hasGoldFundingShortage |= node.IsGoldFundingShortage;
            excludesUnlocks |= node.UnlockTimingExclusion is not null;
            // Stock-only rows have zero duration but do not establish a known preparation step.
            if ((node.RecipeId is not null || node.Gathering is not null) && node.ProductionDuration is { } duration)
                ticks = ticks.GetValueOrDefault() + duration.Ticks;
            if (node.FarmingHerbs is not null)
            {
                ticks ??= 0;
                requiresPlanting |= node.FarmingHerbs.NewPlantings > 0;
                foreach (var supply in node.Ingredients ?? [])
                    if (supply.TotalDuration is null)
                    {
                        if (supply.UntimedAcquisitionSource == "Farming compost bins")
                            excludesCompostAcquisition = true;
                        else
                            excludesSeedAcquisition = true;
                    }
            }
            else if (!withinFarm && node.TotalDuration is null && node.Ingredients is not { Count: > 0 })
                excludesOtherAcquisition = true;
            foreach (var child in node.Ingredients ?? [])
                Visit(child, withinFarm || node.FarmingHerbs is not null);
        }


    }

    internal static IReadOnlyList<RecipeRequirement> ChestAccessRequirements(
        IReadOnlyList<RecipeRequirement> requirements, string keyId, string keyName)
    {
        var displayed = new List<RecipeRequirement>();
        for (var start = 0; start < requirements.Count;)
        {
            var end = start + 1;
            while (end < requirements.Count && requirements[end].ContinuesClause)
                end++;
            if (end - start == 2 &&
                (Matches(requirements[start], "MelvorBase:Lockpick") && Matches(requirements[start + 1], keyId) ||
                 Matches(requirements[start], keyId) && Matches(requirements[start + 1], "MelvorBase:Lockpick")))
                displayed.Add(new($"Requires an equipped Lockpick or {keyName}.", false, false));
            else
                for (var index = start; index < end; index++)
                    displayed.Add(requirements[index]);
            start = end;
        }
        return displayed;

        static bool Matches(RecipeRequirement requirement, string id) => !requirement.IsMet &&
            requirement.ConditionIdentity is { EntityId: "MelvorBase:Thieving", Value: 1 } identity &&
            identity.Type.EndsWith(".ToolbeltItemEquippedCondition", StringComparison.Ordinal) && identity.TargetId == id;
    }

    internal static (string Percent, string? Equivalent) DropOddsParts(decimal chance)
    {
        var percent = chance * 100;
        var rounded = Math.Round(percent, 4, MidpointRounding.AwayFromZero);
        var display = chance > 0 && rounded == 0 ? $"{percent:0.####E+0}" : $"{rounded:0.####}";
        return ($"{display}%", chance > 0 ? $"about 1 in {1 / chance:N0}" : null);
    }

    internal static IEnumerable<string> ThievingStageOddsLines(ThievingStageOdds odds, Func<decimal, string> format)
    {
        if (odds.PerAttempt == odds.PerSuccessfulStage)
        {
            yield return $"Per successful stage action and per attempt · {format(odds.PerSuccessfulStage)}";
            yield break;
        }
        yield return $"Per successful stage action · {format(odds.PerSuccessfulStage)}";
        if (odds.PerAttempt is { } attempt)
            yield return $"Per attempt · {format(attempt)}";
    }

    internal const string? AgilityTechniqueCompletionTooltip = null;

    internal static string AgilityTrapSuccessCap(double cap) => $"Trap success chance is capped at {cap:0.##%}.";

    internal static IEnumerable<RecipeRequirement> ConsolidatePrerequisites(IReadOnlyList<RecipeRequirement> requirements)
    {
        var clauses = ReadClauses().ToArray();
        var highest = clauses.Where(clause => clause.Count == 1).Select(clause => clause[0]).Where(IsMinimum)
            .GroupBy(LevelScope).ToDictionary(group => group.Key, group => group.Max(row => row.ConjunctiveMinimumLevel));
        var seen = new List<HashSet<RecipeConditionIdentity>>();

        foreach (var clause in clauses)
        {
            if (clause.All(row => !row.IsMet && row.ConditionIdentity is not null))
            {
                var identities = clause.Select(row => row.ConditionIdentity!).ToHashSet();
                if (seen.Any(previous => previous.SetEquals(identities)))
                    continue;
                seen.Add(identities);
            }

            var first = clause[0];
            if (clause.Count == 1 && IsMinimum(first))
            {
                var scope = LevelScope(first);
                if (!highest.TryGetValue(scope, out var level) || level != first.ConjunctiveMinimumLevel)
                    continue;
                highest.Remove(scope);
            }
            yield return first.ContinuesClause ? first with { StartsClause = true } : first;
            for (var index = 1; index < clause.Count; index++)
                yield return clause[index];
        }

        static bool IsMinimum(RecipeRequirement requirement) =>
            !requirement.IsMet && requirement.SkillId is not null && requirement.ConjunctiveMinimumLevel.HasValue;

        static (string? Skill, string? Component) LevelScope(RecipeRequirement row) =>
            (row.SkillId, row.ConditionIdentity?.ComponentId);

        IEnumerable<IReadOnlyList<RecipeRequirement>> ReadClauses()
        {
            for (var start = 0; start < requirements.Count;)
            {
                var clause = new List<RecipeRequirement> { requirements[start++] };
                while (start < requirements.Count && requirements[start].ContinuesClause)
                    clause.Add(requirements[start++]);
                yield return clause;
            }
        }
    }

    internal static string CutTreeTitle(string name) => "Cut " + (name.EndsWith("Bush", StringComparison.OrdinalIgnoreCase)
        ? name + "es" : name.EndsWith("Tree", StringComparison.OrdinalIgnoreCase) ||
            name.EndsWith("Shrub", StringComparison.OrdinalIgnoreCase) ? name + "s" : name);

    internal static string BreakRockTitle(string name) => "Break " + (name.EndsWith(" Vein", StringComparison.OrdinalIgnoreCase)
        ? name + "s" : name.EndsWith(" Ore", StringComparison.OrdinalIgnoreCase) ? name + " Veins" : name + " Rocks");

    internal static string FishingTitle(string location) => $"Catch Fish in {location}";
    internal static string HuntingTitle(string location) => $"Trap Animals in {location}";
    internal static string CreateTitle(string name, bool countOutput) => $"{(countOutput ? "Produce" : "Create")} {name}";

    internal static string CategoryTitle(string? category, string? subcategory, string fallback) =>
        string.IsNullOrWhiteSpace(subcategory) ? category ?? fallback :
        string.IsNullOrWhiteSpace(category) || subcategory.StartsWith(category + " ", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(category, subcategory, StringComparison.OrdinalIgnoreCase)
            ? subcategory : $"{category} {subcategory}";

    internal static string BrewTitle(string name, int? potency, bool potionGroup = false) =>
        $"Brew {name}{(potionGroup && name.EndsWith(" Potion", StringComparison.OrdinalIgnoreCase) ? "s" : "")}" +
        (potency is > 0 ? $" (P{potency})" : "");

    internal static string AgilityTicketTooltip(AgilityTicketBudget? budget) =>
        "Each new entry requires its full cost,\neven with preservation." +
        (budget is not { Required: not null } ? "\n\nA 95% supply estimate is unavailable\nfor this route." : "");

    internal static string? AgilityCompletionTooltip(bool excludesEntrySupplies, bool locked)
    {
        var statements = new List<string>();
        if (excludesEntrySupplies)
            statements.Add("Estimated time excludes obtaining entry supplies.");
        if (locked)
            statements.Add("This plan assumes you meet the requirements above.");
        return statements.Count > 0 ? string.Join("\n\n", statements) : null;
    }

    internal static string HuntingAnimalHeading(string animal, string? location) =>
        string.IsNullOrWhiteSpace(location) ? animal : $"{animal} - {location}";

    internal static string? HuntingCompletionTooltip(bool hasEstimate) =>
        null;

    internal static string RemainingBurns(long quantity) => $"Remaining {quantity:N0} {(quantity == 1 ? "burn" : "burns")}";

    internal static string BrewingBatches(long? batches) => $"Est. batches {batches?.ToString("N0") ?? "Unavailable"}";

    internal static string Duration(TimeSpan? duration)
    {
        if (duration is not { } time || time < TimeSpan.Zero)
            return "Unavailable";

        var wholeSeconds = Math.DivRem(time.Ticks, TimeSpan.TicksPerSecond, out var ticks);
        if (ticks > 0)
            wholeSeconds++;

        var days = wholeSeconds / 86_400;
        var hours = wholeSeconds / 3_600 % 24;
        var minutes = wholeSeconds / 60 % 60;
        var seconds = wholeSeconds % 60;
        if (days > 0)
            return $"{days}d {hours}h {minutes}m {seconds}s";
        if (hours > 0)
            return $"{hours}h {minutes}m {seconds}s";
        return minutes > 0 ? $"{minutes}m {seconds}s" : $"{seconds}s";
    }

    internal static string Shop(ShopPurchaseEstimate purchase)
    {
        if (purchase.IsCombined)
            return purchase.GoldCost is > 0 ? $"Shop · {purchase.GoldCost:N0} GP + other steps" : "Shop + other steps";
        if (purchase.GoldCost is > 0)
            return $"Shop · {purchase.GoldCost:N0} GP";
        var hasSection = !string.IsNullOrWhiteSpace(purchase.Section);
        if (!purchase.IsPack)
            return hasSection ? $"Shop  ·  {purchase.Section}" : "Shop";

        var count = purchase.Batches is { } batches
            ? $"{batches:N0} {(batches == 1 ? "purchase" : "purchases")}" : "Unavailable";
        return $"Shop  ·  {count}  ·  {purchase.Name}" + (hasSection ? $" ({purchase.Section})" : "");
    }

    internal static string Gathering(GatheringSourceIdentity source, string materialName,
        HuntingAcquisitionSetup? hunting = null, Func<string, string?>? itemName = null)
    {
        var label = string.Equals(materialName, source.ActivityName, StringComparison.OrdinalIgnoreCase)
            ? source.SkillName : $"{source.SkillName}  ·  {source.ActivityName}";
        if (hunting is null) return label;
        var trap = hunting.Trapless ? "Trapless" : hunting.TrapId is { } id ? itemName?.Invoke(id) : null;
        var bait = hunting.BaitId is { } baitId ? itemName?.Invoke(baitId) : null;
        return string.Join("  ·  ", new[] { label, trap, bait }.OfType<string>());
    }
}
