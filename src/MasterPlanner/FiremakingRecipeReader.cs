// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Core;
using GamesByMalcs.Melvor2.Data.Items;
using GamesByMalcs.Melvor2.Components.Experience;
using GamesByMalcs.Melvor2.Components.Toolbelt;
using GamesByMalcs.Melvor2.Entities.Firemaking;
using GamesByMalcs.Melvor2.Entities.Firemaking.Triggers;
using MasterPlanner.Core;
using MasterPlanner.GameIntegration;

namespace MasterPlanner;

internal static class FiremakingRecipeReader
{
    public static IEnumerable<FiremakingRecipe> OrdinaryRecipes(FiremakingActionComponent action) =>
        action.Config.Recipes.Where(recipe => recipe.Category?.Id == "MelvorBase:Logs" &&
            recipe.Ingredients.Items.Count == 1 && recipe.Ingredients.Currencies.Count == 0 && recipe.CurrencyReward is null &&
            !ArtisanRecipeReader.HasQuestRequirements(recipe));

    internal static IEnumerable<FiremakingRecipe> LevelRecipes(FiremakingActionComponent action) =>
        action.Config.Recipes.Where(recipe => (recipe.Category?.Id is "MelvorBase:Logs" or "MelvorBase:Lanterns" or "MelvorBase:Prayer") &&
            recipe.BaseExperience > 0 && recipe.Ingredients.Items.Count == 1 && recipe.Ingredients.Currencies.Count == 0 &&
            !ArtisanRecipeReader.HasQuestRequirements(recipe));

    public static IEnumerable<(ArtisanRecipeSnapshot Definition, EffectiveArtisanRecipeSnapshot Effective)> Read(Game game, bool optimize = false, bool fireflyOnly = false, IReadOnlySet<string>? recipeIds = null)
    {
        foreach (var skill in game.Entities.GetAllObjects().OfType<FiremakingEntity>())
        {
            var action = skill.Action;
            var selected = action.SelectedRecipe;
            var running = action.IsStarted ? action.CreatingRecipe : null;
            foreach (var recipe in OrdinaryRecipes(action))
            {
                if (recipeIds is not null && !recipeIds.Contains(recipe.Id) &&
                    !action.Config.Events.Any(reward => recipeIds.Contains($"{recipe.Id}/event/{reward.Id}")))
                    continue;
                if (fireflyOnly && !action.Config.Events.Any(reward => reward.Reward.Item.Id == "MelvorBase:Firefly" &&
                    (reward.Category is null || ReferenceEquals(reward.Category, recipe.Category))))
                    continue;
                var definition = new ArtisanRecipeSnapshot(recipe.Id, recipe.DisplayName.Text,
                    Array.AsReadOnly(recipe.Ingredients.Items.Select(ArtisanRecipeReader.ReadItem).ToArray()),
                    Array.AsReadOnly(recipe.Ingredients.Currencies.Select(ArtisanRecipeReader.ReadCurrency).ToArray()),
                    Array.AsReadOnly(recipe.Products.Select(ArtisanRecipeReader.ReadProduct).ToArray()),
                    recipe.BaseInterval, 1, ArtisanRecipeReader.ReadRequirements(recipe, display: false),
                    ArtisanRecipeReader.ReadRequirements(recipe, display: true)) { SkillId = skill.Id };

                action.ActiveRecipes.TryGetValue(recipe, out var wrapper);
                EffectiveArtisanRecipeStats? effective = null;
                if (wrapper?.Stats is { } stats)
                {
                    var items = stats.ItemCost?.Values.Select(node => ArtisanRecipeReader.ReadItem(node.Value)).ToArray();
                    var currencies = stats.CurrencyCost?.Values.Select(node => ArtisanRecipeReader.ReadCurrency(node.Value)).ToArray();
                    // Read effective quantity and chance from the native recipe without attributing modifiers.
                    var products = stats.ProductChances?.Values.Select(node => ArtisanRecipeReader.ReadProduct(node.Value)).ToArray();
                    effective = ReadSupplies(skill, recipe, stats, new EffectiveArtisanRecipeStats(
                        items is null ? null : Array.AsReadOnly(items),
                        currencies is null ? null : Array.AsReadOnly(currencies),
                        products is null ? null : Array.AsReadOnly(products),
                        stats.Interval?.Value, 1, stats.DoublingChance?.Total?.Value, stats.PreservationChance?.Total?.Value, 0), optimize ? game : null);
                }

                yield return (definition, new EffectiveArtisanRecipeSnapshot(skill.Id, recipe.Id,
                    wrapper is not null && ReferenceEquals(wrapper, selected),
                    wrapper is not null && ReferenceEquals(wrapper, running), effective));
                foreach (var reward in action.Config.Events)
                {
                    if (reward.Reward.Item.Id is not ("MelvorBase:MeteoriteSightingsLog" or "MelvorBase:StarfallSightingsLog" or
                        "MelvorBase:GoldenStarfallSightingsLog" or "MelvorBase:Firefly") ||
                        reward.Category is { } category && !ReferenceEquals(category, recipe.Category))
                        continue;

                    var id = $"{recipe.Id}/event/{reward.Id}";
                    var basis = FiremakingEventYield.Read(recipe.BaseInterval, Constants.TickInterval, reward.Reward.Quantity, reward.Chance);
                    if (basis is not { } basePayout)
                        continue;
                    var eventDefinition = definition with
                    {
                        RecipeId = id,
                        Products = [new(reward.Reward.Item.Id, basePayout.Quantity, reward.Chance)],
                        RawBaseInterval = (int)Math.Round(basePayout.Milliseconds),
                        Requirements = ArtisanRecipeReader.ReadRequirements(
                            [.. ArtisanRecipeReader.RequirementGroups(recipe, display: false), reward.Requirements]),
                        IsFiremakingEventAcquisition = true
                    };
                    var eventStats = effective is { RawInterval: { } interval } &&
                        FiremakingEventYield.Read(interval, Constants.TickInterval, reward.Reward.Quantity, reward.Chance) is { } payout
                        ? effective with
                        {
                            Products = [new(reward.Reward.Item.Id, payout.Quantity, reward.Chance)],
                            RawInterval = payout.Milliseconds,
                            RawDoubling = 0,
                            SmithingOptimization = effective.SmithingOptimization is { Firemaking: { } profile } options
                                ? options with { Firemaking = profile with { EventItem = reward.Reward.Item.Id,
                                    EventQuantity = reward.Reward.Quantity, EventChance = reward.Chance } } : null,
                            FiremakingSupply = EventSupply(effective.FiremakingSupply, reward.Reward.Item.Id,
                                reward.Reward.Quantity, reward.Chance)
                        }
                        : null;
                    yield return (eventDefinition, new(skill.Id, id, false, false, eventStats));
                }
            }
        }
    }

