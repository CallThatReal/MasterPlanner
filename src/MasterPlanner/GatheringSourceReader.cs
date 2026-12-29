// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components;
using GamesByMalcs.Melvor2.Components.Actions;
using GamesByMalcs.Melvor2.Components.Experience;
using GamesByMalcs.Melvor2.Components.Toolbelt;
using GamesByMalcs.Melvor2.Components.Toolbelt.Conditions;
using GamesByMalcs.Melvor2.Conditions;
using GamesByMalcs.Melvor2.Data.Items;
using GamesByMalcs.Melvor2.Entities.Bank;
using GamesByMalcs.Melvor2.Entities.Fishing;
using GamesByMalcs.Melvor2.Entities.Hunting;
using GamesByMalcs.Melvor2.Entities.Mining;
using GamesByMalcs.Melvor2.Entities.Mining.Triggers;
using GamesByMalcs.Melvor2.Entities.Quests;
using GamesByMalcs.Melvor2.Entities.Woodcutting;
using GamesByMalcs.Melvor2.Modifiers;
using MelvorModLoader;
using MasterPlanner.Core;
using MasterPlanner.GameIntegration;

namespace MasterPlanner;

internal static partial class GatheringSourceReader
{
    public static IEnumerable<GatheringActivitySnapshot> Read(Game game, bool includeNativeHuntingBait = true,
        bool includeHuntingSetups = false, bool huntingPreparation = false, bool runitePilot = false, bool rabbitPilot = false,
        IReadOnlySet<string>? recursiveProducts = null)
    {
        if (!game.IsSaveLoaded || GameAccess.IsComputingOffline)
            return [];

        var components = game.Entities.GetAllObjects().SelectMany(entity => entity.Components.Values).ToArray();
        return ReadWoodcutting(game, components.OfType<WoodcuttingActionComponent>(), recursiveProducts)
            .Concat(ReadMining(game, components.OfType<MiningActionComponent>(), runitePilot))
            .Concat(ReadFishing(game, components.OfType<FishingActionComponent>(), recursiveProducts: recursiveProducts))
            .Concat(ReadHunting(game, components.OfType<HuntingActionComponent>(), includeNativeHuntingBait,
                includeHuntingSetups: includeHuntingSetups, huntingPreparation: huntingPreparation, rabbitPilot: rabbitPilot))
            .Where(source => !source.IsQuestOnly);
    }

    internal static IEnumerable<GatheringActivitySnapshot> ReadHuntingObjectives(Game game) =>
        ReadHunting(game, game.Entities.GetAllObjects().SelectMany(entity => entity.Components.Values)
            .OfType<HuntingActionComponent>(), includeNativeBait: false, objectivesOnly: true);

    private static IEnumerable<GatheringActivitySnapshot> ReadWoodcutting(Game game,
        IEnumerable<WoodcuttingActionComponent> components, IReadOnlySet<string>? recursiveProducts)
    {
        var registry = game.Data.GetDataRegistryOutput<WoodcuttingRecipe>();
        var definitions = NativeResourceCatalog.For(game).Definitions(registry, registry?.Count ?? 0, () => registry!.GetAllObjects());
        var activities = Join(definitions, components,
            component => component.Trees, recipe => recipe.Id);
        foreach (var (recipe, component, tree) in activities)
        {
            var source = ReadWoodcuttingActivity(component, recipe, tree, optimizationGame:
                recursiveProducts?.Contains(recipe.Product.Item.Id) == true ? game : null);
            yield return source;
            if (source.IsQuestOnly)
                continue;
            var rewards = (source.Cycle as WoodcuttingCycle)?.Rewards;
            var incidentalIds = rewards?.Entries.Where(row => row.Chance > 0).Select(row => row.ItemId)
                ?? recipe.RandomProductsPerHit.Concat(recipe.RandomProductsPerCut)
                    .Where(row => row.Chance > 0).Select(row => row.Item.Id);
            foreach (var itemId in incidentalIds.Where(id => id != source.ItemId).Distinct(StringComparer.Ordinal))
                yield return Incidental(source, itemId, "Effective Woodcutting bonus reward data is unavailable.");
        }
    }

    internal static ConditionGroup?[] WoodcuttingRequirements(WoodcuttingRecipe recipe, WoodcuttingTree? tree = null)
    {
        var category = tree?.Category ?? recipe.Category;
        return [recipe.Requirements, recipe.DisplayRequirements, category?.Requirements, category?.DisplayRequirements];
    }

