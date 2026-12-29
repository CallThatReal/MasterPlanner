// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using RectangleF = System.Drawing.RectangleF;
using SizeF = System.Drawing.SizeF;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.Actions;
using GamesByMalcs.Melvor2.Components.Actions.Conditions;
using GamesByMalcs.Melvor2.Components.ArtisanAction;
using GamesByMalcs.Melvor2.Components.CategorizedCraftingAction;
using GamesByMalcs.Melvor2.Components.Equipment;
using GamesByMalcs.Melvor2.Components.Equipment.Triggers;
using GamesByMalcs.Melvor2.Components.ItemUpgrading;
using GamesByMalcs.Melvor2.Components.Toolbelt;
using GamesByMalcs.Melvor2.Components.Toolbelt.Triggers;
using GamesByMalcs.Melvor2.Components.Experience;
using GamesByMalcs.Melvor2.Components.MasteryGuild;
using GamesByMalcs.Melvor2.Components.Statistics;
using GamesByMalcs.Melvor2.Conditions;
using GamesByMalcs.Melvor2.Entities.Agility;
using GamesByMalcs.Melvor2.Entities.Agility.Statistics;
using GamesByMalcs.Melvor2.Data.Items;
using GamesByMalcs.Melvor2.Data.Recipes;
using GamesByMalcs.Melvor2.Entities;
using GamesByMalcs.Melvor2.Entities.Bank.Triggers;
using GamesByMalcs.Melvor2.Entities.Beastcrafting;
using GamesByMalcs.Melvor2.Entities.Cooking;
using GamesByMalcs.Melvor2.Entities.Cooking.Goals;
using GamesByMalcs.Melvor2.Entities.Crafting;
using GamesByMalcs.Melvor2.Entities.Firemaking;
using GamesByMalcs.Melvor2.Entities.Fishing;
using GamesByMalcs.Melvor2.Entities.Hunting;
using GamesByMalcs.Melvor2.Entities.Hunting.Goals;
using GamesByMalcs.Melvor2.Entities.Thieving;
using GamesByMalcs.Melvor2.Entities.Thieving.Goals;
using GamesByMalcs.Melvor2.Entities.Quests;
using GamesByMalcs.Melvor2.Entities.Woodcutting;
using GamesByMalcs.Melvor2.Entities.Mining;
using GamesByMalcs.Melvor2.Entities.Mining.Goals;
using GamesByMalcs.Melvor2.Entities.Woodcutting.Goals;
using GamesByMalcs.Melvor2.Entities.Fletching;
using GamesByMalcs.Melvor2.Entities.Herblore;
using GamesByMalcs.Melvor2.Entities.Herblore.Goals;
using GamesByMalcs.Melvor2.Entities.Runecrafting;
using GamesByMalcs.Melvor2.Entities.Smithing;
using Godot;
using MelvorModLoader;
using MasterPlanner.Core;
using MasterPlanner.GameIntegration;

namespace MasterPlanner;

internal sealed partial class MasteryPlan(ModContext context)
{
    private const ulong CheckInterval = CharacterMonitor.PlanRefreshIntervalMilliseconds;
    private SceneTree PlannerTree => context.Tree;
    private sealed record Objective(string Title, string? ItemId = null, string? ItemGainedRecipeId = null,
        ICategorizedRecipe<RecipeCategory>[]? Recipes = null, bool ShowRecipeChoice = false,
        GatheringObjective? Gathering = null, AgilityLevelObjective? AgilityLevel = null, EquipmentObjective? Equipment = null,
        int? FiremakingLevel = null, int? CookingLevel = null, bool CookingGold = false, int? SmithingLevel = null, bool SmithingGold = false, bool SmithingCompletion = false, int? StepArtisanLevel = null, bool StepArtisanRanking = false,
        HuntingDiscoveryObjective? HuntingDiscovery = null, int? HuntingLevel = null, int? AstrologyLevel = null, int? ThievingLevel = null);
    private sealed record EquipmentObjective(Item Item, EquipmentMastery.Acquisition Route)
    {
        internal bool ShopOnly => Route == EquipmentMastery.Acquisition.Shop;
    }
    private IReadOnlyDictionary<string, List<EquipmentLootReader.Source>>? _equipmentLootCatalog;
    private IReadOnlyDictionary<string, ItemUpgrade>? _upgradeCatalog;
    private IReadOnlyDictionary<string, List<EquipmentLootReader.Source>>? _upgradeLootCatalog;
    private IReadOnlyList<object?>? _upgradeInputs;
    private ProductionChainNode? _upgradeEstimate;
    private string[] _equipmentLootChoices = [];
    private string? _equipmentLootSelection;
    private sealed record AgilityLevelObjective(AgilityEntity Skill, int Level, AgilityTechnique? Technique = null)
    {
        public string TargetId => Technique?.Id ?? Skill.Id;
        public int? CurrentLevel => Technique is { } technique
            ? Skill.Techniques.ActiveTechniques.GetValueOrDefault(technique)?.Experience?.Level : Skill.Experience?.Level;
    }
    private sealed record GatheringChoice(string Id, string Name, Texture2D? Icon, string? CourseId = null, string? Location = null);
    private sealed record GatheringObjective(string SkillId, string Unit, GatheringChoice[] Choices,
        string? RareItemId = null, string? AgilityRewardItemId = null, bool RequireFailureFreeCapture = false,
        string? RequiredHuntingBaitId = null, int? WoodcuttingLevel = null, int? FishingLevel = null, int? MiningLevel = null,
        string? MiningRewardItem = null)
    {
        public bool HasRecommendedGatheringRoute => UsesWoodcuttingRoutes && (Unit is "GP" or "sticks" || WoodcuttingLevel.HasValue) || FishingLevel.HasValue || IsFishingGold || UsesMiningRoutes && Unit != "breaks";
        public bool UsesMiningRoutes => SkillId == "MelvorBase:Mining";
        public bool IsFishingGold => SkillId == "MelvorBase:Fishing" && Unit == "GP";
        public bool UsesWoodcuttingRoutes => SkillId == "MelvorBase:Woodcutting";
    }

    private const string PercentPath = "MainContainer/HBoxContainer2/PercentProgress";
    private const string ObjectivePath = "MainContainer/UpperMargins/HBoxContainer/VBoxContainer/GoalDescription";
    private const string RuneGoalCategoryId = "MelvorBase:RunecraftingRunes";
    private static readonly Vector2 ProductionWindowSize = new(450, 650);

    private readonly Dictionary<string, PlanButton> _buttons = new(StringComparer.Ordinal);
    private readonly HashSet<string> _reportedIssues = new(StringComparer.Ordinal);
    private readonly MasteryCompletion _completion = new();
    private readonly MasteryRecipeSelection _recipeSelection = new();
    private readonly EquipmentMastery _equipmentMastery = new();
    private AddonWindow? _window;
    private ProductionPlanView? _productionView;
    private (string Id, ActiveMasteryGuildTask Task, Objective Objective, Game Game)? _selection;
    private int _selectedRecipe;
    private bool? _sacrificialAnvilOverride;
    private readonly Dictionary<string, bool> _smithingAnvilChoices = new(StringComparer.Ordinal);
    private string? _selectedTrap;
    private readonly Dictionary<string, string> _manualHuntingTraps = new(StringComparer.Ordinal);
    private readonly Dictionary<string, bool> _manualHuntingBait = new(StringComparer.Ordinal);
    private string? _manualFishingBait;
    private Item?[] _fishingBaitChoices = [];
    private HuntingTrapChoice[] _trapChoices = [];
    internal sealed record HuntingTrapChoice(string Key, string Label, Texture2D? Icon,
        Item? Trap, bool Trapless, RecipeRequirementGroup? Requirements = null);
    private IReadOnlyList<object?>? _lastInputs;
    private TechniquePlanRequest? _techniqueRequest;
    private OpeningRankingWork<TechniquePlanRequest, AgilityProgressionForecast>? _techniqueWork;
    private IReadOnlyList<TechniqueCourse> _renderedTechniqueCourses = [];
    private bool _guaranteedAgilityOnly;
    private bool _includeArenas;
    private readonly HashSet<string> _agilityArenaChoices = new(StringComparer.Ordinal);
    private string? _selectedTechniquePathId;
    private sealed record TechniqueCourse(string Id, string Name, Texture2D? Icon, bool Locked,
        IReadOnlyList<RecipeRequirement> Prerequisites);
    private sealed record TechniquePlanRequest(Game Game, ActiveMasteryGuildTask Task, AgilityLevelObjective Goal, int? Level,
        IReadOnlyList<TechniqueCourse> Courses, int Selected, string? RequestedPath, AgilityProgressionPath? ManualPath,
        IReadOnlyList<AgilityProgressionPath> Candidates, (string Id, int Cap)[] Caps, bool GuaranteedOnly, bool IncludeArenas,
        long? ArenaTicketStock);
    private sealed record HuntingMethod(string AnimalId, string? Trap, bool? UseBait);
    private readonly Dictionary<string, HuntingMethod> _retainedHuntingMethods = new(StringComparer.Ordinal);
    private HuntingMethod? _rankedHuntingMethod;
    private sealed class HuntingRankingRequest(Game game, ActiveMasteryGuildTask task, long remaining,
        ProductionInventory inventory, IReadOnlyDictionary<string, GatheringActivitySnapshot> activities,
        IReadOnlyDictionary<string, ActiveHuntingAnimal> wrappers, GatheringObjectiveTarget? selectedTarget = null)
    {
        public Game Game { get; } = game;
        public ActiveMasteryGuildTask Task { get; } = task;
        public long Remaining { get; } = remaining;
        public ProductionInventory Inventory { get; } = inventory;
        public IReadOnlyDictionary<string, GatheringActivitySnapshot> Activities { get; } = activities;
        public IReadOnlyDictionary<string, ActiveHuntingAnimal> Wrappers { get; } = wrappers;
        public GatheringObjectiveTarget? SelectedTarget { get; } = selectedTarget;
        public int AnimalIndex { get; set; }
        public List<HuntingRanking.Candidate> Candidates { get; } = [];
        public Dictionary<int, HuntingTrapChoice[]> TrapChoices { get; } = [];
        public bool CaptureStarted { get; set; }
        public IEnumerator<ProductionPlanRequest?>? Capture { get; set; }
        public ProductionPlanRequest? Acquisition { get; set; }
    }
    private sealed record OpeningRankingWork<TRequest, TResult>(TRequest Request, CancellationTokenSource Cancellation,
        Task<TResult?> Task) where TResult : class;
    private HuntingRankingRequest? _huntingRanking;
    private OpeningRankingWork<HuntingRankingRequest, HuntingRanking.Result>? _huntingWork;
    private sealed class RecipeRankingRequest(Game game, ActiveMasteryGuildTask task, Objective objective,
        (double? Current, double? Required) progress, CalculationModel model, ProductionChainCalculator.RecipeCandidate fallback,
        bool compareCompleteRoutes, bool? anvilOverride = null)
    {
        public Game Game { get; } = game;
        public ActiveMasteryGuildTask Task { get; } = task;
        public Objective Objective { get; } = objective;
        public (double? Current, double? Required) Progress { get; } = progress;
        public CalculationModel Model { get; } = model;
        public ProductionChainCalculator.RecipeCandidate Fallback { get; } = fallback;
        public bool CompareCompleteRoutes { get; } = compareCompleteRoutes;
        public bool SelectedHerblore => !CompareCompleteRoutes && Fallback.Target.SourceSkillId == "MelvorBase:Herblore";
        public bool SelectedSmithing => !CompareCompleteRoutes && Fallback.Target.SourceSkillId == "MelvorBase:Smithing";
        public bool SelectedOnly => SelectedHerblore || SelectedSmithing;
        public bool? AnvilOverride { get; } = anvilOverride;
        public List<ProductionChainCalculator.RecipeCandidate> Candidates { get; } = [];
        public IEnumerator<ProductionPlanRequest?>? Capture { get; set; }
        public ProductionPlanRequest? Snapshot { get; set; }
        public (string Id, int Quantity, double? Preservation)[]? SmithingEquipped { get; set; }
        public SmithingRankingStock? SmithingStock { get; set; }
        public (string Slot, string? Item, bool Unlocked, double? Preservation)[]? SmithingSlots { get; set; }
    }
    private sealed record RecipeRankingResult(ProductionChainCalculator.RankedRecipe? Route, IReadOnlyList<object?>? Inputs, bool Unchanged = false);
    private RecipeRankingRequest? _recipeRanking;
    private OpeningRankingWork<RecipeRankingRequest, RecipeRankingResult>? _recipeWork;
    private IReadOnlyList<object?>? _lastRecommendedRecipeInputs;
    private ulong _nextCheck;
    private bool _complete;
    private bool _bindingUnavailable;
    private Theme? _objectiveTooltipTheme;

