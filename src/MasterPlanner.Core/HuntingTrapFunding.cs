// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Work = MasterPlanner.Core.FarmingHerbSchedule.Work;

namespace MasterPlanner.Core;

public static partial class ProductionChainCalculator
{
    private sealed partial class Scenario
    {
        private const int TrapFundingCacheLimit = 4096;
        private readonly record struct TrapFundingKey(string Id, decimal Required, double Risk, bool ReturnTraps,
            double PreparationXp, SmithingConfiguration? Setup, bool HasPreparation, bool BankOnly, bool ComparingLocked, int FarmingSeedDepth);
        private readonly record struct TrapDependency(Material Material, Stock? OpeningStock, Stock? ClosingStock,
            Work? OpeningWork, Work? ClosingWork, bool Active);
        private sealed record TrapFundingEntry(Resolution Result, TrapDependency[] Dependencies,
            Allocations OpeningContext, Allocations ClosingContext, string[] ReservedPatches);
        private Dictionary<TrapFundingKey, TrapFundingEntry>? _trapFunding;
        internal sealed class PilotFundingCache
        {
            private readonly Dictionary<TrapFundingKey, TrapFundingEntry> _quotes = new();

            internal Resolution Resolve(Scenario scenario, string id, decimal required, double risk) =>
                scenario.ResolveFundingQuote(id, required, risk, returnTraps: false, _quotes);
        }
        private HashSet<Material>? _trapFundingDependencies;
        private Stack<HashSet<Material>>? _trapDependencyScratch;
        internal long TrapFundingHits { get; private set; }
        internal long TrapFundingMisses { get; private set; }

        private Resolution FundHuntingTraps(string id, decimal required, double risk, bool returnTraps)
        {
            // Keep optional candidate work charging unchanged.
            if (OptionalCookingWork is not null ||
                request.Target.SourceSkillId != "MelvorBase:Herblore" || request.UpgradeRoutes is not null)
                return ResolveAndReturn(id, required, risk, returnTraps);

            return ResolveFundingQuote(id, required, risk, returnTraps, _trapFunding ??= new());
        }

        private Resolution ResolveFundingQuote(string id, decimal required, double risk, bool returnTraps,
            Dictionary<TrapFundingKey, TrapFundingEntry> cache)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var key = new TrapFundingKey(id, required, risk, returnTraps, _smithingPreparationXp,
                _smithingConfiguration, _smithingPreparation is not null, BankOnly, _comparingLockedRecipe, _farmingSeedDepth);
            var opening = _allocations;
            var context = TrapFundingContext(opening);
            if (cache.TryGetValue(key, out var entry) && entry.OpeningContext.Equals(context) &&
                SameReservedPatches(entry.ReservedPatches) && entry.Dependencies.All(dependency =>
                    ReadTrapStock(opening, dependency.Material) == dependency.OpeningStock &&
                    ReferenceEquals(opening.SupplyWork?.GetValueOrDefault(dependency.Material), dependency.OpeningWork) &&
                    IsActiveTrapDependency(dependency.Material) == dependency.Active))
            {
                TrapFundingHits++;
                if (_trapFundingDependencies is { } parentDependencies)
                    foreach (var dependency in entry.Dependencies)
                        parentDependencies.Add(dependency.Material);
                // Schedule identity denotes one occurrence of work. Reusing a node must
                // not merge two independently funded occurrences in the scheduler.
                var schedules = new Dictionary<Work, Work>();
                foreach (var dependency in entry.Dependencies)
                    PreserveWork(dependency.OpeningWork);
                var node = CopyNode(entry.Result.Node);
                var stock = opening.Stock;
                var work = opening.SupplyWork;
                foreach (var dependency in entry.Dependencies)
                {
                    if (dependency.OpeningStock != dependency.ClosingStock)
                        stock = dependency.ClosingStock is { } balance ? stock.SetItem(dependency.Material, balance) :
                            stock.Remove(dependency.Material);
                    if (!ReferenceEquals(dependency.OpeningWork, dependency.ClosingWork))
                        work = dependency.ClosingWork is { } schedule
                            ? (work ?? ImmutableDictionary<Material, Work>.Empty).SetItem(dependency.Material, CopyWork(schedule)!)
                            : work?.Remove(dependency.Material);
                }
                _allocations = entry.ClosingContext with { Stock = stock, SupplyWork = work };
                return entry.Result with { Node = node };

                void PreserveWork(Work? schedule)
                {
                    if (schedule is not null && schedules.TryAdd(schedule, schedule))
                        foreach (var child in schedule.Prerequisites)
                            PreserveWork(child);
                }

                Work? CopyWork(Work? schedule)
                {
                    if (schedule is null || ReferenceEquals(schedule, NoPreparation))
                        return schedule;
                    if (!schedules.TryGetValue(schedule, out var copy))
                    {
                        copy = new(schedule.Duration, schedule.Passive,
                            schedule.Prerequisites.Select(child => CopyWork(child)!).ToArray());
                        schedules.Add(schedule, copy);
                    }
                    return copy;
                }

                ProductionChainNode CopyNode(ProductionChainNode original) =>
                    original.PreparationWork is null && original.Ingredients is not { Count: > 0 } ? original :
                    original with
                    {
                        PreparationWork = CopyWork(original.PreparationWork),
                        Ingredients = original.Ingredients?.Select(CopyNode).ToArray()
                    };
            }

