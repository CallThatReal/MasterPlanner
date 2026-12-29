// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace MasterPlanner.Core;

public static partial class ProductionChainCalculator
{
    public sealed record LevelRecipe(string Id, string ItemId, double Xp, double? UnlockXp,
        EffectiveArtisanRecipeStats Stats, IReadOnlyList<RecipeRequirement> Prerequisites)
    {
        public bool Smithing { get; init; }
        public bool StepArtisan { get; init; }
        public bool TracksPreparationXp => Smithing || StepArtisan;
        public bool Sacrificed { get; init; }
        public double OrdinaryXp { get; init; }
        public SmithingStepSupply? SmithingSupply { get; init; }
        public IReadOnlyList<ProducedGate> ProducedGates { get; init; } = [];
    }
    public sealed record ProducedGate(string ItemId, long Quantity);
    public sealed record SmithingStepSupply(string Id, long Quantity, double Preservation, double SkipBonus,
        double DoublingBonus = 0, double MaterialPreservationBonus = 0)
    {
        public bool ConsumesOnRecipe { get; init; } = true;
        public bool IsCrafting { get; init; }
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public RecipeProduct? OrdinaryProduct { get; init; }
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public int? BoostedQuantity { get; init; }
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public int? CombinedRuneQuantity { get; init; }
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyList<RecipeProduct>? OrdinaryRuneProducts { get; init; }
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyList<RecipeProduct>? BoostedRuneProducts { get; init; }
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyList<RecipeProduct>? CombinedRuneProducts { get; init; }
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public HerblorePotionOption? BrewingPotion { get; init; }

        internal bool UsesFiniteIngredientPreservation => IsCrafting ||
            Id.StartsWith("MelvorBase:BeastcraftingPotion", StringComparison.Ordinal) ||
            Id.StartsWith("MelvorBase:SuperBeastcraftingPotion", StringComparison.Ordinal);
    }
    public sealed record LevelStep(string RecipeId, long Actions)
    {
        public double StartXp { get; init; }
        public double EndXp { get; init; }
        public IReadOnlyList<ProductionChainNode> Materials { get; init; } = [];
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public HerbloreConsumablePhase? BrewingSupply { get; init; }
        public bool Equals(LevelStep? other) => other is not null && RecipeId == other.RecipeId &&
            Actions == other.Actions && StartXp.Equals(other.StartXp) && EndXp.Equals(other.EndXp);
        public override int GetHashCode() => HashCode.Combine(RecipeId, Actions, StartXp, EndXp);
    }
    public sealed record LevelForecast(IReadOnlyList<LevelStep> Steps, ProductionChainNode Plan,
        double? BankedXp, IReadOnlyList<LevelStep> BankedSteps);

    private const int LevelStageLimit = 14;
    private const int LevelBeamWidth = 4;
    private const int LevelProbeLimit = 1_200;
    private const int BeastcraftingTimedProbeLimit = 240;
    private const int LateUnlockProbeLimit = 160;
    private const int EarlierBridgeCheckpointLimit = 2;
    private const int PreparationSizingLimit = 3;
    private sealed record LevelState(ProgressionCheckpoint<Allocations> Checkpoint, TrainingStep<long>[] Steps,
        ProductionChainNode[] Costs, TimeSpan Production, TimeSpan? Preparation)
    {
        public double Xp => Checkpoint.Xp;
        public Allocations Ledger => Checkpoint.Ledger;
        public IReadOnlyList<ProductionChainNode[]> StageCosts { get; init; } = [];
        public LevelState? Previous { get; init; }
        public PotionReservation? Reservation { get; init; }
        public bool BankFunded { get; init; }
        public bool Partial { get; init; }
        public IReadOnlyList<HerbloreConsumablePhase?> BrewingSupplies { get; init; } = [];
    }
    private sealed record PotionSplit(SmithingStepSupply Potion, long Held, string? PreparationItem = null,
        string? SecondPreparationItem = null, long FirstPreparationLimit = long.MaxValue);
    private sealed record PotionReservation(Scenario Scenario, SmithingConfiguration? Configuration,
        IReadOnlyDictionary<string, LevelRecipe> PreparationMethods, LevelRecipe Method, long Count, double? GoalXp);
    private sealed record LevelBudget(TimeSpan Production, IReadOnlyList<ProductionMaterialEstimate> Materials);
    private sealed record LevelEvaluation(Allocations Ledger, ProductionChainNode[] Costs, TimeSpan? Preparation, bool Partial = false);

