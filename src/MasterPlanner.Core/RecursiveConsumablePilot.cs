// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;

namespace MasterPlanner.Core;

public static partial class ProductionChainCalculator
{
    private enum RecursiveSupplyFamily { Mining, Hunting, Cooking, Woodcutting, Fishing, Thieving, Firemaking, Artisan }
    private sealed record RecursiveSupply(RecursiveSupplyFamily Family, string ItemId);

    private static string? FindRecursiveShortage(ProductionChainNode node, Func<string, bool> eligible)
    {
        if (node.ShortageQuantity > 0 && eligible(node.Id))
            return node.Id;
        if (node.Ingredients is not null)
            foreach (var child in node.Ingredients)
                if (FindRecursiveShortage(child, eligible) is { } item)
                    return item;
        return null;
    }

    private sealed partial class Scenario
    {
        private RecursiveSupply? _recursivePilot;

        private bool CanOptimizeRecursiveSupply(RecursiveSupplyFamily family, Material material) =>
            !_fundingPilot && _recursivePilot is { } scope && scope.Family == family && scope.ItemId == material.Id;

        private bool HasRecursiveGatheringProfile(string item, RecursiveSupplyFamily family) =>
            request.GatheringSources?[item].Any(source => source is { IsAvailable: true, IsHidden: false, IsIncidental: false } &&
                (family == RecursiveSupplyFamily.Mining
                    ? source.Cycle is MiningCycle { Optimization.Options.Count: > 0 }
                    : source.Cycle is HuntingCycle { Optimization.Options.Count: > 0 })) == true;
        private bool _fundingPilot;
        private int _pilotParents;
        internal PilotFundingCache? _pilotFundingCache;

        internal LevelEvaluation? FundThievingPilot(CookingSupply[] setup, CookingSupply[] equipped, bool level, LevelEvaluation baseline)
        {
            if (_pilotParents >= 3 || baseline.Preparation is not { Ticks: > 0 } ||
                baseline.Costs.Select(row => FindRecursiveShortage(row, item =>
                    setup.Any(supply => supply.Id == item) &&
                    request.Recipes?.Any(recipe => recipe.Stats is { Cooking.Optimization.Options.Count: > 0 } stats &&
                        stats.Products?.Any(product => product.ItemId == item) == true) == true))
                    .FirstOrDefault(item => item is not null) is not { } product)
                return null;
            _pilotParents++;
            var retained = _allocations;
            _recursivePilot = new(RecursiveSupplyFamily.Cooking, product);
            try { return CookingProcurement(Allocations.Empty, setup, equipped, .025,
                creditSkill: level ? "MelvorBase:Thieving" : null); }
            finally
            {
                _recursivePilot = null;
                _allocations = retained;
            }
        }

        internal LevelEvaluation? FundRabbitFurPilot(CookingSupply[] setup, CookingSupply[] equipped,
            double risk, string target, LevelEvaluation ordinary)
        {
            if (request.Target.SourceSkillId != "MelvorBase:Cooking" ||
                ordinary.Costs.Where(row => row.Id == CookingMitts)
                    .Select(row => FindRecursiveShortage(row, item => HasRecursiveGatheringProfile(item, RecursiveSupplyFamily.Hunting)))
                    .FirstOrDefault(item => item is not null) is not { } product)
                return null;
            var retained = _allocations;
            _recursivePilot = new(RecursiveSupplyFamily.Hunting, product);
            _pilotFundingCache ??= new();
            try { return CookingProcurement(Allocations.Empty, setup, equipped, risk, [target]); }
            finally
            {
                _recursivePilot = null;
                _allocations = retained;
            }
        }

