// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.MasteryGuild;
using GamesByMalcs.Melvor2.Entities.Fishing;
using MasterPlanner.Core;

namespace MasterPlanner;

internal sealed partial class MasteryPlan
{
    private void RefreshFishingGold(Game game, ActiveMasteryGuildTask task, GatheringObjective objective, ProductionPlanView view)
    {
        if (!game.Entities.TryGetObjectById(objective.SkillId, out var entity) || entity is not FishingEntity skill)
            return;
        var (current, required) = ReadObjectiveProgress(task);
        if (MasteryCompletion.RemainingQuantity(current, required) is not { } remaining || remaining <= 0)
            return;
        var bait = FishingBaitReader.FindComponent(skill.Action);
        var chosen = SetFishingBaitChoices(view, bait);
        var snapshots = GatheringSourceReader.ReadFishingObjectives(game, skill.Action).ToArray();
        var selected = _selectedRecipe == 0 ? null : objective.Choices[_selectedRecipe - 1];
        var inputs = new List<object?> { selected?.Id, chosen?.Id, remaining };
        var candidates = new List<GatheringActivitySnapshot>();
        var options = new List<(string, Godot.Texture2D?)> { ("Recommended Route", null) };
        var inventory = new ProductionInventory(null);
        foreach (var choice in objective.Choices)
        {
            var activity = FindGatheringActivity(snapshots, objective, choice);
            options.Add((activity?.IsAvailable == false ? $"{choice.Name} (Locked)" : choice.Name, choice.Icon));
            if (activity is null || selected is not null && selected.Id != choice.Id)
                continue;
            if (bait is not null)
                activity = ApplyFishingBait(skill.Action, activity, bait, chosen);
            candidates.Add(activity);
            inputs.AddRange(ProductionChainCalculator.CaptureInputs(Target(activity), activity, inventory));
        }
        view.SetRecipeOptions(options, _selectedRecipe);
        if (_lastInputs?.SequenceEqual(inputs) == true)
            return;
        var winner = selected is null ? ProductionChainCalculator.RecommendFishingGold(candidates, remaining) :
            candidates.FirstOrDefault();
        if (winner is { } spot)
        {
            var choice = selected ?? objective.Choices.First(option => option.Id == spot.ActivityId);
            var estimate = ProductionChainCalculator.Calculate(Target(spot), spot, inventory).Expected;
            view.Render(game, new(choice.Id, remaining), estimate, false,
                "Includes fish, junk and special rewards. Rare catches can change how long the objective takes.",
                choice.Icon, false, (choice.Name, objective.Unit));
            _window?.SetDetails("");
        }
        else
        {
            view.ShowGatheringRewardUnavailable();
            _window?.SetDetails(selected is null ? "No eligible fishing spot has a verified time estimate." :
                "Effective fishing spot statistics are unavailable.");
        }
        _lastInputs = inputs;

        GatheringObjectiveTarget Target(GatheringActivitySnapshot spot) =>
            new(objective.SkillId, spot.ActivityId, remaining) { CountGoldValue = true };
    }
}