    public static LevelForecast? ForecastLevel(ProductionPlanRequest request, IReadOnlyList<LevelRecipe> recipes,
        double current, double target, double cap, string? fixedRecipe = null, CancellationToken token = default,
        bool useBankedMaterials = true)
    {
        token.ThrowIfCancellationRequested();
        if (!double.IsFinite(cap) || !Progression.IsValid(current, target, cap))
            return null;
        var methods = recipes.Where(method => method.Xp is > 0 and < double.PositiveInfinity &&
            (fixedRecipe is null || method.Id == fixedRecipe)).ToArray();
        if (methods.Length == 0)
            return null;

        IReadOnlyDictionary<string, LevelRecipe> smithing =
            recipes.Where(recipe => recipe.TracksPreparationXp).ToDictionary(recipe => recipe.Id, StringComparer.Ordinal);
        var catalog = GetCatalog(request);
        var huntingScratch = NewHuntingScratch();
        var timed = new Scenario(request, catalog, false, cancellationToken: token, excludeBankedItems: !useBankedMaterials,
            huntingScratch: huntingScratch);
        var bank = useBankedMaterials ? new Scenario(request, catalog, false, cancellationToken: token, bankedOnly: true,
            huntingScratch: huntingScratch) : null;
        var herblore = request.Target.SourceSkillId == "MelvorBase:Herblore";
        var beastcrafting = request.Target.SourceSkillId == "MelvorBase:Beastcrafting";
        var firemaking = request.Target.SourceSkillId == "MelvorBase:Firemaking";
        var reuseArtisanBaseline = firemaking || herblore || beastcrafting || request.Target.SourceSkillId is "MelvorBase:Fletching" or "MelvorBase:Runecrafting";
        var cachePreparation = smithing.Count > 0 || herblore;
        var gatheringCache = cachePreparation
            ? new Dictionary<Scenario.AcquisitionEstimateKey, GatheringCalculator.Estimate>() : null;
        timed.ShareAcquisitionEstimates(gatheringCache);
        var quantiles = new Dictionary<(int Attempts, double Chance, double Confidence), int>();
        timed.CacheLevelProductionBudgets(quantiles);
        bank?.CacheLevelProductionBudgets(quantiles, cachePreparation ? timed : null);
        var start = Start(timed);
        var risk = (request.Model == CalculationModel.Expected ? .05 : .01) / LevelStageLimit;
        var unlocks = Progression.Boundaries(methods.Select(method => method.UnlockXp), current, cap);
        var budgets = new Dictionary<(string Recipe, long Count), LevelBudget?>();
        var evaluations = new Dictionary<(Scenario Scenario, SmithingConfiguration? Setup, AllocationCheckpointKey Ledger, string Recipe, long Count, double Xp, PotionSplit? Split), LevelEvaluation>();
        var preparationUnlocks = smithing.Values.Select(method => method.UnlockXp)
            .OfType<double>().Distinct().Order().ToArray();
        LevelState? banked = null;
        if (bank is not null)
            banked = Search(bank, Start(bank), cap, true, bank, out _);
        var result = Search(timed, start, target, false, bank, out var fallback);
        var resultScenario = timed;
        if (bank is not null && fixedRecipe is null)
        {
            // Stock breakpoints can crowd earlier unlock routes out of the bounded search.
            var independent = new Scenario(request, catalog, false, cancellationToken: token, excludeBankedItems: true,
                huntingScratch: huntingScratch);
            // Give the independent comparison room for its own shortages and supply balances.
            gatheringCache?.Clear();
            independent.ShareAcquisitionEstimates(gatheringCache);
            independent.CacheLevelProductionBudgets(quantiles, cachePreparation ? timed : null);
            if (Search(independent, Start(independent), target, false, null, out _) is { } baseline &&
                AddTime(baseline.Production, baseline.Preparation).HasValue)
            {
                var repriced = EvaluateRoute(baseline.Steps);
                if (repriced is not null && Better(repriced, result))
                    result = repriced;
                // If using stock changes acquisition choices, the original acquisition plan is still an option.
                if (Better(baseline, result))
                {
                    result = baseline;
                    resultScenario = independent;
                }
            }
        }
        if (result is not null && smithing.Count > 0 && fixedRecipe is null && !herblore)
            result = CompareLaterUnlocks(result, resultScenario);
        result ??= fallback;
        if (result is null && fixedRecipe is not null)
            result = Advance(timed, start, methods[0], LevelActions(start, methods[0], target), target);
        var ordinarySmithingSelected = false;
        var limitedSmithingComparison = false;
        if (recipes.Any(method => method.Stats.SmithingOptimization is not null))
            OptimizeSmithingLevel();
        result = CompareProductionReservation(result);
        var first = methods.FirstOrDefault(method => method.Id == result?.Steps.FirstOrDefault().ActivityId) ?? methods[0];
        var costs = result?.Costs ?? [];
        var production = result?.Production;
        var preparation = result?.Preparation;
        var locked = !LevelEligible(first, current, start.Ledger);
        var plan = new ProductionChainNode(ProductionMaterialKind.Item, first.ItemId, null, null, 0, null,
            null, first.Id, result?.Steps.Sum(step => step.Actions), [], production, result?.Partial == true ? null : preparation,
            result?.Partial == true ? null : AddTime(preparation, production), costs, [])
        {
            IsLocked = locked,
            Prerequisites = locked ? first.Prerequisites : [],
            HasConfidenceFallback = costs.Any(HasBudgetGap),
            SmithingPotionTiming = SmithingNote(),
            ScheduledPreparation = herblore ? preparation : null
        };
        return new(RouteSteps(result), plan, banked?.Xp, RouteSteps(banked));

        string? SmithingNote()
        {
            var note = costs.Any(cost => cost.ManualCookingSupply && (IsSmithingPotion(cost.Id) || cost.Id == SmithingScarstoneSupply.ItemId))
                ? "Suggested Smithing consumables share finite coverage across the route. Equip and refill manually. Larger estimates use bounded depletion coverage."
                : ordinarySmithingSelected && !beastcrafting ? "Suggested route uses Smithing without consumable bonuses." : null;
            return limitedSmithingComparison ? (note is null ? "" : note + " ") +
                "The consumable comparison was limited by the calculation budget." : note;
        }

        void OptimizeSmithingLevel()
        {
            var options = SmithingOptions(request, useBankedMaterials);
            if (!options.HasOptions)
                return;
            var originalMethods = methods;
            var originalPreparation = smithing;
            if (!reuseArtisanBaseline)
            {
                var ordinary = NewScenario(false);
                SetMethods(default);
                ordinary.SelectSmithingConfiguration(default);
                var ordinaryResult = Search(ordinary, Start(ordinary), target, false, null, out _);
                if (Complete(ordinaryResult) && (result is null || Better(ordinaryResult!, result)))
                {
                    result = ordinaryResult;
                    ordinarySmithingSelected = true;
                }
                if (bank is not null)
                {
                    var ordinaryBank = NewScenario(true);
                    ordinaryBank.SelectSmithingConfiguration(default);
                    var baselineBanked = Search(ordinaryBank, Start(ordinaryBank), cap, true, ordinaryBank, out _);
                    if (baselineBanked is not null && (banked is null || baselineBanked.Xp > banked.Xp))
                        banked = baselineBanked;
                }
            }
            if (result is not { Steps.Length: > 0 } incumbent)
            {
                methods = originalMethods;
                smithing = originalPreparation;
                return;
            }

            // Every candidate starts from its own transaction and compares the full retained route.
            // The best completed setup gets another bounded progression search if budget remains.
            var work = OptionalSearchLimit.Adaptive(token);
            var scenario = NewScenario(false);
            scenario.OptionalCookingWork = work;
            var horizon = incumbent.Steps.Sum(step => (double)step.Actions);
            var steps = incumbent.Steps.Sum(step => (double)step.Actions *
                (originalMethods.First(method => method.Id == step.ActivityId).Stats.Steps ?? 1));
            foreach (var node in incumbent.Costs)
            {
                var prep = SmithingHorizon(request, node);
                horizon += prep.Crafts;
                steps += prep.Steps;
            }
            var route = incumbent.Steps;
            var bankRoute = banked?.Steps;
            SmithingConfiguration? winner = null;
            SmithingConfiguration? bestOwned = null;
            var started = new HashSet<(string?, string?, bool, bool)>();
            work.Resume();
            try
            {
                // The baseline already ran a full progression search.
                // Compare the unassisted route under the optional budget only when equipped.
                if (reuseArtisanBaseline && options.Equipped.Any(supply => supply.Equipped > 0))
                {
                    SetMethods(default);
                    scenario.SelectSmithingConfiguration(default);
                    try
                    {
                        var ordinary = Replay(scenario, Start(scenario), route, target);
                        if (Complete(ordinary) && Better(ordinary!, incumbent))
                            incumbent = result = ordinary!;
                    }
                    catch (OptionalSearchLimit.Exhausted) { }
                }
                result = CompareOptional(incumbent, options.Candidates(steps, horizon,
                    (id, limit) =>
                    {
                        scenario.SelectSmithingConfiguration(default);
                        return scenario.CookingBankProduction(id, limit, risk);
                    }, scenario.CookingProcurementBatchSizes, () => bestOwned).Select<SmithingConfiguration, Func<LevelState, LevelState?>>(setup => best =>
                    {
                        token.ThrowIfCancellationRequested();
                        work.Candidates++;
                        var procurement = options.NeedsProcurement(setup);
                        var extension = procurement && !started.Add((setup.Potion, setup.Tool, setup.Stones > 0, setup.Blackstones > 0));
                        if (extension && !work.TryBeginCandidate(true, .1))
                            return null;
                        var funded = scenario.SmithingProcurement(options, setup, risk);
                        if (funded.Preparation is not { } duration)
                        {
                            if (extension) work.EndCandidate(false, false);
                            return null;
                        }
                        SetMethods(setup);
                        scenario.SelectSmithingConfiguration(setup);
                        var rows = CookingSupplyRows(options.Supplies(setup), options.Equipped, funded.Costs, request.Inventory).ToArray();
                        var opening = new LevelState(new(Math.Min(cap, current + PreparationXp(funded.Costs, true)), funded.Ledger), [], rows, TimeSpan.Zero, duration);
                        var candidate = options.Crafting && opening.Xp >= target
                            ? opening with { Steps = [new(route[0].ActivityId, 0, current, opening.Xp)], StageCosts = [[]] }
                            : Replay(scenario, opening, route, target);
                        // A supply can change the best training recipe. Check a small set of
                        // direct alternatives before choosing which configuration to re-search.
                        try
                        {
                            foreach (var method in methods.Where(method => LevelEligible(method, opening.Xp, opening.Ledger))
                                .OrderByDescending(method => method.Xp / Math.Max(1, method.Stats.RawInterval.GetValueOrDefault() * method.Stats.Steps.GetValueOrDefault(1)))
                                .Take(herblore ? 2 : 4))
                            {
                                if (Advance(scenario, opening, method, LevelActions(opening, method, target), target) is { } direct &&
                                    Complete(direct) && Better(direct, candidate))
                                    candidate = direct;
                            }
                        }
                        catch (OptionalSearchLimit.Exhausted) { }
                        var improved = Complete(candidate) && Better(candidate!, best);
                        if (extension) work.EndCandidate(Complete(candidate), improved);
                        if (improved)
                        {
                            winner = setup;
                            if (!procurement) bestOwned = setup;
                        }
                        if (!procurement && bestOwned is null && Complete(candidate) && Elapsed(candidate!) == Elapsed(best))
                            bestOwned = setup;
                        if (!procurement && bankRoute is { Length: > 0 } && bank is not null && duration == TimeSpan.Zero)
                        {
                            var reserve = NewScenario(true);
                            reserve.OptionalCookingWork = work;
                            reserve.SelectSmithingConfiguration(setup);
                            try
                            {
                                var bankCandidate = Replay(reserve, opening, bankRoute, null);
                                if (bankCandidate is not null && (banked is null || bankCandidate.Xp > banked.Xp))
                                    banked = bankCandidate;
                            }
                            catch (OptionalSearchLimit.Exhausted) { }
                        }
                        return improved ? WithSupplyRows(candidate!, rows) : null;
                    }), state => Complete(state) ? Elapsed(state) : TimeSpan.MaxValue);
                if (!herblore && !firemaking && winner is { } selected && !work.IsExhausted)
                {
                    var funded = scenario.SmithingProcurement(options, selected, risk);
                    if (funded.Preparation is { } duration)
                    {
                        SetMethods(selected);
                        scenario.SelectSmithingConfiguration(selected);
                        var rows = CookingSupplyRows(options.Supplies(selected), options.Equipped, funded.Costs, request.Inventory).ToArray();
                        var opening = new LevelState(new(Math.Min(cap, current + PreparationXp(funded.Costs, true)), funded.Ledger), [], rows, TimeSpan.Zero, duration);
                        var reranked = Search(scenario, opening, target, false, null, out _);
                        if (Complete(reranked) && Better(reranked!, result))
                            result = WithSupplyRows(reranked!, rows);
                    }
                }
            }
            catch (OptionalSearchLimit.Exhausted) { }
            finally
            {
                work.Pause();
                limitedSmithingComparison = work.IsExhausted || work.Measurement().Deferred > 0;
                methods = originalMethods;
                smithing = originalPreparation;
            }

            bool Complete(LevelState? state) => state is { Preparation: not null, Partial: false, Steps.Length: > 0 } && state.Xp >= target &&
                !state.Costs.Any(HasBudgetGap) && !state.Costs.Any(HasFundingGap);

            Scenario NewScenario(bool onlyBank)
            {
                var candidate = new Scenario(request, catalog, false, cancellationToken: token,
                    bankedOnly: onlyBank, excludeBankedItems: !useBankedMaterials, huntingScratch: huntingScratch);
                candidate.ShareAcquisitionEstimates(gatheringCache);
                candidate.CacheLevelProductionBudgets(quantiles, timed);
                return candidate;
            }

            void SetMethods(SmithingConfiguration setup)
            {
                methods = originalMethods.Select(method => WithSmithingConfiguration(method, setup)).ToArray();
                smithing = originalPreparation.ToDictionary(entry => entry.Key, entry => WithSmithingConfiguration(entry.Value, setup), StringComparer.Ordinal);
                preparationUnlocks = smithing.Values.Select(method => method.UnlockXp).OfType<double>().Distinct().Order().ToArray();
                budgets.Clear();
            }

            LevelState? Replay(Scenario candidate, LevelState state, IReadOnlyList<TrainingStep<long>> route, double? goal)
            {
                foreach (var step in route)
                {
                    token.ThrowIfCancellationRequested();
                    var method = methods.FirstOrDefault(method => method.Id == step.ActivityId);
                    var end = goal is null ? step.EndXp : Math.Min(goal.Value, step.EndXp);
                    if (herblore && state.Xp >= end)
                        continue;
                    if (method is null || !LevelEligible(method, state.Xp, state.Ledger))
                        return null;
                    if (state.Xp >= end)
                        continue;
                    var count = goal is null ? step.Actions : LevelActions(state, method, end);
                    if (Advance(candidate, state, method, count, goal is null ? null : end) is not { Preparation: not null } next)
                        return null;
                    state = next;
                }
                return state;
            }

            static LevelState WithSupplyRows(LevelState state, ProductionChainNode[] rows) =>
                state.StageCosts.Count > 0 ? state with
                { StageCosts = [rows.Concat(state.StageCosts[0]).ToArray(), .. state.StageCosts.Skip(1)] } : state;
        }

        static LevelStep[] RouteSteps(LevelState? state) => state?.Steps.Select((step, index) =>
            new LevelStep(step.ActivityId, step.Actions) { StartXp = step.StartXp, EndXp = step.EndXp,
                Materials = state.StageCosts.ElementAtOrDefault(index) ?? [], BrewingSupply = state.BrewingSupplies.ElementAtOrDefault(index) }).ToArray() ?? [];

        LevelState Start(Scenario scenario) => new(new(current, scenario.LevelLedger), [], [], TimeSpan.Zero, TimeSpan.Zero);

        long LevelActions(LevelState state, LevelRecipe method, double goal) =>
            ScarstoneActions(method, state.Ledger, state.Xp, goal);

        LevelState? EvaluateRoute(IReadOnlyList<TrainingStep<long>> steps)
        {
            var state = start;
            foreach (var step in steps)
            {
                token.ThrowIfCancellationRequested();
                var method = methods.FirstOrDefault(method => method.Id == step.ActivityId);
                if (method is null || !LevelEligible(method, state.Xp, state.Ledger) ||
                    Advance(timed, state, method, method.TracksPreparationXp ? LevelActions(state, method, step.EndXp) : step.Actions,
                        step.EndXp) is not { Preparation: not null } next)
                    return null;
                state = next;
            }
            return state.Xp >= target && AddTime(state.Production, state.Preparation).HasValue ? state : null;
        }

        LevelState CompareLaterUnlocks(LevelState incumbent, Scenario scenario)
        {
            // Keep the original prefix allocation, including the effects of prep XP
            // and finite supplies. Replaying only the displayed crafts can lose it.
            var best = incumbent;
            var probes = 0;
            var frontier = new[] { incumbent };
            for (var pass = 0; pass < 2 && probes < LateUnlockProbeLimit; pass++)
            {
                var next = new List<LevelState>();
                foreach (var route in frontier)
                {
                    if (route.Steps.Length >= LevelStageLimit || route.Previous is not { } prefix ||
                        !smithing.TryGetValue(route.Steps[^1].ActivityId, out var stem) ||
                        !LevelEligible(stem, prefix.Xp, prefix.Ledger))
                        continue;
                    foreach (var group in methods.Where(method => method.UnlockXp > prefix.Xp && method.UnlockXp < target)
                        .GroupBy(method => method.UnlockXp!.Value).OrderBy(group => group.Key))
                    {
                        token.ThrowIfCancellationRequested();
                        if (probes++ >= LateUnlockProbeLimit)
                            break;
                        if (Advance(scenario, prefix, stem, LevelActions(prefix, stem, group.Key), group.Key) is not { Preparation: not null } bridge ||
                            Elapsed(bridge) >= Elapsed(best))
                            continue;
                        foreach (var method in group)
                        {
                            if (probes++ >= LateUnlockProbeLimit)
                                break;
                            if (!LevelEligible(method, bridge.Xp, bridge.Ledger) ||
                                Advance(scenario, bridge, method, LevelActions(bridge, method, target), target) is not { Preparation: not null } finish ||
                                finish.Xp < target)
                                continue;
                            next.Add(finish);
                            if (Elapsed(finish) < Elapsed(best))
                                best = finish;
                        }
                    }
                }
                if (pass == 0)
                    best = CompareEarlierBridge(best);
                frontier = next.OrderBy(Elapsed).Take(2).ToArray();
            }
            return best;

            LevelState CompareEarlierBridge(LevelState route)
            {
                if (route.Previous is not { Previous: { } anchor } bridge ||
                    !smithing.TryGetValue(bridge.Steps[^1].ActivityId, out var stem) ||
                    !smithing.TryGetValue(route.Steps[^1].ActivityId, out var finish) ||
                    stem.UnlockXp is not { } stemUnlock || finish.UnlockXp is not { } finishUnlock ||
                    anchor.Xp >= finishUnlock)
                    return route;

                // An early recipe can save training time while consuming stock that
                // the final recipe needs. Reprice the whole tail from each original ledger.
                var shortest = route;
                var finishCosts = finish.Stats.ItemCosts!;
                foreach (var producer in methods.Where(method =>
                    method.Id != stem.Id && !method.Sacrificed && method.UnlockXp <= anchor.Xp &&
                    method.Stats.Products?.Any(product => product is { RawChance: 1, Quantity: > 0 } &&
                        finishCosts.Any(cost => cost.Quantity > 0 && cost.ItemId == product.ItemId)) == true)
                    .OrderByDescending(method => method.Xp).Take(2))
                {
                    var from = anchor;
                    while (from.Previous is { } previous && previous.Xp >= producer.UnlockXp)
                        from = previous;
                    Compare(from, producer);
                }
                var earlier = anchor.Previous;
                for (var checkpoint = 0; checkpoint < EarlierBridgeCheckpointLimit &&
                    earlier is not null && earlier.Xp >= stemUnlock && probes + 2 <= LateUnlockProbeLimit;
                    checkpoint++, earlier = earlier.Previous)
                    Compare(earlier, stem);
                return shortest;

                void Compare(LevelState from, LevelRecipe training)
                {
                    if (probes + 2 > LateUnlockProbeLimit || !LevelEligible(training, from.Xp, from.Ledger))
                        return;
                    token.ThrowIfCancellationRequested();
                    probes++;
                    if (Advance(scenario, from, training, LevelActions(from, training, finishUnlock), finishUnlock)
                        is not { Preparation: not null } replacement)
                        return;
                    probes++;
                    if (LevelEligible(finish, replacement.Xp, replacement.Ledger) &&
                        Advance(scenario, replacement, finish, LevelActions(replacement, finish, target), target)
                        is { Preparation: not null } candidate && candidate.Xp >= target && Elapsed(candidate) < Elapsed(shortest))
                        shortest = candidate;
                }
            }
        }

        LevelState? Search(Scenario scenario, LevelState initial, double goal, bool onlyBank, Scenario? stockScenario,
            out LevelState? unresolved)
        {
            LevelState? best = onlyBank ? initial : null;
            unresolved = null;
            // A separately validated bank route can bridge several early unlocks.
            // Keep it in consideration even when short timed prefixes fill the beam.
            LevelState[] frontier = beastcrafting && !onlyBank && fixedRecipe is null && stockScenario is not null &&
                banked is { Steps.Length: > 0 and < LevelStageLimit } prefix && prefix.Xp < goal
                ? [initial, prefix with { BankFunded = true }] : [initial];
            var probes = 0;
            var timedProbes = 0;
            var stockProbes = 0;
            var timedLimit = beastcrafting && !onlyBank ? BeastcraftingTimedProbeLimit : LevelProbeLimit;
            for (var stage = 0; stage < LevelStageLimit && frontier.Length > 0 && probes < LevelProbeLimit && timedProbes < timedLimit; stage++)
            {
                var next = new List<LevelState>();
                var stockProbesPending = new List<(LevelState State, LevelRecipe Method, long Finish)>();
                foreach (var state in frontier)
                foreach (var method in methods)
                {
                    token.ThrowIfCancellationRequested();
                    if (!LevelEligible(method, state.Xp, state.Ledger) ||
                        state.Steps.Length >= LevelStageLimit ||
                        !state.BankFunded && state.Steps.LastOrDefault().ActivityId == method.Id ||
                        probes >= LevelProbeLimit || timedProbes >= timedLimit)
                        continue;
                    var finish = LevelActions(state, method, goal);
                    var nextUnlock = Progression.NextBoundary(unlocks, state.Xp, goal);
                    var threshold = nextUnlock is { } boundary ? LevelActions(state, method, boundary) : 0;
                    var productionThresholds = method.Stats.Herblore is not null && LevelDependableProducts(method).FirstOrDefault() is
                        { Quantity: > 0, RawChance: 1 } potion
                        ? methods.Where(candidate => candidate.UnlockXp is not null).SelectMany(candidate => candidate.ProducedGates)
                            .Where(gate => gate.ItemId == potion.ItemId)
                            .Select(gate => (long)Math.Ceiling((gate.Quantity -
                                (state.Ledger.Produced?.GetValueOrDefault(gate.ItemId) ?? 0)) / potion.Quantity)).Where(count => count < finish)
                        : [];
                    var finiteSupplies = method.SmithingSupply is not null || method.Stats.FiremakingSupply is not null ||
                        method.Stats.SmithingScarstone is not null || method.Stats.HerbloreSupply is not null ||
                        method.Stats.HerbloreCatalyst is not null;
                    var supplyThresholds = fixedRecipe is null && methods.Length > 1 && finiteSupplies
                        ? LevelSupplyThresholds(method, state.Ledger).Where(count => count > 0 && count < finish).Order().ToArray()
                        : [];
                    foreach (var count in new[] { finish, threshold }.Concat(productionThresholds).Concat(supplyThresholds)
                        .Where(count => count > 0).Distinct())
                    {
                        if (probes >= LevelProbeLimit || timedProbes >= timedLimit)
                            break;
                        probes++;
                        timedProbes++;
                        // Further preparation can only add time. Preserve equal-time route order.
                        if (!method.TracksPreparationXp && method.Stats.FiremakingSupply is null &&
                            best is not null && (!onlyBank || best.Xp >= goal) &&
                            Budget(method, count) is { } candidateBudget &&
                            AddTime(Elapsed(state), candidateBudget.Production) >= Elapsed(best))
                            continue;
                        var stageTarget = count == finish ? goal : count == threshold &&
                            !productionThresholds.Contains(count) && !supplyThresholds.Contains(count) ? nextUnlock : null;
                        if (Advance(scenario, state, method, count, stageTarget) is not { } candidate)
                            continue;
                        if (candidate.Preparation.HasValue)
                            Consider(candidate);
                        else if (!onlyBank && candidate.Xp >= goal && unresolved is null)
                            unresolved = candidate;
                    }

                    if (stockScenario is not null && (fixedRecipe is null || onlyBank))
                    {
                        if (beastcrafting && !onlyBank)
                            stockProbesPending.Add((state, method, finish));
                        else
                            ProbeStock(stockScenario, state, method, finish);
                    }
                }
                if (stockScenario is not null)
                    foreach (var (state, method, finish) in stockProbesPending)
                    {
                        if (stockProbes >= LevelProbeLimit)
                            break;
                        ProbeStock(stockScenario, state, method, finish);
                    }

                void ProbeStock(Scenario stock, LevelState state, LevelRecipe method, long finish)
                {
                    if (!Affordable(stock, state, method, 1))
                        return;
                    // Find a whole-action breakpoint supported by the current bank ledger, including craftable inputs.
                    var high = finish - 1;
                    var low = 1L;
                    var affordable = 0L;
                    while (low <= high && probes < LevelProbeLimit && stockProbes < LevelProbeLimit)
                    {
                        token.ThrowIfCancellationRequested();
                        if (beastcrafting && !onlyBank)
                            stockProbes++;
                        else
                            probes++;
                        var count = low + (high - low) / 2;
                        if (Affordable(stock, state, method, count))
                        {
                            affordable = count;
                            low = count + 1;
                        }
                        else
                            high = count - 1;
                    }
                    if (affordable > 0 && Advance(stock, state, method, affordable) is { Preparation: not null } funded)
                        Consider(beastcrafting && !onlyBank ? funded with { BankFunded = true } : funded);
                }
                frontier = (onlyBank
                    ? next.OrderByDescending(state => state.Xp).ThenBy(Elapsed)
                    : next.OrderBy(state => Elapsed(state).TotalSeconds / (state.Xp - current)).ThenByDescending(state => state.Xp))
                    .DistinctBy(state => (state.Xp, new AllocationCheckpointKey(state.Ledger), state.Steps[^1].ActivityId))
                    .Take(LevelBeamWidth).ToArray();

                void Consider(LevelState candidate)
                {
                    if (onlyBank ? best is null || candidate.Xp > best.Xp || candidate.Xp == best.Xp && Elapsed(candidate) < Elapsed(best)
                        : candidate.Xp >= goal && Better(candidate, best))
                        best = candidate;
                    if (candidate.Xp < goal && fixedRecipe is null && (onlyBank || Better(candidate, best)))
                        next.Add(candidate);
                }
            }
            return best;
        }

        LevelState? Advance(Scenario scenario, LevelState state, LevelRecipe method, long count, double? goalXp = null)
        {
            var incumbent = AdvanceCore(scenario, state, method, count, goalXp, null, out var afterPreparation);
            if (incumbent is not { Preparation: not null, Partial: false } || incumbent.Xp < target ||
                scenario.IsBankedLevel || !method.Smithing ||
                method.Stats.SmithingScarstone is not null || method.Stats.Steps is not > 1 ||
                method.SmithingSupply is not { SkipBonus: > 0, MaterialPreservationBonus: 0 } potion)
                return incumbent;

            var opening = state.Ledger.EquippedSupplies.GetValueOrDefault(potion.Id, potion.Quantity);
            if (afterPreparation.EquippedSupplies.GetValueOrDefault(potion.Id, opening) >= opening)
                return incumbent;

            return incumbent with { Reservation = new(scenario, scenario.LevelSmithingConfiguration, smithing, method, count, goalXp) };
        }

        LevelState? CompareProductionReservation(LevelState? incumbent)
        {
            // Reprice only the last stage of the winning complete route, from its
            // original checkpoint. Earlier branches and their reservations stay funded.
            if (incumbent is not { Previous: { } opening, Reservation: { } probe } ||
                probe.Method.SmithingSupply is not { } potion)
                return incumbent;

            var scenario = probe.Scenario;
            if (probe.Configuration is { } configuration)
                scenario.SelectSmithingConfiguration(configuration);
            scenario.OptionalCookingWork = null;
            smithing = probe.PreparationMethods;
            preparationUnlocks = smithing.Values.Select(method => method.UnlockXp).OfType<double>().Distinct().Order().ToArray();
            budgets.Clear();
            var available = opening.Ledger.EquippedSupplies.GetValueOrDefault(potion.Id, potion.Quantity);
            var reserved = incumbent;
            Compare(new(potion, available));
            if (potion.DoublingBonus > 0 || probe.PreparationMethods.Values.Any(method =>
                    method.SmithingSupply is { DoublingBonus: > 0 } supply && supply.Id == potion.Id))
            {
                var branches = RewardBranches(incumbent.StageCosts[^1]).DistinctBy(branch => branch.Item).Take(2).ToArray();
                foreach (var (item, full) in branches)
                    foreach (var preparation in new[] { Math.Min(full, available), available / 2 }.Where(count => count > 0).Distinct())
                        Compare(new(potion, available - preparation, item));

                if (branches is [var first, var second] && second.Full < available)
                    foreach (var held in new[] { 0L, (available - second.Full) / 4 }.Distinct())
                        Compare(new(potion, held, first.Item, second.Item, available - second.Full - held));
            }
            if (ReferenceEquals(reserved, incumbent))
                return incumbent;

            void Compare(PotionSplit split)
            {
                token.ThrowIfCancellationRequested();
                var candidate = AdvanceCore(scenario, opening, probe.Method, probe.Count, probe.GoalXp, split, out _);
                if (candidate is { Preparation: not null, Partial: false } && candidate.Xp >= target &&
                    Better(candidate, reserved) && !candidate.Costs.Any(HasBudgetGap) && !candidate.Costs.Any(HasFundingGap))
                    reserved = candidate;
            }

            IEnumerable<(string Item, long Full)> RewardBranches(IEnumerable<ProductionChainNode> nodes)
            {
                foreach (var node in nodes)
                {
                    if (node is { RecipeId: { } id, ShortageQuantity: > 0 and var shortage } &&
                        probe.PreparationMethods.TryGetValue(id, out var method) &&
                        method.SmithingSupply is { DoublingBonus: > 0 } supply && supply.Id == potion.Id &&
                        method.Stats is { Steps: > 0 and var steps, Products: [{ Quantity: > 0 and var lot }] })
                    {
                        var full = Math.Min(available, decimal.Ceiling(shortage / lot) * steps + 1);
                        yield return (node.Id, (long)full);
                    }
                    if (node.Ingredients is { Count: > 0 } children)
                        foreach (var branch in RewardBranches(children))
                            yield return branch;
                }
            }

            // The optional setup can attach its funding rows to the first stage
            // after replay, so retain the first stage's existing rows on a longer route.
            if (reserved.StageCosts.Count > 1)
                return reserved with { StageCosts = [.. incumbent.StageCosts.Take(incumbent.StageCosts.Count - 1), reserved.StageCosts[^1]] };
            var funding = incumbent.StageCosts[0].Where(row => row.ManualCookingSupply).ToArray();
            return funding.Length == 0 ? reserved : reserved with { StageCosts = [[.. funding, .. reserved.StageCosts[0]]] };
        }

        LevelState? AdvanceCore(Scenario scenario, LevelState state, LevelRecipe method, long count, double? goalXp,
            PotionSplit? reservedPotion, out Allocations afterPreparation)
        {
            afterPreparation = state.Ledger;
            if (count <= 0 || method.Stats.Herblore is not null && !LevelEligible(method, state.Xp, state.Ledger) ||
                Budget(method, count) is not { } budget ||
                AddTime(state.Production, budget.Production) is not { } duration)
                return null;
            var stage = Evaluate(scenario, state, method, count, budget, reservedPotion);
            var ledger = stage.Ledger;
            ProductionChainNode? reservedRow = null;
            HerbloreConsumablePhase? brewingSupply = null;
            var startXp = state.Xp;
            var trainedXp = count * method.Xp;
            if (method.Stats.FiremakingSupply is not null)
            {
                if (scenario.FiremakingLevelStage(ledger, method, count) is not { } finite ||
                    AddTime(state.Production, finite.Duration) is not { } adjusted)
                    return null;
                ledger = finite.Ledger;
                duration = adjusted;
            }
            if (method.TracksPreparationXp && stage.Preparation is not null)
            {
                var goal = goalXp ?? Progression.CarryXp(state.Xp, method.Xp, count, cap);
                startXp = Math.Min(cap, state.Xp + PreparationXp(stage.Costs, scenario.UsesExpectedPreparationXp));
                if (method.Stats.SmithingScarstone is { SupplyId: SmithingScarstoneSupply.ItemId } && goalXp is not null)
                {
                    // The optimistic opening quantity may be consumed while preparing inputs.
                    // Grow the batch from the original allocation until its own remaining
                    // charge coverage is sufficient; retain the ordinary XP upper bound.
                    for (var probe = 0; probe < PreparationSizingLimit && startXp + SmithingXp(method, ledger, count) < goal; probe++)
                    {
                        var larger = probe == PreparationSizingLimit - 1 && method.Stats.SmithingScarstone is { } stone
                            ? Math.Max(count + 1, Actions(state.Xp, goal, method.Xp * stone.OrdinaryXp / stone.AssistedXp))
                            : Math.Max(count + 1, ScarstoneActions(method, ledger, startXp, goal));
                        if (Budget(method, larger) is not { } largerBudget ||
                            Evaluate(scenario, state, method, larger, largerBudget, reservedPotion) is not { Preparation: not null } expanded)
                            return null;
                        count = larger;
                        stage = expanded;
                        ledger = expanded.Ledger;
                        startXp = Math.Min(cap, state.Xp + PreparationXp(stage.Costs, scenario.UsesExpectedPreparationXp));
                    }
                    // Preparation can spend the same Scarstones. Reprice each smaller batch from
                    // the opening ledger and retain a funded batch that still reaches the goal.
                    var low = 1L;
                    var high = count - 1;
                    for (var probe = 0; probe < PreparationSizingLimit && low <= high; probe++)
                    {
                        token.ThrowIfCancellationRequested();
                        var trial = probe == 0 ? Math.Clamp(ScarstoneActions(method, ledger, startXp, goal), low, high) : low + (high - low) / 2;
                        if (Budget(method, trial) is { } smallerBudget &&
                            Evaluate(scenario, state, method, trial, smallerBudget, reservedPotion) is { Preparation: not null } smaller)
                        {
                            var smallerLedger = smaller.Ledger;
                            var smallerXp = Math.Min(cap, state.Xp + PreparationXp(smaller.Costs, scenario.UsesExpectedPreparationXp));
                            if (smallerXp + SmithingXp(method, smallerLedger, trial) >= goal)
                            {
                                count = trial;
                                stage = smaller;
                                ledger = smallerLedger;
                                startXp = smallerXp;
                                high = trial - 1;
                                continue;
                            }
                        }
                        low = trial + 1;
                    }
                }
                else if (startXp > state.Xp && (method.Stats.Herblore is null || goalXp is not null))
                {
                    // Keep a funded upper bound. A smaller batch must earn its own
                    // preparation XP, using precisely the stock and time it requires.
                    var low = Math.Max(1, Actions(startXp, goal, method.Xp));
                    var belowCount = 0L;
                    var belowXp = state.Xp;
                    for (var probe = 0; probe < PreparationSizingLimit && low < count; probe++)
                    {
                        token.ThrowIfCancellationRequested();
                        var upperXp = startXp + count * method.Xp;
                        var projected = belowCount + (long)Math.Ceiling((count - belowCount) *
                            ((goal - belowXp) / (upperXp - belowXp)));
                        var trial = Math.Clamp(projected, low, count - 1);
                        if (Budget(method, trial) is { } smallerBudget &&
                            Evaluate(scenario, state, method, trial, smallerBudget, reservedPotion) is { Preparation: not null } smaller)
                        {
                            var smallerLedger = smaller.Ledger;
                            var smallerXp = Math.Min(cap, state.Xp + PreparationXp(smaller.Costs, scenario.UsesExpectedPreparationXp));
                            var trialXp = Progression.CarryXp(smallerXp, method.Xp, trial, cap);
                            if (trialXp >= goal)
                            {
                                count = trial;
                                stage = smaller;
                                ledger = smallerLedger;
                                startXp = smallerXp;
                                continue;
                            }
                            belowCount = trial;
                            belowXp = trialXp;
                        }
                        low = trial + 1;
                    }
                }
                trainedXp = SmithingXp(method, ledger, count);
                afterPreparation = ledger;
                var produced = scenario.SmithingStage(ledger, method, count, reservedPotion?.Potion);
                if (produced is null || AddTime(state.Production, produced.Value.Duration) is not { } adjusted)
                    return null;
                ledger = produced.Value.Ledger;
                duration = adjusted;
                brewingSupply = produced.Value.BrewingSupply;
                reservedRow = produced.Value.ReservedPotion;
            }
            var stageCosts = reservedRow is null ? stage.Costs : [.. stage.Costs, reservedRow];
            var end = Math.Min(cap, startXp + trainedXp);
            var allCosts = new[] { state.Costs, stageCosts }.SelectMany(nodes => nodes).ToArray();
            var preparation = AddTime(state.Preparation, stage.Preparation);
            if (method.Stats.Herblore is not null && preparation.HasValue)
                preparation = scenario.LevelHerblorePreparation(allCosts) ?? preparation;
            return new(new(end, ledger),
                [.. state.Steps, new TrainingStep<long>(method.Id, count, state.Xp, end)], allCosts, duration,
                preparation) { Previous = state, StageCosts = [.. state.StageCosts, stageCosts], Partial = state.Partial || stage.Partial,
                    BrewingSupplies = method.Stats.Herblore is not null ? [.. state.BrewingSupplies, brewingSupply] : [] };
        }

        double PreparationXp(IReadOnlyList<ProductionChainNode> nodes, bool expected)
        {
            var xp = 0d;
            foreach (var node in nodes)
            {
                if (node.Ingredients is { Count: > 0 } nested)
                    xp += PreparationXp(nested, expected);
                if (firemaking && expected && node is { IsLocked: false, UsesBaseStats: false, UnresolvedQuantity: 0,
                    SmithingPreparationXp: { } firemakingXp })
                {
                    xp += firemakingXp;
                    continue;
                }
                if (node is not { RecipeId: { } id, IsLocked: false, UsesBaseStats: false, UnresolvedQuantity: 0,
                    ShortageQuantity: > 0 and var shortage } || !smithing.TryGetValue(id, out var method) ||
                    method.Stats.Products?.FirstOrDefault(product => product.ItemId == node.Id) is not { Quantity: > 0 } lot)
                    continue;
                var maximumLot = lot.Quantity;
                var minimumCrafts = Math.Ceiling((double)(shortage / ((decimal)maximumLot * (method.Stats.RawDoubling > 0 ? 2 : 1))));
                var crafts = expected && node.ExpectedCrafts is > 0 and var estimate ? (double)estimate : minimumCrafts;
                xp += expected && node.SmithingPreparationXp is { } finiteXp ? finiteXp : crafts * method.OrdinaryXp;
            }
            return xp;
        }
        bool Affordable(Scenario stockScenario, LevelState state, LevelRecipe method, long count)
        {
            token.ThrowIfCancellationRequested();
            if (Budget(method, count) is not { } budget)
                return false;
            // Most probes only ask whether a count fits. Skip building a dependency tree
            // when stock alone answers that question, and resolve craftable shortages normally.
            var direct = stockScenario.DirectLevelAffordability(state.Ledger, budget.Materials);
            if (direct == true)
                return true;
            if (!request.UsesFullInputCosts && FiremakingPreservationSupply(method.Stats) is { } burnPotion &&
                FiremakingRemaining(state.Ledger, burnPotion) > 0)
                return Evaluate(stockScenario, state, method, count, budget).Preparation.HasValue;
            if (method.SmithingSupply is { UsesFiniteIngredientPreservation: true, MaterialPreservationBonus: > 0 } potion &&
                state.Ledger.EquippedSupplies.GetValueOrDefault(potion.Id, potion.Quantity) > 0)
                return Evaluate(stockScenario, state, method, count, budget).Preparation.HasValue;
            if (!request.UsesFullInputCosts && method.Stats.HerbloreCatalyst is { IngredientPreservationBonus: > 0 } catalyst &&
                state.Ledger.EquippedSupplies.GetValueOrDefault(catalyst.Id, catalyst.Quantity) > 0)
                return Evaluate(stockScenario, state, method, count, budget).Preparation.HasValue;
            return direct ?? Evaluate(stockScenario, state, method, count, budget).Preparation.HasValue;
        }

        LevelBudget? Budget(LevelRecipe method, long count)
        {
            var key = (method.Id, count);
            if (!budgets.TryGetValue(key, out var budget))
                budgets[key] = budget = timed.ReadLevelBudget(method, count, risk);
            return budget;
        }

        LevelEvaluation Evaluate(Scenario scenario, LevelState state, LevelRecipe method, long count, LevelBudget budget,
            PotionSplit? reservedPotion = null)
        {
            var xp = method.TracksPreparationXp ? state.Xp : 0;
            if (method.TracksPreparationXp)
            {
                // Preparation eligibility changes at unlock thresholds, not at every XP value.
                var index = Array.BinarySearch(preparationUnlocks, xp);
                if (index < 0)
                    index = ~index - 1;
                xp = index < 0 ? 0 : preparationUnlocks[index];
            }
            var key = (scenario, scenario.LevelSmithingConfiguration, new AllocationCheckpointKey(state.Ledger), method.Id, count, xp, reservedPotion);
            if (!evaluations.TryGetValue(key, out var result))
            {
                var selected = budget;
                var burnPotion = FiremakingPreservationSupply(method.Stats);
                var burnQuantity = burnPotion is null ? 0 : FiremakingRemaining(state.Ledger, burnPotion);
                if (!request.UsesFullInputCosts && burnPotion is not null &&
                    FiremakingPreservationMaterials(method.Stats, burnPotion, burnQuantity, count, budget.Materials,
                        risk / 2) is { } burnMaterials)
                    selected = budget with { Materials = burnMaterials };
                if (!request.UsesFullInputCosts && method.SmithingSupply is { UsesFiniteIngredientPreservation: true } potion)
                {
                    var quantity = state.Ledger.EquippedSupplies.GetValueOrDefault(potion.Id, potion.Quantity);
                    if (CraftingPreservationMaterials(method.Stats.SmithingOptimization?.Crafting == true || !potion.IsCrafting ? WithoutSmithingSupply(method.Stats, potion) : method.Stats, potion, quantity, count, budget.Materials, risk / 2) is { } improved)
                        selected = budget with { Materials = improved };
                }
                var catalyst = method.Stats.HerbloreCatalyst;
                var catalystQuantity = catalyst is null ? 0 : state.Ledger.EquippedSupplies.GetValueOrDefault(catalyst.Id, catalyst.Quantity);
                if (!request.UsesFullInputCosts && catalyst is { IngredientPreservationBonus: > 0 } &&
                    CatalystPreservationMaterials(WithoutHerbloreSupply(method.Stats), catalyst, catalystQuantity, count,
                        budget.Materials, risk / 2) is { } catalystMaterials)
                    selected = budget with { Materials = catalystMaterials };
                var fundingOpening = reservedPotion is null ? state.Ledger : state.Ledger with
                {
                    EquippedSupplies = state.Ledger.EquippedSupplies.SetItem(reservedPotion.Potion.Id,
                        state.Ledger.EquippedSupplies.GetValueOrDefault(reservedPotion.Potion.Id, reservedPotion.Potion.Quantity) - reservedPotion.Held)
                };
                result = scenario.LevelAction(fundingOpening, selected, risk,
                    method.TracksPreparationXp ? smithing : null, xp, cachePreparation: cachePreparation, split: reservedPotion);
                if (!ReferenceEquals(selected, budget) &&
                    (burnPotion is not null && FiremakingRemaining(result.Ledger, burnPotion) < burnQuantity ||
                        method.SmithingSupply is { } finite &&
                        result.Ledger.EquippedSupplies.GetValueOrDefault(finite.Id, finite.Quantity) <
                            state.Ledger.EquippedSupplies.GetValueOrDefault(finite.Id, finite.Quantity) ||
                        catalyst is not null &&
                            result.Ledger.EquippedSupplies.GetValueOrDefault(catalyst.Id, catalyst.Quantity) < catalystQuantity))
                    result = scenario.LevelAction(fundingOpening, budget, risk,
                        method.TracksPreparationXp ? smithing : null, xp, cachePreparation: cachePreparation, split: reservedPotion);
                if (reservedPotion is { } held)
                    result = result with { Ledger = result.Ledger with
                    {
                        EquippedSupplies = result.Ledger.EquippedSupplies.SetItem(held.Potion.Id,
                            result.Ledger.EquippedSupplies.GetValueOrDefault(held.Potion.Id,
                                fundingOpening.EquippedSupplies[held.Potion.Id]) + held.Held)
                    } };
                evaluations[key] = result;
            }
            return result;
        }
    }

