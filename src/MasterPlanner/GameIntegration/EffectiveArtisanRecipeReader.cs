// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.ArtisanAction;
using GamesByMalcs.Melvor2.Components.Experience;
using GamesByMalcs.Melvor2.Components.Toolbelt;
using GamesByMalcs.Melvor2.Core;
using GamesByMalcs.Melvor2.Entities.Beastcrafting;
using GamesByMalcs.Melvor2.Entities.Smithing;
using GamesByMalcs.Melvor2.Entities.Crafting;
using GamesByMalcs.Melvor2.Entities.Fletching;
using GamesByMalcs.Melvor2.Entities.Runecrafting;
using GamesByMalcs.Melvor2.Data.Items;
using GamesByMalcs.Melvor2.Stats.Nodes;
using MelvorModLoader;
using MasterPlanner.Core;

namespace MasterPlanner.GameIntegration;

internal static class EffectiveArtisanRecipeReader
{
    public static IReadOnlyList<EffectiveArtisanRecipeSnapshot>? Read(Game? game)
    {
        if (GameAccess.IsComputingOffline || game is not { IsSaveLoaded: true })
            return null;

        return Array.AsReadOnly(Enumerate(game).ToArray());
    }

    internal static IEnumerable<EffectiveArtisanRecipeSnapshot> Enumerate(Game game, bool excludeQuestRoutes = false,
        string? levelSkillId = null, bool includeSmithingOptimization = false, bool includeCraftingOptimization = false,
        IReadOnlySet<string>? recipeIds = null)
    {
        foreach (var entity in game.Entities.GetAllObjects())
        foreach (var component in entity.Components.Values.OfType<ArtisanActionComponent>())
        {
            var selected = component.SelectedRecipe;
            var running = component.IsStarted ? component.CreatingRecipe : null;
            var smithing = entity as SmithingEntity;
            var toolbelt = entity switch
            {
                CraftingEntity craft => craft.Toolbelt,
                FletchingEntity fletch => fletch.Toolbelt,
                RunecraftingEntity rune => rune.Toolbelt,
                BeastcraftingEntity beast => beast.Toolbelt,
                _ => null
            };
            var artisanSlots = toolbelt is null ? [] : ReadConsumableSlots(toolbelt);
            foreach (var (recipe, wrapper) in component.ActiveRecipes)
            {
                if (recipeIds is not null && !recipeIds.Contains(recipe.Id) ||
                    excludeQuestRoutes && ArtisanRecipeReader.HasQuestRequirements(recipe))
                    continue;
                var stats = toolbelt is not null ? ReadStepArtisanStats(wrapper, component, artisanSlots, entity.Id == levelSkillId) :
                    ReadStats(wrapper.Stats, smithing: smithing is not null);
                if (smithing is not null && stats is not null)
                {
                    stats = ReadSmithingSupplies(smithing, wrapper, stats);
                    if (includeSmithingOptimization)
                        stats = ReadSmithingOptimization(game, smithing, wrapper, stats);
                }
                if (includeCraftingOptimization && entity is (CraftingEntity or BeastcraftingEntity or FletchingEntity) &&
                    toolbelt is not null && stats is not null)
                    stats = ReadCraftingOptimization(game, component, toolbelt, wrapper, stats);
                if (includeCraftingOptimization && entity is RunecraftingEntity runecrafting && stats is not null)
                    stats = ReadRunecraftingOptimization(game, component, runecrafting.Toolbelt, wrapper, stats);
                yield return new EffectiveArtisanRecipeSnapshot(
                    entity.Id, recipe.Id, ReferenceEquals(wrapper, selected), ReferenceEquals(wrapper, running), stats);
            }
        }

    }

    internal static (string Id, int Quantity, double? Preservation)[] ReadSmithingConsumables(SmithingEntity skill) =>
        ReadConsumables(skill.Toolbelt);

    internal static (string Id, int Quantity, double? Preservation)[] ReadConsumables(ToolbeltComponent toolbelt) =>
        ReadConsumableSlots(toolbelt)
            .Select(slot => (slot!.Equipped!.Item.Id, slot.Quantity,
                (slot as ActiveToolbeltSlot)?.Stats?.PreservationChance?.Total?.Value)).ToArray();

    internal static IActiveToolbeltSlot[] ReadConsumableSlots(ToolbeltComponent toolbelt) =>
        toolbelt.Config.ToolbeltSlots.Select(slot => toolbelt.TryGetActiveSlot(slot, out var active) ? active : null)
            .Where(slot => slot is { Quantity: > 0, Equipped.Toolbelt.CanEquipQuantity: true, Equipped.Toolbelt.ConsumesOn.Count: > 0 })
            .OfType<IActiveToolbeltSlot>().ToArray();

    internal static EffectiveArtisanRecipeStats ReadSmithingSupplies(SmithingEntity skill, ActiveArtisanRecipe wrapper,
        EffectiveArtisanRecipeStats stats)
    {
        var slots = ReadConsumableSlots(skill.Toolbelt);
        var potions = slots.Where(slot => SmithingPotion(slot.Equipped!.Item.Id) is not null).ToArray();
        var stones = slots.Where(slot => slot.Equipped!.Item.Id == SmithingScarstoneSupply.ItemId).ToArray();
        if (potions.Length > 1 || stones.Length > 1 || slots.Length != potions.Length + stones.Length)
            return stats with { ConsumableTimingLimitation = "Uses current equipment bonuses. Depletion of this equipped setup is not estimated." };
        if (potions is [var equippedPotion] && SmithingPotion(equippedPotion.Equipped!.Item.Id) is { } effect &&
            stats.Steps >= effect.MinimumSteps)
        {
            if (equippedPotion is not ActiveToolbeltSlot potion || potion.Slot.UnlockRequirements?.AreMet == false ||
                potion.Slot.FitsType.Id != "MelvorBase:SmithingPotion" ||
                potion.Stats?.PreservationChance?.Total?.Value is not (>= 0 and <= 1 and var preservation))
                return Limited();
            stats = stats with { SmithingSupply = new(potion.Equipped!.Item.Id, potion.Quantity, preservation, effect.Skip,
                wrapper.Recipe.Category?.Id == "MelvorBase:Smelting" ? effect.SmeltingDoubling : 0, effect.MaterialPreservation) };
        }
        if (stones.Length == 0)
            return stats;

        if (stones is not [ActiveToolbeltSlot stone] || stone.Slot.UnlockRequirements?.AreMet == false ||
            stone.Slot.FitsType.Id != "MelvorBase:SmithingUtility" ||
            stone.Equipped is not { Item: { } item, Toolbelt.ConsumesOn: [GainExperienceTrigger trigger] } ||
            stone.Equipped.Toolbelt.Requirements?.AreMet == false ||
            !ReferenceEquals(trigger.Component, skill.Experience) || !trigger.Enabled || trigger.Conditions?.AreMet == false ||
            trigger.MinQuantity is not null || trigger.MaxQuantity is not null ||
            stone.Stats?.PreservationChance?.Total?.Value is not (>= 0 and <= 1 and var stonePreservation) ||
            skill.Toolbelt.GetActiveSetBonusesForItem(item).Count != 0 || wrapper.Stats is not { } native ||
            native.FlatInterval?.Total?.Value is not { } flat || native.PercentInterval?.Total?.Value is not { } percent ||
            native.Experience?.PercentXPGained?.Total?.Value is not { } xpPercent || native.Experience.XpToAdd?.Value is not (> 0 and var xp) ||
            stats.RawInterval is not (> 0 and var interval))
            return Limited();

        double Bonus(ModifierStatNodes? nodes) => nodes?.Sources?.Value?.Where(entry => ReferenceEquals(entry.Source, item))
            .Sum(entry => entry.Value) ?? double.NaN;
        var intervalBonus = Bonus(native.PercentInterval);
        var xpBonus = Bonus(native.Experience.PercentXPGained);
        var doubling = Bonus(native.DoublingChance);
        if (Math.Abs(intervalBonus + .03) > 1e-8 || Math.Abs(xpBonus - .05) > 1e-8 ||
            !double.IsFinite(intervalBonus + xpBonus + doubling) ||
            Math.Abs(doubling - (wrapper.Recipe.Category?.Id == "MelvorBase:Smelting" ? .03 : 0)) > 1e-8 ||
            xpPercent <= -1 || Math.Floor(wrapper.Recipe.BaseInterval * (1 + percent) + flat) != interval)
            return Limited();
        var ordinary = Math.Floor(wrapper.Recipe.BaseInterval * (1 + percent - intervalBonus) + flat);
        double Timer(double value) => Math.Round(value / Constants.TickInterval) * Constants.TickInterval;
        return stats with { SmithingScarstone = new(stone.Quantity, stonePreservation, Timer(ordinary), Timer(interval),
            doubling, xp * (1 + xpPercent - xpBonus) / (1 + xpPercent), xp) };

        EffectiveArtisanRecipeStats Limited() => stats with
        { ConsumableTimingLimitation = "Uses current equipment bonuses. Smithing consumable depletion could not be reconciled." };
    }