        private IEnumerable<(GatheringActivitySnapshot Activity, LevelEvaluation Funding)> RabbitHuntingCandidates(
            GatheringActivitySnapshot source, Material material, Allocations opening, decimal shortage, double risk)
        {
            if (!CanOptimizeRecursiveSupply(RecursiveSupplyFamily.Hunting, material) ||
                !_activeItems.Contains(CookingMitts) || !source.IsAvailable || source.IsHidden || source.IsIncidental ||
                source.Cycle is not HuntingCycle { Optimization: { } basis })
                yield break;

            _allocations = opening;
            var options = PilotEquipped(basis.Options.Select(option =>
            {
                var effect = HuntingEffect(option.ItemId);
                return new CookingSupply(option.ItemId, (int)Math.Clamp(option.Equipped, 0, int.MaxValue),
                    effect.Quantity + 3 * effect.Chance + effect.Reattempt + effect.Doubling + effect.Rare / 4, option.Preservation);
            }), opening);
            // Keep the captured trap and bait for each response; the gathering resolver ranks trap variants.
            var horizon = (int)Math.Clamp(shortage * 3, 1, 1000);
            var owned = options.Select(option => option with { Equipped = (int)Math.Clamp(
                option.Equipped + (decimal)GetStock(new(ProductionMaterialKind.Item, option.Id)).Inventory.GetValueOrDefault(),
                0, horizon) }).Where(option => option.Equipped > 0).OrderByDescending(option => option.Proficiency).ToArray();
            var combination = owned.DistinctBy(option => HuntingSlot(option.Id)).ToArray();
            var candidates = owned.Select(option => new[] { option }).Take(4)
                .Concat(combination.Length > 1 ? [combination] : Enumerable.Empty<CookingSupply[]>())
                .Concat(options.OrderByDescending(option => option.Proficiency).Take(4)
                    .Select(option => new[] { option with { Equipped = Math.Min(horizon, 100) } }));
            foreach (var setup in candidates.DistinctBy(row => string.Join("|", row.Select(option => option.Id + ":" + option.Equipped))))
            {
                _allocations = opening;
                if (!CanProcureCooking(setup, options, out _)) continue;
                var funding = FundPilot(material, opening, setup, options, risk / 2);
                if (funding.Partial || funding.Preparation is null || funding.Costs.Any(HasFundingGap) ||
                    ConfiguredHunting(source, setup) is not { } configured)
                    continue;
                yield return (configured, funding with
                {
                    Costs = CookingSupplyRows(setup, options, funding.Costs, request.Inventory).ToArray()
                });
            }
        }

        internal ProductionChainNode CompareGatheringParent(ProductionTarget target, ProductionChainNode incumbent,
            Func<ProductionChainNode?>? forecast = null)
        {
            if (incumbent.TotalDuration is null || incumbent.Ingredients is null)
                return incumbent;

            var best = incumbent;
            var opening = _allocations;
            foreach (var family in new[] { RecursiveSupplyFamily.Woodcutting, RecursiveSupplyFamily.Fishing,
                         RecursiveSupplyFamily.Firemaking, RecursiveSupplyFamily.Thieving, RecursiveSupplyFamily.Cooking, RecursiveSupplyFamily.Artisan })
            {
                var item = incumbent.Ingredients.Select(row => FindRecursiveShortage(row, id =>
                    family == RecursiveSupplyFamily.Firemaking
                        ? catalog.Candidates(id, null)?.Any(recipe => !recipe.IsLocked &&
                            recipe.Wrapper?.Stats?.SmithingOptimization?.Firemaking is { EventItem: null or "MelvorBase:Firefly" }) == true
                        : family is RecursiveSupplyFamily.Cooking or RecursiveSupplyFamily.Artisan
                            ? catalog.Candidates(id, null)?.Any(recipe => !recipe.IsLocked && recipe.Wrapper?.Stats is { } stats &&
                                (family == RecursiveSupplyFamily.Cooking ? stats.Cooking?.Optimization is not null :
                                    stats.SmithingOptimization is { Firemaking: null })) == true
                            : request.GatheringSources?[id].Any(source => RecursiveGatheringFamily(source) == family) == true))
                    .FirstOrDefault(id => id is not null);
                if (item is null)
                    continue;
                _recursivePilot = new(family, item);
                try
                {
                    var candidate = forecast is null
                        ? Resolve(new(ProductionMaterialKind.Item, target.ItemId), target.Quantity, allocateStock: false).Node
                        : forecast();
                    if (candidate is not null && candidate.UnresolvedQuantity == 0 &&
                        candidate.TotalDuration < best.TotalDuration &&
                        !(forecast is null ? HasBudgetGap(candidate) : AddsRecursiveBudgetGap(candidate, best)) &&
                        !HasFundingGap(candidate))
                        best = candidate;
                }
                finally
                {
                    _allocations = opening;
                    _recursivePilot = null;
                }
            }
            return best;
        }