    private static bool HasBudgetGap(ProductionChainNode node) => node.HasConfidenceFallback ||
        node.IsLocked || (node.UnresolvedQuantity != 0 && !node.IsGoldFundingShortage) || node.Ingredients?.Any(HasBudgetGap) == true;

    private static IEnumerable<long> LevelSupplyThresholds(LevelRecipe method, Allocations ledger)
    {
        var stats = method.Stats;
        if (stats.FiremakingSupply is { } firemaking)
            foreach (var charge in firemaking.Charges)
                yield return FiremakingChargeCoverage(FiremakingRemaining(ledger, charge), charge);

        if (method.SmithingSupply is { ConsumesOnRecipe: true } potion &&
            (potion.SkipBonus > 0 || potion.MaterialPreservationBonus > 0) &&
            stats.Steps is > 0 and var steps && stats.RawStepSkipping is >= 0 and <= 1 and var skip)
        {
            var ticks = DiscreteRewardStoppingTime.FixedLots((double)steps, 1, skip);
            yield return WholeCoverage(potion.Id, potion.Quantity, (1 - potion.Preservation) * ticks);
        }
        if (stats.SmithingScarstone is { ConsumesOnRecipe: true } tool &&
            (tool.AssistedInterval != tool.OrdinaryInterval || tool.AssistedXp != tool.OrdinaryXp))
            yield return WholeCoverage(tool.SupplyId, tool.Quantity, 1 - tool.Preservation);

        if (stats.Herblore is { BottlesPerBatch: > 0 and var size } brew)
        {
            if (stats.HerbloreSupply is { } brewPotion && brew.RawPreparingInterval != brewPotion.OrdinaryPreparingInterval)
                yield return CompleteBatch(WholeCoverage(brewPotion.Id, brewPotion.Quantity, 1 - brewPotion.Preservation), size);
            if (stats.HerbloreCatalyst is { } catalyst &&
                (brew.RawHeatingInterval != catalyst.OrdinaryHeatingInterval || brew.RawStirringInterval != catalyst.OrdinaryStirringInterval ||
                    catalyst.IngredientPreservationBonus > 0))
                yield return CompleteBatch(WholeCoverage(catalyst.Id, catalyst.Quantity,
                    catalyst.TriggerChance * (1 - catalyst.Preservation)), size);
        }

        long WholeCoverage(string id, long quantity, double spend)
        {
            var remaining = ledger.EquippedSupplies.GetValueOrDefault(id, quantity);
            if (remaining <= 0 || spend is not (> 0 and < double.PositiveInfinity))
                return 0;
            var coverage = Math.Ceiling(remaining / spend);
            return coverage < (double)long.MaxValue ? (long)coverage : long.MaxValue;
        }

        static long CompleteBatch(long ticks, int size) =>
            ticks > long.MaxValue - size ? long.MaxValue : (ticks + size - 1) / size * size;
    }

