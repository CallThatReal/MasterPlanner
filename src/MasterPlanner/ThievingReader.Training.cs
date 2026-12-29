// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using System.Linq;
using System.Reflection;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.Toolbelt;
using GamesByMalcs.Melvor2.Components.CombatFood;
using GamesByMalcs.Melvor2.Conditions;
using GamesByMalcs.Melvor2.Components.Experience;
using GamesByMalcs.Melvor2.Core;
using GamesByMalcs.Melvor2.Data.Items;
using GamesByMalcs.Melvor2.Entities.Thieving;
using GamesByMalcs.Melvor2.Stats.Nodes;
using MasterPlanner.Core;
using MasterPlanner.GameIntegration;

namespace MasterPlanner;

internal static partial class ThievingReader
{
    private static readonly FieldInfo? NativeExperience = typeof(ExperienceComponent)
        .GetField("_experience", BindingFlags.Instance | BindingFlags.NonPublic);

    private static double? RoundTicks(double? milliseconds) =>
        ThievingTraining.RoundInterval(milliseconds, Constants.TickInterval);

    private static bool HasFiniteBoost(ThievingEntity skill) =>
        EffectiveArtisanRecipeReader.ReadConsumableSlots(skill.Toolbelt).Any(slot =>
            slot.Quantity > 0 && slot.Equipped?.Item is { } item && IsBoost(item));

    private static bool IsBoost(Item item) => item.Id.Contains("ThievingPotion", StringComparison.Ordinal) ||
        item.Id is "MelvorBase:GrapplingHook" or "MelvorBase:SnakeskinCoinbag";

    private static ThievingLockpickSupply LockpickSupply(ThievingEntity skill, Item item)
    {
        var slot = EffectiveArtisanRecipeReader.ReadConsumableSlots(skill.Toolbelt).OfType<ActiveToolbeltSlot>()
            .FirstOrDefault(slot => ReferenceEquals(slot.Equipped?.Item, item));
        return new(item.Id, skill.Toolbelt.GetEquippedQuantity(item))
        {
            Preservation = Math.Clamp(slot?.Stats?.PreservationChance?.Total?.Value ?? 0, 0, 1)
        };
    }

    internal static ThievingTraining.Method? ReadTraining(ThievingEntity skill, ThievingRecipe recipe,
        int start, int end, bool gold, Game? optimizationGame = null)
    {
        if (!skill.Action.ActiveRecipes.TryGetValue(recipe, out var wrapper))
            return null;
        var access = recipe.AccessRequirements?.Conditions.OfType<GamesByMalcs.Melvor2.Components.Toolbelt.Conditions.ToolbeltItemEquippedCondition>().ToArray() ?? [];
        var pick = access.FirstOrDefault(condition => condition.Item.Id == "MelvorBase:Lockpick");
        var picks = pick is not null && !access.Any(condition => condition != pick && condition.IsMet)
            ? LockpickSupply(skill, pick.Item) : null;
        var stats = wrapper.Stats;
        var value = gold ? ThievingRewards.WithSecondaryValue(PickpocketRewards(recipe, stats).Gold,
            SameAreaChance(skill.Action, recipe), SecondaryRewards(skill.Action, recipe, SameAreaChance(skill.Action, recipe)),
            reward => reward.Gold) : null;
        return ReadTraining(skill, recipe, stats, start, end, value, picks, optimizationGame: optimizationGame);
    }

