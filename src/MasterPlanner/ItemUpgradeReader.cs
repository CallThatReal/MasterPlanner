// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.ItemUpgrading;
using MasterPlanner.GameIntegration;
using MasterPlanner.Core;

namespace MasterPlanner;

internal static class ItemUpgradeReader
{
    internal static IReadOnlyDictionary<string, ItemUpgrade> Read(Game game) =>
        (game.Data.GetDataRegistryOutput<ItemUpgrade>()?.GetAllObjects() ?? [])
        .Where(upgrade => upgrade.QuantityPerUpgrade > 0 &&
            !ArtisanRecipeReader.HasQuestRequirements(upgrade.Requirements, upgrade.DisplayRequirements))
        .GroupBy(upgrade => upgrade.UpgradedItem.Id, StringComparer.Ordinal)
        .Where(group => group.Count() == 1)
        .ToDictionary(group => group.Key, group => group.Single(), StringComparer.Ordinal);

    internal static ShopPurchaseSnapshot Snapshot(ItemUpgrade upgrade)
    {
        var requirements = ArtisanRecipeReader.ReadRequirements(upgrade.Requirements, upgrade.DisplayRequirements);
        // The registry defines one transaction. RootItems only index it under different bank items.
        return new(upgrade.Id, upgrade.UpgradedItem.DisplayName.GetPluralText(1), null,
            [new(upgrade.UpgradedItem.Id, upgrade.QuantityPerUpgrade)],
            upgrade.Costs.Items.Select(ArtisanRecipeReader.ReadItem).ToArray(),
            upgrade.Costs.Currencies.Select(ArtisanRecipeReader.ReadCurrency).ToArray(),
            requirements?.AreMet != false)
        {
            IsItemUpgrade = true,
            Prerequisites = requirements?.UnmetConditions ?? []
        };
    }
}