    private static IReadOnlyList<RecipeProduct> LevelDependableProducts(LevelRecipe method) =>
        method.SmithingSupply?.OrdinaryProduct is { } ordinary ? [ordinary] :
            WithoutRuneSupplies(WithoutHerbloreSupply(method.Stats)).Products ?? [];

    private static bool LevelEligible(LevelRecipe method, double xp, Allocations ledger) =>
        method.UnlockXp is { } unlock && unlock <= xp && method.ProducedGates.All(gate =>
            (ledger.Produced?.GetValueOrDefault(gate.ItemId) ?? 0) >= gate.Quantity);

    private static TimeSpan Elapsed(LevelState state) => AddTime(state.Production, state.Preparation) ?? TimeSpan.MaxValue;
    private static bool Better(LevelState candidate, LevelState? current) => current is null ||
        !candidate.Partial && current.Partial || candidate.Partial == current.Partial && Elapsed(candidate) < Elapsed(current);

    private static TimeSpan? AddTime(TimeSpan? left, TimeSpan? right) => left is { } a && right is { } b &&
        a.Ticks <= long.MaxValue - b.Ticks ? a + b : null;

    private static long Actions(double xp, double goal, double award) =>
        Progression.ActionsToReach(xp, goal, award, int.MaxValue);

    private sealed partial class Scenario
    {
        public Allocations LevelLedger => _allocations;
        public SmithingConfiguration? LevelSmithingConfiguration => _smithingConfiguration;
        public bool UsesExpectedPreparationXp => !bankedOnly;