    internal static EffectiveArtisanRecipeStats ReadSmithingOptimization(Game game, SmithingEntity skill,
        ActiveArtisanRecipe wrapper, EffectiveArtisanRecipeStats stats)
    {
        if (stats.ConsumableTimingLimitation is not null || stats.Steps is not > 0 ||
            stats.RawDoubling is not (>= 0 and <= 1) || stats.RawPreservation is not (>= 0 and <= 1) ||
            stats.RawStepSkipping is not (>= 0 and <= 1) || game.Data.GetDataRegistryOutput<Item>() is not { } items)
            return stats;
        var slots = skill.Toolbelt.Config.ToolbeltSlots.Select(definition => skill.Toolbelt.TryGetActiveSlot(definition, out var slot) ? slot : null)
            .OfType<ActiveToolbeltSlot>().Where(slot => slot.Slot.UnlockRequirements?.AreMet != false).ToArray();
        var potions = new List<ProductionChainCalculator.SmithingStepSupply>();
        foreach (var id in ProductionChainCalculator.SmithingPotionIds)
        {
            if (SmithingPotion(id) is not { } effect || stats.Steps < effect.MinimumSteps ||
                !items.TryGetObjectById(id, out var item) || !item.Capabilities.TryGet<ToolbeltCapability>(out var gear) ||
                !gear.CanEquipQuantity || gear.Requirements?.AreMet == false || gear.FitsInSlot?.Id != "MelvorBase:SmithingPotion" ||
                gear.ConsumesOn is not [PerformStepTrigger trigger] || !trigger.Enabled ||
                !ReferenceEquals(trigger.Component, skill.Action) || trigger.MinRecipeSteps != effect.MinimumSteps ||
                trigger.Recipe is not null || trigger.Category is not null || trigger.Subcategory is not null ||
                trigger.Conditions?.AreMet == false || trigger.Chance is not (null or 1) || !SafeGear(item, gear))
                continue;
            var slot = slots.FirstOrDefault(slot => slot.Slot.FitsType == gear.FitsInSlot &&
                (slot.Equipped is null || SmithingPotion(slot.Equipped.Item.Id) is not null));
            if (slot is null)
                continue;
            var preservation = slot.Stats?.PreservationChance?.Total?.Value ?? 0;
            if (preservation is not (>= 0 and <= 1))
                continue;
            if (!MatchesBonuses(gear, ("SkipStepChance", effect.Skip), ("DoublingChance", effect.SmeltingDoubling),
                    ("PreservationChance", effect.MaterialPreservation)))
                continue;
            potions.Add(new(id, slot.Equipped?.Item.Id == id ? slot.Quantity : 0, preservation, effect.Skip,
                wrapper.Recipe.Category?.Id == "MelvorBase:Smelting" ? effect.SmeltingDoubling : 0, effect.MaterialPreservation));
        }

        var stone = stats.SmithingScarstone;
        if (stone is null && items.TryGetObjectById(SmithingScarstoneSupply.ItemId, out var scar) &&
            scar.Capabilities.TryGet<ToolbeltCapability>(out var scarGear) && scarGear.CanEquipQuantity &&
            scarGear.Requirements?.AreMet != false && scarGear.FitsInSlot?.Id == "MelvorBase:SmithingUtility" &&
            scarGear.ConsumesOn is [GainExperienceTrigger xpTrigger] && xpTrigger.Enabled &&
            ReferenceEquals(xpTrigger.Component, skill.Experience) && xpTrigger.MinQuantity is null && xpTrigger.MaxQuantity is null &&
            xpTrigger.Conditions?.AreMet != false && xpTrigger.Chance is null or 1 && SafeGear(scar, scarGear) &&
            MatchesBonuses(scarGear, ("PercentInterval", -.03), ("PercentXPGained", .05), ("DoublingChance", .03)) &&
            slots.FirstOrDefault(slot => slot.Slot.FitsType == scarGear.FitsInSlot && slot.Equipped is null) is { } utility &&
            (utility.Stats?.PreservationChance?.Total?.Value ?? 0) is >= 0 and <= 1 and var stonePreservation &&
            wrapper.Stats is { } native && native.FlatInterval?.Total?.Value is { } flat && native.PercentInterval?.Total?.Value is { } percent &&
            native.Experience?.PercentXPGained?.Total?.Value is > -1 and var xpPercent && native.Experience.XpToAdd?.Value is > 0 and var xp &&
            stats.RawInterval is > 0 and var interval && Math.Floor(wrapper.Recipe.BaseInterval * (1 + percent) + flat) == interval)
        {
            double Timer(double value) => Math.Round(value / Constants.TickInterval) * Constants.TickInterval;
            var assisted = Math.Floor(wrapper.Recipe.BaseInterval * (1 + percent - .03) + flat);
            if (assisted >= Constants.TickInterval)
                stone = new(0, stonePreservation, Timer(interval), Timer(assisted),
                    wrapper.Recipe.Category?.Id == "MelvorBase:Smelting" ? .03 : 0, xp, xp * (1 + xpPercent + .05) / (1 + xpPercent));
        }
        if (stats.SmithingSupply is { } equipped &&
            (potions.All(option => option.Id != equipped.Id) || wrapper.Stats is not { } current ||
                !items.TryGetObjectById(equipped.Id, out var equippedItem) ||
                !Attributed(current.SkipStepChance, equippedItem, equipped.SkipBonus) ||
                !Attributed(current.DoublingChance, equippedItem, equipped.DoublingBonus) ||
                !Attributed(current.PreservationChance, equippedItem, equipped.MaterialPreservationBonus)))
            return stats; // Do not substitute an equipped effect whose native definition could not be reconciled.
        return potions.Count == 0 && stone is null ? stats : stats with { SmithingOptimization = new(potions.AsReadOnly(), stone) };

        bool SafeGear(Item item, ToolbeltCapability gear) =>
            (!skill.Toolbelt.TryGetSetBonusesForItem(item, out var sets) || sets.Count == 0) &&
            gear.Bonuses is { Global.Count: 0, CombatEffect.Count: 0, Component.Count: > 0 } values &&
            values.Component.All(value => value.Condition is null && value.Scaling is null && value.FromContext is null &&
                (value.LocalContext switch
                {
                    ArtisanActionModifierContext scope => ReferenceEquals(scope.Component, skill.Action) &&
                        scope.Recipe is null && scope.Item is null && scope.Subcategory is null &&
                        (value.Stat.Name == "DoublingChance" ? scope.Category?.Id == "MelvorBase:Smelting" : scope.Category is null),
                    ExperienceModifierContext scope => value.Stat.Name == "PercentXPGained" && ReferenceEquals(scope.Component, skill.Experience),
                    _ => false
                }));

        static bool Attributed(ModifierStatNodes? nodes, Item item, double amount) =>
            nodes?.Sources?.Value is { } sources && nodes.Total?.Value is { } total &&
            Math.Abs(total - sources.Sum(entry => entry.Value)) <= 1e-8 &&
            Math.Abs(amount - sources.Where(entry => ReferenceEquals(entry.Source, item)).Sum(entry => entry.Value)) <= 1e-8;

        static bool MatchesBonuses(ToolbeltCapability gear, params (string Name, double Amount)[] expected)
        {
            var values = gear.Bonuses!.Component;
            return values.Count == expected.Count(entry => entry.Amount != 0) && expected.All(entry => entry.Amount == 0
                ? values.All(value => value.Stat.Name != entry.Name)
                : values.Count(value => value.Stat.Name == entry.Name && Math.Abs(value.Value - entry.Amount) < 1e-8) == 1);
        }
    }