    internal static GatheringActivitySnapshot ReadWoodcuttingActivity(WoodcuttingActionComponent? component,
        WoodcuttingRecipe recipe, WoodcuttingTree? tree, bool includeRewards = true, bool includeTiming = true, Game? optimizationGame = null)
    {
        var groups = WoodcuttingRequirements(recipe, tree);
        var source = Source(component, "Woodcutting", recipe.Id, recipe.DisplayName.Text, recipe.Product.Item.Id,
            ArtisanRecipeReader.ReadRequirements(groups), hasWrapper: tree is not null, hidden: tree?.IsHidden == true)
            with { IsQuestOnly = ArtisanRecipeReader.HasQuestRequirements(groups) };
        if (source.IsQuestOnly || !includeTiming)
            return source;
        // Locked wrappers can exist before effective stats and reward nodes are initialized.
        var stats = source.IsAvailable || tree?.Stats is
            { Interval.Value: > 0, ProductQuantity.Value: > 0, MaxHealth.Value: > 0,
                OnHitItemChances: not null, OnCutItemChances: not null } ? tree?.Stats : null;
        var rewards = includeRewards && (stats is not null || !source.IsAvailable)
            ? ReadWoodcuttingRewards(recipe, tree, stats) : null;
        if (stats is null)
            return source.IsAvailable ? source : source with
            {
                RawHitInterval = recipe.BaseInterval,
                EffectiveYield = recipe.Product.Quantity,
                DoublableYield = recipe.Product.Quantity,
                RawDoubling = 0,
                Cycle = new WoodcuttingCycle(recipe.BaseMaxHealth, 0, 0, 0) { Rewards = rewards },
                UsesBaseStats = true
            };
        var quantity = stats.ProductQuantity?.Value;
        return source with
        {
            RawHitInterval = stats.Interval?.Value,
            EffectiveYield = quantity,
            DoublableYield = Doublable(quantity, stats.FlatProductQuantity?.Total?.Value),
            RawDoubling = stats.DoublingChance?.Total?.Value,
            Cycle = ReadWoodcuttingFinite(component, recipe, stats, new WoodcuttingCycle(stats.MaxHealth?.Value, stats.DoubleDamageChance?.Total?.Value,
                stats.InstantCutChance?.Total?.Value, stats.WeakSpotChance?.Total?.Value)
            {
                Rewards = rewards,
                CutXp = stats.Experience?.XpToAdd?.Value,
                OvergrowthGeneration = includeRewards && tree is not null ? ReadOvergrowthGeneration(tree) : null
            }, optimizationGame)
        };
    }

    private static WoodcuttingOvergrowthGeneration? ReadOvergrowthGeneration(WoodcuttingTree tree)
    {
        var application = tree.Stats.OvergrowthStats?.List.FirstOrDefault(entry =>
            entry.Effect?.Value?.Id == "MelvorBase:BushOvergrowth");
        if (application?.Effect?.Value is not { AppliesToCategory: { } category } ||
            application.ApplicationChance?.Total?.Value is not (> 0 and <= 1 and var chance))
            return null;

        var recipients = tree.Component.Trees.Values.Where(recipient =>
                ReferenceEquals(recipient.Category, category) && recipient.Recipe.Requirements.AreMet &&
                recipient.Recipe.DisplayRequirements?.AreMet != false)
            .Select(recipient => recipient.Recipe.Id).ToArray();
        return recipients.Length == 0 ? null : new(chance, Array.AsReadOnly(recipients));
    }

    private static WoodcuttingRewards ReadWoodcuttingRewards(WoodcuttingRecipe recipe, WoodcuttingTree? tree,
        WoodcuttingActionStats? stats)
    {
        var effect = tree?.ActiveEffects.Values.FirstOrDefault(active =>
            active.Effect.Id == "MelvorBase:BushOvergrowth" && active.StacksLeft > 0);
        var stacks = stats is null ? 0 : effect?.StacksLeft ?? 0;
        var definition = tree?.Component.Config.OvergrowthEffects.FirstOrDefault(candidate =>
            candidate.Id == "MelvorBase:BushOvergrowth" && ReferenceEquals(candidate.AppliesToCategory, tree.Category));
        var futureBonuses = effect?.Bonuses ?? definition?.Bonuses?.CreateModifiers(recipe);
        var primaryQuantity = stats is null ? recipe.Product.Quantity : stats.ProductQuantity?.Value;
        var onHit = stats?.OnHitItemChances;
        var onCut = stats?.OnCutItemChances;
        var rows = new List<GatheringReward>();
        if (primaryQuantity is { } quantity)
            Add(recipe.Product.Item, GatheringRewardCadence.PrimaryProduct, quantity, 1,
                nameof(WoodcuttingActionStats.FlatProductQuantity));
        foreach (var product in stats is null ? recipe.RandomProductsPerHit : onHit?.Values.Select(node => node.Value) ?? [])
            Add(product.Item, GatheringRewardCadence.OnHit, product.Quantity, product.Chance,
                nameof(WoodcuttingActionStats.FlatOnHitItemQuantity));
        foreach (var product in stats is null ? recipe.RandomProductsPerCut : onCut?.Values.Select(node => node.Value) ?? [])
            Add(product.Item, GatheringRewardCadence.OnCompletion, product.Quantity, product.Chance,
                nameof(WoodcuttingActionStats.FlatOnCutItemQuantity));
        return new(stacks, rows.AsReadOnly(), primaryQuantity.HasValue && (stats is null || onHit is not null && onCut is not null));

        void Add(Item item, GatheringRewardCadence cadence, int quantity, double chance, string stat)
        {
            var newBonus = ReadBonus(item, stat);
            rows.Add(new(item.Id, cadence, quantity, chance, GoldValue(item), stacks == 0 ? 0 : newBonus)
                { NewOvergrowthQuantity = newBonus });
        }

        int? ReadBonus(Item item, string stat)
        {
            if (futureBonuses is not { } bonuses)
                return null;
            if (!WoodcuttingActionStats.ModifiableStats.TryGetValue(stat, out var registered))
                return null;
            double quantity = 0;
            foreach (var bonus in bonuses.Component.Where(bonus =>
                         bonus.Stat.Name == registered.Name && bonus.Stat.StatsClassId == registered.StatsClassId))
            {
                if (bonus.LocalContext is not WoodcuttingActionModifierContext local || bonus.Condition is not null ||
                    bonus.Scaling is not null || bonus.FromContext is not null)
                    return null;
                if ((local.Component is null || ReferenceEquals(local.Component, tree?.Component)) &&
                    (local.Recipe is null || local.Recipe.Id == recipe.Id) &&
                    (local.Category is null || local.Category.Id == recipe.Category.Id) &&
                    (local.Item is null || local.Item.Id == item.Id))
                    quantity += bonus.Value;
            }
            return quantity is >= 0 and <= int.MaxValue && Math.Truncate(quantity) == quantity ? (int)quantity : null;
        }
    }