        private const int LevelProductionBudgetLimit = 8192;
        private readonly record struct LevelProductionBudgetKey(Recipe Recipe, SmithingConfiguration? Setup,
            string Item, decimal Shortage, double Risk, ProductionTargetUnit Unit);
        private Dictionary<LevelProductionBudgetKey, ProductionEstimate?>? _levelProductionBudgets;
        private Queue<LevelProductionBudgetKey>? _levelProductionBudgetOrder;
        private Dictionary<(int Attempts, double Chance, double Confidence), int>? _levelQuantiles;

        public void CacheLevelProductionBudgets(Dictionary<(int Attempts, double Chance, double Confidence), int> quantiles,
            Scenario? shared = null)
        {
            _levelProductionBudgets = shared?._levelProductionBudgets ?? new();
            _levelProductionBudgetOrder = shared?._levelProductionBudgetOrder ?? new();
            _levelQuantiles = quantiles;
        }

        public LevelBudget? ReadLevelBudget(LevelRecipe method, long count, double risk)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var stats = FiremakingBudgetStats(WithoutHerbloreSupply(method.Stats));
            if (method.SmithingSupply is { } potion && (method.Smithing || method.Stats.SmithingOptimization?.Crafting == true ||
                potion is { IsCrafting: false, UsesFiniteIngredientPreservation: true, MaterialPreservationBonus: > 0 }))
                stats = WithoutSmithingSupply(stats, potion);
            stats = WithoutScarstone(stats);
            var wrapper = new EffectiveArtisanRecipeSnapshot("", method.Id, false, false, stats);
            var unit = ProductionTargetUnit.CompletedCrafts;
            // XP credit is per action. Output doubling never changes this burn count.
            var full = SingleRecipeCalculator.Estimate(method.ItemId, count, wrapper, null, false, unit: unit, noPreservation: true);
            if (full.ProductionDuration is not { } duration || full.Materials is not { Count: > 0 } ||
                method.Stats.ItemCosts?.Any(cost => cost.Quantity < 0) != false)
                return null;
            var budget = request.UsesFullInputCosts ? full : ProductionConfidenceBudget.Calculate(method.ItemId, count,
                wrapper.Stats!, full, unit, risk / 2, true, false, method.Id, false, _levelQuantiles) ?? full;
            return new(duration, budget.Materials!);
        }