        // A complete Cooking plan can already contain timed dependencies with
        // fallback budgets. Keep those obligations comparable on a recursive retry.
        private static bool AddsRecursiveBudgetGap(ProductionChainNode candidate, ProductionChainNode? incumbent)
        {
            if (candidate.IsLocked || candidate.UnresolvedQuantity != 0 && !candidate.IsGoldFundingShortage)
                return true;
            if (candidate.HasConfidenceFallback && (incumbent is not { HasConfidenceFallback: true } ||
                candidate.RequiredQuantity > incumbent.RequiredQuantity || candidate.ShortageQuantity > incumbent.ShortageQuantity))
                return true;
            return candidate.Ingredients?.Any(child => AddsRecursiveBudgetGap(child, incumbent?.Ingredients?
                .FirstOrDefault(old => old.Kind == child.Kind && old.Id == child.Id && old.RecipeId == child.RecipeId &&
                    old.Gathering?.ActivityId == child.Gathering?.ActivityId &&
                    old.ShopPurchase?.PurchaseId == child.ShopPurchase?.PurchaseId))) == true;
        }

        private static RecursiveSupplyFamily? RecursiveGatheringFamily(GatheringActivitySnapshot source) =>
            source is not { IsAvailable: true, IsHidden: false, UsesBaseStats: false } ? null :
            source.Cycle switch
            {
                WoodcuttingCycle { Optimization.Options.Count: > 0 } => RecursiveSupplyFamily.Woodcutting,
                FishingCycle { Optimization.Options.Count: > 0 } => RecursiveSupplyFamily.Fishing,
                ThievingCycle { Training.Optimization.Options.Length: > 0 } => RecursiveSupplyFamily.Thieving,
                _ => null
            };

        private (GatheringActivitySnapshot Activity, IReadOnlyList<ProductionChainNode> Costs, TimeSpan Prep,
            GatheringCalculator.Estimate Estimate)? PilotGathering(
            Material product, GatheringActivitySnapshot source, decimal shortage, double risk)
        {
            if (RecursiveGatheringFamily(source) is not { } family ||
                !CanOptimizeRecursiveSupply(family, product))
                return null;

            var opening = _allocations;
            var options = PilotEquipped(source.Cycle switch
            {
                WoodcuttingCycle { Optimization: { } wood } => wood.Options.Select(option =>
                    new CookingSupply(option.ItemId, (int)Math.Clamp(option.Equipped, 0, int.MaxValue), WoodcuttingEffect(option.ItemId).Damage, option.Preservation)),
                FishingCycle { Optimization: { } fish } => fish.Options
                    .Where(option => option.IsPotion || ((FishingCycle)source.Cycle).Bait is not { } selected || option.ItemId == selected.ItemId)
                    .Select(option => new CookingSupply(option.ItemId, option.IsPotion ? option.Equipped : 0,
                        option.Doubling - option.MinimumInterval + option.FlatFish, option.Preservation)),
                ThievingCycle { Training: { Optimization: { } thief } training } => thief.Options
                    .Where(option => !training.Supplies.Any(supply => supply.Required && supply.Id == option.Supply.Id))
                    .Select(option => option.Supply),
                _ => []
            }, opening);
            var ordinary = EstimateAcquisition(source, AvailableGatheringEquipment(source), shortage);
            if (ordinary.Duration is not { } fastest || ordinary.Cycles is not > 0)
                return null;
            var limit = (int)Math.Clamp(ordinary.Cycles.GetValueOrDefault(), 1, int.MaxValue);
            (GatheringActivitySnapshot, IReadOnlyList<ProductionChainNode>, TimeSpan, GatheringCalculator.Estimate)? best = null;
            var winningLedger = opening;
            var ranked = options.OrderByDescending(option => option.Proficiency).ToArray();
            var owned = ranked.Select(option => option with { Equipped = (int)Math.Clamp(
                (decimal)option.Equipped + GetStock(new(ProductionMaterialKind.Item, option.Id)).Inventory.GetValueOrDefault(),
                0, limit) }).Where(option => option.Equipped > 0).ToArray();
            string Slot(CookingSupply option) => family switch
            {
                RecursiveSupplyFamily.Thieving => ThievingSlot(option.Id),
                RecursiveSupplyFamily.Fishing => FishingPotionIds.Contains(option.Id) ? "Potion" : "Bait",
                _ => option.Id == WoodcuttingStake ? "Utility" : "Potion"
            };
            var compatible = owned.DistinctBy(Slot).ToArray();
            var setups = owned.Take(3).Select(option => new[] { option })
                .Concat(compatible.Length > 1 ? [compatible] : [])
                .Concat(ranked.Take(2).Select(option => new[] { option with { Equipped = Math.Min(limit, 100) } }))
                .Concat(ranked.Take(2).Select(option => compatible.Where(other => Slot(other) != Slot(option))
                    .Append(option with { Equipped = Math.Min(limit, 100) }).ToArray()));
            var pending = new Queue<CookingSupply[]>(setups.DistinctBy(setup =>
                string.Join("|", setup.Select(option => $"{option.Id}:{option.Equipped}"))));
            var foodRetries = 0;
            while (pending.TryDequeue(out var setup))
            {
                cancellationToken.ThrowIfCancellationRequested();
                _allocations = opening;
                if (!CanProcureCooking(setup, options, out _))
                    continue;
                var funding = FundPilot(product, opening, setup, options, risk / 2);
                if (funding.Partial || funding.Preparation is not { } prep || funding.Costs.Any(HasFundingGap))
                    continue;
                if (source.Cycle is FishingCycle { Bait: { } bait } && !setup.Any(option => option.Id == bait.ItemId))
                    continue;
                var configured = family switch
                {
                    RecursiveSupplyFamily.Woodcutting => ConfiguredWoodcutting(source, setup, Allocations.Empty),
                    RecursiveSupplyFamily.Fishing => ConfiguredFishing(source, setup),
                    _ => ConfigureAcquisitionThieving(source, setup, product.Id, funding.Ledger)
                };
                if (configured is null)
                    continue;
                _allocations = funding.Ledger;
                var estimate = EstimateAcquisition(configured, configured, shortage, fundedFishingBait: family == RecursiveSupplyFamily.Fishing);
                if (estimate.ThievingHealing is { } healing && healing.Shortage is not <= 0)
                {
                    if (foodRetries < 2 && healing.Shortage is > 0 and var missing &&
                        setup.FirstOrDefault(option => option.Id == healing.FoodId && IsThievingModifierFood(option.Id)) is { } food)
                    {
                        var full = (int)Math.Min(int.MaxValue, food.Equipped + decimal.Ceiling(missing));
                        if (full > food.Equipped)
                        {
                            pending.Enqueue(setup.Select(option => option.Id == food.Id
                                ? option with { Equipped = full } : option).ToArray());
                            foodRetries++;
                        }
                    }
                    continue;
                }
                if (estimate.ThievingLethalRisk || estimate.Output < shortage || AddTime(estimate.Duration, prep) is not { } time || time >= fastest)
                    continue;
                fastest = time;
                winningLedger = funding.Ledger;
                best = (configured, CookingSupplyRows(setup, options, funding.Costs, request.Inventory).ToArray(), prep, estimate);
            }
            _allocations = winningLedger;
            return best;
        }

