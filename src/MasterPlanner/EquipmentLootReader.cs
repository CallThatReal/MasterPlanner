// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.CombatAreas;
using GamesByMalcs.Melvor2.Components.CombatLoot;
using GamesByMalcs.Melvor2.Components.Equipment;
using GamesByMalcs.Melvor2.Conditions;
using GamesByMalcs.Melvor2.Data.DropTables;
using GamesByMalcs.Melvor2.Data.Items;
using GamesByMalcs.Melvor2.Entities.Combat;
using GamesByMalcs.Melvor2.Random;
using Godot;
using MasterPlanner.GameIntegration;

namespace MasterPlanner;

internal static class EquipmentLootReader
{
    internal sealed record Source(string Id, string Name, string Location, EquipmentLoot.Unit Unit,
        decimal? Probability, ConditionGroup?[] Requirements, Item? Chest = null,
        ConditionGroup? OpeningRequirements = null, decimal? ChestRewardProbability = null, Enemy? Enemy = null,
        Texture2D? Portrait = null)
    {
        internal Texture2D? Artwork => Enemy?.Sprite ?? Chest?.Icon ?? Portrait;
    }

    internal static IReadOnlyDictionary<string, List<Source>> Read(Game game, bool equipmentOnly = true, bool directSourcesOnly = false)
    {
        var sources = new Dictionary<string, List<Source>>(StringComparer.Ordinal);
        foreach (var combat in game.Entities.GetAllObjects().OfType<CombatEntity>())
        foreach (var area in combat.Config.Areas)
        {
            if (area.Category?.Id == "MelvorBase:Quests" ||
                ArtisanRecipeReader.HasQuestRequirements(area.UnlockRequirements, area.DisplayRequirements))
                continue;

            if (area.EnemiesDropLoot)
            {
                var enemies = area switch
                {
                    CombatArea ordinary => ordinary.Enemies.AsEnumerable(),
                    Dungeon dungeon => dungeon.Enemies.SelectMany(group => group.Enemies.Items)
                        .Where(entry => entry.Weight > 0).Select(entry => entry.Enemy),
                    _ => []
                };
                foreach (var enemy in enemies.DistinctBy(enemy => enemy.Id))
                {
                    ConditionGroup?[] requirements =
                        [area.UnlockRequirements, area.DisplayRequirements, enemy.Requirements, enemy.DisplayRequirements];
                    if (ArtisanRecipeReader.HasQuestRequirements(requirements))
                        continue;
                    foreach (var item in DroppedItems(enemy.Drops).Where(item => !equipmentOnly || IsEquipment(item)))
                        Add(item.Id, new($"kill:{area.Id}:{enemy.Id}", enemy.DisplayName.Text, area.DisplayName.Text,
                            EquipmentLoot.Unit.Kill, directSourcesOnly ? null : DropProbability(enemy.Drops, item.Id), requirements, Enemy: enemy));
                }
            }

            if (area is not Dungeon chestDungeon)
                continue;
            foreach (var reward in DroppedItems(chestDungeon.Rewards))
            {
                if (!equipmentOnly || IsEquipment(reward))
                    Add(reward.Id, new($"completion:{area.Id}", area.DisplayName.Text, area.DisplayName.Text,
                        EquipmentLoot.Unit.DungeonCompletion, directSourcesOnly ? null : DropProbability(chestDungeon.Rewards, reward.Id),
                        [area.UnlockRequirements, area.DisplayRequirements], Portrait: reward.Icon));
            }
            if (directSourcesOnly)
                continue;
            foreach (var chest in DroppedItems(chestDungeon.Rewards))
            {
                if (!chest.Capabilities.TryGet<OpenableCapability>(out var openable) ||
                    ArtisanRecipeReader.HasQuestRequirements(openable.Requirements))
                    continue;
                var guaranteed = openable.AlwaysDrops.Where(entry => entry.Quantity > 0).Select(entry => entry.Item).ToArray();
                var table = openable.DropTable;
                var contents = guaranteed.Concat(table?.Items.Where(ValidEntry).Select(entry => entry.Item) ?? [])
                    .Where(item => !equipmentOnly || IsEquipment(item)).DistinctBy(item => item.Id);
                foreach (var item in contents)
                    Add(item.Id, new($"chest:{area.Id}:{chest.Id}", chest.DisplayName.GetPluralText(1), area.DisplayName.Text,
                        EquipmentLoot.Unit.ChestOpening,
                        EquipmentLoot.Probability(guaranteed.Any(entry => entry.Id == item.Id),
                            table is null ? [] : [ReadRoll(table, item.Id, 1)]),
                        [area.UnlockRequirements, area.DisplayRequirements], chest, openable.Requirements,
                        DropProbability(chestDungeon.Rewards, chest.Id)));
            }
        }
        return sources;

        void Add(string itemId, Source source)
        {
            if (!sources.TryGetValue(itemId, out var itemSources))
                sources[itemId] = itemSources = [];
            itemSources.Add(source);
        }
    }

    private static IEnumerable<Item> DroppedItems(CombatDrops? drops) => drops is null ? [] :
        drops.FixedItems.Where(entry => entry.MaxQuantity > 0).Select(entry => entry.Item)
            .Concat(drops.ItemTables.Where(entry => entry.Chance > 0 && entry.Table is not null)
                .SelectMany(entry => entry.Table.Items.Where(ValidEntry).Select(row => row.Item)))
            .DistinctBy(item => item.Id);

    private static decimal? DropProbability(CombatDrops drops, string itemId)
    {
        var fixedRows = drops.FixedItems.Where(entry => entry.Item.Id == itemId && entry.MaxQuantity > 0).ToArray();
        if (fixedRows.Any(entry => entry.MinQuantity > 0))
            return 1;
        if (fixedRows.Length > 0)
            return null;
        return EquipmentLoot.Probability(false, drops.ItemTables.Where(entry => entry.Table is not null)
            .Select(entry => ReadRoll(entry.Table, itemId, entry.Chance)));
    }

    private static bool ValidEntry(WeightedItemDrop entry) => entry.Weight > 0 && entry.MaxQuantity > 0;
    private static bool IsEquipment(Item item) => item.Capabilities.TryGet<EquipmentCapability>(out _);

    private static EquipmentLoot.Roll ReadRoll(IReadOnlyWeightedTable<WeightedItemDrop> table, string itemId, double activation)
    {
        var rows = table.Items.Where(entry => entry.Item.Id == itemId && ValidEntry(entry)).ToArray();
        return new(activation, rows.Sum(entry => (long)entry.Weight), table.TotalWeight,
            rows.All(entry => entry.MinQuantity > 0));
    }
}
