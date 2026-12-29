// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace MasterPlanner.Core;

public static partial class ProductionChainCalculator
{
    public static IReadOnlyList<string> SmithingPotionIds { get; } = Array.AsReadOnly(new[]
    {
        "MelvorBase:SmithingPotionP1A", "MelvorBase:SmithingPotionP2A", "MelvorBase:SmithingPotionP2B",
        "MelvorBase:SuperSmithingPotionP1A", "MelvorBase:SuperSmithingPotionP2A", "MelvorBase:SuperSmithingPotionP2B"
    });

    public static bool IsSmithingPotion(string id) => SmithingPotionIds.Contains(id, StringComparer.Ordinal);

    public const string FiremakingBlackstone = "MelvorBase:Blackstone";
    public const string FiremakingTinderbox = "MelvorBase:ShadowflameTinderbox";
    public static IReadOnlyList<string> FiremakingSupplyIds { get; } = Array.AsReadOnly(new[]
    {
        "MelvorBase:FiremakingPotionP1A", "MelvorBase:FiremakingPotionP2A", "MelvorBase:FiremakingPotionP2B",
        "MelvorBase:SuperFiremakingPotionP1A", "MelvorBase:SuperFiremakingPotionP2A", "MelvorBase:SuperFiremakingPotionP2B",
        FiremakingBlackstone, FiremakingTinderbox
    });

    private readonly record struct SmithingConfiguration(string? Potion, int Doses, int Stones, string? Tool = null, int Blackstones = 0);

    private static EffectiveArtisanRecipeStats WithSmithingConfiguration(EffectiveArtisanRecipeStats stats, SmithingConfiguration setup)
    {
        if (stats.SmithingOptimization is not { } profile)
            return stats;
        if (profile.Firemaking is { } firemaking)
        {
            var selected = new List<FiremakingOption>(3);
            foreach (var option in firemaking.Options)
            {
                var id = option.Charge.ItemId;
                var quantity = id == setup.Potion ? setup.Doses : id == setup.Tool ? setup.Stones
                    : id == FiremakingBlackstone ? setup.Blackstones : 0;
                if (quantity > 0)
                    selected.Add(option with { Charge = option.Charge with { Quantity = quantity } });
            }
            return firemaking.Apply(stats, selected);
        }
        if (profile.Herblore)
        {
            stats = WithoutHerbloreSupply(stats);
            if (stats.Herblore is not { } brew || stats.Products is not [{ } ordinary])
                return stats;
            var option = setup.Doses > 0 ? profile.Potions.FirstOrDefault(p => p.Id == setup.Potion) : null;
            var catalyst = setup.Stones > 0 ? profile.Catalysts?.FirstOrDefault(tool => tool.Supply.Id == setup.Tool) : null;
            var baseDoubling = stats.RawDoubling.GetValueOrDefault() + (catalyst?.Supply.DoublingBonus ?? 0);
            var brewingPotion = option?.BrewingPotion;
            return stats with
            {
                Products = brewingPotion is not null ? [ordinary with { Quantity = brewingPotion.BoostedQuantity }] : stats.Products,
                RawDoubling = baseDoubling + (option?.DoublingBonus ?? 0),
                RawPreservation = stats.RawPreservation + (catalyst?.Supply.IngredientPreservationBonus ?? 0),
                Herblore = brew with
                {
                    RawPreparingInterval = brewingPotion?.PreparingInterval ?? brew.RawPreparingInterval,
                    RawHeatingInterval = catalyst?.HeatingInterval ?? brew.RawHeatingInterval,
                    RawStirringInterval = catalyst?.StirringInterval ?? brew.RawStirringInterval
                },
                HerbloreSupply = option is not null && brewingPotion is not null
                    ? new(option.Id, setup.Doses, option.Preservation, ordinary, baseDoubling, brew.RawPreparingInterval!.Value) : null,
                HerbloreCatalyst = catalyst is null ? null : catalyst.Supply with { Quantity = setup.Stones }
            };
        }
        if (profile.Runecrafting)
        {
            stats = WithoutRuneSupplies(stats);
            var option = setup.Doses > 0 ? profile.Potions.FirstOrDefault(potion => potion.Id == setup.Potion) : null;
            var tool = setup.Stones > 0 && profile.RuneTool is { } candidate && candidate.Id == setup.Tool
                ? candidate with { Quantity = setup.Stones } : null;
            var runePotion = option is { OrdinaryProduct: { } ordinary, BoostedQuantity: { } boosted }
                ? new RuneOutputSupply(option.Id, setup.Doses, option.Preservation, ordinary, boosted)
                    { ConsumesOnRecipe = option.ConsumesOnRecipe, OrdinaryProducts = option.OrdinaryRuneProducts,
                        BoostedProducts = option.BoostedRuneProducts } : null;
            var lot = tool is not null ? option?.CombinedRuneQuantity ?? tool.BoostedQuantity : runePotion?.BoostedQuantity;
            return stats with
            {
                Products = (tool is not null ? option?.CombinedRuneProducts ?? tool.BoostedProducts : runePotion?.BoostedProducts) ??
                    (lot is { } runeQuantity && stats.Products is [{ } runeProduct]
                        ? [runeProduct with { Quantity = runeQuantity }] : stats.Products),
                RawDoubling = stats.RawDoubling + (tool?.DoublingBonus ?? 0),
                RuneSupply = runePotion,
                RuneToolSupply = tool
            };
        }
        if (stats.SmithingSupply is { } equipped)
            stats = WithoutSmithingSupply(stats, equipped);
        stats = WithoutScarstone(stats);
        if (profile.Scarstone is { } ordinaryStone)
            stats = stats with { RawInterval = ordinaryStone.OrdinaryInterval };
        if (setup.Doses > 0 && profile.Potions.FirstOrDefault(option => option.Id == setup.Potion) is { } potion)
            stats = stats with
            {
                SmithingSupply = potion with { Quantity = setup.Doses },
                Products = potion is { OrdinaryProduct: { } product, BoostedQuantity: { } quantity }
                    ? [product with { Quantity = quantity }] : stats.Products,
                RawStepSkipping = stats.RawStepSkipping + potion.SkipBonus,
                RawDoubling = stats.RawDoubling + potion.DoublingBonus, RawPreservation = stats.RawPreservation + potion.MaterialPreservationBonus
            };
        if (setup.Stones > 0 && (profile.Crafting ? profile.Chisels.FirstOrDefault(tool => tool.SupplyId == setup.Tool) : profile.Scarstone) is { } stone)
            stats = stats with { SmithingScarstone = stone with { Quantity = setup.Stones }, RawInterval = stone.AssistedInterval,
                RawDoubling = stats.RawDoubling + stone.DoublingBonus };
        return stats;
    }