    internal static EffectiveArtisanRecipeStats? ReadStepArtisanStats(ActiveArtisanRecipe wrapper, ArtisanActionComponent action,
        IReadOnlyList<IActiveToolbeltSlot> slots, bool levelForecast = false)
    {
        var native = wrapper.Stats;
        var stats = ReadStats(native, smithing: true);
        if (action.Entity is RunecraftingEntity && native is not null && stats is not null)
            return ReadRuneSupply(wrapper.Recipe, action, native, stats, slots, levelForecast);
        if (action.Entity is CraftingEntity crafting && native is not null && stats is not null)
            return ReadPotionAndToolSupplies(action, crafting.Toolbelt, crafting.Experience, wrapper, stats, slots);
        if (action.Entity is FletchingEntity fletching && native is not null && stats is not null)
            return ReadPotionAndToolSupplies(action, fletching.Toolbelt, fletching.Experience, wrapper, stats, slots);
        var beastcrafting = action.Entity is BeastcraftingEntity;
        EffectiveArtisanRecipeStats? WithDepletionLimitation() => stats is null ? null : stats with
        {
            ConsumableTimingLimitation = "Uses current equipment bonuses. Depletion of this equipped setup is not estimated."
        };
        if (slots.Count > 1 ||
            slots.Any(slot => slot.Equipped?.Toolbelt.ConsumesOn?.Any(trigger => trigger is not PerformStepTrigger) == true) ||
            beastcrafting && slots.Count > 0 && (slots[0] is not ActiveToolbeltSlot
            {
                Slot.FitsType.Id: "MelvorBase:BeastcraftingPotion",
                Equipped.Item.Id: { } beastPotion
            } beastSlot || !BeastcraftingPotion(beastPotion) || beastSlot.Slot.UnlockRequirements?.AreMet == false ||
                beastSlot.Equipped?.Toolbelt.Requirements?.AreMet == false))
            return WithDepletionLimitation();
        if (native is null || stats is null || slots is not [ActiveToolbeltSlot slot] ||
            slot.Equipped is not { Item: { } item, Toolbelt.ConsumesOn: [PerformStepTrigger trigger] } ||
            !ReferenceEquals(trigger.Component, action) || !trigger.Enabled || trigger.Conditions?.AreMet == false ||
            stats.Steps is not > 0 || !beastcrafting && stats.Steps < trigger.MinRecipeSteps ||
            trigger.Recipe is { } recipe && recipe != wrapper.Recipe ||
            trigger.Category is { } category && category != wrapper.Recipe.Category ||
            trigger.Subcategory is { } subcategory && subcategory != wrapper.Recipe.Subcategory)
            return stats;
        if (trigger.Chance is not (null or 1) ||
            slot.Stats?.PreservationChance?.Total?.Value is not (>= 0 and <= 1 and var preservation))
            return beastcrafting ? WithDepletionLimitation() : stats;

        // Attribute only active native modifier sources. Other trigger types and modifiers
        // require a different depletion model.
        double Bonus(ModifierStatNodes? nodes) => nodes?.Sources?.Value?
            .Where(entry => ReferenceEquals(entry.Source, item)).Sum(entry => entry.Value) ?? 0;
        var skip = Bonus(native.SkipStepChance);
        var doubling = Bonus(native.DoublingChance);
        var materialPreservation = Bonus(native.PreservationChance);
        if (skip == 0 && doubling == 0 && materialPreservation == 0)
            return stats;
        if (skip < 0 || doubling < 0 || materialPreservation < 0 ||
            beastcrafting && doubling != 0 ||
            Bonus(native.FlatSteps) != 0 || Bonus(native.FlatInterval) != 0 || Bonus(native.PercentInterval) != 0 ||
            Bonus(native.PercentIngredientCost) != 0 || Bonus(native.Experience?.FlatXPGained) != 0 ||
            Bonus(native.Experience?.PercentXPGained) != 0 ||
            native.FlatProductQuantity?.Sources?.Values.Any(node => node.Value.Any(entry => ReferenceEquals(entry.Source, item))) == true ||
            native.PercentProductQuantity?.Sources?.Values.Any(node => node.Value.Any(entry => ReferenceEquals(entry.Source, item))) == true)
            return beastcrafting ? WithDepletionLimitation() : stats;
        return stats with
        {
            SmithingSupply = new(item.Id, slot.Quantity, preservation, skip, doubling, materialPreservation)
            { ConsumesOnRecipe = stats.Steps >= trigger.MinRecipeSteps }
        };
    }

