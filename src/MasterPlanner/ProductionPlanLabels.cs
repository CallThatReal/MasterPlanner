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
    internal static string MaterialQuantityHeading(bool estimated) => estimated ? "Stock / Est. required" : "Stock / Required";
    internal const string OwnedMaterialHeading = "Owned / Est. required";
    internal const string BankedMaterialsExcluded = "Banked materials excluded from this plan.";
    internal const string CookingLevelTimingTooltip = "Cooks shown in the route are successful cooks. Production time includes failed attempts.";
    internal static decimal? OwnedMaterialShortage(decimal? owned, decimal? required) =>
        owned is { } stock && required is { } amount ? Math.Max(0, amount - stock) : null;
    internal static string LevelRouteHeading(int count) => $"Recommended Route · {count:N0} {(count == 1 ? "step" : "steps")}";

    internal const string LockedPlanAssumption = "This plan assumes you meet the listed requirements.";
    internal const string WoodcuttingGoldTooltip = "Approximate time using current bonuses and Overgrowth.\n\n" +
        "Rewards vary, and the objective can finish before the last cut.";
    internal const string WoodcuttingLevelTooltip =
        "Recommended routes account for trees and bushes unlocked as you level up, where possible.";

    private const string CalculationModelTooltip = "Estimates account for your current bonuses.\n\n" +
        "Expected: Targets 95% completion confidence.\n" +
        "Conservative: Targets 99% completion confidence.\n" +
        "No Preservation: Assumes no ingredients are preserved.\n" +
        "No Preservation or Doubling: Targets 99% material confidence without either bonus.";

    internal static double FractionalLevel(int level, double xp, double lower, double upper) => upper > lower
        ? level + Math.Clamp((xp - lower) / (upper - lower), 0, 1) : level;

    internal static double BankedProgressFraction(double current, double target, double? banked) =>
        banked is { } xp && target > current ? Math.Clamp((xp - current) / (target - current), 0, 1) : 0;

    internal sealed record LevelRouteRow(string? Range, string Method, double Actions);
    internal static IReadOnlyList<LevelRouteRow> LevelRouteRows(
        IReadOnlyList<(string Id, string Method, double Actions, double StartXp, double EndXp)> steps, IReadOnlyList<double> unlocks,
        Func<double, int> levelAt, int currentLevel, int targetLevel)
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
        var first = 0;
        for (var index = 0; index < grouped.Count; index++)
        {
            var step = grouped[index];
            if (index + 1 < grouped.Count && !unlocks.Any(xp => xp > step.StartXp && xp <= step.EndXp))
                continue;
            var end = Math.Min(targetLevel, levelAt(step.EndXp));
            for (var row = first; row <= index; row++)
                rows.Add(new(row == first ? $"{currentLevel} → {end}" : null, grouped[row].Method, grouped[row].Actions));
            first = index + 1;
            currentLevel = end;
        }
        return rows;
    }

    internal static IReadOnlyList<ProductionChainNode> ConsolidateLevelMaterials(IReadOnlyList<ProductionChainNode> materials)
    {
        var result = new List<ProductionChainNode>();
        foreach (var group in materials.GroupBy(node => (node.Kind, node.Id)))
        {
            var rows = group.ToArray();
            if (rows.Length == 1)
            {
                result.Add(WithChildren(rows[0]));
                continue;
            }
            var used = Sum(rows.Select(node => node.InventoryUsed));
            var surplus = rows.Sum(node => node.ProjectedSurplusUsed);
            var last = rows[^1];
            var remaining = last.AvailableStock - last.InventoryUsed - last.ProjectedSurplusUsed;
            var available = remaining is { } left ? used + surplus + Math.Max(0, left) : null;
            var acquired = rows.Where(node => node.ShortageQuantity != 0).ToArray();
            var branches = new List<List<ProductionChainNode>>();
            foreach (var node in acquired)
            {
                var match = branches.FirstOrDefault(branch => SameMethod(branch[0], node));
                if (match is null)
                    branches.Add([node]);
                else
                    match.Add(node);
            }
            var basis = branches.Count switch
            {
                0 => WithChildren(rows[0]),
                1 => MergeBranch(branches[0]),
                _ => new(group.Key.Kind, group.Key.Id, null, null, 0, null, null, null, null, null, null, null, null,
                    branches.Select(branch => MergeBranch(branch) with
                    { RequiredQuantity = Sum(branch.Select(node => node.ShortageQuantity)) }).ToArray(), [])
            };

            result.Add(basis with
            {
                RequiredQuantity = Sum(rows.Select(node => node.RequiredQuantity)),
                InventoryUsed = used,
                ProjectedSurplusUsed = surplus,
                ShortageQuantity = Sum(rows.Select(node => node.ShortageQuantity)),
                UnresolvedQuantity = Sum(rows.Select(node => node.UnresolvedQuantity)),
                AvailableStock = available,
                DataGaps = rows.SelectMany(node => node.DataGaps).Distinct().ToArray()
            });
        }
        return result;

        static ProductionChainNode WithChildren(ProductionChainNode node) => node.Ingredients is { Count: > 0 } children
            ? node with { Ingredients = ConsolidateLevelMaterials(children) } : node;

        static bool SameMethod(ProductionChainNode a, ProductionChainNode b) =>
            a.IsLocked == b.IsLocked && a.IsAcquisitionBlocked == b.IsAcquisitionBlocked && a.UsesBaseStats == b.UsesBaseStats &&
            a.HasConfidenceFallback == b.HasConfidenceFallback &&
            a.HasProductionConfidenceFallback == b.HasProductionConfidenceFallback &&
            a.Prerequisites.SequenceEqual(b.Prerequisites) && a.DataGaps.SequenceEqual(b.DataGaps) &&
            a.ShopPurchase is null && b.ShopPurchase is null && a.Brewing is null && b.Brewing is null &&
            a.MiningLogs is null && b.MiningLogs is null && a.Lockpicks is null && b.Lockpicks is null &&
            a.SelectedRoute is null && b.SelectedRoute is null && a.UpgradeBatches is null && b.UpgradeBatches is null &&
            a.PassiveAcquisitionSource == b.PassiveAcquisitionSource && a.UntimedAcquisitionSource == b.UntimedAcquisitionSource &&
            (a.Gathering is { } gathering && b.Gathering is { } other &&
                (gathering with { CyclesRequired = null }) == (other with { CyclesRequired = null }) &&
                a.Ingredients is { Count: 0 } && b.Ingredients is { Count: 0 } ||
             a.Gathering is null && b.Gathering is null && a.RecipeId is not null && a.RecipeId == b.RecipeId &&
                a.Ingredients is not null && b.Ingredients is not null &&
                a.Ingredients.Select(Key).ToHashSet().SetEquals(b.Ingredients.Select(Key)));

        static (ProductionMaterialKind, string) Key(ProductionChainNode node) => (node.Kind, node.Id);

        static ProductionChainNode MergeBranch(List<ProductionChainNode> branch)
        {
            var first = branch[0];
            return branch.Count == 1 ? WithChildren(first) : first with
            {
                CraftsRequired = SumLong(branch.Select(node => node.CraftsRequired)),
                Gathering = first.Gathering is { } gathering ? gathering with
                { CyclesRequired = SumLong(branch.Select(node => node.Gathering!.CyclesRequired)) } : null,
                Ingredients = ConsolidateLevelMaterials(branch.SelectMany(node => node.Ingredients!).ToArray())
            };
        }
    }

    internal static Dictionary<(ProductionMaterialKind, string), decimal?> CombinedLevelMaterialDemand(
        IReadOnlyList<ProductionChainNode> materials)
    {
        var result = new Dictionary<(ProductionMaterialKind, string), decimal?>();
        Visit(materials);
        return result;
        void Visit(IReadOnlyList<ProductionChainNode> nodes)
        {
            foreach (var node in nodes)
            {
                var key = (node.Kind, node.Id);
                result[key] = result.GetValueOrDefault(key, 0) + node.RequiredQuantity;
                if (node.Ingredients is { Count: > 0 } children)
                    Visit(children);
            }
        }
    }

    private static decimal? Sum(IEnumerable<decimal?> values)
    {
        decimal? total = 0;
        foreach (var value in values)
            total += value;
        return total;
    }

    private static long? SumLong(IEnumerable<long?> values)
    {
        long? total = 0;
        foreach (var value in values)
            total += value;
        return total;
    }

    internal static string? RequiredMaterialsTooltip(bool showCalculationModel, string? unavailablePreparation, bool usesAverageGatheringYields,
        bool productionBudgetFallback = false) =>
        TooltipParagraphs(showCalculationModel ? CalculationModelTooltip : null, unavailablePreparation,
            showCalculationModel && usesAverageGatheringYields ? "Gathering estimates use average yields." : null,
            showCalculationModel && productionBudgetFallback ? "The selected confidence target is not verified for all production materials." : null);

    internal static bool UsesProductionBudgetFallback(ProductionChainNode node) =>
        node.HasProductionConfidenceFallback || node.Ingredients?.Any(UsesProductionBudgetFallback) == true;

    internal static bool UsesAverageGatheringYields(ProductionChainNode node) =>
        node.HasConfidenceFallback && node.Gathering?.CyclesRequired > 0 ||
        node.Ingredients?.Any(UsesAverageGatheringYields) == true;

    internal static string? UpgradePreparationTooltip(bool locked, string? exclusion, string? modifierNote) =>
        TooltipParagraphs(locked ? LockedPlanAssumption : null, exclusion, modifierNote);

    internal static string? TooltipParagraphs(params string?[] paragraphs)
    {
        var notes = paragraphs.OfType<string>().ToArray();
        return notes.Length == 0 ? null : string.Join("\n\n", notes);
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
        var excluded = excludedSources.Count == 0 ? "untimed acquisition" :
            $"untimed acquisition, including {string.Join(" and ", excludedSources)}";

        if (root.PreparationDuration is { } preparation && root.ShopPurchase is null)
            return new TimingSummary(preparation, root.TotalDuration, Partial: false,
                excludedSources.Count > 0 ? $"Times exclude {excluded}." : null);

        if (ticks is null && hasUntimedSource && root.ProductionDuration is { } knownProduction)
            return new TimingSummary(null, knownProduction, Partial: true, $"Known times exclude {excluded}.");
        if (ticks is not { } knownTicks || knownTicks > long.MaxValue)
            return new TimingSummary(null, null, Partial: false, $"Preparation time is unavailable. Production excludes {excluded}.");

        var knownTotal = knownTicks + root.ProductionDuration?.Ticks;
        return new TimingSummary(TimeSpan.FromTicks((long)knownTicks),
            knownTotal is { } total && total <= long.MaxValue ? TimeSpan.FromTicks((long)total) : null,
            Partial: true, $"Known times exclude {excluded}.");

        void Visit(ProductionChainNode node)
        {
            hasPassive |= node.PassiveAcquisitionSource is not null;
            hasShop |= node.ShopPurchase is not null;
            hasMiningSupplies |= node.MiningLogs?.RequiresManualReplenishment == true;
            hasLockpickSupplies |= node.Lockpicks?.RequiresManualReplenishment == true;
            hasUntimedSource |= node.UntimedAcquisitionSource is not null;
            // Stock-only rows have zero duration but do not establish a known preparation step.
            if ((node.RecipeId is not null || node.Gathering is not null) && node.ProductionDuration is { } duration)
                ticks = ticks.GetValueOrDefault() + duration.Ticks;
            foreach (var child in node.Ingredients ?? [])
                Visit(child);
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

    internal const string AgilityTechniqueCompletionTooltip = "Recommendations update as your Agility and technique levels increase." +
        "\n\nThe recommended route is an estimate and may not be the fastest possible route.";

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

    internal static string? AgilityCompletionTooltip(double? paidEntries, bool excludesEntrySupplies, bool locked)
    {
        var statements = new List<string>();
        if (paidEntries is { } entries)
            statements.Add($"Estimated paid entries: {Math.Ceiling(entries):N0}");
        if (excludesEntrySupplies)
            statements.Add("Estimated time excludes obtaining entry supplies.");
        if (locked)
            statements.Add("This plan assumes you meet the requirements above.");
        return statements.Count > 0 ? string.Join("\n\n", statements) : null;
    }

    internal static string HuntingAnimalHeading(string animal, string? location) =>
        string.IsNullOrWhiteSpace(location) ? animal : $"{animal} - {location}";

    internal static string? HuntingCompletionTooltip(bool usesBait, bool failureFree = false, bool hasEstimate = true,
        bool requiresBait = false)
    {
        var statements = new List<string>();
        if (failureFree)
            statements.Add("Only clean captures count.");
        if (requiresBait)
            statements.Add("Only captures using bait count.");
        if (hasEstimate)
            statements.Add("Includes journal bonuses gained while hunting.");
        if (usesBait)
            statements.Add("Bait preservation is not included.");
        return statements.Count > 0 ? string.Join("\n\n", statements) : null;
    }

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

    internal static string Gathering(GatheringSourceIdentity source, string materialName) =>
        string.Equals(materialName, source.ActivityName, StringComparison.OrdinalIgnoreCase)
            ? source.SkillName : $"{source.SkillName}  ·  {source.ActivityName}";
}
