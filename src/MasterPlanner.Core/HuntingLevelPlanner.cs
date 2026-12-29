// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace MasterPlanner.Core;

public static partial class ProductionChainCalculator
{
    public sealed record HuntingLevelMethod(string Name, double UnlockXp, double Award, GatheringActivitySnapshot Activity);
    public sealed record HuntingLevelStage(string Name, double StartXp, double EndXp, long Captures,
        TimeSpan Hunting, TimeSpan Preparation)
    {
        public IReadOnlyList<ProductionChainNode> Materials { get; init; } = [];
    }
    public sealed record HuntingLevelBankedRoute(IReadOnlyList<HuntingLevelStage> Stages, double EndXp);
    public sealed record HuntingLevelPlan(ProductionChainNode Plan, IReadOnlyList<HuntingLevelStage> Stages, double BankedXp)
    {
        public HuntingLevelBankedRoute? BankedRoute { get; init; }
    }

    public static HuntingLevelPlan? ForecastHuntingLevel(ProductionPlanRequest request, IReadOnlyList<HuntingLevelMethod> methods,
        double current, double target, bool useBank, CancellationToken token)
    {
        if (!Progression.IsValid(current, target) || methods.Count == 0)
            return null;
        var catalog = GetCatalog(request);
        var huntingScratch = NewHuntingScratch();
        var scenario = new Scenario(request, catalog, false, cancellationToken: token, excludeBankedItems: !useBank,
            huntingScratch: huntingScratch);
        var best = scenario.HuntingLevel(methods, current, target, false, token);
        foreach (var method in methods.Where(method => method.UnlockXp <= current))
        {
            token.ThrowIfCancellationRequested();
            var fallback = scenario.HuntingLevel([method], current, target, false, token);
            if (fallback.End >= target && (best.End < target || Better(fallback.Plan, best.Plan)))
                best = fallback;
        }
        var banked = useBank ? new Scenario(request, catalog, false, cancellationToken: token, bankedOnly: true,
            huntingScratch: huntingScratch)
            .HuntingBankedLevel(methods, current, target, token) : null;
        var bankedXp = Math.Min(target, banked?.EndXp ?? current);
        var incumbent = best.End >= target ? new HuntingLevelPlan(best.Plan, best.Stages, bankedXp) { BankedRoute = banked } : null;
        return OptimizeHuntingLevel(request, methods, current, target, useBank, incumbent, bankedXp, banked, token);
    }

    private static bool Better(ProductionChainNode candidate, ProductionChainNode incumbent)
    {
        var partial = candidate.Gathering?.HuntingPreparationPartial == true;
        var priorPartial = incumbent.Gathering?.HuntingPreparationPartial == true;
        return partial != priorPartial ? !partial : candidate.TotalDuration < incumbent.TotalDuration;
    }

    private sealed partial class Scenario
    {
        private readonly record struct HuntingSupplyKey(string Item, decimal Quantity, double Risk, AllocationCheckpointKey Opening);
        private Dictionary<HuntingSupplyKey, (Resolution Result, Allocations After)>? _huntingSupplies;