    private static IEnumerable<GatheringActivitySnapshot> ReadMining(Game game, IEnumerable<MiningActionComponent> components, bool runitePilot)
    {
        var registry = game.Data.GetDataRegistryOutput<MiningRecipe>();
        var definitions = NativeResourceCatalog.For(game).Definitions(registry, registry?.Count ?? 0, () => registry!.GetAllObjects());
        var activities = Join(definitions, components,
            component => component.Rocks, recipe => recipe.Id);
        foreach (var (recipe, component, rock) in activities)
        {
            if (IsQuestMiningRecipe(recipe))
                continue;
            var source = ReadMiningActivity(component, recipe, rock,
                optimizationGame: runitePilot && recipe.Product.Item.Id == "MelvorBase:RuniteOre" ? game : null);
            yield return source;
            var incidental = source.Cycle is MiningCycle { Rewards.Entries: { } rewards }
                ? rewards.Where(reward => reward.Chance > 0).Select(reward => reward.ItemId)
                : recipe.RandomProductsPerHit.Where(reward => reward.Chance > 0).Select(reward => reward.Item.Id);
            foreach (var itemId in incidental.Where(id => id != source.ItemId).Distinct(StringComparer.Ordinal))
                yield return Incidental(source, itemId, "Effective Mining bonus reward timing is unavailable.") with
                {
                    Cycle = source.Cycle is MiningCycle cycle ? cycle with { RewardItemId = itemId } : null,
                    TimingLimitation = source.RawHitInterval is > 0 &&
                        source.Cycle is MiningCycle { RawBreakChance: > 0 and <= 1, RawMinimumProspecting: not null,
                            Rewards.Limitation: null, Rewards.Entries: not null } ? null :
                        "Effective Mining bonus reward timing is unavailable."
                };
        }
    }

    internal static ConditionGroup?[] MiningRequirements(MiningRecipe recipe, MiningRock? rock)
    {
        var category = rock?.Category ?? recipe.Category;
        return [recipe.Requirements, recipe.DisplayRequirements, category?.Requirements, category?.DisplayRequirements];
    }

