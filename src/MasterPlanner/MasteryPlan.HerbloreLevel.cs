// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2.Components.Experience;
using GamesByMalcs.Melvor2.Components.Actions;
using GamesByMalcs.Melvor2.Components.Statistics;
using GamesByMalcs.Melvor2.Entities.Herblore;
using MasterPlanner.Core;
using MasterPlanner.GameIntegration;

namespace MasterPlanner;

internal sealed partial class MasteryPlan
{
    private static IEnumerable<ProductionPlanRequest?> CaptureHerbloreLevel(FiremakingLevelRequest request, HerbloreEntity skill)
    {
        var supplies = new LevelSupplySnapshot(EffectiveArtisanRecipeReader.ReadConsumables(skill.Toolbelt));
        request.Supplies = supplies;
        request.CaptureProfileIsCurrent = () => supplies.MatchesProfile(EffectiveArtisanRecipeReader.ReadConsumables(skill.Toolbelt));
        var recipes = request.Objective.Recipes!.OfType<HerbloreRecipe>().ToDictionary(recipe => recipe.Id);
        foreach (var (definition, effective) in ProductionPlanRequestReader.ReadHerblore(request.Game, optimize: true))
        {
            if (recipes.TryGetValue(definition.RecipeId, out var recipe) &&
                skill.Action.ActiveRecipes.GetValueOrDefault(recipe)?.Stats?.Experience?.XpToAdd?.Value
                    is > 0 and < double.PositiveInfinity and var xp &&
                effective.Stats is { ItemCosts: not null, CurrencyCosts: not null, Products: { Count: 1 }, Herblore: not null,
                    RawDoubling: not null } stats &&
                stats.ConsumableTimingLimitation != "Equipped Herblore potion depletion is unavailable for this setup.")
            {
                var groups = ArtisanRecipeReader.RequirementGroups(recipe, false)
                    .Concat(ArtisanRecipeReader.RequirementGroups(recipe, true)).ToArray();
                double? unlock = 0;
                var produced = new List<ProductionChainCalculator.ProducedGate>();
                foreach (var group in groups.Where(group => !group.AreMet))
                {
                    var hasAlternatives = group.Conditions.Skip(1).Any(condition => condition.IsOr);
                    var conditions = new List<ProgressionGate>();
                    foreach (var condition in group.Conditions)
                    {
                        var projected = false;
                        if (!hasAlternatives && !condition.IsMet && condition is ItemStatisticCondition
                            { Statistic: ItemGainedStatistic statistic, Item: { } item, Value: > 0 and < long.MaxValue } itemGate &&
                            ReferenceEquals(statistic.Component, skill.Action))
                        {
                            var remaining = itemGate.Value - statistic.Values.GetValueOrDefault(item);
                            projected = remaining is > 0 and < long.MaxValue;
                            if (projected)
                                produced.Add(new(item.Id, (long)System.Math.Ceiling(remaining)));
                        }
                        conditions.Add(new(condition.IsOr, condition.IsMet || projected, condition is LevelCondition gate &&
                            ReferenceEquals(gate.Component, request.Experience) && gate.Level <= request.LevelCap
                                ? request.Experience.Table.GetXpForLevel(gate.Level) : null));
                    }
                    var threshold = Progression.UnlockXp(conditions);
                    unlock = unlock.HasValue && threshold.HasValue ? System.Math.Max(unlock.Value, threshold.Value) : null;
                }
                request.Methods.Add(new(recipe.Id, stats.Products[0].ItemId, xp, unlock, supplies.WithCapturedQuantities(stats),
                    ArtisanRecipeReader.ReadRequirements(groups)?.UnmetConditions ?? [])
                    { StepArtisan = true, OrdinaryXp = xp, ProducedGates = produced.ToArray() });
            }
            yield return null;
        }

        if (request.Methods.FirstOrDefault() is { } first)
            foreach (var step in ProductionPlanRequestReader.Capture(request.Game, new(first.ItemId, 1) { SourceSkillId = skill.Id },
                model: request.Model, additionalAcquisitionItems: request.Methods.SelectMany(method => method.Stats.ItemCosts!).Select(cost => cost.ItemId),
                additionalCurrencies: request.Methods.SelectMany(method => method.Stats.CurrencyCosts!).Select(cost => cost.CurrencyId),
                levelSupplies: (skill.Id, supplies)))
                yield return step;
    }
}
