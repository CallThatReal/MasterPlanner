// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace MasterPlanner.Core;

public sealed record FarmingHerbPlanting(string PatchId, string HerbId, string SeedId,
    int SeedCost, int HarvestQuantity, TimeSpan Growth)
{
    public string? CompostItemId { get; init; }
    public bool Watered { get; init; }
}

/// <summary>An occupied patch without a dependable forecast remains occupied.</summary>
public sealed record FarmingHerbPatch(string PatchId, bool Empty, string? HerbId = null,
    int HarvestQuantity = 0, TimeSpan Remaining = default)
{
    public bool CanHarvestToRelease { get; init; }
    public string? SelectedCompostItemId { get; init; }
    public string? AppliedCompostItemId { get; init; }
    public bool IsWatered { get; init; }
}

public sealed record FarmingHerbSnapshot(IReadOnlyList<FarmingHerbPatch> Patches, IReadOnlyList<FarmingHerbPlanting> Plantings)
{
    public IReadOnlyDictionary<string, IReadOnlyList<RecipeRequirement>>? UnmetPlantingRequirements { get; init; }
    public IReadOnlyList<string> SeedItems { get; init; } = [];
}

public sealed record FarmingHerbEstimate(int Harvests, int NewPlantings)
{
    public int OpeningCropsToHarvest { get; init; }
}

public static class FarmingHerbSchedule
{
    public static int UndoubledLot(int basis, double flat, double multiplierAdjustment, double disease, double pest,
        double diseaseProtection, double pestProtection)
    {
        var penalty = Math.Max(0, disease - diseaseProtection) + Math.Max(0, pest - pestProtection);
        var quantity = (basis + flat) * (1 + multiplierAdjustment) * (1 - penalty / 100);
        return !double.IsFinite(quantity) || quantity > int.MaxValue ? 0 : (int)Math.Max(1, Math.Truncate(quantity));
    }

    public static int FullSeedCost(int basis, double multiplierAdjustment)
    {
        var cost = Math.Max(1, Math.Truncate(basis * (1 + multiplierAdjustment)));
        return double.IsFinite(cost) && cost <= int.MaxValue ? (int)cost : 0;
    }

    public static TimeSpan? GrowthDuration(int basis, double flat, double multiplierAdjustment, double tickInterval)
    {
        var interval = Math.Floor((basis + flat) * (1 + multiplierAdjustment));
        if (!double.IsFinite(interval) || !double.IsFinite(tickInterval) || tickInterval <= 0 ||
            interval < tickInterval || interval / tickInterval > int.MaxValue)
            return null;
        var scheduled = Math.Round(interval / tickInterval) * tickInterval;
        return scheduled < TimeSpan.MaxValue.TotalMilliseconds ? TimeSpan.FromMilliseconds(scheduled) : null;
    }

    // Work identity is shared when a harvest releases a patch or supplies a later dependency.
    internal sealed class Work(TimeSpan duration, bool passive, IReadOnlyList<Work> prerequisites)
    {
        public TimeSpan Duration { get; } = duration;
        public bool Passive { get; } = passive;
        public IReadOnlyList<Work> Prerequisites { get; } = prerequisites;
        public bool IncludesFarming { get; } = passive || prerequisites.Any(work => work.IncludesFarming);
    }

    internal sealed record PatchUse(Work Harvest, TimeSpan RoughRelease);

    internal sealed record Assignment(FarmingHerbPatch Patch, FarmingHerbPlanting? Planting,
        bool TakeExisting, int PlantCount, PatchUse? Previous)
    {
        public bool WaitForOpeningCrop { get; init; }
        public TimeSpan FirstRelease => TakeExisting || WaitForOpeningCrop ? Patch.Remaining : Previous?.RoughRelease ?? TimeSpan.Zero;
    }

    internal static Assignment[]? Assign(FarmingHerbSnapshot farm, string herb, decimal shortage,
        IReadOnlyDictionary<string, PatchUse> used, CancellationToken cancellationToken)
    {
        var assignments = new List<Assignment>();
        var options = farm.Plantings.Where(option => option.HerbId == herb).ToDictionary(option => option.PatchId);
        foreach (var patch in farm.Patches)
        {
            var prior = used.GetValueOrDefault(patch.PatchId);
            var option = options.GetValueOrDefault(patch.PatchId);
            if (option is { SeedCost: <= 0 } or { HarvestQuantity: <= 0 } || option?.Growth <= TimeSpan.Zero)
                option = null;
            var existing = prior is null && patch.HerbId == herb && patch.HarvestQuantity > 0 && patch.Remaining >= TimeSpan.Zero;
            var release = !existing && !patch.Empty && prior is null && patch.CanHarvestToRelease && patch.Remaining >= TimeSpan.Zero;
            if (!existing && !release && !patch.Empty && prior is null)
                continue;
            assignments.Add(new(patch, option, existing, 0, prior) { WaitForOpeningCrop = release });
        }

        // Each patch is an arithmetic sequence of harvest times. Find the first tick
        // that can fill the shortage, then apply its tied harvests in native patch order.
        if (shortage <= 0 || YieldAt(long.MaxValue) < shortage)
            return null;
        long low = 0, high = long.MaxValue;
        while (low < high)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var middle = low + (high - low) / 2;
            if (YieldAt(middle) >= shortage) high = middle;
            else low = middle + 1;
        }
        var remaining = shortage - YieldAt(low - 1);
        var result = new List<Assignment>();
        long harvests = 0;
        foreach (var job in assignments)
        {
            var take = job.TakeExisting && job.Patch.Remaining.Ticks < low;
            if (remaining > 0 && job.TakeExisting && job.Patch.Remaining.Ticks == low)
            {
                take = true;
                remaining -= job.Patch.HarvestQuantity;
            }
            var count = PlantingsAt(job, low - 1);
            if (remaining > 0 && PlantingsAt(job, low) > count)
            {
                count++;
                remaining -= job.Planting!.HarvestQuantity;
            }
            harvests += count + (take ? 1L : 0);
            if (harvests > int.MaxValue)
                return null;
            if (take || count > 0)
                result.Add(job with { TakeExisting = take, PlantCount = count });
        }
        return result.ToArray();