        private GatheringActivitySnapshot? ConfigureAcquisitionThieving(GatheringActivitySnapshot source,
            CookingSupply[] setup, string item, Allocations ledger)
        {
            if (source.Cycle is not ThievingCycle { Training: { } training } cycle ||
                ConfigureThievingRewards(ProductionChainCalculator.Remaining(training, ledger), setup, item) is not { } method)
                return null;
            var without = cycle.TrainingWithoutDoubling is { } baseline
                ? ConfigureThievingRewards(ProductionChainCalculator.Remaining(baseline, ledger), setup, item, doubling: false) : null;
            return source with { Cycle = cycle with { Training = method, TrainingWithoutDoubling = without } };
        }

        private Resolution PilotArtisan(Material material, EffectiveArtisanRecipeStats stats, Allocations opening,
            Resolution incumbent, double risk, Func<EffectiveArtisanRecipeStats, CookingSupply[], Resolution> expand)
        {
            var profile = stats.SmithingOptimization!;
            var options = profile.Potions.Select(potion => new CookingSupply(potion.Id, 0, 0))
                .Concat(profile.Chisels.Select(tool => new CookingSupply(tool.SupplyId, 0, 0)))
                .Concat(profile.Catalysts?.Select(catalyst => new CookingSupply(catalyst.Supply.Id, 0, 0)) ?? [])
                .Concat(profile.RuneTool is { } rune ? [new CookingSupply(rune.Id, 0, 0)] : [])
                .Concat(profile.Scarstone is not null ? [new CookingSupply(SmithingScarstoneSupply.ItemId, 0, 0)] : [])
                .DistinctBy(option => option.Id).ToArray();
            var potionIds = profile.Potions.Select(potion => potion.Id).ToHashSet();
            var horizon = (int)Math.Clamp(incumbent.Node.CraftsRequired.GetValueOrDefault(), 1, 2000);
            var best = incumbent;
            var bestLedger = _allocations;
            _allocations = opening;
            var owned = options.Select(option => option with { Equipped = (int)Math.Clamp(
                GetStock(new(ProductionMaterialKind.Item, option.Id)).Inventory.GetValueOrDefault(), 0, horizon) })
                .Where(option => option.Equipped > 0).ToArray();
            var compatible = owned.DistinctBy(option => potionIds.Contains(option.Id)).ToArray();
            var setups = owned.Take(4).Select(option => new[] { option })
                .Concat(compatible.Length > 1 ? [compatible] : [])
                .Concat(options.Where(option => option.Id != SmithingScarstoneSupply.ItemId)
                    .Take(4).Select(option => new[] { option with { Equipped = Math.Min(horizon, 100) } }));
            foreach (var setup in setups)
            {
                cancellationToken.ThrowIfCancellationRequested();
                _allocations = opening;
                if (!CanProcureCooking(setup, [], out _) ||
                    setup.Any(supply => supply.Id == SmithingScarstoneSupply.ItemId &&
                        GetStock(new(ProductionMaterialKind.Item, supply.Id)).Inventory.GetValueOrDefault() < supply.Equipped))
                    continue;
                var funding = FundPilot(material, opening, setup, [], risk / 2);
                if (funding.Partial || funding.Preparation is not { } prep || funding.Costs.Any(HasFundingGap))
                    continue;
                var potion = setup.FirstOrDefault(option => potionIds.Contains(option.Id));
                var tool = setup.FirstOrDefault(option => !potionIds.Contains(option.Id));
                var configured = WithSmithingConfiguration(stats, new(potion?.Id, potion?.Equipped ?? 0,
                    tool?.Equipped ?? 0, tool?.Id));
                _allocations = funding.Ledger;
                var result = expand(configured, setup);
                var node = result.Node;
                var duration = AddTime(node.TotalDuration, prep);
                if (!result.IsResolved || duration is null || duration >= best.Node.TotalDuration ||
                    HasBudgetGap(node) || HasFundingGap(node))
                    continue;
                best = result with { Node = SchedulePreparation(node with
                {
                    PreparationDuration = AddTime(node.PreparationDuration, prep), TotalDuration = duration,
                    PreparationWork = null,
                    Ingredients = [.. CookingSupplyRows(setup, [], funding.Costs, request.Inventory), .. node.Ingredients ?? []]
                }) };
                bestLedger = _allocations;
            }
            _allocations = bestLedger;
            return best;
        }