    internal static GatheringActivitySnapshot ReadMiningActivity(MiningActionComponent? component, MiningRecipe recipe, MiningRock? rock,
        bool retainProgress = false, Game? optimizationGame = null)
    {
        var groups = MiningRequirements(recipe, rock);
        var logGate = component is null ? null : MiningLogGate(component, recipe, groups);
        var requirements = ArtisanRecipeReader.ReadRequirements(groups);
        if (logGate is not null && MiningGroupsMet(groups, logGate) && requirements is not null)
            requirements = requirements with { AreMet = true, UnmetConditions = [] };
        var source = Source(component, "Mining", recipe.Id, recipe.DisplayName.Text, recipe.Product.Item.Id,
            requirements, hasWrapper: rock is not null, hidden: rock?.IsHidden == true);
        if (rock?.Stats is not { } stats || component is null)
            return source;
        var quantity = stats.ProductQuantity?.Value;
        var rows = new List<GatheringReward>();
        var onHit = stats.OnHitItemChances?.Values;
        foreach (var node in onHit ?? [])
        {
            var reward = node.Value;
            rows.Add(new(reward.Item.Id, GatheringRewardCadence.OnHit, reward.Quantity, reward.Chance, GoldValue(reward.Item)));
        }
        var stoneChance = stats.StoneItemChance?.Total?.Value;
        var essenceChance = stats.EssenceItemChance?.Total?.Value;
        var barChance = stats.BarItemChance?.Total?.Value;
        AddPool(component.StoneItems, stoneChance);
        AddPool(component.EssenceItems, essenceChance);
        if (barChance is > 0 && recipe.BarItem is { } bar)
            rows.Add(new(bar.Id, GatheringRewardCadence.OnCompletion, 1, barChance.Value, GoldValue(bar)));
        var limitation = onHit is null || essenceChance is not (>= 0 and <= 1) || stoneChance is not (>= 0 and <= 1) ||
            recipe.BarItem is not null && barChance is not (>= 0 and <= 1)
            ? "Effective Mining bonus reward chances are unavailable." : null;

        var logItem = logGate?.Item;
        MiningSightingsLogs? logs = null;
        MiningConsumableLimit? consumable = null;
        MiningFiniteProfile? finiteProfile = null;
        MiningOptimizationProfile? optimization = null;
        var finiteSupplies = new List<(Item Item, MiningFiniteSupply Supply)>();
        var unsupportedFinite = false;
        var relevantConsumables = 0;
        if (component.Entity is MiningEntity skill)
        {
            foreach (var definition in skill.Toolbelt.Config.ToolbeltSlots)
            {
                if (!skill.Toolbelt.TryGetActiveSlot(definition, out var slot) || slot.Equipped is not { } equipment)
                    continue;
                if (equipment.Item == logItem)
                {
                    logs = new(logItem!.Id, Math.Max(0, slot.Quantity),
                        (slot as ActiveToolbeltSlot)?.Stats?.PreservationChance?.Total?.Value);
                    continue;
                }
                if (slot.Quantity <= 0 || equipment.Toolbelt.ConsumesOn is not { Count: > 0 } triggers ||
                    equipment.Toolbelt.Bonuses is null)
                    continue;
                var applicable = triggers.Where(trigger => trigger.Chance != 0 && (trigger switch
                {
                    MineRockTrigger mine => ReferenceEquals(mine.Component, component) &&
                        (mine.Recipe is null || mine.Recipe == recipe) && (mine.Category is null || mine.Category == rock.Category) &&
                        (mine.Subcategory is null || mine.Subcategory == rock.Subcategory),
                    GainExperienceTrigger gain => ReferenceEquals(gain.Component, skill.Experience),
                    GainItemTrigger gain => ReferenceEquals(gain.Component, component),
                    _ => true
                })).ToArray();
                if (applicable.Length == 0)
                    continue;
                var preservation = (slot as ActiveToolbeltSlot)?.Stats?.PreservationChance?.Total?.Value;
                var hitTrigger = applicable is [MineRockTrigger { Enabled: true, Chance: null or 1, WasEarly: null, WasBroken: null } hit] &&
                    hit.Conditions?.Conditions.Count is null or 0;
                var xpTrigger = applicable is [GainExperienceTrigger { Enabled: true, Chance: null or 1, MinQuantity: null, MaxQuantity: null } xp] &&
                    xp.Conditions?.Conditions.Count is null or 0;
                if (IsFiniteMiningSupply(equipment.Item.Id) && preservation is >= 0 and <= 1 &&
                    (equipment.Item.Id == "MelvorBase:ThornbackSpikedNails" ? xpTrigger : hitTrigger) &&
                    skill.Toolbelt.GetActiveSetBonusesForItem(equipment.Item).Count == 0)
                    finiteSupplies.Add((equipment.Item, new(equipment.Item.Id, slot.Quantity, preservation.Value, xpTrigger)));
                else unsupportedFinite = true;
                if (preservation == 1)
                    continue;
                // Every matching Mine Rock trigger can spend at most one dose per hit.
                relevantConsumables++;
                var covered = applicable.All(trigger => trigger is MineRockTrigger)
                    ? 1 + (slot.Quantity - 1L) / applicable.Length : 0;
                if (consumable is null || covered < consumable.GuaranteedHits)
                {
                    consumable = new(equipment.Item.Id, slot.Quantity, covered)
                    {
                        MaximumSpendPerHit = covered > 0 ? applicable.Length : 0
                    };
                    if (applicable is [MineRockTrigger { Chance: null or 1, WasEarly: null, WasBroken: not false } trigger] &&
                        trigger.Conditions?.Conditions.Count is null or 0 && preservation is >= 0 and <= 1 &&
                        skill.Toolbelt.GetActiveSetBonusesForItem(equipment.Item).Count == 0)
                    {
                        consumable = consumable with
                        {
                            Preservation = preservation,
                            ConsumedOnBreak = trigger.WasBroken == true,
                            Depleted = ReadMiningPotionTail(component, recipe, stats, equipment.Item, quantity, rows, limitation)
                        };
                    }
                }
            }
            if (logItem is not null && logs is null)
            {
                // Preservation uses the equipped item context. Give bank-only logs no preservation credit.
                logs = new(logItem.Id, 0);
            }
            if (!unsupportedFinite && finiteSupplies.Count > 0)
                finiteProfile = ReadMiningFiniteProfile(recipe, stats, finiteSupplies, rows, limitation);
            if (optimizationGame is not null && !unsupportedFinite && (finiteSupplies.Count == 0 || finiteProfile is not null))
                optimization = ReadMiningOptimization(optimizationGame, skill, component, recipe, stats, finiteSupplies, finiteProfile, rows, limitation);
        }

        return source with
        {
            RawHitInterval = stats.Interval?.Value,
            EffectiveYield = quantity,
            DoublableYield = quantity,
            RawDoubling = stats.DoublingChance?.Total?.Value,
            Cycle = new MiningCycle(stats.RockBreakChance?.Value, stats.MinimumProspecting?.Value,
                stats.ShatterChance?.Total?.Value, stats.AdditionalProductQuantityChance?.Total?.Value)
            {
                Rewards = new(GoldValue(recipe.Product.Item), rows.AsReadOnly(), limitation),
                BreakXp = stats.Experience?.XpToAdd?.Value,
                SightingsLogs = logs,
                InitialProspecting = retainProgress ? rock.Progress : null,
                Consumable = finiteProfile is not null ? null : relevantConsumables > 1 && consumable is not null ? consumable with { Depleted = null } : consumable,
                FiniteSupplies = finiteProfile, Optimization = optimization
            }
        };

        void AddPool(IEnumerable<Item> items, double? chance)
        {
            if (chance is not > 0)
                return;
            foreach (var item in items)
                rows.Add(new(item.Id, GatheringRewardCadence.OnHit, 1, chance.Value, GoldValue(item)));
        }
    }
    internal static bool IsQuestMiningRecipe(MiningRecipe recipe) =>
        new[] { recipe.Requirements, recipe.DisplayRequirements, recipe.Category?.Requirements, recipe.Category?.DisplayRequirements }
            .OfType<ConditionGroup>().Any(group => group.Conditions.Any(condition =>
                condition is QuestActiveStepCondition or QuestActiveTaskGoalCondition));

