// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace MasterPlanner.Core;

public sealed record RecipeItemIngredient(string ItemId, int Quantity);

public sealed record RecipeCurrencyIngredient(string CurrencyId, long Quantity);

public sealed record RecipeProduct(string ItemId, int Quantity, double RawChance);

public sealed record RecipeConditionIdentity(string Type, string EntityId, string ComponentId,
    string? TargetId = null, string? DetailId = null, double? Value = null, int? Step = null, int? Task = null);

public sealed record RecipeRequirement(string Description, bool IsOr, bool IsMet, string? SkillId = null)
{
    private static readonly Regex InlineImage = new(@"\[img(?:[=\s][^\]]*)?\][^\[]+\[/img\]",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public bool HasInlineIcon => InlineImage.IsMatch(Description);

    // Set only for a native minimum level outside an OR clause.
    public int? ConjunctiveMinimumLevel { get; init; }
    public double? FishingUnlockXp { get; init; }
    public RecipeConditionIdentity? ConditionIdentity { get; init; }

    // A group's first row can have a native IsOr flag even though it has no preceding alternative.
    public bool StartsClause { get; init; }
    public bool ContinuesClause => IsOr && !StartsClause;
}

public sealed record RecipeRequirementGroup(bool AreMet, IReadOnlyList<RecipeRequirement> Conditions)
{
    public IReadOnlyList<RecipeRequirement>? UnmetConditions { get; init; }

    public IEnumerable<RecipeRequirement> GetUnmetConditions()
    {
        if (AreMet)
            yield break;
        if (UnmetConditions is { } captured)
        {
            foreach (var condition in captured)
                yield return condition;
            yield break;
        }

        // A native IsOr condition is an alternate to the preceding condition in the same group.
        for (var start = 0; start < Conditions.Count;)
        {
            var end = start + 1;
            var met = Conditions[start].IsMet;
            while (end < Conditions.Count && Conditions[end].ContinuesClause)
                met |= Conditions[end++].IsMet;
            if (!met)
                for (var index = start; index < end; index++)
                    yield return index == start && Conditions[index].ContinuesClause
                        ? Conditions[index] with { StartsClause = true } : Conditions[index];
            start = end;
        }
    }
}

public sealed record ArtisanRecipeSnapshot(
    string RecipeId,
    string DisplayName,
    IReadOnlyList<RecipeItemIngredient> ItemIngredients,
    IReadOnlyList<RecipeCurrencyIngredient> CurrencyIngredients,
    IReadOnlyList<RecipeProduct> Products,
    int RawBaseInterval,
    int ProductionSteps,
    RecipeRequirementGroup? Requirements,
    RecipeRequirementGroup? DisplayRequirements)
{
    public string? PassiveAcquisitionSource { get; init; }
    public string? SkillId { get; init; }
    public bool IsCookingRecipe { get; init; }
    public bool IsFiremakingEventAcquisition { get; init; }
    public HerbloreBrewingSnapshot? BaseBrewing { get; init; }
}