    private static ThievingTraining.Method? ReadTraining(ThievingEntity skill, ThievingRecipe recipe, ThievingActionStats stats,
        int start, int end, decimal? gold, ThievingLockpickSupply? picks, string? itemId = null, bool doubling = true, Game? optimizationGame = null)
    {
        if (stats.Perception?.Value is not (>= 0 and < double.PositiveInfinity and var perception) ||
            stats.Experience?.XpToAdd?.Value is not (>= 0 and < double.PositiveInfinity and var xp) ||
            stats.Interval?.Value is not (> 0 and < double.PositiveInfinity and var interval) ||
            RoundTicks(stats.StunInterval?.Value) is not { } stun ||
            FishingBaitReader.Total(stats.StunAvoidanceChance) is not (>= 0 and <= 1 and var avoidStun) ||
            FishingBaitReader.Total(stats.DamageAvoidanceChance) is not (>= 0 and <= 1 and var avoidDamage))
            return null;
        var slots = EffectiveArtisanRecipeReader.ReadConsumableSlots(skill.Toolbelt).OfType<ActiveToolbeltSlot>()
            .Where(slot => slot.Quantity > 0 && slot.Equipped?.Item is { } item &&
                (IsBoost(item) ||
                 item.Id == picks?.ItemId)).ToArray();
        var items = slots.Select(slot => slot.Equipped!.Item).ToArray();
        var food = skill.Food.SelectedFood?.Item;
        var selectedFood = ReadFood(skill);
        var supplies = slots.Select((slot, index) => new ThievingTraining.Supply(items[index].Id, slot.Quantity,
            Math.Clamp(slot.Stats?.PreservationChance?.Total?.Value ?? 0, 0, 1), items[index].Id == picks?.ItemId)
        { OnXp = items[index].Id == "MelvorBase:SnakeskinCoinbag" }).ToArray();
        var maskCount = 1 << supplies.Length;
        var fullMask = maskCount - 1;
        var rates = new ThievingTraining.Rates[(end - start + 1) * maskCount * 2];
        var flat = FishingBaitReader.Total(stats.FlatStealth) ?? 0;
        var percent = FishingBaitReader.Total(stats.PercentStealth) ?? 0;
        var intervalFlat = FishingBaitReader.Total(stats.FlatInterval) ?? 0;
        var intervalPercent = FishingBaitReader.Total(stats.PercentInterval) ?? 0;
        var underSuccessFortune = FishingBaitReader.Total(stats.FlatFortuneUnderSuccess) ?? 0;
        var nativeFortune = stats.Fortune?.Value;
        var nativeSuccess = stats.SuccessChance?.Value;
        var completion = IsHeist(recipe) ? Rows(recipe.CompletionDropTable.Items) : [];
        double completionActions = 1;
        if (IsHeist(recipe))
        {
            if (stats.MaxStages?.Value is not (> 0 and <= 100_000 and var stages) ||
                FishingBaitReader.Total(stats.SkipStageChance) is not (>= 0 and <= 1 and var skip))
                return null;
            double difference = 1;
            for (var left = 1; left < stages; left++)
            {
                difference = 1 - skip * difference;
                completionActions += difference;
            }
        }
        if (NativeExperience?.GetValue(skill.Experience) is BaseExperience { DisableXpGain: true })
            xp = 0;
        var proc = SameAreaChance(skill.Action, recipe);
        var secondaries = gold.HasValue || itemId is not null ? SecondaryTargets(skill.Action, recipe, proc)
            .Select(other => (other.Recipe, other.Stats, Reward: PickpocketRewards(other.Recipe, other.Stats))).ToArray() : [];
        for (var mask = 0; mask < maskCount; mask++)
        {
            var attempt = mask == fullMask ? interval : Math.Floor((recipe.BaseInterval + intervalFlat) *
                (1 + intervalPercent - Removed(stats.PercentInterval, mask)));
            if (RoundTicks(attempt) is not (> 0 and var rounded))
                return null;
            var effectiveStunAvoidance = Math.Clamp((FishingBaitReader.Total(stats.StunAvoidanceChance) ?? avoidStun) - Removed(stats.StunAvoidanceChance, mask), 0, 1);
            var flatWithoutTools = flat - Removed(stats.FlatStealth, mask);
            var sushiStealth = Contribution(stats.FlatStealth, food);
            for (var level = start; level <= end; level++)
            for (var sushi = 0; sushi < 2; sushi++)
            {
                var current = level == skill.Experience.Level && mask == fullMask && sushi == 1;
                var stealth = Math.Max(0, Math.Floor((level + flatWithoutTools - (sushi == 0 ? sushiStealth : 0)) * (1 + percent)));
                var success = current && nativeSuccess is { } live ? live : Math.Clamp((100 + stealth) / (100 + perception), 0, 1);
                var gp = gold;
                var effectiveDamageAvoidance = Math.Clamp((FishingBaitReader.Total(stats.DamageAvoidanceChance) ?? avoidDamage) -
                    Removed(stats.DamageAvoidanceChance, mask) - (sushi == 0 ? Contribution(stats.DamageAvoidanceChance, food) : 0), 0, 1);
                var fortuneValue = nativeFortune - Removed(stats.FlatFortune, mask) -
                    (sushi == 0 ? Contribution(stats.FlatFortune, food) : 0) +
                    (success < 1 ? underSuccessFortune : 0) - (nativeSuccess < 1 ? underSuccessFortune : 0);
                decimal? quantity = null;
                decimal? receipt = null;
                if (itemId is not null || gold.HasValue && !current)
                {
                    var payout = Currency(PickpocketRewards(recipe, stats), recipe, stats, mask) with { Fortune = fortuneValue };
                    var rewards = secondaries.Select(other =>
                    {
                        var chance = current ? other.Reward.Success ?? Success(other.Stats, level, mask, sushi != 0)
                            : Success(other.Stats, level, mask, sushi != 0);
                        var fortune = FishingBaitReader.Total(other.Stats.FlatFortuneUnderSuccess) ?? 0;
                        return Currency(other.Reward, other.Recipe, other.Stats, mask) with { Success = chance,
                            Fortune = other.Reward.Fortune - Removed(other.Stats.FlatFortune, mask) -
                                (sushi == 0 ? Contribution(other.Stats.FlatFortune, food) : 0) +
                                (chance < 1 ? fortune : 0) - (other.Reward.Success < 1 ? fortune : 0) };
                    }).ToArray();
                    if (gold.HasValue)
                        gp = ThievingRewards.WithSecondaryValue(payout.Gold, proc, rewards, reward => reward.Gold);
                    if (itemId is not null)
                    {
                        quantity = ThievingRewards.WithSecondaryValue(payout.Quantity(itemId, doubling), proc, rewards,
                            reward => reward.Quantity(itemId, doubling));
                        receipt = ThievingRewards.WithSecondaryReceipt(payout.Receipt(itemId), proc, rewards, itemId);
                    }
                }
                rates[(level - start) * (2 * maskCount) + sushi * maskCount + mask] = new(success, rounded, stun,
                    effectiveStunAvoidance, effectiveDamageAvoidance, xp / completionActions, gp, quantity, receipt)
                {
                    CompletionRate = 1 / completionActions,
                    CompletionGp = gold.HasValue ? ThievingRewards.CompletionGold(completion, fortuneValue,
                        FishingBaitReader.Total(stats.DoublingChance)) ?? 0 : 0,
                    CompletionYield = itemId is null ? 0 : ThievingRewards.ItemQuantity(itemId, 1, completion, fortuneValue,
                        doubling ? FishingBaitReader.Total(stats.DoublingChance) : 0) ?? 0,
                    CompletionReceipt = itemId is null ? 0 : ThievingRewards.ItemReceiptChance(itemId, 1, completion, fortuneValue) ?? 0
                };
            }
        }
        return new(recipe.Id, start, recipe.Damage, supplies, rates)
        {
            SelectedFood = selectedFood,
            Optimization = optimizationGame is null ? null : Optimization()
        };

        ProductionChainCalculator.ThievingProfile? Optimization()
        {
            var options = ReadOptions(optimizationGame!, skill, selectedFood);
            if (options.Length == 0 || supplies.Any(supply => !supply.Required && !options.Any(option => option.Supply.Id == supply.Id)))
                return null;
            double Base(ModifierStatNodes? node) => (FishingBaitReader.Total(node) ?? 0) -
                items.Sum(item => Contribution(node, item)) - Contribution(node, food);
            ProductionChainCalculator.ThievingRewardBasis Basis(ThievingRecipe target, ThievingActionStats other)
            {
                var loot = PickpocketRewards(target, other);
                if (target.CurrencyReward is { Currency.Id: "MelvorBase:GoldPieces" } currency)
                    loot = loot with { MinimumGp = currency.MinQuantity, MaximumGp = currency.MaxQuantity };
                return new(other.Perception?.Value ?? perception, Base(other.FlatStealth),
                    Base(other.PercentStealth), Base(other.FlatFortune), Base(other.FlatFortuneUnderSuccess),
                    Base(other.FlatCurrencyReward), Base(other.PercentCurrencyReward), loot);
            }
            return new(options, Basis(recipe, stats), secondaries.Select(other => Basis(other.Recipe, other.Stats)).ToArray(),
                proc, recipe.BaseInterval + intervalFlat, Base(stats.PercentInterval), stun,
                Base(stats.StunAvoidanceChance), Base(stats.DamageAvoidanceChance), xp / completionActions,
                1 / completionActions, Constants.TickInterval, completion, gold.HasValue);
        }

        ThievingPickpocketRewards Currency(ThievingPickpocketRewards reward, ThievingRecipe target, ThievingActionStats other, int mask)
        {
            if (target.CurrencyReward is not { Currency.Id: "MelvorBase:GoldPieces" } baseReward)
                return reward;
            var flatCurrency = (FishingBaitReader.Total(other.FlatCurrencyReward) ?? 0) - Removed(other.FlatCurrencyReward, mask);
            var percentCurrency = (FishingBaitReader.Total(other.PercentCurrencyReward) ?? 0) - Removed(other.PercentCurrencyReward, mask);
            return reward with
            {
                MinimumGp = (long)Math.Max(0, Math.Floor((baseReward.MinQuantity + flatCurrency) * (1 + percentCurrency))),
                MaximumGp = (long)Math.Max(0, Math.Floor((baseReward.MaxQuantity + flatCurrency) * (1 + percentCurrency)))
            };
        }

        double Success(ThievingActionStats other, int level, int mask, bool sushi)
        {
            var localFlat = ReferenceEquals(other, stats) ? flat : FishingBaitReader.Total(other.FlatStealth) ?? 0;
            var localPercent = ReferenceEquals(other, stats) ? percent : FishingBaitReader.Total(other.PercentStealth) ?? 0;
            var raw = level + localFlat - Removed(other.FlatStealth, mask) -
                (sushi ? 0 : Contribution(other.FlatStealth, food));
            var stealth = Math.Max(0, Math.Floor(raw * (1 + localPercent)));
            return Math.Clamp((100 + stealth) / (100 + (other.Perception?.Value ?? perception)), 0, 1);
        }

        double Removed(ModifierStatNodes? node, int mask)
        {
            double value = 0;
            for (var index = 0; index < items.Length; index++)
                if ((mask & (1 << index)) == 0)
                    value += Contribution(node, items[index]);
            return value;
        }
    }