    private static EffectiveArtisanRecipeStats ReadPotionAndToolSupplies(ArtisanActionComponent action, ToolbeltComponent toolbelt, ExperienceComponent experience,
        ActiveArtisanRecipe wrapper,
        EffectiveArtisanRecipeStats stats, IReadOnlyList<IActiveToolbeltSlot> slots)
    {
        if (slots.Count == 0)
            return stats;
        var native = wrapper.Stats;
        if (native is null || stats.Steps is not > 0 || stats.RawInterval is not > 0)
            return Limited();
        var fletching = action.Entity is FletchingEntity;
        var potionSlot = fletching ? "MelvorBase:FletchingPotion" : "MelvorBase:CraftingPotion";
        var toolSlot = fletching ? "MelvorBase:FletchingTool" : "MelvorBase:CraftingTool";
        bool hasPotion = false, hasChisel = false;
        foreach (var active in slots)
        {
            if (active is not ActiveToolbeltSlot slot || slot.Slot.UnlockRequirements?.AreMet == false ||
                slot.Equipped is not { Item: { } item, Toolbelt: { } gear } ||
                gear.Requirements?.AreMet == false || toolbelt.GetActiveSetBonusesForItem(item).Count != 0 ||
                slot.Stats?.PreservationChance?.Total?.Value is not (>= 0 and <= 1 and var preservation))
                return Limited();
            double Bonus(ModifierStatNodes? nodes) => nodes?.Sources?.Value?
                .Where(entry => ReferenceEquals(entry.Source, item)).Sum(entry => entry.Value) ?? 0;
            var skip = Bonus(native.SkipStepChance);
            var doubled = Bonus(native.DoublingChance);
            var saved = Bonus(native.PreservationChance);
            if (!double.IsFinite(skip + doubled + saved) || skip < 0 || doubled < 0 || saved < 0)
                return Limited();
            if ((fletching ? FletchingPotion(item.Id) : CraftingPotion(item.Id)) && doubled == 0 && !hasPotion && slot.Slot.FitsType.Id == potionSlot &&
                gear.ConsumesOn is [PerformStepTrigger step] && ReferenceEquals(step.Component, action) &&
                step.Enabled && step.Chance is null or 1 && step.Conditions?.AreMet != false)
            {
                hasPotion = true;
                var consumes = stats.Steps >= step.MinRecipeSteps &&
                    (step.Recipe is null || step.Recipe == wrapper.Recipe) &&
                    (step.Category is null || step.Category == wrapper.Recipe.Category) &&
                    (step.Subcategory is null || step.Subcategory == wrapper.Recipe.Subcategory);
                RecipeProduct? ordinary = null;
                if (fletching && native.FlatProductQuantity?.Sources?.Values.Any(row =>
                    row.Value.Any(entry => ReferenceEquals(entry.Source, item))) == true)
                {
                    if (stats.Products is not [{ RawChance: 1 } effective] || wrapper.Recipe.Products is not [var basis] ||
                        native.FlatProductQuantity.Sources.Values is not [var sources] ||
                        native.FlatProductQuantity.Totals?.Values is not [var flat] ||
                        native.PercentProductQuantity?.Totals?.Values is not [{ Value: var percent }])
                        return Limited();
                    var bonus = sources.Value.Where(entry => ReferenceEquals(entry.Source, item)).Sum(entry => entry.Value);
                    var quantity = Math.Truncate(Math.Max(1, (basis.Quantity + flat.Value - bonus) * (1 + percent)));
                    if (bonus < 0 || quantity is not (>= 1 and <= int.MaxValue) ||
                        effective.Quantity != Math.Truncate(Math.Max(1, (basis.Quantity + flat.Value) * (1 + percent))))
                        return Limited();
                    if (quantity < effective.Quantity)
                        ordinary = effective with { Quantity = (int)quantity };
                }
                stats = stats with { SmithingSupply = new(item.Id, slot.Quantity, preservation, skip, doubled, saved)
                    { ConsumesOnRecipe = consumes, IsCrafting = !fletching, OrdinaryProduct = ordinary,
                        BoostedQuantity = ordinary is null ? null : stats.Products![0].Quantity } };
            }
            else if ((fletching
                    ? item.Id is "MelvorBase:ElkAntlerCarver" or "MelvorBase:CaribouAntlerCarver"
                    : item.Id is "MelvorBase:ElkAntlerChisel" or "MelvorBase:CaribouAntlerChisel") &&
                !hasChisel && slot.Slot.FitsType.Id == toolSlot &&
                gear.ConsumesOn is [GainExperienceTrigger xp] && ReferenceEquals(xp.Component, experience) &&
                xp.Enabled && xp.Chance is null or 1 && xp.Conditions?.AreMet != false &&
                xp.MinQuantity is null && xp.MaxQuantity is null &&
                native.Experience?.XpToAdd?.Value is >= 0 and var award && stats.RawInterval is > 0 and var interval &&
                doubled > 0 && skip == 0 && saved == 0)
            {
                hasChisel = true;
                stats = stats with { SmithingScarstone = new(slot.Quantity, preservation, interval, interval, doubled, award, award)
                    { SupplyId = item.Id, ConsumesOnRecipe = award > 0 } };
            }
            else
                return Limited();
        }
        return stats;

        EffectiveArtisanRecipeStats Limited() => ReadStats(native, smithing: true)! with
        { ConsumableTimingLimitation = "Equipped consumable depletion is unavailable for this setup." };
    }

