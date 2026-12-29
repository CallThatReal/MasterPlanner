// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;

using MasterPlanner.Core;
using Work = MasterPlanner.Core.FarmingHerbSchedule.Work;

namespace MasterPlanner.Core;

public static partial class ProductionChainCalculator
{
    private static GatheringActivitySnapshot WithoutAcquisitionDoubling(GatheringActivitySnapshot activity) => activity with
    {
        RawDoubling = 0,
        Cycle = activity.Cycle switch
        {
            FishingCycle fishing => fishing with
            {
                Rates = fishing.Rates with { RawDoubling = 0 },
                Potion = fishing.Potion is { } potion ? potion with
                { DepletedRates = potion.DepletedRates with { RawDoubling = 0 },
                    UnbaitedDepletedRates = potion.UnbaitedDepletedRates with { RawDoubling = 0 } } : null,
                Bait = fishing.Bait is { } bait ? bait with
                { UnbaitedRates = bait.UnbaitedRates is { } unbaited ? unbaited with { RawDoubling = 0 } : null } : null
            },
            ThievingCycle thieving => thieving with { ItemYield = thieving.ItemYieldWithoutDoubling,
                Training = thieving.TrainingWithoutDoubling },
            MiningCycle { Consumable.Depleted: { } tail } rock => rock with
            {
                Consumable = rock.Consumable! with { Depleted = tail with { Doubling = 0 } }
            },
            MiningCycle { FiniteSupplies: { } profile } rock => rock with
            {
                FiniteSupplies = profile with { Profiles = profile.Profiles.Select(phase => phase with { Doubling = 0 }).ToArray() }
            },
            HuntingCycle { FiniteEquipment: { } finite, Rewards: { } rewards } hunt => hunt with
            {
                Rewards = rewards with { Current = rewards.Current with { RawDoubling = 0, RareChance = 0, RawRareChance = 0 },
                    FailureDoubling = 0, HasRareSpecies = false, RawRareChance = 0 },
                Journal = hunt.Journal is { } journal ? journal with { FutureLevels = journal.FutureLevels.Select(row =>
                    row with { Rewards = row.Rewards is { } rates ? rates with { RawDoubling = 0, RareChance = 0, RawRareChance = 0 } : null }).ToArray() } : null,
                FiniteEquipment = finite with { Profiles = finite.Profiles.Select(phase =>
                    phase with { DoublingDelta = 0, RareDelta = 0 }).ToArray() }
            },
            _ => activity.Cycle
        }
    };

    private static GatheringCycle? CaptureCycle(GatheringCycle? cycle, List<object?> keys)
    {
        if (cycle is ThievingCycle thieving)
            return thieving with { Training = CaptureThievingMethod(thieving.Training, keys),
                TrainingWithoutDoubling = CaptureThievingMethod(thieving.TrainingWithoutDoubling, keys) };
        if (cycle is FishingCycle fishing)
        {
            if (fishing.Optimization is { } profile)
            {
                keys.AddRange(profile.Options);
                keys.AddRange(profile.SpecialBases);
                keys.Add(profile with { Options = [], SpecialBases = [], Ordinary = CaptureFishingRates(profile.Ordinary) });
                fishing = fishing with { Optimization = null };
            }
            keys.Add(fishing.Catches.Count);
            keys.AddRange(fishing.Catches);
            return fishing with
            {
                Catches = [],
                Rates = CaptureFishingRates(fishing.Rates),
                Potion = fishing.Potion is { } potion ? potion with
                { DepletedRates = CaptureFishingRates(potion.DepletedRates),
                    UnbaitedDepletedRates = CaptureFishingRates(potion.UnbaitedDepletedRates) } : null,
                Bait = fishing.Bait is { } bait ? bait with
                {
                    UnbaitedRates = bait.UnbaitedRates is { } unbaited ? CaptureFishingRates(unbaited) : null
                } : null
            };
        }
        if (cycle is WoodcuttingCycle { Optimization: { } woodOptimization } optimizedWood)
        {
            keys.AddRange(woodOptimization.Options);
            keys.AddRange(woodOptimization.RewardMultipliers.Cast<object>());
            keys.Add(CaptureCycle(woodOptimization.Ordinary, keys));
            return CaptureCycle(optimizedWood with { Optimization = null }, keys);
        }
        if (cycle is WoodcuttingCycle { FiniteSupplies: { } woodProfile } finiteWood)
        {
            keys.AddRange(woodProfile.Supplies);
            foreach (var phase in woodProfile.Profiles) keys.Add(CaptureCycle(phase, keys));
            return CaptureCycle(finiteWood with { FiniteSupplies = null }, keys);
        }
        if (cycle is WoodcuttingCycle { Rewards: { } rewards } tree)
        {
            keys.Add((rewards.OvergrowthStacks, rewards.HasCompleteRewardTable, rewards.Entries.Count));
            keys.AddRange(rewards.Entries);
            keys.Add((tree.OvergrowthGeneration?.Chance, tree.OvergrowthGeneration?.Recipients.Count));
            if (tree.OvergrowthGeneration is { } generation)
                keys.AddRange(generation.Recipients);
            return tree with { Rewards = null, OvergrowthGeneration = null };
        }
        if (cycle is MiningCycle rock)
        {
            if (rock.Rewards is { } miningRewards)
            {
                keys.Add((miningRewards.PrimarySellValueGp, miningRewards.Limitation, miningRewards.Entries.Count));
                keys.AddRange(miningRewards.Entries);
            }
            if (rock.FiniteSupplies is { } profile)
            {
                keys.Add(profile.Supplies.Count);
                keys.AddRange(profile.Supplies);
                keys.Add(profile.Profiles.Count);
                foreach (var phase in profile.Profiles)
                    keys.Add(phase with { Cycle = (MiningCycle)CaptureCycle(phase.Cycle, keys)! });
            }
            if (rock.Optimization is { } optimization)
            {
                keys.Add(optimization with { Options = [], Ordinary = optimization.Ordinary with
                    { Cycle = (MiningCycle)CaptureCycle(optimization.Ordinary.Cycle, keys)! } });
                keys.AddRange(optimization.Options);
            }
            return rock with
            {
                Rewards = null,
                Consumable = rock.Consumable is { Depleted: { } depleted } effect
                    ? effect with { Depleted = depleted with { Cycle = (MiningCycle)CaptureCycle(depleted.Cycle, keys)! } }
                    : rock.Consumable,
                FiniteSupplies = null, Optimization = null
            };
        }
        if (cycle is AgilityCycle agility)
        {
            keys.Add(agility.Obstacles.Count);
            keys.AddRange(agility.Obstacles);
            keys.Add(agility.EntryCosts.Count);
            keys.AddRange(agility.EntryCosts);
            return agility with { Obstacles = [], EntryCosts = [] };
        }
        if (cycle is not HuntingCycle hunting)
            return cycle;
        if (hunting.Rewards is { } huntingRewards)
        {
            keys.Add((huntingRewards.Current, huntingRewards.FailureDoubling, huntingRewards.Products.Count, huntingRewards.Findings.Count));
            keys.AddRange(huntingRewards.Products);
            keys.AddRange(huntingRewards.Findings);
            if (huntingRewards.Potion is { } potion)
            {
                keys.Add((potion.ItemId, potion.Equipped, potion.Preservation, potion.DepletedProducts.Count, potion.DepletedFindings.Count));
                keys.AddRange(potion.DepletedProducts);
                keys.AddRange(potion.DepletedFindings);
            }
        }
        if (hunting.Journal is { } journal)
        {
            keys.Add((journal.Experience, journal.TrackingExperience, journal.CaptureExperience, journal.FutureLevels.Count));
            keys.AddRange(journal.FutureLevels);
        }
        if (hunting.FiniteEquipment is { } finite)
        {
            keys.AddRange(finite.Supplies);
            foreach (var phase in finite.Profiles)
            {
                keys.Add(phase with { Products = [], Findings = [] });
                keys.AddRange(phase.Products);
                keys.AddRange(phase.Findings);
            }
        }
        if (hunting.Optimization is { } huntingOptimization)
        {
            keys.AddRange(huntingOptimization.Options);
            keys.AddRange(huntingOptimization.BaseProducts);
            keys.AddRange(huntingOptimization.BaseFindings);
            keys.Add((huntingOptimization.QuantityFlat, huntingOptimization.OrdinaryQuantityPercent));
        }
        return hunting with { Journal = null, Rewards = null, FiniteEquipment = null, Optimization = null };

        FishingRates CaptureFishingRates(FishingRates phase)
        {
            keys.Add(phase.SpecialRewards?.Count);
            if (phase.SpecialRewards is { } rewards)
                keys.AddRange(rewards);
            return phase with { SpecialRewards = null };
        }
    }

    public static GatheringActivitySnapshot? RecommendFishingGold(IEnumerable<GatheringActivitySnapshot> activities, long remaining) =>
        RecommendGatheringReward<FishingCycle>(activities, remaining, new ProductionInventory(null), gold: true);

    public static GatheringActivitySnapshot? RecommendMiningReward(IEnumerable<GatheringActivitySnapshot> activities, long remaining,
        ProductionInventory inventory, bool gold, CancellationToken token = default) =>
        RecommendGatheringReward<MiningCycle>(activities, remaining, inventory, gold, token);

    public static (GatheringActivitySnapshot? Winner, IReadOnlyList<string> Untimed, MiningGoldRoute? Mixed) RankMiningReward(
        IEnumerable<GatheringActivitySnapshot> activities, long remaining, ProductionInventory inventory, bool gold,
        CancellationToken token = default)
    {
        var untimed = new List<string>();
        var candidates = activities.ToArray();
        var winner = RecommendGatheringReward<MiningCycle>(candidates, remaining, inventory, gold, token, untimed);
        var baseline = winner is null ? null : GatheringCalculator.Calculate(winner, remaining, false,
            countActions: true, countGoldValue: gold, cancellationToken: token).Duration;
        var mixed = gold ? ForecastMixedMiningGold(candidates, remaining, inventory, baseline, token) : null;
        if (mixed is not null)
            winner = candidates.First(activity => activity.ActivityId == mixed.Steps[0].ActivityId);
        return (winner, untimed, mixed);
    }

    public static GatheringActivitySnapshot? RecommendThievingGold(IEnumerable<GatheringActivitySnapshot> activities, long remaining) =>
        RecommendGatheringReward<ThievingCycle>(activities, remaining, new ProductionInventory(null), gold: true);

    private static GatheringActivitySnapshot? RecommendGatheringReward<TCycle>(IEnumerable<GatheringActivitySnapshot> activities,
        long remaining, ProductionInventory inventory, bool gold, CancellationToken token = default,
        List<string>? untimed = null) where TCycle : GatheringCycle
    {
        GatheringActivitySnapshot? best = null;
        TimeSpan? fastest = null;
        foreach (var activity in activities)
        {
            if (activity is not { IsAvailable: true, HasLiveWrapper: true, IsHidden: false, IsQuestOnly: false, IsIncidental: false,
                Cycle: TCycle })
                continue;
            token.ThrowIfCancellationRequested();
            if (!gold && activity.Cycle is MiningCycle && MiningPerHitDropChance(activity) is not > 0)
                continue;
            var estimate = GatheringCalculator.Calculate(activity, remaining, false, countActions: true, countGoldValue: gold,
                cancellationToken: token);
            if (estimate.Duration is null)
                untimed?.Add(activity.ActivityId);
            if (activity.Cycle is MiningCycle { SightingsLogs: { } logs } &&
                (estimate.MiningHitsRequired is not { } needed ||
                 new MiningLogEstimate(needed, logs.Equipped, inventory.GetItemQuantity(logs.ItemId)).NeedsExternalSupply))
                continue;
            if (estimate.Duration is { } duration && (fastest is null || duration < fastest))
            {
                best = activity;
                fastest = duration;
            }
        }
        return best;
    }

    public static decimal? MiningPerHitDropChance(GatheringActivitySnapshot activity)
    {
        if (activity.Cycle is not MiningCycle { RewardItemId: { } item, Rewards.Entries: { } rewards })
            return null;
        var rolls = rewards.Where(row => row.ItemId == item && row.Cadence == GatheringRewardCadence.OnHit).ToArray();
        if (rolls.Length == 0 || rolls.Any(row => row.Chance is not (>= 0 and <= 1) || row.Quantity <= 0))
            return null;
        return 1m - rolls.Aggregate(1m, (miss, row) => miss * (1m - (decimal)row.Chance));
    }

    public static ProductionChainEstimates Calculate(GatheringObjectiveTarget target, GatheringActivitySnapshot activity,
        ProductionInventory inventory, CancellationToken cancellationToken = default)
    {
        var estimates = CalculateGathering(target, activity, inventory, acquisition: null, cancellationToken);
        return activity.Cycle is ThievingCycle && !target.AcquisitionOnly
            ? estimates with { Expected = AddThievingHealingRows(estimates.Expected) }
            : estimates;
    }

    public static ProductionChainNode CalculateHuntingPlan(GatheringObjectiveTarget target, GatheringActivitySnapshot activity,
        ProductionInventory inventory, ProductionPlanRequest? acquisition, CancellationToken cancellationToken = default)
        => OptimizeHuntingObjective(target, activity, inventory, acquisition, cancellationToken, null);

    internal static ProductionChainNode CalculatePreparedHunting(GatheringObjectiveTarget target, GatheringActivitySnapshot activity,
        ProductionInventory inventory, ProductionPlanRequest? acquisition, CancellationToken cancellationToken,
        Lazy<HuntingProgressionForecaster.Scratch>? huntingScratch)
        => OptimizeHuntingObjective(target, activity, inventory, acquisition, cancellationToken, huntingScratch);

    internal static ProductionChainNode CalculatePreparedHuntingCore(GatheringObjectiveTarget target, GatheringActivitySnapshot activity,
        ProductionInventory inventory, ProductionPlanRequest? acquisition, CancellationToken cancellationToken,
        Lazy<HuntingProgressionForecaster.Scratch>? huntingScratch)
        => CalculatePreparedHuntingCore(target, activity, inventory, acquisition, cancellationToken, huntingScratch, null);

    private static ProductionChainNode CalculatePreparedHuntingCore(GatheringObjectiveTarget target, GatheringActivitySnapshot activity,
        ProductionInventory inventory, ProductionPlanRequest? acquisition, CancellationToken cancellationToken,
        Lazy<HuntingProgressionForecaster.Scratch>? huntingScratch, Allocations? opening, Scenario? huntingScenario = null)
        => CalculateGathering(target, activity, acquisition?.Inventory ?? inventory, acquisition, cancellationToken,
            prepareHunting: true, huntingScratch: huntingScratch, huntingOpening: opening, huntingScenario: huntingScenario).Expected;

    private static ProductionChainEstimates CalculateGathering(GatheringObjectiveTarget target, GatheringActivitySnapshot activity,
        ProductionInventory inventory, ProductionPlanRequest? acquisition, CancellationToken cancellationToken,
        bool prepareHunting = false, Lazy<HuntingProgressionForecaster.Scratch>? huntingScratch = null, Allocations? huntingOpening = null, Scenario? huntingScenario = null,
        GatheringCalculator.Estimate? projectedAgility = null)
    {
        var expected = CalculatePlan(false);
        return new(expected, prepareHunting ? expected : CalculatePlan(true));

        ProductionChainNode CalculatePlan(bool conservative)
        {
            var matches = activity.ActivityId == target.ActivityId && activity.Identity?.SkillId == target.SkillId && !activity.IsIncidental;
            var hunting = activity.Cycle as HuntingCycle;
            var trapId = hunting?.TrapItemId;
            var traps = trapId is null ? null : inventory.GetItemQuantity(trapId);
            var huntingBaitId = target.RequiredHuntingBaitId ?? hunting?.Bait?.ItemId ?? hunting?.SelectedBaitItemId;
            var baitStock = huntingBaitId is null ? null : inventory.GetItemQuantity(huntingBaitId);
            var fullyBaited = target.RequiredHuntingBaitId ??
                (target.BudgetSelectedHuntingBait ? hunting?.SelectedBaitItemId ?? hunting?.Bait?.ItemId : null);
            var estimate = (!conservative ? projectedAgility : null) ?? (target.AcquisitionOnly
                ? new GatheringCalculator.Estimate(null, null, null, [])
                : matches && activity.Cycle is not null && (!activity.IsHidden || !activity.IsAvailable)
                ? GatheringCalculator.Calculate(activity, target.Remaining, conservative, availableTraps: traps,
                    countActions: true, availableHuntingBait: baitStock, countWoodcuttingDamage: target.CountWoodcuttingDamage,
                    countGoldValue: target.CountGoldValue, requireFailureFreeCapture: target.RequireFailureFreeCapture,
                    requiredHuntingBaitId: fullyBaited, cancellationToken: cancellationToken)
                : new GatheringCalculator.Estimate(null, null, null, [new(target.ActivityId, "Effective activity statistics are unavailable.")]));
            var resolved = estimate.Cycles is not null ||
                (target.CountWoodcuttingDamage || activity.Cycle is AgilityCycle or MiningCycle) && estimate.Duration.HasValue;
            var supplies = new List<ProductionChainNode>();
            if (trapId is not null && estimate.TrapsRequired > 0)
                AddSupply(trapId, estimate.TrapsRequired, traps, activity.TrapAcquisition);
            if (activity.Cycle is FishingCycle { Bait: { } bait } && estimate.BaitRequired > 0)
                AddSupply(bait.ItemId, estimate.BaitRequired, bait.Stock);
            if (huntingBaitId is not null && (estimate.Duration.HasValue || fullyBaited is not null))
                AddSupply(huntingBaitId, estimate.Duration.HasValue ? estimate.BaitRequired : null, baitStock);
            if (activity.Cycle is MiningCycle { SightingsLogs: { } logs } && estimate.MiningHitsRequired is { } requiredLogs)
                supplies.Add(MiningLogNode(logs.ItemId, new(requiredLogs, logs.Equipped, inventory.GetItemQuantity(logs.ItemId))));
            if (activity.Cycle is ThievingCycle { Lockpicks: { } picks } && estimate.Cycles is { } attempts)
            {
                var stock = new MiningLogEstimate(picks.Required(attempts), picks.Equipped, inventory.GetItemQuantity(picks.ItemId));
                supplies.Add(MiningLogNode(picks.ItemId, stock) with { MiningLogs = null, Lockpicks = stock });
            }
            supplies.AddRange(estimate.ThievingSupplies.Select(entry => ThievingEquippedSupply(entry.Supply, entry.Used)));
            if (estimate.ThievingFood is { } foodUse)
                supplies.Add(ThievingFoodSupply(foodUse.Id, foodUse.Used, inventory.GetItemQuantity(foodUse.Id) ?? foodUse.Stock));
            if (matches && activity.Cycle is AgilityCycle agility)
            {
                if (estimate.AgilitySupplies is { } finiteAgility)
                    supplies.AddRange(finiteAgility.Materials);
                foreach (var cost in agility.EntryCosts)
                {
                    var stock = AgilityEntryStock(inventory, cost);
                    decimal? needed = estimate.AgilityEntryBudget?.Required is { } entries && cost.Quantity > 0 &&
                        entries <= long.MaxValue / cost.Quantity ? (decimal)entries * cost.Quantity : null;
                    decimal? used = stock is { } balance && needed is { } quantity ? Math.Min(balance, quantity) : null;
                    var shortage = needed - used;
                    if (shortage is null && stock is { } available && available < cost.Quantity)
                        shortage = cost.Quantity - available;
                    supplies.Add(new ProductionChainNode(cost.Kind, cost.Id, needed, used, 0, shortage, shortage,
                        null, null, null, null, null, null, [], [])
                    { AvailableStock = stock, AgilityStartingCost = needed == 0 ? null : cost.Quantity });
                }
            }
            var gaps = acquisition is not null && hunting is not null
                ? estimate.Gaps.Where(gap => gap.Reason != GatheringCalculator.HuntingBaitAcquisitionExcluded).ToArray()
                : estimate.Gaps;
            var result = new ProductionChainNode(ProductionMaterialKind.Item, activity.ItemId, target.Remaining, 0, 0,
                target.Remaining, resolved ? 0 : target.Remaining, null, null, null, estimate.Duration,
                resolved ? TimeSpan.Zero : null, estimate.Duration, supplies.AsReadOnly(), gaps)
            {
                Gathering = new(target.ActivityId, estimate.Cycles)
                {
                    Identity = activity.Identity,
                    ThievingLethalRisk = estimate.ThievingLethalRisk,
                    ThievingHealing = estimate.ThievingHealing,
                    UsesHuntingBait = hunting?.Bait is not null && estimate.BaitRequired > 0 && estimate.Duration.HasValue,
                    IsApproximate = estimate.IsApproximate,
                    MiningPhases = estimate.MiningPhases,
                    AgilitySupplies = estimate.AgilitySupplies,
                    AgilityLethalRisk = estimate.AgilitySupplies?.Lethal == true,
                    AgilityTraining = estimate.AgilityTraining.Count == 0 ? null : estimate.AgilityTraining,
                    AgilityPaidEntries = estimate.AgilityPaidEntries,
                    AgilityTicketBudget = estimate.AgilityEntryBudget
                },
                IsLocked = !activity.IsAvailable, UsesBaseStats = activity.UsesBaseStats, Prerequisites = activity.Prerequisites
            };
            if (prepareHunting && hunting is not null && result.ProductionDuration.HasValue)
            {
                if (acquisition is not null)
                {
                    result = PrepareHuntingSupplies(result, acquisition, cancellationToken, huntingScratch,
                        estimate.HuntingEquipmentSpent, huntingOpening, huntingScenario, out var prepared);
                    if (!result.IsAcquisitionBlocked && result.Gathering?.HuntingPreparationPartial == false &&
                        prepared.HuntingJournals?.GetValueOrDefault(activity.ActivityId) is { } advanced &&
                        hunting.Journal is { } openingJournal && advanced.JournalXp > openingJournal.Experience)
                    {
                        var revisedCycle = AdvanceHuntingJournal(hunting, advanced.JournalXp, advanced.Discovered);
                        if (revisedCycle.FiniteEquipment is { } revisedFinite)
                            revisedCycle = revisedCycle with { FiniteEquipment = revisedFinite with { Supplies = revisedFinite.Supplies.Select(supply =>
                                supply with { Equipped = Math.Max(0, supply.Equipped -
                                    (prepared.EquippedSupplies.GetValueOrDefault(supply.ItemId) -
                                        (huntingOpening?.EquippedSupplies.GetValueOrDefault(supply.ItemId) ?? 0) -
                                        (estimate.HuntingEquipmentSpent?.GetValueOrDefault(supply.ItemId) ?? 0))) }).ToArray() } };
                        var revised = GatheringCalculator.Calculate(activity with { Cycle = revisedCycle }, target.Remaining, conservative,
                            availableTraps: traps, countActions: true, availableHuntingBait: baitStock, countGoldValue: target.CountGoldValue,
                            requireFailureFreeCapture: target.RequireFailureFreeCapture, requiredHuntingBaitId: fullyBaited,
                            cancellationToken: cancellationToken);
                        if (revised.Duration is { } revisedTime && revised.TrapsRequired <= estimate.TrapsRequired &&
                            revised.BaitRequired <= estimate.BaitRequired && AddTime(result.PreparationDuration, revisedTime) is { } revisedTotal)
                        {
                            estimate = revised;
                            hunting = revisedCycle;
                            result = result with { ProductionDuration = revisedTime, TotalDuration = revisedTotal,
                                Gathering = result.Gathering! with { CyclesRequired = revised.Cycles, IsApproximate = revised.IsApproximate } };
                        }
                    }
                }
                else
                {
                    var missing = supplies.Any(supply => supply.ShortageQuantity != 0);
                    result = result with
                    {
                        IsAcquisitionBlocked = missing, PreparationDuration = missing ? null : TimeSpan.Zero,
                        Gathering = result.Gathering! with { HasHuntingPreparation = true, HuntingPreparationPartial = missing }
                    };
                }
            }
            if (estimate.HuntingPotionCharges is { } charges && hunting?.Rewards?.Potion is { } potion)
                result = WithHuntingPotion(result, potion, charges);
            if (hunting?.FiniteEquipment is { } finite && estimate.HuntingEquipmentSpent is { } spent)
                result = result with { Ingredients = [.. result.Ingredients!, .. HuntingEquipmentNodes(finite, spent)] };
            return result;

            void AddSupply(string id, decimal? needed, long? stock, HuntingTrapAcquisition? acquisition = null)
            {
                decimal? used = stock is { } quantity && needed is { } required ? Math.Min(required, Math.Max(0, quantity)) : null;
                var supply = new ProductionChainNode(ProductionMaterialKind.Item, id, needed, used, 0, needed - used, needed - used,
                    null, null, null, null, null, null, [], [])
                    { AvailableStock = stock };
                supplies.Add(WithHuntingTrapAcquisition(supply, acquisition));
            }
        }
    }