        private Resolution PilotFiremaking(Material material, FiremakingOptimizationSnapshot profile,
            EffectiveArtisanRecipeStats stats, Allocations opening, Resolution incumbent, double risk,
            Func<EffectiveArtisanRecipeStats, Resolution> expand)
        {
            var retained = _allocations;
            var best = incumbent;
            var bestLedger = retained;
            var limit = Math.Clamp(incumbent.Node.CraftsRequired.GetValueOrDefault(), 1, int.MaxValue);
            var equipped = PilotEquipped(profile.Options.Select(option => new CookingSupply(option.Charge.ItemId,
                (int)Math.Clamp(option.Charge.Quantity, 0, int.MaxValue), -option.Flat - option.Percent, option.Charge.Preservation)), opening);
            var owned = equipped.Select(option => option with { Equipped = (int)Math.Clamp(
                option.Equipped + GetStockAtOpening(option.Id), 0, limit) }).Where(option => option.Equipped > 0).ToArray();
            string Slot(CookingSupply supply) => supply.Id is FiremakingBlackstone or FiremakingTinderbox ? supply.Id : "Potion";
            var compatible = owned.DistinctBy(Slot).ToArray();
            var setups = owned.Take(3).Select(supply => new[] { supply })
                .Concat(compatible.Length > 1 ? [compatible] : [])
                .Concat(equipped.OrderByDescending(supply => supply.Proficiency).Take(2)
                    .Select(supply => new[] { supply with { Equipped = (int)Math.Min(100, limit) } }));
            foreach (var setup in setups)
            {
                cancellationToken.ThrowIfCancellationRequested();
                _allocations = opening;
                if (!CanProcureCooking(setup, equipped, out _))
                    continue;
                var funding = FundPilot(material, opening, setup, equipped, risk / 2);
                if (funding.Partial || funding.Preparation is not { } prep || funding.Costs.Any(HasFundingGap))
                    continue;
                var selected = setup.Select(supply =>
                {
                    var option = profile.Options.First(option => option.Charge.ItemId == supply.Id);
                    return option with { Charge = option.Charge with
                    {
                        Quantity = funding.Ledger.EquippedSupplies.GetValueOrDefault(supply.Id) + supply.Equipped
                    } };
                }).ToArray();
                var configured = profile.Apply(stats, selected);
                if (ReferenceEquals(stats, configured))
                    continue;
                _allocations = funding.Ledger;
                var result = expand(configured);
                var node = result.Node;
                var total = AddTime(node.TotalDuration, prep);
                if (!result.IsResolved || total is null || total >= best.Node.TotalDuration ||
                    HasBudgetGap(node) || HasFundingGap(node))
                    continue;
                best = result with { Node = node with
                {
                    PreparationDuration = AddTime(node.PreparationDuration, prep), TotalDuration = total,
                    ScheduledPreparation = node.ScheduledPreparation is { } scheduled ? AddTime(scheduled, prep) : null,
                    Ingredients = [.. CookingSupplyRows(setup, equipped, funding.Costs, request.Inventory), .. node.Ingredients ?? []]
                } };
                bestLedger = _allocations;
            }
            _allocations = bestLedger;
            return best;

            decimal GetStockAtOpening(string id)
            {
                _allocations = opening;
                return GetStock(new(ProductionMaterialKind.Item, id)).Inventory.GetValueOrDefault();
            }
        }