    private static decimal GoldValue(Item item) =>
        item.SellsFor is { Quantity: > 0, Currency.Id: "MelvorBase:GoldPieces" } sell ? sell.Quantity : 0;

    internal static IEnumerable<GatheringActivitySnapshot> ReadFishingObjectives(Game game, FishingActionComponent action, string? activityId = null) =>
        ReadFishing(game, [action], objectivesOnly: true, activityId: activityId);

    private static IEnumerable<GatheringActivitySnapshot> ReadFishing(Game game, IEnumerable<FishingActionComponent> components,
        bool objectivesOnly = false, string? activityId = null, IReadOnlySet<string>? recursiveProducts = null)
    {
        var registry = game.Data.GetDataRegistryOutput<FishingRecipe>();
        var definitions = NativeResourceCatalog.For(game).Definitions(registry, registry?.Count ?? 0, () => registry!.GetAllObjects());
        var activities = Join(definitions, components,
            component => component.Recipes, recipe => recipe.Id);
        foreach (var (recipe, component, wrapper) in activities)
        {
            if (activityId is not null && recipe.Id != activityId || IsQuestFishingRecipe(recipe))
                continue;
            var location = wrapper?.Location ?? recipe.Location;
            if (objectivesOnly && ArtisanRecipeReader.HasQuestRequirements(location?.Requirements, location?.DisplayRequirements))
                continue;
            var source = Source(component, "Fishing", recipe.Id, recipe.DisplayName.Text, "",
                ArtisanRecipeReader.ReadRequirements(recipe.Requirements, recipe.DisplayRequirements, location?.Requirements, location?.DisplayRequirements),
                hasWrapper: wrapper is not null);
            var stats = wrapper?.Stats;
            var interval = stats?.Interval?.Value;
            var catches = recipe.RandomProducts.Items.Where(product => product.Weight > 0)
                .Select(product => new FishingCatch(product.Item.Id, product.Weight, product.MinQuantity, product.MaxQuantity,
                    GoldValue(product.Item))).ToArray();
            var fishIds = catches.Select(catchOption => catchOption.ItemId).ToHashSet(StringComparer.Ordinal);
            var rates = new FishingRates(interval?.Item1, interval?.Item2, stats?.FishChance?.Value,
                FishingBaitReader.Total(stats?.DoublingChance), stats?.JunkChance?.Value, FishingBaitReader.Total(stats?.JunkRerollChance))
            {
                RawSecondSpecialChance = FishingBaitReader.Total(stats?.SecondSpecialItemChance),
                RawJunkConversion = FishingBaitReader.Total(stats?.JunkToGP),
                SpecialRewards = stats?.SpecialProductChances?.Values.Select(node =>
                    new GatheringReward(node.Value.Item.Id, GatheringRewardCadence.OnCompletion,
                        node.Value.Quantity, node.Value.Chance, GoldValue(node.Value.Item))).ToArray()
            };
            var incidental = (rates.SpecialRewards?.Select(reward => reward.ItemId)
                ?? recipe.SpecialProducts.Select(product => product.Item.Id)).ToHashSet(StringComparer.Ordinal);
            if (recipe.JunkItem is { } junk)
                incidental.Add(junk.Id);
            var baitComponent = component is null ? null : FishingBaitReader.FindComponent(component);
            FishingBaitSupply? baitSupply = null;
            if (baitComponent?.SelectedBait is { } item && baitComponent.Inventory.GetQuantity(item) is > 0 and var stock &&
                component is not null && stats is not null)
                baitSupply = new(item.Id, stock, 1, FishingBaitReader.WithoutBait(component, recipe, stats, baitComponent, item, rates),
                    FishingBaitReader.Total(baitComponent.Stats?.PreservationChance));
            var cycle = new FishingCycle(rates, Array.AsReadOnly(catches))
            {
                PriorityItemId = wrapper?.PriorityProduct?.Id,
                Bait = baitSupply,
                XpPerCast = stats?.Experience?.XpToAdd?.Value,
                JunkSellValueGp = recipe.JunkItem is { } junkItem ? GoldValue(junkItem) : null
            };
            if (component is not null && stats is not null)
                cycle = FishingPotionReader.Read(component, recipe, stats, cycle, baitComponent,
                    baitSupply is null ? null : baitComponent?.SelectedBait);
            if ((objectivesOnly || recursiveProducts?.Overlaps(fishIds) == true) && component is not null && stats is not null)
                cycle = FishingPotionReader.CaptureOptimization(game, component, recipe, stats, cycle, baitComponent);
            var training = !objectivesOnly && baitSupply is null && component?.Entity is FishingEntity skill &&
                stats?.Experience?.XpToAdd?.Value is > 0 and < double.PositiveInfinity and var xp &&
                FishingBaitRates.CastInterval(interval?.Item1, interval?.Item2) is > 0 and var milliseconds
                ? ReadTraining(skill.Experience, xp, milliseconds) : null;
            yield return source with { IsObjectiveOnly = true, Cycle = stats is null ? null : cycle, FishingTraining = training };
            if (objectivesOnly)
                continue;
            foreach (var itemId in fishIds)
                yield return source with
                {
                    ItemId = itemId,
                    Cycle = stats is null ? null : incidental.Contains(itemId)
                        ? cycle with { Limitation = "Fishing yield for junk or special products is unavailable." } : cycle
                };
            foreach (var itemId in incidental.Except(fishIds, StringComparer.Ordinal))
                yield return Incidental(source, itemId, "Fishing yield for junk or special products is unavailable.");

            FishingTrainingMethod? ReadTraining(ExperienceComponent experience, double xp, double milliseconds)
            {
                if (experience.Table is not { } table)
                    return null;
                var unlock = 0d;
                foreach (var group in new[] { recipe.Requirements, recipe.DisplayRequirements, location?.Requirements, location?.DisplayRequirements }
                    .OfType<ConditionGroup>().Where(group => !group.AreMet))
                {
                    var threshold = Progression.UnlockXp(group.Conditions.Select(condition => new ProgressionGate(
                        condition.IsOr, condition.IsMet, condition is LevelCondition gate &&
                        ReferenceEquals(gate.Component, experience) && gate.Level > experience.Level && gate.Level <= experience.LevelCap
                            ? table.GetXpForLevel(gate.Level) : null)).ToArray());
                    if (threshold is null)
                        return null;
                    unlock = Math.Max(unlock, threshold.Value);
                }
                var potion = FishingPotionReader.ReadTiming(component!, recipe, stats!, out var unavailable);
                return unavailable ? null : new(recipe.Id, experience.Xp, table.GetXpForLevel(experience.LevelCap), unlock, xp, milliseconds)
                    { Potion = potion };
            }
        }
    }