    private static ProductionChainNode PrepareHuntingSupplies(ProductionChainNode hunt, ProductionPlanRequest request,
        CancellationToken token, Lazy<HuntingProgressionForecaster.Scratch>? huntingScratch,
        IReadOnlyDictionary<string, long>? equipmentSpent, Allocations? opening, Scenario? fundedScenario, out Allocations prepared)
    {
        var scenario = fundedScenario ?? new Scenario(request, GetCatalog(request), conservative: false, cancellationToken: token,
            huntingScratch: huntingScratch);
        if (opening is { } funded) scenario.SetHuntingOpening(funded);
        scenario.ReserveHuntingEquipment(equipmentSpent);
        var shortages = hunt.Ingredients!.Count(supply => supply.ShortageQuantity is not 0);
        var risk = (request.Model == CalculationModel.Expected ? .05 : .01) / Math.Max(1, shortages);
        var materials = scenario.ResolveHuntingPreparation(hunt.Ingredients!, risk, out prepared);
        var nodes = materials.Select(material => material.Node).ToArray();
        var blocked = HasUnavailableSupply(nodes);
        var partial = blocked || materials.Any(material => !material.IsResolved) || nodes.Any(HasUntimedPreparation);
        var knownTicks = nodes.Sum(KnownPreparationTicks);
        var preparation = knownTicks <= long.MaxValue && (!partial || knownTicks > 0)
            ? TimeSpan.FromTicks((long)knownTicks) : (TimeSpan?)null;
        var totalTicks = knownTicks + hunt.ProductionDuration!.Value.Ticks;
        return hunt with
        {
            PreparationDuration = preparation,
            TotalDuration = totalTicks <= long.MaxValue ? TimeSpan.FromTicks((long)totalTicks) : null,
            Ingredients = nodes,
            IsAcquisitionBlocked = blocked || materials.Any(material => material.RequiresUnlock),
            Gathering = hunt.Gathering! with { HasHuntingPreparation = true, HuntingPreparationPartial = partial }
        };

    }

    private static bool HasUnavailableSupply(IReadOnlyList<ProductionChainNode> supply) => supply.Any(node =>
            node.IsLocked || node.IsAcquisitionBlocked ||
            node.UnresolvedQuantity != 0 && !node.IsGoldFundingShortage && node.UntimedAcquisitionSource is null &&
                node.PassiveAcquisitionSource is null || node.Ingredients is { } children && HasUnavailableSupply(children));

    private static bool HasUntimedPreparation(ProductionChainNode node) => node.ShopPurchase is not null ||
            node.IsGoldFundingShortage || node.UntimedAcquisitionSource is not null || node.PassiveAcquisitionSource is not null ||
            node.UnlockTimingExclusion is not null || node.TotalDuration is null ||
            node.Ingredients?.Any(HasUntimedPreparation) == true;

    private static decimal KnownPreparationTicks(ProductionChainNode node) => node.TotalDuration is { } total ? total.Ticks
            : (node.ProductionDuration?.Ticks ?? 0m) + (node.Ingredients?.Sum(KnownPreparationTicks) ?? 0);
    private static IEnumerable<ProductionChainNode> HuntingEquipmentNodes(HuntingFiniteProfile profile, IReadOnlyDictionary<string, long> spent) =>
        profile.Supplies.Where(supply => spent.GetValueOrDefault(supply.ItemId) > 0).Select(supply =>
        {
            var charges = spent[supply.ItemId];
            return new ProductionChainNode(ProductionMaterialKind.Item, supply.ItemId, charges, charges,
                0, 0, 0, null, 0, [], TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero, [], [])
                { AvailableStock = supply.Equipped, EquippedConsumable = true };
        });

    private static ProductionChainNode WithHuntingPotion(ProductionChainNode hunt, HuntingPotionSupply potion, long charges) =>
        hunt with
        {
            Ingredients = [.. hunt.Ingredients!, new ProductionChainNode(ProductionMaterialKind.Item, potion.ItemId,
                charges, charges, 0, 0, 0, null, 0, [], TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero, [], [])
                { AvailableStock = potion.Equipped, EquippedConsumable = true }]
        };

    public static ProductionChainNode WithHuntingTrapAcquisition(ProductionChainNode supply, HuntingTrapAcquisition? acquisition) =>
        acquisition is not null && supply.ShortageQuantity > 0
            ? supply with { IsAcquisitionBlocked = true, Prerequisites = acquisition.Prerequisites }
            : supply;

    private static ProductionChainNode MiningLogNode(string id, MiningLogEstimate logs) =>
        new(ProductionMaterialKind.Item, id, logs.Required, logs.EquippedUsed + logs.BankUsed, 0,
            logs.Shortage, logs.Shortage, null, null, null, null, null, null, [], [])
        {
            AvailableStock = logs.Bank is { } bank ? (decimal)logs.Equipped + bank : null,
            MiningLogs = logs
        };

    public static IReadOnlyList<object?> CaptureInputs(GatheringObjectiveTarget target, GatheringActivitySnapshot activity,
        ProductionInventory inventory)
    {
        var keys = new List<object?> { target };
        keys.Add(activity with { Prerequisites = [], TrapAcquisition = null, Cycle = CaptureCycle(activity.Cycle, keys) });
        keys.AddRange(activity.Prerequisites);
        if (activity.Cycle is ThievingCycle { Lockpicks: { } lockpicks })
            keys.Add(inventory.GetItemQuantity(lockpicks.ItemId));
        if (activity.Cycle is HuntingCycle hunting &&
            (target.RequiredHuntingBaitId ?? hunting.Bait?.ItemId ?? hunting.SelectedBaitItemId) is { } bait)
            keys.Add(inventory.GetItemQuantity(bait));
        if (activity.Cycle is HuntingCycle { TrapItemId: { } trap })
        {
            keys.Add(inventory.GetItemQuantity(trap));
            keys.Add(activity.TrapAcquisition is not null);
            if (activity.TrapAcquisition is { } acquisition)
                keys.AddRange(acquisition.Prerequisites);
        }
        if (activity.Cycle is MiningCycle { SightingsLogs: { } logs })
            keys.Add(inventory.GetItemQuantity(logs.ItemId));
        if (activity.Cycle is AgilityCycle agility)
            foreach (var cost in agility.EntryCosts)
                keys.Add(AgilityEntryStock(inventory, cost));
        return keys;
    }

    private static long? AgilityEntryStock(ProductionInventory inventory, AgilityEntryCost cost) =>
        cost.Kind == ProductionMaterialKind.Currency ? inventory.GetCurrencyQuantity(cost.Id) : inventory.GetItemQuantity(cost.Id);
    public static ProductionChainEstimates Calculate(ProductionPlanRequest request)
    {
        var catalog = GetCatalog(request);
        var huntingScratch = NewHuntingScratch();
        var item = new Material(ProductionMaterialKind.Item, request.Target.ItemId);
        var expected = new Scenario(request, catalog, conservative: false, huntingScratch: huntingScratch)
            .Resolve(item, request.Target.Quantity, allocateStock: false).Node;
        var pilotFunding = new Scenario.PilotFundingCache();
        var optimized = OptimizeSmithingProduction(request, request.Target,
            OptimizeCookingProduction(request, request.Target, expected, huntingScratch), huntingScratch, pilotFunding: pilotFunding);
        if (!HasCookingParentProfile(request, request.Target))
            optimized = new Scenario(request, catalog, conservative: false, huntingScratch: huntingScratch)
                { _pilotFundingCache = pilotFunding }.CompareGatheringParent(request.Target, optimized);
        return new ProductionChainEstimates(
            WithConfidenceFallback(request, optimized),
            new Scenario(request, catalog, conservative: true, huntingScratch: huntingScratch)
                .Resolve(item, request.Target.Quantity, allocateStock: false).Node);
    }

    private static bool HasCookingParentProfile(ProductionPlanRequest request, ProductionTarget target) =>
        target.SourceRecipeId is not null && request.Recipes?.Any(row => row.RecipeId == target.SourceRecipeId &&
            row.Stats?.Cooking?.Optimization is { Options.Count: > 0 }) == true;

    private static ProductionChainNode WithConfidenceFallback(ProductionPlanRequest request, ProductionChainNode root)
    {
        return request.Model is not null && RequiresFallback(root)
            ? root with { HasConfidenceFallback = true } : root;

        static bool RequiresFallback(ProductionChainNode node) =>
            node.HasConfidenceFallback || node.IsLocked || node.UsesBaseStats || node.IsAcquisitionBlocked ||
            (node.UnresolvedQuantity != 0 && !node.IsGoldFundingShortage) || node.Ingredients?.Any(RequiresFallback) == true;
    }

    public sealed record RecipeCandidate(int Index, ProductionTarget Target)
    {
        public double? EffectiveCompletionXp { get; init; }
        public double? ExpectedGpPerCraft { get; init; }
    }
    public sealed record RankedRecipe(RecipeCandidate Candidate, ProductionChainNode Estimate)
    {
        public bool IsRecommended { get; init; }
    }

