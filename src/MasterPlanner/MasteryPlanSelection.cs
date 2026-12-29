// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using System.Collections.Generic;
using System.Linq;
using MasterPlanner.Core;

namespace MasterPlanner;

internal sealed class MasteryRecipeSelection
{
    private readonly Dictionary<string, string> _recipes = new(StringComparer.Ordinal);
    internal bool UseBankedMaterials { get; set; } = true;

    internal void Remember(string objectiveId, string recipeId) => _recipes[objectiveId] = recipeId;
    internal void Forget(string objectiveId) => _recipes.Remove(objectiveId);
    internal string? Get(string objectiveId) => _recipes.GetValueOrDefault(objectiveId);

    internal int Restore(string objectiveId, IReadOnlyList<string> eligibleRecipes, int fallback)
    {
        if (_recipes.TryGetValue(objectiveId, out var recipe))
            for (var index = 0; index < eligibleRecipes.Count; index++)
                if (eligibleRecipes[index] == recipe)
                    return index;
        return fallback;
    }

    internal void Clear()
    {
        _recipes.Clear();
        UseBankedMaterials = true;
    }
}

internal static class FishingLevelCaptureProfile
{
    internal static bool CanContinue(bool samePlan, (int Level, long NativeBait) captured,
        (int Level, long NativeBait)? liveCaptureProfile) =>
        samePlan && (liveCaptureProfile is not { } live ||
            captured.Level == live.Level && (captured.NativeBait > 0) == (live.NativeBait > 0));
}

internal sealed class LevelSupplySnapshot(IReadOnlyList<(string Id, int Quantity, double? Preservation)> supplies)
{
    internal bool MatchesProfile(IReadOnlyList<(string Id, int Quantity, double? Preservation)> current) =>
        supplies.Count == current.Count && supplies.Zip(current).All(row =>
            row.First.Id == row.Second.Id && row.First.Preservation == row.Second.Preservation);

    internal void AddCacheInputs(List<object?> inputs)
    {
        inputs.Add(supplies.Count);
        foreach (var supply in supplies)
            inputs.Add(supply);
    }

    internal EffectiveArtisanRecipeStats WithCapturedQuantities(EffectiveArtisanRecipeStats stats)
    {
        if (stats.SmithingSupply is { } step && Quantity(step.Id) is { } steps)
            stats = stats with { SmithingSupply = step with { Quantity = steps } };
        if (stats.SmithingScarstone is { } stone && Quantity(stone.SupplyId) is { } stones)
            stats = stats with { SmithingScarstone = stone with { Quantity = stones } };
        if (stats.SmithingOptimization is { } profile)
            stats = stats with { SmithingOptimization = profile with { Potions = profile.Potions.Select(option =>
                Quantity(option.Id) is { } quantity ? option with { Quantity = quantity } : option).ToArray(),
                Chisels = profile.Chisels.Select(tool => Quantity(tool.SupplyId) is { } count ? tool with { Quantity = count } : tool).ToArray(),
                Catalysts = profile.Catalysts?.Select(option => Quantity(option.Supply.Id) is { } current
                    ? option with { Supply = option.Supply with { Quantity = current } } : option).ToArray(),
                RuneTool = profile.RuneTool is { } tool && Quantity(tool.Id) is { } toolCount
                    ? tool with { Quantity = toolCount } : profile.RuneTool,
                Scarstone = profile.Scarstone is { } candidate && Quantity(SmithingScarstoneSupply.ItemId) is { } count
                    ? candidate with { Quantity = count } : profile.Scarstone } };
        if (stats.RuneSupply is { } rune && Quantity(rune.Id) is { } runes)
            stats = stats with { RuneSupply = rune with { Quantity = runes } };
        if (stats.RuneToolSupply is { } runeTool && Quantity(runeTool.Id) is { } toolCharges)
            stats = stats with { RuneToolSupply = runeTool with { Quantity = toolCharges } };
        if (stats.HerbloreSupply is { } brew && Quantity(brew.Id) is { } charges)
            stats = stats with { HerbloreSupply = brew with { Quantity = charges } };
        if (stats.HerbloreCatalyst is { } catalyst && Quantity(catalyst.Id) is { } catalystCharges)
            stats = stats with { HerbloreCatalyst = catalyst with { Quantity = catalystCharges } };
        return stats;
    }

    private int? Quantity(string id)
    {
        foreach (var supply in supplies)
            if (supply.Id == id)
                return supply.Quantity;
        return null;
    }
}