    private static LevelRecipe WithSmithingConfiguration(LevelRecipe method, SmithingConfiguration setup)
    {
        if (method.Stats.SmithingOptimization?.Firemaking is not null)
            return method with { Stats = WithSmithingConfiguration(method.Stats, setup) };
        if (!method.Smithing && !method.StepArtisan)
            return method.Stats.FiremakingSupply is not null ? method with { UnlockXp = null } : method;
        if (method.Stats.SmithingOptimization is null)
            return method.SmithingSupply is not null || method.Stats.SmithingScarstone is not null || method.Stats.ConsumableTimingLimitation is not null
                ? method with { UnlockXp = null } : method;
        var stats = WithSmithingConfiguration(method.Stats, setup);
        var ordinary = method.Stats.SmithingScarstone?.OrdinaryXp ?? method.OrdinaryXp;
        var multiplier = method.Xp / (method.Stats.SmithingScarstone?.AssistedXp ?? ordinary);
        return method with { Stats = stats, SmithingSupply = stats.SmithingSupply, OrdinaryXp = ordinary,
            Xp = (stats.SmithingScarstone?.AssistedXp ?? ordinary) * multiplier };
    }

    private sealed class SmithingCoverage(ProductionPlanRequest request, IEnumerable<SmithingOptimizationProfile> profiles, bool useBank, string skillId)
    {
        private readonly SmithingOptimizationProfile[] _profiles = profiles.ToArray();
        private CookingSupply[]? _equipped;

        public CookingSupply[] Equipped => _equipped ??= _profiles.SelectMany(profile => profile.Potions)
            .Select(option => new CookingSupply(option.Id, (int)Math.Min(int.MaxValue, option.Quantity), 0, option.Preservation))
            .Concat(_profiles.SelectMany(profile => profile.Chisels.Concat(profile.Scarstone is { } stone ? [stone] : []))
                .Select(stone => new CookingSupply(stone.SupplyId, (int)Math.Min(int.MaxValue, stone.Quantity), stone.DoublingBonus, stone.Preservation)))
            .Concat(_profiles.Select(profile => profile.RuneTool).OfType<RuneOutputSupply>()
                .Select(tool => new CookingSupply(tool.Id, (int)Math.Min(int.MaxValue, tool.Quantity),
                    tool.DoublingBonus, tool.Preservation)))
            .Concat(_profiles.SelectMany(profile => profile.Catalysts ?? []).Select(option =>
                new CookingSupply(option.Supply.Id, option.Supply.Quantity, option.Supply.DoublingBonus, option.Supply.Preservation)))
            .Concat(_profiles.SelectMany(profile => profile.Firemaking?.Options ?? []).Select(option =>
                new CookingSupply(option.Charge.ItemId, (int)Math.Min(int.MaxValue, option.Charge.Quantity),
                    -option.Percent, option.Charge.Preservation)))
            .GroupBy(option => option.Id, StringComparer.Ordinal).Select(group => group.MaxBy(option => option.Equipped)!).ToArray();