    internal static EffectiveArtisanRecipeStats ReadCraftingOptimization(Game game, ArtisanActionComponent action, ToolbeltComponent toolbelt,
        ActiveArtisanRecipe wrapper, EffectiveArtisanRecipeStats stats)
    {
        if (stats.ConsumableTimingLimitation is not null || stats.Steps is not > 0 ||
            stats.RawStepSkipping is not (>= 0 and <= 1) || stats.RawPreservation is not (>= 0 and <= 1) ||
            stats.RawDoubling is not (>= 0 and <= 1) || stats.RawInterval is not (> 0 and var interval) ||
            wrapper.Stats?.Experience?.XpToAdd?.Value is not (>= 0 and var xp) ||
            game.Data.GetDataRegistryOutput<Item>() is not { } items)
            return stats;
        var slots = toolbelt.Config.ToolbeltSlots.Select(definition =>
            toolbelt.TryGetActiveSlot(definition, out var slot) ? slot : null).OfType<ActiveToolbeltSlot>()
            .Where(slot => slot.Slot.UnlockRequirements?.AreMet != false).ToArray();
        var potions = new List<ProductionChainCalculator.SmithingStepSupply>();
        var chisels = new List<SmithingScarstoneSupply>();
        var beastcrafting = action.Entity is BeastcraftingEntity;
        var fletching = action.Entity is FletchingEntity;
        var slotType = beastcrafting ? "BeastcraftingPotion" : fletching ? "FletchingPotion" : "CraftingPotion";
        var toolType = fletching ? "FletchingTool" : "CraftingTool";
        var experience = action.Entity switch
        {
            CraftingEntity craft => craft.Experience,
            FletchingEntity fletch => fletch.Experience,
            _ => null
        };
        string[] ids = [slotType + "P1A", slotType + "P2A", slotType + "P2B",
            "Super" + slotType + "P1A", "Super" + slotType + "P2A", "Super" + slotType + "P2B"];
        if (!beastcrafting)
            ids = fletching ? [.. ids, "ElkAntlerCarver", "CaribouAntlerCarver"] :
                [.. ids, "ElkAntlerChisel", "CaribouAntlerChisel"];

        bool Potion(string id) => beastcrafting ? BeastcraftingPotion(id) : fletching ? FletchingPotion(id) : CraftingPotion(id);
        bool Tool(string id) => fletching ? id is "MelvorBase:ElkAntlerCarver" or "MelvorBase:CaribouAntlerCarver" :
            id is "MelvorBase:ElkAntlerChisel" or "MelvorBase:CaribouAntlerChisel";
        foreach (var id in ids)
        {
            if (!items.TryGetObjectById("MelvorBase:" + id, out var item) ||
                !item.Capabilities.TryGet<ToolbeltCapability>(out var gear) || !gear.CanEquipQuantity ||
                gear.Requirements?.AreMet == false || toolbelt.TryGetSetBonusesForItem(item, out var sets) && sets.Count > 0 ||
                gear.Bonuses is not { Global.Count: 0, CombatEffect.Count: 0, Component.Count: > 0 } bonuses)
                continue;
            var potion = Potion(item.Id);
            var slot = slots.FirstOrDefault(slot => slot.Slot.FitsType == gear.FitsInSlot &&
                (slot.Equipped is null || (potion ? Potion(slot.Equipped.Item.Id) :
                    Tool(slot.Equipped.Item.Id))));
            if (slot is null || (slot.Stats?.PreservationChance?.Total?.Value ?? 0) is not (>= 0 and <= 1 and var preservation) ||
                slot.Slot.FitsType.Id != (potion ? "MelvorBase:" + slotType : "MelvorBase:" + toolType))
                continue;
            var skip = 0d; var saved = 0d; var doubled = 0d; var flatOutput = 0d;
            var valid = true;
            foreach (var modifier in bonuses.Component)
            {
                if (modifier.Condition is not null || modifier.Scaling is not null || modifier.FromContext is not null ||
                    modifier.LocalContext is not ArtisanActionModifierContext scope || !ReferenceEquals(scope.Component, action) ||
                    scope.Recipe is not null || scope.Item is not null || modifier.Value < 0 ||
                    modifier.Stat.Name is not ("SkipStepChance" or "PreservationChance" or "DoublingChance") &&
                    (!fletching || !potion || modifier.Stat.Name != "FlatProductQuantity"))
                { valid = false; break; }
                if (scope.Category is not null && scope.Category != wrapper.Recipe.Category ||
                    scope.Subcategory is not null && scope.Subcategory != wrapper.Recipe.Subcategory)
                    continue;
                if (modifier.Stat.Name == "SkipStepChance") skip += modifier.Value;
                else if (modifier.Stat.Name == "PreservationChance") saved += modifier.Value;
                else if (modifier.Stat.Name == "DoublingChance") doubled += modifier.Value;
                else flatOutput += modifier.Value;
            }
            if (!valid) continue;
            var quantity = slot.Equipped?.Item.Id == item.Id ? slot.Quantity : 0;
            if (potion && doubled == 0 && gear.ConsumesOn is [PerformStepTrigger step] && step.Enabled &&
                ReferenceEquals(step.Component, action) && step.Chance is null or 1 && step.Conditions?.AreMet != false)
            {
                var consumes = stats.Steps >= step.MinRecipeSteps &&
                    (step.Recipe is null || step.Recipe == wrapper.Recipe) &&
                    (step.Category is null || step.Category == wrapper.Recipe.Category) &&
                    (step.Subcategory is null || step.Subcategory == wrapper.Recipe.Subcategory);
                RecipeProduct? ordinary = null;
                int? boosted = null;
                if (flatOutput > 0)
                {
                    var native = wrapper.Stats!;
                    var flatTotals = native.FlatProductQuantity?.Totals?.Values;
                    var percentTotals = native.PercentProductQuantity?.Totals?.Values;
                    if (stats.Products is not [{ RawChance: 1 } effective] || wrapper.Recipe.Products is not [var basis] ||
                        flatTotals is { Count: > 1 } || percentTotals is { Count: > 1 })
                        continue;
                    var flat = flatTotals is [{ Value: var flatValue }] ? flatValue : 0;
                    var percent = percentTotals is [{ Value: var percentValue }] ? percentValue : 0;
                    var currentItem = slots.FirstOrDefault(entry => entry.Slot.FitsType == gear.FitsInSlot)?.Equipped?.Item;
                    var openingBonus = currentItem is not null && FletchingPotion(currentItem.Id)
                        ? native.FlatProductQuantity?.Sources?.Values.SelectMany(row => row.Value)
                            .Where(entry => ReferenceEquals(entry.Source, currentItem)).Sum(entry => entry.Value) ?? 0 : 0;
                    var baseQuantity = basis.Quantity + flat - openingBonus;
                    var ordinaryQuantity = Math.Truncate(Math.Max(1, baseQuantity * (1 + percent)));
                    var boostedQuantity = Math.Truncate(Math.Max(1, (baseQuantity + flatOutput) * (1 + percent)));
                    if (ordinaryQuantity is not (>= 1 and <= int.MaxValue) ||
                        boostedQuantity is not (>= 1 and <= int.MaxValue) ||
                        effective.Quantity != Math.Truncate(Math.Max(1, (basis.Quantity + flat) * (1 + percent))))
                        continue;
                    if (boostedQuantity > ordinaryQuantity)
                    {
                        ordinary = effective with { Quantity = (int)ordinaryQuantity };
                        boosted = (int)boostedQuantity;
                    }
                }
                potions.Add(new(item.Id, quantity, preservation, skip, 0, saved)
                    { IsCrafting = !beastcrafting && !fletching, ConsumesOnRecipe = consumes,
                        OrdinaryProduct = ordinary, BoostedQuantity = boosted });
            }
            else if (!potion && experience is not null && skip == 0 && saved == 0 && doubled > 0 &&
                gear.ConsumesOn is [GainExperienceTrigger trigger] && ReferenceEquals(trigger.Component, experience) && trigger.Enabled && trigger.Chance is null or 1 &&
                trigger.Conditions?.AreMet != false && trigger.MinQuantity is null && trigger.MaxQuantity is null)
                chisels.Add(new(quantity, preservation, interval, interval, doubled, xp, xp)
                    { SupplyId = item.Id, ConsumesOnRecipe = xp > 0 });
        }
        if (stats.SmithingSupply is { } equipped &&
            (!potions.Contains(equipped) || !Attributed(wrapper.Stats?.SkipStepChance, equipped.Id, equipped.SkipBonus) ||
                !Attributed(wrapper.Stats?.PreservationChance, equipped.Id, equipped.MaterialPreservationBonus)) ||
            stats.SmithingScarstone is { } chisel &&
            (!chisels.Contains(chisel) || !Attributed(wrapper.Stats?.DoublingChance, chisel.SupplyId, chisel.DoublingBonus)))
            return stats;
        return potions.Count == 0 && chisels.Count == 0 ? stats :
            stats with { SmithingOptimization = new(potions, null) { Crafting = true, Chisels = chisels } };

        bool Attributed(ModifierStatNodes? nodes, string id, double amount) =>
            amount == 0 || items.TryGetObjectById(id, out var item) && nodes?.Sources?.Value is { } sources &&
                nodes.Total?.Value is { } total && Math.Abs(total - sources.Sum(entry => entry.Value)) <= 1e-8 &&
                Math.Abs(amount - sources.Where(entry => ReferenceEquals(entry.Source, item)).Sum(entry => entry.Value)) <= 1e-8;
    }

