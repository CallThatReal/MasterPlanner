// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace MasterPlanner.Core;

public static partial class ProductionChainCalculator
{
    private readonly record struct Material(ProductionMaterialKind Kind, string Id);
    private enum ResourceCredit { DeterministicBatch, ConfidenceBudget, ReturnedInput, StatisticalExpected }

    private readonly record struct Stock(decimal? Inventory, decimal Deterministic = 0, decimal Budgeted = 0,
        decimal Returned = 0, decimal ReturnedFromInventory = 0)
    {
        // Returned owned inputs stay in the inventory column and are separately tracked for checkpoints.
        public decimal Surplus => Deterministic + Budgeted + Returned;

        public Stock Spend(decimal inventory, decimal surplus = 0)
        {
            if (surplus == 0 && ReturnedFromInventory == 0)
                return this with { Inventory = Inventory - inventory };
            surplus = Math.Min(surplus, Surplus);
            var deterministic = Math.Min(surplus, Deterministic);
            var returned = Math.Min(surplus - deterministic, Returned);
            var returnedOwned = Math.Max(0, inventory - (Inventory.GetValueOrDefault() - ReturnedFromInventory));
            return this with
            {
                Inventory = Inventory - inventory,
                ReturnedFromInventory = Math.Max(0, ReturnedFromInventory - returnedOwned),
                Deterministic = Deterministic - deterministic,
                Returned = Returned - returned,
                Budgeted = Budgeted - (surplus - deterministic - returned)
            };
        }
    }
    // Immutable maps let nested candidates keep a checkpoint without copying the entire ledger.
    private readonly record struct Allocations(ImmutableDictionary<Material, Stock> Stock, ImmutableDictionary<string, long> Purchases,
        ImmutableDictionary<string, long> Overgrowth, ImmutableDictionary<string, long> EquippedSupplies)
    {
        public ImmutableDictionary<string, FarmingHerbSchedule.PatchUse>? FarmPatches { get; init; }
        public ImmutableDictionary<Material, FarmingHerbSchedule.Work>? SupplyWork { get; init; }
        public ImmutableDictionary<string, decimal>? Produced { get; init; }
        public ImmutableDictionary<string, decimal>? ProjectedOvergrowth { get; init; }
        public ImmutableDictionary<string, HuntingPreparationProgress>? HuntingJournals { get; init; }
        public double HuntingXp { get; init; }

        public static Allocations Empty { get; } = new(ImmutableDictionary<Material, Stock>.Empty,
            ImmutableDictionary.Create<string, long>(StringComparer.Ordinal),
            ImmutableDictionary.Create<string, long>(StringComparer.Ordinal),
            ImmutableDictionary.Create<string, long>(StringComparer.Ordinal));
    }

    // Different action orders can produce independent immutable maps with identical balances.
    private readonly struct AllocationCheckpointKey(Allocations ledger) : IEquatable<AllocationCheckpointKey>
    {
        private Allocations Ledger { get; } = ledger;
        public bool Equals(AllocationCheckpointKey other) =>
            Same(Ledger.Stock, other.Ledger.Stock) && Same(Ledger.Purchases, other.Ledger.Purchases) &&
            Same(Ledger.Overgrowth, other.Ledger.Overgrowth) && Same(Ledger.EquippedSupplies, other.Ledger.EquippedSupplies) &&
            ReferenceEquals(Ledger.FarmPatches, other.Ledger.FarmPatches) && ReferenceEquals(Ledger.SupplyWork, other.Ledger.SupplyWork) &&
            (ReferenceEquals(Ledger.ProjectedOvergrowth, other.Ledger.ProjectedOvergrowth) ||
                Ledger.ProjectedOvergrowth is { } growth && other.Ledger.ProjectedOvergrowth is { } otherGrowth && Same(growth, otherGrowth)) &&
            Ledger.HuntingXp == other.Ledger.HuntingXp &&
            (ReferenceEquals(Ledger.HuntingJournals, other.Ledger.HuntingJournals) ||
                Ledger.HuntingJournals is { } journals && other.Ledger.HuntingJournals is { } otherJournals && Same(journals, otherJournals)) &&
            (ReferenceEquals(Ledger.Produced, other.Ledger.Produced) || Ledger.Produced is { } left &&
                other.Ledger.Produced is { } right && Same(left, right));
        public override bool Equals(object? obj) => obj is AllocationCheckpointKey other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(HashCode.Combine(Hash(Ledger.Stock), Hash(Ledger.Purchases),
            Hash(Ledger.Overgrowth), Hash(Ledger.EquippedSupplies), Ledger.FarmPatches, Ledger.SupplyWork,
            Ledger.Produced is { } produced ? Hash(produced) : 0,
            Ledger.ProjectedOvergrowth is { } growth ? Hash(growth) : 0),
            Ledger.HuntingJournals is { } journals ? Hash(journals) : 0, Ledger.HuntingXp);

        private static bool Same<TKey, TValue>(ImmutableDictionary<TKey, TValue> left, ImmutableDictionary<TKey, TValue> right)
            where TKey : notnull
        {
            if (ReferenceEquals(left, right))
                return true;
            if (left.Count != right.Count)
                return false;
            foreach (var entry in left)
                if (!right.TryGetValue(entry.Key, out var value) || !EqualityComparer<TValue>.Default.Equals(entry.Value, value))
                    return false;
            return true;
        }

        private static int Hash<TKey, TValue>(ImmutableDictionary<TKey, TValue> map) where TKey : notnull
        {
            var hash = 0;
            foreach (var entry in map)
                hash ^= HashCode.Combine(entry.Key, entry.Value);
            return hash;
        }
    }
}