        public bool HasOptions => _profiles.Length > 0;
        public bool Crafting => _profiles.Any(profile => profile.Crafting);
        public string? PreparationSkill => Crafting ? skillId : null;

        public int Owned(string id) => (int)Math.Clamp((decimal)(Equipped.FirstOrDefault(option => option.Id == id)?.Equipped ?? 0) +
            (useBank ? request.Inventory.GetItemQuantity(id).GetValueOrDefault() : 0), 0, int.MaxValue);

        public bool NeedsProcurement(SmithingConfiguration setup) => setup.Potion is { } id && setup.Doses > Owned(id) ||
            setup.Tool is { } tool && setup.Stones > Owned(tool) || setup.Blackstones > 0 && setup.Blackstones > Owned(FiremakingBlackstone);

        public IEnumerable<SmithingConfiguration> Candidates(double steps, double crafts, Func<string, int, int> bankFunded,
            Func<string, IReadOnlyList<int>> batchSizes, Func<SmithingConfiguration?> preferredOwned)
        {
            if (skillId == "MelvorBase:Firemaking")
            {
                foreach (var configuration in FiremakingCandidates(crafts, bankFunded, batchSizes, preferredOwned))
                    yield return configuration;
                yield break;
            }
            if (Crafting)
            {
                foreach (var configuration in CraftingCandidates(steps, crafts, bankFunded, batchSizes, preferredOwned))
                    yield return configuration;
                yield break;
            }
            var seen = new HashSet<SmithingConfiguration>();
            var stones = Owned(SmithingScarstoneSupply.ItemId);
            var stepLimit = (int)Math.Clamp(Math.Ceiling(steps), 1, int.MaxValue);
            var stoneLimit = (int)Math.Clamp(Math.Ceiling(crafts), 1, int.MaxValue);
            var ids = _profiles.SelectMany(profile => profile.Potions).Select(option => option.Id).Distinct(StringComparer.Ordinal).ToArray();
            var counts = new[] { 0, Math.Min(stones, stoneLimit), stones }.Distinct().ToArray();
            foreach (var count in counts.Where(count => count > 0))
                if (seen.Add(new(null, 0, count)))
                    yield return new(null, 0, count);
            // First give every owned variant and compatible combination an opportunity.
            foreach (var id in ids)
                foreach (var dose in new[] { Math.Min(Owned(id), stepLimit), Owned(id) }.Where(dose => dose > 0).Distinct())
                    foreach (var count in counts)
                        if (seen.Add(new(id, dose, count)))
                            yield return new(id, dose, count);
            if (!useBank)
                yield break;
            var fundedCounts = new Dictionary<string, int>();
            int Funded(string id)
            {
                if (!fundedCounts.TryGetValue(id, out var funded))
                    fundedCounts[id] = funded = bankFunded(id, Math.Max(0, stepLimit - Owned(id)));
                return funded;
            }
            if (preferredOwned() is { Potion: { } preferredId } preferred && Owned(preferredId) < stepLimit)
            {
                var owned = Owned(preferredId);
                var funded = Funded(preferredId);
                foreach (var dose in new[] { owned + funded }.Concat(FundedIntermediateQuantities(owned, funded, batchSizes(preferredId))))
                    if (dose > owned && seen.Add(preferred with { Doses = dose }))
                        yield return preferred with { Doses = dose };
            }
            foreach (var id in ids.Where(id => Owned(id) < stepLimit))
            {
                var funded = Funded(id);
                if (funded <= 0)
                    continue;
                foreach (var count in counts)
                    if (seen.Add(new(id, Owned(id) + funded, count)))
                        yield return new(id, Owned(id) + funded, count);
            }
            foreach (var id in ids.Where(id => Owned(id) < stepLimit))
                foreach (var count in counts)
                    if (seen.Add(new(id, stepLimit, count)))
                        yield return new(id, stepLimit, count);
            // Compare full and partial coverage for every potion, including recipes
            // funded by a finite amount of banked brewing ingredients.
            foreach (var id in ids)
            {
                var owned = Owned(id);
                if (owned >= stepLimit)
                    continue;
                var preservation = Equipped.First(option => option.Id == id).Preservation;
                var expected = (int)Math.Clamp(Math.Ceiling(stepLimit * (1 - preservation)), 1, stepLimit);
                var funded = Funded(id);
                foreach (var dose in new[] { owned + funded, Math.Max(owned, expected / 4), Math.Max(owned, expected / 2), expected, stepLimit }
                    .Concat(FundedIntermediateQuantities(owned, funded, batchSizes(id)))
                    .Where(dose => dose > owned).Distinct())
                    foreach (var count in counts)
                        if (seen.Add(new(id, dose, count)))
                            yield return new(id, dose, count);
            }
        }