    private static bool BeastcraftingPotion(string id) => id is
        "MelvorBase:BeastcraftingPotionP1A" or "MelvorBase:BeastcraftingPotionP2A" or "MelvorBase:BeastcraftingPotionP2B" or
        "MelvorBase:SuperBeastcraftingPotionP1A" or "MelvorBase:SuperBeastcraftingPotionP2A" or "MelvorBase:SuperBeastcraftingPotionP2B";

    private static bool FletchingPotion(string id) => id is
        "MelvorBase:FletchingPotionP1A" or "MelvorBase:FletchingPotionP2A" or "MelvorBase:FletchingPotionP2B" or
        "MelvorBase:SuperFletchingPotionP1A" or "MelvorBase:SuperFletchingPotionP2A" or "MelvorBase:SuperFletchingPotionP2B";

    private static bool CraftingPotion(string id) => id is
        "MelvorBase:CraftingPotionP1A" or "MelvorBase:CraftingPotionP2A" or "MelvorBase:CraftingPotionP2B" or
        "MelvorBase:SuperCraftingPotionP1A" or "MelvorBase:SuperCraftingPotionP2A" or "MelvorBase:SuperCraftingPotionP2B";

    private static EffectiveArtisanRecipeStats ReadRuneSupply(ArtisanRecipe recipe, ArtisanActionComponent action,
        ArtisanActionStats native, EffectiveArtisanRecipeStats stats, IReadOnlyList<IActiveToolbeltSlot> slots, bool levelForecast)
    {
        bool Applies(CreateRecipeTrigger trigger) => ReferenceEquals(trigger.Component, action) &&
            (trigger.Recipe is null || trigger.Recipe == recipe) &&
            (trigger.Category is null || trigger.Category == recipe.Category) &&
            (trigger.Subcategory is null || trigger.Subcategory == recipe.Subcategory) &&
            trigger.Conditions?.AreMet != false;

        if (slots.Count == 0)
            return stats;
        var limited = stats with
        {
            ConsumableTimingLimitation = "Uses current Runecrafting bonuses. Depletion of this equipped setup is not estimated."
        };
        if (stats.Products?.FirstOrDefault() is not { } effective || stats.RawDoubling is not >= 0)
            return limited;

        (string Id, long Quantity, double Preservation, double Flat, double Doubling, bool Consumes)? potion = null;
        (string Id, long Quantity, double Preservation, double Flat, double Doubling, bool Consumes)? tool = null;
        foreach (var slot in slots)
        {
            if (slot is not ActiveToolbeltSlot { Equipped: { Item: { } item, Toolbelt.ConsumesOn: { Count: > 0 } triggers } } active ||
                (active.Stats?.PreservationChance?.Total?.Value ?? 0) is not (>= 0 and <= 1 and var preservation) ||
                triggers.Any(trigger => trigger is not CreateRecipeTrigger creation ||
                    !ReferenceEquals(creation.Component, action) || !creation.Enabled || creation.Chance is not (null or 1)))
                return limited;

            var flatRows = native.FlatProductQuantity?.Sources?.Values.Select(row => row.Value
                .Where(source => ReferenceEquals(source.Source, item)).Sum(source => source.Value)).Distinct().ToArray();
            if (flatRows is { Length: > 1 })
                return limited;
            var flat = flatRows?.FirstOrDefault() ?? 0;
            var doubling = native.DoublingChance?.Sources?.Value?
                .Where(source => ReferenceEquals(source.Source, item)).Sum(source => source.Value) ?? 0;
            var consumes = triggers.OfType<CreateRecipeTrigger>().Any(Applies);
            var supply = (item.Id, (long)slot.Quantity, preservation, flat, doubling, consumes);
            switch (item.Id)
            {
                case "MelvorBase:MeteoriteRunegrafter" when tool is null:
                    tool = supply;
                    break;
                case "MelvorBase:RunecraftingPotionP1A" or "MelvorBase:RunecraftingPotionP2A" or "MelvorBase:RunecraftingPotionP2B" or
                     "MelvorBase:SuperRunecraftingPotionP1A" or "MelvorBase:SuperRunecraftingPotionP2A" or "MelvorBase:SuperRunecraftingPotionP2B"
                     when potion is null:
                    potion = supply;
                    break;
                default:
                    return limited;
            }
        }

        var potionFlat = potion?.Flat ?? 0;
        var toolFlat = tool?.Flat ?? 0;
        if (stats.Products is { Count: > 1 } && (potion is not null || tool is not null))
        {
            if (RunePackLots(native, recipe, stats, potionFlat + toolFlat) is not { } lots)
                return limited;
            var unassisted = lots(0);
            return stats with
            {
                RuneSupply = PackSupply(potion, potionFlat),
                RuneToolSupply = PackSupply(tool, toolFlat)
            };

            RuneOutputSupply? PackSupply((string Id, long Quantity, double Preservation, double Flat, double Doubling, bool Consumes)? entry,
                double bonus) => entry is { } slot && (slot.Consumes || slot.Flat != 0 || slot.Doubling != 0)
                ? new(slot.Id, slot.Quantity, slot.Preservation, unassisted[0], lots(bonus)[0].Quantity)
                {
                    OrdinaryProducts = unassisted, BoostedProducts = lots(bonus),
                    DoublingBonus = slot.Doubling, ConsumesOnRecipe = slot.Consumes
                } : null;
        }
        var ordinary = effective;
        var potionQuantity = effective.Quantity;
        var toolQuantity = effective.Quantity;
        if (potionFlat != 0 || toolFlat != 0)
        {
            if (stats.Products is not [{ RawChance: 1 }] || recipe.Products is not [var basis] ||
                native.FlatProductQuantity?.Totals?.Values is not [{ Value: var flat }])
                return limited;
            var percentTotals = native.PercentProductQuantity?.Totals?.Values;
            if (percentTotals is { Count: > 1 })
                return limited;
            var percent = percentTotals is [{ Value: var value }] ? value : 0;
            double Lot(double bonus) => Math.Truncate(Math.Max(1, (basis.Quantity + bonus) * (1 + percent)));
            var unassisted = flat - potionFlat - toolFlat;
            if (Lot(flat) != effective.Quantity || Lot(unassisted) is not (>= 1 and <= int.MaxValue))
                return limited;
            ordinary = effective with { Quantity = (int)Lot(unassisted) };
            potionQuantity = (int)Lot(unassisted + potionFlat);
            toolQuantity = (int)Lot(unassisted + toolFlat);
        }

        return stats with
        {
            RuneSupply = Supply(potion, potionQuantity),
            RuneToolSupply = Supply(tool, toolQuantity)
        };

        RuneOutputSupply? Supply((string Id, long Quantity, double Preservation, double Flat, double Doubling, bool Consumes)? entry,
            int boostedQuantity) => entry is { } item && (item.Flat != 0 || item.Doubling != 0 || item.Consumes)
            ? new(item.Id, item.Quantity, item.Preservation, ordinary, boostedQuantity)
            { DoublingBonus = item.Doubling, ConsumesOnRecipe = item.Consumes }
            : null;
    }