        public (Allocations Ledger, TimeSpan Duration, HerbloreConsumablePhase? BrewingSupply, ProductionChainNode? ReservedPotion)?
            SmithingStage(Allocations start, LevelRecipe method, long count, SmithingStepSupply? reservedPotion)
        {
            _allocations = start;
            if (count == 0)
                return (_allocations, TimeSpan.Zero, null, null);
            HerbloreConsumablePhase? brewingSupply = null;
            var duration = SingleRecipeCalculator.Duration(method.Stats, method.Id, count, false, []);
            if (method.Stats.Herblore is { } brewing)
                duration = SingleRecipeCalculator.ReadBrewingEstimate(brewing, method.Id, count, []) is { } batches
                    ? SingleRecipeCalculator.BrewingDuration(brewing, method.Id, batches, []) : null;
            if (method.Stats.HerbloreSupply is not null || method.Stats.HerbloreCatalyst is not null)
            {
                var phase = HerblorePhase(method.Stats, count, 0, fixedCount: true);
                duration = phase.Duration;
                brewingSupply = phase.Phase;
                if (method.Stats.HerbloreSupply is { } potion)
                    SpendHerbloreSupply(potion, phase.Phase.EstimatedChargesUsed);
            }
            if (method.Stats.SmithingScarstone is not null)
                duration = ForecastScarstone(method.Stats, method.SmithingSupply, count).Duration;
            else if (method.SmithingSupply is { } supply && method.Stats.RawInterval is > 0 and var interval &&
                method.Stats.Steps is > 0 and var steps && method.Stats.RawStepSkipping is >= 0 and < double.PositiveInfinity and var skip)
            {
                var quantity = start.EquippedSupplies.GetValueOrDefault(supply.Id, supply.Quantity);
                var forecast = ForecastSmithingSteps(steps, skip, Math.Max(0, skip - supply.SkipBonus),
                    count, quantity, supply.ConsumesOnRecipe ? supply.Preservation : 1);
                duration = SmithingDuration(interval, forecast.Ticks);
                _allocations = _allocations with
                {
                    EquippedSupplies = start.EquippedSupplies.SetItem(supply.Id, quantity - forecast.DosesUsed)
                };
            }
            if (!method.Sacrificed)
                foreach (var product in LevelDependableProducts(method))
                    if (product.RawChance == 1 && product.Quantity > 0)
                    {
                        CreditSurplus(new Material(ProductionMaterialKind.Item, product.ItemId),
                            (decimal)product.Quantity * count, ResourceCredit.DeterministicBatch, []);
                        if (method.Stats.Herblore is not null)
                            RecordProduced(product.ItemId, (decimal)product.Quantity * count);
                    }
            if (method.Stats.RuneSupply is { } rune)
                ReserveRuneSupply(rune, count);
            if (method.Stats.RuneToolSupply is { } runeTool)
                ReserveRuneSupply(runeTool, count);
            ProductionChainNode? reservedRow = null;
            if (reservedPotion is { } held && _smithingConfiguration is null)
            {
                var available = start.EquippedSupplies.GetValueOrDefault(held.Id, held.Quantity);
                var used = available - _allocations.EquippedSupplies.GetValueOrDefault(held.Id, available);
                if (used > 0)
                    reservedRow = EquippedMaterial(held.Id, available, used);
            }
            return duration is { } time ? (_allocations, time, brewingSupply, reservedRow) : null;
        }
        public bool? DirectLevelAffordability(Allocations start, IReadOnlyList<ProductionMaterialEstimate> materials)
        {
            _allocations = start;
            var needsCrafting = false;
            foreach (var cost in materials)
            {
                var stock = GetStock(new(cost.Kind, cost.Id));
                if (cost.RequiredQuantity is not { } required)
                    return false;
                if (required - stock.Surplus <= stock.Inventory.GetValueOrDefault())
                    continue;
                if (!stock.Inventory.HasValue || cost.Kind != ProductionMaterialKind.Item || catalog.Candidates(cost.Id, null) is not { Count: > 0 })
                    return false;
                needsCrafting = true;
            }
            return needsCrafting ? null : true;
        }