        private LevelEvaluation FundPilot(Material product, Allocations opening, CookingSupply[] setup,
            CookingSupply[] equipped, double risk)
        {
            var costs = setup.Select(supply => new ProductionMaterialEstimate(ProductionMaterialKind.Item, supply.Id,
                Math.Max(0, supply.Equipped - (equipped.FirstOrDefault(item => item.Id == supply.Id)?.Equipped ?? 0)), null, null))
                .Where(cost => cost.RequiredQuantity > 0).ToArray();
            var added = _activeItems.Add(product.Id);
            _fundingPilot = true;
            try
            {
                foreach (var supply in setup)
                {
                    var held = Math.Min(supply.Equipped, equipped.FirstOrDefault(item => item.Id == supply.Id)?.Equipped ?? 0);
                    if (held > 0) opening = opening with { EquippedSupplies = opening.EquippedSupplies.SetItem(supply.Id,
                        opening.EquippedSupplies.GetValueOrDefault(supply.Id) + held) };
                }
                return LevelAction(opening, new(TimeSpan.Zero, costs), risk);
            }
            finally
            {
                _fundingPilot = false;
                if (added) _activeItems.Remove(product.Id);
            }
        }

        private CookingSupply[] PilotEquipped(IEnumerable<CookingSupply> options, Allocations opening) =>
            options.Select(option => option with { Equipped = (int)Math.Max(0,
                option.Equipped - opening.EquippedSupplies.GetValueOrDefault(option.Id)) }).ToArray();

        private IEnumerable<CookingSupply[]> PilotCookingSetups(CookingSupply[] equipped, int horizon)
        {
            // Price owned coverage first and one bounded procurement lot per variant.
            var owned = equipped.Select(option => option with { Equipped = (int)Math.Clamp(
                option.Equipped + (decimal)Math.Max(0, GetStock(new(ProductionMaterialKind.Item, option.Id)).Inventory ?? 0), 0, horizon) })
                .Where(option => option.Equipped > 0).OrderByDescending(option => option.Proficiency).ToArray();
            foreach (var option in owned.Take(3))
                yield return [option];
            var gloves = owned.FirstOrDefault(option => option.Id == CookingMitts);
            var potion = owned.FirstOrDefault(option => IsCookingPotion(option.Id));
            if (gloves is not null && potion is not null) yield return [gloves, potion];
            foreach (var option in equipped.OrderByDescending(option => option.Proficiency).Take(3))
                yield return [option with { Equipped = Math.Min(horizon, Math.Max(option.Equipped, 100)) }];
        }