    public static RankedRecipe? RankRecipes(ProductionPlanRequest request, IReadOnlyList<RecipeCandidate> candidates,
        CancellationToken cancellationToken, RecipeCandidate? fallback = null, bool allowSingleCompleteRoute = false)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var catalog = GetCatalog(request);
        var huntingScratch = NewHuntingScratch();
        var pilotFunding = new Scenario.PilotFundingCache();
        RankedRecipe? best = null;
        RankedRecipe? defaultEstimate = null;
        var optionalCooking = OptionalSearchLimit.Adaptive(cancellationToken);
        // Establish the fastest completed baseline before sharing the optional allowance.
        var baselines = new Dictionary<RecipeCandidate, Resolution>();
        RecipeCandidate? priority = null;
        RankedRecipe? fastest = null;
        if (candidates.Count > 1 && candidates.Any(candidate => candidate.Target.SourceSkillId is
            "MelvorBase:Cooking" or "MelvorBase:Smithing" or "MelvorBase:Crafting" or "MelvorBase:Beastcrafting" or "MelvorBase:Fletching" or "MelvorBase:Runecrafting" or "MelvorBase:Herblore"))
        {
            foreach (var candidate in candidates)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (candidate.Target is not { Quantity: > 0, SourceRecipeId: not null } target)
                    continue;
                var baseline = Baseline(target);
                baselines[candidate] = baseline;
                if (Qualified(target, baseline) && (fastest is null ||
                    baseline.Node.TotalDuration < fastest.Estimate.TotalDuration ||
                    baseline.Node.TotalDuration == fastest.Estimate.TotalDuration && BreaksTie(candidate, baseline.Node, fastest)))
                    fastest = new(candidate, baseline.Node);
            }
            priority = fastest?.Candidate;
            if (priority is not null)
                baselines[priority] = Estimate(priority.Target, baselines[priority]);
        }
        var qualified = 0;
        foreach (var candidate in candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var target = candidate.Target;
            if (target.Quantity <= 0 || target.SourceRecipeId is null)
                continue;
            var baseline = baselines.TryGetValue(candidate, out var cached) ? cached : Baseline(target);
            var resolution = candidate == priority ? baseline : Estimate(target, baseline);
            if (candidate == fallback)
                defaultEstimate = new(candidate, WithConfidenceFallback(request, resolution.Node));
            if (!Qualified(target, resolution))
                continue;
            qualified++;
            if (best is null || resolution.Node.TotalDuration < best.Estimate.TotalDuration ||
                resolution.Node.TotalDuration == best.Estimate.TotalDuration && BreaksTie(candidate, resolution.Node, best))
                best = new(candidate, WithConfidenceFallback(request, resolution.Node)) { IsRecommended = true };
        }
        cancellationToken.ThrowIfCancellationRequested();
        return qualified >= (allowSingleCompleteRoute ? 1 : 2) ? best : defaultEstimate ??
            (fallback is null ? null : new(fallback, WithConfidenceFallback(request, Estimate(fallback.Target, Baseline(fallback.Target)).Node)));

        static bool Qualified(ProductionTarget target, Resolution result) =>
            result.IsResolved && IsCompleteEstimate(result.Node) &&
            (target.SourceSkillId != "MelvorBase:Herblore" || !HasFundingGap(result.Node));

        Resolution Baseline(ProductionTarget target) =>
            new Scenario(request, catalog, conservative: false, cancellationToken: cancellationToken, rankedTarget: target,
                huntingScratch: huntingScratch)
                .Resolve(new(ProductionMaterialKind.Item, target.ItemId), target.Quantity, allocateStock: false);

        Resolution Estimate(ProductionTarget target, Resolution result)
        {
            var compareRecursive = priority is null || priority.Target == target;
            var node = OptimizeSmithingProduction(request, target,
                OptimizeCookingProduction(request, target, result.Node, huntingScratch, cancellationToken, optionalCooking, compareRecursive),
                huntingScratch, cancellationToken, optionalCooking, pilotFunding);
            if (compareRecursive && !HasCookingParentProfile(request, target))
                node = new Scenario(request, catalog, conservative: false, cancellationToken: cancellationToken,
                    rankedTarget: target, huntingScratch: huntingScratch)
                    { _pilotFundingCache = pilotFunding }.CompareGatheringParent(target, node);
            return target.SourceSkillId is ("MelvorBase:Smithing" or "MelvorBase:Crafting" or "MelvorBase:Beastcrafting" or "MelvorBase:Fletching" or "MelvorBase:Runecrafting" or "MelvorBase:Herblore") && IsCompleteEstimate(node)
                ? new Resolution(node, true) : result with { Node = node };
        }

        static bool BreaksTie(RecipeCandidate candidate, ProductionChainNode estimate, RankedRecipe best)
        {
            var count = (double?)estimate.ExpectedCrafts;
            var bestCount = (double?)best.Estimate.ExpectedCrafts;
            var xp = candidate.EffectiveCompletionXp * count;
            var bestXp = best.Candidate.EffectiveCompletionXp * bestCount;
            if (xp.HasValue && bestXp.HasValue && xp != bestXp)
                return xp > bestXp;
            return candidate.ExpectedGpPerCraft * count > best.Candidate.ExpectedGpPerCraft * bestCount;
        }

        static bool IsCompleteEstimate(ProductionChainNode node) =>
            (node.MiningLogs ?? node.Lockpicks) is { } supply ? !supply.NeedsExternalSupply :
            !node.IsLocked && !node.IsAcquisitionBlocked && !node.UsesBaseStats &&
            (node.UnresolvedQuantity == 0 || node.IsGoldFundingShortage) && node.TotalDuration.HasValue &&
            node.DataGaps.All(gap => gap.Reason == "Failed attempts can deal damage. Food and survival are not estimated.") &&
            (node.Ingredients?.All(IsCompleteEstimate) ?? false);
    }

    /// <summary>Captures values that can affect this target, including alternate routes and their dependencies.</summary>
    public static IReadOnlyList<object?> CaptureInputs(ProductionPlanRequest request, IReadOnlyList<ProductionTarget>? targets = null,
        CancellationToken cancellationToken = default)
    {
        var catalog = GetCatalog(request);
        var seen = new HashSet<(string ItemId, bool Root)>();
        var keys = new List<object?> { request.Recipes is null, request.RecipeDefinitions is null,
            request.GatheringSources is null, request.UsesFullInputCosts, request.Model };
        foreach (var target in targets ?? [request.Target])
        {
            keys.Add(target);
            seen.Remove((target.ItemId, true));
            Visit(target.ItemId, target);
        }
        if (keys.OfType<RecipeRequirement>().Any(requirement => requirement.FishingUnlockXp is not null))
            AddValues(request.FishingUnlockTraining);
        return keys.AsReadOnly();

        void Visit(string itemId, ProductionTarget? source = null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var root = source is not null;
            if (!seen.Add((itemId, root)))
                return;

            keys.Add((itemId, root));
            if (!root)
                keys.Add(request.Inventory.GetItemQuantity(itemId));
            if ((!root || !RequiresRecipe(source)) && request.FarmingHerbs is { } farm)
            {
                var plantings = farm.Plantings.Where(planting => planting.HerbId == itemId).ToArray();
                var patches = farm.Patches.Where(patch => patch.HerbId == itemId || plantings.Any(planting =>
                    planting.PatchId == patch.PatchId)).Select(patch => patch.HerbId == itemId || patch.CanHarvestToRelease
                        ? patch : new FarmingHerbPatch(patch.PatchId, patch.Empty)).ToArray();
                AddValues(patches);
                AddValues(plantings);
                AddValues(farm.UnmetPlantingRequirements?.GetValueOrDefault(itemId));
                foreach (var seed in plantings.Select(planting => planting.SeedId).Distinct(StringComparer.Ordinal))
                    Visit(seed);
                foreach (var compost in plantings.Select(planting => planting.CompostItemId).OfType<string>().Distinct(StringComparer.Ordinal))
                    keys.Add(request.Inventory.GetItemQuantity(compost));
            }

            if (!root && request.UpgradeRoutes is { } routing)
                AddValues(routing.CombatSources(itemId));
            var candidates = catalog.Candidates(itemId, source)?.Where(recipe => CanUseRecipe(recipe, source)).ToArray() ?? [];
            keys.Add(candidates.Length);
            foreach (var recipe in candidates)
            {
                keys.Add((recipe.Id, recipe.Wrapper?.EntityId, recipe.Definition is not null,
                    recipe.Definition?.Requirements?.AreMet != false, recipe.Definition?.DisplayRequirements?.AreMet != false));
                keys.Add(recipe.Definition?.PassiveAcquisitionSource);
                AddValues(recipe.Prerequisites());
                var stats = PlanStats(recipe, request.UsesFullInputCosts, out var usesBase);
                keys.Add(usesBase);
                keys.Add(stats is null ? null : stats with
                {
                    ItemCosts = null, CurrencyCosts = null, Products = null,
                    SmithingOptimization = null,
                    RuneSupply = StripRuneLots(stats.RuneSupply),
                    RuneToolSupply = StripRuneLots(stats.RuneToolSupply),
                    RawPreservation = request.UsesFullInputCosts ? null : stats.RawPreservation,
                    Cooking = stats.Cooking is { } cooking ? cooking with
                    {
                        RawPreservationOnFailure = request.UsesFullInputCosts ? null : cooking.RawPreservationOnFailure,
                        Optimization = null
                    } : null
                });
                foreach (var supply in new[] { stats?.RuneSupply, stats?.RuneToolSupply })
                {
                    AddValues(supply?.OrdinaryProducts);
                    AddValues(supply?.BoostedProducts);
                }
                if (root && stats?.Cooking?.Optimization is { } profile)
                {
                    keys.Add((profile.OrdinaryProficiency, profile.Difficulty));
                    AddValues(profile.Options);
                    foreach (var option in profile.Options)
                        Visit(option.Id);
                }
                if (root && source?.SourceSkillId is ("MelvorBase:Smithing" or "MelvorBase:Crafting" or "MelvorBase:Beastcrafting" or "MelvorBase:Fletching" or "MelvorBase:Runecrafting" or "MelvorBase:Herblore") && stats?.SmithingOptimization is { } smithingProfile)
                {
                    foreach (var potion in smithingProfile.Potions)
                    {
                        keys.Add(potion with { OrdinaryRuneProducts = null, BoostedRuneProducts = null, CombinedRuneProducts = null });
                        AddValues(potion.OrdinaryRuneProducts);
                        AddValues(potion.BoostedRuneProducts);
                        AddValues(potion.CombinedRuneProducts);
                    }
                    keys.Add(smithingProfile.Scarstone);
                    AddValues(smithingProfile.Chisels);
                    AddValues(smithingProfile.Catalysts ?? []);
                    foreach (var catalyst in smithingProfile.Catalysts ?? []) Visit(catalyst.Supply.Id);
                    if (smithingProfile.RuneTool is { } runeTool)
                    {
                        keys.Add(StripRuneLots(runeTool));
                        AddValues(runeTool.OrdinaryProducts);
                        AddValues(runeTool.BoostedProducts);
                        Visit(runeTool.Id);
                    }
                    foreach (var chisel in smithingProfile.Chisels) Visit(chisel.SupplyId);
                    foreach (var option in smithingProfile.Potions)
                        Visit(option.Id);
                    if (smithingProfile.Scarstone is not null)
                        keys.Add(request.Inventory.GetItemQuantity(SmithingScarstoneSupply.ItemId));
                }
                AddValues(stats?.ItemCosts);
                AddValues(stats?.CurrencyCosts);
                AddValues(stats?.Products);
                foreach (var cost in stats?.ItemCosts ?? [])
                    Visit(cost.ItemId);
                foreach (var cost in stats?.CurrencyCosts ?? [])
                    keys.Add(request.Inventory.GetCurrencyQuantity(cost.CurrencyId));
            }

            if (RequiresRecipe(source))
                return;
            keys.Add(source?.ItemUpgradeId is null ? request.PassiveSources.GetValueOrDefault(itemId) : null);
            keys.Add(source?.ItemUpgradeId is null ? request.AccessibleUntimedSources.GetValueOrDefault(itemId) : null);
            var activities = source?.ItemUpgradeId is null ? request.GatheringSources?[itemId] ?? [] : [];
            keys.Add(activities.Count());
            foreach (var activity in activities)
            {
                AddValues(activity.Prerequisites);
                if (activity.Cycle is HuntingCycle { TrapItemId: { } trapId })
                {
                    if (request.Target.SourceSkillId is "MelvorBase:Beastcrafting" or "MelvorBase:Herblore" || request.FarmingHerbs is not null)
                        Visit(trapId);
                    else
                        keys.Add(request.Inventory.GetItemQuantity(trapId));
                }
                if (activity.Cycle is HuntingCycle { Bait: { } huntingBait })
                    keys.Add(request.Inventory.GetItemQuantity(huntingBait.ItemId));
                if (activity.Cycle is MiningCycle { SightingsLogs: { } logs })
                    keys.Add(request.Inventory.GetItemQuantity(logs.ItemId));
                if (activity.Cycle is FishingCycle { Bait: { } fishingBait })
                    keys.Add(request.Inventory.GetItemQuantity(fishingBait.ItemId));
                if (activity.Cycle is ThievingCycle thieving)
                {
                    if (thieving.Lockpicks is { } picks)
                        keys.Add(request.Inventory.GetItemQuantity(picks.ItemId));
                    AddSelectedFood(thieving.Training);
                    AddSelectedFood(thieving.TrainingWithoutDoubling);
                    void AddSelectedFood(ThievingTraining.Method? method)
                    {
                        if (method?.SelectedFood is { Id.Length: > 0 } food)
                            keys.Add(request.Inventory.GetItemQuantity(food.Id));
                    }
                }
                keys.Add(activity with { Prerequisites = [], Cycle = CaptureCycle(activity.Cycle, keys) });
            }

            var purchases = request.ShopPurchases[itemId].Where(purchase => MatchesFixedRoute(purchase, source)).ToArray();
            keys.Add(purchases.Length);
            foreach (var purchase in purchases)
            {
                keys.Add((purchase.PurchaseId, purchase.Name, purchase.Section, purchase.IsUnlocked,
                    purchase.RemainingPurchases, purchase.IsItemUpgrade));
                AddValues(purchase.Prerequisites);
                AddValues(purchase.Products);
                AddValues(purchase.ItemCosts);
                AddValues(purchase.CurrencyCosts);
                foreach (var cost in purchase.ItemCosts)
                    Visit(cost.ItemId);
                foreach (var cost in purchase.CurrencyCosts)
                    keys.Add(request.Inventory.GetCurrencyQuantity(cost.CurrencyId));
            }
        }

        void AddValues<T>(IReadOnlyList<T>? values)
        {
            keys.Add(values?.Count);
            if (values is not null)
                foreach (var value in values)
                    keys.Add(value);
        }
    }

    private static RuneOutputSupply? StripRuneLots(RuneOutputSupply? supply) =>
        supply is null ? null : supply with { OrdinaryProducts = null, BoostedProducts = null };

    private static bool RequiresRecipe(ProductionTarget? source) =>
        source?.SourceSkillId is not null || source?.SourceRecipeId is not null || source is { Unit: not ProductionTargetUnit.Items };

    public sealed record ProductionDependencies(IReadOnlySet<string> Items, IReadOnlySet<string> Currencies,
        IReadOnlySet<string> Recipes);

    /// <summary>Discover all material routes before budgeting, including alternatives that may be locked or untimed.</summary>
    public static ProductionDependencies? CollectDependencies(ProductionPlanRequest request,
        IEnumerable<ProductionTarget> targets, IEnumerable<string> additionalItems, IEnumerable<string> additionalCurrencies) =>
        ScanDependencies(request, targets, additionalItems, additionalCurrencies).LastOrDefault();

    public static IEnumerable<ProductionDependencies?> ScanDependencies(ProductionPlanRequest request,
        IEnumerable<ProductionTarget> targets, IEnumerable<string> additionalItems, IEnumerable<string> additionalCurrencies)
    {
        if (request.UpgradeRoutes is not null || request.Target.ItemUpgradeId is not null)
            yield break;
        var catalog = GetCatalog(request);
        foreach (var step in WalkDependencies(targets.Prepend(request.Target), additionalItems, additionalCurrencies,
            item => (catalog.Products.GetValueOrDefault(item) ?? []).Select(row => row.Id),
            id => catalog.Recipes.GetValueOrDefault(id) ?? [], item => request.ShopPurchases[item],
            item => request.GatheringSources?[item] ?? [], request.FarmingHerbs))
            yield return step;
    }

    // Native capture already has the rows. Index them incrementally instead of constructing and
    // sorting a second full request in one capture slice just to discover reachability.
    public static IEnumerable<ProductionDependencies?> ScanDependencies(IEnumerable<ProductionTarget> targets,
        IEnumerable<string> additionalItems, IEnumerable<string> additionalCurrencies,
        IEnumerable<ArtisanRecipeSnapshot> definitions, IEnumerable<EffectiveArtisanRecipeSnapshot> wrappers,
        IEnumerable<GatheringActivitySnapshot> gathering, IEnumerable<ShopPurchaseSnapshot> purchases,
        FarmingHerbSnapshot? farming = null)
    {
        var byProduct = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var byRecipe = new Dictionary<string, List<Recipe>>(StringComparer.Ordinal);
        var firstDefinitions = new HashSet<string>(StringComparer.Ordinal);
        var byGathering = new Dictionary<string, List<GatheringActivitySnapshot>>(StringComparer.Ordinal);
        var byPurchase = new Dictionary<string, List<ShopPurchaseSnapshot>>(StringComparer.Ordinal);
        foreach (var definition in definitions)
        {
            if (firstDefinitions.Add(definition.RecipeId))
                AddRecipe(new(definition.RecipeId, definition, null), definition.Products);
            yield return null;
        }
        foreach (var wrapper in wrappers)
        {
            AddRecipe(new(wrapper.RecipeId, null, wrapper), wrapper.Stats?.Products ?? []);
            yield return null;
        }
        foreach (var source in gathering)
        {
            if (!source.IsObjectiveOnly && !source.IsQuestOnly)
                Add(byGathering, source.ItemId, source);
            yield return null;
        }
        foreach (var purchase in purchases)
        {
            foreach (var product in purchase.Products.Where(row => row.Quantity > 0).Select(row => row.ItemId).Distinct(StringComparer.Ordinal))
                Add(byPurchase, product, purchase);
            yield return null;
        }
        foreach (var step in WalkDependencies(targets, additionalItems, additionalCurrencies,
            item => byProduct.GetValueOrDefault(item) ?? [], id => byRecipe.GetValueOrDefault(id) ?? [],
            item => byPurchase.GetValueOrDefault(item) ?? [], item => byGathering.GetValueOrDefault(item) ?? [], farming))
            yield return step;

        void AddRecipe(Recipe row, IEnumerable<RecipeProduct> products)
        {
            Add(byRecipe, row.Id, row);
            foreach (var product in products)
                Add(byProduct, product.ItemId, row.Id);
        }

        static void Add<T>(Dictionary<string, List<T>> index, string key, T row)
        {
            if (!index.TryGetValue(key, out var rows))
                index.Add(key, rows = []);
            rows.Add(row);
        }
    }

    private static IEnumerable<ProductionDependencies?> WalkDependencies(IEnumerable<ProductionTarget> targets,
        IEnumerable<string> additionalItems, IEnumerable<string> additionalCurrencies,
        Func<string, IEnumerable<string>> matchingRecipeIds, Func<string, IEnumerable<Recipe>> recipeRows,
        Func<string, IEnumerable<ShopPurchaseSnapshot>> shopRows, Func<string, IEnumerable<GatheringActivitySnapshot>> gatheringRows,
        FarmingHerbSnapshot? farming)
    {
        const int limit = 4_096;
        var items = new HashSet<string>(StringComparer.Ordinal);
        var currencies = new HashSet<string>(StringComparer.Ordinal);
        var recipes = new HashSet<string>(StringComparer.Ordinal);
        var selectedFoods = new HashSet<string>(StringComparer.Ordinal);
        var pending = new Queue<string>();
        var pendingRecipes = new Queue<string>();
        var seeds = farming?.Plantings.ToLookup(planting => planting.HerbId, planting => planting.SeedId, StringComparer.Ordinal);
        foreach (var currency in additionalCurrencies)
        {
            currencies.Add(currency);
            if (OverLimit()) yield break;
            yield return null;
        }
        foreach (var target in targets)
        {
            if (target.ItemUpgradeId is not null)
                yield break;
            Visit(target.ItemId);
            if (target.SourceRecipeId is { } recipe)
                QueueRecipe(recipe);
            if (OverLimit()) yield break;
            yield return null;
        }
        foreach (var item in additionalItems)
        {
            Visit(item);
            if (OverLimit()) yield break;
            yield return null;
        }

        while (pending.Count > 0 || pendingRecipes.Count > 0)
        {
            if (pendingRecipes.TryDequeue(out var recipe))
            {
                foreach (var row in recipeRows(recipe))
                {
                    foreach (var cost in row.Definition?.ItemIngredients ?? []) Visit(cost.ItemId);
                    foreach (var cost in row.Wrapper?.Stats?.ItemCosts ?? []) Visit(cost.ItemId);
                    currencies.UnionWith((row.Definition?.CurrencyIngredients ?? []).Select(cost => cost.CurrencyId));
                    currencies.UnionWith((row.Wrapper?.Stats?.CurrencyCosts ?? []).Select(cost => cost.CurrencyId));
                    if (OverLimit()) yield break;
                    yield return null;
                }
                continue;
            }
            var item = pending.Dequeue();
            foreach (var seed in seeds?[item] ?? [])
                Visit(seed);
            foreach (var candidate in matchingRecipeIds(item))
            {
                QueueRecipe(candidate);
                if (OverLimit()) yield break;
                yield return null;
            }
            foreach (var listing in shopRows(item))
            {
                foreach (var cost in listing.ItemCosts)
                    Visit(cost.ItemId);
                currencies.UnionWith(listing.CurrencyCosts.Select(cost => cost.CurrencyId));
                if (OverLimit()) yield break;
                yield return null;
            }
            foreach (var source in gatheringRows(item))
            {
                switch (source.Cycle)
                {
                    case FishingCycle { Bait: { } bait }:
                        Visit(bait.ItemId);
                        break;
                    case HuntingCycle hunt:
                        if (hunt.TrapItemId is { } trap) Visit(trap);
                        if (hunt.Bait is { } huntingBait) Visit(huntingBait.ItemId);
                        break;
                    case MiningCycle { SightingsLogs: { } logs }:
                        Visit(logs.ItemId);
                        break;
                    case ThievingCycle thieving:
                        if (thieving.Lockpicks is { } picks) Visit(picks.ItemId);
                        if (thieving.Training?.SelectedFood is { Id.Length: > 0 } food) selectedFoods.Add(food.Id);
                        if (thieving.TrainingWithoutDoubling?.SelectedFood is { Id.Length: > 0 } ordinaryFood) selectedFoods.Add(ordinaryFood.Id);
                        break;
                    case AgilityCycle agility:
                        foreach (var cost in agility.EntryCosts)
                            if (cost.Kind == ProductionMaterialKind.Currency) currencies.Add(cost.Id);
                            else Visit(cost.Id);
                        break;
                    case null or WoodcuttingCycle or FishingCycle or MiningCycle:
                        break;
                    default:
                        yield break;
                }
                if (OverLimit()) yield break;
                yield return null;
            }
            yield return null;
        }
        items.UnionWith(selectedFoods);
        if (!OverLimit()) yield return new(items, currencies, recipes);

        void Visit(string item)
        {
            if (items.Add(item))
                pending.Enqueue(item);
        }

        bool OverLimit() => items.Count + currencies.Count + recipes.Count > limit;

        void QueueRecipe(string id)
        {
            if (recipes.Add(id))
                pendingRecipes.Enqueue(id);
        }
    }

    private static bool CanUseRecipe(Recipe recipe, ProductionTarget? source) =>
        source?.ItemUpgradeId is null && (source?.SourceRecipeId is null || recipe.Id == source.SourceRecipeId) &&
        (source?.SourceSkillId is null || (recipe.Wrapper?.EntityId ?? recipe.Definition?.SkillId) == source.SourceSkillId ||
            recipe.Wrapper is null && recipe.Definition?.SkillId is null && source.SourceRecipeId == recipe.Id);

    private static bool MatchesFixedRoute(ShopPurchaseSnapshot purchase, ProductionTarget? source) =>
        source?.ItemUpgradeId is { } id ? purchase.IsItemUpgrade && purchase.PurchaseId == id : true;

    private static EffectiveArtisanRecipeStats? PlanStats(Recipe recipe, bool noPreservation, out bool usesBase)
    {
        var effective = recipe.Wrapper?.Stats;
        usesBase = recipe.IsLocked && (effective is not
            { ItemCosts: not null, CurrencyCosts: not null, Products: not null, RawDoubling: >= 0 and <= 1 } ||
            !noPreservation && effective.RawPreservation is not (>= 0 and <= 1));
        if (!usesBase || recipe.Definition is not { } definition)
            return effective;

        // A definition estimate uses only native base data. No effective modifiers are carried forward.
        return new EffectiveArtisanRecipeStats(definition.ItemIngredients, definition.CurrencyIngredients, definition.Products,
            definition.RawBaseInterval, definition.IsCookingRecipe ? 1 : definition.ProductionSteps, 0, 0, 0)
        {
            Cooking = definition.IsCookingRecipe ? new CookingOutcomeSnapshot(null, null) : null,
            Herblore = definition.BaseBrewing
        };
    }

    private static bool IsExactCompletion(ProductionTarget? target) =>
        target is { Unit: ProductionTargetUnit.CompletedCrafts, SourceRecipeId: not null };

    private sealed record RecipeCatalog(Dictionary<string, List<Recipe>> Products, Dictionary<string, List<Recipe>> Recipes)
    {
        public List<Recipe>? Candidates(string itemId, ProductionTarget? target) => IsExactCompletion(target)
            ? Recipes.GetValueOrDefault(target!.SourceRecipeId!) : Products.GetValueOrDefault(itemId);
    }

    private static readonly ConditionalWeakTable<ProductionPlanRequest, Lazy<RecipeCatalog>> Catalogs = new();

    private static RecipeCatalog GetCatalog(ProductionPlanRequest request) =>
        Catalogs.GetValue(request, static snapshot => new Lazy<RecipeCatalog>(() => BuildCatalog(snapshot))).Value;

    private static RecipeCatalog BuildCatalog(ProductionPlanRequest request)
    {
        var definitions = (request.RecipeDefinitions ?? []).ToLookup(recipe => recipe.RecipeId, StringComparer.Ordinal);
        var wrappers = (request.Recipes ?? []).ToLookup(recipe => recipe.RecipeId, StringComparer.Ordinal);
        var byProduct = new Dictionary<string, List<Recipe>>(StringComparer.Ordinal);
        var byRecipe = new Dictionary<string, List<Recipe>>(StringComparer.Ordinal);
        var recipeIds = definitions.Select(group => group.Key).Union(wrappers.Select(group => group.Key), StringComparer.Ordinal)
            .Order(StringComparer.Ordinal);
        foreach (var id in recipeIds)
        {
            var definition = definitions[id].FirstOrDefault();
            var routes = new List<Recipe>();
            byRecipe.Add(id, routes);
            foreach (var wrapper in wrappers[id].OrderBy(recipe => recipe.EntityId, StringComparer.Ordinal).DefaultIfEmpty())
            {
                var route = new Recipe(id, definition, wrapper);
                routes.Add(route);
                var products = (definition?.Products ?? []).Concat(wrapper?.Stats?.Products ?? []);
                foreach (var outputId in products.Select(product => product.ItemId).Distinct(StringComparer.Ordinal))
                {
                    if (!byProduct.TryGetValue(outputId, out var recipes))
                    {
                        recipes = [];
                        byProduct.Add(outputId, recipes);
                    }
                    recipes.Add(route);
                }
            }
        }
        return new RecipeCatalog(byProduct, byRecipe);
    }

    private sealed record Recipe(string Id, ArtisanRecipeSnapshot? Definition, EffectiveArtisanRecipeSnapshot? Wrapper)
    {
        public bool IsLocked => Definition?.Requirements?.AreMet == false || Definition?.DisplayRequirements?.AreMet == false;

        public IReadOnlyList<RecipeRequirement> Prerequisites() => new[] { Definition?.Requirements, Definition?.DisplayRequirements }
            .OfType<RecipeRequirementGroup>().SelectMany(group => group.GetUnmetConditions()).ToArray();
    }

    private sealed record Resolution(ProductionChainNode Node, bool CanProject, bool NeedsExternalSupply = false, bool RequiresUnlock = false)
    {
        public bool IsResolved => CanProject && !NeedsExternalSupply && !RequiresUnlock;
    }

    private static bool HasFundingGap(ProductionChainNode node) =>
        node.IsGoldFundingShortage || node.Ingredients?.Any(HasFundingGap) == true;

    internal static Lazy<HuntingProgressionForecaster.Scratch> NewHuntingScratch() =>
        new(static () => new HuntingProgressionForecaster.Scratch(), isThreadSafe: false);

    private sealed partial class Scenario(ProductionPlanRequest request, RecipeCatalog catalog, bool conservative,
        CancellationToken cancellationToken = default, ProductionTarget? rankedTarget = null,
        bool bankedOnly = false, bool excludeBankedItems = false, Lazy<HuntingProgressionForecaster.Scratch>? huntingScratch = null)
    {
        private Allocations _allocations = Allocations.Empty;
        private bool _bankFundedPrefix;
        private bool _comparingLockedRecipe;
        private bool BankOnly => bankedOnly || _bankFundedPrefix;
        private bool AllowsGoldFunding => !BankOnly;
        private bool UsesConfidence => !conservative && request.Model is not null;
        private bool PlansHuntingTraps => !conservative &&
            (request.Target.SourceSkillId is "MelvorBase:Beastcrafting" or "MelvorBase:Herblore" || _farmingSeedDepth > 0 ||
                OptionalCookingWork is not null || _recursivePilot?.Family == RecursiveSupplyFamily.Hunting || _procurementCreditSkill == "MelvorBase:Hunting");
        private readonly HashSet<string> _activeItems = new(StringComparer.Ordinal);
        private string _path = "";

        public Resolution Resolve(Material material, decimal? required, bool allocateStock = true, double? confidenceRisk = null,
            bool allowGoldFunding = false)
        {
            cancellationToken.ThrowIfCancellationRequested();
            OptionalCookingWork?.Visit();
            var risk = confidenceRisk ?? (request.Model == CalculationModel.Expected ? 0.05 : 0.01);
            if (!allocateStock)
            {
                _trapFundingDependencies?.Add(material);
                return ResolveMaterial(material, required, stock: null, risk, allowGoldFunding);
            }

            var stock = GetStock(material);
            // Capture the balance before this branch or any nested ingredients change it.
            var surplus = stock.Surplus;
            decimal? available = stock.Inventory is { } inventory
                ? surplus + Math.Min(inventory, decimal.MaxValue - surplus)
                : null;
            var starting = material.Kind == ProductionMaterialKind.Item
                ? request.Inventory.GetItemQuantity(material.Id) : request.Inventory.GetCurrencyQuantity(material.Id);
            var suppliedBy = _allocations.SupplyWork?.GetValueOrDefault(material);
            // Covered dependencies need the same ledger debit but no acquisition search or node copy.
            if (required is >= 0 and var amount && amount <= (available ?? surplus))
            {
                var inventoryUsed = amount == 0 ? 0 : Math.Min(amount, stock.Inventory.GetValueOrDefault());
                var surplusUsed = amount - inventoryUsed;
                if (surplusUsed <= surplus)
                {
                    if (amount > 0)
                        SetStock(material, stock.Spend(inventoryUsed, surplusUsed));
                    return new(new ProductionChainNode(material.Kind, material.Id, required, inventoryUsed, surplusUsed,
                        0, 0, null, 0, [], TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero, [], [])
                    {
                        AvailableStock = available,
                        StartingStock = starting,
                        PreparationWork = suppliedBy is not null && surplusUsed > 0
                            ? new(TimeSpan.Zero, false, [suppliedBy, NoPreparation]) : null
                    }, true);
                }
            }

            var parentPath = _path;
            if (request.UpgradeRoutes is not null)
                _path = $"{parentPath}/{material.Kind}:{material.Id}";
            try
            {
                var result = ResolveMaterial(material, required, stock, risk, allowGoldFunding);
                var node = result.Node;
                return result with { Node = node with
                {
                    AvailableStock = available,
                    StartingStock = starting,
                    PreparationWork = suppliedBy is not null && node.ProjectedSurplusUsed > 0
                        ? new(TimeSpan.Zero, false, [suppliedBy, WorkFor(node)]) : node.PreparationWork
                } };
            }
            finally
            {
                _path = parentPath;
            }
        }

        private Resolution ResolveMaterial(Material material, decimal? required, Stock? stock, double confidenceRisk,
            bool allowGoldFunding)
        {
            decimal? inventoryUsed = null;
            decimal surplusUsed = 0;
            decimal? shortage = null;

            Resolution Leaf(string reason, bool external = false, string? passiveSource = null) =>
                new(new ProductionChainNode(material.Kind, material.Id, required, inventoryUsed, surplusUsed,
                    shortage, shortage, null, null, null, null, null, null, [],
                    [new(material.Id, reason)]) { PassiveAcquisitionSource = passiveSource }, external,
                    NeedsExternalSupply: external && passiveSource is null);

            if (required is null)
                return Leaf("The required quantity is unavailable.");

            if (stock is not { } available || required == 0)
            {
                inventoryUsed = 0;
                shortage = required;
            }
            else
            {
                inventoryUsed = available.Inventory is { } inventory ? Math.Min(required.Value, inventory) : null;
                var unfilled = required.Value - inventoryUsed.GetValueOrDefault();
                surplusUsed = Math.Min(unfilled, available.Surplus);
                SetStock(material, available.Spend(inventoryUsed.GetValueOrDefault(), surplusUsed));
                unfilled -= surplusUsed;

                if (unfilled == 0)
                    inventoryUsed ??= 0;
                shortage = inventoryUsed.HasValue ? unfilled : null;
            }

            if (shortage is null)
                return Leaf($"{material.Kind} balance is unavailable.");
            if (shortage == 0)
            {
                return new Resolution(new ProductionChainNode(material.Kind, material.Id, required, inventoryUsed, surplusUsed,
                    0, 0, null, 0, [], TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero, [], []), true);
            }
            if (material.Kind == ProductionMaterialKind.Currency)
            {
                if (allowGoldFunding && material.Id == "MelvorBase:GoldPieces")
                    return new(new ProductionChainNode(material.Kind, material.Id, required, inventoryUsed, surplusUsed,
                        shortage, shortage, null, null, null, null, TimeSpan.Zero, TimeSpan.Zero, [], [])
                        { IsGoldFundingShortage = true }, true);
                return Leaf("Currency must be supplied externally.", external: true);
            }
            if (_activeItems.Contains(material.Id))
                return Leaf("Production dependency cycle.");
            var source = stock is null ? rankedTarget ?? request.Target : null;
            var unit = source?.Unit ?? ProductionTargetUnit.Items;
            var requiresRecipe = RequiresRecipe(source);
            var candidates = catalog.Candidates(material.Id, source);
            var passive = request.PassiveSources.GetValueOrDefault(material.Id);
            var routes = source is null && request.UpgradeRoutes is { } routing
                ? ReadRoutes(routing.CombatSources(material.Id)) : [];
            var retained = routes.Length > 0 ? request.UpgradeRoutes?.RetainedRoute(_path) : null;
            var preferred = retained is null ? null : routes.FirstOrDefault(route => route.Key == retained);

            UpgradeRoute[] ReadRoutes(IReadOnlyList<UpgradeRoute> combat)
            {
                var recipeRoutes = (candidates ?? []).Where(recipe => recipe.Definition is not null)
                    .Select(recipe => new UpgradeRoute(UpgradeRouteKind.Recipe, recipe.Id, recipe.Definition!.DisplayName,
                        recipe.Wrapper?.EntityId ?? recipe.Definition!.SkillId, recipe.IsLocked));
                var gatheringRoutes = (request.GatheringSources?[material.Id] ?? [])
                    .Where(activity => !activity.IsHidden || !activity.IsAvailable)
                    .Select(activity => new UpgradeRoute(UpgradeRouteKind.Gathering, activity.ActivityId,
                        activity.Identity?.ActivityName ?? activity.ActivityId, activity.Identity?.SkillName, !activity.IsAvailable));
                var fixedRoutes = request.ShopPurchases[material.Id].Where(purchase => purchase.RemainingPurchases != 0)
                    .Select(purchase => new UpgradeRoute(purchase.IsItemUpgrade ? UpgradeRouteKind.Upgrade : UpgradeRouteKind.Shop,
                        purchase.PurchaseId, purchase.Name, purchase.Section, !purchase.IsUnlocked));
                var passiveRoutes = passive is null ? Array.Empty<UpgradeRoute>() :
                    [new UpgradeRoute(UpgradeRouteKind.Passive, material.Id, passive, null, false)];
                return recipeRoutes.Concat(gatheringRoutes).Concat(fixedRoutes).Concat(passiveRoutes).Concat(combat)
                    .DistinctBy(route => route.Key).ToArray();
            }

            Resolution WithRoute(Resolution result, UpgradeRoute? selected = null)
            {
                if (routes.Length == 0)
                    return result;
                var node = result.Node;
                var key = node.RecipeId is { } recipeId ? $"{UpgradeRouteKind.Recipe}:{recipeId}"
                    : node.Gathering is { } gathering ? $"{UpgradeRouteKind.Gathering}:{gathering.ActivityId}"
                    : node.ShopPurchase is { } purchase ? $"{UpgradeRouteKind.Shop}:{purchase.PurchaseId}"
                    : node.UpgradeBatches is not null ? node.SelectedRoute?.Key
                    : node.PassiveAcquisitionSource is not null ? $"{UpgradeRouteKind.Passive}:{material.Id}" : null;
                return result with { Node = node with
                {
                    DependencyPath = _path, AcquisitionRoutes = routes,
                    SelectedRoute = selected ?? routes.FirstOrDefault(route => route.Key == key),
                    HasManualRoute = preferred is not null || node.Ingredients?.Any(child => child.HasManualRoute) == true
                } };
            }

            Resolution Combat(UpgradeRoute route)
            {
                var result = Leaf("Obtain this material from the selected combat source.", external: true);
                return WithRoute(result with
                {
                    Node = result.Node with { IsLocked = route.Locked }, RequiresUnlock = route.Locked
                }, route);
            }

            (Resolution? Result, Allocations After, Allocations Opening)? fullGatherAttempt = null;

            Resolution? AcquireOutsideRecipes(bool locked)
            {
                if (requiresRecipe || BankOnly)
                    return null;
                if (source?.ItemUpgradeId is not null)
                    return Purchase(material, required.Value, inventoryUsed, surplusUsed, shortage.Value, locked, source, confidenceRisk);

                var passiveSource = passive;
                var beforeGathering = _allocations;
                Resolution? gathering;
                if (!locked && fullGatherAttempt is { } attempted && attempted.Opening.Equals(beforeGathering))
                {
                    gathering = attempted.Result;
                    _allocations = attempted.After;
                }
                else
                    gathering = Gather(material, required.Value, inventoryUsed, surplusUsed, shortage.Value, passiveSource is not null,
                        locked, confidenceRisk: confidenceRisk);
                if (gathering is { CanProject: true, NeedsExternalSupply: false } &&
                    (locked || conservative || !request.ShopPurchases[material.Id].Any()))
                    return gathering;
                if (passiveSource is not null)
                    return locked ? gathering : gathering ?? Leaf($"Supply from {passiveSource}. Acquisition time is excluded.",
                        external: true, passiveSource: passiveSource);

                var afterGathering = _allocations;
                _allocations = beforeGathering;
                var purchase = Purchase(material, required.Value, inventoryUsed, surplusUsed, shortage.Value, locked, source, confidenceRisk);
                if (gathering is { CanProject: true } &&
                    (purchase is not { IsResolved: true, Node.TotalDuration: { } purchaseTime } ||
                        gathering.IsResolved && gathering.Node.TotalDuration <= purchaseTime))
                {
                    _allocations = afterGathering;
                    return gathering;
                }
                return purchase is { CanProject: true } ? purchase : gathering ?? purchase;
            }

            var missingRecipe = source?.SourceRecipeId is null
                ? "No supported recipe in the objective's skill."
                : "The objective's required recipe is unavailable.";
            Resolution? fallback = null;
            string? unavailable = null;
            Resolution? failedRecipe = null;
            (Resolution Result, Allocations Allocations)? conditional = null;
            (Resolution? Result, Allocations After, AllocationCheckpointKey Opening)? fullFarmAttempt = null;
            Dictionary<(Recipe Recipe, Allocations Opening), (Resolution Result, Allocations After)>? fullRecipeAttempts = null;
            List<(Resolution Result, Allocations After)>? conditionalRecipes = null;

            Resolution Unestimated(Recipe recipe, IReadOnlyList<ProductionDataGap> gaps, bool usesBase = false,
                ProductionEstimate? estimate = null) => new(new ProductionChainNode(material.Kind, material.Id, required,
                    inventoryUsed, surplusUsed, shortage, shortage, recipe.Id, null, estimate?.Outputs, null, null, null, null, gaps)
                {
                    Brewing = estimate?.Brewing,
                    IsLocked = recipe.IsLocked,
                    UsesBaseStats = usesBase,
                    Prerequisites = recipe.Prerequisites()
                }, false);

            void KeepConditional(Resolution result)
            {
                if (conditional is null || conditional.Value.Result.NeedsExternalSupply && !result.NeedsExternalSupply)
                    conditional = (result, _allocations);
            }

            Resolution? TryRecipes(bool locked, Action<Resolution>? compare = null, decimal? remainder = null,
                double? branchRisk = null, string? fundedRecipe = null)
            {
                foreach (var candidate in candidates ?? [])
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var recipe = WithSmithingPreparationProfile(candidate);
                    if (recipe.IsLocked != locked || !CanUseRecipe(recipe, source) ||
                        fundedRecipe is not null && recipe.Id != fundedRecipe)
                        continue;
                    if (preferred is { Kind: UpgradeRouteKind.Recipe } && preferred.Id != recipe.Id)
                        continue;
                    if (recipe.Definition is null)
                    {
                        unavailable ??= "Recipe requirements are unavailable.";
                        continue;
                    }
                    if (unit == ProductionTargetUnit.SingleProductItems && SingleRecipeCalculator.HasMultipleOutputs(recipe.Definition.Products))
                    {
                        var unsupported = Unestimated(recipe, [new(recipe.Id, SingleRecipeCalculator.UnverifiedMultiProductCredit)]);
                        if (source?.SourceRecipeId is not null)
                            return unsupported;
                        fallback ??= unsupported;
                        continue;
                    }
                    if (PlanStats(recipe, request.UsesFullInputCosts, out var usesBase) is not { } stats)
                    {
                        unavailable ??= "Effective recipe statistics are unavailable.";
                        if (preferred is not null)
                            return Unestimated(recipe, [new(recipe.Id, unavailable)], usesBase);
                        continue;
                    }
                    if (_smithingConfiguration is { } configuration && !usesBase &&
                        ArtisanConsumableSkill((rankedTarget ?? request.Target).SourceSkillId) is var consumableSkill &&
                        (recipe.Wrapper?.EntityId == consumableSkill || recipe.Definition.SkillId == consumableSkill))
                    {
                        if (stats.SmithingOptimization is null && (stats.SmithingSupply is not null ||
                            stats.SmithingScarstone is not null || stats.FiremakingSupply is not null || stats.ConsumableTimingLimitation is not null))
                        {
                            fallback ??= Unestimated(recipe, [new(recipe.Id, "Smithing consumable substitution is unavailable for this recipe.")]);
                            if (source?.SourceRecipeId is not null)
                                return fallback;
                            continue;
                        }
                        stats = WithSmithingConfiguration(stats, configuration);
                    }

                    var estimateStats = stats.SmithingSupply is { } supply ? WithoutSmithingSupply(stats, supply) :
                        WithoutRuneSupplies(stats);
                    estimateStats = WithoutScarstone(estimateStats);
                    var wrapper = new EffectiveArtisanRecipeSnapshot(recipe.Wrapper?.EntityId ?? recipe.Definition.SkillId ?? "",
                        recipe.Id, false, false, estimateStats);
                    var quantity = remainder ?? shortage.Value;
                    var estimate = SingleRecipeCalculator.Estimate(material.Id, quantity, wrapper, null, conservative,
                        omitDuration: recipe.Definition.PassiveAcquisitionSource is not null, unit: unit,
                        noPreservation: request.UsesFullInputCosts, sacrificialAnvil: source?.SacrificialAnvil,
                        baseRecipeSteps: recipe.Definition.ProductionSteps);
                    if (estimate.CraftsRequired is null)
                    {
                        var unestimated = Unestimated(recipe, estimate.DataGaps, usesBase, estimate);
                        if (source?.SourceRecipeId is not null)
                            return unestimated;
                        fallback ??= unestimated;
                        continue;
                    }

                    // Stock for this item is already allocated. Only the candidate's own subtree is provisional.
                    var before = _allocations;
                    // An exact completion can name a consumed item, such as the log in a burn objective.
                    var tracksOutput = !IsExactCompletion(source) || recipe.Definition.Products.Any(product => product.ItemId == material.Id) ||
                        stats.Products?.Any(product => product.ItemId == material.Id) == true;
                    var wasBankFunded = _bankFundedPrefix;
                    var wasComparingLockedRecipe = _comparingLockedRecipe;
                    _bankFundedPrefix |= fundedRecipe is not null;
                    _comparingLockedRecipe |= locked && compare is not null;
                    Resolution expanded;
                    try
                    {
                        // If ranked acquisition found no complete route, the fallback revisits
                        // these same unlocked recipes from the original transaction.
                        var reuse = _renewHerbloreCaches && source is null && !locked && remainder is null &&
                            branchRisk is null && fundedRecipe is null;
                        var key = (recipe, before);
                        if (reuse && fullRecipeAttempts?.TryGetValue(key, out var attempt) == true)
                        {
                            expanded = attempt.Result;
                            _allocations = attempt.After;
                        }
                        else
                        {
                            expanded = Expand(material, remainder ?? required.Value, remainder is null ? inventoryUsed : 0,
                                remainder is null ? surplusUsed : 0, quantity, recipe, stats,
                                estimate, unit, usesBase, tracksOutput, source, branchRisk ?? confidenceRisk);
                            if (CanOptimizeRecursiveSupply(RecursiveSupplyFamily.Cooking, material) &&
                                !locked && !usesBase && source is null && stats.Cooking?.Optimization is { } cooking)
                                expanded = PilotCooking(material, quantity, cooking, before, expanded, branchRisk ?? confidenceRisk,
                                    (ordinary, supplies, risk) => Expand(material, remainder ?? required.Value,
                                        remainder is null ? inventoryUsed : 0, remainder is null ? surplusUsed : 0,
                                        quantity, recipe, ordinary, SingleRecipeCalculator.Estimate(material.Id, quantity,
                                            wrapper with { Stats = ordinary }, null, false, unit: unit,
                                            noPreservation: request.UsesFullInputCosts), unit, false, tracksOutput, null, risk, supplies), stats);
                            if (!locked && !usesBase && source is null &&
                                CanOptimizeRecursiveSupply(RecursiveSupplyFamily.Artisan, material) &&
                                stats.SmithingOptimization is { Firemaking: null })
                                expanded = PilotArtisan(material, stats, before, expanded, branchRisk ?? confidenceRisk,
                                    (configured, supplies) => Expand(material, remainder ?? required.Value, remainder is null ? inventoryUsed : 0,
                                        remainder is null ? surplusUsed : 0, quantity, recipe, configured, estimate, unit,
                                        false, tracksOutput, null, branchRisk ?? confidenceRisk, prepaidArtisan: supplies));
                            if (!locked && !usesBase && source is null &&
                                CanOptimizeRecursiveSupply(RecursiveSupplyFamily.Firemaking, material) &&
                                stats.SmithingOptimization?.Firemaking is { EventItem: null or "MelvorBase:Firefly" } firemaking)
                                expanded = PilotFiremaking(material, firemaking, stats, before, expanded, branchRisk ?? confidenceRisk,
                                    configured => Expand(material, remainder ?? required.Value, remainder is null ? inventoryUsed : 0,
                                        remainder is null ? surplusUsed : 0, quantity, recipe, configured, estimate, unit,
                                        false, tracksOutput, null, branchRisk ?? confidenceRisk, prepaidFiremaking: true));
                            if (reuse && compare is not null)
                                (fullRecipeAttempts ??= new())[key] = (expanded, _allocations);
                        }
                    }
                    finally
                    {
                        _bankFundedPrefix = wasBankFunded;
                        _comparingLockedRecipe = wasComparingLockedRecipe;
                    }
                    if (compare is not null)
                    {
                        compare(expanded);
                        _allocations = before;
                        continue;
                    }
                    if (preferred is not null || source?.SourceRecipeId is not null || expanded.IsResolved ||
                        expanded.Node.Ingredients?.Any(child => child.HasManualRoute) == true)
                        return expanded;

                    if (expanded.CanProject)
                    {
                        KeepConditional(expanded);
                        if (expanded.RequiresUnlock)
                            (conditionalRecipes ??= []).Add((expanded, _allocations));
                    }
                    else
                        failedRecipe ??= expanded;
                    _allocations = before;
                    if (locked && conditional is { Result.NeedsExternalSupply: false })
                        break;
                }
                return null;
            }

            if (preferred is { } manual)
            {
                if (BankOnly && (manual.Kind != UpgradeRouteKind.Recipe || manual.Locked))
                    return Leaf("Banked materials cannot cover the selected acquisition route.");
                var result = manual.Kind switch
                {
                    UpgradeRouteKind.Recipe => TryRecipes(manual.Locked) ?? fallback,
                    UpgradeRouteKind.Gathering => Gather(material, required.Value, inventoryUsed, surplusUsed,
                        shortage.Value, false, manual.Locked, manual.Id),
                    UpgradeRouteKind.Shop or UpgradeRouteKind.Upgrade => Purchase(material, required.Value,
                        inventoryUsed, surplusUsed, shortage.Value, manual.Locked, source, confidenceRisk, manual.Id),
                    UpgradeRouteKind.Passive => Leaf($"Supply from {passive}. Acquisition time is excluded.",
                        external: true, passiveSource: passive),
                    _ => Combat(manual)
                };
                return WithRoute(result ?? Leaf("The selected acquisition estimate is unavailable."), manual);
            }

            if (source is null && !conservative && RankAcquisition() is { } ranked)
                return WithRoute(ranked);

            // A bank-only candidate is discarded unless it has a complete material route.
            // Do not expand failed recipes again to assemble an untimed/locked fallback.
            if (BankOnly)
                return Leaf("Banked materials cannot cover this requirement.");

            if (TryRecipes(locked: false) is { } executable)
                return WithRoute(executable);
            var beforeOutside = _allocations;
            var outside = AcquireOutsideRecipes(locked: false);
            if (outside is { IsResolved: true } resolved &&
                (request.FarmingHerbs is null || resolved.Node.PassiveAcquisitionSource is null))
                return WithRoute(resolved);
            if (outside is { CanProject: true })
            {
                KeepConditional(outside);
                _allocations = beforeOutside;
            }

            (Resolution Result, Allocations After)? lockedFarm = null;
            if (!requiresRecipe && request.AccessibleUntimedSources.GetValueOrDefault(material.Id) is { } untimed)
            {
                _allocations = beforeOutside;
                // A locked recipe is a conditional plan already. Compare a fully timed conditional
                // ingredient route before treating accessible combat as an unresolved obligation.
                if (_comparingLockedRecipe && RankLocked() is
                    { NeedsExternalSupply: false, Node.TotalDuration: not null } timedIngredient)
                    return WithRoute(timedIngredient);
                _allocations = beforeOutside;
                var supply = Leaf("Acquisition time is unavailable for this source.", external: true);
                return WithRoute(supply with { Node = supply.Node with { UntimedAcquisitionSource = untimed } });
            }

            if (source is null && !conservative && request.FarmingHerbs is not null)
            {
                _allocations = beforeOutside;
                Resolution? forecast;
                if (fullFarmAttempt is { } attempted && attempted.Opening.Equals(new AllocationCheckpointKey(beforeOutside)))
                {
                    forecast = attempted.Result;
                    _allocations = attempted.After;
                }
                else
                    forecast = Farm(material, required.Value, inventoryUsed, surplusUsed, shortage.Value, confidenceRisk);
                if (forecast is { } farm)
                {
                    if (!farm.Node.IsLocked)
                        return WithRoute(farm);
                    lockedFarm = (farm, _allocations);
                }
                _allocations = beforeOutside;
            }
            if (lockedFarm is null && outside is { IsResolved: true } passiveFallback)
            {
                if (passiveFallback.Node.PassiveAcquisitionSource == "Farming" && request.FarmingHerbs
                    ?.UnmetPlantingRequirements?.GetValueOrDefault(material.Id) is { Count: > 0 } requirements)
                    passiveFallback = passiveFallback with
                    {
                        Node = passiveFallback.Node with { IsLocked = true, Prerequisites = requirements },
                        RequiresUnlock = true
                    };
                return WithRoute(passiveFallback);
            }

            Resolution? lockedOutside = null;
            if (conditional is not { Result: { NeedsExternalSupply: false, RequiresUnlock: false } } &&
                routes.FirstOrDefault(route => route.Kind == UpgradeRouteKind.Combat && !route.Locked) is { } unlockedCombat)
                return Combat(unlockedCombat);
            if (!BankOnly && (conditional is not { Result: { NeedsExternalSupply: false, RequiresUnlock: false } } ||
                lockedFarm is not null && conditional.Value.Result.Node.PassiveAcquisitionSource == "Farming"))
            {
                if (source?.SourceRecipeId is not null)
                {
                    if (TryRecipes(locked: true) is { } selected)
                        return WithRoute(selected);
                }
                else if (RankLocked() is { } rankedLocked)
                    return WithRoute(rankedLocked);
                else
                    lockedOutside = AcquireOutsideRecipes(locked: true);
            }
            if (conditional is { } chosen)
            {
                _allocations = chosen.Allocations;
                return WithRoute(chosen.Result);
            }

            if (routes.FirstOrDefault(route => route.Kind == UpgradeRouteKind.Combat) is { } combatFallback)
                return Combat(combatFallback);
            if (failedRecipe is { } failed)
                return WithRoute(failed with { Node = failed.Node with
                {
                    DataGaps = [.. failed.Node.DataGaps, new(material.Id, "No dependency route could resolve all required ingredients.")]
                } });
            return WithRoute(outside ?? fallback ?? lockedOutside ?? (candidates is not null
                ? Leaf(unavailable ?? (requiresRecipe ? missingRecipe : "No usable producing recipe."))
                : request.RecipeDefinitions is null || request.Recipes is null ? Leaf("The recipe catalog is unavailable.")
                : requiresRecipe ? Leaf(missingRecipe)
                : Leaf(request.GatheringSources is null
                    ? "No producing recipe and gathering data is unavailable. Supply this material externally."
                    : "No supported production, gathering or shop source. Supply this material externally.", external: true)));

            Resolution? RankLocked()
            {
                var start = _allocations;
                var alternatives = conditionalRecipes ?? [];
                if (lockedFarm is { } farming)
                    alternatives.Add(farming);
                if (conditional is { Result.RequiresUnlock: true } existing)
                {
                    if (!alternatives.Any(candidate => ReferenceEquals(candidate.Result, existing.Result)))
                        alternatives.Insert(0, existing);
                }
                TryRecipes(true, Add);
                if (!requiresRecipe)
                {
                    if (source?.ItemUpgradeId is null)
                        foreach (var activity in request.GatheringSources?[material.Id] ?? [])
                        {
                            if (activity.IsAvailable)
                                continue;
                            Add(Gather(material, required.Value, inventoryUsed, surplusUsed, shortage.Value,
                                hasPassiveSource: false, locked: true, activity.ActivityId));
                            _allocations = start;
                        }
                    foreach (var listing in request.ShopPurchases[material.Id])
                    {
                        if (!MatchesFixedRoute(listing, source))
                            continue;
                        Add(Purchase(material, required.Value, inventoryUsed, surplusUsed, shortage.Value,
                            locked: !listing.IsUnlocked, source, confidenceRisk, listing.PurchaseId));
                        _allocations = start;
                    }
                }
                return ChooseLocked(alternatives);

                void Add(Resolution? result)
                {
                    if (result is { CanProject: true, RequiresUnlock: true })
                        alternatives.Add((result, _allocations));
                }
            }

            Resolution? RankAcquisition()
            {
                var start = _allocations;
                (Resolution Result, Allocations After)? best = null;
                var quantity = shortage.Value;
                foreach (var candidate in RankNonPurchase(quantity, remainder: false))
                    Consider(candidate.Result, candidate.After);

                if (BankOnly)
                {
                    _allocations = best?.After ?? start;
                    return best?.Result;
                }

                var listings = request.ShopPurchases[material.Id].Where(row => row.IsUnlocked && !row.IsItemUpgrade).ToArray();
                foreach (var listing in listings)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    _allocations = start;
                    Consider(Purchase(material, required.Value, inventoryUsed, surplusUsed, quantity, false,
                        source, confidenceRisk, listing.PurchaseId), _allocations);
                }

                // A ready or growing crop can cover part of the demand even when another
                // source is faster for the balance, or no further planting can be funded.
                if (request.FarmingHerbs is { } farm && (listings.Length > 0 || candidates?.Count > 0 ||
                    request.GatheringSources?[material.Id].Any() == true) && best?.Result.Node.TotalDuration != TimeSpan.Zero)
                {
                    var existing = farm.Patches.Where(patch => patch.HerbId == material.Id &&
                        start.FarmPatches?.ContainsKey(patch.PatchId) != true)
                        .Sum(patch => (decimal)patch.HarvestQuantity);
                    if (existing > 0 && existing < quantity)
                    {
                        _allocations = start;
                        if (Farm(material, existing, 0, 0, existing, confidenceRisk, existingOnly: true) is { } first)
                        {
                            var afterHarvest = _allocations;
                            var remaining = quantity - existing;
                            foreach (var tail in RankNonPurchase(remaining, remainder: true, includeFarming: false))
                                Consider(Combine([first.Node, tail.Result.Node], null), tail.After);
                            foreach (var listing in listings)
                            {
                                _allocations = afterHarvest;
                                var tail = Purchase(material, remaining, 0, 0, remaining, false, source, confidenceRisk, listing.PurchaseId);
                                if (tail is { IsResolved: true, Node.TotalDuration: not null })
                                    Consider(Combine([first.Node, tail.Node], tail.Node.ShopPurchase?.GoldCost), _allocations);
                            }
                        }
                    }
                }

                // Try a bounded set of greedy combinations, each beginning with a different listing.
                const int combinationLimit = 8;
                var combinationListings = listings.Take(combinationLimit).ToArray();
                var stepRisk = confidenceRisk / (combinationListings.Length + 1);
                foreach (var first in combinationListings)
                {
                    if (best?.Result.Node is { } incumbent && (incumbent.HasManualRoute ||
                        incumbent.TotalDuration == TimeSpan.Zero && !HasFundingGap(incumbent)))
                        break;
                    cancellationToken.ThrowIfCancellationRequested();
                    _allocations = start;
                    var remaining = quantity;
                    var steps = new List<ProductionChainNode>();
                    var gp = 0m;
                    foreach (var listing in combinationListings.Prepend(first).Distinct())
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var purchasable = AffordableQuantity(material, listing, remaining);
                        if (purchasable <= 0)
                            continue;
                        var before = _allocations;
                        Resolution? purchase = null;
                        var perBatch = listing.Products.Where(row => row.ItemId == material.Id).Sum(row => (decimal)row.Quantity);
                        for (var probe = 0; probe < 4 && purchasable > 0; probe++)
                        {
                            // Full routes were already compared. Item-priced listings may still work in smaller batches.
                            if (steps.Count != 0 || purchasable < remaining)
                            {
                                purchase = Purchase(material, purchasable, 0, 0, purchasable, false, source,
                                    stepRisk, listing.PurchaseId);
                                if (purchase is { IsResolved: true, Node.TotalDuration: not null })
                                    break;
                                _allocations = before;
                            }
                            if (listing.ItemCosts.Count == 0)
                                break;
                            purchasable = decimal.Floor(decimal.Ceiling(purchasable / perBatch) / 2) * perBatch;
                        }
                        if (purchase is not { IsResolved: true, Node.TotalDuration: not null })
                        {
                            _allocations = before;
                            continue;
                        }
                        remaining -= purchasable;
                        gp += purchase.Node.ShopPurchase?.GoldCost ?? 0;
                        steps.Add(purchase.Node);
                        if (remaining == 0)
                        {
                            Consider(Combine(steps, gp), _allocations);
                            break;
                        }
                        foreach (var tail in RankNonPurchase(remaining, remainder: true, stepRisk)
                            .Where(tail => tail.Result is { IsResolved: true, Node.TotalDuration: not null }))
                            Consider(Combine([.. steps, tail.Result.Node], gp), tail.After);
                    }
                }

                if (quantity > 1 && best?.Result.Node.HasManualRoute != true &&
                    best?.Result.Node.TotalDuration != TimeSpan.Zero &&
                    (listings.Length > 0 || request.GatheringSources?[material.Id].Any() == true || candidates?.Count > 1))
                {
                    var risk = confidenceRisk / 2;
                    foreach (var recipe in (candidates ?? []).Where(recipe => !recipe.IsLocked).Take(8))
                    {
                        (Resolution Result, Allocations After)? prefix = null;
                        var low = 1m;
                        var high = Math.Min(long.MaxValue, decimal.Ceiling(quantity) - 1);
                        // The first probe cheaply rejects recipes with insufficient starting stock.
                        for (var probe = 0; probe < 24 && low <= high; probe++)
                        {
                            var amount = probe == 0 ? low : low + decimal.Floor((high - low) / 2);
                            _allocations = start;
                            var funded = false;
                            TryRecipes(false, result =>
                            {
                                if (result is not { IsResolved: true, Node.TotalDuration: not null } || HasBudgetGap(result.Node))
                                    return;
                                funded = true;
                                prefix = (result, _allocations);
                            }, amount, risk, recipe.Id);
                            if (funded)
                                low = amount + 1;
                            else if (probe == 0)
                                break;
                            else
                                high = amount - 1;
                        }
                        if (prefix is not { } first)
                            continue;

                        // Apply dependable whole-batch excess to this shortage before ranking its tail.
                        _allocations = first.After;
                        var stockAfter = GetStock(material);
                        var prefixUnits = first.Result.Node.RequiredQuantity!.Value;
                        var extra = Math.Min(quantity - prefixUnits, stockAfter.Surplus);
                        var remaining = quantity - prefixUnits - extra;
                        if (remaining <= 0)
                            continue;
                        if (extra > 0)
                            SetStock(material, stockAfter.Spend(0, extra));
                        var afterPrefix = _allocations;
                        var produced = first.Result.Node with { RequiredQuantity = prefixUnits + extra,
                            ShortageQuantity = prefixUnits + extra, AvailableStock = 0 };
                        foreach (var tail in RankNonPurchase(remaining, remainder: true, risk))
                            ConsiderTail(tail.Result, tail.After);
                        foreach (var listing in combinationListings)
                        {
                            _allocations = afterPrefix;
                            ConsiderTail(Purchase(material, remaining, 0, 0, remaining, false,
                                source, risk, listing.PurchaseId), _allocations);
                        }

                        void ConsiderTail(Resolution? tail, Allocations after)
                        {
                            if (tail is { IsResolved: true, Node.TotalDuration: not null, Node.HasManualRoute: false })
                                Consider(Combine([produced, tail.Node with { AvailableStock = 0 }],
                                    tail.Node.ShopPurchase?.GoldCost), after);
                        }
                    }
                }

                _allocations = best?.After ?? start;
                return best?.Result;

                void Consider(Resolution? result, Allocations after)
                {
                    if (result is null || !result.Node.HasManualRoute && result is not { IsResolved: true, Node.TotalDuration: not null })
                        return;
                    if (best is null || !best.Value.Result.Node.HasManualRoute &&
                        (result.Node.HasManualRoute || result.Node.TotalDuration < best.Value.Result.Node.TotalDuration ||
                            result.Node.TotalDuration == best.Value.Result.Node.TotalDuration &&
                            HasFundingGap(best.Value.Result.Node) && !HasFundingGap(result.Node)))
                        best = (result, after);
                }

                Resolution Combine(IReadOnlyList<ProductionChainNode> steps, decimal? gp)
                {
                    var gaps = new List<ProductionDataGap>();
                    var time = SumDurations(steps.Select(step => step.TotalDuration), material.Id, gaps);
                    var branches = steps.Select(step => step is { AvailableStock: null, RequiredQuantity: { } need, ProjectedSurplusUsed: 0 } &&
                        (step.InventoryUsed == 0 || step.ShortageQuantity == need) ? step with { AvailableStock = 0 } : step).ToArray();
                    return new(SchedulePreparation(new ProductionChainNode(material.Kind, material.Id, required, inventoryUsed, surplusUsed,
                        quantity, 0, null, null, [new(material.Id, quantity)], null, time, time, branches, gaps)
                    {
                        ShopPurchase = steps.Any(step => step.ShopPurchase is not null)
                            ? new("", "", null, null) { GoldCost = gp, IsCombined = steps.Any(step => step.ShopPurchase is null) }
                            : null,
                        HasManualRoute = steps.Any(step => step.HasManualRoute)
                    }), true);
                }
            }

            List<(Resolution Result, Allocations After)> RankNonPurchase(decimal quantity, bool remainder, double? branchRisk = null,
                bool includeFarming = true)
            {
                var start = _allocations;
                var results = new List<(Resolution, Allocations)>();
                TryRecipes(false, Add, remainder ? quantity : null, branchRisk);
                if (BankOnly)
                    return results;
                if (includeFarming && request.FarmingHerbs is not null)
                {
                    var farming = Farm(material, remainder ? quantity : required.Value, remainder ? 0 : inventoryUsed,
                        remainder ? 0 : surplusUsed, quantity, branchRisk ?? confidenceRisk);
                    if (!remainder && branchRisk is null)
                        fullFarmAttempt = (farming, _allocations, new(start));
                    Add(farming);
                    _allocations = start;
                }
                var gathering = Gather(material, remainder ? quantity : required.Value, remainder ? 0 : inventoryUsed,
                    remainder ? 0 : surplusUsed, quantity, passive is not null, locked: false, confidenceRisk: branchRisk ?? confidenceRisk);
                if (_renewHerbloreCaches && !remainder && branchRisk is null)
                    fullGatherAttempt = (gathering, _allocations, start);
                Add(gathering);
                _allocations = start;
                var activities = request.GatheringSources?[material.Id] ?? [];
                var gatheredFamily = activities.FirstOrDefault(activity => activity.ActivityId == gathering?.Node.Gathering?.ActivityId &&
                    gathering.Node.TotalDuration.HasValue) is { } selected ? AcquisitionRankingFamily(selected) : null;
                HashSet<string>? visited = null;
                foreach (var activity in activities)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (!activity.IsAvailable || activity.IsHidden || gatheredFamily is not null && AcquisitionRankingFamily(activity) == gatheredFamily ||
                        activity.ActivityId == gathering?.Node.Gathering?.ActivityId)
                        continue;
                    if (_renewHerbloreCaches && !(visited ??= new(StringComparer.Ordinal)).Add(activity.ActivityId))
                        continue;
                    Add(Gather(material, remainder ? quantity : required.Value, remainder ? 0 : inventoryUsed,
                        remainder ? 0 : surplusUsed, quantity, hasPassiveSource: false, locked: false, activity.ActivityId,
                        branchRisk ?? confidenceRisk));
                    _allocations = start;
                }
                return results;

                void Add(Resolution? result)
                {
                    if (result?.Node.Ingredients?.Any(child => child.HasManualRoute) == true && !result.Node.HasManualRoute)
                        result = result with { Node = result.Node with { HasManualRoute = true } };
                    if (result is { Node.HasManualRoute: true } or { IsResolved: true, Node.TotalDuration: not null })
                        results.Add((result, _allocations));
                }
            }
        }

        private decimal AffordableQuantity(Material material, ShopPurchaseSnapshot listing, decimal shortage)
        {
            var yield = listing.Products.Where(product => product.ItemId == material.Id).Sum(product => (decimal)product.Quantity);
            if (yield <= 0)
                return 0;
            var needed = decimal.Ceiling(shortage / yield);
            var batches = needed;
            if (listing.RemainingPurchases is { } limit)
                batches = Math.Min(batches, limit - _allocations.Purchases.GetValueOrDefault(listing.PurchaseId));
            foreach (var cost in listing.CurrencyCosts.GroupBy(cost => cost.CurrencyId, StringComparer.Ordinal))
            {
                if (AllowsGoldFunding && cost.Key == "MelvorBase:GoldPieces")
                    continue;
                var price = cost.Sum(component => (decimal)component.Quantity);
                if (price > 0)
                    batches = Math.Min(batches, decimal.Floor((GetStock(new(ProductionMaterialKind.Currency, cost.Key)).Inventory ?? 0) / price));
            }
            return batches >= needed ? shortage : Math.Max(0, batches) * yield;
        }

        private Resolution? Purchase(Material material, decimal required, decimal? inventoryUsed, decimal surplusUsed,
            decimal shortage, bool locked, ProductionTarget? source, double confidenceRisk, string? selectedId = null)
        {
            Resolution? unavailable = null;
            (Resolution Result, Allocations Allocations)? conditionalPurchase = null;
            foreach (var purchase in request.ShopPurchases[material.Id])
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (purchase.IsUnlocked == locked || !MatchesFixedRoute(purchase, source) ||
                    selectedId is not null && selectedId != purchase.PurchaseId)
                    continue;
                var routeName = purchase.IsItemUpgrade ? "Upgrade" : "Shop purchase";
                var isPack = purchase.Products.Where(product => product.Quantity > 0).Sum(product => (long)product.Quantity) > 1;
                Resolution Node(long? batches, IReadOnlyList<ProductionOutputEstimate>? outputs,
                    IReadOnlyList<ProductionChainNode> costs, List<ProductionDataGap> gaps, bool canProject,
                    bool needsExternalSupply = false, bool requiresUnlock = false)
                {
                    var preparation = batches.HasValue ? SumDurations(costs.Select(cost => cost.TotalDuration), material.Id, gaps) : null;
                    var gold = costs.FirstOrDefault(cost => cost.Kind == ProductionMaterialKind.Currency && cost.Id == "MelvorBase:GoldPieces");
                    return new(SchedulePreparation(new ProductionChainNode(material.Kind, material.Id, required, inventoryUsed, surplusUsed,
                        shortage, canProject ? 0 : shortage, null, null, outputs, null,
                        preparation, purchase.IsItemUpgrade || !canProject || needsExternalSupply || locked || requiresUnlock ? null : preparation,
                        costs, gaps.AsReadOnly())
                    {
                        ShopPurchase = purchase.IsItemUpgrade ? null : new(purchase.PurchaseId, purchase.Name, purchase.Section, batches, isPack)
                        { GoldCost = gold?.RequiredQuantity },
                        UpgradeBatches = purchase.IsItemUpgrade ? batches : null,
                        SelectedRoute = purchase.IsItemUpgrade && source is null ? new(UpgradeRouteKind.Upgrade,
                            purchase.PurchaseId, purchase.Name, purchase.Section, locked) : null,
                        IsLocked = locked,
                        Prerequisites = purchase.Prerequisites
                    }), canProject, needsExternalSupply, locked || requiresUnlock);
                }
                Resolution Unavailable(string reason) => Node(null, null, [], [new(purchase.PurchaseId, reason)], false);

                var products = purchase.Products.GroupBy(product => product.ItemId, StringComparer.Ordinal)
                    .Select(group => (Id: group.Key, Quantity: group.Sum(product => (decimal)product.Quantity))).ToArray();
                var perBatch = products.Single(product => product.Id == material.Id).Quantity;
                if (perBatch <= 0 || purchase.Products.Any(product => product.Quantity < 0) ||
                    purchase.ItemCosts.Any(cost => cost.Quantity < 0) || purchase.CurrencyCosts.Any(cost => cost.Quantity < 0))
                {
                    unavailable ??= Unavailable($"{routeName} quantities or costs are invalid.");
                    continue;
                }

                var batches = Math.Max(1m, decimal.Ceiling(shortage / perBatch));
                var reserved = _allocations.Purchases.GetValueOrDefault(purchase.PurchaseId);
                if (purchase.RemainingPurchases is { } remaining && batches > remaining - reserved)
                {
                    unavailable ??= Unavailable($"Shop purchase limit: {Math.Max(0, remaining - reserved):N0} remaining, {batches:N0} needed.");
                    continue;
                }

                var costs = purchase.ItemCosts.Select(cost => (Material: new Material(ProductionMaterialKind.Item, cost.ItemId),
                        Quantity: (decimal)cost.Quantity))
                    .Concat(purchase.CurrencyCosts.Select(cost => (Material: new Material(ProductionMaterialKind.Currency, cost.CurrencyId),
                        Quantity: (decimal)cost.Quantity)))
                    .GroupBy(cost => cost.Material).Select(group => (Material: group.Key, Quantity: group.Sum(cost => cost.Quantity)))
                    .Where(cost => cost.Quantity > 0).ToArray();
                var maxPerBatch = decimal.MaxValue / batches;
                if (batches > long.MaxValue || products.Any(product => product.Quantity > maxPerBatch) ||
                    costs.Any(cost => cost.Quantity > maxPerBatch))
                {
                    unavailable ??= Unavailable($"{routeName} exceeds the supported quantity range.");
                    continue;
                }

                // A failed candidate must not spend balances, projected stock or finite supply reservations.
                var before = _allocations;
                if (purchase.RemainingPurchases is not null)
                    _allocations = _allocations with { Purchases = _allocations.Purchases.SetItem(purchase.PurchaseId, reserved + (long)batches) };

                Resolution[] ingredients;
                _activeItems.Add(material.Id);
                try
                {
                    ingredients = costs.Select(cost => Resolve(cost.Material, cost.Quantity * batches,
                        confidenceRisk: confidenceRisk / costs.Length,
                        allowGoldFunding: !locked && !purchase.IsItemUpgrade && AllowsGoldFunding)).ToArray();
                }
                finally
                {
                    _activeItems.Remove(material.Id);
                }

                var ingredientNodes = Array.AsReadOnly(ingredients.Select(ingredient => ingredient.Node).ToArray());
                if (ingredients.Any(ingredient => !ingredient.CanProject))
                {
                    _allocations = before;
                    unavailable = Node((long)batches, null, ingredientNodes,
                        [new(purchase.PurchaseId, $"{routeName} costs could not all be resolved.")], false);
                    continue;
                }

                var outputs = products.Where(product => product.Quantity > 0)
                    .Select(product => new ProductionOutputEstimate(product.Id, product.Quantity * batches)).ToArray();
                var gaps = new List<ProductionDataGap>();
                var result = Node((long)batches, Array.AsReadOnly(outputs), ingredientNodes, gaps, true,
                    ingredients.Any(ingredient => ingredient.NeedsExternalSupply), ingredients.Any(ingredient => ingredient.RequiresUnlock));
                if (request.FarmingHerbs is not null)
                    result = result with { Node = result.Node with { PreparationWork = WorkFor(result.Node) } };
                bool? supportedInputs = null;
                foreach (var output in outputs)
                {
                    var excess = output.Quantity!.Value - (output.ItemId == material.Id ? shortage : 0);
                    if (excess > 0 && (supportedInputs ??= ingredients.All(ingredient =>
                        !HasFundingGap(ingredient.Node) && (!UsesConfidence || !HasBudgetGap(ingredient.Node)))))
                        CreditSurplus(new Material(ProductionMaterialKind.Item, output.ItemId), excess, ResourceCredit.DeterministicBatch,
                            gaps, result.Node.PreparationWork);
                }
                if (result.IsResolved || locked && !result.NeedsExternalSupply || ingredientNodes.Any(child => child.HasManualRoute))
                    return result;

                if (conditionalPurchase is null || conditionalPurchase.Value.Result.NeedsExternalSupply && !result.NeedsExternalSupply)
                    conditionalPurchase = (result, _allocations);
                _allocations = before;
            }
            if (conditionalPurchase is { } conditional)
            {
                _allocations = conditional.Allocations;
                return conditional.Result;
            }
            return unavailable;
        }

        // Compare only methods with an approved shared timing model. Other families retain their existing priority.
        private Type? AcquisitionRankingFamily(GatheringActivitySnapshot activity) => activity.Cycle switch
        {
            FishingCycle => typeof(FishingCycle),
            HuntingCycle when PlansHuntingTraps => typeof(HuntingCycle),
            _ => null
        };

        private GatheringCalculator.Estimate RefineFishing(GatheringActivitySnapshot source, decimal shortage)
        {
            var adjusted = request.ExcludesDoubling ? WithoutAcquisitionDoubling(source) : source;
            var reserved = source.Cycle is FishingCycle { Bait: { } bait }
                ? bait.Stock - Math.Min(bait.Stock, AvailableBait(bait.ItemId) ?? 0) : 0;
            var key = new AcquisitionEstimateKey(adjusted, shortage, reserved, null, null, 0, Refined: true);
            return _sharedAcquisitionEstimates is { } cache
                ? CachedAcquisition(cache, key, _renewHerbloreCaches ? 32_768 : 16_384) : CalculateAcquisition(key);
        }

        public readonly record struct AcquisitionEstimateKey(GatheringActivitySnapshot Activity, decimal Shortage,
            long ReservedFishingBait, decimal? Traps, long? HuntingBait, long ReservedOvergrowth, bool Refined = false,
            bool Conservative = false, bool NoPreservation = false, bool AcquireHuntingTraps = false)
        {
            // Equality still compares the entire effective snapshot. Hash the stable identities
            // and changing forecast inputs without repeatedly hashing nested reward definitions.
            public override int GetHashCode() => HashCode.Combine(Activity.ActivityId, Activity.ItemId, Shortage,
                ReservedFishingBait, Traps, HuntingBait, ReservedOvergrowth,
                HashCode.Combine(Refined, Conservative, NoPreservation, AcquireHuntingTraps));
        }
        private Dictionary<AcquisitionEstimateKey, GatheringCalculator.Estimate>? _huntingAcquisitionEstimates;
        private Dictionary<AcquisitionEstimateKey, GatheringCalculator.Estimate>? _sharedAcquisitionEstimates;
        private HuntingProgressionForecaster.Scratch? _gatheringHuntingScratch;
        public int SharedGatheringHits { get; private set; }
        public int SharedGatheringMisses { get; private set; }

        public void ShareAcquisitionEstimates(Dictionary<AcquisitionEstimateKey, GatheringCalculator.Estimate>? cache) =>
            _sharedAcquisitionEstimates = cache;

        private Queue<AcquisitionEstimateKey>? _trapGatheringOrder;
        private Dictionary<AcquisitionEstimateKey, GatheringCalculator.Estimate>? _trapGatheringCache;
        private Dictionary<ProductionConfidenceBudget.JointBudgetKey, int>? _trapJointBudgets;
        internal long TrapGatheringHits { get; private set; }
        internal long TrapGatheringMisses { get; private set; }

        private GatheringCalculator.Estimate EstimateAcquisition(GatheringActivitySnapshot activity,
            GatheringActivitySnapshot available, decimal shortage, bool fundedFishingBait = false)
        {
            if (!conservative && available.Cycle is WoodcuttingCycle { Rewards: { } wood } tree &&
                _allocations.ProjectedOvergrowth?.GetValueOrDefault(activity.ActivityId) is > 0 and var generated)
                available = available with { Cycle = tree with { Rewards = wood with { ProjectedOvergrowth = generated } } };
            var acquireTraps = PlansHuntingTraps && activity.IsAvailable;
            var key = new AcquisitionEstimateKey(request.ExcludesDoubling ? WithoutAcquisitionDoubling(available) : available,
                shortage, !fundedFishingBait && activity.Cycle is FishingCycle { Bait: { } fishingBait }
                    ? fishingBait.Stock - Math.Min(fishingBait.Stock, AvailableBait(fishingBait.ItemId) ?? 0) : 0,
                !acquireTraps && activity.Cycle is HuntingCycle { TrapItemId: { } trapId }
                    ? GetStock(new Material(ProductionMaterialKind.Item, trapId)).Inventory : null,
                activity.Cycle is HuntingCycle { Bait: { } huntingBait } ? AvailableBait(huntingBait.ItemId) : null,
                activity.Cycle is WoodcuttingCycle ? _allocations.Overgrowth.GetValueOrDefault(activity.ActivityId) : 0,
                Conservative: conservative, NoPreservation: request.UsesFullInputCosts, AcquireHuntingTraps: acquireTraps);
            if (_trapFundingDependencies is not null && OptionalCookingWork is null)
            {
                if (_sharedAcquisitionEstimates?.TryGetValue(key, out var sharedHit) == true)
                {
                    SharedGatheringHits++;
                    TrapGatheringHits++;
                    return sharedHit;
                }
                var cache = _trapGatheringCache ??= new();
                if (cache.TryGetValue(key, out var hit))
                {
                    TrapGatheringHits++;
                    return hit;
                }
                TrapGatheringMisses++;
                var result = CalculateAcquisition(key);
                var order = _trapGatheringOrder ??= new();
                if (cache.Count == 32_768)
                    cache.Remove(order.Dequeue());
                cache.Add(key, result);
                order.Enqueue(key);
                return result;
            }
            if (_sharedAcquisitionEstimates is { } shared)
                return CachedAcquisition(shared, key, _renewHerbloreCaches ? 32_768 : 16_384);
            if (_huntingSupplies is null && !(PlansHuntingTraps && activity.Cycle is HuntingCycle))
                return CalculateAcquisition(key);
            cancellationToken.ThrowIfCancellationRequested();
            // This forecast is read-only. Its finite-supply inputs are already reflected in the key.
            return CachedAcquisition(_huntingAcquisitionEstimates ??= new(), key, 1024);
        }

        private GatheringCalculator.Estimate CalculateAcquisition(AcquisitionEstimateKey key)
        {
            OptionalCookingWork?.GatheringMiss();
            if (key.Refined)
                return GatheringCalculator.Calculate(key.Activity, key.Shortage, conservative: false,
                    reservedBait: key.ReservedFishingBait, cancellationToken: cancellationToken, fishingWorkLimit: 1_000_000);

            // The inner memo has no ledger state, even when the outer estimate cache is scenario-local.
            var snapshot = key.Activity.Cycle is HuntingCycle { Journal: { } journal } hunt &&
                (hunt.IsDiscovered != true || journal.FutureLevels.Count > 0)
                ? key.Activity with { HuntingScratch = _gatheringHuntingScratch ??= huntingScratch?.Value ?? new() }
                : key.Activity;
            return GatheringCalculator.Calculate(snapshot, key.Shortage, key.Conservative, reservedBait: key.ReservedFishingBait,
                availableTraps: key.Traps, noPreservation: key.NoPreservation, availableHuntingBait: key.HuntingBait,
                reservedOvergrowth: key.ReservedOvergrowth, cancellationToken: cancellationToken,
                acquireHuntingTraps: key.AcquireHuntingTraps);
        }

        private GatheringCalculator.Estimate CachedAcquisition(
            Dictionary<AcquisitionEstimateKey, GatheringCalculator.Estimate> cache,
            AcquisitionEstimateKey key, int limit)
        {
            if (cache.TryGetValue(key, out var hit))
            {
                if (ReferenceEquals(cache, _sharedAcquisitionEstimates))
                    SharedGatheringHits++;
                if (OptionalCookingWork is { } work)
                    work.GatheringHits++;
                return hit;
            }
            if (ReferenceEquals(cache, _sharedAcquisitionEstimates))
                SharedGatheringMisses++;
            var result = CalculateAcquisition(key);
            if (_renewHerbloreCaches && cache.Count >= limit)
                cache.Clear();
            if (cache.Count < limit)
                cache.Add(key, result);
            return result;
        }

        private Resolution? Gather(Material material, decimal required, decimal? inventoryUsed, decimal surplusUsed,
            decimal shortage, bool hasPassiveSource, bool locked, string? selectedId = null, double confidenceRisk = .05)
        {
            var opening = _allocations;
            Allocations? afterTraps = null;
            Resolution? chosenTraps = null;
            TimeSpan? selectedTime = null;
            GatheringActivitySnapshot? chosen = null;
            GatheringCalculator.Estimate? estimate = null;
            MiningLogEstimate? supplyUse = null;
            string? supplyItem = null;
            Type? rankingFamily = null;
            var refinements = 2;
            var uncertainFishingComparison = false;

            static bool Overlaps(GatheringCalculator.Estimate first, GatheringCalculator.Estimate second) =>
                first.FishingMilliseconds is { } a && second.FishingMilliseconds is { } b &&
                (!a.IsExact || !b.IsExact) && a.Lower <= b.Upper && b.Lower <= a.Upper;
            ThievingTraining.Method RemainingTraining(ThievingTraining.Method method)
            {
                ThievingTraining.Supply[]? adjusted = null;
                for (var index = 0; index < method.Supplies.Length; index++)
                {
                    var supply = method.Supplies[index];
                    var remaining = Math.Max(0, supply.Equipped - _allocations.EquippedSupplies.GetValueOrDefault(supply.Id));
                    if (remaining == supply.Equipped)
                        continue;
                    adjusted ??= method.Supplies.ToArray();
                    adjusted[index] = supply with { Equipped = remaining };
                }
                var food = method.SelectedFood;
                if (food is not null)
                {
                    var balance = GetStock(new Material(ProductionMaterialKind.Item, food.Id)).Inventory;
                    if (balance < food.Stock)
                        food = food with { Stock = (long)balance.Value };
                }
                return adjusted is null && ReferenceEquals(food, method.SelectedFood) ? method :
                    method with { Supplies = adjusted ?? method.Supplies, SelectedFood = food };
            }
            IReadOnlyList<ProductionChainNode> chosenPilotCosts = [];
            var chosenPilotPreparation = TimeSpan.Zero;
            foreach (var original in request.GatheringSources?[material.Id] ?? [])
            {
                using var rabbit = !locked && CanOptimizeRecursiveSupply(RecursiveSupplyFamily.Hunting, material)
                    ? RabbitHuntingCandidates(original, material, opening, shortage, confidenceRisk).GetEnumerator() : null;
                LevelEvaluation? funding = null;
                var activity = original;
                var stopGathering = false;
                do
                {
                    _allocations = funding?.Ledger ?? opening;
                    IReadOnlyList<ProductionChainNode> pilotCosts = funding?.Costs ?? [];
                    var pilotPreparation = funding?.Preparation ?? TimeSpan.Zero;
                    GatheringCalculator.Estimate? pilotEstimate = null;
                    if (!locked && CanOptimizeRecursiveSupply(RecursiveSupplyFamily.Mining, material) &&
                        PilotMining(material, original, shortage, confidenceRisk) is { } mining)
                        (activity, pilotCosts, pilotPreparation, pilotEstimate) = mining;
                    if (!locked && _recursivePilot is { Family: RecursiveSupplyFamily.Woodcutting or RecursiveSupplyFamily.Fishing or RecursiveSupplyFamily.Thieving } &&
                        PilotGathering(material, original, shortage, confidenceRisk) is { } gatheringPilot)
                        (activity, pilotCosts, pilotPreparation, pilotEstimate) = gatheringPilot;
                    cancellationToken.ThrowIfCancellationRequested();
                    if (activity.IsAvailable == locked || selectedId is not null && selectedId != activity.ActivityId)
                        continue;
                    if (activity.IsAlternateHuntingSetup && (!PlansHuntingTraps || locked))
                        continue;
                    if (activity.IsAlternateHuntingSetup)
                        OptionalCookingWork?.Visit();
                    var candidateFamily = AcquisitionRankingFamily(activity);
                    if (rankingFamily is not null && candidateFamily != rankingFamily)
                        continue;
                    if (activity.IsIncidental && (hasPassiveSource || estimate is not null && chosen?.IsIncidental == false))
                    {
                        stopGathering = true;
                        break;
                    }

                    if (!locked && activity.IsHidden)
                    {
                        if (!hasPassiveSource)
                            chosen ??= activity;
                        continue;
                    }

                    // All forecasts read equivalent opening allocations. Reserve finite Hunting equipment before trap preparation.
                    var available = pilotCosts.Count == 0 ? AvailableGatheringEquipment(activity) : activity;
                    if (_procurementCreditSkill == "MelvorBase:Hunting" && available.Cycle is HuntingCycle
                        { PreparationAward: > 0, Journal: not null, Rewards: not null } preparation)
                        available = available with { Cycle = AdvanceHuntingJournal(preparation, activity.ActivityId, _allocations)
                            with { CreditPreparation = true } };
                    if (pilotEstimate is null && available.Cycle is ThievingCycle { Training: { } training } thieving)
                        available = available with { Cycle = thieving with { Training = RemainingTraining(training),
                            TrainingWithoutDoubling = thieving.TrainingWithoutDoubling is { } without
                                ? RemainingTraining(without) : null } };

                    var candidate = activity.Cycle is ThievingCycle { Lockpicks: { } selfSupply } && selfSupply.ItemId == material.Id
                        ? new GatheringCalculator.Estimate(null, null, null,
                            [new(activity.ActivityId, "This Thieving route requires the item it would supply.")])
                        : activity.Cycle is null
                        ? new GatheringCalculator.Estimate(null, null, null,
                            [new(activity.ActivityId, activity.HasLiveWrapper
                                ? activity.TimingLimitation ?? "Gathering timing is unavailable for this activity."
                                : "The activity has no live statistics wrapper.")])
                        : pilotEstimate ?? EstimateAcquisition(activity, available, shortage);
                    if (funding is null) ReserveHuntingEquipment(candidate.HuntingEquipmentSpent);
                    if (activity.IsAlternateHuntingSetup &&
                        (candidate.Duration is null || selectedTime is { } incumbent && candidate.Duration >= incumbent))
                        continue;
                    var traps = PlansHuntingTraps && !locked && candidate.TrapsRequired > 0 && candidate.Duration.HasValue &&
                        activity.Cycle is HuntingCycle { TrapItemId: { } trapId }
                        ? ResolveTraps(trapId, candidate) : null;
                    var candidateTime = traps is null ? AddTime(candidate.Duration, pilotPreparation)
                        : traps.IsResolved ? AddTime(AddTime(candidate.Duration, traps.Node.TotalDuration), pilotPreparation) : null;
                    if (activity.IsAlternateHuntingSetup &&
                        (candidateTime is null || traps is not null && (traps.RequiresUnlock || HasBudgetGap(traps.Node))))
                        continue;
                    if (rankingFamily == typeof(FishingCycle) && chosen is not null && estimate is not null &&
                        Overlaps(candidate, estimate))
                    {
                        if (refinements > 0)
                        {
                            refinements--;
                            if (estimate.FishingMilliseconds is { IsExact: false })
                                estimate = RefineFishing(chosen, shortage);
                            if (candidate.FishingMilliseconds is { IsExact: false } && Overlaps(candidate, estimate))
                                candidate = RefineFishing(available, shortage);
                        }
                        uncertainFishingComparison |= Overlaps(candidate, estimate);
                    }
                    var faster = pilotCosts.Count == 0 && chosenPilotCosts.Count == 0 &&
                        candidate.FishingMilliseconds is { } candidateBounds && estimate?.FishingMilliseconds is { } currentBounds &&
                        candidate.Duration.HasValue && estimate.Duration.HasValue
                        ? candidateBounds.Midpoint < currentBounds.Midpoint
                        : candidateTime < selectedTime;
                    var suppliesNeeded = activity.Cycle switch
                    {
                        MiningCycle { SightingsLogs: { } logs } when candidate.MiningHitsRequired is { } hits =>
                            (logs.ItemId, logs.Equipped, Required: hits),
                        ThievingCycle { Lockpicks: { } picks } when candidate.Cycles is { } attempts =>
                            (picks.ItemId, picks.Equipped, Required: picks.Required(attempts)),
                        _ => default
                    };
                    MiningLogEstimate? candidateSupply = null;
                    if (suppliesNeeded.ItemId is { } id)
                    {
                        var equipped = Math.Max(0, suppliesNeeded.Equipped - _allocations.EquippedSupplies.GetValueOrDefault(id));
                        var bank = GetStock(new(ProductionMaterialKind.Item, id)).Inventory;
                        candidateSupply = new(suppliesNeeded.Required, equipped, bank is { } stock ? (long)decimal.Floor(stock) : null);
                    }
                    var needsSupply = candidateSupply?.NeedsExternalSupply == true || traps is { IsResolved: false };
                    var selectedNeedsSupply = supplyUse?.NeedsExternalSupply == true || chosenTraps is { IsResolved: false };
                    if ((rankingFamily is not null && !needsSupply && faster) ||
                        estimate is null || (estimate.Cycles is null && candidate.Cycles is not null) ||
                        (candidate.Cycles is not null && selectedNeedsSupply && !needsSupply) ||
                        (selectedTime is null && candidateTime is not null && !needsSupply))
                    {
                        chosen = available;
                        estimate = candidate;
                        supplyUse = candidateSupply;
                        supplyItem = suppliesNeeded.ItemId;
                        chosenTraps = traps;
                        afterTraps = _allocations;
                        selectedTime = candidateTime;
                        chosenPilotCosts = pilotCosts;
                        chosenPilotPreparation = pilotPreparation;
                    }
                    if (selectedTime is not null && supplyUse?.NeedsExternalSupply != true)
                    {
                        // The legacy conservative bounds are separate from the expected timing used by every player model.
                        if (conservative || locked || candidateFamily is null ||
                            selectedId is not null && candidateFamily != typeof(HuntingCycle))
                        {
                            stopGathering = true;
                            break;
                        }
                        rankingFamily = candidateFamily;
                    }
                } while (NextRabbitVariant());
                if (stopGathering) break;

                bool NextRabbitVariant()
                {
                    if (rabbit?.MoveNext() != true) return false;
                    (activity, funding) = rabbit.Current;
                    return true;
                }
            }

            _allocations = afterTraps ?? opening;
            if (chosen is null)
                return null;

            if (estimate?.HuntingProgress is { } huntingProgress && !locked && chosen.Cycle is HuntingCycle { Journal: { } openingJournal })
            {
                var journals = _allocations.HuntingJournals ?? ImmutableDictionary<string, HuntingPreparationProgress>.Empty;
                var previous = journals.GetValueOrDefault(chosen.ActivityId);
                _allocations = _allocations with
                {
                    HuntingXp = _allocations.HuntingXp + huntingProgress.SkillXp,
                    HuntingJournals = journals.SetItem(chosen.ActivityId, new(
                        0, Math.Max(previous?.JournalXp ?? openingJournal.Experience, openingJournal.Experience) + huntingProgress.JournalXp,
                        huntingProgress.Discovered || previous?.Discovered == true))
                };
            }

            // Capture expected mining credit before replacing output counts with material confidence reserves.
            var expectedMining = estimate;
            var miningXp = !locked && !chosen.UsesBaseStats && estimate?.Duration is not null &&
                chosen.Cycle is MiningCycle { BreakXp: > 0 and < double.PositiveInfinity and var award,
                    RawShatterChance: >= 0 and <= 1 and var shatter, FiniteSupplies: null, Consumable: null } &&
                estimate.Cycles is > 0 and var breaks ? breaks * award * (1 + shatter) : (double?)null;
            var woodcuttingXp = !locked && !chosen.UsesBaseStats && estimate?.Duration is not null &&
                chosen.Cycle is WoodcuttingCycle { CutXp: > 0 and < double.PositiveInfinity and var cutAward } &&
                estimate.Cycles is > 0 and var woodCuts ? woodCuts * cutAward : (double?)null;
            var fishingXp = !locked && !chosen.UsesBaseStats && estimate?.Duration is not null &&
                chosen.Cycle is FishingCycle { XpPerCast: > 0 and var castXp } &&
                (estimate.FishingExpectedCasts ?? estimate.Cycles) is > 0 and var casts ? casts * castXp : (double?)null;
            var confidenceFallback = UsesConfidence && (chosenPilotCosts.Count == 0 || estimate?.DependableOutput is null);
            if (UsesConfidence && !locked && !chosen.UsesBaseStats && estimate is { Duration: not null } fishingEstimate &&
                (chosen.Cycle is FishingCycle { Potion: not null } or FishingCycle { Bait: not null }))
            {
                confidenceFallback = true;
                if (!request.ExcludesDoubling &&
                    GatheringCalculator.BudgetFiniteFishingAcquisition(chosen, shortage, confidenceRisk, cancellationToken) is { } fishingBudget)
                {
                    estimate = fishingEstimate with { DependableOutput = shortage,
                        BaitRequired = Math.Max(fishingEstimate.BaitRequired, fishingBudget.Bait),
                        FishingDosesUsed = Math.Max(fishingEstimate.FishingDosesUsed, fishingBudget.Potion) };
                    confidenceFallback = false;
                }
            }
            if (UsesConfidence && !locked && !chosen.UsesBaseStats && estimate?.Cycles is not null &&
                chosen.Cycle is MiningCycle { SightingsLogs: null, Consumable: null, FiniteSupplies: null, RewardItemId: null } or WoodcuttingCycle &&
                (chosen.Cycle is not WoodcuttingCycle { Rewards: { } wood } ||
                    !wood.Entries.Any(row => row.ItemId == material.Id && row.Cadence == GatheringRewardCadence.OnHit)))
            {
                // A verified per-break or per-cut floor can fund preparation even if the
                // number of hits varies. Keep expected hit timing for that budgeted count.
                var floor = GatheringCalculator.Calculate(chosen, shortage, true,
                    reservedOvergrowth: _allocations.Overgrowth.GetValueOrDefault(chosen.ActivityId),
                    cancellationToken: cancellationToken);
                if (floor.Cycles is > 0 && floor.Output >= shortage && floor.Duration.HasValue)
                {
                    var timing = GatheringCalculator.Calculate(chosen, floor.Cycles.Value, false, countActions: true);
                    if (timing.Duration.HasValue)
                    {
                        estimate = estimate.ProjectedOvergrowthSpent > 0
                            ? estimate with { DependableOutput = shortage, OvergrowthSpent = Math.Max(
                                estimate.OvergrowthSpent, floor.OvergrowthSpent) }
                            : (_procurementCreditSkill == "MelvorBase:Mining" && miningXp is not null ||
                               _procurementCreditSkill == "MelvorBase:Woodcutting" && woodcuttingXp is not null)
                                ? expectedMining! with { DependableOutput = floor.Output }
                                : floor with { Duration = timing.Duration, Gaps = timing.Gaps,
                                    WoodcuttingExpectedHits = timing.WoodcuttingExpectedHits,
                                    WoodcuttingSupplyDosesUsed = timing.WoodcuttingSupplyDosesUsed };
                        confidenceFallback = false;
                    }
                }
            }
            var gaps = estimate?.Gaps.ToList() ?? [new(chosen.ActivityId, chosen.IsAvailable
                ? "Gathering activity is hidden."
                : "Gathering activity is locked by unmet requirements.")];
            if (uncertainFishingComparison)
                gaps.Add(new(chosen.ActivityId, "Some Fishing routes could not be separated reliably within the calculation limit."));
            if (estimate is { OvergrowthSpent: > 0 })
            {
                var spent = _allocations.Overgrowth.GetValueOrDefault(chosen.ActivityId) + estimate.OvergrowthSpent;
                _allocations = _allocations with { Overgrowth = _allocations.Overgrowth.SetItem(chosen.ActivityId, spent) };
            }
            if (!conservative && !locked && estimate is { Duration: not null } routeEstimate)
            {
                if (routeEstimate.ProjectedOvergrowthSpent > 0 && _allocations.ProjectedOvergrowth is { } growth)
                {
                    var remaining = growth.GetValueOrDefault(chosen.ActivityId) - routeEstimate.ProjectedOvergrowthSpent;
                    _allocations = _allocations with { ProjectedOvergrowth = remaining > 0
                        ? growth.SetItem(chosen.ActivityId, remaining) : growth.Remove(chosen.ActivityId) };
                }
                if (chosen.Cycle is WoodcuttingCycle { OvergrowthGeneration: { } generation } tree &&
                    generation.Chance is > 0 and <= 1 && routeEstimate.Cycles is > 0 and var cuts &&
                    (routeEstimate.WoodcuttingExpectedHits ?? GatheringCalculator.HitsPerTree(tree, false) * cuts) is > 0 and var hits &&
                    hits * generation.Chance is > 0 and < (double)decimal.MaxValue and var expected)
                {
                    var recipientGrowth = _allocations.ProjectedOvergrowth ?? ImmutableDictionary<string, decimal>.Empty;
                    // Every successful roll supplies the same stack to each eligible bush.
                    foreach (var recipient in generation.Recipients)
                        recipientGrowth = recipientGrowth.SetItem(recipient,
                            Math.Min(long.MaxValue, recipientGrowth.GetValueOrDefault(recipient) + (decimal)expected));
                    _allocations = _allocations with { ProjectedOvergrowth = recipientGrowth };
                }
            }
            if (chosenTraps is null && estimate is { TrapsRequired: > 0 } &&
                chosen.Cycle is HuntingCycle { TrapItemId: { } usedTrapId })
            {
                var trap = new Material(ProductionMaterialKind.Item, usedTrapId);
                var stock = GetStock(trap);
                var reserved = estimate.ExpectedTrapsConsumed > 0 && UsesConfidence && stock.Inventory is { } onHand
                    ? Math.Min(onHand, estimate.TrapsRequired)
                    : estimate.ExpectedTrapsConsumed;
                SetStock(trap, stock.Spend(reserved));
            }
            var usedBaitId = chosen.Cycle switch
            {
                HuntingCycle hunting => hunting.Bait?.ItemId,
                FishingCycle fishing => fishing.Bait?.ItemId,
                _ => null
            };
            if (estimate is { BaitRequired: > 0 } && usedBaitId is not null &&
                !chosenPilotCosts.Any(row => row.Id == usedBaitId))
            {
                var bait = new Material(ProductionMaterialKind.Item, usedBaitId);
                var stock = GetStock(bait);
                var fromInventory = Math.Min(decimal.Floor(stock.Inventory ?? 0), estimate.BaitRequired);
                SetStock(bait, stock.Spend(fromInventory, estimate.BaitRequired - fromInventory));
            }
            if (chosenPilotCosts.Count == 0 && estimate is { FishingDosesUsed: > 0 } && chosen.Cycle is FishingCycle { Potion: { } fishingPotion })
            {
                var used = _allocations.EquippedSupplies.GetValueOrDefault(fishingPotion.ItemId) + estimate.FishingDosesUsed;
                _allocations = _allocations with { EquippedSupplies = _allocations.EquippedSupplies.SetItem(fishingPotion.ItemId, used) };
            }
            if (estimate is { MiningDosesUsed: > 0 } && chosen.Cycle is MiningCycle { Consumable: { } dose })
            {
                var used = _allocations.EquippedSupplies.GetValueOrDefault(dose.ItemId) + estimate.MiningDosesUsed;
                _allocations = _allocations with { EquippedSupplies = _allocations.EquippedSupplies.SetItem(dose.ItemId, used) };
            }
            if (chosenPilotCosts.Count == 0 && estimate?.WoodcuttingSupplyDosesUsed is { } woodSpent)
                foreach (var entry in woodSpent)
                {
                    var used = _allocations.EquippedSupplies.GetValueOrDefault(entry.Key) + entry.Value;
                    _allocations = _allocations with { EquippedSupplies = _allocations.EquippedSupplies.SetItem(entry.Key, used) };
                }
            if (chosenPilotCosts.Count == 0 && estimate?.MiningSupplyDosesUsed is { } miningSpent)
                foreach (var entry in miningSpent)
                {
                    var used = _allocations.EquippedSupplies.GetValueOrDefault(entry.Key) + entry.Value;
                    _allocations = _allocations with { EquippedSupplies = _allocations.EquippedSupplies.SetItem(entry.Key, used) };
                }
            IReadOnlyList<ProductionChainNode> supplies = chosenTraps is null ? [] : [chosenTraps.Node];
            if (chosenPilotCosts.Count == 0 && estimate is { FishingDosesUsed: > 0 } &&
                chosen.Cycle is FishingCycle { Potion: { } equippedFishing })
                supplies = [.. supplies, EquippedMaterial(equippedFishing.ItemId, equippedFishing.Equipped, estimate.FishingDosesUsed)];
            if (chosenPilotCosts.Count == 0 && estimate?.WoodcuttingSupplyDosesUsed is { } woodReservations &&
                chosen.Cycle is WoodcuttingCycle { FiniteSupplies: { } finiteWood })
                supplies = [.. supplies, .. finiteWood.Supplies.Where(supply => woodReservations.GetValueOrDefault(supply.ItemId) > 0)
                    .Select(supply => EquippedMaterial(supply.ItemId, supply.Equipped, woodReservations[supply.ItemId]))];
            if (chosenPilotCosts.Count == 0 && estimate is { MiningDosesUsed: > 0 } &&
                chosen.Cycle is MiningCycle { Consumable: { } equippedMining })
                supplies = [.. supplies, EquippedMaterial(equippedMining.ItemId, equippedMining.Equipped, estimate.MiningDosesUsed)];
            if (chosenPilotCosts.Count == 0 && estimate?.MiningSupplyDosesUsed is { } miningReservations &&
                chosen.Cycle is MiningCycle { FiniteSupplies: { } finiteMining })
                supplies = [.. supplies, .. finiteMining.Supplies.Where(supply => miningReservations.GetValueOrDefault(supply.ItemId) > 0)
                    .Select(supply => EquippedMaterial(supply.ItemId, supply.Equipped, miningReservations[supply.ItemId]))];
            if (supplyUse is not null && supplyItem is { } supplyId)
            {
                var equippedUsed = _allocations.EquippedSupplies.GetValueOrDefault(supplyId) + supplyUse.EquippedUsed;
                _allocations = _allocations with { EquippedSupplies = _allocations.EquippedSupplies.SetItem(supplyId, equippedUsed) };
                var supplyMaterial = new Material(ProductionMaterialKind.Item, supplyId);
                var stock = GetStock(supplyMaterial);
                SetStock(supplyMaterial, stock.Spend(supplyUse.BankUsed));
                var supplyNode = MiningLogNode(supplyId, supplyUse);
                supplies = [chosen.Cycle is ThievingCycle ? supplyNode with { MiningLogs = null, Lockpicks = supplyUse } : supplyNode];
            }
            if (chosenPilotCosts.Count == 0 && chosen.Cycle is HuntingCycle { FiniteEquipment: { } finite } &&
                estimate?.HuntingEquipmentSpent is { } huntingSpent)
                supplies = [.. supplies, .. HuntingEquipmentNodes(finite, huntingSpent)];
            if (estimate is { ThievingSupplies.Count: > 0 })
            {
                foreach (var entry in estimate.ThievingSupplies.Where(entry => !chosenPilotCosts.Any(row => row.Id == entry.Supply.Id)))
                {
                    var used = _allocations.EquippedSupplies.GetValueOrDefault(entry.Supply.Id) + entry.Used;
                    _allocations = _allocations with
                    {
                        EquippedSupplies = _allocations.EquippedSupplies.SetItem(entry.Supply.Id, used)
                    };
                }
                supplies = [.. supplies, .. estimate.ThievingSupplies.Where(entry => !chosenPilotCosts.Any(row => row.Id == entry.Supply.Id))
                    .Select(entry => ThievingEquippedSupply(entry.Supply, entry.Used))];
            }
            if (estimate?.ThievingFood is { } foodUse && !chosenPilotCosts.Any(row => row.Id == foodUse.Id))
            {
                var foodMaterial = new Material(ProductionMaterialKind.Item, foodUse.Id);
                var foodStock = GetStock(foodMaterial);
                if (foodStock.Inventory is null)
                    foodStock = foodStock with { Inventory = foodUse.Stock };
                SetStock(foodMaterial, foodStock.Spend(foodUse.Used));
                supplies = [.. supplies, ThievingFoodSupply(foodUse.Id, foodUse.Used, foodStock.Inventory)];
            }
            if (estimate?.ThievingHealing is { } healing)
                supplies = ThievingFoodMaterialRows(supplies, healing);
            var canProject = estimate?.Cycles is not null ||
                chosen.Cycle is MiningCycle { RewardItemId: not null } && estimate?.Duration is not null;
            var node = SchedulePreparation(new ProductionChainNode(material.Kind, material.Id, required, inventoryUsed, surplusUsed,
                shortage, canProject ? 0 : shortage, null, null, [new(material.Id, estimate?.Output)],
                estimate?.Duration, chosenTraps is not null ? AddTime(chosenTraps.Node.TotalDuration, chosenPilotPreparation) :
                    canProject ? chosenPilotPreparation : null,
                chosenTraps is null ? AddTime(estimate?.Duration, chosenPilotPreparation) : selectedTime,
                chosenPilotCosts.Count == 0 ? supplies : [.. chosenPilotCosts, .. supplies], gaps.AsReadOnly())
            {
                Gathering = new GatheringActivityEstimate(chosen.ActivityId, estimate?.Cycles)
                { Identity = chosen.Identity, IsApproximate = estimate?.IsApproximate == true,
                    HuntingSetup = estimate?.Duration is not null && chosen.Cycle is HuntingCycle setup &&
                        (setup.TraplessEnabled || setup.TrapItemId is not null)
                        ? new(setup.TraplessEnabled, setup.TrapItemId, estimate.BaitRequired > 0 ? setup.Bait?.ItemId : null)
                        : null,
                    ThievingLethalRisk = estimate?.ThievingLethalRisk == true, ThievingHealing = estimate?.ThievingHealing },
                IsLocked = locked,
                HasPreservableCosts = chosen.Cycle is HuntingCycle { TrapItemId: not null, Limitation: null,
                    RawTrapPreservation: null or > 0 and <= 1 },
                UsesBaseStats = chosen.UsesBaseStats,
                HasConfidenceFallback = confidenceFallback,
                MiningPreparationXp = miningXp,
                WoodcuttingPreparationXp = woodcuttingXp,
                FishingPreparationXp = fishingXp,
                ThievingPreparationXp = !locked && !chosen.UsesBaseStats ? estimate?.ThievingXp : null,
                Prerequisites = chosen.Prerequisites
            });
            if (request.FarmingHerbs is not null && node.PreparationWork is null)
                node = node with { PreparationWork = WorkFor(node) };
            if (estimate?.Output is { } output && chosenTraps?.IsResolved != false)
            {
                var dependable = !confidenceFallback && !locked && !chosen.UsesBaseStats
                    ? estimate.DependableOutput ??
                        (estimate.ProjectedOvergrowthSpent == 0 && HasFixedGatheringLot(chosen) ? output : null)
                    : null;
                CreditSurplus(material, (dependable ?? output) - shortage,
                    dependable.HasValue ? ResourceCredit.DeterministicBatch : ResourceCredit.StatisticalExpected, gaps,
                    node.PreparationWork);
            }
            return new Resolution(node, canProject, NeedsExternalSupply: supplyUse?.NeedsExternalSupply == true || chosenTraps is { IsResolved: false },
                RequiresUnlock: locked || chosenTraps?.RequiresUnlock == true);

            Resolution ResolveTraps(string id, GatheringCalculator.Estimate hunt)
            {
                _activeItems.Add(material.Id);
                try
                {
                    return FundHuntingTraps(id, hunt.TrapsRequired, confidenceRisk, hunt.ExpectedTrapsConsumed == 0);
                }
                finally
                {
                    _activeItems.Remove(material.Id);
                }
            }
        }

        internal void SetHuntingOpening(Allocations opening) => _allocations = opening;

        private bool? _tracksHuntingPreparation;
        private bool TracksHuntingPreparation => _tracksHuntingPreparation ??= request.GatheringSources?.Any(group =>
            group.Any(source => source.Cycle is HuntingCycle { PreparationAward: > 0, Journal: not null, Rewards: not null })) == true;

        internal Resolution[] ResolveHuntingPreparation(IReadOnlyList<ProductionChainNode> supplies, double risk, out Allocations prepared)
        {
            _procurementCreditSkill = TracksHuntingPreparation ? "MelvorBase:Hunting" : null;
            try
            {
                var materials = supplies.Select(supply => Resolve(new(ProductionMaterialKind.Item, supply.Id),
                    supply.RequiredQuantity, confidenceRisk: risk)).ToArray();
                prepared = _allocations;
                return materials;
            }
            finally { _procurementCreditSkill = null; }
        }

        internal void ReserveHuntingEquipment(IReadOnlyDictionary<string, long>? spent)
        {
            if (spent is null)
                return;
            foreach (var entry in spent)
                _allocations = _allocations with { EquippedSupplies = _allocations.EquippedSupplies.SetItem(entry.Key,
                    _allocations.EquippedSupplies.GetValueOrDefault(entry.Key) + entry.Value) };
        }

        private HuntingCycle RemainingHuntingEquipment(HuntingCycle hunt) =>
            hunt.FiniteEquipment is { } finite && finite.Supplies.Any(supply =>
                _allocations.EquippedSupplies.GetValueOrDefault(supply.ItemId) > 0) ? hunt with { FiniteEquipment = finite with
            {
                Supplies = finite.Supplies.Select(supply => supply with
                { Equipped = Math.Max(0, supply.Equipped - _allocations.EquippedSupplies.GetValueOrDefault(supply.ItemId)) }).ToArray()
            } } : hunt;

        private GatheringActivitySnapshot AvailableGatheringEquipment(GatheringActivitySnapshot activity)
        {
            if (activity.Cycle is HuntingCycle { FiniteEquipment: not null } hunting)
                return activity with { Cycle = RemainingHuntingEquipment(hunting) };
            if (activity.Cycle is FishingCycle { Potion: { } potion } fishing)
                return activity with { Cycle = fishing with { Potion = potion with
                    { Equipped = Math.Max(0, potion.Equipped - _allocations.EquippedSupplies.GetValueOrDefault(potion.ItemId)) } } };
            if (activity.Cycle is WoodcuttingCycle { FiniteSupplies: not null })
                return WoodcuttingTimeline.WithRemaining(activity, _allocations.EquippedSupplies);
            if (activity.Cycle is MiningCycle { FiniteSupplies: not null })
            {
                var remaining = WithRemainingDoses(activity, _allocations.EquippedSupplies);
                if (remaining.Cycle is MiningCycle { FiniteSupplies: not null, SightingsLogs: { } logs } finite &&
                    _allocations.EquippedSupplies.GetValueOrDefault(logs.ItemId) > 0)
                    remaining = remaining with { Cycle = finite with { SightingsLogs = logs with
                        { Equipped = Math.Max(0, logs.Equipped - _allocations.EquippedSupplies.GetValueOrDefault(logs.ItemId)) } } };
                return remaining;
            }
            if (activity.Cycle is not MiningCycle { Consumable: { } effect } rock)
                return activity;
            var left = Math.Max(0, effect.Equipped - _allocations.EquippedSupplies.GetValueOrDefault(effect.ItemId));
            if (left == effect.Equipped)
                return activity;
            if (left != 0 || effect.Depleted is null)
            {
                var hits = left == 0 || effect.MaximumSpendPerHit == 0 ? 0 : 1 + (left - 1) / effect.MaximumSpendPerHit;
                return activity with { Cycle = rock with { Consumable = effect with { Equipped = left, GuaranteedHits = hits } } };
            }
            var tail = effect.Depleted;
            return activity with
            {
                RawHitInterval = tail.Interval, RawDoubling = tail.Doubling,
                EffectiveYield = tail.Quantity, DoublableYield = tail.Quantity,
                Cycle = tail.Cycle with
                {
                    RewardItemId = rock.RewardItemId, SightingsLogs = rock.SightingsLogs
                }
            };
        }

        private bool HasFixedGatheringLot(GatheringActivitySnapshot source)
        {
            if (source.RawDoubling is not (0 or 1) || (UsesConfidence || conservative) && source.RawDoubling != 0)
                return false;
            return source.Cycle switch
            {
                WoodcuttingCycle { Rewards: null, FiniteSupplies: null } => true,
                WoodcuttingCycle { Rewards: { HasCompleteRewardTable: true } rewards, FiniteSupplies: null } =>
                    rewards.Entries.Where(row => row.ItemId == source.ItemId).All(row => row.Chance == 0 ||
                        row.Chance == 1 && row.Cadence != GatheringRewardCadence.OnHit),
                MiningCycle { RawExtraProductChance: 0 or 1, RawShatterChance: 0 or 1, RewardItemId: null, Consumable: null, FiniteSupplies: null } rock =>
                    !(UsesConfidence || conservative) || rock is { RawExtraProductChance: 0, RawShatterChance: 0 },
                _ => false
            };
        }

        private Resolution Expand(Material material, decimal required, decimal? inventoryUsed, decimal surplusUsed,
            decimal shortage, Recipe recipe, EffectiveArtisanRecipeStats stats, ProductionEstimate estimate,
            ProductionTargetUnit unit, bool usesBase, bool tracksOutput, ProductionTarget? source, double confidenceRisk,
            IReadOnlyList<CookingSupply>? pilotSupplies = null, bool prepaidFiremaking = false,
            IReadOnlyList<CookingSupply>? prepaidArtisan = null)
        {
            if (_preparationPotionSplit is { PreparationItem: { } first, SecondPreparationItem: not null } allocation &&
                first == material.Id && stats.SmithingSupply is { } potion && potion.Id == allocation.Potion.Id)
            {
                var opening = _allocations.EquippedSupplies.GetValueOrDefault(potion.Id, potion.Quantity);
                // The first dependency can be fulfilled by several resolver fragments.
                // Apply one cap across the whole preparation checkpoint.
                var used = Math.Max(0, _preparationPotionOpening - opening);
                var allowed = Math.Max(0, allocation.FirstPreparationLimit - used);
                var hidden = Math.Max(0, opening - allowed);
                if (hidden > 0)
                {
                    _allocations = _allocations with { EquippedSupplies = _allocations.EquippedSupplies.SetItem(potion.Id, opening - hidden) };
                    try
                    {
                        return ExpandRecipe(material, required, inventoryUsed, surplusUsed, shortage, recipe, stats,
                            estimate, unit, usesBase, tracksOutput, source, confidenceRisk, pilotSupplies, prepaidFiremaking, prepaidArtisan);
                    }
                    finally
                    {
                        var remaining = _allocations.EquippedSupplies.GetValueOrDefault(potion.Id, opening - hidden);
                        _allocations = _allocations with { EquippedSupplies = _allocations.EquippedSupplies.SetItem(potion.Id, remaining + hidden) };
                    }
                }
            }
            return ExpandRecipe(material, required, inventoryUsed, surplusUsed, shortage, recipe, stats,
                estimate, unit, usesBase, tracksOutput, source, confidenceRisk, pilotSupplies, prepaidFiremaking, prepaidArtisan);
        }

        private Resolution ExpandRecipe(Material material, decimal required, decimal? inventoryUsed, decimal surplusUsed,
            decimal shortage, Recipe recipe, EffectiveArtisanRecipeStats stats, ProductionEstimate estimate,
            ProductionTargetUnit unit, bool usesBase, bool tracksOutput, ProductionTarget? source, double confidenceRisk,
            IReadOnlyList<CookingSupply>? pilotSupplies, bool prepaidFiremaking, IReadOnlyList<CookingSupply>? prepaidArtisan)
        {
            var assistedStats = stats;
            if (stats.FiremakingSupply is not null)
            {
                stats = FiremakingBudgetStats(stats);
                estimate = SingleRecipeCalculator.Estimate(material.Id, shortage,
                    new EffectiveArtisanRecipeSnapshot("", recipe.Id, false, false, stats),
                    null, conservative, unit: unit, noPreservation: request.UsesFullInputCosts);
            }
            var smithingSupply = stats.SmithingSupply;
            var deferPotion = _preparationPotionSplit is { PreparationItem: { } item } split && item != material.Id &&
                split.SecondPreparationItem != material.Id && smithingSupply?.Id == split.Potion.Id;
            var runeSupply = stats.RuneSupply;
            var herbloreSupply = stats.HerbloreSupply;
            var catalyst = stats.HerbloreCatalyst;
            if (herbloreSupply is not null || catalyst is not null)
            {
                stats = WithoutHerbloreSupply(stats);
                estimate = SingleRecipeCalculator.Estimate(material.Id, shortage,
                    new EffectiveArtisanRecipeSnapshot(recipe.Wrapper?.EntityId ?? "", recipe.Id, false, false, stats),
                    null, conservative, unit: unit, noPreservation: request.UsesFullInputCosts);
            }
            if (smithingSupply is not null)
                stats = WithoutSmithingSupply(stats, smithingSupply);
            if (deferPotion)
            {
                assistedStats = WithoutSmithingSupply(assistedStats, smithingSupply!);
                smithingSupply = null;
            }
            stats = WithoutScarstone(stats);
            stats = WithoutRuneSupplies(stats);
            var confidenceFallback = false;
            var cookingSuccesses = !conservative && !usesBase && !recipe.IsLocked &&
                stats.Cooking?.RawSuccessChance is > 0 and <= 1 and var success && estimate.ExpectedCrafts is > 0 and var attempts
                ? (double)attempts * success : (double?)null;
            string? cookingMaterialConfidenceNote = null;
            if (UsesConfidence)
            {
                // Spend half here and divide the rest across inputs. Unused shares are
                // never reassigned, so stock coverage cannot relax another recipe's budget.
                var budgetStats = request.ExcludesDoubling ? stats with { RawDoubling = 0 } : stats;
                var budgetBasis = request.ExcludesDoubling ? SingleRecipeCalculator.Estimate(material.Id, shortage,
                    new EffectiveArtisanRecipeSnapshot(recipe.Wrapper?.EntityId ?? "", recipe.Id, false, false, budgetStats),
                    null, false, recipe.Definition?.PassiveAcquisitionSource is not null, unit, true, source?.SacrificialAnvil,
                    baseRecipeSteps: recipe.Definition?.ProductionSteps) : estimate;
                ProductionEstimate? budget = null;
                if (!usesBase && !recipe.IsLocked)
                {
                    var key = new LevelProductionBudgetKey(recipe, _smithingConfiguration, material.Id, shortage, confidenceRisk, unit);
                    if (source is not null || pilotSupplies is not null || _levelProductionBudgets is null || !_levelProductionBudgets.TryGetValue(key, out budget))
                    {
                        var sacrificed = source?.SacrificialAnvil is not null;
                        var budgetUnit = sacrificed ? ProductionTargetUnit.CompletedCrafts : unit;
                        if (unit == ProductionTargetUnit.AggregateProductItems && stats.Products is { Count: > 1 } products)
                        {
                            // Count at most the smallest lot when any product drops. This
                            // lower bound preserves confidence without crediting pack surplus.
                            var chance = 1 - products.Aggregate(1d, (miss, product) => miss * (1 - product.RawChance));
                            budgetStats = budgetStats with
                            {
                                Products = [new(material.Id, products.Min(product => product.Quantity), chance)],
                                RawDoubling = 0
                            };
                            budgetUnit = ProductionTargetUnit.Items;
                        }
                        budget = ProductionConfidenceBudget.Calculate(material.Id,
                            sacrificed ? budgetBasis.CraftsRequired.GetValueOrDefault() : shortage,
                            budgetStats, budgetBasis, budgetUnit,
                            confidenceRisk / 2, source is not null || pilotSupplies is not null, recipe.Definition?.PassiveAcquisitionSource is not null,
                            recipe.Id, request.UsesFullInputCosts, _levelQuantiles, cancellationToken,
                            pilotSupplies ?? (source is not null ? _cookingProductionSupplies : null), OptionalCookingWork,
                            _trapFundingDependencies is not null && OptionalCookingWork is null ? _trapJointBudgets ??= new() : null);
                        if (budget is null && source is not null && _cookingProductionSupplies is { Count: > 0 } &&
                            budgetStats.Cooking is { RawPreservationOnFailure: >= 0 and <= 1 and var fail } cooking &&
                            budgetStats.RawPreservation is >= 0 and <= 1 and var successPreservation)
                        {
                            // Keep the ordinary output floor and bound spend with the worse
                            // conditional rate when the phase calculation exceeds its limits.
                            var floor = Math.Min(fail, successPreservation);
                            budget = ProductionConfidenceBudget.Calculate(material.Id, shortage,
                                budgetStats with { RawPreservation = floor, Cooking = cooking with { RawPreservationOnFailure = floor } },
                                budgetBasis, budgetUnit, confidenceRisk / 2, true,
                                recipe.Definition?.PassiveAcquisitionSource is not null, recipe.Id,
                                request.UsesFullInputCosts, _levelQuantiles, cancellationToken);
                            confidenceFallback = true;
                            if (budget is null)
                                budget = ProductionConfidenceBudget.Calculate(material.Id, shortage, budgetStats, budgetBasis,
                                    budgetUnit, confidenceRisk / 2, true, recipe.Definition?.PassiveAcquisitionSource is not null,
                                    recipe.Id, noPreservation: true, cancellationToken: cancellationToken);
                            cookingMaterialConfidenceNote = budget is null
                                ? "The selected material confidence could not be verified for finite consumable coverage."
                                : "The material budget uses a conservative bound for finite consumable coverage.";
                        }
                        if ((sacrificed || unit == ProductionTargetUnit.AggregateProductItems) && budget is not null)
                            budget = budget with { Outputs = sacrificed ? [] : estimate.Outputs };
                        if (source is null && pilotSupplies is null && _levelProductionBudgets is { } cache)
                        {
                            var order = _levelProductionBudgetOrder!;
                            if (cache.Count == LevelProductionBudgetLimit)
                                cache.Remove(order.Dequeue());
                            cache.Add(key, budget);
                            order.Enqueue(key);
                        }
                    }
                }
                if (budget is not null)
                    estimate = recipe.Definition?.IsFiremakingEventAcquisition == true ||
                        source is not null && request.ExcludesDoubling ||
                        !bankedOnly && _smithingPreparation?.ContainsKey(recipe.Id) == true ||
                        _procurementCreditSkill == "MelvorBase:Cooking" && cookingSuccesses is not null ||
                        _procurementCreditSkill is ("MelvorBase:Crafting" or "MelvorBase:Beastcrafting" or "MelvorBase:Fletching" or "MelvorBase:Runecrafting" or "MelvorBase:Herblore" or "MelvorBase:Firemaking") &&
                        recipe.Wrapper?.EntityId == _procurementCreditSkill
                        ? estimate with { Materials = budget.Materials, Outputs = budget.Outputs } : budget;
                else
                {
                    confidenceFallback = true;
                    if (request.ExcludesDoubling)
                        estimate = source is not null
                            ? estimate with { Materials = budgetBasis.Materials, Outputs = budgetBasis.Outputs }
                            : budgetBasis;
                }
            }
            var ordinaryMaterials = estimate.Materials;
            var craftingOpening = _allocations;
            var burnPotion = FiremakingPreservationSupply(assistedStats);
            var burnQuantity = burnPotion is null ? 0 : FiremakingRemaining(craftingOpening, burnPotion);
            if (!conservative && !request.UsesFullInputCosts && !confidenceFallback &&
                unit == ProductionTargetUnit.CompletedCrafts && burnPotion is not null &&
                estimate.CraftsRequired is > 0 and var burns &&
                FiremakingPreservationMaterials(assistedStats, burnPotion, burnQuantity, burns, ordinaryMaterials,
                    UsesConfidence ? confidenceRisk / 2 : null) is { } burnMaterials)
                estimate = estimate with { Materials = burnMaterials };
            var craftingQuantity = 0L;
            if (!conservative && !request.UsesFullInputCosts && !confidenceFallback &&
                smithingSupply is { UsesFiniteIngredientPreservation: true } craftingPotion && estimate.CraftsRequired is > 0 and var count)
            {
                craftingQuantity = prepaidArtisan is null
                    ? _allocations.EquippedSupplies.GetValueOrDefault(craftingPotion.Id, craftingPotion.Quantity) : craftingPotion.Quantity;
                var budgetCrafts = (long)(estimate.ConfidenceAttempts ?? (int)Math.Min(int.MaxValue, count));
                if (unit is not (ProductionTargetUnit.CompletedCrafts or ProductionTargetUnit.CreditedSteps))
                {
                    // Use a deterministic output upper bound when preservation and output
                    // confidence would otherwise share the same risk allowance.
                    budgetCrafts = stats.Products?.Where(product => product.ItemId == material.Id && product.RawChance > 0)
                        .ToArray() is [{ RawChance: 1, Quantity: > 0 and var lot }] &&
                        decimal.Ceiling(shortage / lot) is > 0 and <= int.MaxValue and var lots
                        ? Math.Max(budgetCrafts, (long)lots) : 0;
                }
                if (CraftingPreservationMaterials(stats, craftingPotion, craftingQuantity, budgetCrafts,
                    ordinaryMaterials, UsesConfidence ? confidenceRisk / 2 : null) is { } improved)
                    estimate = estimate with { Materials = improved };
            }
            var catalystQuantity = catalyst is null ? 0 : prepaidArtisan is null
                ? _allocations.EquippedSupplies.GetValueOrDefault(catalyst.Id, catalyst.Quantity) : catalyst.Quantity;
            if (!conservative && !request.UsesFullInputCosts && !confidenceFallback &&
                catalyst is { IngredientPreservationBonus: > 0 } && estimate.CraftsRequired is > 0 and var brewTicks)
            {
                var budgetTicks = unit == ProductionTargetUnit.CompletedCrafts ? brewTicks :
                    (long)Math.Min(int.MaxValue, decimal.Ceiling(shortage / Math.Max(1, stats.Products?.FirstOrDefault()?.Quantity ?? 1)));
                if (CatalystPreservationMaterials(stats, catalyst, catalystQuantity, budgetTicks, ordinaryMaterials,
                    UsesConfidence ? confidenceRisk / 2 : null) is { } improved)
                    estimate = estimate with { Materials = improved };
            }
            var ordinaryEstimate = estimate;
            var coveredReward = source is null && !confidenceFallback
                ? FiniteArtisanReward(recipe, material.Id, shortage, stats, assistedStats, unit, confidenceRisk,
                    usesBase, prepaidArtisan is not null) ??
                    OtherFiniteArtisanReward(recipe, material.Id, shortage, stats, assistedStats, estimate, unit, confidenceRisk,
                        usesBase, prepaidArtisan is not null || prepaidFiremaking)
                : null;
            if (coveredReward is { Estimate.Materials: { } coveredCosts } && ordinaryEstimate.Materials is { } currentCosts &&
                coveredCosts.All(cost => currentCosts.Any(current => current.Kind == cost.Kind && current.Id == cost.Id &&
                    cost.RequiredQuantity <= current.RequiredQuantity)))
                estimate = coveredReward.Estimate;
            else
                coveredReward = null;

            Resolution BankFailure() => new(new ProductionChainNode(material.Kind, material.Id, required, inventoryUsed,
                surplusUsed, shortage, shortage, recipe.Id, null, null, null, null, null, [], []), false);
            if (BankOnly)
            {
                if (usesBase || confidenceFallback || estimate.Materials is not { } bankCosts ||
                    _bankFundedPrefix && (!bankCosts.Any(cost => cost.RequiredQuantity > 0) ||
                        !UsesConfidence && !HasFixedRecipeOutput(stats, unit, material.Id, material.Id)))
                    return BankFailure();
                if (DirectLevelAffordability(_allocations, bankCosts) == false)
                    return BankFailure();
            }
            var gaps = estimate.DataGaps.ToList();
            Resolution[]? ingredients;
            if (tracksOutput)
                _activeItems.Add(material.Id);
            try
            {
                // A recursive ingredient may itself spend the equipped potion. Reprice
                // from the opening allocation if the provisional preservation allowance
                // no longer has its guaranteed coverage.
                for (var pass = 0; ; pass++)
                {
                    if (estimate.Materials is { } costs)
                    {
                        ingredients = new Resolution[costs.Count];
                        for (var index = 0; index < costs.Count; index++)
                        {
                            var cost = costs[index];
                            var resolved = Resolve(new Material(cost.Kind, cost.Id), cost.RequiredQuantity,
                                confidenceRisk: confidenceRisk / (2 * costs.Count));
                            ingredients[index] = resolved;
                            if (BankOnly && (!resolved.IsResolved || resolved.Node.TotalDuration is null || HasBudgetGap(resolved.Node)))
                            {
                                return BankFailure();
                            }
                        }
                    }
                    else
                        ingredients = null;
                    if (pass == 0 && coveredReward is not null && prepaidArtisan is null && !prepaidFiremaking &&
                        !coveredReward.HasCoverage(_allocations))
                    {
                        _allocations = craftingOpening;
                        coveredReward = null;
                        estimate = ordinaryEstimate with { Materials = ordinaryMaterials };
                        continue;
                    }
                    if (pass != 0 || coveredReward is not null || ReferenceEquals(estimate.Materials, ordinaryMaterials) ||
                        !(burnPotion is not null && FiremakingRemaining(_allocations, burnPotion) < burnQuantity ||
                          prepaidArtisan is null && smithingSupply is { UsesFiniteIngredientPreservation: true } finitePotion &&
                            _allocations.EquippedSupplies.GetValueOrDefault(finitePotion.Id, finitePotion.Quantity) < craftingQuantity ||
                          prepaidArtisan is null && catalyst is { IngredientPreservationBonus: > 0 } &&
                            _allocations.EquippedSupplies.GetValueOrDefault(catalyst.Id, catalyst.Quantity) < catalystQuantity))
                        break;
                    _allocations = craftingOpening;
                    estimate = estimate with { Materials = ordinaryMaterials };
                }
            }
            finally
            {
                if (tracksOutput)
                    _activeItems.Remove(material.Id);
            }

            var canProject = stats.ItemCosts is not null && stats.CurrencyCosts is not null &&
                ingredients is not null && ingredients.All(ingredient => ingredient.CanProject);
            string? smithingTiming = null;
            double? smithingXp = null;
            HerbloreConsumablePhase? brewingSupply = null;
            var carver = assistedStats.SmithingScarstone is { SupplyId:
                "MelvorBase:ElkAntlerCarver" or "MelvorBase:CaribouAntlerCarver" } cutter ? cutter : null;
            var openingEquipped = _allocations.EquippedSupplies;
            if (prepaidArtisan is not null)
                _allocations = _allocations with { EquippedSupplies = openingEquipped.RemoveRange(prepaidArtisan.Select(supply => supply.Id)) };
            if (coveredReward is null && canProject && !conservative && (smithingSupply?.OrdinaryProduct is not null || carver is not null))
                estimate = ApplyFletchingOutput(estimate, assistedStats, stats, smithingSupply, carver,
                    material.Id, shortage, unit);
            if (canProject && !conservative && assistedStats.SmithingScarstone is not null)
                estimate = ApplySmithingScarstone(estimate, assistedStats, stats, smithingSupply, material.Id, shortage,
                    carver is null && coveredReward is null ? unit : ProductionTargetUnit.CompletedCrafts,
                    source is not null || (assistedStats.SmithingScarstone.SupplyId != SmithingScarstoneSupply.ItemId &&
                        !bankedOnly && _smithingPreparation?.ContainsKey(recipe.Id) == true),
                    source?.SacrificialAnvil is not null, out smithingTiming, out smithingXp);
            else if (canProject && !conservative && smithingSupply is not null)
                estimate = ApplySmithingPotion(estimate, assistedStats, stats, smithingSupply, material.Id, shortage,
                    coveredReward is null ? unit : ProductionTargetUnit.CompletedCrafts,
                    source is not null, source?.SacrificialAnvil is not null, out smithingTiming);
            if (canProject && !conservative && (assistedStats.RuneToolSupply is not null ||
                runeSupply is not null && assistedStats.Products is { Count: > 1 }))
                estimate = ApplyRuneTool(estimate, assistedStats, stats, runeSupply, assistedStats.RuneToolSupply, material.Id, shortage,
                    coveredReward is null ? unit : ProductionTargetUnit.CompletedCrafts);
            else if (canProject && !conservative && runeSupply is not null)
                estimate = ApplyRuneSupply(estimate, assistedStats, runeSupply, material.Id, shortage,
                    coveredReward is null ? unit : ProductionTargetUnit.CompletedCrafts, out smithingTiming);
            if (!conservative && !recipe.IsLocked && (herbloreSupply is not null || catalyst is not null) &&
                estimate.ExpectedCrafts is > 0 and var ordinaryTicks)
            {
                var phase = HerblorePhase(assistedStats, ordinaryTicks, shortage, coveredReward is not null || unit == ProductionTargetUnit.CompletedCrafts);
                if (phase.Duration is { } duration)
                {
                    brewingSupply = phase.Phase;
                    if (herbloreSupply is not null)
                        SpendHerbloreSupply(herbloreSupply, phase.Phase.EstimatedChargesUsed);
                    var ticks = (long)decimal.Ceiling(phase.Ticks);
                    estimate = estimate with { ExpectedCrafts = phase.Ticks, CraftsRequired = ticks, ProductionDuration = duration,
                        Brewing = SingleRecipeCalculator.ReadBrewingEstimate(assistedStats.Herblore!, recipe.Id, ticks, []) };
                }
            }
            if (!conservative && !recipe.IsLocked && assistedStats.FiremakingSupply is not null &&
                (canProject || source is not null) &&
                ForecastFiremaking(assistedStats, material.Id, coveredReward is null ? shortage : estimate.ExpectedCrafts!.Value,
                    coveredReward is not null || unit == ProductionTargetUnit.CompletedCrafts) is { } fire)
            {
                if (canProject && !prepaidFiremaking)
                    _allocations = fire.Ledger;
                estimate = estimate with { CraftsRequired = (long)decimal.Ceiling(fire.Actions), ExpectedCrafts = fire.Actions,
                    ProductionDuration = fire.Duration, Outputs = coveredReward is null ? fire.Outputs : estimate.Outputs };
            }
            if (prepaidArtisan is not null)
                _allocations = _allocations with { EquippedSupplies = openingEquipped };
            else if (canProject && !prepaidFiremaking && coveredReward is { } guaranteed)
            {
                // Later dependencies cannot spend charges backing this branch's input budget.
                // The potion's extra required charge stays available after the last reward.
                if (guaranteed.Potion is { ConsumesOnRecipe: true, Preservation: < 1 } heldPotion)
                    Reserve(heldPotion.Id, heldPotion.Quantity, guaranteed.PotionSteps - 1);
                if (guaranteed.Tool is { EffectivePreservation: < 1 } heldTool)
                    Reserve(heldTool.SupplyId, heldTool.Quantity, guaranteed.ToolCrafts);

                foreach (var claim in guaranteed.Claims ?? [])
                {
                    var debit = claim.Charges - claim.Guard;
                    if (debit <= 0)
                        continue;
                    if (claim.CountsSpent)
                        _allocations = _allocations with { EquippedSupplies = _allocations.EquippedSupplies.SetItem(claim.Id,
                            Math.Max(openingEquipped.GetValueOrDefault(claim.Id) + debit,
                                _allocations.EquippedSupplies.GetValueOrDefault(claim.Id))) };
                    else
                        Reserve(claim.Id, claim.Quantity, debit);
                }

                void Reserve(string id, long equipped, long spent)
                {
                    var opening = openingEquipped.GetValueOrDefault(id, equipped);
                    _allocations = _allocations with { EquippedSupplies = _allocations.EquippedSupplies.SetItem(id,
                        Math.Min(opening - spent, _allocations.EquippedSupplies.GetValueOrDefault(id, opening))) };
                }
            }
            var preparation = ingredients is null || stats.ItemCosts is null || stats.CurrencyCosts is null
                ? null
                : SumDurations(ingredients.Select(ingredient => ingredient.Node.TotalDuration), material.Id, gaps);
            var total = SumDurations([preparation, estimate.ProductionDuration], material.Id, gaps);
            var node = SchedulePreparation(new ProductionChainNode(material.Kind, material.Id, required, inventoryUsed, surplusUsed,
                shortage, canProject ? 0 : shortage, recipe.Id, estimate.CraftsRequired, estimate.Outputs,
                estimate.ProductionDuration, preparation, total,
                ingredients is null ? null : Array.AsReadOnly(ingredients.Select(ingredient => ingredient.Node).ToArray()),
                gaps.AsReadOnly())
            {
                PassiveAcquisitionSource = recipe.Definition?.PassiveAcquisitionSource,
                ExpectedCrafts = estimate.ExpectedCrafts,
                Brewing = estimate.Brewing,
                BrewingSupply = brewingSupply,
                SmithingPotionTiming = smithingTiming is null ? stats.ConsumableTimingLimitation :
                    stats.ConsumableTimingLimitation is null ? smithingTiming : smithingTiming + " " + stats.ConsumableTimingLimitation,
                SmithingPreparationXp = _procurementCreditSkill == "MelvorBase:Firemaking" && !recipe.IsLocked && !usesBase &&
                    assistedStats.FiremakingXp is { } firemakingXp && estimate.ExpectedCrafts is { } burnsForXp
                        ? firemakingXp * (double)burnsForXp : smithingXp,
                CookingExpectedSuccesses = cookingSuccesses,
                HasPreservableCosts = SingleRecipeCalculator.PreservationAffectsCosts(stats),
                HasConfidenceFallback = confidenceFallback,
                HasProductionConfidenceFallback = confidenceFallback,
                CookingMaterialConfidenceNote = cookingMaterialConfidenceNote,
                IsLocked = recipe.IsLocked,
                UsesBaseStats = usesBase,
                Prerequisites = recipe.Prerequisites()
            });
            if (request.FarmingHerbs is not null && node.PreparationWork is null)
                node = node with { PreparationWork = WorkFor(node) };
            if (_smithingConfiguration is null && prepaidArtisan is null && !prepaidFiremaking && canProject && !conservative)
            {
                var equipped = EquippedArtisanRows(assistedStats, openingEquipped).ToArray();
                if (equipped.Length != 0)
                    node = node with { Ingredients = [.. node.Ingredients!, .. equipped] };
            }
            if (canProject && !confidenceFallback && herbloreSupply is null)
            {
                bool? supportedInputs = null;
                foreach (var (cost, ingredient) in estimate.Materials!.Zip(ingredients!))
                    if (cost.ConsumedQuantity == 0 && cost.RequiredQuantity > 0 && CanCredit())
                        ReturnUnconsumedStock(cost, ingredient.Node, gaps);

                // Inputs and external shortages are accounted for before promising any output to later branches.
                foreach (var output in unit == ProductionTargetUnit.AggregateProductItems || assistedStats.FiremakingSupply is not null ||
                             recipe.Definition?.IsFiremakingEventAcquisition == true
                             ? [] : estimate.Outputs ?? [])
                {
                    var excess = output.Quantity - (unit is ProductionTargetUnit.Items or ProductionTargetUnit.SingleProductItems &&
                        output.ItemId == material.Id ? shortage : 0);
                    if (excess is > 0 && CanCredit())
                    {
                        // These quantities are covered by the producing branch's existing share
                        // of the plan risk. Spending them cannot issue a new risk allowance.
                        var basis = UsesConfidence ? ResourceCredit.ConfidenceBudget
                            : HasFixedRecipeOutput(stats, unit, material.Id, output.ItemId)
                                ? ResourceCredit.DeterministicBatch : ResourceCredit.StatisticalExpected;
                        CreditSurplus(new Material(ProductionMaterialKind.Item, output.ItemId), excess.Value, basis, gaps,
                            node.PreparationWork);
                    }
                }

                bool CanCredit() => supportedInputs ??= ingredients!.All(ingredient =>
                    !HasFundingGap(ingredient.Node) && (!UsesConfidence || !HasBudgetGap(ingredient.Node)));
            }

            if (tracksOutput && (request.Target.SourceSkillId == "MelvorBase:Herblore" ||
                _procurementCreditSkill == "MelvorBase:Herblore") && stats.Herblore is not null &&
                !recipe.IsLocked && !usesBase && !confidenceFallback && canProject &&
                stats.Products is [{ RawChance: 1, Quantity: > 0 } produced] &&
                ingredients!.All(ingredient => ingredient.IsResolved && !HasFundingGap(ingredient.Node) && !HasBudgetGap(ingredient.Node)))
            {
                var maximumLot = (assistedStats.Products?.FirstOrDefault()?.Quantity ?? produced.Quantity) *
                    (assistedStats.RawDoubling > 0 ? 2m : 1m);
                var quantity = _procurementCreditSkill == "MelvorBase:Herblore" && estimate.ExpectedCrafts is > 0 and var timedTicks
                    ? timedTicks * produced.Quantity * (1 + (decimal)(stats.RawDoubling ?? 0))
                    : decimal.Ceiling(shortage / maximumLot) * produced.Quantity;
                RecordProduced(produced.ItemId, quantity);
            }

            return new Resolution(node, canProject, ingredients?.Any(ingredient => ingredient.NeedsExternalSupply) == true,
                recipe.IsLocked || ingredients?.Any(ingredient => ingredient.RequiresUnlock) == true);
        }

        private bool HasFixedRecipeOutput(EffectiveArtisanRecipeStats stats, ProductionTargetUnit unit, string target, string output)
        {
            if (stats.Cooking is { RawSuccessChance: not 1 } || !conservative && stats.RawDoubling is not (0 or 1))
                return false;
            var fixedCount = unit is ProductionTargetUnit.CompletedCrafts or ProductionTargetUnit.CreditedSteps;
            return stats.Products?.Where(product => product.ItemId == output || !fixedCount && product.ItemId == target)
                .All(product => product.RawChance is 0 or 1) == true;
        }

        private void ReturnUnconsumedStock(ProductionMaterialEstimate cost, ProductionChainNode ingredient,
            List<ProductionDataGap> gaps)
        {
            // Only a verified zero-consumption outcome returns the reserved start set.
            var material = new Material(cost.Kind, cost.Id);
            var returnedToInventory = ingredient.InventoryUsed.GetValueOrDefault();
            if (returnedToInventory > 0)
            {
                var stock = GetStock(material);
                SetStock(material, stock with
                {
                    Inventory = stock.Inventory + returnedToInventory,
                    ReturnedFromInventory = stock.ReturnedFromInventory + returnedToInventory
                });
            }

            CreditSurplus(material, cost.RequiredQuantity!.Value - returnedToInventory, ResourceCredit.ReturnedInput, gaps);
        }

        private void CreditSurplus(Material material, decimal excess, ResourceCredit basis, List<ProductionDataGap> gaps, FarmingHerbSchedule.Work? work = null)
        {
            if (excess <= 0 || basis == ResourceCredit.StatisticalExpected)
                return;

            var stock = GetStock(material);
            if (excess <= decimal.MaxValue - stock.Surplus)
            {
                SetStock(material, basis switch
                {
                    ResourceCredit.DeterministicBatch => stock with { Deterministic = stock.Deterministic + excess },
                    ResourceCredit.ConfidenceBudget => stock with { Budgeted = stock.Budgeted + excess },
                    _ => stock with { Returned = stock.Returned + excess }
                });
                if (work is not null)
                    RecordSupply(material, work);
            }
            else
                gaps.Add(new(material.Id, "Projected surplus exceeds the supported range."));
        }

        private Stock GetStock(Material material)
        {
            _trapFundingDependencies?.Add(material);
            if (_allocations.Stock.TryGetValue(material, out var stock))
                return stock;

            var inventory = material.Kind == ProductionMaterialKind.Item
                ? excludeBankedItems ? 0L : request.Inventory.GetItemQuantity(material.Id)
                : request.Inventory.GetCurrencyQuantity(material.Id);
            return new Stock(inventory is null ? null : Math.Max(0, inventory.Value));
        }

        private long? AvailableBait(string itemId)
        {
            var stock = GetStock(new Material(ProductionMaterialKind.Item, itemId));
            return stock.Inventory is { } inventory
                ? (long)(Math.Min(long.MaxValue, decimal.Floor(inventory) + Math.Min(long.MaxValue, decimal.Floor(stock.Surplus))))
                : null;
        }

        private void SetStock(Material material, Stock stock)
        {
            _trapFundingDependencies?.Add(material);
            _allocations = _allocations with { Stock = _allocations.Stock.SetItem(material, stock) };
            if (stock.Surplus == 0 && _allocations.SupplyWork is { } supply && supply.ContainsKey(material))
                _allocations = _allocations with { SupplyWork = supply.Remove(material) };
        }

        private static TimeSpan? SumDurations(IEnumerable<TimeSpan?> durations, string itemId, List<ProductionDataGap> gaps)
        {
            long ticks = 0;
            foreach (var duration in durations)
            {
                if (duration is null)
                    return null;
                if (duration.Value.Ticks > long.MaxValue - ticks)
                {
                    gaps.Add(new(itemId, "The total duration exceeds the supported range."));
                    return null;
                }
                ticks += duration.Value.Ticks;
            }
            return TimeSpan.FromTicks(ticks);
        }
    }
}
