// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;

namespace MasterPlanner.Core;

public readonly record struct RecipeEligibility(string? RecipeId, string? CategoryId, string? SubcategoryId,
    string? PotionGroupId = null, string? PotencyId = null, string? GoalCategoryId = null)
{
    public bool IsCategoryWide => RecipeId is null && (CategoryId is not null || SubcategoryId is not null);

    public bool Matches(string recipeId, string? categoryId, string? subcategoryId,
        string? potionGroupId = null, string? potencyId = null, IEnumerable<string>? goalCategoryIds = null) =>
        (RecipeId is null || RecipeId == recipeId) &&
        (CategoryId is null || CategoryId == categoryId) &&
        (SubcategoryId is null || SubcategoryId == subcategoryId) &&
        (PotionGroupId is null || PotionGroupId == potionGroupId) &&
        (PotencyId is null || PotencyId == potencyId) &&
        (GoalCategoryId is null || goalCategoryIds?.Contains(GoalCategoryId) == true);
}