        private IEnumerable<SmithingConfiguration> FiremakingCandidates(double burns,
            Func<string, int, int> bankFunded, Func<string, IReadOnlyList<int>> batchSizes,
            Func<SmithingConfiguration?> preferredOwned)
        {
            var full = (int)Math.Clamp(Math.Ceiling(burns), 1, int.MaxValue);
            var owned = Equipped.ToDictionary(option => option.Id, option => Math.Min(full, Owned(option.Id)));
            var seen = new HashSet<SmithingConfiguration>();
            foreach (var setup in Combinations(owned))
                if (seen.Add(setup)) yield return setup;
            if (!useBank) yield break;
            var funded = new Dictionary<string, int>(owned);
            foreach (var option in Equipped)
                if (owned[option.Id] < full)
                    funded[option.Id] += bankFunded(option.Id, full - owned[option.Id]);
            foreach (var setup in Combinations(funded))
                if (seen.Add(setup)) yield return setup;

            var preferred = preferredOwned() ?? default;
            foreach (var option in Equipped.OrderByDescending(option => option.Id == preferred.Potion ||
                option.Id == preferred.Tool || option.Id == FiremakingBlackstone && preferred.Blackstones > 0))
            {
                var id = option.Id;
                var stock = owned[id];
                if (stock >= full) continue;
                var batches = batchSizes(id);
                var first = Math.Min(full, stock + (long)batches.DefaultIfEmpty(1).Min());
                var expected = (int)Math.Clamp(Math.Ceiling(full * (1 - option.Preservation)), 1, full);
                foreach (var quantity in FundedIntermediateQuantities(stock, funded[id] - stock, batches)
                    .Concat([(int)first, expected, full]).Where(quantity => quantity > stock).Distinct())
                {
                    var extension = Extend(preferred, id, quantity);
                    if (seen.Add(extension)) yield return extension;
                    var alone = Extend(default, id, quantity);
                    if (seen.Add(alone)) yield return alone;
                }
            }
            // Include compatible timed lots even when none of those recipes is bank-funded.
            var timed = owned.ToDictionary(row => row.Key, row => (int)Math.Min(full,
                Math.Max(funded[row.Key], row.Value + (long)batchSizes(row.Key).DefaultIfEmpty(1).Min())));
            foreach (var setup in Combinations(timed))
                if (seen.Add(setup)) yield return setup;
            foreach (var setup in Combinations(owned.ToDictionary(row => row.Key, _ => full)))
                if (seen.Add(setup)) yield return setup;

            static SmithingConfiguration Extend(SmithingConfiguration setup, string id, int quantity) =>
                id == FiremakingBlackstone ? setup with { Blackstones = quantity }
                : id == FiremakingTinderbox ? setup with { Tool = id, Stones = quantity }
                : setup with { Potion = id, Doses = quantity };

            static IEnumerable<SmithingConfiguration> Combinations(Dictionary<string, int> stock)
            {
                var blackstone = stock.GetValueOrDefault(FiremakingBlackstone);
                var tinderbox = stock.GetValueOrDefault(FiremakingTinderbox);
                var potions = stock.Where(row => row.Key is not (FiremakingBlackstone or FiremakingTinderbox) && row.Value > 0)
                    .Select(row => new SmithingConfiguration(row.Key, row.Value, 0)).Prepend(default);
                foreach (var potion in potions)
                    foreach (var stone in new[] { 0, blackstone }.Distinct())
                        foreach (var tool in new[] { 0, tinderbox }.Distinct())
                            if (potion.Doses > 0 || stone > 0 || tool > 0)
                                yield return potion with { Blackstones = stone, Stones = tool, Tool = tool > 0 ? FiremakingTinderbox : null };
            }
        }

