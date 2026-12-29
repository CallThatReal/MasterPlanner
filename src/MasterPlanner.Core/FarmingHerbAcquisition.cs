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
        private static readonly Work NoPreparation = new(TimeSpan.Zero, false, []);
        private int _farmingSeedDepth;
        private HashSet<string>? _reservedFarmPatches;

        private static Work WorkFor(ProductionChainNode node) => node.PreparationWork ??
            (node.Ingredients?.Count > 0 || node.ProductionDuration > TimeSpan.Zero
                ? new(node.ProductionDuration ?? TimeSpan.Zero, false,
                    node.Ingredients?.Select(WorkFor).Distinct().ToArray() ?? [])
                : NoPreparation);

        private ProductionChainNode SchedulePreparation(ProductionChainNode node)
        {
            if (request.FarmingHerbs is null || node.Ingredients is not { Count: > 0 } ingredients)
                return node;
            Work[] children;
            if (ingredients.Count <= 2)
            {
                var first = WorkFor(ingredients[0]);
                var second = ingredients.Count == 2 ? WorkFor(ingredients[1]) : first;
                children = ReferenceEquals(first, second) ? [first] : [first, second];
            }
            else
                children = ingredients.Select(WorkFor).Distinct().ToArray();
            if (!Array.Exists(children, static work => work.IncludesFarming))
                return node.PreparationWork is not null ? node
                    : node with { PreparationWork = new(node.ProductionDuration ?? TimeSpan.Zero, false, children) };
            var preparation = new Work(TimeSpan.Zero, false, children);
            var elapsed = FarmingHerbSchedule.Finish(preparation, cancellationToken);
            var total = elapsed is { } known && node.ProductionDuration is { } production
                ? FarmingHerbSchedule.Add(known, production) : elapsed;
            return node with
            {
                ScheduledPreparation = elapsed,
                PreparationDuration = node.PreparationDuration.HasValue ? elapsed : null,
                TotalDuration = node.TotalDuration.HasValue ? total : null,
                PreparationWork = new(node.ProductionDuration ?? TimeSpan.Zero, false, [preparation])
            };
        }

        private void RecordSupply(Material material, Work work)
        {
            _trapFundingDependencies?.Add(material);
            var supply = _allocations.SupplyWork ?? ImmutableDictionary<Material, Work>.Empty;
            if (supply.TryGetValue(material, out var previous))
                work = new(TimeSpan.Zero, false, [previous, work]);
            _allocations = _allocations with { SupplyWork = supply.SetItem(material, work) };
        }

        private Resolution? Farm(Material material, decimal required, decimal? inventoryUsed, decimal surplusUsed,
            decimal shortage, double risk, bool existingOnly = false)
        {
            if (request.FarmingHerbs is not { } farm ||
                !farm.Plantings.Any(planting => planting.HerbId == material.Id) &&
                !farm.Patches.Any(patch => patch.HerbId == material.Id && patch.HarvestQuantity > 0))
                return null;
            var opening = _allocations;
            var patches = opening.FarmPatches ?? ImmutableDictionary<string, FarmingHerbSchedule.PatchUse>.Empty;
            if (_reservedFarmPatches is { Count: > 0 } reserved)
                farm = farm with { Patches = farm.Patches.Where(patch => !reserved.Contains(patch.PatchId)).ToArray() };
            if (existingOnly)
                farm = farm with { Plantings = [] };
            if (FarmingHerbSchedule.Assign(farm, material.Id, shortage, patches, cancellationToken) is not { Length: > 0 } jobs)
                return null;

            var prerequisites = jobs.Any(job => job.PlantCount > 0)
                ? farm.UnmetPlantingRequirements?.GetValueOrDefault(material.Id) ?? [] : [];
            var plantingLocked = prerequisites.Count > 0;
            var seedCosts = jobs.Where(job => job.PlantCount > 0).GroupBy(job => job.Planting!.SeedId)
                .Select(group => (Id: group.Key, Quantity: group.Sum(job => (long)job.PlantCount * job.Planting!.SeedCost))).ToArray();
            var fundedPlantings = FarmingHerbSchedule.BankFundedPlantings(jobs, seedCosts.ToDictionary(cost => cost.Id,
                cost => GetStock(new(ProductionMaterialKind.Item, cost.Id)).Inventory.GetValueOrDefault(), StringComparer.Ordinal));
            Resolution[] seeds;
            _reservedFarmPatches ??= new(StringComparer.Ordinal);
            foreach (var job in jobs)
                _reservedFarmPatches.Add(job.Patch.PatchId);
            _activeItems.Add(material.Id);
            _farmingSeedDepth++;
            try
            {
                seeds = seedCosts.Select(cost => Resolve(new(ProductionMaterialKind.Item, cost.Id), cost.Quantity,
                    confidenceRisk: risk / seedCosts.Length)).ToArray();
            }
            finally
            {
                _farmingSeedDepth--;
                _activeItems.Remove(material.Id);
                foreach (var job in jobs)
                    _reservedFarmPatches.Remove(job.Patch.PatchId);
            }
            var compost = jobs.Where(job => job.PlantCount > 0 && job.Planting?.CompostItemId is not null)
                .GroupBy(job => job.Planting!.CompostItemId!, StringComparer.Ordinal)
                .Select(group => ResolveCompost(group.Key, group.Sum(job => (long)job.PlantCount))).ToArray();
            var supplies = seeds.Concat(compost).ToArray();
            var harvests = new List<Work>();
            var openingCrops = new List<(Material Material, int Quantity, Work Harvest)>();
            patches = _allocations.FarmPatches ?? patches;
            long output = 0;
            for (var index = 0; index < jobs.Length; index++)
            {
                var job = jobs[index];
                var last = job.Previous?.Harvest;
                var roughRelease = job.Previous?.RoughRelease ?? TimeSpan.Zero;
                if (job.TakeExisting || job.WaitForOpeningCrop)
                {
                    roughRelease = job.Patch.Remaining;
                    last = new(roughRelease, true, []);
                    if (job.TakeExisting)
                        output += job.Patch.HarvestQuantity;
                    else if (job.Patch.HerbId is { } crop && job.Patch.HarvestQuantity > 0)
                        openingCrops.Add((new(ProductionMaterialKind.Item, crop), job.Patch.HarvestQuantity, last));
                }
                if (job.PlantCount > 0 && job.Planting is { } planting)
                {
                    var growthTicks = (decimal)planting.Growth.Ticks * job.PlantCount;
                    if (growthTicks > long.MaxValue ||
                        FarmingHerbSchedule.Add(roughRelease, TimeSpan.FromTicks((long)growthTicks)) is not { } release)
                    {
                        _allocations = opening;
                        return null;
                    }
                    var funded = fundedPlantings[index];
                    if (funded > 0)
                        last = new(TimeSpan.FromTicks(planting.Growth.Ticks * funded), true, last is null ? [] : [last]);
                    if (funded < job.PlantCount)
                    {
                        var seed = Array.FindIndex(seedCosts, cost => cost.Id == planting.SeedId);
                        var supply = WorkFor(seeds[seed].Node);
                        var unfundedTicks = planting.Growth.Ticks * (job.PlantCount - funded);
                        last = new(TimeSpan.FromTicks(unfundedTicks), true, last is null ? [supply] : [last, supply]);
                    }
                    roughRelease = release;
                    output += (long)planting.HarvestQuantity * job.PlantCount;
                }
                harvests.Add(last!);
                patches = patches.SetItem(job.Patch.PatchId, new(last!, roughRelease));
            }

            var work = new Work(TimeSpan.Zero, false, harvests);
            var elapsed = FarmingHerbSchedule.Finish(work, cancellationToken);
            if (elapsed is null)
            {
                _allocations = opening;
                return null;
            }
            var timed = supplies.All(supply => supply is { IsResolved: true, Node.TotalDuration: not null });
            var dependable = !plantingLocked && timed && supplies.All(seed => (UsesConfidence || seed.Node.ShortageQuantity == 0) &&
                !HasBudgetGap(seed.Node) && !HasFundingGap(seed.Node));
            var gaps = new List<ProductionDataGap>();
            _allocations = _allocations with { FarmPatches = patches };
            foreach (var crop in openingCrops)
                CreditSurplus(crop.Material, crop.Quantity, ResourceCredit.DeterministicBatch, gaps, crop.Harvest);
            if (dependable && output > shortage)
            {
                CreditSurplus(material, output - shortage, ResourceCredit.DeterministicBatch, gaps, work);
            }
            var planted = jobs.Sum(job => job.PlantCount);
            var canSupply = supplies.All(supply => supply.CanProject);
            var requiresUnlock = plantingLocked || seeds.Any(seed => seed.RequiresUnlock);
            return new(new ProductionChainNode(material.Kind, material.Id, required, inventoryUsed, surplusUsed,
                shortage, canSupply && !requiresUnlock ? 0 : shortage, null, null, [new(material.Id, output)],
                null, timed ? elapsed : null, timed ? elapsed : null,
                supplies.Select(supply => supply.Node).ToArray(), gaps)
            {
                FarmingHerbs = new(planted + jobs.Count(job => job.TakeExisting), planted)
                { OpeningCropsToHarvest = jobs.Count(job => job.WaitForOpeningCrop) },
                PreparationWork = work,
                ScheduledPreparation = elapsed,
                HasConfidenceFallback = !dependable,
                IsLocked = plantingLocked,
                Prerequisites = prerequisites,
                UnlockTimingExclusion = requiresUnlock ? "Preparation timing excludes time to meet unlock requirements." : null
            }, canSupply, !canSupply || supplies.Any(supply => supply.NeedsExternalSupply), requiresUnlock);
        }

        private Resolution ResolveCompost(string id, long quantity)
        {
            var material = new Material(ProductionMaterialKind.Item, id);
            var stock = GetStock(material);
            var owned = stock.Inventory.HasValue ? Math.Min(stock.Inventory.Value, quantity) : (decimal?)null;
            SetStock(material, stock.Spend(owned.GetValueOrDefault()));
            var shortage = quantity - owned;
            var supplied = shortage == 0;
            return new(new ProductionChainNode(material.Kind, id, quantity, owned, 0, shortage, shortage,
                null, null, null, null, supplied ? TimeSpan.Zero : null, supplied ? TimeSpan.Zero : null, [], [])
            {
                AvailableStock = stock.Inventory,
                StartingStock = request.Inventory.GetItemQuantity(id),
                UntimedAcquisitionSource = supplied ? null : "Farming compost bins"
            }, true, NeedsExternalSupply: !supplied);
        }
    }
}