        private PotionSplit? _preparationPotionSplit;
        private long _preparationPotionOpening;
        private IReadOnlyDictionary<string, LevelRecipe>? _smithingPreparation;
        private double _smithingPreparationXp;
        private bool _renewHerbloreCaches;
        private Dictionary<(Material Material, decimal? Quantity, double Risk, double Unlock, bool HasPreparationProfile, SmithingConfiguration? Setup, AllocationCheckpointKey Opening),
            (Resolution Result, Allocations After)>? _levelDependencies;

        public LevelEvaluation LevelAction(Allocations start, LevelBudget budget, double risk,
            IReadOnlyDictionary<string, LevelRecipe>? smithingPreparation = null, double xp = 0, bool cachePreparation = false,
            PotionSplit? split = null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _allocations = start;
            _smithingPreparation = smithingPreparation;
            _smithingPreparationXp = xp;
            var materials = budget.Materials;
            var herblore = request.Target.SourceSkillId == "MelvorBase:Herblore";
            _renewHerbloreCaches = herblore && cachePreparation;
            var chance = risk / (2 * materials.Count);
            var priorSplit = _preparationPotionSplit;
            var priorPotionOpening = _preparationPotionOpening;
            _preparationPotionSplit = split;
            _preparationPotionOpening = split is null ? 0 :
                start.EquippedSupplies.GetValueOrDefault(split.Potion.Id, split.Potion.Quantity);
            Resolution[] costs;
            try { costs = materials.Select(cost => ReadCost(cost, chance)).ToArray(); }
            finally
            {
                _preparationPotionSplit = priorSplit;
                _preparationPotionOpening = priorPotionOpening;
            }
            var nodes = costs.Select(cost => cost.Node).ToArray();
            var complete = costs.All(cost => cost.IsResolved) && (!bankedOnly || !nodes.Any(HasBudgetGap)) &&
                (!herblore || !nodes.Any(HasFundingGap));
            var preparation = complete ? SumDurations(nodes.Select(node => node.TotalDuration), request.Target.ItemId, []) : null;
            if (herblore && (complete || !BankOnly))
                preparation = LevelHerblorePreparation(nodes);
            return new(_allocations, nodes, preparation, herblore && !complete);

            Resolution ReadCost(ProductionMaterialEstimate cost, double confidence)
            {
                var material = new Material(cost.Kind, cost.Id);
                if (_fundingPilot && _recursivePilot?.Family is (RecursiveSupplyFamily.Mining or RecursiveSupplyFamily.Hunting or RecursiveSupplyFamily.Woodcutting or RecursiveSupplyFamily.Fishing or RecursiveSupplyFamily.Thieving or RecursiveSupplyFamily.Firemaking or RecursiveSupplyFamily.Artisan or RecursiveSupplyFamily.Cooking) && OptionalCookingWork is null &&
                    request.UpgradeRoutes is null && cost.RequiredQuantity is > 0 and var required && _pilotFundingCache is { } runite)
                    return runite.Resolve(this, material.Id, required, confidence);
                if (split is not null || !herblore && !cachePreparation)
                    return Resolve(material, cost.RequiredQuantity, confidenceRisk: confidence);
                var key = (material, cost.RequiredQuantity, confidence, xp, smithingPreparation is not null,
                    _smithingConfiguration, new AllocationCheckpointKey(_allocations));
                var cache = _levelDependencies ??= new();
                if (cache.TryGetValue(key, out var hit))
                {
                    _allocations = hit.After;
                    return hit.Result;
                }
                var resolved = Resolve(material, cost.RequiredQuantity, confidenceRisk: confidence);
                if (_renewHerbloreCaches && cache.Count >= 2048)
                    cache.Clear();
                if (cache.Count < 2048)
                    cache.Add(key, (resolved, _allocations));
                return resolved;
            }
        }