        private readonly record struct HuntingAttempt(TimeSpan Hunting, TimeSpan Prep, bool Partial, ProductionChainNode[] Materials,
            Allocations After, HuntingProgressionForecaster.Forecast Forecast)
        {
            public TimeSpan Total => Hunting + Prep;
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        internal HuntingLevelBankedRoute HuntingBankedLevel(IReadOnlyList<HuntingLevelMethod> methods, double current, double target,
            CancellationToken token, Allocations? opening = null)
        {
            var (_, stages, end) = HuntingLevel(methods, current, target, true, token, opening);
            return new(stages, end);
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private Resolution ResolveHuntingLevelSupply(string itemId, decimal required, double risk)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var material = new Material(ProductionMaterialKind.Item, itemId);
            if (request.UpgradeRoutes is not null)
                return Resolve(material, required, confidenceRisk: risk);
            // The scenario fixes the request, acquisition policy, and projected recipe statistics.
            // Reuse only complete root resolutions and restore their exact post-resolution checkpoint.
            var cache = _huntingSupplies ??= new();
            var key = new HuntingSupplyKey(itemId, required, risk, new(_allocations));
            if (cache.TryGetValue(key, out var hit))
            {
                _allocations = hit.After;
                return hit.Result;
            }
            var result = Resolve(material, required, confidenceRisk: risk);
            const int maximumCachedSupplies = 1024;
            if (cache.Count == maximumCachedSupplies)
                cache.Clear();
            cache.Add(key, (result, _allocations));
            return result;
        }

        internal (ProductionChainNode Plan, List<HuntingLevelStage> Stages, double End) HuntingLevel(
            IReadOnlyList<HuntingLevelMethod> methods, double current, double target, bool onlyBank, CancellationToken token, Allocations? opening = null)
        {
            _allocations = opening ?? Allocations.Empty;
            var stages = new List<HuntingLevelStage>();
            var materials = new List<ProductionChainNode>();
            var journals = new Dictionary<string, HuntingProgressionForecaster.Forecast>(StringComparer.Ordinal);
            var prep = TimeSpan.Zero;
            var hunting = TimeSpan.Zero;
            var partial = false;
            var trackPreparation = !onlyBank && TracksHuntingPreparation;
            var boundaries = Progression.Boundaries(methods.Select(method => (double?)method.UnlockXp), current, target)
                .Append(target).ToArray();
            var confidenceRisk = (request.Model == CalculationModel.Expected ? .05 : .01) / (2 * boundaries.Length);
            foreach (var boundary in boundaries)
            {
                if (current >= boundary)
                    continue;
                token.ThrowIfCancellationRequested();
                var start = _allocations;
                HuntingAttempt? best = null;
                HuntingLevelMethod? chosen = null;
                foreach (var method in methods.Where(method => method.UnlockXp <= current))
                {
                    token.ThrowIfCancellationRequested();
                    var attempt = Evaluate(method, boundary - current);
                    if (attempt is null && onlyBank)
                    {
                        var lo = 1d;
                        var hi = boundary - current;
                        for (var i = 0; i < 18 && hi >= lo; i++)
                        {
                            var mid = Math.Floor((lo + hi) / 2);
                            var probe = Evaluate(method, mid);
                            if (probe is null)
                                hi = mid - 1;
                            else
                            {
                                attempt = probe;
                                lo = mid + 1;
                            }
                        }
                    }
                    if (attempt is not { } row)
                        continue;
                    var better = best is not { } prior || (onlyBank && row.Forecast.SkillXp != prior.Forecast.SkillXp
                        ? row.Forecast.SkillXp > prior.Forecast.SkillXp
                        : row.Partial != prior.Partial ? !row.Partial : row.Total < prior.Total);
                    if (better)
                        (best, chosen) = (row, method);
                }
                _allocations = best?.After ?? start;
                if (best is not { } winner || chosen is null)
                    break;
                var next = winner.Forecast;
                var end = current + next.SkillXp + Math.Max(0, winner.After.HuntingXp - start.HuntingXp);
                if (trackPreparation)
                {
                    var progress = _allocations.HuntingJournals ?? System.Collections.Immutable.ImmutableDictionary<string, HuntingPreparationProgress>.Empty;
                    _allocations = _allocations with { HuntingJournals = progress.SetItem(chosen.Activity.ActivityId,
                        new(0, next.JournalXp, next.Discovered)) };
                }
                stages.Add(new(chosen.Name, current, end, next.Hunts, winner.Hunting, winner.Prep) { Materials = winner.Materials });
                journals[chosen.Activity.ActivityId] = next;
                current = end;
                materials.AddRange(winner.Materials);
                prep += winner.Prep;
                hunting += winner.Hunting;
                partial |= winner.Partial;
                if (current < boundary)
                    break;

                HuntingAttempt? Evaluate(HuntingLevelMethod method, double needed)
                {
                    OptionalCookingWork?.Visit();
                    _allocations = start;
                    if (method.Activity.Cycle is not HuntingCycle { Journal: { } journal } cycle)
                        return null;
                    cycle = RemainingHuntingEquipment(AdvanceHuntingJournal(cycle, method.Activity.ActivityId, start));
                    journal = cycle.Journal!;
                    if (journals.TryGetValue(method.Activity.ActivityId, out var previous) && previous.JournalXp >= journal.Experience)
                    {
                        var reached = journal.FutureLevels.LastOrDefault(level => level.Experience <= previous.JournalXp);
                        if (reached is not null)
                            cycle = cycle with
                            {
                                JournalLevel = reached.Level, TrackingSteps = reached.Steps, TrackingInterval = reached.TrackingInterval,
                                TrappingInterval = reached.TrappingInterval, RawTrappingSuccessChance = reached.TrappingChance,
                                RawFreshTrappingChance = reached.RawFreshTrappingChance,
                                Rewards = cycle.Rewards is { } rewards && reached.Rewards is { } rates
                                    ? rewards with { Current = rates, RawRareChance = rates.RawRareChance } : cycle.Rewards,
                                Bait = cycle.Bait is { } bait && reached.BaitedInterval is { } interval
                                    ? bait with { BaitedInterval = interval } : cycle.Bait
                            };
                        journal = journal with { Experience = previous.JournalXp,
                            FutureLevels = journal.FutureLevels.Where(level => level.Experience > previous.JournalXp).ToArray() };
                        cycle = cycle with { IsDiscovered = previous.Discovered };
                    }
                    if (Forecast(cycle, journal, needed) is not { } result)
                        return null;
                    ReserveHuntingEquipment(result.FiniteSpent);
                    Resolution? trapSupply = null;
                    Resolution? baitSupply = null;
                    decimal trapQuantity = 0;
                    decimal baitQuantity = 0;
                    if (cycle.TrapItemId is not null && cycle.RawTrapPreservation is not (>= 0 and <= 1))
                        return null;
                    _procurementCreditSkill = trackPreparation ? "MelvorBase:Hunting" : null;
                    try
                    {
                        if (cycle.TrapItemId is { } trap)
                        {
                            trapQuantity = TrapQuantity(result);
                            trapSupply = ResolveHuntingLevelSupply(trap, trapQuantity, confidenceRisk);
                        }
                        if (cycle.Bait is { } selectedBait)
                        {
                            baitQuantity = (decimal)Math.Ceiling(result.Attempts);
                            baitSupply = ResolveHuntingLevelSupply(selectedBait.ItemId, baitQuantity, confidenceRisk);
                        }
                    }
                    finally { _procurementCreditSkill = null; }
                    var partialSupply = Incomplete(trapSupply) || Incomplete(baitSupply);
                    if (trapSupply?.RequiresUnlock == true || baitSupply?.RequiresUnlock == true || onlyBank && partialSupply)
                        return null;
                    ProductionChainNode[] children = (trapSupply, baitSupply) switch
                    {
                        ({ } trapResult, { } baitResult) => [trapResult.Node, baitResult.Node],
                        ({ } trapResult, null) => [trapResult.Node],
                        (null, { } baitResult) => [baitResult.Node],
                        _ => []
                    };
                    var earned = _allocations.HuntingXp - start.HuntingXp;
                    if (trackPreparation && earned > 0 && !partialSupply)
                    {
                        // Preparation precedes production. Release its provisional equipment reservation
                        // and forecast the remaining XP from the actual animal-specific journal checkpoint.
                        if (result.FiniteSpent is { } reserved)
                            foreach (var entry in reserved)
                                _allocations = _allocations with { EquippedSupplies = _allocations.EquippedSupplies.SetItem(entry.Key,
                                    _allocations.EquippedSupplies.GetValueOrDefault(entry.Key) - entry.Value) };
                        var advanced = RemainingHuntingEquipment(AdvanceHuntingJournal((HuntingCycle)method.Activity.Cycle!,
                            method.Activity.ActivityId, _allocations));
                        var remaining = needed - earned;
                        var recalculated = remaining <= 0
                            ? new HuntingProgressionForecaster.Forecast(0, 0, 0) { JournalXp = advanced.Journal!.Experience,
                                Discovered = advanced.IsDiscovered == true }
                            : Forecast(advanced, advanced.Journal!, remaining);
                        if (recalculated is not { } actual)
                            return null;
                        var trapsUsed = cycle.TrapItemId is not null && actual.Hunts > 0 ? TrapQuantity(actual) : 0;
                        var baitUsed = cycle.Bait is not null ? (decimal)Math.Ceiling(actual.Attempts) : 0;
                        if (trapsUsed > trapQuantity || baitUsed > baitQuantity)
                            return null;
                        // The funded preparation remains timed. Unused supplies are available for later stages.
                        if (cycle.TrapItemId is { } trapId)
                            CreditSurplus(new(ProductionMaterialKind.Item, trapId), trapQuantity - trapsUsed, ResourceCredit.ReturnedInput, []);
                        if (cycle.Bait is { } bait)
                            CreditSurplus(new(ProductionMaterialKind.Item, bait.ItemId), baitQuantity - baitUsed, ResourceCredit.ReturnedInput, []);
                        ReserveHuntingEquipment(actual.FiniteSpent);
                        cycle = advanced;
                        result = actual;
                    }
                    else if (partialSupply && earned > 0)
                        _allocations = _allocations with { HuntingXp = start.HuntingXp, HuntingJournals = start.HuntingJournals };
                    if (cycle.FiniteEquipment is { } finite && result.FiniteSpent is { } spent)
                        children = [.. children, .. HuntingEquipmentNodes(finite, spent)];
                    if (HasUnavailableSupply(children))
                        return null;
                    var prepTicks = (trapSupply is null ? 0 : KnownPreparationTicks(trapSupply.Node)) +
                        (baitSupply is null ? 0 : KnownPreparationTicks(baitSupply.Node));
                    var time = TimeSpan.FromMilliseconds(result.Milliseconds);
                    if (prepTicks > long.MaxValue - time.Ticks)
                        return null;
                    return new(time, TimeSpan.FromTicks((long)prepTicks), partialSupply, children, _allocations, result);

                    decimal TrapQuantity(HuntingProgressionForecaster.Forecast forecast) =>
                        Math.Max(1m, decimal.Ceiling((decimal)forecast.Attempts *
                            (request.UsesFullInputCosts ? 1m : 1m - (decimal)cycle.RawTrapPreservation!.Value)));

                    HuntingProgressionForecaster.Forecast? Forecast(HuntingCycle setup, HuntingJournalForecast state, double goal)
                    {
                        var forecast = HuntingProgressionForecaster.Calculate(setup, state, long.MaxValue, 0, false,
                            requireBait: setup.Bait is not null, cancellationToken: token, skillXpTarget: goal,
                            baseAward: method.Award, noPreservation: request.UsesFullInputCosts);
                        return forecast is { } row && double.IsFinite(row.Milliseconds) && row.Milliseconds >= 0 &&
                            row.Milliseconds < TimeSpan.MaxValue.TotalMilliseconds && row.Attempts < long.MaxValue ? row : null;
                    }

                    static bool Incomplete(Resolution? supply) =>
                        supply is not null && (!supply.IsResolved || HasUntimedPreparation(supply.Node));
                }
            }
            return (HuntingLevelNode(prep, hunting, partial, materials), stages, current);
        }
    }

    private static ProductionChainNode HuntingLevelNode(TimeSpan prep, TimeSpan hunting, bool partial,
        IReadOnlyList<ProductionChainNode> materials) =>
        new(ProductionMaterialKind.Item, "", null, null, 0, null, 0, null, null, null, hunting, prep, prep + hunting, materials, [])
        {
            Gathering = new("Hunting", null) { HasHuntingPreparation = true, HuntingPreparationPartial = partial }
        };
}
