// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;

namespace MasterPlanner.Core;

public sealed record BankStackSnapshot(string ItemId, string DisplayName, int Quantity, bool IsPlaceholder);

public sealed class BankSnapshot
{
    public BankSnapshot(IEnumerable<BankStackSnapshot> stacks, int reportedStackCount, int capacity)
    {
        Stacks = Array.AsReadOnly(stacks.ToArray());
        ReportedStackCount = reportedStackCount;
        Capacity = capacity;
        OccupiedSlots = Stacks.Count(stack => stack.Quantity > 0 || stack.IsPlaceholder);
        EmptyPlaceholderSlots = Stacks.Count(stack => stack.IsPlaceholder && stack.Quantity == 0);
    }

    public IReadOnlyList<BankStackSnapshot> Stacks { get; }
    public int ReportedStackCount { get; }
    public int Capacity { get; }
    public int OccupiedSlots { get; }
    public int EmptyPlaceholderSlots { get; }

    public long GetQuantity(string itemId) =>
        Stacks.Where(stack => !stack.IsPlaceholder && stack.Quantity > 0 &&
                StringComparer.Ordinal.Equals(stack.ItemId, itemId))
            .Sum(stack => (long)stack.Quantity);
}