    private static ProductionChainCalculator.ThievingOption[] ReadOptions(Game game, ThievingEntity skill, ThievingTraining.Food food)
    {
        if (game.Data.GetDataRegistryOutput<Item>() is not { } items) return [];
        var slots = skill.Toolbelt.Config.ToolbeltSlots.Select(definition => skill.Toolbelt.TryGetActiveSlot(definition, out var slot) ? slot : null)
            .OfType<ActiveToolbeltSlot>().Where(slot => slot.Slot.UnlockRequirements?.AreMet != false).ToArray();
        var result = new System.Collections.Generic.List<ProductionChainCalculator.ThievingOption>();
        foreach (var id in ProductionChainCalculator.ThievingSupplyIds)
        {
            if (!items.TryGetObjectById(id, out var item)) continue;
            var effect = ProductionChainCalculator.ThievingConsumableEffect(id);
            var score = effect.Stealth / 100 + -effect.Interval * 5 + effect.StunAvoidance + effect.DamageAvoidance +
                effect.Fortune / 100 + effect.Currency;
            if (ProductionChainCalculator.IsThievingModifierFood(id))
            {
                if (!item.Capabilities.TryGet<FoodCapability>(out var capability) || skill.Food.Stats is not { } stats) continue;
                var manualHealing = Math.Max(1, Math.Floor((capability.BaseHealing +
                    (FishingBaitReader.Total(stats.FlatHealing) ?? 0)) * (1 + (FishingBaitReader.Total(stats.PercentHealing) ?? 0))));
                var healing = Math.Max(1, (int)Math.Truncate(manualHealing * (stats.AutoEatEfficiency?.Value ?? 0)));
                var template = id == food.Id ? food with { AddsStealth = true } : food with { Id = id, Stock = 0, Healing = healing, AddsStealth = true };
                result.Add(new(new(id, 0, score, food.Preservation), template));
                continue;
            }
            if (!item.Capabilities.TryGet<ToolbeltCapability>(out var gear) || !gear.CanEquipQuantity || gear.Requirements?.AreMet == false ||
                skill.Toolbelt.TryGetSetBonusesForItem(item, out var sets) && sets.Count > 0) continue;
            var eligible = slots.Where(slot => slot.Slot.FitsType.Id == ProductionChainCalculator.ThievingSlot(id) &&
                (slot.Equipped is null || ProductionChainCalculator.ThievingSupplyIds.Contains(slot.Equipped.Item.Id)));
            var selected = eligible.FirstOrDefault(slot => slot.Equipped?.Item.Id == id) ?? eligible.FirstOrDefault();
            if (selected is null || (selected.Stats?.PreservationChance?.Total?.Value ?? 0) is not (>= 0 and <= 1 and var preservation)) continue;
            result.Add(new(new(id, selected.Equipped?.Item.Id == id ? Math.Max(0, selected.Quantity) : 0, score, preservation)));
        }
        return result.ToArray();
    }