        private IEnumerable<SmithingConfiguration> CraftingCandidates(double steps, double crafts,
            Func<string, int, int> bankFunded, Func<string, IReadOnlyList<int>> batchSizes,
            Func<SmithingConfiguration?> preferredOwned)
        {
            var potions = _profiles.SelectMany(profile => profile.Potions).GroupBy(option => option.Id)
                .ToDictionary(group => group.Key, group => group.ToArray());
            var tools = _profiles.SelectMany(profile => profile.Chisels.Select(tool => tool.SupplyId)
                .Concat(profile.RuneTool is { } runeTool ? [runeTool.Id] : [])
                .Concat((profile.Catalysts ?? []).Select(catalyst => catalyst.Supply.Id))).Distinct().ToArray();
            var completionPotion = skillId is "MelvorBase:Runecrafting" or "MelvorBase:Herblore";
            var limits = Equipped.ToDictionary(supply => supply.Id, supply =>
                supply.Preservation == 1 ? 1 : (int)Math.Clamp(Math.Ceiling(potions.TryGetValue(supply.Id, out var eligible)
                    ? eligible.All(option => !option.ConsumesOnRecipe) ? 1 : completionPotion ? crafts : steps : crafts), 1, int.MaxValue));
            var seen = new HashSet<SmithingConfiguration>();
            var owned = Equipped.Where(supply => Owned(supply.Id) > 0).SelectMany(supply =>
                new[] { Math.Min(Owned(supply.Id), limits[supply.Id]), Owned(supply.Id) }
                    .Concat(potions.TryGetValue(supply.Id, out var variants) && variants.Any(option =>
                        !option.ConsumesOnRecipe && (option.MaterialPreservationBonus > 0 || option.OrdinaryProduct is not null)) ? [1] : Array.Empty<int>())
                    .Distinct().Select(quantity => supply with { Equipped = quantity })).ToArray();
            var ownedSetups = Setups(owned).ToArray();
            foreach (var setup in ownedSetups)
                if (seen.Add(setup)) yield return setup;
            if (!useBank) yield break;
            var preferred = preferredOwned();
            var fundedCounts = new Dictionary<string, int>();
            var ordered = Equipped.OrderByDescending(supply => supply.Id == preferred?.Potion || supply.Id == preferred?.Tool)
                .ThenByDescending(supply => potions.TryGetValue(supply.Id, out var variants) &&
                    variants.Any(option => option.OrdinaryProduct is not null))
                .ThenByDescending(supply => potions.TryGetValue(supply.Id, out var variants)
                    ? variants.Max(option => option.SkipBonus) : supply.Proficiency).ToArray();
            foreach (var supply in ordered)
            {
                var id = supply.Id;
                var stock = Owned(id);
                if (stock >= limits[id])
                    continue;
                var funded = bankFunded(id, limits[id] - stock);
                fundedCounts[id] = funded;
                if (funded <= 0)
                    continue;
                var endpoint = supply with { Equipped = stock + funded };
                if (preferred is { } incumbent)
                {
                    var combined = potions.ContainsKey(id) ? incumbent with { Potion = id, Doses = endpoint.Equipped }
                        : incumbent with { Tool = id, Stones = endpoint.Equipped };
                    if (seen.Add(combined)) yield return combined;
                }
                foreach (var setup in Setups([endpoint, .. owned.Where(option => option.Id != id)])
                    .Where(setup => setup.Potion == id && setup.Doses == endpoint.Equipped ||
                        setup.Tool == id && setup.Stones == endpoint.Equipped))
                    if (seen.Add(setup)) yield return setup;
            }
            foreach (var supply in ordered)
            {
                var id = supply.Id;
                var stock = Owned(id);
                var full = limits[id];
                if (stock >= full) continue;
                var funded = fundedCounts.GetValueOrDefault(id);
                var expected = (int)Math.Clamp(Math.Ceiling(full * (1 - supply.Preservation)), 1, full);
                var batches = batchSizes(id);
                // The bank prefix probes direct stock. A small timed lot can still fit
                // when artisan potion ingredients must first be produced.
                var firstBatch = skillId is ("MelvorBase:Beastcrafting" or "MelvorBase:Fletching" or "MelvorBase:Runecrafting" or "MelvorBase:Herblore") && funded == 0
                    ? Math.Min(full, stock + (long)batches.DefaultIfEmpty(1).Min()) : stock;
                var quantities = (potions.TryGetValue(id, out var variants) && variants.Any(option =>
                        !option.ConsumesOnRecipe && (option.MaterialPreservationBonus > 0 || option.OrdinaryProduct is not null)) ? new[] { 1 } : Array.Empty<int>())
                    .Concat([(int)firstBatch, stock + funded, expected])
                    .Concat(FundedIntermediateQuantities(stock, funded, batches)).Append(full)
                    .Where(quantity => quantity > stock).Distinct();
                foreach (var quantity in quantities)
                {
                    var extension = supply with { Equipped = quantity };
                    if (preferred is { } incumbent)
                    {
                        var combined = potions.ContainsKey(id) ? incumbent with { Potion = id, Doses = quantity }
                            : incumbent with { Tool = id, Stones = quantity };
                        if (seen.Add(combined)) yield return combined;
                    }
                    foreach (var setup in Setups([.. owned.Where(option => option.Id != id), extension])
                        .Where(setup => setup.Potion == id && setup.Doses == quantity || setup.Tool == id && setup.Stones == quantity))
                        if (seen.Add(setup)) yield return setup;
                    // Previously probed supplies can also be funded together. Keep this
                    // extension bounded to the maximum bank-funded and midpoint quantities.
                    foreach (var other in Equipped.Where(option => potions.ContainsKey(option.Id) != potions.ContainsKey(id) &&
                        fundedCounts.GetValueOrDefault(option.Id) > 0))
                    {
                        var opening = Owned(other.Id);
                        var extra = fundedCounts[other.Id];
                        foreach (var otherQuantity in new[] { opening + extra, opening + (int)Math.Ceiling(extra / 2d) }.Distinct())
                            foreach (var setup in Setups([extension, other with { Equipped = otherQuantity }])
                                .Where(setup => setup.Potion is not null && setup.Tool is not null))
                                if (seen.Add(setup)) yield return setup;
                    }
                }
            }
            // Compare fully funded two-slot configurations within the existing work allowance.
            foreach (var potion in potions.Keys)
                foreach (var tool in tools)
                {
                    var potionFunded = Math.Min(limits[potion], Owned(potion) + fundedCounts.GetValueOrDefault(potion));
                    var toolFunded = Math.Min(limits[tool], Owned(tool) + fundedCounts.GetValueOrDefault(tool));
                    foreach (var setup in new[] { new SmithingConfiguration(potion, potionFunded, toolFunded, tool),
                        new SmithingConfiguration(potion, limits[potion], limits[tool], tool) })
                        if (setup.Doses > 0 && setup.Stones > 0 && seen.Add(setup)) yield return setup;
                }

            IEnumerable<SmithingConfiguration> Setups(CookingSupply[] supplies)
            {
                foreach (var potion in supplies.Where(supply => potions.ContainsKey(supply.Id)))
                    foreach (var tool in supplies.Where(supply => tools.Contains(supply.Id)))
                        yield return new(potion.Id, potion.Equipped, tool.Equipped, tool.Id);
                foreach (var supply in supplies)
                    yield return potions.ContainsKey(supply.Id) ? new(supply.Id, supply.Equipped, 0)
                        : new(null, 0, supply.Equipped, supply.Id);
            }
        }