            TrapFundingMisses++;
            var active = _activeItems.ToArray();
            var reservedPatches = _reservedFarmPatches?.ToArray() ?? [];
            var parent = _trapFundingDependencies;
            var scratch = _trapDependencyScratch ??= new();
            var tracked = _trapFundingDependencies = scratch.TryPop(out var reusable) ? reusable : new HashSet<Material>();
            Resolution result;
            try { result = ResolveAndReturn(id, required, risk, returnTraps); }
            finally
            {
                _trapFundingDependencies = parent;
                parent?.UnionWith(tracked);
            }

            if (tracked.Count <= 128 && ReferenceEquals(opening.FarmPatches, _allocations.FarmPatches) &&
                _activeItems.SetEquals(active) && SameReservedPatches(reservedPatches))
            {
                var closing = _allocations;
                var dependencies = tracked.Select(material => new TrapDependency(material,
                    ReadTrapStock(opening, material), ReadTrapStock(closing, material),
                    opening.SupplyWork?.GetValueOrDefault(material), closing.SupplyWork?.GetValueOrDefault(material),
                    material.Kind == ProductionMaterialKind.Item && active.Contains(material.Id, StringComparer.Ordinal))).ToArray();
                if (cache.Count >= TrapFundingCacheLimit)
                    cache.Clear();
                cache[key] = new(result, dependencies, context, TrapFundingContext(closing), reservedPatches);
            }
            tracked.Clear();
            scratch.Push(tracked);
            return result;
        }

        private Resolution ResolveAndReturn(string id, decimal required, double risk, bool returnTraps)
        {
            var trap = new Material(ProductionMaterialKind.Item, id);
            var result = Resolve(trap, required, confidenceRisk: risk);
            if (returnTraps && result.IsResolved)
                ReturnUnconsumedStock(new(ProductionMaterialKind.Item, id, required, null, null), result.Node, []);
            return result;
        }

        private bool SameReservedPatches(string[] reserved) =>
            _reservedFarmPatches is { } patches ? patches.SetEquals(reserved) : reserved.Length == 0;

        private static Stock? ReadTrapStock(Allocations ledger, Material material) =>
            ledger.Stock.TryGetValue(material, out var stock) ? stock : null;

        private bool IsActiveTrapDependency(Material material) =>
            material.Kind == ProductionMaterialKind.Item && _activeItems.Contains(material.Id);

        // Auxiliary effects require the same immutable opening maps. Stock and scheduled
        // supply work are matched and replayed only for this dependency's observed keys.
        private static Allocations TrapFundingContext(Allocations ledger) =>
            ledger with { Stock = Allocations.Empty.Stock, SupplyWork = null };
    }
}