    internal static bool IsQuestFishingRecipe(FishingRecipe recipe) =>
        new[] { recipe.Requirements, recipe.DisplayRequirements, recipe.Location?.Requirements, recipe.Location?.DisplayRequirements }
            .OfType<ConditionGroup>().Any(group => group.Conditions.Any(condition =>
                condition is QuestActiveStepCondition or QuestActiveTaskGoalCondition));

    private static IEnumerable<GatheringActivitySnapshot> ReadHunting(Game game, IEnumerable<HuntingActionComponent> components,
        bool includeNativeBait, bool objectivesOnly = false, bool includeHuntingSetups = false, bool huntingPreparation = false,
        bool rabbitPilot = false)
    {
        game.Entities.TryGetObjectById("MelvorBase:Bank", out var bankEntity);
        var bank = bankEntity as BankEntity;
        var registry = game.Data.GetDataRegistryOutput<HuntingAnimal>();
        var definitions = NativeResourceCatalog.For(game).Definitions(registry, registry?.Count ?? 0, () => registry!.GetAllObjects());
        var activities = Join(definitions, components,
            component => component.Animals, animal => animal.Id);
        foreach (var (animal, component, wrapper) in activities)
        {
            if (HuntingRewardReader.IsQuestAnimal(animal))
                continue;
            var location = wrapper?.Location?.Location ?? animal.Location;
            var baitStock = animal.PreferredBait is { } bait ? bank?.Inventory.GetQuantity(bait) : 0;
            var source = Source(component, "Hunting", animal.Id, animal.DisplayName.Text, "",
                ArtisanRecipeReader.ReadRequirements(animal.Requirements, animal.DisplayRequirements, location?.Requirements, location?.DisplayRequirements),
                hasWrapper: wrapper is not null);
            var compareFur = rabbitPilot && animal.Products.Any(product => product.Item.Id == "MelvorBase:RabbitFur" && product.Chance > 0);
            var rawCycle = ReadCycle();
            var cycle = rawCycle;
            if (!objectivesOnly && wrapper is not null && cycle is not null && (compareFur || huntingPreparation || HuntingRewardReader.HasFiniteEquipment(wrapper)))
                cycle = HuntingRewardReader.Read(wrapper, cycle, wrapper.TraplessEnabled ? null : wrapper.SelectedTrap, wrapper.TraplessEnabled, out _, compareFur ? game : null);
            if (includeNativeBait && wrapper is not null && cycle is not null)
                cycle = HuntingJournalReader.Read(wrapper, HuntingBaitReader.Resolve(wrapper, cycle, wrapper.UseBait, baitStock), includeLevelAwards: huntingPreparation);
            yield return source with { IsObjectiveOnly = true, Cycle = cycle };
            if (objectivesOnly)
                continue;
            var primary = animal.Products.Where(product => product.Chance > 0)
                .Select(product => product.Item.Id).ToHashSet(StringComparer.Ordinal);
            var effective = wrapper?.Stats?.Products?.Values.Select(node => node.Value).ToArray();
            List<HuntingCycle>? alternateSetups = null;
            if (includeHuntingSetups && primary.Count > 0 && source is { IsAvailable: true, IsHidden: false } &&
                wrapper is not null && rawCycle is { } baseline)
            {
                // Substitute from the raw native cycle before applying the native bait and journal policy.
                foreach (var setup in MasteryPlan.ReadHuntingTrapChoices(wrapper, out _).DistinctBy(choice => choice.Key))
                {
                    if (setup.Requirements?.AreMet == false ||
                        (setup.Trap?.Id == baseline.TrapItemId && setup.Trapless == baseline.TraplessEnabled))
                        continue;
                    var variant = HuntingSetupReader.Resolve(wrapper, baseline, setup.Trap, setup.Trapless, out _);
                    if (variant.Limitation is not null)
                        continue;
                    if (compareFur || huntingPreparation || HuntingRewardReader.HasFiniteEquipment(wrapper))
                        variant = HuntingRewardReader.Read(wrapper, variant, setup.Trap, setup.Trapless, out _, compareFur ? game : null);
                    if (includeNativeBait)
                        variant = HuntingJournalReader.Read(wrapper, HuntingBaitReader.Resolve(wrapper, variant, wrapper.UseBait, baitStock), includeLevelAwards: huntingPreparation);
                    if (variant is { Limitation: null, JournalLimitation: null })
                        (alternateSetups ??= []).Add(variant);
                }
            }
            foreach (var itemId in primary)
            {
                // Only time the primary award when the effective product has one unambiguous entry.
                var matches = effective?.Where(product => product.Item.Id == itemId).ToArray();
                var reward = matches is [var match] ? match : null;
                yield return source with
                {
                    ItemId = itemId,
                    EffectiveYield = reward?.Quantity,
                    Cycle = cycle is null ? null : cycle with { RawRewardChance = reward?.Chance }
                };
                if (reward is not null && alternateSetups is not null)
                    foreach (var setup in alternateSetups)
                        yield return source with
                        {
                            ItemId = itemId,
                            EffectiveYield = reward.Quantity,
                            Cycle = setup with { RawRewardChance = reward.Chance },
                            IsAlternateHuntingSetup = true
                        };
            }

            HuntingCycle? ReadCycle()
            {
                if (wrapper is not { Stats: { } stats })
                    return null;
                var limitation = HuntingLimitation(wrapper);
                var (failureBonus, failureReason) = limitation is null ? ReadFailureBonus(wrapper) : (null, null);
                var trappingChance = stats.TrappingSuccessChance?.Value;
                if (limitation is null && wrapper.TrapFailCount > 0)
                {
                    if (failureBonus is { } increment)
                    {
                        var flat = stats.FlatTrappingSuccessChance;
                        (trappingChance, limitation) = HuntingFailureBonusResolver.FreshChance(
                            trappingChance, animal.BaseTrapSuccessChance,
                            HuntingFailureBonusResolver.ReadTotal(flat?.Total?.Value, flat?.Sources?.Value?.Count),
                            wrapper.TrapFailCount, increment,
                            HuntingFailureBonusResolver.ReadTotal(stats.IncreasedTrappingSuccessChance?.Total?.Value,
                                stats.IncreasedTrappingSuccessChance?.Sources?.Value?.Count));
                    }
                    else
                    {
                        limitation = failureReason ?? "The selected trap's consecutive-failure bonus is unreadable.";
                    }
                }
                return new HuntingCycle(
                    stats.SurveyInterval?.Value,
                    stats.TrackingInterval?.Value,
                    stats.TrackingSteps?.Value,
                    stats.TrackingSuccessChance?.Value,
                    stats.TrappingInterval?.Value,
                    trappingChance,
                    RawRewardChance: null,
                    wrapper.TraplessEnabled ? null : wrapper.SelectedTrap?.Id,
                    limitation)
                {
                    RawFreshTrappingChance = animal.BaseTrapSuccessChance +
                        HuntingFailureBonusResolver.ReadTotal(stats.FlatTrappingSuccessChance?.Total?.Value, stats.FlatTrappingSuccessChance?.Sources?.Value?.Count) +
                        animal.BaseTrapSuccessChance * HuntingFailureBonusResolver.ReadTotal(stats.IncreasedTrappingSuccessChance?.Total?.Value, stats.IncreasedTrappingSuccessChance?.Sources?.Value?.Count) -
                        wrapper.TrapFailCount * failureBonus,
                    PreparationAward = huntingPreparation ? stats.Experience?.XpToAdd?.Value : null,
                    IsDiscovered = wrapper.JournalEntry?.IsDiscovered,
                    JournalLevel = wrapper.JournalEntry?.Experience?.Level,
                    RawSkipTrackingStepChance = HuntingFailureBonusResolver.ReadTotal(
                        stats.SkipTrackingStepChance?.Total?.Value, stats.SkipTrackingStepChance?.Sources?.Value?.Count),
                    RawTrappingReattemptChance = HuntingFailureBonusResolver.ReadTotal(
                        stats.TrappingReattemptChance?.Total?.Value, stats.TrappingReattemptChance?.Sources?.Value?.Count),
                    TraplessEnabled = wrapper.TraplessEnabled,
                    RawTrapPreservation = HuntingFailureBonusResolver.ReadTotal(
                        stats.PreservationChance?.Total?.Value, stats.PreservationChance?.Sources?.Value?.Count),
                    RawConsecutiveFailureBonus = failureBonus,
                    ConsecutiveFailureBonusLimitation = failureReason
                };
            }

            var incidental = animal.SurveyingProducts.Concat(wrapper?.Stats?.SurveyingProducts?.Values.Select(node => node.Value) ?? [])
                .Concat(effective ?? [])
                .Concat(animal.RareSpecies?.Items.Where(entry => entry.Weight > 0 && !HuntingRewardReader.IsQuestSpecies(entry.Species))
                    .SelectMany(entry => entry.Species.ExtraProducts) ?? []);
            foreach (var itemId in incidental.Where(product => product.Chance > 0).Select(product => product.Item.Id)
                         .Except(primary, StringComparer.Ordinal).Distinct(StringComparer.Ordinal))
                yield return Incidental(source, itemId, "Hunting survey and rare species reward timing is unavailable.");
        }
    }

