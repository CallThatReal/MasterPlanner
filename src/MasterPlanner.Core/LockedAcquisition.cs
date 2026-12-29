// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;

namespace MasterPlanner.Core;

public static partial class ProductionChainCalculator
{
    private sealed partial class Scenario
    {
        private sealed record LockedCandidate(Resolution Result, Allocations After,
            RecipeRequirement[] Gates, bool HasStructuredGates, TimeSpan? Acquisition, TimeSpan? Unlock)
        {
            public TimeSpan? Total => AddTime(Acquisition, Unlock);
        }

        private Dictionary<double, TimeSpan?>? _fishingUnlockTimes;

        private Resolution? ChooseLocked(List<(Resolution Result, Allocations After)> alternatives)
        {
            var candidates = alternatives.Select(Describe).ToArray();
            var remaining = candidates.Where(candidate => !candidates.Any(other => Dominates(other, candidate))).ToArray();
            var best = remaining
                .OrderBy(candidate => candidate.Result.NeedsExternalSupply)
                .ThenBy(candidate => candidate.Total is null)
                .ThenBy(candidate => candidate.Total ?? candidate.Acquisition ?? TimeSpan.MaxValue)
                .FirstOrDefault();
            if (best is null)
                return null;

            _allocations = best.After;
            var node = best.Result.Node with
            {
                UnlockDuration = best.Unlock,
                UnlockTimingExclusion = best.Unlock is null
                    ? "Preparation timing excludes unlock requirements because their duration is unavailable."
                    : "Preparation timing excludes time to meet unlock requirements."
            };
            return best.Result with { Node = node };

            LockedCandidate Describe((Resolution Result, Allocations After) candidate)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var node = candidate.Result.Node;
                var locked = LockedNodes(node).ToArray();
                var gates = locked.SelectMany(step => step.Prerequisites.Where(requirement => !requirement.IsMet)).Distinct().ToArray();
                var structured = gates.Length > 0 && locked.All(step => step.Prerequisites.Any(requirement => !requirement.IsMet)) &&
                    locked.All(step => step.Prerequisites.All(gate => !gate.ContinuesClause && gate.ConditionIdentity is not null));
                var acquisition = node.TotalDuration ?? (node.ShopPurchase is not null || node.UpgradeBatches is not null
                    ? node.PreparationDuration : null);
                var unlock = structured && gates.All(gate => gate.FishingUnlockXp is > 0 and < double.PositiveInfinity)
                    ? FishingUnlockTime(gates.Max(gate => gate.FishingUnlockXp!.Value)) : null;
                return new(candidate.Result, candidate.After, gates, structured, acquisition, unlock);
            }
        }

        private static IEnumerable<ProductionChainNode> LockedNodes(ProductionChainNode node)
        {
            if (node.IsLocked)
                yield return node;
            foreach (var child in node.Ingredients ?? [])
            foreach (var locked in LockedNodes(child))
                yield return locked;
        }

        private static bool Dominates(LockedCandidate a, LockedCandidate b)
        {
            if (a.Result.NeedsExternalSupply != b.Result.NeedsExternalSupply)
                return !a.Result.NeedsExternalSupply;
            if (a.Total is { } total && b.Total is null && b.Acquisition is { } lowerBound && total <= lowerBound)
                return true;
            if (!a.HasStructuredGates || !b.HasStructuredGates || a.Acquisition is not { } first ||
                b.Acquisition is not { } second || a.Total is not null && b.Total is not null ||
                first > second || !NoHarder(a.Gates, b.Gates))
                return false;
            return first < second || !NoHarder(b.Gates, a.Gates);

            static bool NoHarder(RecipeRequirement[] simpler, RecipeRequirement[] harder) => simpler.All(required =>
                harder.Any(other => required.ConditionIdentity == other.ConditionIdentity ||
                    required.ConjunctiveMinimumLevel is { } level && other.ConjunctiveMinimumLevel >= level &&
                    (required.ConditionIdentity! with { Value = null }) == (other.ConditionIdentity! with { Value = null })));
        }

        private TimeSpan? FishingUnlockTime(double target)
        {
            var training = request.FishingUnlockTraining;
            if (training.FirstOrDefault() is not { } first || !Progression.IsValid(first.CurrentXp, target, first.CapXp))
                return null;
            _fishingUnlockTimes ??= [];
            if (!_fishingUnlockTimes.TryGetValue(target, out var duration))
            {
                var methods = training.Where(method => method.CurrentXp == first.CurrentXp && method.CapXp == first.CapXp)
                    .Select(method => new ProgressionMethod<FishingLevelStats>(method.ActivityId, method.UnlockXp,
                        new(method.XpPerCast, new FishingLevelStats(method.MillisecondsPerCast) { Potion = method.Potion }))).ToArray();
                _fishingUnlockTimes[target] = duration = ForecastFishingLevel(methods, request.Inventory,
                    first.CurrentXp, target, first.CapXp, token: cancellationToken)?.Duration;
            }
            return duration;
        }
    }
}