    private static double Contribution(ModifierStatNodes? node, Item? item) =>
        item is null ? 0 : node?.Sources?.Value?.Where(source => ReferenceEquals(source.Source, item))
            .Sum(source => source.Value) ?? 0;

    internal static bool HasModifierFood(ThievingEntity skill) =>
        skill.Food.SelectedFood?.Item is { } food && skill.Food.Inventory.GetQuantity(food) > 0 &&
        skill.Action.ActiveRecipes.Values.Any(recipe => Contribution(recipe.Stats.FlatStealth, food) != 0 ||
            Contribution(recipe.Stats.FlatFortune, food) != 0 || Contribution(recipe.Stats.DamageAvoidanceChance, food) != 0);

    internal static ThievingTraining.Food ReadFood(ThievingEntity skill)
    {
        var food = skill.Food.SelectedFood?.Item;
        var stats = skill.Food.Stats;
        var maximum = Math.Max(1, skill.Health.Max);
        return new(food?.Id ?? "", food is null ? 0 : skill.Food.Inventory.GetQuantity(food),
            skill.Health.Current, maximum, (int)Math.Round(maximum * (stats?.AutoEatThreshold?.Value ?? 0)),
            maximum * (stats?.AutoEatLimit?.Value ?? 0), Math.Max(1, stats?.AutoEatHealing?.Value ?? 1),
            FishingBaitReader.Total(stats?.FoodPreservationChance) ?? 0, HasModifierFood(skill));
    }

    internal static bool IsNpc(ThievingRecipe recipe) => recipe.RecipeType.Id == "MelvorBase:NPC" && recipe.Stages == 1;

    internal static int? UnlockLevel(ThievingEntity skill, ThievingRecipe recipe, int target)
    {
        var level = skill.Experience.Level;
        var table = skill.Experience.Table;
        foreach (var group in Requirements(recipe).OfType<ConditionGroup>().Where(group => !group.AreMet))
        {
            var xp = Progression.UnlockXp(group.Conditions.Select(condition => new ProgressionGate(condition.IsOr,
                condition.IsMet, condition is LevelCondition required && ReferenceEquals(required.Component, skill.Experience) &&
                    required.Level <= target ? table.GetXpForLevel(required.Level) : null)).ToArray());
            if (xp is null)
                return null;
            level = Math.Max(level, table.GetLevelFromXp(xp.Value));
        }
        return level;
    }
}