    private static (double? Value, string? Reason) ReadFailureBonus(ActiveHuntingAnimal wrapper)
    {
        if (wrapper.TraplessEnabled)
            return (0, null);
        if (wrapper.SelectedTrap is not { } trap || !trap.Capabilities.TryGet<HuntingTrapCapability>(out var capability))
            return (null, "The selected trap's Hunting capability is unreadable.");
        if (capability.FailBonuses is not { } template)
            return (0, null);
        if (!HuntingActionStats.ModifiableStats.TryGetValue("FlatTrappingSuccessChance", out var flatChance) ||
            !HuntingActionStats.ModifiableStats.TryGetValue("IncreasedTrappingSuccessChance", out var increasedChance))
            return (null, "The native trapping success chance stats could not be resolved.");

        // The context anchors the detached template values. The planner never registers these values.
        var context = wrapper.Stats.RuntimeObject?.Value ?? new ContextObject();
        var modifiers = template.CreateModifiers(context);
        if (wrapper.TrapFailCount > 0 &&
            (modifiers.Global.Count != 0 || modifiers.CombatEffect.Count != 0 ||
             modifiers.Component.Any(bonus =>
                 bonus.Stat.StatsClassId != flatChance.StatsClassId ||
                 bonus.Stat.Name != flatChance.Name && bonus.Stat.Name != "DoublingChance")))
            return (null, "The active trap failure streak affects statistics the planner cannot isolate.");
        var increased = wrapper.Stats.IncreasedTrappingSuccessChance;
        return HuntingFailureBonusResolver.Resolve(
            modifiers.Component.Select(bonus => ((bonus.Stat.StatsClassId, bonus.Stat.Name), bonus.Value,
                bonus.Condition is not null || bonus.Scaling is not null)),
            (flatChance.StatsClassId, flatChance.Name), (increasedChance.StatsClassId, increasedChance.Name),
            increased?.Total?.Value, increased?.Sources?.Value?.Count);
    }