        public TimeSpan? LevelHerblorePreparation(IReadOnlyList<ProductionChainNode> costs)
        {
            var work = new FarmingHerbSchedule.Work(TimeSpan.Zero, false, costs.Select(WorkFor).Distinct().ToArray());
            return FarmingHerbSchedule.Finish(work, cancellationToken);
        }
        private Recipe WithSmithingPreparationProfile(Recipe recipe)
        {
            if (_smithingPreparation is null || recipe.Definition is not { SkillId: "MelvorBase:Smithing" or "MelvorBase:Crafting" or "MelvorBase:Fletching" or "MelvorBase:Runecrafting" or "MelvorBase:Beastcrafting" or "MelvorBase:Herblore" } definition ||
                !_smithingPreparation.TryGetValue(recipe.Id, out var method) || recipe.Wrapper is not { Stats: { } stats } wrapper)
                return recipe;
            if (method.Smithing && _smithingConfiguration is null)
                wrapper = wrapper with { Stats = stats with { SmithingSupply = method.SmithingSupply,
                    SmithingScarstone = method.Stats.SmithingScarstone } };
            if (recipe.IsLocked && LevelEligible(method, _smithingPreparationXp, _allocations))
                definition = definition with { Requirements = null, DisplayRequirements = null };
            return recipe with { Definition = definition, Wrapper = wrapper };
        }

        private void RecordProduced(string item, decimal quantity)
        {
            var produced = _allocations.Produced ?? System.Collections.Immutable.ImmutableDictionary<string, decimal>.Empty;
            _allocations = _allocations with { Produced = produced.SetItem(item, produced.GetValueOrDefault(item) + quantity) };
        }
    }
}