        private (GatheringActivitySnapshot Activity, IReadOnlyList<ProductionChainNode> Costs, TimeSpan Prep, GatheringCalculator.Estimate Estimate)? PilotMining(
            Material material, GatheringActivitySnapshot activity, decimal shortage, double risk)
        {
            if (activity is not { IsAvailable: true, IsHidden: false, Cycle: MiningCycle { Optimization: { } basis } } ||
                basis.Options.Count == 0)
                return null;
            var opening = _allocations;
            var options = PilotEquipped(basis.Options.Where(option => IsMiningPotion(option.ItemId) &&
                    MiningEffect(option.ItemId, basis.Category).Eligible)
                .Select(option => new CookingSupply(option.ItemId, (int)Math.Clamp(option.Equipped, 0, int.MaxValue),
                    MiningEffect(option.ItemId, basis.Category).Chance, option.Preservation)), opening);
            var available = AvailableGatheringEquipment(activity);
            var ordinary = activity with { RawHitInterval = basis.Ordinary.Interval, RawDoubling = basis.Ordinary.Doubling,
                EffectiveYield = basis.Ordinary.Quantity, Cycle = basis.Ordinary.Cycle };
            var floor = UsesConfidence ? GatheringCalculator.Calculate(ordinary, shortage, true, noPreservation: true,
                cancellationToken: cancellationToken) : null;
            if (UsesConfidence && (floor?.Cycles is null || floor.Output is null || floor.Output < shortage))
                return null;
            GatheringCalculator.Estimate TimeRoute(GatheringActivitySnapshot candidate)
            {
                if (UsesConfidence && !request.ExcludesDoubling &&
                    GatheringCalculator.BudgetFiniteMiningAcquisition(candidate, shortage, risk, cancellationToken) is { } reserve)
                    return EstimateAcquisition(candidate, candidate, shortage) with
                    {
                        DependableOutput = shortage, MiningSupplyDosesUsed = reserve
                    };
                return floor?.Cycles is { } breaks
                    ? GatheringCalculator.Calculate(candidate, breaks, false, countActions: true,
                        cancellationToken: cancellationToken) with { DependableOutput = floor.Output }
                    : EstimateAcquisition(candidate, candidate, shortage);
            }

            var incumbent = TimeRoute(available);
            var bestTime = incumbent.Duration;
            var horizon = (int)Math.Clamp((incumbent.Cycles ?? 100) * 4d, 1, int.MaxValue);
            var quantities = options.Select(option => (Option: option, Owned: (int)Math.Clamp(
                option.Equipped + (decimal)Math.Max(0, GetStock(new(ProductionMaterialKind.Item, option.Id)).Inventory ?? 0),
                0, horizon))).ToArray();
            var owned = quantities.Where(row => row.Owned > 0)
                .Select(row => row.Option with { Equipped = row.Owned });
            var extensions = quantities.OrderByDescending(row => row.Option.Proficiency)
                .SelectMany(row => new[] { 25, 50, 100, 250 }.Select(extra => (int)Math.Min(horizon, (long)row.Owned + extra))
                    .Distinct().Where(total => total > row.Owned).Select(total => row.Option with { Equipped = total }));

            (GatheringActivitySnapshot, IReadOnlyList<ProductionChainNode>, TimeSpan, GatheringCalculator.Estimate)? best = null;
            var bestLedger = opening;
            CookingSupply? first = null;
            var bestOwnedTime = incumbent.Duration;
            foreach (var supply in owned)
            {
                if (Compare([supply]) is { } time && (bestOwnedTime is null || time < bestOwnedTime))
                {
                    first = supply;
                    bestOwnedTime = time;
                }
            }
            foreach (var supply in extensions)
                Compare([supply]);
            if (floor?.Cycles is not null && first is not null)
                foreach (var row in quantities.Where(row => row.Option.Proficiency > first.Proficiency)
                    .OrderByDescending(row => row.Option.Proficiency).Take(2))
                    foreach (var doses in new[] { 100, 250 })
                    {
                        var coverage = (int)Math.Min(horizon, (long)row.Owned + doses);
                        Compare([first, row.Option with { Equipped = coverage }]);
                    }

            _allocations = bestLedger;
            return best;

            TimeSpan? Compare(CookingSupply[] setup)
            {
                _allocations = opening;
                if (!CanProcureCooking(setup, options, out _)) return null;
                var funding = FundPilot(material, opening, setup, options, risk / 2);
                if (funding.Partial || funding.Preparation is not { } prep || funding.Costs.Any(HasFundingGap) ||
                    ConfiguredMining(activity, [setup[0]], funding.Ledger) is not { } configured)
                    return null;
                _allocations = funding.Ledger;
                var estimate = setup.Length == 1 ? TimeRoute(configured) : SwitchPotion(configured, setup[1], funding.Ledger);
                if (estimate is null || estimate.Output < shortage || AddTime(estimate.Duration, prep) is not { } time ||
                    bestTime.HasValue && time >= bestTime)
                    return null;
                bestTime = time;
                best = (configured, CookingSupplyRows(setup, options, funding.Costs, request.Inventory).ToArray(), prep, estimate);
                bestLedger = funding.Ledger;
                return time;
            }

            GatheringCalculator.Estimate? SwitchPotion(GatheringActivitySnapshot configured, CookingSupply next, Allocations ledger)
            {
                if (floor?.Cycles is not { } breaks ||
                    configured.Cycle is not MiningCycle { SightingsLogs: null, FiniteSupplies: { } prefix } ||
                    ConfiguredMining(activity, [next], ledger) is not { Cycle: MiningCycle { SightingsLogs: null,
                        FiniteSupplies: { } suffix } tailCycle } tail)
                    return null;
                var supply = prefix.Supplies[0];
                var active = prefix.Profiles[1];
                // Both potion types use the same interval, including the already-started hit.
                if (active.Interval != suffix.Profiles[1].Interval || supply.Preservation >= 1 ||
                    MiningTimeline.Depletion(active.Cycle with { InitialProspecting = (configured.Cycle as MiningCycle)!.InitialProspecting },
                        new(supply.ItemId, supply.Equipped, 1),
                        false, false, supply.Equipped / (1 - supply.Preservation), fractional: true) is not { } phase ||
                    phase.Breaks >= breaks)
                    return null;
                var terminal = GatheringCalculator.Calculate(tail with
                    { Cycle = tailCycle with { InitialProspecting = phase.Prospecting } },
                    (decimal)(breaks - phase.Breaks), false, countActions: true, cancellationToken: cancellationToken);
                var duration = AddTime(terminal.Duration, TimeSpan.FromMilliseconds(phase.Hits * active.Interval));
                return duration.HasValue ? terminal with
                {
                    Cycles = breaks, Output = floor.Output, DependableOutput = floor.Output,
                    Duration = duration, IsApproximate = true
                } : null;
            }
        }