    private static Func<double, RecipeProduct[]>? RunePackLots(ArtisanActionStats native, ArtisanRecipe recipe,
        EffectiveArtisanRecipeStats stats, double equippedFlat)
    {
        if (stats.Products is not { Count: > 1 } effective || !recipe.Category.Id.EndsWith(":CombinationRunes", StringComparison.Ordinal))
            return null;
        var flat = native.FlatProductQuantity?.Totals?.Values.Select(row => row.Value).Distinct().ToArray();
        var percent = native.PercentProductQuantity?.Totals?.Values.Select(row => row.Value).Distinct().ToArray();
        if (flat is { Length: > 1 } || percent is { Length: > 1 })
            return null;
        var baseLots = recipe.Products.ToDictionary(row => row.Item.Id, row => row.Quantity);
        if (effective.Any(row => !baseLots.ContainsKey(row.ItemId)))
            return null;
        var ordinaryFlat = (flat?.FirstOrDefault() ?? 0) - equippedFlat;
        var multiplier = 1 + (percent?.FirstOrDefault() ?? 0);
        RecipeProduct[] Lots(double extra) => effective.Select(row => row with
        {
            Quantity = (int)Math.Clamp(Math.Truncate((baseLots[row.ItemId] + ordinaryFlat + extra) * multiplier), 1, int.MaxValue)
        }).ToArray();
        return Lots(equippedFlat).SequenceEqual(effective) ? Lots : null;
    }

