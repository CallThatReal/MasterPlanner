// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace MasterPlanner.Core;

public static partial class ProductionChainCalculator
{
    public sealed record FishingLevelPotion(string ItemId, long Equipped, double Preservation, double DepletedMilliseconds);
    public sealed record FishingLevelStats(double? UnbaitedMilliseconds, string? BaitId = null,
        double? BaitedMilliseconds = null, int UnitsPerBaitedCast = 1)
    {
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public FishingLevelPotion? Potion { get; init; }
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public double? BaitPreservation { get; init; }
    }
    public sealed record FishingLevelRoute(TimeSpan Duration, IReadOnlyList<TrainingStep<long>> Steps,
        IReadOnlyDictionary<string, long> BaitUsed)
    {
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyList<ProductionChainNode>? Supplies { get; init; }
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public FishingLoadout? Loadout { get; init; }
        internal IReadOnlyDictionary<string, long>? FiniteSpent { get; init; }
    }

    private sealed record FishingLevelPath(TrainingStep<long> Step, FishingLevelPath? Prior);
    private readonly record struct FishingLevelState(ProgressionCheckpoint<Allocations> Checkpoint, double Milliseconds,
        FishingLevelPath? Path)
    {
        public double Xp => Checkpoint.Xp;
        public Allocations Ledger => Checkpoint.Ledger;
    }

    public static bool IsFishingLevelObjective(int level) => level is 10 or 30 or 60 or 80 or 92 or 99;

