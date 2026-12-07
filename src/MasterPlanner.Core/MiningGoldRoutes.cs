// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace MasterPlanner.Core;

public static partial class ProductionChainCalculator
{
    public sealed record MiningGoldStep(string ActivityId, TimeSpan Duration, decimal EstimatedCredit,
        MiningRewardPhases? PotionPhases = null);
    public sealed record MiningGoldRoute(TimeSpan Duration, IReadOnlyList<MiningGoldStep> Steps,
        IReadOnlyDictionary<string, MiningLogEstimate> Logs);

    private static MiningGoldRoute? ForecastMixedMiningGold(IReadOnlyList<GatheringActivitySnapshot> activities,
        long remaining, ProductionInventory inventory, TimeSpan? baseline, CancellationToken token)
    {
        if (remaining <= 0)
            return null;
        var eligible = activities.Where(activity => activity is
            { IsAvailable: true, HasLiveWrapper: true, IsHidden: false, IsQuestOnly: false, IsIncidental: false, Cycle: MiningCycle }).ToArray();
        var ordinary = eligible.Where(activity => activity.Cycle is MiningCycle { SightingsLogs: null }).ToArray();
        var sightings = eligible.Where(activity => activity.Cycle is MiningCycle { SightingsLogs: not null }).ToArray();
        MiningGoldRoute? best = null;
        Search(remaining, TimeSpan.Zero, [], new Dictionary<string, MiningLogEstimate>(), new Dictionary<string, long>());
        return best;

        void Search(decimal needed, TimeSpan elapsed, IReadOnlyList<MiningGoldStep> steps,
            IReadOnlyDictionary<string, MiningLogEstimate> logsUsed, IReadOnlyDictionary<string, long> dosesUsed)
        {
            token.ThrowIfCancellationRequested();
            var threshold = best?.Duration ?? baseline ?? TimeSpan.MaxValue;
            if (elapsed >= threshold)
                return;
            if (steps.Count != 0)
            {
                foreach (var candidate in ordinary)
                {
                    var source = WithRemainingDoses(candidate, dosesUsed);
                    var tail = GatheringCalculator.Calculate(source, needed, false, countActions: true, countGoldValue: true,
                        cancellationToken: token);
                    if (tail.Duration is not { } time || time >= threshold - elapsed)
                        continue;
                    threshold = elapsed + time;
                    best = new(threshold, [.. steps, new(source.ActivityId, time, needed, tail.MiningPhases)], logsUsed);
                }
            }
            foreach (var candidate in sightings)
            {
                var source = WithRemainingDoses(candidate, dosesUsed);
                if (source.Cycle is not MiningCycle { SightingsLogs: { } logs } cycle || logsUsed.ContainsKey(logs.ItemId) ||
                    logs.Preservation is not (>= 0 and <= 1))
                    continue;
                var bank = inventory.GetItemQuantity(logs.ItemId);
                var stock = (double)logs.Equipped + Math.Max(0, bank ?? 0);
                if (stock <= 0)
                    continue;
                var complete = GatheringCalculator.Calculate(source, needed, false, countActions: true, countGoldValue: true,
                    cancellationToken: token);
                if (steps.Count != 0 && complete.Duration is { } fullTime && complete.MiningHitsRequired is { } required &&
                    required <= stock && fullTime < threshold - elapsed)
                {
                    var supply = new MiningLogEstimate(required, logs.Equipped, bank);
                    var selected = new Dictionary<string, MiningLogEstimate>(logsUsed) { [logs.ItemId] = supply };
                    threshold = elapsed + fullTime;
                    best = new(threshold, [.. steps, new(source.ActivityId, fullTime, needed, complete.MiningPhases)], selected);
                }

                // Reserve the final log before starting its hit. Use the funded prefix only when
                // the target still has a residual to forecast on the next rock.
                if (logs.Preservation == 1 || stock >= (double)long.MaxValue)
                    continue;
                var fundedHits = Math.Floor((stock - 1) / (1 - logs.Preservation.Value)) + 1;
                var prefix = GatheringCalculator.ForecastMiningGoldPrefix(source, fundedHits, token);
                if (prefix.Duration is not { } duration || duration >= threshold - elapsed ||
                    prefix.Output is not > 0 || prefix.Output >= needed || prefix.MiningHitsRequired is not { } used || used > stock)
                    continue;

                var allocation = new Dictionary<string, MiningLogEstimate>(logsUsed) { [logs.ItemId] = new(used, logs.Equipped, bank) };
                var doses = new Dictionary<string, long>(dosesUsed);
                if (cycle.Consumable is { } potion && prefix.MiningDosesUsed > 0)
                    doses[potion.ItemId] = doses.GetValueOrDefault(potion.ItemId) + prefix.MiningDosesUsed;
                Search(needed - prefix.Output.Value, elapsed + duration,
                    [.. steps, new(source.ActivityId, duration, prefix.Output.Value, prefix.MiningPhases)], allocation, doses);
            }
        }
    }

    private static GatheringActivitySnapshot WithRemainingDoses(GatheringActivitySnapshot activity,
        IReadOnlyDictionary<string, long> dosesUsed)
    {
        if (activity.Cycle is not MiningCycle { Consumable: { } potion } rock ||
            !dosesUsed.TryGetValue(potion.ItemId, out var used) || used <= 0)
            return activity;
        var left = Math.Max(0, potion.Equipped - used);
        if (left == 0 && potion.Depleted is { } depleted)
            return activity with
            {
                RawHitInterval = depleted.Interval, EffectiveYield = depleted.Quantity, RawDoubling = depleted.Doubling,
                Cycle = depleted.Cycle with { SightingsLogs = rock.SightingsLogs, InitialProspecting = rock.InitialProspecting }
            };
        var covered = left == 0 || potion.MaximumSpendPerHit == 0 ? 0 : 1 + (left - 1) / potion.MaximumSpendPerHit;
        return activity with { Cycle = rock with { Consumable = potion with { Equipped = left, GuaranteedHits = covered } } };
    }

    public static ProductionChainNode PresentMixedMiningGold(ProductionChainNode first, MiningGoldRoute route) =>
        first with
        {
            UnresolvedQuantity = 0, ProductionDuration = route.Duration, TotalDuration = route.Duration,
            Ingredients = route.Logs.Select(entry => MiningLogNode(entry.Key, entry.Value)).ToArray(),
            DataGaps = [], Gathering = first.Gathering is { } gathering
                ? gathering with { CyclesRequired = null, MiningPhases = null, IsApproximate = true } : null
        };
}