    internal static EffectiveArtisanRecipeStats ReadRunecraftingOptimization(Game game, ArtisanActionComponent action,
        ToolbeltComponent toolbelt, ActiveArtisanRecipe wrapper, EffectiveArtisanRecipeStats stats)
    {
        if (stats.ConsumableTimingLimitation is not null || stats.Products?.FirstOrDefault() is not { } effective ||
            wrapper.Stats is not { } native || game.Data.GetDataRegistryOutput<Item>() is not { } items)
            return stats;

        const string potionSlot = "MelvorBase:RunecraftingPotion";
        const string toolSlot = "MelvorBase:RunecraftingTool";
        const string toolId = "MelvorBase:MeteoriteRunegrafter";
        var recipe = wrapper.Recipe;
        var slots = toolbelt.Config.ToolbeltSlots.Select(definition =>
            toolbelt.TryGetActiveSlot(definition, out var slot) ? slot : null).OfType<ActiveToolbeltSlot>()
            .Where(slot => slot.Slot.UnlockRequirements?.AreMet != false).ToArray();
        var candidates = new List<(string Id, int Quantity, double Preservation, double Flat, double Doubling, bool Consumes)>();
        foreach (var id in new[]
        {
            "MelvorBase:RunecraftingPotionP1A", "MelvorBase:RunecraftingPotionP2A", "MelvorBase:RunecraftingPotionP2B",
            "MelvorBase:SuperRunecraftingPotionP1A", "MelvorBase:SuperRunecraftingPotionP2A", "MelvorBase:SuperRunecraftingPotionP2B", toolId
        })
        {
            var tool = id == toolId;
            if (!items.TryGetObjectById(id, out var item) || !item.Capabilities.TryGet<ToolbeltCapability>(out var gear) ||
                !gear.CanEquipQuantity || gear.Requirements?.AreMet == false || gear.FitsInSlot?.Id != (tool ? toolSlot : potionSlot) ||
                toolbelt.TryGetSetBonusesForItem(item, out var sets) && sets.Count > 0 ||
                gear.Bonuses is not { Global.Count: 0, CombatEffect.Count: 0, Component.Count: > 0 } bonuses ||
                gear.ConsumesOn is not { Count: > 0 } triggers || triggers.Any(trigger =>
                    trigger is not CreateRecipeTrigger creation || !ReferenceEquals(creation.Component, action) ||
                    !creation.Enabled || creation.Chance is not (null or 1)))
                continue;
            var slot = slots.FirstOrDefault(slot => slot.Slot.FitsType == gear.FitsInSlot &&
                (slot.Equipped is null || (tool ? slot.Equipped.Item.Id == toolId : IsPotion(slot.Equipped.Item.Id))));
            if (slot is null || (slot.Stats?.PreservationChance?.Total?.Value ?? 0) is not (>= 0 and <= 1 and var preservation))
                continue;

            var flat = 0d;
            var doubling = 0d;
            var supported = true;
            foreach (var modifier in bonuses.Component)
            {
                if (modifier.Condition is not null || modifier.Scaling is not null || modifier.FromContext is not null ||
                    modifier.LocalContext is not ArtisanActionModifierContext scope || !ReferenceEquals(scope.Component, action) ||
                    scope.Item is not null || modifier.Value < 0 ||
                    modifier.Stat.Name != "FlatProductQuantity" && !(tool && modifier.Stat.Name == "DoublingChance"))
                { supported = false; break; }
                if (scope.Recipe is not null && scope.Recipe != recipe ||
                    scope.Category is not null && scope.Category != recipe.Category ||
                    scope.Subcategory is not null && scope.Subcategory != recipe.Subcategory)
                    continue;
                if (modifier.Stat.Name == "FlatProductQuantity") flat += modifier.Value;
                else doubling += modifier.Value;
            }
            if (!supported)
                continue;
            var consumes = triggers.OfType<CreateRecipeTrigger>().Any(trigger =>
                (trigger.Recipe is null || trigger.Recipe == recipe) &&
                (trigger.Category is null || trigger.Category == recipe.Category) &&
                (trigger.Subcategory is null || trigger.Subcategory == recipe.Subcategory) &&
                trigger.Conditions?.AreMet != false);
            if (flat != 0 || doubling != 0 || consumes)
                candidates.Add((id, slot.Equipped?.Item.Id == id ? slot.Quantity : 0, preservation, flat, doubling, consumes));
        }

        var ordinary = (stats.RuneSupply ?? stats.RuneToolSupply)?.OrdinaryProduct ?? effective;
        var proposedTool = candidates.FirstOrDefault(candidate => candidate.Id == toolId);
        if (stats.Products is { Count: > 1 })
        {
            var amounts = native.FlatProductQuantity?.Sources?.Values.Select(row => row.Value.Where(source =>
                source.Source is Item item && (item.Id == toolId || IsPotion(item.Id))).Sum(source => source.Value))
                .Distinct().ToArray();
            if (amounts is { Length: > 1 } ||
                RunePackLots(native, recipe, stats, amounts?.FirstOrDefault() ?? 0) is not { } lots)
                return stats;
            var unassisted = lots(0);
            var packPotions = candidates.Where(candidate => candidate.Id != toolId).Select(candidate =>
                new ProductionChainCalculator.SmithingStepSupply(candidate.Id, candidate.Quantity, candidate.Preservation, 0)
                {
                    ConsumesOnRecipe = candidate.Consumes, OrdinaryProduct = unassisted[0],
                    BoostedQuantity = lots(candidate.Flat)[0].Quantity,
                    OrdinaryRuneProducts = unassisted, BoostedRuneProducts = lots(candidate.Flat),
                    CombinedRuneProducts = lots(candidate.Flat + proposedTool.Flat)
                }).ToArray();
            var packTool = proposedTool.Id is not null
                ? new RuneOutputSupply(toolId, proposedTool.Quantity, proposedTool.Preservation, unassisted[0], lots(proposedTool.Flat)[0].Quantity)
                {
                    OrdinaryProducts = unassisted, BoostedProducts = lots(proposedTool.Flat),
                    DoublingBonus = proposedTool.Doubling, ConsumesOnRecipe = proposedTool.Consumes
                } : null;
            return stats with { SmithingOptimization = new(packPotions, null) { Crafting = true, Runecrafting = true, RuneTool = packTool } };
        }
        var baseQuantity = (double)ordinary.Quantity;
        var multiplier = 1d;
        if (candidates.Any(candidate => candidate.Flat != 0))
        {
            var flatTotals = native.FlatProductQuantity?.Totals?.Values;
            var percentTotals = native.PercentProductQuantity?.Totals?.Values;
            if (stats.Products is not [{ RawChance: 1 }] || recipe.Products is not [var basis] ||
                flatTotals is { Count: > 1 } || percentTotals is { Count: > 1 })
                return stats;
            var currentFlat = flatTotals is [{ Value: var flat }] ? flat : 0;
            var openingFlat = native.FlatProductQuantity?.Sources?.Values.SelectMany(row => row.Value)
                .Where(source => source.Source is Item item && (item.Id == toolId || IsPotion(item.Id)))
                .Sum(source => source.Value) ?? 0;
            multiplier = 1 + (percentTotals is [{ Value: var percent }] ? percent : 0);
            baseQuantity = basis.Quantity + currentFlat - openingFlat;
            if (Lot(0) != ordinary.Quantity || Lot(openingFlat) != effective.Quantity ||
                candidates.Any(candidate => Lot(candidate.Flat + proposedTool.Flat) is not (>= 1 and <= int.MaxValue)))
                return stats;
        }
        var potions = candidates.Where(candidate => candidate.Id != toolId).Select(candidate =>
            new ProductionChainCalculator.SmithingStepSupply(candidate.Id, candidate.Quantity, candidate.Preservation, 0)
            {
                ConsumesOnRecipe = candidate.Consumes, OrdinaryProduct = ordinary, BoostedQuantity = (int)Lot(candidate.Flat),
                CombinedRuneQuantity = (int)Lot(candidate.Flat + proposedTool.Flat)
            }).ToArray();
        var toolSupply = proposedTool.Id is not null
            ? new RuneOutputSupply(toolId, proposedTool.Quantity, proposedTool.Preservation, ordinary, (int)Lot(proposedTool.Flat))
            { DoublingBonus = proposedTool.Doubling, ConsumesOnRecipe = proposedTool.Consumes } : null;
        return stats with { SmithingOptimization = new(potions, null) { Crafting = true, Runecrafting = true, RuneTool = toolSupply } };

        double Lot(double flat) => Math.Truncate(Math.Max(1, (baseQuantity + flat) * multiplier));
        static bool IsPotion(string id) => id.StartsWith(potionSlot, StringComparison.Ordinal) ||
            id.StartsWith("MelvorBase:SuperRunecraftingPotion", StringComparison.Ordinal);
    }

    internal static (int MinimumSteps, double Skip, double SmeltingDoubling, double MaterialPreservation)? SmithingPotion(string id) =>
        id switch
        {
            "MelvorBase:SmithingPotionP1A" => (2, .05, 0, 0),
            "MelvorBase:SmithingPotionP2A" => (2, .10, 0, 0),
            "MelvorBase:SmithingPotionP2B" => (1, .05, .10, 0),
            "MelvorBase:SuperSmithingPotionP1A" => (1, .10, .10, 0),
            "MelvorBase:SuperSmithingPotionP2A" => (1, .15, .10, 0),
            "MelvorBase:SuperSmithingPotionP2B" => (1, .10, .10, .10),
            _ => null
        };

    internal static EffectiveArtisanRecipeStats? ReadStats(ArtisanActionStats? stats, bool smithing = false)
    {
        if (stats is null)
            return null;

        var itemCosts = stats.ItemCost?.Values.Select(node => ArtisanRecipeReader.ReadItem(node.Value)).ToArray();
        var currencyCosts = stats.CurrencyCost?.Values.Select(node => ArtisanRecipeReader.ReadCurrency(node.Value)).ToArray();
        var products = stats.Products?.Values.Select(node =>
        {
            var product = ArtisanRecipeReader.ReadProduct(node.Value);
            // Native artisan rewards treat a chance above one as guaranteed.
            return smithing && product.RawChance is > 1 and < double.PositiveInfinity
                ? product with { RawChance = 1 } : product;
        }).ToArray();
        return new EffectiveArtisanRecipeStats(
            itemCosts is null ? null : Array.AsReadOnly(itemCosts),
            currencyCosts is null ? null : Array.AsReadOnly(currencyCosts),
            products is null ? null : Array.AsReadOnly(products),
            stats.Interval?.Value, stats.Steps?.Value, stats.DoublingChance?.Total?.Value,
            stats.PreservationChance?.Total?.Value, stats.SkipStepChance?.Total?.Value) { SkipOnEachStep = smithing };
    }
}