    private static FiremakingSupplySnapshot? EventSupply(FiremakingSupplySnapshot? supply, string itemId, int quantity, double chance)
    {
        if (supply is null)
            return null;
        var phases = new List<FiremakingPhase>(supply.Phases.Count);
        foreach (var phase in supply.Phases)
        {
            if (FiremakingEventYield.Read(phase.Interval, Constants.TickInterval, quantity, chance) is not { } payout)
                return null;
            phases.Add(phase with { Interval = payout.Milliseconds, Doubling = 0,
                Products = [new(itemId, payout.Quantity, chance)] });
        }
        return supply with { Phases = phases.AsReadOnly(), EventReward = true };
    }

    internal static EffectiveArtisanRecipeStats ReadSupplies(FiremakingEntity skill, FiremakingRecipe recipe,
        FiremakingActionStats native, EffectiveArtisanRecipeStats stats, Game? optimizationGame = null)
    {
        stats = stats with { FiremakingXp = native.Experience?.XpToAdd?.Value };
        var slots = EffectiveArtisanRecipeReader.ReadConsumableSlots(skill.Toolbelt);
        var charges = new List<FiremakingCharge>(3);
        var modifiers = new List<(double Flat, double Percent, double Preservation, double Doubling)>(3);
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var blackstoneIndex = -1;
        foreach (var active in slots)
        {
            if (active.Equipped?.Item?.Id == "MelvorBase:FirefliesinaJarFiremaking")
                continue;
            if (active is not ActiveToolbeltSlot slot || slot.Slot.UnlockRequirements?.AreMet == false ||
                slot.Equipped is not { Item: { } item, Toolbelt: { } gear } ||
                gear.Requirements?.AreMet == false || !ids.Add(item.Id) ||
                skill.Toolbelt.GetActiveSetBonusesForItem(item).Count != 0 ||
                slot.Stats?.PreservationChance?.Total?.Value is not (>= 0 and <= 1 and var preservation))
                return stats;
            var potion = item.Id is "MelvorBase:FiremakingPotionP1A" or "MelvorBase:FiremakingPotionP2A" or
                "MelvorBase:FiremakingPotionP2B" or "MelvorBase:SuperFiremakingPotionP1A" or
                "MelvorBase:SuperFiremakingPotionP2A" or "MelvorBase:SuperFiremakingPotionP2B";
            var blackstone = item.Id == "MelvorBase:Blackstone";
            var tinderbox = item.Id == "MelvorBase:ShadowflameTinderbox";
            bool consumes;
            if ((potion && slot.Slot.FitsType.Id == "MelvorBase:FiremakingPotion" ||
                 blackstone && slot.Slot.FitsType.Id == "MelvorBase:FiremakingUtility") &&
                gear.ConsumesOn is [BurnRecipeTrigger burn] && ReferenceEquals(burn.Component, skill.Action) &&
                burn.Enabled && burn.Chance is null or 1 && burn.Conditions?.AreMet != false)
                consumes = (burn.Recipe is null || burn.Recipe == recipe) &&
                    (burn.Category is null || burn.Category == recipe.Category) &&
                    (burn.Subcategory is null || burn.Subcategory == recipe.Subcategory);
            else if (tinderbox && slot.Slot.FitsType.Id == "MelvorBase:FiremakingTool" &&
                gear.ConsumesOn is [GainExperienceTrigger xp] && ReferenceEquals(xp.Component, skill.Experience) &&
                xp.Enabled && xp.Chance is null or 1 && xp.Conditions?.AreMet != false &&
                xp.MinQuantity is null && xp.MaxQuantity is null)
                consumes = native.Experience?.XpToAdd?.Value > 0;
            else
                return stats;

            if (blackstone)
                blackstoneIndex = charges.Count;
            charges.Add(new(item.Id, slot.Quantity, preservation, consumes));
            modifiers.Add((Bonus(native.FlatInterval), Bonus(native.PercentInterval), Bonus(native.PreservationChance),
                Bonus(native.DoublingChance)));

            double Bonus(GamesByMalcs.Melvor2.Stats.Nodes.ModifierStatNodes? nodes) =>
                nodes?.Sources?.Value?.Where(entry => ReferenceEquals(entry.Source, item)).Sum(entry => entry.Value) ?? 0;
        }
        if (charges.Count == 0 && optimizationGame is null)
            return stats;
        if (charges.Count > 3 || native.FlatInterval?.Total?.Value is not { } flat ||
            native.PercentInterval?.Total?.Value is not { } percent ||
            Math.Floor((recipe.BaseInterval + flat) * (1 + percent)) != stats.RawInterval ||
            native.PreservationChance?.Total?.Value is not { } saved ||
            native.DoublingChance?.Total?.Value is not { } doubling)
            return stats;

        var ordinaryProducts = new List<FiremakingProduct>();
        var phases = new FiremakingPhase[1 << charges.Count];
        for (var mask = 0; mask < phases.Length; mask++)
        {
            var phaseFlat = flat;
            var phasePercent = percent;
            var phaseSaved = saved;
            var phaseDoubling = doubling;
            for (var index = 0; index < modifiers.Count; index++)
            {
                if ((mask & (1 << index)) != 0)
                    continue;
                var bonus = modifiers[index];
                phaseFlat -= bonus.Flat;
                phasePercent -= bonus.Percent;
                phaseSaved -= bonus.Preservation;
                phaseDoubling -= bonus.Doubling;
            }
            var interval = Math.Floor((recipe.BaseInterval + phaseFlat) * (1 + phasePercent));
            var rounded = Math.Round(interval / Constants.TickInterval) * Constants.TickInterval;
            if (rounded is not (> 0 and < double.PositiveInfinity))
                return stats;
            var products = new List<RecipeProduct>();
            if (stats.Products is { Count: > 0 } && native.ProductChances?.Values is { } productNodes)
            {
                var addedNodes = native.FlatProductChance?.Totals?.Values;
                var increasedNodes = native.IncreasedProductChance?.Totals?.Values;
                var sources = native.IncreasedProductChance?.Sources?.Values;
                if (productNodes.Count != recipe.Products.Count || addedNodes?.Count != productNodes.Count ||
                    increasedNodes?.Count != productNodes.Count || blackstoneIndex >= 0 && sources?.Count != productNodes.Count)
                    return stats;
                for (var index = 0; index < productNodes.Count; index++)
                {
                    var product = productNodes[index].Value;
                    var basis = recipe.Products[index];
                    if (basis.Item.Id != product.Item.Id)
                        return stats;
                    var added = addedNodes[index].Value;
                    var increased = increasedNodes[index].Value;
                    var chance = Math.Clamp(basis.Chance + added + basis.Chance * increased, 0, 1);
                    if (Math.Abs(chance - product.Chance) > 1e-8)
                        return stats;
                    if (blackstoneIndex >= 0 && (mask & (1 << blackstoneIndex)) == 0)
                        increased -= sources![index].Value.Where(entry =>
                            entry.Source is GamesByMalcs.Melvor2.Data.Items.Item item && item.Id == "MelvorBase:Blackstone")
                            .Sum(entry => entry.Value);
                    if (mask == 0)
                        ordinaryProducts.Add(new(new(product.Item.Id, product.Quantity, chance),
                            basis.Chance + added + basis.Chance * increased, basis.Chance));
                    products.Add(new(product.Item.Id, product.Quantity,
                        Math.Clamp(basis.Chance + added + basis.Chance * increased, 0, 1)));
                }
            }
            phases[mask] = new(rounded, Math.Clamp(phaseSaved, 0, 1), Math.Clamp(phaseDoubling, 0, 1), products.AsReadOnly());
        }
        if (charges.Count > 0)
            stats = stats with { FiremakingSupply = new(charges.AsReadOnly(), Array.AsReadOnly(phases)) };
        if (optimizationGame?.Data.GetDataRegistryOutput<Item>() is not { } items)
            return stats;
        var available = skill.Toolbelt.Config.ToolbeltSlots.Select(definition =>
            skill.Toolbelt.TryGetActiveSlot(definition, out var active) ? active : null).OfType<ActiveToolbeltSlot>()
            .Where(slot => slot.Slot.UnlockRequirements?.AreMet != false).ToArray();
        var options = new List<FiremakingOption>();
        foreach (var id in ProductionChainCalculator.FiremakingSupplyIds)
        {
            if (!items.TryGetObjectById(id, out var item) || !item.Capabilities.TryGet<ToolbeltCapability>(out var gear) ||
                !gear.CanEquipQuantity || gear.Requirements?.AreMet == false ||
                skill.Toolbelt.TryGetSetBonusesForItem(item, out var sets) && sets.Count > 0 ||
                gear.Bonuses is not { Global.Count: 0, CombatEffect.Count: 0, Component.Count: > 0 } bonuses)
                continue;
            var expectedSlot = id == ProductionChainCalculator.FiremakingBlackstone ? "MelvorBase:FiremakingUtility"
                : id == ProductionChainCalculator.FiremakingTinderbox ? "MelvorBase:FiremakingTool" : "MelvorBase:FiremakingPotion";
            var slot = available.FirstOrDefault(candidate => candidate.Slot.FitsType == gear.FitsInSlot &&
                candidate.Slot.FitsType.Id == expectedSlot &&
                (candidate.Equipped is null || ProductionChainCalculator.FiremakingSupplyIds.Contains(candidate.Equipped.Item.Id) ||
                    candidate.Equipped.Item.Id == "MelvorBase:FirefliesinaJarFiremaking"));
            if (slot is null || (slot.Stats?.PreservationChance?.Total?.Value ?? 0) is not (>= 0 and <= 1 and var protection))
                continue;
            bool consumes;
            if (id == ProductionChainCalculator.FiremakingTinderbox && gear.ConsumesOn is [GainExperienceTrigger xp] &&
                ReferenceEquals(xp.Component, skill.Experience) && xp.Enabled && xp.Chance is null or 1 &&
                xp.Conditions?.AreMet != false && xp.MinQuantity is null && xp.MaxQuantity is null)
                consumes = stats.FiremakingXp > 0;
            else if (id != ProductionChainCalculator.FiremakingTinderbox && gear.ConsumesOn is [BurnRecipeTrigger burn] &&
                ReferenceEquals(burn.Component, skill.Action) && burn.Enabled && burn.Chance is null or 1 &&
                burn.Conditions?.AreMet != false)
                consumes = (burn.Recipe is null || burn.Recipe == recipe) &&
                    (burn.Category is null || burn.Category == recipe.Category) &&
                    (burn.Subcategory is null || burn.Subcategory == recipe.Subcategory);
            else
                continue;
            if (bonuses.Component.Any(modifier => modifier.Condition is not null || modifier.Scaling is not null ||
                modifier.FromContext is not null || modifier.Stat.Name is not ("FlatInterval" or "PercentInterval" or
                    "PreservationChance" or "DoublingChance" or "IncreasedProductChance" or "PercentCurrencyReward")))
                continue;
            double Bonus(string name) => bonuses.Component.Where(modifier => modifier.Stat.Name == name).Sum(modifier => modifier.Value);
            options.Add(new(new(id, slot.Equipped?.Item.Id == id ? slot.Quantity : 0, protection, consumes),
                Bonus("FlatInterval"), Bonus("PercentInterval"), Bonus("PreservationChance"), Bonus("DoublingChance"),
                Bonus("IncreasedProductChance")));
        }
        if (options.Count == 0 || charges.Any(charge => !options.Any(option => option.Charge.ItemId == charge.ItemId)))
            return stats;
        var profile = new FiremakingOptimizationSnapshot(recipe.BaseInterval, Constants.TickInterval,
            flat - modifiers.Sum(modifier => modifier.Flat), percent - modifiers.Sum(modifier => modifier.Percent),
            saved - modifiers.Sum(modifier => modifier.Preservation), doubling - modifiers.Sum(modifier => modifier.Doubling),
            ordinaryProducts.AsReadOnly(), options.AsReadOnly());
        return stats with { SmithingOptimization = new([], null) { Firemaking = profile, Crafting = true } };
    }
}