        decimal YieldAt(long tick)
        {
            decimal total = 0;
            foreach (var job in assignments)
            {
                if (job.TakeExisting && job.Patch.Remaining.Ticks <= tick)
                    total += job.Patch.HarvestQuantity;
                total += (decimal)PlantingsAt(job, tick) * (job.Planting?.HarvestQuantity ?? 0);
            }
            return total;
        }

        static int PlantingsAt(Assignment job, long tick) => job.Planting is { } planting && tick >= job.FirstRelease.Ticks
            ? (int)Math.Min(int.MaxValue, (tick - job.FirstRelease.Ticks) / planting.Growth.Ticks) : 0;
    }

    internal static TimeSpan? Add(TimeSpan left, TimeSpan right) =>
        right.Ticks <= long.MaxValue - left.Ticks ? left + right : null;

    internal static int[] BankFundedPlantings(Assignment[] assignments, Dictionary<string, decimal> seedStock)
    {
        if (assignments.Where(job => job.PlantCount > 0).GroupBy(job => job.Planting!.SeedId)
            .All(group => group.Sum(job => (decimal)job.PlantCount * job.Planting!.SeedCost) <= seedStock[group.Key]))
        {
            foreach (var job in assignments.Where(job => job.PlantCount > 0))
                seedStock[job.Planting!.SeedId] -= (decimal)job.PlantCount * job.Planting.SeedCost;
            return assignments.Select(job => job.PlantCount).ToArray();
        }
        var counts = new int[assignments.Length];
        var queue = new PriorityQueue<int, (TimeSpan Finish, int Index)>();
        for (var index = 0; index < assignments.Length; index++)
        {
            var job = assignments[index];
            if (job.PlantCount > 0 && job.Planting is { } planting &&
                Add(job.FirstRelease, planting.Growth) is { } first)
                queue.Enqueue(index, (first, index));
        }
        while (queue.TryDequeue(out var index, out var slot))
        {
            var job = assignments[index];
            var planting = job.Planting!;
            if (seedStock[planting.SeedId] < planting.SeedCost)
                continue;
            seedStock[planting.SeedId] -= planting.SeedCost;
            if (++counts[index] < job.PlantCount && Add(slot.Finish, planting.Growth) is { } next)
                queue.Enqueue(index, (next, index));
        }
        return counts;
    }

    /// <summary>One active worker. Growth waits run concurrently with active work and with each other.</summary>
    internal static TimeSpan? Finish(Work root, CancellationToken cancellationToken)
    {
        var graph = new Dictionary<Work, Job>();
        var ready = new PriorityQueue<Job, (int Priority, int Order)>();
        var running = new PriorityQueue<Job, long>();
        var active = false;
        var now = 0L;
        AddJob(root, false);
        foreach (var job in graph.Values)
            if (job.Pending == 0)
                Enqueue(job);
        while (ready.Count > 0 || running.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (ready.TryPeek(out var next, out _) && (next.Work.Passive || !active))
            {
                ready.Dequeue();
                if (next.Work.Duration.Ticks > long.MaxValue - now)
                    return null;
                active |= !next.Work.Passive;
                running.Enqueue(next, now + next.Work.Duration.Ticks);
                continue;
            }
            if (!running.TryDequeue(out var finished, out now))
                return null;
            if (ReferenceEquals(finished.Work, root))
                return TimeSpan.FromTicks(now);
            active &= finished.Work.Passive;
            foreach (var pending in finished.Dependents)
                if (--pending.Pending == 0)
                    Enqueue(pending);
        }
        return null;

        void Enqueue(Job job) => ready.Enqueue(job, (job.Work.Passive ? 0 : job.FeedsGrowth ? 1 : 2, job.Order));

        Job AddJob(Work work, bool feedsGrowth)
        {
            if (graph.TryGetValue(work, out var existing))
            {
                if (feedsGrowth && !existing.FeedsGrowth)
                {
                    existing.FeedsGrowth = true;
                    foreach (var dependency in work.Prerequisites)
                        AddJob(dependency, true);
                }
                return existing;
            }
            var job = new Job(work, graph.Count, feedsGrowth);
            graph.Add(work, job);
            foreach (var dependency in work.Prerequisites)
                AddJob(dependency, feedsGrowth || work.Passive).Dependents.Add(job);
            return job;
        }
    }

    private sealed class Job(Work work, int order, bool feedsGrowth)
    {
        public Work Work { get; } = work;
        public int Order { get; } = order;
        public bool FeedsGrowth { get; set; } = feedsGrowth;
        public int Pending = work.Prerequisites.Count;
        public List<Job> Dependents { get; } = [];
    }
}