        private Resolution PilotCooking(Material material, decimal quantity, CookingOptimizationProfile profile,
            Allocations opening, Resolution incumbent, double risk,
            Func<EffectiveArtisanRecipeStats, CookingSupply[], double, Resolution> expand, EffectiveArtisanRecipeStats stats)
        {
            if (incumbent.Node.TotalDuration is not { } bestTime || incumbent.Node.ExpectedCrafts is not > 0)
                return incumbent;
            var best = incumbent;
            var bestLedger = _allocations;
            var ordinaryChance = CookingSuccess(profile.OrdinaryProficiency, profile.Difficulty);
            var ordinary = stats with { Cooking = stats.Cooking! with { RawSuccessChance = ordinaryChance } };
            var equipped = PilotEquipped(profile.Options, opening);
            var horizon = (int)Math.Clamp(decimal.Ceiling(incumbent.Node.ExpectedCrafts.Value * 2), 1, 2000);
            _allocations = opening;
            foreach (var setup in PilotCookingSetups(equipped, horizon))
            {
                _allocations = opening;
                if (!CanProcureCooking(setup, equipped, out _)) continue;
                var funding = FundPilot(material, opening, setup, equipped, risk / 2);
                if (funding.Partial || funding.Preparation is not { } prep || funding.Costs.Any(HasFundingGap)) continue;
                _allocations = funding.Ledger;
                var candidate = expand(ordinary, setup, risk / 2);
                if (!candidate.IsResolved || candidate.Node.HasProductionConfidenceFallback ||
                    candidate.Node is not { TotalDuration: not null, ExpectedCrafts: > 0 and var attempts, ProductionDuration: { } duration })
                    continue;
                var adjusted = CookingAttempts((double)attempts * ordinaryChance, profile.OrdinaryProficiency, profile.Difficulty, setup);
                var cooking = TimeSpan.FromMilliseconds(duration.TotalMilliseconds * adjusted / (double)attempts);
                var preparation = AddTime(candidate.Node.PreparationDuration, prep);
                if (AddTime(preparation, cooking) is not { } total || total >= bestTime) continue;
                bestTime = total;
                bestLedger = _allocations;
                best = candidate with { Node = SchedulePreparation(candidate.Node with
                {
                    PreparationDuration = preparation, ProductionDuration = cooking, TotalDuration = total,
                    ExpectedCrafts = (decimal)adjusted, CraftsRequired = (long)Math.Ceiling(adjusted), PreparationWork = null,
                    Ingredients = [.. CookingSupplyRows(setup, equipped, funding.Costs, request.Inventory), .. candidate.Node.Ingredients ?? []]
                }) };
            }
            _allocations = bestLedger;
            return best;
        }
    }
}
