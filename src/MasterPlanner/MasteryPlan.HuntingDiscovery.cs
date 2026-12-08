// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.MasteryGuild;
using GamesByMalcs.Melvor2.Entities.Hunting;
using GamesByMalcs.Melvor2.Entities.Hunting.Statistics;
using Godot;
using MasterPlanner.Core;
using MasterPlanner.GameIntegration;

namespace MasterPlanner;

internal sealed partial class MasteryPlan
{
    private sealed record HuntingDiscoveryObjective(HuntingJournalComponent Journal, bool Collectables,
        HuntingAnimalSpecies? Species, double Current, double Required);
    private sealed record HuntingDiscoveryChoice(string Id, string Name, Texture2D? Icon,
        HuntingAnimal Animal, RecipeRequirementGroup? Requirements);
    private HuntingDiscoveryChoice[] _huntingDiscoveryChoices = [];
    private string? _selectedHuntingDiscovery;

    private static HuntingDiscoveryObjective? ReadHuntingDiscovery(ActiveMasteryGuildTask task)
    {
        if (task.Task is not { Goal: null, TriggerGoal: null } definition)
            return null;

        HuntingDiscoveryObjective? objective = task.ConditionGoal switch
        {
            HuntingUniqueRareSpeciesFoundCondition { Component: { } journal, Count: > 0 } rare =>
                new(journal, false, null, journal.UniqueRareSpeciesFound, rare.Count),
            HuntingUniqueCollectablesFoundCondition { Component: { } journal, Count: > 0 } collectables =>
                new(journal, true, null, journal.UniqueCollectablesFound, collectables.Count),
            HuntingAnimalSpeciesStatisticCondition { Species: { } species,
                Statistic: HuntingAnimalSpeciesTrappedStatistic { Id: "MelvorBase:HuntingAnimalSpeciesTrapped",
                    Component.Entity: HuntingEntity skill } statistic, Value: 1 }
                when ReferenceEquals(skill.Journal.SpeciesTrapped, statistic) && !HuntingRewardReader.IsQuestSpecies(species) =>
                new(skill.Journal, false, species, statistic.GetValue(species), 1),
            _ => null
        };
        return objective?.Journal.Entity is HuntingEntity hunting && ReferenceEquals(hunting.Journal, objective.Journal) &&
            hunting.MasteryGuild.ActiveTasks.TryGetValue(definition, out var assigned) && ReferenceEquals(assigned, task)
            ? objective : null;
    }

    private static Objective? ReadHuntingDiscoveryObjective(ActiveMasteryGuildTask task)
    {
        if (ReadHuntingDiscovery(task) is not { } discovery)
            return null;
        var title = task.ConditionGoal!.GetTaskDescription(false, false)
            .Replace("[b]", "", StringComparison.Ordinal).Replace("[/b]", "", StringComparison.Ordinal);
        return new(title, HuntingDiscovery: discovery);
    }

    private void RefreshHuntingDiscovery(Game game, string id, HuntingDiscoveryObjective objective, ProductionPlanView view)
    {
        var journal = objective.Journal;
        var current = objective.Collectables ? journal.UniqueCollectablesFound : objective.Species is { } species
            ? journal.SpeciesTrapped?.GetValue(species) ?? objective.Current : journal.UniqueRareSpeciesFound;
        _huntingDiscoveryChoices = ReadHuntingDiscoveryChoices(objective)
            .GroupBy(choice => choice.Id, StringComparer.Ordinal)
            .Select(sources => sources.OrderBy(choice => choice.Requirements is { AreMet: false })
                .ThenBy(choice => choice.Animal.Id, StringComparer.Ordinal).First()).ToArray();
        var keys = _huntingDiscoveryChoices.Select(choice => choice.Id).ToArray();
        var selected = Array.IndexOf(keys, _selectedHuntingDiscovery);
        if (selected < 0)
        {
            var firstAvailable = Array.FindIndex(_huntingDiscoveryChoices, choice => choice.Requirements?.AreMet != false);
            selected = _recipeSelection.Restore(id, keys, Math.Max(0, firstAvailable));
        }
        var choice = _huntingDiscoveryChoices.ElementAtOrDefault(selected);
        _selectedHuntingDiscovery = choice?.Id;
        view.RenderHuntingDiscovery(game, current, objective.Required, objective.Collectables,
            _huntingDiscoveryChoices.Select(entry => (entry.Requirements is { AreMet: false }
                ? $"{entry.Name} (Locked)" : entry.Name, entry.Icon)).ToArray(), selected,
            choice?.Animal, choice?.Requirements);
    }

    private static IEnumerable<HuntingDiscoveryChoice> ReadHuntingDiscoveryChoices(HuntingDiscoveryObjective objective)
    {
        var journal = objective.Journal;
        var journalAnimals = journal.AnimalEntries.Keys;
        // The native Collectables tab creates each location section at its first collectable,
        // before discovery state or planner eligibility can hide individual entries.
        var animals = objective.Collectables
            ? journalAnimals.Where(animal => animal.RareSpecies?.Items.Any(entry =>
                    entry.Species.ExtraProducts.Any(product => product.IsCollectable)) == true)
                .GroupBy(animal => animal.Location).SelectMany(collection => collection)
            : journalAnimals;
        foreach (var animal in animals)
        {
            if (!animal.LogToJournal || animal.RareSpecies is not { } rare || animal.BaseRareSpeciesChance <= 0 ||
                HuntingRewardReader.IsQuestAnimal(animal) || animal.DisplayRequirements?.AreMet == false ||
                animal.Location?.DisplayRequirements?.AreMet == false)
                continue;
            foreach (var entry in rare.Items)
            {
                var species = entry.Species;
                if (entry.Weight <= 0 || HuntingRewardReader.IsQuestSpecies(species))
                    continue;
                var requirements = ArtisanRecipeReader.ReadRequirements(animal.Location?.Requirements,
                    animal.Requirements, species.Requirements);
                if (!objective.Collectables)
                {
                    if ((objective.Species is null || ReferenceEquals(objective.Species, species)) &&
                        journal.SpeciesTrapped?.GetValue(species) == 0)
                        yield return new(species.Id, species.DisplayName.Text, species.Icon, animal, requirements);
                    continue;
                }
                foreach (var product in species.ExtraProducts)
                    if (product.IsCollectable && product.Quantity > 0 && product.Chance > 0 &&
                        journal.CollectablesFound.TryGetValue(product.Item, out var found) && !found)
                        yield return new(product.Item.Id, product.Item.DisplayName.GetPluralText(1),
                            product.Item.Icon, animal, requirements);
            }
        }
    }
}