        public CookingSupply[] Supplies(SmithingConfiguration setup) => Equipped.Where(option =>
                option.Id == setup.Potion && setup.Doses > 0 || option.Id == FiremakingBlackstone && setup.Blackstones > 0 || option.Id == (setup.Tool ?? SmithingScarstoneSupply.ItemId) && setup.Stones > 0)
            .OrderBy(option => option.Id == (setup.Tool ?? SmithingScarstoneSupply.ItemId) ? 0 : 1)
            .Select(option => option with { Equipped = option.Id == FiremakingBlackstone ? setup.Blackstones : option.Id == (setup.Tool ?? SmithingScarstoneSupply.ItemId) ? setup.Stones : setup.Doses }).ToArray();
    }

    private static string ArtisanConsumableSkill(string? skillId) =>
        skillId is "MelvorBase:Crafting" or "MelvorBase:Beastcrafting" or "MelvorBase:Fletching" or "MelvorBase:Runecrafting" or "MelvorBase:Herblore" or "MelvorBase:Firemaking" ? skillId : "MelvorBase:Smithing";

    private static SmithingCoverage SmithingOptions(ProductionPlanRequest request, bool useBank, string? skillId = null)
    {
        var skill = ArtisanConsumableSkill(skillId ?? request.Target.SourceSkillId);
        return new(request, (request.Recipes ?? []).Where(row => row.EntityId == skill)
            .Select(row => row.Stats?.SmithingOptimization).OfType<SmithingOptimizationProfile>(), useBank, skill);
    }

    private static (double Crafts, double Steps) SmithingHorizon(ProductionPlanRequest request, ProductionChainNode node)
    {
        var crafts = 0d;
        var steps = 0d;
        Visit(node);
        return (Math.Max(1, crafts), Math.Max(1, steps));

        void Visit(ProductionChainNode row)
        {
            if (row.RecipeId is { } id && request.Recipes?.FirstOrDefault(recipe => recipe.RecipeId == id)?.Stats is { SmithingOptimization: not null } stats)
            {
                var count = (double)(row.ExpectedCrafts ?? row.CraftsRequired ?? 0);
                crafts += count;
                steps += count * (stats.Steps ?? 1);
            }
            foreach (var child in row.Ingredients ?? [])
                Visit(child);
        }
    }

