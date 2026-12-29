// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;

namespace MasterPlanner.Core;

public static partial class ProductionChainCalculator
{
    // Reserve the final input set. Only completed recipes guaranteed to retain
    // the potion after their final performed step receive the extra preservation.
    private static IReadOnlyList<ProductionMaterialEstimate>? CraftingPreservationMaterials(
        EffectiveArtisanRecipeStats ordinary, SmithingStepSupply supply, long quantity, long crafts,
        IReadOnlyList<ProductionMaterialEstimate>? materials, double? risk)
    {
        if (quantity <= 0 || crafts <= 0 || crafts > int.MaxValue || supply.MaterialPreservationBonus <= 0 ||
            ordinary.Steps is not (> 0 and var steps) || ordinary.RawPreservation is not (>= 0 and <= 1 and var basePreservation) ||
            ordinary.ItemCosts is null || materials is null)
            return null;
        var guaranteed = !supply.ConsumesOnRecipe || supply.Preservation == 1
            ? crafts : Math.Min(crafts, (quantity - 1) / steps);
        if (guaranteed <= 0)
            return null;
        var prefix = Math.Min(crafts - 1, guaranteed);
        var tail = crafts - 1 - prefix;
        var assistedPaid = 1 - Math.Min(1, basePreservation + supply.MaterialPreservationBonus);
        var ordinaryPaid = 1 - basePreservation;
        var sets = risk is { } confidenceRisk
            ? 1 + ProductionConfidenceBudget.Quantile((int)prefix, assistedPaid, 1 - confidenceRisk / 2) +
                ProductionConfidenceBudget.Quantile((int)tail, ordinaryPaid, 1 - confidenceRisk / 2)
            : 1 + prefix * assistedPaid + tail * ordinaryPaid;
        var finalPaid = guaranteed == crafts ? assistedPaid : ordinaryPaid;
        var consumedSets = risk.HasValue
            ? finalPaid == 0 && (tail == 0 || ordinaryPaid == 0) ? 0 : sets
            : sets - 1 + finalPaid;
        var costs = ordinary.ItemCosts.GroupBy(cost => cost.ItemId)
            .ToDictionary(group => group.Key, group => group.Sum(cost => (decimal)cost.Quantity));
        var adjusted = materials.Select(material => material.Kind == ProductionMaterialKind.Item &&
            material.RequiredQuantity is { } required && costs.TryGetValue(material.Id, out var cost) &&
            cost * (decimal)sets <= required
            ? material with { RequiredQuantity = cost * (decimal)sets, ConsumedQuantity = cost * (decimal)consumedSets }
            : material).ToArray();
        return adjusted.Where((material, index) => material.RequiredQuantity != materials[index].RequiredQuantity || material.ConsumedQuantity != materials[index].ConsumedQuantity).Any() ? adjusted : null;
    }
}