    // The native view exposes Bind/Unbind but has no public binding getter.
    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "get_ActiveTask")]
    private static extern ActiveMasteryGuildTask? BoundTask(MasteryGuildTaskView view);

    public void Refresh(Game? game)
    {
        if (GameAccess.IsComputingOffline)
        {
            Suspend();
            return;
        }

        try
        {
            if (!_bindingUnavailable)
            {
                var menu = GameAccess.FindGameView()?.MasteryGuild;
                if (menu is not null && menu.IsVisibleInTree())
                    RefreshButtons(menu);
                else
                    ClearButtons();
            }
        }
        catch (MissingMemberException ex)
        {
            ClearButtons();
            ReportOnce("binding", $"[WARNING] Mastery Plan binding unavailable: {OneLine(ex.Message)}");
            _bindingUnavailable = true;
        }
        catch (Exception ex)
        {
            ReportErrorOnce("refresh", "refresh", ex);
        }

        foreach (var planner in _openPlanners.ToArray())
            planner.RefreshOpenPlanner(game);
        ArrangeDockedPlanners();
    }

    private void RefreshOpenPlanner(Game? game)
    {
        // Observe completion on the existing UI poll without taking another production snapshot.
        if (_window is { Visible: true, OpeningPending: false } && !_complete && _selection is { } selection &&
            ((ReferenceEquals(game, selection.Game) && IsComplete(selection.Task, selection.Objective.Equipment is not null)) ||
                Time.GetTicksMsec() >= _nextCheck))
            RefreshPlan(game);
        if (_huntingRanking is null)
            PollHuntingRanking();
        if (_recipeRanking is null)
            PollRecipeRanking();
    }

    public void Suspend()
    {
        foreach (var planner in _openPlanners)
            planner.Suspend();
        StopThievingForecast();
        StopAstrologyForecast();
        StopWoodcuttingRoutes();
        StopFishingLevel();
        StopHuntingLevel();
        StopMiningRoutes();
        StopFiremakingLevel();
        StopHuntingRanking();
        StopRecipeRanking();
        ClearButtons();
        StopTechniqueForecast();
        if (_window is { Visible: true } window && !_complete)
        {
            _nextCheck = 0;
            window.SetRefreshEnabled(false);
            window.SetDetails("Status: Offline progression");
        }
    }

    public void Clear()
    {
        foreach (var planner in _openPlanners.ToArray())
            planner._window?.Hide();
        _windowSizes.Clear();
        _dockGameView = null;
        _nativeDockBoundaries = [];
        _equipmentLootCatalog = null;
        _upgradeCatalog = null;
        _upgradeLootCatalog = null;
        _upgradeInputs = null;
        _upgradeEstimate = null;
        _recipeSelection.Clear();
        _agilityArenaChoices.Clear();
        _smithingAnvilChoices.Clear();
        _retainedHuntingMethods.Clear();
        ClearButtons();
        ResetPlan();
        _window?.Hide();
        _window?.SetTitle("");
        _window?.SetDetails("");
    }

    private void ResetPlan(bool keepFishingBait = false, bool keepMessages = false)
    {
        _window?.CancelOpening();
        if (!keepMessages)
        {
            _completion.Close();
            _equipmentMastery.Close();
        }
        _huntingDiscoveryChoices = [];
        _selectedHuntingDiscovery = null;
        StopThievingForecast();
        StopAstrologyForecast();
        StopWoodcuttingRoutes();
        StopFishingLevel();
        StopHuntingLevel();
        StopMiningRoutes();
        StopFiremakingLevel();
        _lastLevelInputs = null;
        _equipmentLootChoices = [];
        _equipmentLootSelection = null;
        StopHuntingRanking();
        StopRecipeRanking();
        _rankedHuntingMethod = null;
        _selection = null;
        StopTechniqueForecast();
        _renderedTechniqueCourses = [];
        _sacrificialAnvilOverride = null;
        _guaranteedAgilityOnly = false;
        _includeArenas = false;
        _selectedTechniquePathId = null;
        _selectedRecipe = 0;
        _selectedTrap = null;
        _manualHuntingTraps.Clear();
        _manualHuntingBait.Clear();
        if (!keepFishingBait)
            _manualFishingBait = null;
        _fishingBaitChoices = [];
        _trapChoices = [];
        ClearRenderedPlan();
        _nextCheck = 0;
        _complete = false;
    }

    private void ClearRenderedPlan()
    {
        _lastInputs = null;
        _lastRecommendedRecipeInputs = null;
        _productionView?.Clear();
    }

    private void ClearButtons()
    {
        foreach (var button in _buttons.Values)
            button.Remove();
        _buttons.Clear();
    }

    private void RefreshButtons(Node menu)
    {
        var visible = FindTaskViews(menu).DistinctBy(target => target.Id).ToDictionary(target => target.Id);
        foreach (var (id, button) in _buttons.ToArray())
        {
            if (!visible.TryGetValue(id, out var target) || !ReferenceEquals(target.View, button.View) || !button.IsAttached)
            {
                button.Remove();
                _buttons.Remove(id);
            }
        }

        foreach (var (id, target) in visible)
        {
            if (!_buttons.TryGetValue(id, out var button))
            {
                button = Attach(target.View, id);
                if (button is null)
                    continue;
                _buttons.Add(id, button);
            }
            button.SetCompleted(target.Complete);
            button.Place();
        }
    }

    private IEnumerable<(string Id, MasteryGuildTaskView View, bool Complete)> FindTaskViews(Node parent)
    {
        foreach (var child in parent.GetChildren(includeInternal: true))
        {
            if (child is Control control && !control.IsVisibleInTree())
                continue;
            if (child is MasteryGuildTaskView view)
            {
                if (BoundTask(view) is { Task.Id: { } id } task)
                {
                    var equipment = ReadEquipmentObjective(task) is not null;
                    if (equipment || FindCookingRecipes(task).Any() || FindArtisanGoalRecipes(task).Any() || FindHerbloreRecipes(task).Any() ||
                        FindFiremakingRecipes(task).Any() || FindValueRecipes(task).Any() || IsGatheringGoal(task) ||
                        ReadThievingObjective(task) is not null || ReadHuntingDiscoveryObjective(task) is not null || ReadAgilityObjective(task) is not null ||
                        ReadWoodcuttingLevelObjective(task) is not null || ReadFiremakingLevelObjective(task) is not null || ReadCookingLevelObjective(task) is not null || ReadSmithingLevelObjective(task) is not null || ReadStepArtisanLevelObjective(task) is not null ||
                        ReadThievingLevelObjective(task) is not null || ReadAstrologyLevelObjective(task) is not null || ReadFishingLevelObjective(task) is not null || ReadHuntingLevelObjective(task) is not null || ReadMiningLevelObjective(task) is not null || ReadMiningGeodeObjective(task) is not null ||
                        ReadWoodcuttingStickObjective(task) is not null ||
                        FindArtisanItemObjective(task) is not null)
                        yield return (id, view, IsComplete(task, equipment));
                }
                continue;
            }
            foreach (var target in FindTaskViews(child))
                yield return target;
        }
    }

    private PlanButton? Attach(MasteryGuildTaskView view, string id)
    {
        if (view.GetNodeOrNull<RichTextLabel>(ObjectivePath) is not { } objective ||
            view.GetNodeOrNull<Label>(PercentPath) is not { } percentage ||
            percentage.GetParent() is not HBoxContainer { ClipContents: false } ||
            percentage.ClipContents)
        {
            ReportOnce($"layout:{id}", $"[WARNING] Mastery Plan button attachment failed for {id}: native objective or progress layout did not match.");
            return null;
        }

        // A label is not a container. An overlay child leaves the card's minimum
        // size, text width and native container spacing intact.
        var button = new Button
        {
            Name = "MasterPlannerPlanButton",
            Text = "Plan",
            FocusMode = Control.FocusModeEnum.None,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            Visible = false
        };
        PlanButton? attachment = null;
        try
        {
            button.AddThemeFontSizeOverride("font_size", 12);
            button.AddThemeConstantOverride("icon_max_width", 12);
            StyleActionButton(button, complete: false);
            button.Pressed += () => SelectTask(view, id);
            _objectiveTooltipTheme ??= AddonWindow.CreateTooltipTheme(ThemeDB.GetProjectTheme());
            attachment = new PlanButton(view, objective, percentage, button, _objectiveTooltipTheme,
                ex => ReportErrorOnce($"placement:{id}", $"button placement for {id}", ex));
            percentage.AddChild(button);
            button.CustomMinimumSize = button.GetCombinedMinimumSize();
            return attachment;
        }
        catch (Exception ex)
        {
            if (attachment is null)
                button.QueueFree();
            else
                attachment.Remove();
            ReportErrorOnce($"attach:{id}", $"button attachment for {id}", ex);
            return null;
        }
    }

    private sealed class PlanButton
    {
        private readonly RichTextLabel _objective;
        private readonly Label _percentage;
        private readonly Control? _completedLabel;
        private readonly Button _button;
        private readonly Action<Exception> _reportError;
        private readonly Control _truncated = new()
        {
            Visible = false, ClipContents = true,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        private readonly Control _tooltipRegion = new()
        {
            TooltipAutoTranslateMode = Node.AutoTranslateModeEnum.Disabled,
            MouseFilter = Control.MouseFilterEnum.Pass
        };
        private readonly RichTextLabel _display;
        private readonly Label _ellipsis = new()
        {
            Text = PlanButtonLayout.Ellipsis, VerticalAlignment = VerticalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore
        };
        private (string Markup, float Width)? _lastFit;
        private float _lineHeight;
        private float? _originalObjectiveAlpha;
        private bool _complete;

        public PlanButton(MasteryGuildTaskView view, RichTextLabel objective, Label percentage, Button button,
            Theme tooltipTheme, Action<Exception> reportError)
        {
            View = view;
            _objective = objective;
            _percentage = percentage;
            _completedLabel = view.FindChild("CompletedLabel", recursive: true, owned: false) as Control;
            _button = button;
            _reportError = reportError;
            _tooltipRegion.Theme = tooltipTheme;
            _button.Theme = tooltipTheme;
            _button.TooltipAutoTranslateMode = Node.AutoTranslateModeEnum.Disabled;
            _display = (RichTextLabel)objective.Duplicate(0);
            _display.Name = "TruncatedObjective";
            _display.Threaded = false;
            _display.FitContent = false;
            _display.ScrollActive = false;
            _display.AutowrapMode = TextServer.AutowrapMode.Arbitrary;
            _display.HorizontalAlignment = HorizontalAlignment.Left;
            _display.VerticalAlignment = VerticalAlignment.Top;
            _display.ClipContents = true;
            _display.MouseFilter = Control.MouseFilterEnum.Ignore;
            _display.AutoTranslateMode = Node.AutoTranslateModeEnum.Disabled;
            _display.VisibleCharactersBehavior = TextServer.VisibleCharactersBehavior.CharsAfterShaping;
            _display.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
            _ellipsis.AddThemeFontOverride("font", objective.GetThemeFont("normal_font"));
            _ellipsis.AddThemeFontSizeOverride("font_size", objective.GetThemeFontSize("normal_font_size"));
            _ellipsis.AddThemeColorOverride("font_color", objective.GetThemeColor("default_color"));
            _ellipsis.AddThemeColorOverride("font_outline_color", objective.GetThemeColor("font_outline_color"));
            _ellipsis.AddThemeConstantOverride("outline_size", objective.GetThemeConstant("outline_size"));
            _truncated.AddChild(_display);
            _display.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopLeft);
            _truncated.AddChild(_ellipsis);
            _truncated.AddChild(_tooltipRegion);
            _tooltipRegion.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            // Leave the native label in its container so its text and minimum size still drive layout.
            objective.AddChild(_truncated);
            objective.ItemRectChanged += Place;
            percentage.ItemRectChanged += Place;
        }

        public MasteryGuildTaskView View { get; }
        public bool IsAttached => GodotObject.IsInstanceValid(_button) && _button.GetParent() is not null;

        public void SetCompleted(bool complete)
        {
            if (_complete == complete)
                return;

            _complete = complete;
            const string check = "res://Assets/CheckMark.png";
            _button.Icon = complete && ResourceLoader.Exists(check) ? ResourceLoader.Load<Texture2D>(check) : null;
            _button.IconAlignment = HorizontalAlignment.Center;
            _button.Text = complete ? (_button.Icon is null ? "\u2713" : "") : "Plan";
            _button.TooltipText = complete ? "Objective completed" : "";
            StyleActionButton(_button, complete);
        }

        public void Remove()
        {
            if (GodotObject.IsInstanceValid(_objective))
            {
                _objective.ItemRectChanged -= Place;
                RestoreObjective();
            }
            if (GodotObject.IsInstanceValid(_truncated))
            {
                _truncated.GetParent()?.RemoveChild(_truncated);
                _truncated.QueueFree();
            }
            if (GodotObject.IsInstanceValid(_percentage))
                _percentage.ItemRectChanged -= Place;
            if (GodotObject.IsInstanceValid(_button))
            {
                _button.GetParent()?.RemoveChild(_button);
                _button.QueueFree();
            }
        }

        public void Place()
        {
            if (!IsAttached)
                return;

            try
            {
                PositionButton();
            }
            catch (Exception ex)
            {
                _button.Hide();
                RestoreObjective();
                _reportError(ex);
            }
        }

        private void PositionButton()
        {
            var size = _button.GetCombinedMinimumSize();
            if (_complete && (!_objective.IsVisibleInTree() || !_percentage.IsVisibleInTree()) &&
                _completedLabel is { ClipContents: false } completed && completed.IsVisibleInTree() &&
                PlanButtonLayout.TryPlaceCompleted(Bounds(View), Bounds(completed), Bounds(_percentage),
                    new SizeF(size.X, size.Y), out var completedOverlay))
            {
                RestoreObjective();
                PlaceAt(completed, size, completedOverlay);
                return;
            }
            if (!_objective.IsVisibleInTree() || !_percentage.IsVisibleInTree() || !_objective.IsFinished() ||
                !PlanButtonLayout.TryReserve(Bounds(View), Bounds(_objective), Bounds(_percentage),
                    new SizeF(size.X, size.Y), out var overlay, out var reservedTextWidth))
            {
                _button.Hide();
                RestoreObjective();
                return;
            }

            FitObjectiveText(reservedTextWidth);
            PlaceAt(_percentage, size, overlay);
        }

        private void PlaceAt(Control anchor, Vector2 size, RectangleF overlay)
        {
            if (!ReferenceEquals(_button.GetParent(), anchor))
                _button.Reparent(anchor, keepGlobalTransform: false);
            _button.Size = size;
            _button.GlobalPosition = new Vector2(overlay.X, overlay.Y);
            _button.Show();
        }

        private void FitObjectiveText(float reservedTextWidth)
        {
            var style = _objective.GetThemeStylebox("normal");
            var left = style.GetMargin(Side.Left);
            var right = style.GetMargin(Side.Right);
            var usableWidth = Math.Max(0, reservedTextWidth - left - right);
            var nativeWidth = Math.Max(0, _objective.Size.X - left - right);
            var contentWidth = _objective.GetContentWidth();
            var contentRight = _objective.HorizontalAlignment switch
            {
                HorizontalAlignment.Center => (nativeWidth + contentWidth) / 2,
                HorizontalAlignment.Right or HorizontalAlignment.Fill => nativeWidth,
                _ => contentWidth
            };
            if (contentRight <= usableWidth)
            {
                RestoreObjective();
                return;
            }

            var top = style.GetMargin(Side.Top);
            var height = Math.Max(0, _objective.Size.Y - top - style.GetMargin(Side.Bottom));
            _truncated.Position = new Vector2(left, top);
            _truncated.Size = new Vector2(usableWidth, height);
            if (_lastFit != (_objective.Text, usableWidth))
            {
                var markup = _objective.Text;
                _display.Text = markup;
                _display.VisibleCharacters = -1;
                _display.Size = new Vector2(usableWidth, height);
                var lineCount = _display.GetLineCount();
                var needsEllipsis = PlanButtonLayout.NeedsEllipsis(lineCount, lineCount == 1 ? _display.GetLineWidth(0) : 0, usableWidth);
                _ellipsis.Visible = needsEllipsis;
                if (needsEllipsis)
                {
                    // Character visibility does not change GetLineWidth. Reflow first, then reveal the first shaped line.
                    var budget = PlanButtonLayout.WidthBeforeEllipsis(usableWidth, _ellipsis.GetCombinedMinimumSize().X);
                    _display.Size = new Vector2(budget, height);
                    var firstLine = _display.GetLineRange(0);
                    var lineWidth = _display.GetLineWidth(0);
                    _display.VisibleCharacters = firstLine.Y;
                    _ellipsis.Position = new Vector2(Math.Clamp(lineWidth, 0, budget), 0);
                }
                _lineHeight = _display.GetLineCount() > 0 ? _display.GetLineHeight(0) : 0;
                var tooltip = needsEllipsis ? _objective.GetParsedText() : "";
                _tooltipRegion.TooltipText = tooltip;
                _button.TooltipText = tooltip;
                _lastFit = (markup, usableWidth);
            }
            var freeHeight = Math.Max(0, height - _lineHeight);
            var lineOffset = _objective.VerticalAlignment switch
            {
                VerticalAlignment.Center => freeHeight / 2,
                VerticalAlignment.Bottom => freeHeight,
                _ => 0
            };
            _display.Position = new Vector2(0, lineOffset);
            _display.Size = new Vector2(_display.Size.X, _lineHeight);
            _ellipsis.Position = new Vector2(_ellipsis.Position.X, lineOffset);
            _ellipsis.Size = new Vector2(_ellipsis.GetCombinedMinimumSize().X, _lineHeight);
            _truncated.Show();

            var color = _objective.SelfModulate;
            _originalObjectiveAlpha ??= color.A;
            if (color.A != 0)
            {
                color.A = 0;
                _objective.SelfModulate = color;
            }
        }

        private void RestoreObjective()
        {
            if (GodotObject.IsInstanceValid(_truncated))
                _truncated.Hide();
            if (GodotObject.IsInstanceValid(_tooltipRegion))
                _tooltipRegion.TooltipText = "";
            _lastFit = null;
            if (_originalObjectiveAlpha is not { } alpha)
                return;

            if (GodotObject.IsInstanceValid(_button))
                _button.TooltipText = "";
            if (GodotObject.IsInstanceValid(_objective))
            {
                var color = _objective.SelfModulate;
                color.A = alpha;
                _objective.SelfModulate = color;
            }
            _originalObjectiveAlpha = null;
        }

        private static RectangleF Bounds(Control control)
        {
            var rect = control.GetGlobalRect();
            return new RectangleF(rect.Position.X, rect.Position.Y, rect.Size.X, rect.Size.Y);
        }
    }

    private static void StyleActionButton(Button button, bool complete)
    {
        var foreground = complete ? new Color(0.75f, 0.97f, 0.70f) : new Color(0.97f, 0.83f, 0.57f);
        foreach (var slot in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_hover_pressed_color",
                     "icon_normal_color", "icon_hover_color", "icon_pressed_color", "icon_hover_pressed_color" })
            button.AddThemeColorOverride(slot, foreground);

        var border = complete ? new Color(0.31f, 0.55f, 0.29f) : new Color(0.53f, 0.40f, 0.24f);
        button.AddThemeStyleboxOverride("normal", ButtonStyle(complete ? new Color(0.15f, 0.30f, 0.15f) : new Color(0.25f, 0.18f, 0.11f), border));
        button.AddThemeStyleboxOverride("hover", ButtonStyle(complete ? new Color(0.23f, 0.40f, 0.20f) : new Color(0.35f, 0.26f, 0.16f), border));
        var pressed = ButtonStyle(complete ? new Color(0.11f, 0.23f, 0.11f) : new Color(0.19f, 0.13f, 0.08f), border);
        button.AddThemeStyleboxOverride("pressed", pressed);
        button.AddThemeStyleboxOverride("hover_pressed", pressed);
    }

    private static StyleBoxFlat ButtonStyle(Color color, Color border)
    {
        var style = new StyleBoxFlat { BgColor = color, BorderColor = border };
        style.SetBorderWidthAll(1);
        style.SetCornerRadiusAll(3);
        style.SetContentMarginAll(0);
        style.ContentMarginLeft = 5;
        style.ContentMarginRight = 5;
        return style;
    }

    private void SelectTask(MasteryGuildTaskView view, string id)
    {
        if (GameAccess.IsComputingOffline || !view.IsVisibleInTree())
            return;

        try
        {
            if (GameAccess.CurrentGame is not { IsSaveLoaded: true } game)
                return;
            if (BoundTask(view) is not { } task || task.Task?.Id != id)
            {
                ReportOnce($"selection:{id}", $"[WARNING] Mastery Plan task data unavailable for {id}: the card binding changed.");
                return;
            }

            if ((ReadThievingObjective(task) ?? ReadHuntingDiscoveryObjective(task) ?? ReadAgilityObjective(task) ?? ReadWoodcuttingLevelObjective(task) ?? ReadFiremakingLevelObjective(task) ??
                 ReadThievingLevelObjective(task) ?? ReadAstrologyLevelObjective(task) ?? ReadFishingLevelObjective(task) ?? ReadHuntingLevelObjective(task) ?? ReadCookingLevelObjective(task) ?? ReadSmithingLevelObjective(task) ?? ReadStepArtisanLevelObjective(task) ?? ReadMiningLevelObjective(task) ?? ReadMiningGeodeObjective(task) ??
                 ReadWoodcuttingStickObjective(task) ??
                 ReadGatheringObjective(task) ?? ReadObjective(task)) is not { } objective)
                return;

            OpenPlanner(game, task, id, objective);
        }
        catch (Exception ex)
        {
            ReportOpeningFailure(id, ex);
        }
    }

    private void OpenObjective(Game game, ActiveMasteryGuildTask task, string id, Objective objective)
    {
        try
        {
            var sameOpening = _window is { Visible: true } && _selection is { } selection &&
                ReferenceEquals(selection.Game, game) && ReferenceEquals(selection.Task, task);
            ResetPlan(keepFishingBait: objective.Gathering?.SkillId == "MelvorBase:Fishing" &&
                _selection?.Objective.Gathering?.SkillId == "MelvorBase:Fishing", keepMessages: sameOpening);
            _selection = (id, task, objective, game);
            if (objective.AgilityLevel is not null)
            {
                _selectedTechniquePathId = _recipeSelection.Get(id);
                _includeArenas = objective.AgilityLevel.Technique is null && _agilityArenaChoices.Contains(id);
            }
            _sacrificialAnvilOverride = _smithingAnvilChoices.TryGetValue(id, out var useAnvil) ? useAnvil : null;
            if (_window is null)
            {
                _productionView = new ProductionPlanView();
                _productionView.RecipeSelected += SelectRecipe;
                _productionView.GuaranteedAgilityChanged += enabled =>
                {
                    if (_selection?.Objective.AgilityLevel is null || _guaranteedAgilityOnly == enabled)
                        return;
                    _guaranteedAgilityOnly = enabled;
                    RefreshManually();
                };
                _productionView.IncludeArenasChanged += enabled =>
                {
                    if (_selection is not { Objective.AgilityLevel.Technique: null } current ||
                        current.Objective.AgilityLevel is null || _includeArenas == enabled)
                        return;
                    _includeArenas = enabled;
                    if (enabled)
                        _agilityArenaChoices.Add(current.Id);
                    else
                        _agilityArenaChoices.Remove(current.Id);
                    RefreshManually();
                };
                _productionView.TrapSelected += SelectTrap;
                _productionView.HuntingBaitSelected += SelectHuntingBait;
                _productionView.FishingBaitSelected += SelectFishingBait;
                _productionView.CalculationModelChanged += RefreshManually;
                _productionView.BankedMaterialsChanged += enabled =>
                {
                    _recipeSelection.UseBankedMaterials = enabled;
                    RefreshManually();
                };
                _productionView.SacrificialAnvilChanged += enabled =>
                {
                    _sacrificialAnvilOverride = enabled;
                    if (_selection is { } current)
                        _smithingAnvilChoices[current.Id] = enabled;
                    RefreshManually();
                };
                _window = new AddonWindow(context.Tree.Root, "MasterPlannerWindow",
                    objective.Title, ProductionWindowSize, 2, fitTitle: true, refresh: RefreshManually,
                    content: _productionView.Root, summary: _productionView.Summary)
                {
                    SizePreferences = (_windowOwner ?? this)._windowSizes
                };
                _window.Closed += OnPlannerClosed;
                _window.MinimizationChanged += minimized => _windowOwner?.OnPlannerMinimized(this, minimized);
                _window.ViewportChanged += () => _windowOwner?.ArrangeDockedPlanners();
            }
            var (profile, defaultSize) = (objective.Gathering, objective.AgilityLevel) switch
            {
                ({ SkillId: "MelvorBase:Hunting" }, _) => (AddonWindow.SizeProfile.TallCompact, new Vector2(480, 460)),
                _ when objective.HuntingDiscovery is not null => (AddonWindow.SizeProfile.Compact, new Vector2(480, 340)),
                (_, { Technique: null }) => (AddonWindow.SizeProfile.AgilityOverall, new Vector2(480, 460)),
                (_, not null) => (AddonWindow.SizeProfile.AgilityTechnique, new Vector2(480, 440)),
                ({ SkillId: "MelvorBase:Agility" }, _) => (AddonWindow.SizeProfile.Agility, new Vector2(480, 400)),
                (not null, _) => (AddonWindow.SizeProfile.Compact, new Vector2(480, 340)),
                _ when objective.Recipes?.FirstOrDefault() is HerbloreRecipe =>
                    (AddonWindow.SizeProfile.Herblore, new Vector2(450, ProductionWindowSize.Y)),
                _ when objective.Equipment?.Route is EquipmentMastery.Acquisition.CombatLoot or EquipmentMastery.Acquisition.ThievingLoot =>
                    (AddonWindow.SizeProfile.Compact, new Vector2(480, 340)),
                _ => (AddonWindow.SizeProfile.Default, ProductionWindowSize)
            };
            _window.SetSizeProfile(profile, defaultSize);
            _window.SetTitle(objective.Title);
            _window.BeginInitialFit();
            _window.ShowCalculating();
            _window.ScrollToTop();
            _window.RunAfterOpeningFrame(() => CompleteOpening(game, task, id, objective));
        }
        catch (Exception ex)
        {
            ReportOpeningFailure(id, ex);
        }
    }

    private void CompleteOpening(Game game, ActiveMasteryGuildTask task, string id, Objective objective)
    {
        if (GameAccess.IsComputingOffline)
        {
            _window?.Hide();
            return;
        }
        if (!ReferenceEquals(GameAccess.CurrentGame, game) || !game.IsSaveLoaded)
        {
            Clear();
            return;
        }

        try
        {
            SetCalculationPhase("Reading game data...");
            GatheringActivitySnapshot[]? initialHuntingActivities = null;
            if (objective.Recipes is { } recipes)
                _selectedRecipe = _recipeSelection.Restore(id, recipes.Select(recipe => recipe.Id).ToArray(),
                    Math.Max(0, Array.FindIndex(recipes, recipe => !IsLocked(recipe))));
            else if (objective.Gathering is { HasRecommendedGatheringRoute: true } rankedGathering)
                _selectedRecipe = _recipeSelection.Restore(id, GatheringRouteOptionIds(rankedGathering), 0);
            else if (objective.Gathering is { Choices.Length: > 1 } gathering)
            {
                var activities = ReadMasteryActivities(game, gathering).ToArray();
                if (RanksHunting(gathering))
                    initialHuntingActivities = activities;
                _selectedRecipe = Math.Max(0, Array.FindIndex(gathering.Choices,
                    choice => FindGatheringActivity(activities, gathering, choice) is
                        { IsAvailable: true, IsHidden: false, HasLiveWrapper: true }));
                if (gathering is { SkillId: "MelvorBase:Thieving" } &&
                    (gathering.Unit == "GP" || gathering.RareItemId is not null) &&
                    game.Entities.TryGetObjectById(gathering.SkillId, out var thievingEntity) &&
                    thievingEntity is ThievingEntity thieving)
                {
                    var candidates = ThievingReader.Read(thieving, gathering.RareItemId, null, evaluateAll: true).ToArray();
                    var ranked = RankKoThieving(gathering, task, candidates);
                    if (ranked >= 0)
                        _selectedRecipe = ranked;
                }
                if (gathering is { SkillId: "MelvorBase:Agility", Unit: "marks" or "tokens" } &&
                    ReadObjectiveProgress(task) is var (current, required) &&
                    MasteryCompletion.RemainingQuantity(current, required) is > 0 and var remaining)
                {
                    var remembered = _recipeSelection.Restore(id, gathering.Choices.Select(choice => choice.Id).ToArray(), -1);
                    _selectedRecipe = remembered >= 0 ? remembered : AgilityCourseCalculator.FastestEstimated(
                        gathering.Choices.Select(choice => FindGatheringActivity(activities, gathering, choice)).ToArray(),
                        remaining, _selectedRecipe);
                }
            }
            if (RanksHunting(objective.Gathering) && !task.IsComplete && objective.Gathering is { } hunting)
                PrepareHuntingRanking(game, task, id, hunting, initialHuntingActivities);
            else if (!OffersRecommendedRecipe(objective) && objective.Recipes?.FirstOrDefault() is not HerbloreRecipe)
                PrepareRecipeRanking(game, task, id, objective);
            RefreshPlan(game);
        }
        catch (Exception ex)
        {
            ReportOpeningFailure(id, ex);
        }
    }

    private void ReportOpeningFailure(string id, Exception ex)
    {
        StopHuntingRanking();
        StopRecipeRanking();
        _window?.SetDetails("Remaining quantity: Unavailable");
        ReportErrorOnce($"open:{id}", $"opening the window for {id}", ex);
    }

    private void SelectRecipe(int index)
    {
        if (_selection is { Objective.HuntingDiscovery: not null } discovery)
        {
            if (_window is { Visible: true } && !_complete && !GameAccess.IsComputingOffline &&
                ReferenceEquals(GameAccess.CurrentGame, discovery.Game) && !discovery.Task.IsComplete &&
                (uint)index < (uint)_huntingDiscoveryChoices.Length)
            {
                _selectedHuntingDiscovery = _huntingDiscoveryChoices[index].Id;
                _recipeSelection.Remember(discovery.Id, _selectedHuntingDiscovery);
                RefreshManually();
            }
            return;
        }
        if (_window is { Visible: true } && !_complete && !GameAccess.IsComputingOffline &&
            _selection is { Objective.Equipment: not null } equipment &&
            index >= 0 && index < _equipmentLootChoices.Length)
        {
            _equipmentLootSelection = _equipmentLootChoices[index];
            _recipeSelection.Remember(equipment.Id, _equipmentLootSelection);
            RefreshManually();
            return;
        }
        if (_window is not { Visible: true } || _complete || GameAccess.IsComputingOffline ||
            _selection is not { Objective: { ShowRecipeChoice: true } objective })
            return;
        if (objective.AgilityLevel is not null)
        {
            if (index < 0 || index > _renderedTechniqueCourses.Count ||
                _selection.Value.Task.IsComplete || !ReferenceEquals(_selection.Value.Game, GameAccess.CurrentGame))
                return;
            var pathId = index == 0 ? null : _renderedTechniqueCourses[index - 1].Id;
            if (pathId == _selectedTechniquePathId)
                return;
            var id = _selection.Value.Id;
            _selectedTechniquePathId = pathId;
            if (_selectedTechniquePathId is { } path)
                _recipeSelection.Remember(id, path);
            else
                _recipeSelection.Forget(id);
            RefreshManually();
            return;
        }
        if (objective.Gathering is { HasRecommendedGatheringRoute: true } rankedGathering)
        {
            if (index < 0 || index > rankedGathering.Choices.Length || index == _selectedRecipe)
                return;
            _selectedRecipe = index;
            _recipeSelection.Remember(_selection.Value.Id, GatheringRouteOptionIds(rankedGathering)[index]);
            RefreshManually();
            return;
        }
        if (OffersRecommendedRecipe(objective))
        {
            var firemakingRecipes = objective.Recipes!;
            if (index < 0 || index > firemakingRecipes.Length)
                return;
            var id = _selection.Value.Id;
            if (index == 0)
                _recipeSelection.Forget(id);
            else
            {
                _selectedRecipe = index - 1;
                _recipeSelection.Remember(id, firemakingRecipes[_selectedRecipe].Id);
            }
            RefreshManually();
            return;
        }
        if (index < 0 || index >= (objective.Gathering?.Choices.Length ?? objective.Recipes?.Length ?? 0) ||
            index == _selectedRecipe && _huntingRanking is null && _recipeRanking is null)
            return;

        _selectedRecipe = index;
        StopRecipeRanking();
        if (objective.Recipes is { } recipes)
            _recipeSelection.Remember(_selection.Value.Id, recipes[index].Id);
        if (objective.Gathering is { SkillId: "MelvorBase:Agility" } agility)
            _recipeSelection.Remember(_selection.Value.Id, agility.Choices[index].Id);
        _selectedTrap = null;
        RememberHuntingChoice();
        RefreshManually();
    }

    private void SelectTrap(int index)
    {
        if (_window is not { Visible: true } || _complete || GameAccess.IsComputingOffline ||
            _selection is not { Objective.Gathering: { SkillId: "MelvorBase:Hunting" } gathering } ||
            index < 0 || index >= _trapChoices.Length ||
            _selectedTrap == _trapChoices[index].Key && _huntingRanking is null)
            return;
        _selectedTrap = _trapChoices[index].Key;
        _manualHuntingTraps[gathering.Choices[_selectedRecipe].Id] = _selectedTrap;
        RememberHuntingChoice();
        _lastInputs = null;
        RefreshManually();
    }

    private GatheringActivitySnapshot ApplyHuntingSelection(Game game, string skillId, GatheringActivitySnapshot activity,
        ProductionInventory inventory, ProductionPlanView view, bool goldValue, bool requireFailureFreeCapture, bool requireBait)
    {
        var wrapper = _huntingRanking is { } ranking ? ranking.Wrappers.GetValueOrDefault(activity.ActivityId) :
            game.Entities.GetAllObjects().Where(entity => entity.Id == skillId)
            .SelectMany(entity => entity.Components.Values.OfType<HuntingActionComponent>())
            .SelectMany(component => component.Animals.Values)
            .FirstOrDefault(candidate => candidate.Animal.Id == activity.ActivityId);
        if (wrapper is null)
        {
            _trapChoices = [];
            view.SetTrapOptions([], 0);
            view.SetHuntingBait(null, false);
            return activity;
        }

        var choices = ReadHuntingTrapChoices(wrapper, out var traplessEligible);
        _trapChoices = choices;
        var ranked = _rankedHuntingMethod is { } method && method.AnimalId == activity.ActivityId ? method : null;
        var index = HuntingSetupResolver.Select(choices.Select(choice => choice.Key).ToArray(),
            _manualHuntingTraps.GetValueOrDefault(activity.ActivityId) ?? ranked?.Trap, wrapper.SelectedTrap?.Id,
            wrapper.TraplessEnabled, traplessEligible);
        view.SetTrapOptions(choices.Select(choice => (choice.Label, choice.Icon)).ToArray(), Math.Max(0, index));
        if (requireBait)
            view.SetHuntingBait(null, false);
        if (index < 0)
            return activity;

        var chosen = choices[index];
        _selectedTrap = chosen.Key;
        var bait = wrapper.Animal.PreferredBait;
        var useBait = requireBait || _manualHuntingBait.GetValueOrDefault(activity.ActivityId, ranked?.UseBait ?? wrapper.UseBait);
        view.SetHuntingBait(requireBait ? null : bait, useBait);
        if (_huntingRanking is not null)
            return activity; // Set up the interactive controls while the ranking collects its own stats.
        return ReadHuntingSetup(activity, chosen, null) with
        {
            Cycle = ReadHuntingBaitAndJournal(wrapper, ReadHuntingCycle(game, wrapper, activity, chosen, goldValue),
                useBait, bait is null ? 0 : inventory.GetItemQuantity(bait.Id), requireFailureFreeCapture, requireBait)
        };
    }

    internal static HuntingTrapChoice[] ReadHuntingTrapChoices(ActiveHuntingAnimal wrapper, out bool traplessEligible)
    {
        var choices = wrapper.CompatibleTraps.Select(trap =>
            new HuntingTrapChoice(trap.Id, trap.DisplayName.GetPluralText(1), trap.Icon, trap, false)).ToList();
        traplessEligible = false;
        if (wrapper.Animal.EnableTrapless)
        {
            var requirements = ArtisanRecipeReader.ReadRequirements(wrapper.Animal.TraplessRequirements);
            traplessEligible = requirements?.AreMet != false;
            choices.Add(new(HuntingSetupResolver.TraplessChoice, traplessEligible ? "Trapless Hunting" : "Trapless Hunting (Locked)",
                null, null, true, requirements));
        }

        return choices.ToArray();
    }

    private static GatheringActivitySnapshot ReadHuntingSetup(GatheringActivitySnapshot activity,
        HuntingTrapChoice chosen, HuntingTrapAcquisition? acquisition) => activity with
    {
        IsAvailable = activity.IsAvailable && chosen.Requirements?.AreMet != false,
        Prerequisites = activity.Prerequisites.Concat(chosen.Requirements?.UnmetConditions ?? []).ToArray(),
        TrapAcquisition = acquisition
    };

    private HuntingCycle? ReadHuntingCycle(Game game, ActiveHuntingAnimal wrapper, GatheringActivitySnapshot activity,
        HuntingTrapChoice chosen, bool goldValue)
    {
        if (activity.Cycle is not HuntingCycle cycle)
            return null;
        if (chosen.Requirements?.AreMet == false)
            return cycle with { TrapItemId = null, TraplessEnabled = true, Limitation = "Native Trapless Hunting prerequisites are unmet." };

        cycle = HuntingSetupReader.Resolve(wrapper, cycle, chosen.Trap, chosen.Trapless, out var scopeIssue);
        ReportScopeIssue(scopeIssue);
        if (cycle.Limitation is null)
        {
            var native = HuntingRewardReader.Read(wrapper, cycle, chosen.Trap, chosen.Trapless, out scopeIssue, game);
            if (goldValue || HuntingRewardReader.HasFiniteEquipment(wrapper) || native.Optimization is not null)
                cycle = native;
            ReportScopeIssue(scopeIssue);
        }
        return cycle;

        void ReportScopeIssue(string? issue)
        {
            if (issue is not null)
                ReportOnce($"hunting-scope:{activity.ActivityId}:{chosen.Key}:{issue}",
                    $"[WARNING] Mastery Plan Hunting setup for {activity.ActivityId} ({chosen.Key}): {OneLine(issue)}");
        }
    }

    private static HuntingCycle? ReadHuntingBaitAndJournal(ActiveHuntingAnimal wrapper, HuntingCycle? cycle,
        bool useBait, long? stock, bool requireFailureFreeCapture = false, bool requireBait = false)
    {
        if (cycle is null)
            return null;
        cycle = HuntingBaitReader.Resolve(wrapper, cycle, useBait, stock, requireBait || useBait);
        return HuntingJournalReader.Read(wrapper, cycle, includeFixedLevel: requireFailureFreeCapture || requireBait || useBait);
    }

    private void SelectHuntingBait(bool useBait)
    {
        if (_window is not { Visible: true } || _complete || GameAccess.IsComputingOffline ||
            _selection is not { Objective.Gathering: { SkillId: "MelvorBase:Hunting" } gathering })
            return;
        _manualHuntingBait[gathering.Choices[_selectedRecipe].Id] = useBait;
        RememberHuntingChoice();
        RefreshManually();
    }

    private static bool RanksHunting(GatheringObjective? gathering) =>
        gathering is { SkillId: "MelvorBase:Hunting", RequireFailureFreeCapture: false, RequiredHuntingBaitId: null };

    private static long? HuntingRankingTarget(ActiveMasteryGuildTask task)
    {
        var (current, required) = ReadObjectiveProgress(task);
        return MasteryCompletion.RemainingQuantity(current, required);
    }

    private void RememberHuntingChoice()
    {
        if (_selection is not { } selection || selection.Objective.Gathering is not { } gathering ||
            gathering.SkillId != "MelvorBase:Hunting")
            return;
        StopHuntingRanking();
        var animal = gathering.Choices[_selectedRecipe].Id;
        var ranked = _rankedHuntingMethod is { } method && method.AnimalId == animal ? method : null;
        _retainedHuntingMethods[selection.Id] = new(animal,
            _manualHuntingTraps.GetValueOrDefault(animal) ?? ranked?.Trap,
            _manualHuntingBait.TryGetValue(animal, out var bait) ? bait : ranked?.UseBait);
    }

    private void PrepareHuntingRanking(Game game, ActiveMasteryGuildTask task, string id, GatheringObjective hunting,
        GatheringActivitySnapshot[]? activities)
    {
        if (_retainedHuntingMethods.TryGetValue(id, out var retained))
        {
            var index = Array.FindIndex(hunting.Choices, choice => choice.Id == retained.AnimalId);
            if (index >= 0)
            {
                _selectedRecipe = index;
                if (retained.Trap is { } trap)
                    _manualHuntingTraps[retained.AnimalId] = trap;
                if (retained.UseBait is { } bait)
                    _manualHuntingBait[retained.AnimalId] = bait;
                return;
            }
        }
        if (HuntingRankingTarget(task) is not { } remaining || remaining <= 0)
            return;

        var inventory = ProductionPlanRequestReader.ReadInventory(game);
        var snapshots = (activities ?? GatheringSourceReader.ReadHuntingObjectives(game).ToArray())
            .ToDictionary(activity => activity.ActivityId, StringComparer.Ordinal);
        var wrappers = game.Entities.GetAllObjects().Where(entity => entity.Id == hunting.SkillId)
            .SelectMany(entity => entity.Components.Values.OfType<HuntingActionComponent>())
            .SelectMany(component => component.Animals.Values)
            .ToDictionary(wrapper => wrapper.Animal.Id, StringComparer.Ordinal);
        _huntingRanking = new(game, task, remaining, inventory, snapshots, wrappers);
        _productionView?.SetFindingBestMethod(true);
        context.Tree.ProcessFrame += PollHuntingRanking;
    }

    private void StopHuntingRanking()
    {
        if (_huntingRanking is not { } request)
            return;
        _huntingRanking = null;
        context.Tree.ProcessFrame -= PollHuntingRanking;
        request.Capture?.Dispose();
        if (_huntingWork is { } work && ReferenceEquals(work.Request, request))
            work.Cancellation.Cancel();
        _productionView?.SetFindingBestMethod(false);
    }

    private void PollHuntingRanking()
    {
        try
        {
            if (_huntingWork is { Task.IsCompleted: true } finished)
            {
                _huntingWork = null;
                finished.Cancellation.Dispose();
                if (finished.Task.IsCanceled || !ReferenceEquals(finished.Request, _huntingRanking))
                    _ = finished.Task.Exception; // Observe obsolete faults without applying obsolete results.
                else
                {
                    var winner = finished.Task.GetAwaiter().GetResult();
                    var request = finished.Request;
                    var current = IsCurrentHuntingRanking(request) &&
                        HuntingRanking.CanApplyResult(request, _huntingRanking, request.Remaining, HuntingRankingTarget(request.Task));
                    StopHuntingRanking();
                    if (current && winner is not null)
                        ApplyHuntingRanking(request, winner);
                    else
                        RefreshPlan(GameAccess.CurrentGame);
                }
            }
            if (_huntingRanking is not { } pending)
                return;
            if (!IsCurrentHuntingRanking(pending))
            {
                StopHuntingRanking();
                return;
            }
            var gathering = _selection!.Value.Objective.Gathering!;
            var slice = Stopwatch.GetTimestamp();
            while (pending.SelectedTarget is null && pending.AnimalIndex < gathering.Choices.Length && InRankingCaptureSlice(slice))
            {
                var index = pending.AnimalIndex++;
                CaptureHuntingAnimal(pending, gathering.Choices[index], index, gathering.Unit == "GP");
            }
            if (pending.SelectedTarget is null && pending.AnimalIndex < gathering.Choices.Length)
            {
                SetCalculationPhase($"Reading Hunting activities ({pending.AnimalIndex:N0} of {gathering.Choices.Length:N0})...");
                return;
            }
            if (_huntingWork is not null)
                return;
            SetCalculationPhase("Reading game data...");
            if (!pending.CaptureStarted)
            {
                pending.CaptureStarted = true;
                var supplies = pending.Candidates.Select(candidate => candidate.Activity.Cycle).OfType<HuntingCycle>()
                    .SelectMany(cycle => new[] { cycle.TrapItemId, cycle.Bait?.ItemId ?? cycle.SelectedBaitItemId }.Concat(cycle.Optimization?.Options.Select(option => option.ItemId) ?? []))
                    .OfType<string>().Distinct(StringComparer.Ordinal).ToArray();
                if (supplies is [var first, ..])
                    pending.Capture = ProductionPlanRequestReader.Capture(pending.Game, new(first, 1),
                        model: CalculationModel.Expected, inventory: pending.Inventory, requireCurrentPassiveAccess: true,
                        additionalAcquisitionItems: supplies.Skip(1), huntingPreparation: true).GetEnumerator();
            }
            while (pending.Capture is { } capture && InRankingCaptureSlice(slice))
            {
                if (capture.MoveNext())
                {
                    pending.Acquisition = capture.Current ?? pending.Acquisition;
                    continue;
                }
                capture.Dispose();
                pending.Capture = null;
            }
            if (pending.Capture is not null)
                return;
            var candidates = pending.Candidates.ToArray();
            var inventory = pending.Inventory;
            var remaining = pending.Remaining;
            var acquisition = pending.Acquisition;
            var gold = gathering.Unit == "GP";
            _huntingWork = StartOpeningRanking(pending, token => pending.SelectedTarget is { } selected
                ? new HuntingRanking.Result(candidates[0], ProductionChainCalculator.CalculateHuntingPlan(selected,
                    candidates[0].Activity, inventory, acquisition, token))
                : HuntingRanking.FindBest(candidates, inventory, remaining, token, acquisition, gold));
        }
        catch (Exception ex)
        {
            StopHuntingRanking();
            ReportErrorOnce("hunting-ranking", "preparing Hunting plan", ex);
            _window?.SetDetails("Hunting plan unavailable.");
        }
    }

    private bool IsCurrentHuntingRanking(HuntingRankingRequest request) =>
        !GameAccess.IsComputingOffline && _window is { Visible: true } && !_complete &&
        ReferenceEquals(request, _huntingRanking) && ReferenceEquals(request.Game, GameAccess.CurrentGame) &&
        request.Game.IsSaveLoaded && _selection is { } selection && ReferenceEquals(selection.Game, request.Game) &&
        ReferenceEquals(selection.Task, request.Task) && !request.Task.IsComplete;

    private static bool InRankingCaptureSlice(long start) => Stopwatch.GetElapsedTime(start).TotalMilliseconds < 3;

    private OpeningRankingWork<TRequest, TResult> StartOpeningRanking<TRequest, TResult>(
        TRequest request, Func<CancellationToken, TResult?> rank) where TResult : class
    {
        var cancellation = new CancellationTokenSource();
        var token = cancellation.Token;
        SetCalculationPhase("Evaluating plan...");
        return new(request, cancellation, Task.Run(() => rank(token), token));
    }

    private static bool OffersRecommendedRecipe(Objective objective) =>
        objective.CookingLevel.HasValue || objective.CookingGold || objective.SmithingLevel.HasValue || objective.SmithingGold || objective.SmithingCompletion || objective.StepArtisanLevel.HasValue || objective.StepArtisanRanking ||
        objective.ShowRecipeChoice && objective.Recipes is [FiremakingRecipe, ..];

    private bool UsesRecommendedRecipe(string id, Objective objective) => OffersRecommendedRecipe(objective) &&
        _recipeSelection.Restore(id, objective.Recipes!.Select(recipe => recipe.Id).ToArray(), -1) < 0;

    private bool PrepareRecipeRanking(Game game, ActiveMasteryGuildTask task, string id, Objective objective)
    {
        var compareCompleteRoutes = UsesRecommendedRecipe(id, objective);
        if (task.IsComplete || objective.Recipes is not { Length: > 0 } recipes ||
            ReadTarget(task, objective, recipes[_selectedRecipe]) is not { Quantity: > 0 } target ||
            _productionView is not { } view)
            return false;
        var selectedOnly = !compareCompleteRoutes && target.SourceSkillId is "MelvorBase:Herblore" or "MelvorBase:Smithing";
        if (!selectedOnly && (!objective.ShowRecipeChoice ||
            (recipes.Length < 2 && !objective.CookingGold && !objective.SmithingGold && !objective.StepArtisanRanking) ||
            _recipeSelection.Restore(id, recipes.Select(recipe => recipe.Id).ToArray(), -1) >= 0 ||
            (!compareCompleteRoutes && task.Task.Goal is not (CookRecipeGoal or CreateRecipeGoal or CreateRecipeGoalCategoryGoal or CompleteStepGoal or GainItemGoal)) ||
            (!compareCompleteRoutes && target.SourceSkillId is not ("MelvorBase:Cooking" or "MelvorBase:Crafting" or "MelvorBase:Runecrafting" or
                "MelvorBase:Smithing" or "MelvorBase:Beastcrafting"))))
            return false;

        var request = new RecipeRankingRequest(game, task, objective, ReadObjectiveProgress(task), view.Model,
            new(_selectedRecipe, target), compareCompleteRoutes, _sacrificialAnvilOverride);
        request.Capture = CaptureRecipeRanking(request, recipes).GetEnumerator();
        _recipeRanking = request;
        SetArtisanOptions(view, objective);
        view.SetFindingBestMethod(selectedOnly ? _lastInputs is null : !compareCompleteRoutes ||
            _lastRecommendedRecipeInputs is null);
        context.Tree.ProcessFrame += PollRecipeRanking;
        return true;
    }

    private static IEnumerable<ProductionPlanRequest?> CaptureRecipeRanking(RecipeRankingRequest request,
        ICategorizedRecipe<RecipeCategory>[] recipes)
    {
        if (request.SelectedHerblore)
        {
            foreach (var step in ProductionPlanRequestReader.Capture(request.Game, request.Fallback.Target, model: request.Model))
                yield return step;
            yield break;
        }
        request.SmithingEquipped = ReadRankedArtisanSupplies(request.Game, request.Fallback.Target.SourceSkillId);
        if (request.Fallback.Target.SourceSkillId == "MelvorBase:Smithing" && FindSmithing(request.Game) is { } smithing)
            request.SmithingSlots = SmithingSlotProfile(smithing);

        if (request.SelectedSmithing)
        {
            var recipe = recipes[request.Fallback.Index];
            var variants = SmithingGpVariants(request.Task, recipe, request.Fallback.Target, request.AnvilOverride).ToArray();
            if (!IsLocked(recipe))
                foreach (var variant in variants)
                    request.Candidates.Add(RankArtisanCandidate(request.Game, recipe, request.Fallback.Index, variant));
            foreach (var step in ProductionPlanRequestReader.Capture(request.Game, variants[0], recipe as ArtisanRecipe,
                model: request.Model, alternativeTargets: variants))
                yield return step;
            yield break;
        }

        for (var index = 0; index < recipes.Length; index++)
        {
            var recipe = recipes[index];
            if (!IsLocked(recipe) && ReadTarget(request.Task, request.Objective, recipe) is { Quantity: > 0 } target)
                foreach (var variant in SmithingGpVariants(request.Task, recipe, target, request.AnvilOverride))
                    request.Candidates.Add(RankArtisanCandidate(request.Game, recipe, index, variant));
            yield return null;
        }
        if (!request.CompareCompleteRoutes && request.Candidates.Count < 2)
            yield break;
        foreach (var step in ProductionPlanRequestReader.Capture(request.Game, request.Fallback.Target,
            model: request.Model, objectiveRecipes: recipes.OfType<ArtisanRecipe>().ToArray(),
            alternativeTargets: request.Candidates.Select(candidate => candidate.Target)))
            yield return step;
    }

    private void StopRecipeRanking()
    {
        if (_recipeRanking is not { } request)
            return;
        _recipeRanking = null;
        context.Tree.ProcessFrame -= PollRecipeRanking;
        request.Capture?.Dispose();
        if (_recipeWork is { } work && ReferenceEquals(work.Request, request))
            work.Cancellation.Cancel();
        _productionView?.SetFindingBestMethod(false);
    }

    private bool IsCurrentRecipeRanking(RecipeRankingRequest request) =>
        ReferenceEquals(request, _recipeRanking) && !GameAccess.IsComputingOffline && !_complete &&
        _window?.Visible == true && request.Game.IsSaveLoaded && ReferenceEquals(GameAccess.CurrentGame, request.Game) &&
        _selection is { } selection && ReferenceEquals(selection.Task, request.Task) &&
        ReferenceEquals(selection.Game, request.Game) && !request.Task.IsComplete &&
        (!request.SelectedOnly || _selectedRecipe == request.Fallback.Index) &&
        (!request.CompareCompleteRoutes || UsesRecommendedRecipe(selection.Id, selection.Objective)) &&
        (request.SelectedOnly || request.Fallback.Target.SourceSkillId == "MelvorBase:Smithing" || ReadObjectiveProgress(request.Task) == request.Progress) &&
        (request.SmithingSlots is null || FindSmithing(request.Game) is { } smithing && request.SmithingSlots.SequenceEqual(SmithingSlotProfile(smithing))) &&
        _productionView?.Model == request.Model;

    private void PollRecipeRanking()
    {
        try
        {
            if (_recipeWork is { Task.IsCompleted: true } finished)
            {
                _recipeWork = null;
                finished.Cancellation.Dispose();
                if (finished.Task.IsCanceled || !ReferenceEquals(finished.Request, _recipeRanking))
                    _ = finished.Task.Exception;
                else
                {
                    var evaluation = finished.Task.GetAwaiter().GetResult();
                    var result = evaluation?.Route;
                    var request = finished.Request;
                    var current = IsCurrentRecipeRanking(request) && (!request.CompareCompleteRoutes ||
                        request.Objective.Recipes!.Select((recipe, index) => (recipe, index))
                            .Where(option => !IsLocked(option.recipe)).Select(option => option.index)
                            .SequenceEqual(request.Candidates.Select(candidate => candidate.Index).Distinct())) &&
                        (request.Fallback.Target.SourceSkillId == "MelvorBase:Smithing" || request.SmithingStock is null ||
                            ArtisanStockIsCurrent(request.Game, request.SmithingStock, true, request.Fallback.Target.SourceSkillId));
                    StopRecipeRanking();
                    if (current && evaluation?.Unchanged == true)
                        _window?.ShowContent();
                    else if (current && result is not null && _productionView is { } view && _window is { } window &&
                        (!IsLocked(request.Objective.Recipes![result.Candidate.Index]) ||
                            result.Candidate.Index == request.Fallback.Index && (!request.CompareCompleteRoutes || request.Candidates.Count == 0)))
                    {
                        _selectedRecipe = result.Candidate.Index;
                        _lastInputs = request.SelectedOnly ? evaluation?.Inputs : null;
                        if (request.CompareCompleteRoutes)
                            _lastRecommendedRecipeInputs = evaluation!.Inputs;
                        SetArtisanOptions(view, request.Objective);
                        RenderRecipeResult(view, request.Game, request.Task, request.Objective.Recipes![_selectedRecipe],
                            result.Candidate.Target, result.Estimate, showFallback: request.CompareCompleteRoutes && !result.IsRecommended);
                        window.ShowContent();
                    }
                    else
                        RefreshPlan(GameAccess.CurrentGame);
                }
            }
            if (_recipeRanking is not { } pending)
                return;
            if (!IsCurrentRecipeRanking(pending) ||
                (pending.Capture is not null && pending.SmithingEquipped is { } captured &&
                    (ReadRankedArtisanSupplies(pending.Game, pending.Fallback.Target.SourceSkillId) is not { } equippedNow ||
                        !captured.SequenceEqual(equippedNow))))
            {
                StopRecipeRanking();
                RefreshPlan(GameAccess.CurrentGame);
                return;
            }
            var slice = Stopwatch.GetTimestamp();
            while (pending.Capture is { } capture && InRankingCaptureSlice(slice))
            {
                if (capture.MoveNext())
                    pending.Snapshot = capture.Current;
                else
                {
                    capture.Dispose();
                    pending.Capture = null;
                }
            }
            if (pending.Capture is not null || _recipeWork is not null)
                return;
            if (pending.Snapshot is not { } snapshot)
            {
                StopRecipeRanking();
                RefreshPlan(GameAccess.CurrentGame, allowFiremakingRanking: false);
                return;
            }
            var candidates = pending.Candidates.ToArray();
            var automatic = pending.CompareCompleteRoutes;
            var fallback = automatic || pending.SelectedSmithing ? candidates.FirstOrDefault() ?? pending.Fallback : pending.Fallback;
            var previous = pending.SelectedOnly ? _lastInputs : _lastRecommendedRecipeInputs;
            if (pending.SmithingEquipped is { } equipped)
                pending.SmithingStock = new(snapshot.Inventory, equipped);
            _recipeWork = StartOpeningRanking(pending, token =>
            {
                if (pending.SelectedHerblore)
                {
                    var captured = ProductionChainCalculator.CaptureInputs(snapshot, cancellationToken: token);
                    if (previous?.SequenceEqual(captured) == true)
                        return new RecipeRankingResult(null, captured, Unchanged: true);
                    return new RecipeRankingResult(ProductionChainCalculator.RankRecipes(snapshot, [], token, fallback), captured);
                }
                var inputs = automatic || pending.SelectedSmithing ? ProductionChainCalculator.CaptureInputs(snapshot,
                    candidates.Length > 0 ? candidates.Select(candidate => candidate.Target).ToArray() : [fallback.Target], token) : null;
                if (inputs is not null)
                    inputs = inputs.Concat(candidates.Select(candidate =>
                        (object?)(candidate.EffectiveCompletionXp, candidate.ExpectedGpPerCraft))).ToArray();
                if (inputs is not null && previous?.SequenceEqual(inputs) == true)
                    return new RecipeRankingResult(null, inputs, Unchanged: true);
                return new RecipeRankingResult(ProductionChainCalculator.RankRecipes(snapshot, candidates, token,
                    fallback, allowSingleCompleteRoute: automatic || pending.SelectedSmithing), inputs);
            });
            pending.Snapshot = null;
        }
        catch (Exception ex)
        {
            StopRecipeRanking();
            ReportErrorOnce("recipe-ranking", "ranking mastery recipes", ex);
            RefreshPlan(GameAccess.CurrentGame, allowFiremakingRanking: false);
        }
    }

    private void CaptureHuntingAnimal(HuntingRankingRequest request, GatheringChoice choice, int index, bool goldValue)
    {
        if (!request.Activities.TryGetValue(choice.Id, out var activity) ||
            activity is not { IsAvailable: true, IsHidden: false, HasLiveWrapper: true } ||
            !request.Wrappers.TryGetValue(choice.Id, out var wrapper))
            return;

        var traps = ReadHuntingTrapChoices(wrapper, out _);
        request.TrapChoices[index] = traps;
        var bait = wrapper.Animal.PreferredBait;
        var baitStock = bait is null ? 0 : request.Inventory.GetItemQuantity(bait.Id);
        foreach (var trap in traps)
        {
            if (trap.Requirements?.AreMet == false)
                continue;
            var cycle = ReadHuntingCycle(request.Game, wrapper, activity, trap, goldValue);
            if (cycle is null or { Limitation: not null } or { RewardLimitation: not null })
                continue;
            var setup = ReadHuntingSetup(activity, trap, null);
            AddCandidate(false);
            if (bait is not null)
                AddCandidate(true);

            void AddCandidate(bool useBait)
            {
                var variant = ReadHuntingBaitAndJournal(wrapper, cycle, useBait, baitStock);
                if (variant is { Limitation: null, JournalLimitation: null } && (!goldValue || variant.Rewards is not null))
                    request.Candidates.Add(new(index, trap.Key, useBait, setup with { Cycle = variant }));
            }
        }
    }

    private void ApplyHuntingRanking(HuntingRankingRequest request, HuntingRanking.Result winner)
    {
        var view = _productionView!;
        var gathering = _selection!.Value.Objective.Gathering!;
        var setup = winner.Setup;
        var choice = gathering.Choices[setup.AnimalIndex];
        var estimate = winner.Estimate;
        if (request.SelectedTarget is null)
        {
            _selectedRecipe = setup.AnimalIndex;
            _selectedTrap = setup.TrapKey;
            _rankedHuntingMethod = new(choice.Id, setup.TrapKey, setup.UseBait);
            _trapChoices = request.TrapChoices[setup.AnimalIndex];
            SetGatheringOptions(view, gathering, request.Activities.Values);
            view.SetTrapOptions(_trapChoices.Select(trap => (trap.Label, trap.Icon)).ToArray(),
                Array.FindIndex(_trapChoices, trap => trap.Key == setup.TrapKey));
            view.SetHuntingBait(request.Wrappers[choice.Id].Animal.PreferredBait, setup.UseBait);
        }
        view.Render(request.Game, new ProductionTarget(choice.Id, request.Remaining), estimate, false,
            null, choice.Icon, false,
            (ProductionPlanLabels.HuntingAnimalHeading(choice.Name, choice.Location), gathering.Unit),
            failureFreeHunting: gathering.RequireFailureFreeCapture, baitRequiredHunting: gathering.RequiredHuntingBaitId is not null);
        _nextCheck = Time.GetTicksMsec() + CheckInterval;
        _window?.ShowContent();
    }

    private void SetGatheringOptions(ProductionPlanView view, GatheringObjective gathering,
        IEnumerable<GatheringActivitySnapshot> activities) =>
        view.SetRecipeOptions(gathering.Choices.Select(option =>
            (FindGatheringActivity(activities, gathering, option) is { IsAvailable: false }
                ? $"{option.Name} (Locked)" : option.Name, option.Icon)).ToArray(), _selectedRecipe);

    private void SelectFishingBait(int index)
    {
        if (_window is not { Visible: true } || _complete || GameAccess.IsComputingOffline ||
            _selection is not { Objective.Gathering.SkillId: "MelvorBase:Fishing" } ||
            index < 0 || index >= _fishingBaitChoices.Length)
            return;

        _manualFishingBait = index == 0 ? null : _fishingBaitChoices[index]?.Id ?? "";
        _lastInputs = null;
        RefreshManually();
    }

    private Item? SetFishingBaitChoices(ProductionPlanView view, FishingBaitComponent? bait)
    {
        if (bait is null)
        {
            _fishingBaitChoices = [];
            view.SetFishingBaitOptions([], 0);
            return null;
        }

        _fishingBaitChoices = [null, null, .. bait.BaitItems];
        var index = _manualFishingBait is null ? 0 : _manualFishingBait.Length == 0 ? 1 :
            Array.FindIndex(_fishingBaitChoices, item => item?.Id == _manualFishingBait);
        if (index < 0) { index = 0; _manualFishingBait = null; }
        view.SetFishingBaitOptions([("Recommended Bait", null), ("Bait: None", null),
            .. bait.BaitItems.Select(item =>
                ($"{item.DisplayName.GetPluralText(1)} · Stock {bait.Inventory.GetQuantity(item):N0}", (Texture2D?)item.Icon))], index);
        return index == 0 ? bait.SelectedBait : _fishingBaitChoices[index];
    }

    private static GatheringActivitySnapshot ApplyFishingBait(FishingActionComponent action, GatheringActivitySnapshot activity,
        FishingBaitComponent bait, Item? chosen)
    {
        if (activity.Cycle is not FishingCycle cycle ||
            action.Recipes.Values.FirstOrDefault(wrapper => wrapper.Recipe.Id == activity.ActivityId) is not { Stats: not null } recipe)
            return activity;
        return activity with { Cycle = FishingBaitReader.ApplySelection(action, recipe, bait, cycle, chosen) };
    }

    private void RefreshManually()
    {
        StopTechniqueForecast();
        StopThievingForecast();
        StopAstrologyForecast();
        StopWoodcuttingRoutes();
        StopFishingLevel();
        StopHuntingLevel();
        StopMiningRoutes();
        StopFiremakingLevel();
        _lastLevelInputs = null;
        StopRecipeRanking();
        _lastRecommendedRecipeInputs = null;
        if (GameAccess.IsComputingOffline)
        {
            Suspend();
            return;
        }

        try
        {
            RefreshPlan(GameAccess.CurrentGame);
        }
        catch (Exception ex)
        {
            _window?.SetDetails("Production plan: Unavailable");
            ReportErrorOnce("refresh", "refresh", ex);
        }
    }

    private void RefreshTechnique(Game game, AgilityLevelObjective goal)
    {
        if (_techniqueRequest is not null || _selection is not { } selection)
            return;

        var skill = goal.Skill;
        var overall = goal.Technique is null;
        var includeArenas = overall && _includeArenas;
        var definitions = (from course in skill.Config.Courses
            where (overall ? AgilityProgressionReader.IsOverallCourse(course, includeArenas) :
                course.GivesTechniqueXP && AgilityProgressionReader.IsFree(course)) && !AgilityCourseReader.IsQuestCourse(course)
            from path in course.Paths
            let wrapper = skill.Action.Courses.GetValueOrDefault(course)?.ActivePaths.GetValueOrDefault(path)
            let effectiveXp = wrapper?.Stats?.Experience?.XpToAdd?.Value
            where overall ? (effectiveXp is { } xp ? double.IsFinite(xp) && xp > 0 : path.BaseExperience > 0)
                : wrapper is not null && wrapper.Obstacles.Any(obstacle => obstacle.Obstacle.Technique?.Id == goal.TargetId)
            select (course, path, wrapper)).ToArray();
        var selected = _selectedTechniquePathId is null ? 0 :
            Array.FindIndex(definitions, entry => entry.path.Id == _selectedTechniquePathId) + 1;
        var courses = definitions.Select(entry =>
        {
            var requirements = ArtisanRecipeReader.ReadRequirements(entry.course.Requirements,
                entry.course.DisplayRequirements, goal.Technique?.UnlockRequirements);
            return new TechniqueCourse(entry.path.Id, $"{entry.course.DisplayName.Text} · {entry.path.DisplayName.Text}",
                entry.course.Icon, requirements?.AreMet == false, requirements?.GetUnmetConditions().ToArray() ?? []);
        }).ToArray();
        var basis = AgilityProgressionReader.ReadBasis(skill);
        var manual = selected > 0 && basis is not null && definitions[selected - 1].wrapper is { } activePath
            ? AgilityProgressionReader.Read(skill, activePath, basis, includeArenas, game).Path : null;
        var candidates = selected == 0 && basis is not null
            ? AgilityProgressionReader.ReadCandidates(skill, basis, overall, includeArenas, game) : [];
        var ticketStock = includeArenas
            ? ProductionPlanRequestReader.ReadItemBalance(game, AgilityProgressionReader.ArenaTicketId) : null;
        var request = new TechniquePlanRequest(game, selection.Task, goal, goal.CurrentLevel, courses, selected,
            _selectedTechniquePathId, manual, candidates, ReadTechniqueCaps(skill), _guaranteedAgilityOnly, includeArenas, ticketStock);
        var targets = new Dictionary<string, int> { [goal.TargetId] = goal.Level };

        if (_renderedTechniqueCourses.Count == 0)
        {
            _renderedTechniqueCourses = request.Courses;
            _productionView?.SetRecipeOptions(TechniqueOptions(request.Courses), selected);
            _productionView?.SetFindingBestMethod(true);
        }
        _window?.ShowContent(resultReady: false);
        var paths = selected == 0 ? candidates : manual is not null ? [manual] : Array.Empty<AgilityProgressionPath>();
        _techniqueRequest = request;
        StartAgilitySupplyCapture(game, paths.Select(path => path.Supplies), acquisition =>
            _techniqueWork = StartOpeningRanking(request, token => acquisition is not null
                ? ProductionChainCalculator.OptimizeAgilityLevel(acquisition, paths, targets, selected != 0, request.GuaranteedOnly, token)
                : selected == 0 ? AgilityProgression.ForecastAdaptive(candidates, targets, guaranteedOnly: request.GuaranteedOnly, token: token).Forecast
                : manual is not null ? AgilityProgression.Forecast(manual, targets, request.GuaranteedOnly, token)
                : new AgilityProgressionForecast(null, [], new Dictionary<string, double>(), "Effective course statistics are unavailable.")));
    }

    private static (string Id, int Cap)[] ReadTechniqueCaps(AgilityEntity skill) =>
        [(skill.Id, skill.Experience?.LevelCap ?? 0),
            .. skill.Techniques.ActiveTechniques.Values.OrderBy(technique => technique.Technique.Id, StringComparer.Ordinal)
                .Select(technique => (technique.Technique.Id, technique.Experience?.LevelCap ?? 0))];

    private static IReadOnlyList<(string Label, Texture2D? Icon)> TechniqueOptions(IReadOnlyList<TechniqueCourse> courses) =>
        [("Recommended Route", null), .. courses.Select(course =>
            (course.Locked ? $"{course.Name} (Locked)" : course.Name, course.Icon))];

    private void StopTechniqueForecast()
    {
        StopAgilitySupplies();
        _techniqueRequest = null;
        if (_techniqueWork is not { } work)
            return;
        _techniqueWork = null;
        work.Cancellation.Cancel();
        _ = work.Task.ContinueWith(task =>
        {
            _ = task.Exception;
            work.Cancellation.Dispose();
        }, TaskScheduler.Default);
        _productionView?.SetFindingBestMethod(false);
    }

    private void PollTechniqueForecast(Game? game)
    {
        if (_techniqueWork is not { Task.IsCompleted: true } work)
            return;
        var request = work.Request;
        _techniqueRequest = null;
        _techniqueWork = null;
        work.Cancellation.Dispose();
        _productionView?.SetFindingBestMethod(false);
        if (work.Task.Exception is { } error)
            ReportErrorOnce("agility-technique", "forecasting Agility levels", error.GetBaseException());
        if (GameAccess.IsComputingOffline || game is not { IsSaveLoaded: true } || !ReferenceEquals(game, request.Game) ||
            !ReferenceEquals(game, GameAccess.CurrentGame) || _window is not { Visible: true } || _complete ||
            _selectedTechniquePathId != request.RequestedPath || _guaranteedAgilityOnly != request.GuaranteedOnly ||
            (request.Goal.Technique is null && _includeArenas != request.IncludeArenas) ||
            _selection is not { } selection || !ReferenceEquals(selection.Task, request.Task) ||
            !ReferenceEquals(selection.Objective.AgilityLevel, request.Goal) || request.Task.IsComplete)
            return;
        try
        {
            if (!request.Caps.SequenceEqual(ReadTechniqueCaps(request.Goal.Skill)))
            {
                RefreshPlan(game);
                return;
            }
            RenderTechnique(request, work.Task.IsCompletedSuccessfully ? work.Task.Result : null);
            _nextCheck = Time.GetTicksMsec() + CheckInterval;
        }
        catch (Exception ex) { ReportErrorOnce("agility-technique-view", "showing the Agility forecast", ex); }
    }

    private void RenderTechnique(TechniquePlanRequest request, AgilityProgressionForecast? forecast)
    {
        var selected = request.Selected == 0 ? null : request.Courses[request.Selected - 1];
        var skill = request.Goal.Skill;
        var techniques = skill.Techniques.Config.Techniques;
        var route = forecast?.ExpectedDuration is not null
            ? ProductionPlanLabels.AgilityLevelRouteRows(forecast.Batches, request.Goal.TargetId, request.Goal.Level, CourseName, id => Technique(id).Name)
            : [];
        (AgilityTicketBudget Budget, long? Stock)? tickets = null;
        if (forecast?.ArenaTickets is { } budget)
            tickets = (budget, request.ArenaTicketStock);
        _renderedTechniqueCourses = request.Courses;
        _selectedRecipe = request.Selected;
        _productionView?.RenderTechnique(request.Game, request.Goal.Technique?.DisplayName.Text ?? skill.DisplayName.Text,
            request.Goal.Technique?.Icon ?? skill.Icon, request.Level, request.Goal.Level, TechniqueOptions(request.Courses),
            request.Selected, route, forecast?.ExpectedDuration, forecast?.Batches.Any(batch => batch.CanDealDamage) == true,
            selected?.Locked == true, selected?.Prerequisites ?? [], request.GuaranteedOnly,
            request.Goal.Technique is null ? request.IncludeArenas : null, tickets, forecast?.Limitation, StageSuccess, Technique, forecast?.Supplies, forecast?.PreparationDuration);
        _window?.ShowContent();

        string CourseName(string? id) => request.Courses.FirstOrDefault(course => course.Id == id)?.Name ??
            (from course in skill.Config.Courses
             from path in course.Paths
             where path.Id == id
             select $"{course.DisplayName.Text} · {path.DisplayName.Text}").FirstOrDefault() ?? "Unavailable";

        AgilitySuccessRequirements? StageSuccess(ProductionPlanLabels.LevelRouteRow stage)
        {
            var path = request.ManualPath ?? request.Candidates.FirstOrDefault(candidate => candidate.Id == stage.ExpansionId);
            return path is null ? null : AgilityProgression.SuccessRequirements(path, stage.AgilityOpeningLevels);
        }

        (string Name, Texture2D? Icon) Technique(string id)
        {
            var technique = techniques.FirstOrDefault(candidate => candidate.Id == id);
            return (technique?.DisplayName.Text ?? id, technique?.Icon);
        }
    }

    private void RefreshPlan(Game? game, bool allowFiremakingRanking = true)
    {
        if (_window is not { Visible: true } window || _productionView is not { } view || _selection is not { } selection || _complete)
            return;

        if (GameAccess.IsComputingOffline)
        {
            Suspend();
            return;
        }

        if (game is not { IsSaveLoaded: true } || !ReferenceEquals(game, selection.Game))
        {
            Clear();
            return;
        }

        try
        {
            if (selection.Task.IsComplete && selection.Objective.Equipment is null)
            {
                var (current, required) = ReadObjectiveProgress(selection.Task);
                CompletePlan(window, view, current, required);
                return;
            }

            _nextCheck = Time.GetTicksMsec() + CheckInterval;
            window.SetRefreshVisible(true);
            window.SetRefreshEnabled(true);
            if (selection.Objective.ThievingLevel is { } thievingLevel)
            {
                RefreshThievingLevel(game, selection.Task, thievingLevel, view);
                return;
            }

            if (selection.Objective.AstrologyLevel is { } astrologyLevel)
            {
                RefreshAstrologyLevel(game, selection.Task, astrologyLevel, view);
                return;
            }
            if (selection.Objective.HuntingLevel is { } huntingLevel)
            {
                RefreshHuntingLevel(game, selection.Task, huntingLevel);
                return;
            }
            if (selection.Objective.HuntingDiscovery is { } discovery)
            {
                RefreshHuntingDiscovery(game, selection.Id, discovery, view);
                window.ShowContent();
                return;
            }
            if (selection.Objective.FiremakingLevel is not null || selection.Objective.CookingLevel is not null || selection.Objective.SmithingLevel is not null || selection.Objective.StepArtisanLevel is not null)
            {
                RefreshFiremakingLevel(game, selection.Task, selection.Objective);
                return;
            }
            if (_recipeRanking is not null)
            {
                window.ShowContent(resultReady: false);
                return;
            }
            if (allowFiremakingRanking && (UsesRecommendedRecipe(selection.Id, selection.Objective) ||
                    selection.Objective.Recipes?.FirstOrDefault() is HerbloreRecipe ||
                    ReadTarget(selection.Task, selection.Objective, selection.Objective.Recipes?.ElementAtOrDefault(_selectedRecipe))?.SourceSkillId == "MelvorBase:Smithing") &&
                PrepareRecipeRanking(game, selection.Task, selection.Id, selection.Objective))
            {
                window.ShowContent(resultReady: false);
                return;
            }
            if (selection.Objective.Equipment is { } equipment)
            {
                RefreshEquipment(game, selection.Task, equipment, view, () => CompletePlan(window, view, 1, 1));
                window.ShowContent();
                return;
            }
            if (selection.Objective.AgilityLevel is { } technique)
            {
                RefreshTechnique(game, technique);
                return;
            }
            if (selection.Objective.Gathering is { } gathering)
            {
                if (gathering.UsesMiningRoutes)
                {
                    RefreshMiningRoutes(game, selection.Task, gathering);
                    return;
                }
                if (gathering.SkillId == "MelvorBase:Fishing")
                {
                    RefreshFishingLevel(game, selection.Task, gathering);
                    return;
                }
                if (gathering.UsesWoodcuttingRoutes)
                {
                    RefreshWoodcuttingRoutes(game, selection.Task, gathering);
                    return;
                }
                if (gathering is { SkillId: "MelvorBase:Thieving", RareItemId: null } &&
                    game.Entities.TryGetObjectById(gathering.SkillId, out var thievingEntity) && thievingEntity is ThievingEntity thieving)
                {
                    StartThievingForecast(game, selection.Task, thieving, null, gathering);
                    return;
                }
                var choice = gathering.Choices[_selectedRecipe];
                var (current, required) = ReadObjectiveProgress(selection.Task);
                var progress = RemainingTarget(choice.Id, current, required, gathering.SkillId);
                if (progress is null || progress.Quantity == 0)
                {
                    window.SetDetails(progress is null ? "Remaining quantity: Unavailable" : "Remaining quantity: 0");
                    return;
                }

                var activities = _huntingRanking?.Activities.Values ?? ReadMasteryActivities(game, gathering, choice.Id).ToArray();
                if (selection.Objective.ShowRecipeChoice)
                    SetGatheringOptions(view, gathering, activities);
                var activity = FindGatheringActivity(activities, gathering, choice) ?? new GatheringActivitySnapshot(
                    choice.Id, "", true, null, null, null, null, null);
                var inventory = _huntingRanking?.Inventory ?? ProductionPlanRequestReader.ReadInventory(game);
                if (gathering.SkillId == "MelvorBase:Hunting")
                    activity = ApplyHuntingSelection(game, gathering.SkillId, activity, inventory, view,
                        gathering.Unit == "GP", gathering.RequireFailureFreeCapture, gathering.RequiredHuntingBaitId is not null);
                if (_huntingRanking is not null)
                {
                    window.ShowContent(resultReady: false);
                    return;
                }
                var targetActivity = new GatheringObjectiveTarget(gathering.SkillId, choice.Id, progress.Quantity)
                {
                    CountWoodcuttingDamage = gathering.Unit == "damage",
                    CountGoldValue = gathering.Unit == "GP",
                    RequireFailureFreeCapture = gathering.RequireFailureFreeCapture,
                    RequiredHuntingBaitId = gathering.RequiredHuntingBaitId,
                    BudgetSelectedHuntingBait = gathering.SkillId == "MelvorBase:Hunting",
                    AcquisitionOnly = gathering.RareItemId is not null
                };
                if (gathering.SkillId == "MelvorBase:Hunting")
                {
                    var huntRequest = new HuntingRankingRequest(game, selection.Task, progress.Quantity, inventory,
                        new Dictionary<string, GatheringActivitySnapshot>(), new Dictionary<string, ActiveHuntingAnimal>(), targetActivity);
                    huntRequest.Candidates.Add(new(_selectedRecipe, _selectedTrap ?? "",
                        activity.Cycle is HuntingCycle { SelectedBaitItemId: not null }, activity));
                    _huntingRanking = huntRequest;
                    context.Tree.ProcessFrame += PollHuntingRanking;
                    window.ShowContent();
                    return;
                }
                if (activity.Cycle is AgilityCycle { Optimization.Supplies: { } agilitySupplies } && activity.IsAvailable)
                {
                    if (_agilityCapture is null && _agilityActivityWork is null)
                        StartAgilityActivity(game, selection.Task, progress, targetActivity, activity, inventory,
                            choice, gathering.Unit, agilitySupplies);
                    window.ShowContent();
                    return;
                }
                var activityInputs = ProductionChainCalculator.CaptureInputs(targetActivity, activity, inventory);
                if (_lastInputs is null || !_lastInputs.SequenceEqual(activityInputs))
                {
                    var result = ProductionChainCalculator.Calculate(targetActivity, activity, inventory).Expected;
                    var note = targetActivity.CountGoldValue ? gathering.SkillId switch
                    {
                        "MelvorBase:Mining" => "Includes primary and bonus drops at base sell value.",
                        "MelvorBase:Fishing" => "Includes fish, junk and special rewards.",
                        "MelvorBase:Thieving" => "Includes stolen GP and the base sell value of loot.",
                        _ => "Includes primary and bonus drops at base sell value."
                    } : null;
                    var summaryName = ProductionPlanLabels.HuntingAnimalHeading(choice.Name, choice.Location);
                    view.Render(game, progress, result, false, note, choice.Icon, false, (summaryName, gathering.Unit),
                        activity.Cycle as ThievingCycle, gathering.RequireFailureFreeCapture, gathering.RequiredHuntingBaitId is not null);
                    if (gathering.RareItemId is not null && required is > 1 && current is { } gained)
                        view.AddRareObjectiveProgress(gained, required.Value);
                    _lastInputs = activityInputs;
                }
                window.ShowContent();
                return;
            }
            var selectedRecipe = selection.Objective.Recipes?[_selectedRecipe];
            var target = ReadTarget(selection.Task, selection.Objective, selectedRecipe);
            if (target is null)
            {
                window.SetDetails("Remaining quantity: Unavailable");
                ReportOnce($"task-data:{selection.Id}",
                    $"[WARNING] Mastery Plan task data unavailable for {selection.Id}: missing or invalid item count or target.");
                return;
            }

            if (target.Quantity == 0)
            {
                ClearRenderedPlan();
                window.SetRefreshEnabled(false);
                window.SetDetails("Remaining quantity: 0");
                return;
            }

            var variants = SmithingGpVariants(selection.Task, selectedRecipe, target, _sacrificialAnvilOverride).ToArray();
            target = variants[0];
            if (ProductionPlanRequestReader.Read(game, target, selectedRecipe as ArtisanRecipe, view.Model) is not { } request)
            {
                window.SetDetails($"Remaining quantity: {target.Quantity:N0}\nProduction plan: Unavailable");
                return;
            }

            if (selectedRecipe is not null)
                SetArtisanOptions(view, selection.Objective);

            var inputs = variants.Length > 1 ? ProductionChainCalculator.CaptureInputs(request, variants) : ProductionChainCalculator.CaptureInputs(request);
            if (_lastInputs is { } previous && previous.SequenceEqual(inputs))
            {
                window.ShowContent();
                return;
            }

            var ranked = variants.Length > 1 ? ProductionChainCalculator.RankRecipes(request,
                variants.Select(variant => new ProductionChainCalculator.RecipeCandidate(_selectedRecipe, variant)).ToArray(),
                default, new(_selectedRecipe, request.Target), allowSingleCompleteRoute: true) : null;
            var bestTarget = ranked?.Candidate.Target ?? request.Target;
            var bestEstimate = ranked?.Estimate ?? ProductionChainCalculator.Calculate(request).Expected;
            _lastInputs = null;
            RenderRecipeResult(view, game, selection.Task, selectedRecipe, bestTarget, bestEstimate,
                showFallback: UsesRecommendedRecipe(selection.Id, selection.Objective));
            _lastInputs = inputs;
            window.ShowContent();
        }
        catch (Exception ex)
        {
            window.SetDetails("Production plan: Unavailable");
            ReportErrorOnce("refresh", "refresh", ex);
        }
    }

    private void SetArtisanOptions(ProductionPlanView view, Objective objective)
    {
        var options = objective.ShowRecipeChoice
            ? objective.Recipes!.Select(recipe =>
                (IsLocked(recipe) ? $"{recipe.DisplayName.Text} (Locked)" : recipe.DisplayName.Text,
                    ProductionPlanView.GetRecipeIcon(recipe))).ToArray() : [];
        if (OffersRecommendedRecipe(objective) && _selection is { } selection)
            view.SetRecipeOptions([("Recommended Route", null), .. options],
                UsesRecommendedRecipe(selection.Id, objective) ? 0 : _selectedRecipe + 1);
        else
            view.SetRecipeOptions(options, _selectedRecipe);
    }

    private static void RenderRecipeResult(ProductionPlanView view, Game game, ActiveMasteryGuildTask task,
        ICategorizedRecipe<RecipeCategory>? recipe, ProductionTarget target, ProductionChainNode estimate, bool showFallback = false)
    {
        var anvil = SmithingAnvilCredit(task, recipe);
        view.SetSacrificialAnvil(anvil is not null, eligible: anvil is not null, selected: target.SacrificialAnvil is not null);
        var remainingSmithingGp = task.Task.Goal is GainItemValueGoal { Component.Entity: SmithingEntity } &&
            task.ActiveGoal is { } progress ? Math.Max(0, progress.MaxProgress - progress.CurrentProgress) : (double?)null;
        var note = task.ActiveGoal switch
        {
            _ when target.SourceSkillId == "MelvorBase:Beastcrafting" => null,
            _ when showFallback && target.SourceSkillId == "MelvorBase:Herblore" => "No complete recommendation available.",
            _ when task.Task.Goal is GainItemValueGoal => remainingSmithingGp is null
                ? "Uses base sell value." : null,
            _ when showFallback && recipe is not null => $"Fallback recipe · {recipe.DisplayName.Text}",
            _ => null
        };
        view.Render(game, target, estimate, recipe is HerbloreRecipe, note,
            recipe is not null ? ProductionPlanView.GetRecipeIcon(recipe) : null, isBurn: task.Task.Goal is BurnRecipeGoal,
            remainingSmithingGp: remainingSmithingGp,
            exactCompletions: task.Task.Goal is CreateRecipeGoal { UseOutputQuantity: false } &&
                target.Unit == ProductionTargetUnit.CompletedCrafts);
    }

    private static bool IsGatheringGoal(ActiveMasteryGuildTask task) => task.ActiveGoal is not null &&
        task.Task is { ConditionGoal: null, TriggerGoal: null } && task.Task.Goal switch
        {
            CutTreeGoal { Recipe: { } tree } cut => cut.Conditions?.Conditions.Count is null or 0 &&
                !IsQuestWoodcuttingRecipe(tree),
            DamageTreeGoal damage => damage.Conditions?.Conditions.Count is null or 0 &&
                (damage.Recipe is null || !IsQuestWoodcuttingRecipe(damage.Recipe)),
            GainItemValueGoal { Item: null, Currency.Id: "MelvorBase:GoldPieces",
                Component: WoodcuttingActionComponent { Entity: WoodcuttingEntity woodcutting } action } value =>
                value.Conditions?.Conditions.Count is null or 0 && ReferenceEquals(action, woodcutting.Action) &&
                woodcutting.MasteryGuild.ActiveTasks.TryGetValue(task.Task, out var assigned) && ReferenceEquals(assigned, task),
            GainItemValueGoal { Item: null, Currency.Id: "MelvorBase:GoldPieces",
                Component: MiningActionComponent { Entity: MiningEntity mining } action } value =>
                value.Conditions?.Conditions.Count is null or 0 && ReferenceEquals(action, mining.Action) &&
                mining.MasteryGuild.ActiveTasks.TryGetValue(task.Task, out var assigned) && ReferenceEquals(assigned, task),
            MineRockGoal { Recipe: { } rock } mine => mine.Conditions?.Conditions.Count is null or 0 &&
                !GatheringSourceReader.IsQuestMiningRecipe(rock),
            GainItemValueGoal { Item: null, Currency.Id: "MelvorBase:GoldPieces",
                Component: FishingActionComponent { Entity: FishingEntity fishing } action } value =>
                value.Conditions?.Conditions.Count is null or 0 && ReferenceEquals(action, fishing.Action) &&
                fishing.MasteryGuild.ActiveTasks.TryGetValue(task.Task, out var assigned) && ReferenceEquals(assigned, task),
            GainItemValueGoal { Item: null, Currency.Id: "MelvorBase:GoldPieces",
                Component: HuntingActionComponent { Entity: HuntingEntity hunting } action } value =>
                value.Conditions?.Conditions.Count is null or 0 && ReferenceEquals(action, hunting.Action) &&
                hunting.MasteryGuild.ActiveTasks.TryGetValue(task.Task, out var assigned) && ReferenceEquals(assigned, task),
            FishRecipeGoal { Recipe: { } spot } fish => fish.Conditions?.Conditions.Count is null or 0 &&
                !GatheringSourceReader.IsQuestFishingRecipe(spot),
            TrapAnimalLocationGoal { Location: not null } hunt => hunt.Conditions?.Conditions.Count is null or 0,
            TrapAnimalGoal { Animal: { PreferredBait: not null } baited, Species: null, WithoutFail: false, UsingBait: true } hunt =>
                (hunt.Conditions?.Conditions.Count is null or 0) && !HuntingRewardReader.IsQuestAnimal(baited),
            TrapAnimalGoal { Animal: { } animal, Species: null, WithoutFail: true, UsingBait: false } hunt =>
                (hunt.Conditions?.Conditions.Count is null or 0) && !HuntingRewardReader.IsQuestAnimal(animal),
            _ => false
        };

    private static IEnumerable<GatheringActivitySnapshot> ReadMasteryActivities(Game game, GatheringObjective objective,
        string? selected = null)
    {
        if (objective.SkillId == "MelvorBase:Woodcutting")
            return game.Entities.TryGetObjectById(objective.SkillId, out var woodcuttingEntity) &&
                woodcuttingEntity is WoodcuttingEntity woodcutting
                ? woodcutting.Action.Config.Recipes.Where(recipe => !IsQuestWoodcuttingRecipe(recipe))
                    .Select(recipe => GatheringSourceReader.ReadWoodcuttingActivity(woodcutting.Action, recipe,
                        woodcutting.Action.Trees.GetValueOrDefault(recipe), includeRewards: false,
                        includeTiming: selected is null || recipe.Id == selected))
                : [];
        if (objective.SkillId == "MelvorBase:Mining")
            return game.Entities.TryGetObjectById(objective.SkillId, out var miningEntity) && miningEntity is MiningEntity mining
                ? mining.Action.Config.Recipes.Where(recipe => !GatheringSourceReader.IsQuestMiningRecipe(recipe))
                    .Select(recipe => GatheringSourceReader.ReadMiningActivity(mining.Action, recipe,
                        mining.Action.Rocks.GetValueOrDefault(recipe), retainProgress: true))
                : [];
        if (objective.SkillId == "MelvorBase:Agility")
            return game.Entities.TryGetObjectById(objective.SkillId, out var agilityEntity) && agilityEntity is AgilityEntity agility
                ? objective.Choices.Select(choice => AgilityCourseReader.Read(agility, choice.CourseId ?? choice.Id,
                        objective.AgilityRewardItemId, choice.CourseId is null ? null : choice.Id, game))
                    .OfType<GatheringActivitySnapshot>() : [];
        if (objective.SkillId == "MelvorBase:Hunting")
            return GatheringSourceReader.ReadHuntingObjectives(game);
        if (objective.SkillId != "MelvorBase:Thieving")
            return GatheringSourceReader.Read(game, includeNativeHuntingBait: selected is null);
        return game.Entities.TryGetObjectById(objective.SkillId, out var entity) && entity is ThievingEntity skill
            ? ThievingReader.Read(skill, objective.RareItemId, selected) : [];
    }

    private static Objective? ReadAgilityObjective(ActiveMasteryGuildTask task)
    {
        if (task.Task is not { Goal: null, TriggerGoal: null } definition)
            return null;
        if (task.ConditionGoal is AgilityTechniqueLevelCondition { Component.Entity: AgilityEntity techniqueSkill, Technique: { } technique } goal &&
            ReferenceEquals(techniqueSkill.Techniques, goal.Component) && goal.Level > 0 &&
            techniqueSkill.Techniques.Config.Techniques.Any(candidate => candidate.Id == technique.Id) &&
            techniqueSkill.MasteryGuild.ActiveTasks.TryGetValue(definition, out var techniqueTask) && ReferenceEquals(techniqueTask, task))
            return new Objective(goal.GetDescription(centered: false, coloured: false)
                .Replace("[b]", "", StringComparison.Ordinal).Replace("[/b]", "", StringComparison.Ordinal),
                ShowRecipeChoice: true, AgilityLevel: new(techniqueSkill, goal.Level, technique));
        if (task.ConditionGoal is LevelCondition { Component.Entity: AgilityEntity agilitySkill, Level: > 0 } level &&
            ReferenceEquals(agilitySkill.Experience, level.Component) &&
            agilitySkill.MasteryGuild.ActiveTasks.TryGetValue(definition, out var skillTask) && ReferenceEquals(skillTask, task))
            return new Objective($"Achieve {agilitySkill.DisplayName.Text} Level {level.Level:N0}",
                ShowRecipeChoice: true, AgilityLevel: new(agilitySkill, level.Level));
        if (task.ConditionGoal is ItemStatisticCondition
            {
                Item: { Id: "MelvorBase:ArenaRewardToken" or "MelvorBase:AgilityMark" } item,
                Statistic: ItemGainedStatistic { Id: "MelvorBase:AgilityItemGained", Component.Entity: AgilityEntity agility }
            } itemCondition && double.IsFinite(itemCondition.Value) && itemCondition.Value >= 0 &&
            agility.MasteryGuild.ActiveTasks.TryGetValue(definition, out var assigned) && ReferenceEquals(assigned, task))
        {
            var marks = item.Id == "MelvorBase:AgilityMark";
            var choices = marks
                ? AgilityCourseReader.MarkPaths(agility, item.Id).Select(entry => new GatheringChoice(entry.Path.Id,
                    entry.Course.Paths.Count == 1 ? entry.Course.DisplayName.Text : $"{entry.Course.DisplayName.Text} · {entry.Path.DisplayName.Text}",
                    entry.Course.Icon, entry.Course.Id)).ToArray()
                : AgilityCourseReader.TokenCourses(agility, item.Id)
                    .Select(course => new GatheringChoice(course.Id, course.DisplayName.Text, course.Icon)).ToArray();
            return choices.Length == 0 ? null : new Objective($"Gain {item.DisplayName.GetPluralText(2)}",
                ShowRecipeChoice: choices.Length > 1, Gathering: new(agility.Id, marks ? "marks" : "tokens", choices, AgilityRewardItemId: item.Id));
        }
        if (task.ConditionGoal is not AgilityCourseStatisticCondition
            {
                Course: { } course,
                Statistic: AgilityCourseCompletedStatistic { Id: "MelvorBase:AgilityCourseCompleted", Component.Entity: AgilityEntity skill }
            } condition ||
            !double.IsFinite(condition.Value) || condition.Value < 0 || AgilityCourseReader.IsQuestCourse(course) ||
            !skill.MasteryGuild.ActiveTasks.TryGetValue(definition, out var active) || !ReferenceEquals(active, task))
            return null;
        return new Objective($"Complete {course.DisplayName.Text}",
            Gathering: new(skill.Id, "course completions", [new(course.Id, course.DisplayName.Text, course.Icon)]));
    }

    private static Objective? ReadThievingObjective(ActiveMasteryGuildTask task)
    {
        if (task.Task is { Goal: null, TriggerGoal: null } && task.ConditionGoal is ItemStatisticCondition
            {
                Item: { } target,
                Statistic: ItemGainedStatistic { Id: "MelvorBase:ThievingItemGained", Component: ThievingActionComponent source }
            } condition && double.IsFinite(condition.Value) && condition.Value >= 0)
            return RareItem(source, target, condition.Value);

        if (task.ActiveGoal is null || task.Task is not { ConditionGoal: null, TriggerGoal: null, Goal: { } goal } ||
            goal.Conditions?.Conditions.Count > 0)
            return null;
        return goal switch
        {
            PickpocketTargetTypeGoal { Component: ThievingActionComponent action, Location: { } location, TargetType: { } type } =>
                Make(action, type.Id == "MelvorBase:Heist" ? "heists" : "pickpockets", type.Id switch
                    {
                        "MelvorBase:NPC" => "Pickpocket NPCs",
                        "MelvorBase:Stall" => "Steal from Stalls",
                        "MelvorBase:Chest" => "Steal from Locked Chests",
                        "MelvorBase:Heist" => $"Complete Heists in {location.DisplayName.Text}",
                        _ => $"Steal from {type.DisplayName.Text}"
                    },
                    recipe => recipe.RecipeType.Id == type.Id && recipe.Category.Id == location.Id),
            GainItemValueGoal { Component: ThievingActionComponent action, Item: null, Currency.Id: "MelvorBase:GoldPieces" } =>
                Make(action, "GP", "Steal rewards worth GP", _ => true),
            GainItemGoal { Component: ThievingActionComponent action, Item: { } item } itemGoal =>
                RareItem(action, item, itemGoal.MaxProgress),
            _ => null
        };

        Objective? RareItem(ThievingActionComponent action, Item item, double required) =>
            Make(action, "items", $"Steal {item.DisplayName.GetPluralText(required == 1 ? 1 : 2)}",
                recipe => ThievingReader.IsRareItemSource(action, recipe, item.Id), item.Id);

        Objective? Make(ThievingActionComponent action, string unit, string title, Func<ThievingRecipe, bool> eligible,
            string? itemId = null)
        {
            if (action.Entity is not ThievingEntity skill || !ReferenceEquals(skill.Action, action) ||
                !skill.MasteryGuild.ActiveTasks.TryGetValue(task.Task, out var assigned) || !ReferenceEquals(task, assigned))
                return null;
            var choices = ThievingReader.Eligible(action).Where(eligible)
                .Select(recipe => new GatheringChoice(recipe.Id, recipe.DisplayName.Text,
                    itemId is null ? recipe.Icon : recipe.Media ?? recipe.Icon)).ToArray();
            return choices.Length == 0 ? null : new Objective(title, ShowRecipeChoice: choices.Length > 1,
                Gathering: new(skill.Id, unit, choices, itemId));
        }
    }

    private static Objective? ReadGatheringObjective(ActiveMasteryGuildTask task)
    {
        if (!IsGatheringGoal(task))
            return null;
        return task.Task.Goal switch
        {
            CutTreeGoal { Recipe: { } tree } g => Make(g.Component.Entity.Id, "cuts", ProductionPlanLabels.CutTreeTitle(tree.DisplayName.Text),
                [new(tree.Id, tree.DisplayName.Text, tree.Icon)]),
            DamageTreeGoal g => Make(g.Component.Entity.Id, "damage", "Deal Woodcutting damage",
                (g.Recipe is { } tree ? new[] { tree } : g.Component.Config.Recipes.AsEnumerable())
                    .Where(recipe => !IsQuestWoodcuttingRecipe(recipe))
                    .Select(recipe => new GatheringChoice(recipe.Id, recipe.DisplayName.Text, recipe.Icon)).ToArray()),
            GainItemValueGoal { Component: WoodcuttingActionComponent { Entity: WoodcuttingEntity woodcutting } } =>
                WoodcuttingObjective(woodcutting, "GP", "Gather products worth GP"),
            GainItemValueGoal { Component: MiningActionComponent { Entity: MiningEntity mining } } =>
                MiningObjective(mining, "GP", "Mine products worth GP"),
            GainItemValueGoal { Component: FishingActionComponent fishing } =>
                FishingObjective(fishing, "GP", "Catch items worth GP"),
            GainItemValueGoal { Component: HuntingActionComponent hunting } => Make(hunting.Entity.Id,
                "GP", "Hunt for rewards worth GP", hunting.Config.Animals
                    .Where(animal => !HuntingRewardReader.IsQuestAnimal(animal))
                    .Select(HuntingChoice).ToArray()),
            MineRockGoal { Recipe: { } rock } g => Make(g.Component.Entity.Id, "breaks", ProductionPlanLabels.BreakRockTitle(rock.DisplayName.Text),
                [new(rock.Id, rock.DisplayName.Text, rock.Icon)]),
            FishRecipeGoal { Recipe: { } spot } g => Make(g.Component.Entity.Id, "catches", ProductionPlanLabels.FishingTitle(spot.DisplayName.Text),
                [new(spot.Id, spot.DisplayName.Text, spot.Icon)]),
            TrapAnimalLocationGoal { Location: { } location } g => Make(g.Component.Entity.Id, "captures", ProductionPlanLabels.HuntingTitle(location.DisplayName.Text),
                g.Component.Config.Animals.Where(animal => animal.Location?.Id == location.Id && !HuntingRewardReader.IsQuestAnimal(animal))
                    .Select(HuntingChoice).ToArray()),
            TrapAnimalGoal { UsingBait: true, Animal: { PreferredBait: { } bait } baited } g => Make(g.Component.Entity.Id, "captures",
                $"Trap {baited.DisplayName.Text} While Using Bait", [HuntingChoice(baited)], requiredBaitId: bait.Id),
            TrapAnimalGoal { Animal: { } animal } g => Make(g.Component.Entity.Id, "captures",
                $"Trap {animal.DisplayName.Text} Without Failing",
                [HuntingChoice(animal)], requireFailureFreeCapture: true),
            _ => null
        };

        static GatheringChoice HuntingChoice(HuntingAnimal animal) => new(animal.Id, animal.DisplayName.Text, animal.Icon,
            Location: animal.Location?.DisplayName.Text);

        static Objective? Make(string skill, string unit, string title, GatheringChoice[] choices,
            bool requireFailureFreeCapture = false, string? requiredBaitId = null) =>
            choices.Length == 0 ? null : new Objective(title, ShowRecipeChoice: choices.Length > 1,
                Gathering: new(skill, unit, choices, RequireFailureFreeCapture: requireFailureFreeCapture, RequiredHuntingBaitId: requiredBaitId));
    }

    private static bool IsQuestWoodcuttingRecipe(WoodcuttingRecipe recipe) =>
        ArtisanRecipeReader.HasQuestRequirements(GatheringSourceReader.WoodcuttingRequirements(recipe));

    private static GatheringActivitySnapshot? FindGatheringActivity(IEnumerable<GatheringActivitySnapshot> activities,
        GatheringObjective objective, GatheringChoice choice) => activities.FirstOrDefault(activity =>
            activity.ActivityId == choice.Id && activity.Identity?.SkillId == objective.SkillId && !activity.IsIncidental &&
            (objective.SkillId is not ("MelvorBase:Fishing" or "MelvorBase:Hunting") || activity.IsObjectiveOnly));

    private static bool IsComplete(ActiveMasteryGuildTask task, bool equipment) =>
        equipment ? EquipmentMastery.IsComplete(task.IsComplete, task.TriggerGoalMet) : task.IsComplete;

    private void CompletePlan(AddonWindow window, ProductionPlanView view, double? current, double? required)
    {
        StopThievingForecast();
        StopAstrologyForecast();
        StopWoodcuttingRoutes();
        StopFishingLevel();
        StopHuntingLevel();
        StopMiningRoutes();
        StopFiremakingLevel();
        StopHuntingRanking();
        StopRecipeRanking();
        _complete = true;
        StopTechniqueForecast();
        _lastInputs = null;
        _nextCheck = 0;
        window.SetRefreshVisible(false);
        view.ShowCompletion(MasteryCompletion.FormatProgress(current, required), _completion.GetMessage(Random.Shared));
        window.ShowContent();
        window.ScrollToTop();
    }

    private EquipmentObjective? ReadEquipmentObjective(ActiveMasteryGuildTask task)
    {
        return task.TriggerGoal switch
        {
            ItemEquippedTrigger trigger => Read(trigger.Item, false, trigger.Chance, trigger.Conditions),
            ToolbeltItemEquippedTrigger trigger => Read(trigger.Item, true, trigger.Chance, trigger.Conditions),
            _ => null
        };

        EquipmentObjective? Read(Item? item, bool toolbelt, double? chance, ConditionGroup? conditions)
        {
            var extraRequirements = task is not { Task.Goal: null, ConditionGoal: null, ActiveGoal: null } ||
                chance.HasValue || conditions?.Conditions.Count > 0;
            return item is not null && EquipmentMastery.PlanAcquisition(item.Id, toolbelt, extraRequirements,
                id => GameAccess.CurrentGame is { IsSaveLoaded: true } game && LootSources(game, id).Count > 0,
                id => GameAccess.CurrentGame is { IsSaveLoaded: true } game && Upgrades(game).ContainsKey(id)) is { } route
                ? new(item, route) : null;
        }
    }

    private void RefreshEquipment(Game game, ActiveMasteryGuildTask task, EquipmentObjective objective,
        ProductionPlanView view, Action complete)
    {
        var item = objective.Item;
        var completed = EquipmentMastery.IsComplete(task.IsComplete, task.TriggerGoalMet);
        var (equipped, requirements) = completed ? (false, null) : task.TriggerGoal switch
        {
            ItemEquippedTrigger trigger => (trigger.Component.IsItemEquipped(item),
                item.Capabilities.TryGet<EquipmentCapability>(out var capability)
                    ? ArtisanRecipeReader.ReadRequirements(capability.Requirements) : new RecipeRequirementGroup(false, [])),
            ToolbeltItemEquippedTrigger trigger => (trigger.Component.IsItemEquipped(item),
                item.Capabilities.TryGet<ToolbeltCapability>(out var capability)
                    ? ArtisanRecipeReader.ReadRequirements(capability.Requirements) : new RecipeRequirementGroup(false, [])),
            _ => (false, new RecipeRequirementGroup(false, []))
        };
        var inventory = completed ? null : ProductionPlanRequestReader.ReadInventory(game);
        var state = EquipmentMastery.ReadState(task.IsComplete, task.TriggerGoalMet, equipped, inventory?.GetItemQuantity(item.Id));
        _lastInputs = _equipmentMastery.Refresh(item.Id, state, requirements, _lastInputs, Random.Shared,
            Acquire, view.Clear, status => view.ShowEquipmentStatus(game, item, status,
                task.TriggerGoal is ToolbeltItemEquippedTrigger), complete);

        IReadOnlyList<object?>? Acquire(List<object?> keys)
        {
            if (objective.Route == EquipmentMastery.Acquisition.Upgrade)
                return RefreshUpgrade(game, task.Task.Id, item, inventory!, requirements, view, keys);
            if (objective.Route is EquipmentMastery.Acquisition.CombatLoot or EquipmentMastery.Acquisition.ThievingLoot
                or EquipmentMastery.Acquisition.MixedLoot)
                return RefreshEquipmentSources(game, task.Task.Id, objective, inventory!, requirements, view, keys);
            var target = new ProductionTarget(item.Id, 1) { SourceRecipeId = objective.ShopOnly ? null : item.Id };
            if (ProductionPlanRequestReader.Read(game, target, model: view.Model, inventory: inventory,
                    requireCurrentPassiveAccess: true) is not { } request)
                return _lastInputs;
            keys.AddRange(ProductionChainCalculator.CaptureInputs(request));
            if (_lastInputs is not null && _lastInputs.SequenceEqual(keys))
                return _lastInputs;
            var estimate = ProductionChainCalculator.Calculate(request).Expected;
            view.Render(game, target, estimate, false, null, item.Icon, false,
                omitTimings: objective.ShopOnly, equipRequirements: requirements, equipmentPlan: true);
            return keys;
        }
    }

    private IReadOnlyDictionary<string, ItemUpgrade> Upgrades(Game game) =>
        _upgradeCatalog ??= ItemUpgradeReader.Read(game);

    private IReadOnlyList<object?>? RefreshUpgrade(Game game, string objectiveId, Item item, ProductionInventory inventory,
        RecipeRequirementGroup? equipRequirements, ProductionPlanView view, List<object?> keys)
    {
        var upgrades = Upgrades(game);
        if (!upgrades.TryGetValue(item.Id, out var upgrade))
            return null;

        _upgradeLootCatalog ??= EquipmentLootReader.Read(game, equipmentOnly: false);
        var chestKey = item.Capabilities.TryGet<ToolbeltCapability>(out _) ? item : null;
        var combatRoutes = new Dictionary<string, EquipmentSourceRoute[]>(StringComparer.Ordinal);
        var target = new ProductionTarget(item.Id, 1) { ItemUpgradeId = upgrade.Id };
        var request = ProductionPlanRequestReader.Read(game, target, model: view.Model,
            inventory: inventory, requireCurrentPassiveAccess: true, upgrades: upgrades.Values.Select(ItemUpgradeReader.Snapshot),
            upgradeRoutes: chestKey is null ? new(ReadCombatOptions, path =>
                _recipeSelection.Get(EquipmentLoot.DependencyKey(objectiveId, path))) : null);
        if (request is null)
            return _lastInputs;

        var inputs = ProductionChainCalculator.CaptureInputs(request).Append(objectiveId).ToArray();
        if (_upgradeEstimate is null || _upgradeInputs?.SequenceEqual(inputs) != true)
        {
            _upgradeEstimate = ProductionChainCalculator.Calculate(request).Expected;
            _upgradeInputs = inputs;
        }

        keys.AddRange(inputs);
        var panels = new Dictionary<string, ProductionPlanView.DependencySources>(StringComparer.Ordinal);
        foreach (var node in MissingItems(_upgradeEstimate))
        {
            if (node.DependencyPath is { } path && node.AcquisitionRoutes is { Count: > 0 } options)
            {
                var routes = options.Select(option => Describe(option, node.Id)).ToArray();
                var selected = Array.FindIndex(routes, route => route.Source.Id == node.SelectedRoute?.Key);
                panels[path] = new(routes, _ => selected, (_, sourceId) =>
                {
                    if (_selection?.Id != objectiveId || _window?.Visible != true)
                        return;
                    _recipeSelection.Remember(EquipmentLoot.DependencyKey(objectiveId, path), sourceId);
                    _upgradeInputs = null;
                    _lastInputs = null;
                    RefreshManually();
                });
            }
            else if (chestKey is not null &&
                upgrade.Costs.Items.Any(cost => cost.Item.Id == node.Id) &&
                node.Gathering is { Identity.SkillId: "MelvorBase:Thieving" } gathering &&
                game.Entities.TryGetObjectById(gathering.Identity.SkillId, out var entity) && entity is ThievingEntity thieving &&
                ThievingReader.Eligible(thieving.Action).FirstOrDefault(recipe => recipe.Id == gathering.ActivityId) is { } recipe)
            {
                var odds = ThievingReader.ReadEquipmentOdds(thieving, recipe, node.Id);
                keys.Add(odds);
                var source = new EquipmentLootReader.Source(recipe.Id, recipe.DisplayName.Text, recipe.Category.DisplayName.Text,
                    EquipmentLoot.Unit.Thieving, null, [], Portrait: recipe.Media ?? recipe.Icon);
                panels[node.Id] = new([new(source, !node.IsLocked, null, null, null, odds)], _ => 0, (_, _) => { });
            }
        }
        if (_lastInputs?.SequenceEqual(keys) != true)
            view.Render(game, target, _upgradeEstimate, false, null, item.Icon, false,
                equipRequirements: equipRequirements, equipmentPlan: true, dependencySources: panels,
                chestKey: chestKey);
        return keys;

        IReadOnlyList<UpgradeRoute> ReadCombatOptions(string id)
        {
            if (!combatRoutes.TryGetValue(id, out var routes))
            {
                if (!_upgradeLootCatalog.TryGetValue(id, out var sources))
                    return [];
                routes = sources.DistinctBy(source => source.Id).Select(source => ReadCombatSource(source, inventory)).ToArray();
                combatRoutes[id] = routes;
            }
            var first = EquipmentLoot.Select(routes.Select(route => new EquipmentLoot.Choice(route.Source.Id, route.Source.Unit,
                route.Source.Probability, route.Unlocked)).ToArray(), null);
            return routes.Select((route, index) => (route, index)).OrderBy(entry => entry.index != first)
                .Select(entry => new UpgradeRoute(UpgradeRouteKind.Combat, entry.route.Source.Id, entry.route.Source.Name,
                    entry.route.Source.Location, !entry.route.Unlocked)).ToArray();
        }

        ProductionPlanView.DependencySource Describe(UpgradeRoute option, string id)
        {
            if (option.Kind == UpgradeRouteKind.Combat)
            {
                var route = combatRoutes[id].First(route => route.Source.Id == option.Id);
                keys.Add((route.Source.Id, route.Unlocked, route.Stock, route.Requirements?.AreMet, route.Opening?.AreMet));
                keys.AddRange(route.Requirements?.GetUnmetConditions() ?? []);
                keys.AddRange(route.Opening?.GetUnmetConditions() ?? []);
                return new(route.Source with { Id = option.Key }, route.Unlocked, route.Stock, route.Requirements, route.Opening);
            }
            var location = option.Location;
            if (location is not null && game.Entities.TryGetObjectById(location, out var skill) && skill is not null)
                location = skill.DisplayName.Text;
            var artwork = game.Data.GetDataRegistryOutput<ArtisanRecipe>()?.TryGetObjectById(option.Id, out var recipe) == true
                ? ProductionPlanView.GetRecipeIcon(recipe) : null;
            if (artwork is null && game.Data.GetDataRegistryOutput<Item>()?.TryGetObjectById(id, out var material) == true)
                artwork = material.Icon;
            return new(new(option.Key, option.Name, location ?? (option.Kind == UpgradeRouteKind.Shop ? "Shop" : ""),
                EquipmentLoot.Unit.Craft, null, [], Portrait: artwork), !option.Locked, null, null, null);
        }

        static IEnumerable<ProductionChainNode> MissingItems(ProductionChainNode parent)
        {
            foreach (var child in parent.Ingredients ?? [])
            {
                if (child.Kind == ProductionMaterialKind.Item && child.ShortageQuantity > 0 && child.Lockpicks is null)
                    yield return child;
                foreach (var missing in MissingItems(child))
                    yield return missing;
            }
        }
    }

    private IReadOnlyList<EquipmentLootReader.Source> LootSources(Game game, string itemId)
    {
        _equipmentLootCatalog ??= EquipmentLootReader.Read(game);
        return _equipmentLootCatalog.TryGetValue(itemId, out var sources) ? sources : [];
    }

    private sealed record EquipmentSourceRoute(EquipmentLootReader.Source Source, RecipeRequirementGroup? Requirements,
        bool Unlocked, long? Stock = null, RecipeRequirementGroup? Opening = null, ArtisanRecipe? Craft = null,
        ThievingEntity? Thieving = null, ThievingRecipe? ThievingRecipe = null);

    private IReadOnlyList<object?>? RefreshEquipmentSources(Game game, string objectiveId, EquipmentObjective objective,
        ProductionInventory inventory, RecipeRequirementGroup? equipRequirements, ProductionPlanView view, List<object?> keys)
    {
        var item = objective.Item;
        var routes = ReadEquipmentSources(game, objective, inventory).ToArray();
        _equipmentLootChoices = routes.Select(route => route.Source.Id).ToArray();
        var retained = _recipeSelection.Restore(objectiveId, _equipmentLootChoices, -1);
        var selected = EquipmentLoot.Select(routes.Select(route => new EquipmentLoot.Choice(route.Source.Id,
            route.Source.Unit, route.Source.Probability, route.Unlocked)).ToArray(),
            retained >= 0 ? _equipmentLootChoices[retained] : _equipmentLootSelection);
        if (selected < 0)
        {
            view.Clear();
            view.ShowEquipmentSourceUnavailable();
            return null;
        }

        foreach (var route in routes)
        {
            keys.Add(route.Source.Id);
            keys.Add(route.Unlocked);
        }
        var chosen = routes[selected];
        _equipmentLootSelection = chosen.Source.Id;
        keys.Add(_equipmentLootSelection);
        keys.Add(chosen.Stock);
        keys.Add(chosen.Requirements?.AreMet);
        keys.AddRange(chosen.Requirements?.GetUnmetConditions() ?? []);
        keys.Add(chosen.Opening?.AreMet);
        keys.AddRange(chosen.Opening?.GetUnmetConditions() ?? []);

        var odds = chosen.Thieving is { } skill && chosen.ThievingRecipe is { } recipe
            ? ThievingReader.ReadEquipmentOdds(skill, recipe, item.Id) : null;
        keys.Add(odds);
        ProductionPlanRequest? request = null;
        if (chosen.Craft is { } craft)
        {
            request = ProductionPlanRequestReader.Read(game, new(item.Id, 1) { SourceRecipeId = craft.Id },
                selectedRecipe: craft, model: view.Model, inventory: inventory, requireCurrentPassiveAccess: true);
            if (request is not null)
                keys.AddRange(ProductionChainCalculator.CaptureInputs(request));
        }
        if (_lastInputs is not null && _lastInputs.SequenceEqual(keys))
            return _lastInputs;

        var presentation = EquipmentLoot.Presentation(routes.Length);
        EquipmentLoot.RenderAcquisition(chosen.Source.Unit, view.Clear,
            () =>
            {
                if (request is null)
                    view.ShowEquipmentSourceUnavailable();
                else
                    view.Render(game, request.Target, ProductionChainCalculator.Calculate(request).Expected, false, null, item.Icon,
                        false, equipRequirements: equipRequirements, equipmentPlan: true);
            },
            () => view.ShowEquipmentLoot(game, item, chosen.Source, chosen.Stock, chosen.Requirements, chosen.Opening,
                equipRequirements, presentation, chosen.Unlocked, odds));

        if (presentation == EquipmentLoot.SourceControl.Dropdown)
            view.SetLootSourceOptions(routes.Select(route =>
                ($"{route.Source.Name} · {route.Source.Location}{(route.Unlocked ? "" : " (Locked)")}", route.Source.Artwork)).ToArray(),
                selected);
        return keys;
    }

    private IEnumerable<EquipmentSourceRoute> ReadEquipmentSources(Game game, EquipmentObjective objective, ProductionInventory inventory)
    {
        var item = objective.Item;
        if (objective.Route == EquipmentMastery.Acquisition.MixedLoot &&
            game.Data.GetDataRegistryOutput<ArtisanRecipe>()?.TryGetObjectById(item.Id, out var craft) == true &&
            craft.Products.Any(product => product.Item.Id == item.Id && product.Chance > 0) &&
            !ArtisanRecipeReader.HasQuestRequirements(craft))
        {
            var requirements = ArtisanRecipeReader.ReadRequirements(ArtisanRecipeReader.RequirementGroups(craft, display: false)
                .Concat(ArtisanRecipeReader.RequirementGroups(craft, display: true)).ToArray());
            yield return new(new($"craft:{craft.Id}", $"Craft {item.DisplayName.GetPluralText(1)}", "Crafting",
                EquipmentLoot.Unit.Craft, null, [], Portrait: ProductionPlanView.GetRecipeIcon(craft)),
                requirements, requirements?.AreMet != false, Craft: craft);
        }

        if (objective.Route is EquipmentMastery.Acquisition.MixedLoot or EquipmentMastery.Acquisition.ThievingLoot)
        {
            foreach (var skill in game.Entities.GetAllObjects().OfType<ThievingEntity>())
            foreach (var recipe in ThievingReader.Eligible(skill.Action).Where(recipe => ThievingReader.IsEquipmentItemSource(skill.Action, recipe, item.Id)))
            {
                var requirements = ThievingReader.ReadSourceRequirements(recipe);
                yield return new(new($"thieving:{recipe.Id}", recipe.DisplayName.Text, recipe.Category.DisplayName.Text,
                    EquipmentLoot.Unit.Thieving, null, [], Portrait: recipe.Media ?? recipe.Icon),
                    requirements, requirements?.AreMet != false, Thieving: skill, ThievingRecipe: recipe);
            }
        }

        if (objective.Route == EquipmentMastery.Acquisition.ThievingLoot)
            yield break;
        foreach (var source in LootSources(game, item.Id))
            yield return ReadCombatSource(source, inventory);
    }

    private static EquipmentSourceRoute ReadCombatSource(EquipmentLootReader.Source source, ProductionInventory inventory)
    {
        var stock = source.Chest is { } chest ? inventory.GetItemQuantity(chest.Id) : null;
        var requirements = ArtisanRecipeReader.ReadRequirements(source.Requirements);
        var opening = ArtisanRecipeReader.ReadRequirements(source.OpeningRequirements);
        return new(source, requirements, EquipmentLoot.IsUnlocked(requirements?.AreMet != false,
            opening?.AreMet != false, source.Chest is not null, stock), stock, opening);
    }

    private Objective? ReadObjective(ActiveMasteryGuildTask task)
    {
        if (ReadEquipmentObjective(task) is { } equipment)
            return new Objective($"Equip {equipment.Item.DisplayName.GetPluralText(1)}", Equipment: equipment);

        var valueRecipes = FindValueRecipes(task).ToArray();
        if (valueRecipes.Length > 0)
        {
            var cookingGold = task.Task.Goal is GainItemValueGoal { Component: CookingActionComponent };
            var smithingGold = task.Task.Goal is GainItemValueGoal { Component.Entity: SmithingEntity };
            var stepArtisanGold = task.Task.Goal is GainItemValueGoal { Component.Entity: CraftingEntity or FletchingEntity or RunecraftingEntity or BeastcraftingEntity or HerbloreEntity };
            return new Objective("Create products worth GP", Recipes: valueRecipes,
                ShowRecipeChoice: cookingGold || smithingGold || stepArtisanGold || valueRecipes.Length > 1,
                CookingGold: cookingGold, SmithingGold: smithingGold, StepArtisanRanking: stepArtisanGold);
        }

        var recipes = FindCookingRecipes(task).ToArray();
        if (recipes.Length > 0 && task.Task.Goal is CookRecipeGoal goal)
        {
            var eligibility = CookingEligibility(goal);
            var name = eligibility.IsCategoryWide
                ? ProductionPlanLabels.CategoryTitle(goal.Category?.DisplayName.Text, goal.Subcategory?.DisplayName.Text, "Food")
                : ProductTitle(recipes[0]);
            return new Objective($"Cook {name}", Recipes: recipes, ShowRecipeChoice: eligibility.IsCategoryWide);
        }

        var artisanRecipes = FindArtisanGoalRecipes(task).ToArray();
        if (artisanRecipes.Length > 0 && task.Task.Goal is GainItemGoal { Item: { } item, Component.Entity: { } skill })
        {
            return new Objective($"Gain {item.DisplayName.GetPluralText(2)} from {skill.DisplayName.Text}", ItemId: item.Id,
                Recipes: artisanRecipes, ShowRecipeChoice: artisanRecipes.Length > 1,
                StepArtisanRanking: skill is RunecraftingEntity && artisanRecipes.Length > 1);
        }
        if (artisanRecipes.Length > 0 && task.Task.Goal is CompleteStepGoal stepGoal)
        {
            var rankRecipes = stepGoal is { Component.Entity: BeastcraftingEntity, Recipe: null, Subcategory: not null };
            var name = stepGoal.Recipe?.DisplayName.Text ?? ProductionPlanLabels.CategoryTitle(stepGoal.Category?.DisplayName.Text,
                stepGoal.Subcategory?.DisplayName.Text, stepGoal.Component.Entity.DisplayName.Text);
            return new Objective($"Complete {name} Steps", Recipes: artisanRecipes,
                ShowRecipeChoice: rankRecipes || stepGoal.Recipe is null && artisanRecipes.Length > 1, StepArtisanRanking: rankRecipes);
        }
        if (artisanRecipes.Length > 0 && task.Task.Goal is CreateRecipeGoal createGoal)
        {
            var name = createGoal.Recipe is { } recipe ? ProductTitle(recipe) :
                ProductionPlanLabels.CategoryTitle(createGoal.Category?.DisplayName.Text, createGoal.Subcategory?.DisplayName.Text,
                    createGoal.Component.Entity.DisplayName.Text);
            return new Objective(ProductionPlanLabels.CreateTitle(name, createGoal.UseOutputQuantity), Recipes: artisanRecipes,
                ShowRecipeChoice: createGoal.Recipe is null && artisanRecipes.Length > 1,
                SmithingCompletion: createGoal.Component.Entity is SmithingEntity && artisanRecipes.Length > 1,
                StepArtisanRanking: createGoal.Component.Entity is (CraftingEntity or RunecraftingEntity) && artisanRecipes.Length > 1);
        }
        if (artisanRecipes.Length > 0 && task.Task.Goal is CreateRecipeGoalCategoryGoal taggedGoal)
        {
            return new Objective($"Create {taggedGoal.GoalCategory.DisplayName.Text}", Recipes: artisanRecipes,
                ShowRecipeChoice: artisanRecipes.Length > 1, StepArtisanRanking: artisanRecipes.Length > 1);
        }

        var brewingRecipes = FindHerbloreRecipes(task).ToArray();
        if (brewingRecipes.Length > 0)
        {
            var title = task.Task.Goal switch
            {
                BrewPotionCategoryGoal category => ProductionPlanLabels.BrewTitle(category.Category.DisplayName.Text, category.Potency?.Tier),
                BrewPotionGroupGoal group => ProductionPlanLabels.BrewTitle(group.PotionGroup.DisplayName.Text, group.Potency?.Tier, potionGroup: true),
                _ => "Brew potions"
            };
            var ranked = task.Task.Goal is BrewPotionCategoryGoal
                { Category.Id: "MelvorBase:NonCombatPotions" or "MelvorBase:CombatPotions" or
                    "MelvorBase:SuperNonCombatPotions" or "MelvorBase:SuperCombatPotions" };
            return new Objective(title, Recipes: brewingRecipes, ShowRecipeChoice: ranked || brewingRecipes.Length > 1,
                StepArtisanRanking: ranked);
        }

        var firemakingRecipes = FindFiremakingRecipes(task).ToArray();
        if (firemakingRecipes.Length > 0)
        {
            if (task.Task.Goal is BurnRecipeGoal)
            {
                var log = firemakingRecipes[0].Ingredients.Items.Single().Item;
                return new Objective($"Burn {log.DisplayName.GetPluralText(2)}", ItemId: log.Id, Recipes: firemakingRecipes);
            }
            if (task.ConditionGoal is ItemStatisticCondition { Item: { } targetItem, Statistic.Component.Entity: { } firemaking })
                return new Objective($"Gain {targetItem.DisplayName.GetPluralText(2)} from {firemaking.DisplayName.Text}",
                    ItemId: targetItem.Id, Recipes: firemakingRecipes, ShowRecipeChoice: firemakingRecipes.Length > 1);
        }

        if (FindArtisanItemObjective(task) is not { } match)
            return null;
        var action = match.Skill switch { FletchingEntity fletching => fletching.Action, RunecraftingEntity rune => rune.Action, _ => null };
        var outputRecipes = action is not null && match.RecipeId is null
            ? FindEligibleRecipes(action.Config.Recipes, default, match.Item.Id).ToArray() : [];
        return new Objective($"Gain {match.Item.DisplayName.GetPluralText(2)} from {match.Skill.DisplayName.Text}",
            ItemId: match.Item.Id, ItemGainedRecipeId: match.RecipeId,
            Recipes: outputRecipes.Length > 1 ? outputRecipes : null,
            ShowRecipeChoice: outputRecipes.Length > 1, StepArtisanRanking: outputRecipes.Length > 1);
    }

    private static string ProductTitle(ArtisanRecipe recipe) =>
        recipe.Products.Take(2).ToArray() is [var product] ? product.Item.DisplayName.GetPluralText(2) : recipe.DisplayName.Text;

    private static IEnumerable<FiremakingRecipe> FindFiremakingRecipes(ActiveMasteryGuildTask task)
    {
        if (task.Task is not { TriggerGoal: null } definition)
            return [];

        (FiremakingActionComponent? Action, string? ExactRecipe, string? TargetItem) route =
            (definition.Goal, task.ActiveGoal, task.ConditionGoal) switch
            {
                (BurnRecipeGoal { Recipe: { } recipe } burn, { }, null)
                    when definition.ConditionGoal is null && burn.Conditions?.Conditions.Count is null or 0 =>
                    (burn.Component, recipe.Id, null),
                (null, null, ItemStatisticCondition { Item: { } item, Statistic: ItemGainedStatistic
                    { Component: FiremakingActionComponent source } } condition)
                    when double.IsFinite(condition.Value) && condition.Value >= 0 => (source, null, item.Id),
                _ => default
            };
        if (route.Action is not { Entity: FiremakingEntity skill } action || !ReferenceEquals(skill.Action, action) ||
            !skill.MasteryGuild.ActiveTasks.TryGetValue(definition, out var active) || !ReferenceEquals(active, task))
            return [];

        return FiremakingRecipeReader.OrdinaryRecipes(action).Where(recipe => route.ExactRecipe is { } id
            ? recipe.Id == id : recipe.Products.Any(product => product.Item.Id == route.TargetItem && product.Quantity > 0 && product.Chance > 0));
    }

    private static IEnumerable<HerbloreRecipe> FindHerbloreRecipes(ActiveMasteryGuildTask task)
    {
        if (task.Task is not { Goal: { } goal, ConditionGoal: null, TriggerGoal: null } definition ||
            goal.Conditions?.Conditions.Count > 0)
            return [];

        (HerbloreActionComponent? Action, RecipeEligibility Eligibility) route = (goal, task.ActiveGoal) switch
        {
            (BrewPotionCategoryGoal { Category: { } category } brew, ActiveBrewPotionCategoryGoal) =>
                (brew.Component, new(null, category.Id, null, PotencyId: brew.Potency?.Id)),
            (BrewPotionGroupGoal { PotionGroup: { } group } brew, ActiveBrewPotionGroupGoal) =>
                (brew.Component, new(null, null, null, group.Id, brew.Potency?.Id)),
            _ => default
        };
        if (route.Action is not { Entity: HerbloreEntity skill } source ||
            !ReferenceEquals(source, skill.Action) ||
            !skill.MasteryGuild.ActiveTasks.TryGetValue(definition, out var active) || !ReferenceEquals(active, task))
            return [];

        return source.Config.Recipes.Where(recipe =>
            !ArtisanRecipeReader.HasQuestRequirements(recipe) &&
            route.Eligibility.Matches(recipe.Id, recipe.Category?.Id, recipe.Subcategory?.Id,
                recipe.PotionGroup?.Id, recipe.Potency?.Id) &&
            recipe.Products.FirstOrDefault() is { Quantity: > 0, Chance: > 0 });
    }

    private static IEnumerable<CookingRecipe> FindCookingRecipes(ActiveMasteryGuildTask task)
    {
        if (task.Task is not { Goal: CookRecipeGoal goal, ConditionGoal: null, TriggerGoal: null } definition ||
            task.ActiveGoal is not ActiveCookRecipeGoal ||
            goal.Conditions?.Conditions.Count > 0 ||
            goal.Component is not { Entity: CookingEntity skill } action ||
            !ReferenceEquals(action, skill.Action) ||
            !skill.MasteryGuild.ActiveTasks.TryGetValue(definition, out var active) || !ReferenceEquals(active, task))
            return [];

        var eligibility = CookingEligibility(goal);
        return eligibility.RecipeId is not null || eligibility.IsCategoryWide
            ? FindEligibleRecipes(skill.Config.Recipes, eligibility, itemId: null)
            : [];
    }

    private static IEnumerable<ICategorizedRecipe<RecipeCategory>> FindValueRecipes(ActiveMasteryGuildTask task)
    {
        if (task.Task is not { Goal: GainItemValueGoal goal, ConditionGoal: null, TriggerGoal: null } definition ||
            task.ActiveGoal is null || goal.Currency?.Id != "MelvorBase:GoldPieces" || goal.Conditions?.Conditions.Count > 0 ||
            goal.Component?.Entity is not IMasteryGuildEntity guild ||
            !guild.MasteryGuild.ActiveTasks.TryGetValue(definition, out var active) || !ReferenceEquals(active, task))
            return [];

        if (guild is CookingEntity cooking && ReferenceEquals(goal.Component, cooking.Action))
            return cooking.Config.Recipes.Where(recipe => Eligible(recipe, recipe.Products,
                cooking.Action.ActiveRecipes.TryGetValue(recipe, out var wrapper)
                    ? wrapper.Stats?.Products?.Values.Select(node => node.Value) : null));
        if (guild is HerbloreEntity herblore && ReferenceEquals(goal.Component, herblore.Action))
            return herblore.Action.Config.Recipes.Where(recipe => Eligible(recipe, recipe.Products,
                herblore.Action.ActiveRecipes.TryGetValue(recipe, out var wrapper)
                    ? wrapper.Stats?.Products?.Values.Select(node => node.Value) : null));

        var action = guild switch
        {
            CraftingEntity skill => skill.Action,
            FletchingEntity skill => skill.Action,
            RunecraftingEntity skill => skill.Action,
            SmithingEntity skill => skill.Action,
            BeastcraftingEntity skill => skill.Action,
            _ => null
        };
        return action is not null && ReferenceEquals(action, goal.Component)
            ? action.Config.Recipes.Where(recipe => Eligible(recipe, recipe.Products,
                action.ActiveRecipes.TryGetValue(recipe, out var wrapper)
                    ? wrapper.Stats?.Products?.Values.Select(node => node.Value) : null))
            : [];

        bool Eligible(ICategorizedRecipe<RecipeCategory> recipe, IEnumerable<ItemQuantityChance> products,
            IEnumerable<ItemQuantityChance>? effective)
        {
            if (products.Take(2).ToArray() is not [var product] || product.Quantity <= 0 || product.Chance <= 0 ||
                goal.Item is { } item && item.Id != product.Item.Id ||
                product.Item.SellsFor is not { Quantity: > 0 } value || value.Currency.Id != goal.Currency.Id ||
                ArtisanRecipeReader.RequirementGroups(recipe, display: false)
                    .Concat(ArtisanRecipeReader.RequirementGroups(recipe, display: true))
                    .Any(group => group.Conditions.Any(condition => condition is QuestActiveStepCondition or QuestActiveTaskGoalCondition)))
                return false;
            return effective is null ? IsLocked(recipe) :
                effective.Take(2).ToArray() is [var output] && output.Item.Id == product.Item.Id &&
                output.Quantity > 0 && output.Chance > 0;
        }
    }

    private static IEnumerable<ArtisanRecipe> FindArtisanGoalRecipes(ActiveMasteryGuildTask task)
    {
        if (task.Task is not { Goal: { } goal, ConditionGoal: null, TriggerGoal: null } definition ||
            goal.Conditions?.Conditions.Count > 0 ||
            task.ActiveGoal is not { } activeGoal)
            return [];

        (ArtisanActionComponent? Action, RecipeEligibility Eligibility, string? ItemId) route = (goal, activeGoal) switch
        {
            (GainItemGoal { Item: { } item, Component: ArtisanActionComponent action }, ActiveGainItemGoal) =>
                (action, default, item.Id),
            (CompleteStepGoal stepGoal, ActiveCompleteStepGoal) =>
                (stepGoal.Component, new(stepGoal.Recipe?.Id, stepGoal.Category?.Id, stepGoal.Subcategory?.Id), null),
            (CreateRecipeGoal createGoal, ActiveCreateRecipeGoal) =>
                (createGoal.Component, new(createGoal.Recipe?.Id, createGoal.Category?.Id, createGoal.Subcategory?.Id), null),
            (CreateRecipeGoalCategoryGoal { GoalCategory: { } tag } tagged, ActiveCreateRecipeGoalCategoryGoal) =>
                (tagged.Component, new(null, null, null, GoalCategoryId: tag.Id), null),
            _ => default
        };
        if (route.Action is not { Entity: IMasteryGuildEntity guild } source ||
            !guild.MasteryGuild.ActiveTasks.TryGetValue(definition, out var active) || !ReferenceEquals(active, task))
            return [];

        var skillAction = (goal, source.Entity) switch
        {
            (CreateRecipeGoal, CraftingEntity skill) => skill.Action,
            (CreateRecipeGoal or GainItemGoal, RunecraftingEntity skill) => skill.Action,
            (CreateRecipeGoalCategoryGoal, RunecraftingEntity skill) => skill.Action,
            (CreateRecipeGoal, SmithingEntity skill) => skill.Action,
            (GainItemGoal or CompleteStepGoal, BeastcraftingEntity skill) => skill.Action,
            _ => null
        };
        if (!ReferenceEquals(source, skillAction))
            return [];

        var recipes = FindEligibleRecipes(source.Config.Recipes, route.Eligibility, route.ItemId);
        // Keep equipment tags scoped to actual equipment recipes. All tags credit native product quantity.
        return goal is CreateRecipeGoalCategoryGoal && route.Eligibility.GoalCategoryId != RuneGoalCategoryId
            ? recipes.Where(recipe => recipe.Products.First().Item.Capabilities.TryGet<EquipmentCapability>(out _))
            : recipes;
    }

    private static IEnumerable<TRecipe> FindEligibleRecipes<TRecipe>(IEnumerable<TRecipe> recipes,
        RecipeEligibility eligibility, string? itemId) where TRecipe : ArtisanRecipe =>
        recipes.Where(recipe => !ArtisanRecipeReader.HasQuestRequirements(recipe) &&
            eligibility.Matches(recipe.Id, recipe.Category?.Id, recipe.Subcategory?.Id,
                goalCategoryIds: eligibility.GoalCategoryId is null ? null : recipe.GoalCategories.Select(tag => tag.Id)) &&
            (itemId is null ? recipe.Products.FirstOrDefault() is { Quantity: > 0, Chance: > 0 }
                : recipe.Products.Any(product => product.Item.Id == itemId && product.Quantity > 0 && product.Chance > 0)));

    private static RecipeEligibility CookingEligibility(CookRecipeGoal goal) =>
        new(goal.Recipe?.Id, goal.Category?.Id, goal.Subcategory?.Id);

    private static IEnumerable<ConditionGroup> UnmetRequirements(ICategorizedRecipe<RecipeCategory> recipe) =>
        ArtisanRecipeReader.RequirementGroups(recipe, display: false)
            .Concat(ArtisanRecipeReader.RequirementGroups(recipe, display: true)).Where(group => !group.AreMet);

    private static bool IsLocked(ICategorizedRecipe<RecipeCategory> recipe) => UnmetRequirements(recipe).Any();

    private static (Item Item, GameEntity Skill, string? RecipeId)? FindArtisanItemObjective(
        ActiveMasteryGuildTask task)
    {
        if (task.Task is not { Goal: null, TriggerGoal: null } definition ||
            task.ConditionGoal is not ItemStatisticCondition { Item: { } item, Statistic: ItemGainedStatistic statistic } condition ||
            !double.IsFinite(condition.Value) || condition.Value < 0 ||
            statistic.Component is not ArtisanActionComponent { Entity: { } skill } action ||
            skill is not IMasteryGuildEntity guild ||
            !guild.MasteryGuild.ActiveTasks.TryGetValue(definition, out var active) || !ReferenceEquals(active, task))
            return null;

        var skillAction = skill switch
        {
            FletchingEntity fletching => fletching.Action,
            CraftingEntity crafting => crafting.Action,
            RunecraftingEntity runecrafting => runecrafting.Action,
            BeastcraftingEntity beastcrafting when statistic.Id == "MelvorBase:BeastcraftingItemGained" => beastcrafting.Action,
            _ => null
        };
        if (!ReferenceEquals(action, skillAction))
            return null;

        // Configured definitions also cover locked recipes. The plan still requires existing effective stats.
        var matches = FindEligibleRecipes(action.Config.Recipes, default, item.Id).Take(2).ToArray();
        if (matches.Length == 0)
            return null;
        // Leave the recipe unpinned when multiple configured routes can award this item.
        return (item, skill, matches.Length == 1 ? matches[0].Id : null);
    }

    private static IEnumerable<ProductionTarget> SmithingGpVariants(ActiveMasteryGuildTask task,
        ICategorizedRecipe<RecipeCategory>? selected, ProductionTarget target, bool? useAnvil)
    {
        var anvil = SmithingAnvilCredit(task, selected);
        if (useAnvil != true || anvil is null)
            yield return target;
        if (useAnvil != false && anvil is not null)
            yield return target with { SacrificialAnvil = anvil };
    }

    private static SacrificialAnvilValue? SmithingAnvilCredit(ActiveMasteryGuildTask task,
        ICategorizedRecipe<RecipeCategory>? selected)
    {
        if (task.Task.Goal is not GainItemValueGoal { Component.Entity: SmithingEntity smithing } ||
            task.ActiveGoal is not { } progress || selected is not ArtisanRecipe recipe ||
            GetSmithingAnvil(smithing) is not { } mode || !AnvilAllows(mode, recipe) ||
            recipe.Products.FirstOrDefault()?.Item.SellsFor is not { Quantity: > 0 } price)
            return null;
        var remaining = progress.MaxProgress - progress.CurrentProgress;
        return remaining is >= 0 and < (double)decimal.MaxValue ? new((decimal)remaining, price.Quantity) : null;
    }
    private static ProductionTarget? ReadTarget(ActiveMasteryGuildTask task, Objective objective,
        ICategorizedRecipe<RecipeCategory>? selectedRecipe)
    {
        var itemId = objective.ItemId ?? (selectedRecipe switch
        {
            ArtisanRecipe artisan => artisan.Products.FirstOrDefault()?.Item.Id,
            HerbloreRecipe herblore => herblore.Products.FirstOrDefault()?.Item.Id,
            _ => null
        });
        if (itemId is null)
            return null;

        if (task.Task.Goal is GainItemValueGoal valueGoal && task.ActiveGoal is { } valueProgress &&
            selectedRecipe is not null && valueGoal.Component?.Entity?.Id is { } valueSkill)
        {
            var valueItem = selectedRecipe switch
            {
                ArtisanRecipe artisan => artisan.Products.FirstOrDefault()?.Item,
                HerbloreRecipe herblore => herblore.Products.FirstOrDefault()?.Item,
                _ => null
            };
            return valueItem?.SellsFor is { Quantity: > 0 } price && price.Currency.Id == valueGoal.Currency.Id
                ? ProductionTarget.FromItemValue(itemId, valueProgress.CurrentProgress, valueProgress.MaxProgress,
                    price.Quantity, valueSkill, selectedRecipe.Id)
                : null;
        }

        // The native active burn type is internal. The typed definition identifies its progress unit.
        if (task.Task.Goal is BurnRecipeGoal { Component.Entity.Id: { } firemakingId } &&
            selectedRecipe is FiremakingRecipe fire && task.ActiveGoal is { } burn)
            return RemainingTarget(itemId, burn.CurrentProgress, burn.MaxProgress, firemakingId, fire.Id, ProductionTargetUnit.CompletedCrafts);
        if (selectedRecipe is not null && task.ActiveGoal is { } activeGoal)
        {
            var (countedSkillId, unit) = activeGoal switch
            {
                ActiveCookRecipeGoal cooking => (cooking.Component?.Entity?.Id, ProductionTargetUnit.Items),
                ActiveGainItemGoal items => (items.Component?.Entity?.Id, ProductionTargetUnit.Items),
                ActiveCompleteStepGoal steps => (steps.Component?.Entity?.Id, ProductionTargetUnit.CreditedSteps),
                ActiveCreateRecipeGoal creation => (creation.Component?.Entity?.Id,
                    creation.Goal.UseOutputQuantity ? ProductionTargetUnit.Items : ProductionTargetUnit.CompletedCrafts),
                ActiveCreateRecipeGoalCategoryGoal tagged => (tagged.Component?.Entity?.Id,
                    selectedRecipe is ArtisanRecipe { Products.Count: > 1 } ? ProductionTargetUnit.AggregateProductItems :
                        ProductionTargetUnit.SingleProductItems),
                ActiveBrewPotionCategoryGoal brew => (brew.Component?.Entity?.Id, ProductionTargetUnit.Items),
                ActiveBrewPotionGroupGoal brew => (brew.Component?.Entity?.Id, ProductionTargetUnit.Items),
                _ => (null, ProductionTargetUnit.Items)
            };
            return countedSkillId is not null
                ? RemainingTarget(itemId, activeGoal.CurrentProgress, activeGoal.MaxProgress, countedSkillId, selectedRecipe.Id, unit)
                : null;
        }

        if (task.ConditionGoal is not ItemStatisticCondition condition || condition.Item is not { } item ||
            item.Id != itemId || condition.Statistic is not ItemGainedStatistic statistic ||
            statistic.Component?.Entity?.Id is not { } sourceSkillId)
            return null;

        return RemainingTarget(item.Id, statistic.GetValue(item), condition.Value, sourceSkillId,
            selectedRecipe?.Id ?? objective.ItemGainedRecipeId);
    }

    private static (double? Current, double? Required) ReadObjectiveProgress(ActiveMasteryGuildTask task)
    {
        if (task.ConditionGoal is LevelCondition { Component: ExperienceComponent thieving } &&
            ReadThievingLevelObjective(task)?.ThievingLevel is { } thievingTarget)
            return (thieving.Level, thievingTarget);
        if (task.ConditionGoal is LevelCondition { Component: ExperienceComponent astrology } &&
            ReadAstrologyLevelObjective(task)?.AstrologyLevel is { } astrologyTarget)
            return (astrology.Level, astrologyTarget);
        if (task.ConditionGoal is LevelCondition { Component.Entity: HuntingEntity hunting } huntingLevel &&
            ReferenceEquals(huntingLevel.Component, hunting.Experience))
            return (hunting.Experience.Level, huntingLevel.Level);
        if (ReadHuntingDiscovery(task) is { } discovery)
            return (discovery.Current, discovery.Required);
        if (task.ConditionGoal is LevelCondition { Component.Entity: MiningEntity mining } miningLevel &&
            ReferenceEquals(mining.Experience, miningLevel.Component))
            return (mining.Experience.Level, miningLevel.Level);
        if (task.ConditionGoal is LevelCondition { Component.Entity: FiremakingEntity firemaking } firemakingLevel &&
            ReferenceEquals(firemaking.Experience, firemakingLevel.Component))
            return (firemaking.Experience.Level, firemakingLevel.Level);
        if (task.ActiveGoal is { } goal)
            return (goal.CurrentProgress, goal.MaxProgress);
        if (task.ConditionGoal is ItemStatisticCondition { Item: { } item, Statistic: ItemGainedStatistic statistic } condition)
            return (statistic.GetValue(item), condition.Value);
        if (task.ConditionGoal is AgilityCourseStatisticCondition { Course: { } course, Statistic: AgilityCourseCompletedStatistic completions } agility)
            return (completions.GetValue(course), agility.Value);
        if (task.ConditionGoal is AgilityTechniqueLevelCondition { Technique: { } technique } conditionLevel)
            return (conditionLevel.Component?.ActiveTechniques.GetValueOrDefault(technique)?.Experience?.Level, conditionLevel.Level);
        if (task.ConditionGoal is LevelCondition { Component.Entity: AgilityEntity skill } agilityLevel &&
            ReferenceEquals(skill.Experience, agilityLevel.Component))
            return (skill.Experience.Level, agilityLevel.Level);
        if (task.ConditionGoal is LevelCondition { Component.Entity: WoodcuttingEntity woodcutting } woodcuttingLevel &&
            ReferenceEquals(woodcutting.Experience, woodcuttingLevel.Component))
            return (woodcutting.Experience.Level, woodcuttingLevel.Level);
        return (null, null);
    }

    private static ProductionTarget? RemainingTarget(string itemId, double? current, double? required, string sourceSkillId,
        string? sourceRecipeId = null, ProductionTargetUnit unit = ProductionTargetUnit.Items)
    {
        return MasteryCompletion.RemainingQuantity(current, required) is { } remaining
            ? new ProductionTarget(itemId, remaining)
            {
                SourceSkillId = sourceSkillId, SourceRecipeId = sourceRecipeId, Unit = unit
            }
            : null;
    }

    private void ReportErrorOnce(string key, string operation, Exception error) =>
        ReportOnce(key, $"[ERROR] Mastery Plan {operation} failed ({error.GetType().Name}): {OneLine(error.Message)}");

    private void ReportOnce(string key, string message)
    {
        if (_reportedIssues.Add(key))
            context.Log(message);
    }

    private static string OneLine(string value) => value.Replace('\r', ' ').Replace('\n', ' ');
}