internal sealed class EquipmentMastery
{
    internal enum State { Complete, Equipped, Banked, Missing, Unknown }
    internal enum Acquisition { Craft, Shop, CombatLoot, ThievingLoot, MixedLoot, Upgrade }
    internal sealed record Status(string Text, bool ReadyToEquip, RecipeRequirementGroup? Requirements, string? BankMessage);

    internal static Acquisition? StageOneAcquisition(string? itemId, bool toolbelt, bool hasExtraRequirements) =>
        toolbelt || hasExtraRequirements ? null : itemId switch
        {
            "MelvorBase:DracolithRavagerAmulet" or "MelvorBase:DracolithSpitfireAmulet" or "MelvorBase:DracolithTyrantAmulet" =>
                Acquisition.Craft,
            "MelvorBase:BasicSlayerGauntlet" => Acquisition.Shop,
            _ => null
        };

    internal static Acquisition? PlanAcquisition(string? itemId, bool toolbelt, bool hasExtraRequirements,
        Func<string, bool> hasCombatLoot, Func<string, bool>? hasUpgrade = null) =>
        hasExtraRequirements || itemId is null ? null :
        IsStageThreeItem(itemId, toolbelt) && hasUpgrade?.Invoke(itemId) == true ? Acquisition.Upgrade :
        toolbelt ? null :
        StageOneAcquisition(itemId, toolbelt, hasExtraRequirements) ?? (itemId switch
        {
            "MelvorBase:BanditBow" or "MelvorBase:PalaceScimitar" or "MelvorBase:BeastslayerGloves" or "MelvorBase:Reslinger2HCrossbow" =>
                Acquisition.ThievingLoot,
            "MelvorBase:GoldDiamondRing" => Acquisition.MixedLoot,
            _ => hasCombatLoot(itemId) ? Acquisition.CombatLoot : null
        });

    private static bool IsStageThreeItem(string id, bool toolbelt) => toolbelt
        ? id is "MelvorBase:ThugChestKey" or "MelvorBase:RanchersChestKey" or "MelvorBase:BankChestKey" or "MelvorBase:BeastChestKey"
        : id is "MelvorBase:EliteAmuletOfMelee" or "MelvorBase:EliteAmuletOfRanged" or "MelvorBase:EliteAmuletOfMagic"
            or "MelvorBase:ScorpionStingMallet" or "MelvorBase:BlackstonePlatebody" or "MelvorBase:GemDragonscaleShield"
            or "MelvorBase:RainbowStaff" or "MelvorBase:SanguineVortexStaff";

    private static readonly string[] BankMessages =
    [
        "An acquisition plan seems somewhat unnecessary.",
        "The required item has been located. It was in your bank.",
        "Estimated acquisition time: Yesterday, apparently.",
        "You've completed the shopping portion of this objective.",
        "Fortunately, your past self has already handled this.",
        "Required materials: One trip to the bank."
    ];

    private string? _bankMessage;

    internal static bool IsComplete(bool taskComplete, bool triggerMet) => taskComplete || triggerMet;

    internal static State ReadState(bool taskComplete, bool triggerMet, bool equipped, long? bankQuantity) =>
        IsComplete(taskComplete, triggerMet) ? State.Complete : equipped ? State.Equipped :
        bankQuantity is > 0 ? State.Banked : bankQuantity == 0 ? State.Missing : State.Unknown;

    internal IReadOnlyList<object?>? Refresh(string itemId, State state, RecipeRequirementGroup? requirements,
        IReadOnlyList<object?>? previousInputs, Random random, Func<List<object?>, IReadOnlyList<object?>?> acquire,
        Action clear, Action<Status> showStatus, Action complete)
    {
        if (state == State.Complete)
        {
            complete();
            return null;
        }
        var inputs = new List<object?> { itemId, state, requirements?.AreMet };
        if (requirements is { AreMet: false })
            inputs.AddRange(requirements.GetUnmetConditions());
        if (state == State.Missing)
            return acquire(inputs);
        if (previousInputs is not null && previousInputs.SequenceEqual(inputs))
            return previousInputs;

        var banked = state == State.Banked;
        var text = state switch
        {
            State.Equipped => "Item already equipped",
            State.Banked => "Item already in bank",
            _ => "Bank stock unavailable"
        };
        clear();
        showStatus(new(text, banked && requirements?.AreMet != false, requirements,
            banked ? _bankMessage ??= BankMessages[random.Next(BankMessages.Length)] : null));
        return inputs;
    }

    internal void Close() => _bankMessage = null;
}
