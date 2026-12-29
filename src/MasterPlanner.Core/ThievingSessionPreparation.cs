// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace MasterPlanner.Core;

public static partial class ProductionChainCalculator
{
    internal static ProductionChainNode ThievingEquippedSupply(ThievingTraining.Supply supply, decimal used) =>
        new(ProductionMaterialKind.Item, supply.Id, used, used, 0, 0, 0, null, null, null, null, null, null, [], [])
        { AvailableStock = supply.Equipped, StartingStock = supply.Equipped, EquippedConsumable = true };

    internal static ProductionChainNode ThievingFoodSupply(string id, decimal required, decimal? available)
    {
        var used = available is { } stock ? Math.Min(required, stock) : (decimal?)null;
        var shortage = required - used;
        return new(ProductionMaterialKind.Item, id, required, used, 0, shortage, shortage,
            null, null, null, null, null, null, [], []) { AvailableStock = available, StartingStock = available };
    }

    public static (IReadOnlyList<ProductionChainNode> Materials, TimeSpan KnownTime, bool Partial) PrepareThievingSession(
        ProductionPlanRequest request, IReadOnlyList<ProductionChainNode> supplies, CancellationToken token)
    {
        var scenario = new Scenario(request, GetCatalog(request), conservative: false, cancellationToken: token);
        var nodes = new List<ProductionChainNode>(supplies.Count);
        foreach (var supply in supplies)
        {
            token.ThrowIfCancellationRequested();
            // Only the selected food is replenished in preparation. Tool charges come
            // from the captured loadout and are already allocated outside the bank ledger.
            nodes.Add(!supply.EquippedConsumable && supply.ShortageQuantity > 0
                ? scenario.Resolve(new(ProductionMaterialKind.Item, supply.Id), supply.RequiredQuantity,
                    confidenceRisk: .05).Node : supply);
        }
        var ticks = Math.Min(long.MaxValue, nodes.Sum(KnownPreparationTicks));
        return (nodes, TimeSpan.FromTicks((long)ticks),
            nodes.Any(node => node.ShortageQuantity > 0 && (HasUntimedPreparation(node) || node.UnresolvedQuantity > 0)));
    }
}