    private static ProductionChainNode OptimizeSmithingProduction(ProductionPlanRequest request, ProductionTarget target,
        ProductionChainNode incumbent, Lazy<HuntingProgressionForecaster.Scratch> huntingScratch,
        CancellationToken token = default, OptionalSearchLimit? work = null, Scenario.PilotFundingCache? pilotFunding = null)
    {
        if (target.SourceSkillId is not ("MelvorBase:Smithing" or "MelvorBase:Crafting" or "MelvorBase:Beastcrafting" or "MelvorBase:Fletching" or "MelvorBase:Runecrafting" or "MelvorBase:Herblore" or "MelvorBase:Firemaking") || target.SourceRecipeId is null ||
            incumbent.IsLocked || incumbent.UsesBaseStats || request.Recipes?.FirstOrDefault(row => row.RecipeId == target.SourceRecipeId)?.Stats?.SmithingOptimization is null)
            return incumbent;
        var options = SmithingOptions(request, true, target.SourceSkillId);
        if (!options.HasOptions)
            return incumbent;
        var catalog = GetCatalog(request);
        var scenario = new Scenario(request, catalog, false, cancellationToken: token, rankedTarget: target, huntingScratch: huntingScratch);
        scenario._pilotFundingCache = pilotFunding;
        var risk = request.Model == CalculationModel.Expected ? .05 : .01;
        // Compare Mining assistance on the captured Smithing loadout before optional search can expire.
        var equipped = scenario.CompareRuniteParent(target, Allocations.Empty, risk, incumbent);
        var ordinary = scenario.SmithingTarget(target, default, Allocations.Empty, risk) with
        { SmithingPotionTiming = options.Crafting ? null : "Suggested route uses Smithing without consumable bonuses." };
        var best = BetterSmithingPlan(ordinary, equipped) ? ordinary : equipped;
        var horizon = SmithingHorizon(request, ordinary);
        // A burn-count target names the input log. Gathering that log to prepare
        // consumables is legitimate; the resolver still guards dependency cycles.
        string[] exclusions = target.SourceSkillId == "MelvorBase:Firemaking" &&
            target.Unit == ProductionTargetUnit.CompletedCrafts ? [] : [target.ItemId];
        work ??= OptionalSearchLimit.Adaptive(token);
        scenario.OptionalCookingWork = work;
        work.Resume();
        try
        {
            var started = new HashSet<(string?, string?, bool, bool)>();
            SmithingConfiguration? bestOwned = null;
            best = CompareOptional(best, options.Candidates(horizon.Steps, horizon.Crafts,
                    (id, limit) =>
                    {
                        scenario.SelectSmithingConfiguration(default);
                        return scenario.CookingBankProduction(id, limit, risk / 4,
                            target.SourceSkillId == "MelvorBase:Herblore" ? null : exclusions);
                    }, scenario.CookingProcurementBatchSizes, () => bestOwned)
                .Select<SmithingConfiguration, Func<ProductionChainNode, ProductionChainNode?>>(setup => current =>
                {
                    token.ThrowIfCancellationRequested();
                    work.Candidates++;
                    var procurement = options.NeedsProcurement(setup);
                    var extension = procurement && !started.Add((setup.Potion, setup.Tool, setup.Stones > 0, setup.Blackstones > 0));
                    if (extension && !work.TryBeginCandidate(true, .1))
                        return null;
                    var funded = scenario.SmithingProcurement(options, setup, risk / 2, exclusions);
                    if (funded.Preparation is not { } prep)
                    {
                        if (extension) work.EndCandidate(false, false);
                        return null;
                    }
                    var remaining = target;
                    var prepared = target.SourceSkillId == "MelvorBase:Herblore" &&
                        target.Unit is ProductionTargetUnit.Items or ProductionTargetUnit.SingleProductItems
                        ? (long)Math.Clamp(decimal.Floor(funded.Ledger.Produced?.GetValueOrDefault(target.ItemId) ?? 0), 0, target.Quantity)
                        : 0;
                    if (prepared > 0)
                        remaining = new(target.ItemId, target.Quantity - prepared)
                        { SourceSkillId = target.SourceSkillId, SourceRecipeId = target.SourceRecipeId, Unit = target.Unit };
                    var result = remaining.Quantity == 0
                        ? ordinary with { CraftsRequired = 0, ExpectedCrafts = 0, PreparationDuration = TimeSpan.Zero,
                            ProductionDuration = TimeSpan.Zero, Ingredients = [] }
                        : scenario.SmithingTarget(remaining, setup, funded.Ledger, risk / 2);
                    if (prepared > 0)
                        result = result with { RequiredQuantity = target.Quantity, ShortageQuantity = target.Quantity };
                    var rows = CookingSupplyRows(options.Supplies(setup), options.Equipped, funded.Costs, request.Inventory).ToArray();
                    var preparation = AddTime(result.PreparationDuration, prep);
                    result = result with { PreparationDuration = preparation, TotalDuration = AddTime(preparation, result.ProductionDuration),
                        ScheduledPreparation = result.ScheduledPreparation is { } scheduled ? AddTime(scheduled, prep) : null,
                        Ingredients = [.. rows, .. result.Ingredients ?? []],
                        SmithingPotionTiming = "Suggested consumables are allocated from the listed supplies. Equip and refill manually. " +
                            result.SmithingPotionTiming?.Replace("equipped ", "planned ", StringComparison.OrdinalIgnoreCase) };
                    var improved = BetterSmithingPlan(result, current);
                    if (extension) work.EndCandidate(result.TotalDuration.HasValue, improved);
                    if (!procurement && (improved || bestOwned is null && result.TotalDuration == current.TotalDuration &&
                        !HasBudgetGap(result) && !HasFundingGap(result))) bestOwned = setup;
                    return improved ? result : null;
                }), node => HasBudgetGap(node) || HasFundingGap(node) ? TimeSpan.MaxValue : node.TotalDuration ?? TimeSpan.MaxValue);
        }
        finally { work.Pause(); }
        return work.IsExhausted || work.Measurement().Deferred > 0 ? best with
        { SmithingPotionTiming = (best.SmithingPotionTiming is { } note ? note + " " : "") +
            "The consumable comparison was limited by the calculation budget." } : best;
    }