    public static FishingLevelRoute? ForecastFishingLevel(IReadOnlyList<ProgressionMethod<FishingLevelStats>> methods,
        ProductionInventory inventory, double current, double target, double cap, string? selected = null,
        CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (!double.IsFinite(cap) || !Progression.IsValid(current, target, cap))
            return null;

        var start = new FishingLevelState(new(current, Allocations.Empty), 0, null);
        if (selected is not null)
            return methods.FirstOrDefault(method => method.ActivityId == selected) is { } fixedMethod
                ? Result(Finish(start, fixedMethod, assumeUnlocked: true)) : null;

        // Preserve a productive complete fixed route even when the bounded adaptive search stops early.
        FishingLevelState? best = null;
        foreach (var method in methods)
            if (method.UnlockXp <= current)
                Consider(Finish(start, method));
        var boundaries = Progression.Boundaries(methods.Select(method => method.UnlockXp)
            .Concat(methods.SelectMany(method => method.ChangeBoundaries).Select(xp => (double?)xp)), current, target);
        // Keep a complete rate-led route before the bounded search spends probes on competing prefixes.
        // Use the same ledger transitions as the search, including any timed bait phase.
        for (var baseline = start; baseline.Xp < target;)
        {
            token.ThrowIfCancellationRequested();
            var boundary = Progression.NextBoundary(boundaries, baseline.Xp, target);
            FishingLevelState? fastestBlock = null;
            var bestRate = 0d;
            foreach (var method in methods)
            {
                if (!(method.UnlockXp <= baseline.Xp) || Advance(baseline, method, boundary, false) is not { } next)
                    continue;
                var rate = (next.Xp - baseline.Xp) / (next.Milliseconds - baseline.Milliseconds);
                if (rate > bestRate)
                {
                    fastestBlock = next;
                    bestRate = rate;
                }
            }
            if (fastestBlock is not { } bestBlock)
                break;
            baseline = bestBlock;
            if (baseline.Xp >= target)
                Consider(baseline);
        }
        var pending = new PriorityQueue<FishingLevelState, (double Milliseconds, int Order)>();
        var fastest = new Dictionary<(double Xp, AllocationCheckpointKey Ledger), double>();
        var order = 0;
        Enqueue(start);
        const int probeLimit = 4096;
        var probes = 0;
        while (probes < probeLimit && pending.TryDequeue(out var state, out _))
        {
            token.ThrowIfCancellationRequested();
            if (state.Milliseconds != fastest[Key(state)] || state.Milliseconds >= (best?.Milliseconds ?? double.PositiveInfinity))
                continue;
            var boundary = Progression.NextBoundary(boundaries, state.Xp, target);
            foreach (var method in methods)
            {
                if (!(method.UnlockXp <= state.Xp))
                    continue;
                if (++probes > probeLimit)
                    break;
                Consider(Finish(state, method));
                if (Advance(state, method, boundary, false) is { } next && next.Xp < target &&
                    next.Milliseconds < (best?.Milliseconds ?? double.PositiveInfinity))
                    Enqueue(next);
            }
        }
        return Result(best);

        void Consider(FishingLevelState? candidate)
        {
            if (candidate is { } route && (best is null || route.Milliseconds < best.Value.Milliseconds))
                best = route;
        }

        static (double, AllocationCheckpointKey) Key(FishingLevelState state) => (state.Xp, new(state.Ledger));

        void Enqueue(FishingLevelState state)
        {
            var key = Key(state);
            if (fastest.TryGetValue(key, out var earlier) && earlier <= state.Milliseconds)
                return;
            fastest[key] = state.Milliseconds;
            pending.Enqueue(state, (state.Milliseconds, order++));
        }

        FishingLevelState? Finish(FishingLevelState state, ProgressionMethod<FishingLevelStats> method, bool assumeUnlocked = false)
        {
            while (state.Xp < target)
            {
                token.ThrowIfCancellationRequested();
                if (Advance(state, method, null, assumeUnlocked) is not { } next)
                    return null;
                state = next;
            }
            return state;
        }

        FishingLevelState? Advance(FishingLevelState state, ProgressionMethod<FishingLevelStats> method, double? boundary,
            bool assumeUnlocked)
        {
            var stats = method.At(state.Xp).Effective;
            var ledger = state.Ledger;
            var material = new Material(ProductionMaterialKind.Item, stats.BaitId ?? "");
            var stock = stats.BaitId is null ? default : ledger.Stock.TryGetValue(material, out var existing)
                ? existing : new Stock(inventory.GetItemQuantity(stats.BaitId));
            if (stats.BaitId is not null && (stock.Inventory is not (>= 0 and <= long.MaxValue) || stats.UnitsPerBaitedCast <= 0))
                return null;
            var coverage = stats.BaitId is null ? 0 : (long)stock.Inventory!.Value / stats.UnitsPerBaitedCast;
            var baitGuaranteed = coverage;
            var baitPreservation = stats.BaitPreservation.GetValueOrDefault();
            if (coverage > 0 && baitPreservation > 0)
                coverage = baitPreservation == 1 || coverage / (1 - baitPreservation) >= long.MaxValue
                    ? long.MaxValue : (long)Math.Floor(coverage / (1 - baitPreservation));
            var potion = stats.Potion;
            var doses = potion is null ? 0 : Math.Max(0, potion.Equipped - ledger.EquippedSupplies.GetValueOrDefault(potion.ItemId));
            var potionCoverage = doses == 0 ? 0 : (long)Math.Min(int.MaxValue - 1d, doses / (1 - potion!.Preservation));
            // A reward-only bait phase changes stock without creating a new XP or timing boundary.
            var changesTiming = stats.BaitedMilliseconds != stats.UnbaitedMilliseconds;
            var timingBoundary = coverage > 0 && changesTiming ? Math.Min(coverage, int.MaxValue - 1L) : long.MaxValue;
            if (potionCoverage > 0 && potion!.DepletedMilliseconds != stats.UnbaitedMilliseconds)
                timingBoundary = Math.Min(timingBoundary, potionCoverage);
            if (method.NextBlock(state.Xp, target, cap, int.MaxValue, boundary,
                timingBoundary == long.MaxValue ? null : timingBoundary, assumeUnlocked) is not { } block)
                return null;
            var (boosted, _) = DiscreteRewardStoppingTime.SplitFixedActions(block.Step.Actions, coverage);
            var interval = boosted > 0 ? block.Effective.BaitedMilliseconds : block.Effective.UnbaitedMilliseconds;
            if (potion is not null && doses == 0)
                interval = potion.DepletedMilliseconds;
            if (interval is not (> 0 and < double.PositiveInfinity))
                return null;
            var elapsed = state.Milliseconds + block.Step.Actions * interval.Value;
            if (elapsed >= TimeSpan.MaxValue.TotalMilliseconds)
                return null;
            var step = block.Step;
            if (potion is not null && doses > 0)
            {
                var used = Math.Min(doses, (long)Math.Ceiling(Math.Min(block.Step.Actions, potionCoverage) * (1 - potion.Preservation)));
                ledger = ledger with { EquippedSupplies = ledger.EquippedSupplies.SetItem(potion.ItemId,
                    ledger.EquippedSupplies.GetValueOrDefault(potion.ItemId) + used) };
            }
            if (boosted > 0)
            {
                var used = Math.Min(baitGuaranteed, (long)Math.Ceiling(boosted * (1 - baitPreservation))) * stats.UnitsPerBaitedCast;
                ledger = ledger with { Stock = ledger.Stock.SetItem(material, stock.Spend(used)) };
                step = step with { Materials = [new(ProductionMaterialKind.Item, material.Id, used, used, 0, 0, 0,
                    null, null, null, null, null, null, [], [])
                    { AvailableStock = stock.Inventory, StartingStock = inventory.GetItemQuantity(material.Id) }] };
            }
            return new(new(step.EndXp, ledger), elapsed, new(step, state.Path));
        }

        FishingLevelRoute? Result(FishingLevelState? state)
        {
            if (state is not { } route)
                return null;
            var ordered = new List<TrainingStep<long>>();
            for (var path = route.Path; path is not null; path = path.Prior)
                ordered.Add(path.Step);
            ordered.Reverse();
            var steps = new List<TrainingStep<long>>();
            foreach (var step in ordered)
            {
                if (steps.Count > 0 && steps[^1].ActivityId == step.ActivityId)
                {
                    var prior = steps[^1];
                    steps[^1] = prior with { Actions = prior.Actions + step.Actions, EndXp = step.EndXp,
                        Materials = [.. prior.Materials, .. step.Materials] };
                }
                else
                    steps.Add(step);
            }
            var spent = route.Ledger.Stock.ToDictionary(entry => entry.Key.Id,
                entry => inventory.GetItemQuantity(entry.Key.Id)!.Value - (long)entry.Value.Inventory!.Value, StringComparer.Ordinal);
            return new(TimeSpan.FromMilliseconds(route.Milliseconds), steps.AsReadOnly(),
                new System.Collections.ObjectModel.ReadOnlyDictionary<string, long>(spent))
            { FiniteSpent = route.Ledger.EquippedSupplies };
        }
    }
}
