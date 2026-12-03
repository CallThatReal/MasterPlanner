// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System.Linq;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Entities;
using GamesByMalcs.Melvor2.Entities.Bank;
using MelvorModLoader;
using MasterPlanner.Core;

namespace MasterPlanner.GameIntegration;

internal static class BankInventoryReader
{
    public static BankSnapshot? Read(Game? game)
    {
        if (GameAccess.IsComputingOffline || game is not { IsSaveLoaded: true })
            return null;

        if (!game.Entities.TryGetObjectById("MelvorBase:Bank", out GameEntity? entity) ||
            entity is not BankEntity bank)
            return null;

        var inventory = bank.Inventory;
        return new BankSnapshot(inventory.Stacks.Select(stack => new BankStackSnapshot(
            stack.Item.Id, stack.Item.DisplayName.GetPluralText(1), stack.Quantity, stack.IsPlaceholder)),
            inventory.StackCount, inventory.MaxStacks);
    }
}