    private static bool BetterSmithingPlan(ProductionChainNode candidate, ProductionChainNode incumbent) =>
        candidate.TotalDuration is { } duration && !HasBudgetGap(candidate) && !HasFundingGap(candidate) &&
        (incumbent.TotalDuration is null || duration < incumbent.TotalDuration || HasBudgetGap(incumbent) || HasFundingGap(incumbent));

    private sealed partial class Scenario
    {
        private SmithingConfiguration? _smithingConfiguration;

        internal LevelEvaluation SmithingProcurement(SmithingCoverage options, SmithingConfiguration setup, double risk,
            IReadOnlyList<string>? trainingProducts = null)
        {
            _smithingConfiguration = default(SmithingConfiguration);
            if (!options.Crafting && setup.Stones > options.Owned(SmithingScarstoneSupply.ItemId))
                return new(Allocations.Empty, [], null);
            var supplies = options.Supplies(setup);
            if (!CanProcureCooking(supplies, options.Equipped, out _))
                return new(Allocations.Empty, [], null);
            var funded = CookingProcurement(Allocations.Empty, supplies, options.Equipped, risk,
                options.PreparationSkill == "MelvorBase:Herblore" ? null : trainingProducts, options.PreparationSkill);
            if (funded.Costs.Any(cost => cost.Id == SmithingScarstoneSupply.ItemId && cost.ShortageQuantity > 0))
                return new(Allocations.Empty, [], null);
            return funded;
        }

        internal ProductionChainNode SmithingTarget(ProductionTarget target, SmithingConfiguration setup, Allocations opening, double risk)
        {
            _smithingConfiguration = setup;
            _allocations = opening;
            var material = new Material(ProductionMaterialKind.Item, target.ItemId);
            var incumbent = Resolve(material, target.Quantity, allocateStock: false, confidenceRisk: risk).Node;
            return CompareRuniteParent(target, opening, risk, incumbent);
        }

        internal ProductionChainNode CompareRuniteParent(ProductionTarget target, Allocations opening, double risk,
            ProductionChainNode incumbent)
        {
            if (target.SourceSkillId != "MelvorBase:Smithing" || incumbent.TotalDuration is null ||
                _pilotParents >= 3 || FindRecursiveShortage(incumbent, item =>
                    HasRecursiveGatheringProfile(item, RecursiveSupplyFamily.Mining)) is not { } product)
                return incumbent;
            var retained = _allocations;
            _pilotParents++;
            _allocations = opening;
            _recursivePilot = new(RecursiveSupplyFamily.Mining, product);
            try
            {
                var candidate = Resolve(new(ProductionMaterialKind.Item, target.ItemId), target.Quantity,
                    allocateStock: false, confidenceRisk: risk).Node;
                if (candidate.TotalDuration < incumbent.TotalDuration && BetterSmithingPlan(candidate, incumbent)) return candidate;
            }
            finally { _recursivePilot = null; }
            _allocations = retained;
            return incumbent;
        }

        internal void SelectSmithingConfiguration(SmithingConfiguration setup) => _smithingConfiguration = setup;
    }
}