    private static string? HuntingLimitation(ActiveHuntingAnimal wrapper)
    {
        if (!wrapper.TraplessEnabled &&
            (wrapper.SelectedTrap is not { } trap || !wrapper.CompatibleTraps.Contains(trap)))
            return "No compatible trap is selected and Trapless Hunting is disabled.";
        return null;
    }

    private static IEnumerable<(TDefinition Definition, TComponent? Component, TWrapper? Wrapper)> Join<TDefinition, TComponent, TWrapper>(
        IEnumerable<TDefinition>? registry, IEnumerable<TComponent> components,
        Func<TComponent, IEnumerable<KeyValuePair<TDefinition, TWrapper>>> getWrappers, Func<TDefinition, string> id)
        where TComponent : GameComponent where TWrapper : class
    {
        var availableComponents = components.ToArray();
        var wrappers = availableComponents.SelectMany(component => getWrappers(component)
            .Select(entry => (Definition: entry.Key, Component: component, Wrapper: entry.Value))).ToArray();
        var byActivity = wrappers.ToLookup(entry => id(entry.Definition), StringComparer.Ordinal);
        var definitions = (registry ?? []).Concat(wrappers.Select(entry => entry.Definition)).DistinctBy(id, StringComparer.Ordinal);
        foreach (var definition in definitions)
        {
            var activityId = id(definition);
            if (!byActivity.Contains(activityId))
                yield return (definition, availableComponents.FirstOrDefault(), null);
            else
                foreach (var entry in byActivity[activityId])
                    yield return (definition, entry.Component, entry.Wrapper);
        }
    }

    private static GatheringActivitySnapshot Source(GameComponent? component, string skill, string activityId,
        string activityName, string itemId, RecipeRequirementGroup? requirements, bool hasWrapper, bool hidden = false) =>
        new(activityId, itemId, requirements?.AreMet != false, null, null, null, null, null)
        {
            Identity = new GatheringSourceIdentity(component?.Entity.Id, component?.Entity.DisplayName.Text ?? skill, activityName),
            HasLiveWrapper = hasWrapper,
            IsHidden = hidden,
            Prerequisites = requirements?.UnmetConditions ?? []
        };

    private static GatheringActivitySnapshot Incidental(GatheringActivitySnapshot source, string itemId, string reason) =>
        source with { ItemId = itemId, IsIncidental = true, TimingLimitation = reason };

    private static int? Doublable(int? effective, double? flat) =>
        effective is >= 0 && flat is >= 0 && flat.Value <= effective.Value && flat.Value == Math.Truncate(flat.Value)
            ? effective.Value - (int)flat.Value : null;
}
