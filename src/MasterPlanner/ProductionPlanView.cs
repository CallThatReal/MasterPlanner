// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.ArtisanAction;
using GamesByMalcs.Melvor2.Components.CategorizedCraftingAction;
using GamesByMalcs.Melvor2.Data.Currencies;
using GamesByMalcs.Melvor2.Data.Items;
using GamesByMalcs.Melvor2.Data.Recipes;
using GamesByMalcs.Melvor2.Entities.Firemaking;
using GamesByMalcs.Melvor2.Entities.Bank;
using GamesByMalcs.Melvor2.Entities.Herblore;
using GamesByMalcs.Melvor2.Entities.Hunting;
using Godot;
using MasterPlanner.Core;
using MasterPlanner.GameIntegration;

namespace MasterPlanner;

/// <summary>Shared presentation for a production target, its inventory and its calculated dependency tree.</summary>
internal sealed partial class ProductionPlanView
{
    private bool _recommendedRouteExpanded;
    private readonly HashSet<string> _expandedMaterialBranches = new(StringComparer.Ordinal);
    private readonly List<Action> _ownedMaterialUpdates = [];
    internal void RefreshOwnedMaterials()
    {
        foreach (var update in _ownedMaterialUpdates)
            update();
    }
    private const float TimingRowWidth = 380;
    private const int RowGap = 6;
    private const int DependencyIndent = 12;
    private const int MaximumIndentedDepth = 5;
    private const float MaterialIconSize = 24;
    private const int RecipeIconWidth = 20;
    private static readonly Color ConnectorColor = new(0.63f, 0.50f, 0.36f, 0.58f);
    private static readonly Color Sufficient = new(0.63f, 0.84f, 0.62f);
    private static readonly Color Insufficient = new(1f, 0.61f, 0.56f);
    private readonly Texture2D? _stockSufficientIcon = LoadAvailabilityIcon("res://Assets/CheckMark.png");
    private readonly Texture2D? _stockShortIcon = LoadAvailabilityIcon("res://Assets/cross.png");
    private readonly Font? _boldFont;
    private readonly OptionButton _recipeSelector = new()
    {
        Visible = false, FitToLongestItem = false,
        TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, TooltipText = "Select a recipe"
    };
    private readonly OptionButton _trapSelector = new()
    {
        Visible = false, FitToLongestItem = false,
        TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, TooltipText = "Select a trap"
    };
    private readonly OptionButton _fishingBaitSelector = new()
    {
        Visible = false, FitToLongestItem = false,
        TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, TooltipText = "Select Fishing bait"
    };
    private readonly CheckBox _huntingBait = new()
    {
        Visible = false,
        SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin
    };
    private readonly VBoxContainer _calculationOptions = new() { Visible = false };
    private readonly OptionButton _calculationModel = new() { FitToLongestItem = false };
    private readonly CheckBox _useBankedMaterials = new() { Text = "Use banked materials", ButtonPressed = true, Visible = false };
    private Control? _bankedLevelSection;
    private readonly CheckBox _sacrificialAnvil = new() { Text = "Use Sacrificial Anvil", Visible = false };
    private readonly CheckBox _guaranteedAgility = new()
    {
        Text = "100% success only", Visible = false, SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin
    };
    private readonly CheckBox _includeArenas = new()
    {
        Text = "Include Arenas", Visible = false, SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin
    };
    private readonly VBoxContainer _breakdown = new();
    private readonly VBoxContainer _survivalFooter = new() { Visible = false };
    private readonly Dictionary<VBoxContainer, string> _damageSections = [];
    private readonly Label _damageFooterText = new()
    {
        HorizontalAlignment = HorizontalAlignment.Center,
        AutowrapMode = TextServer.AutowrapMode.WordSmart
    };
    private const string SurvivalDisclaimer = ProductionPlanLabels.SurvivalDisclaimer;
    private readonly Label _survivalDisclaimerLabel;
    private const string AgilityDamageWarning = "Failed obstacles can deal damage.";
    private readonly VBoxContainer _staticLootSource = new() { Visible = false };
    private readonly Label _huntingRanking = new() { Text = AddonWindow.CalculatingPlanText, Visible = false };
    internal sealed record DependencySource(EquipmentLootReader.Source Source, bool Unlocked, long? Stock,
        RecipeRequirementGroup? Requirements, RecipeRequirementGroup? Opening, ThievingReader.EquipmentOdds? ThievingOdds = null);
    internal sealed record DependencySources(IReadOnlyList<DependencySource> Routes, Func<string, int> Select,
        Action<string, string> Remember);

    public ProductionPlanView()
    {
        var theme = ThemeDB.GetProjectTheme();
        if (theme?.HasFont("bold_font", "RichTextLabel") == true)
            _boldFont = theme.GetFont("bold_font", "RichTextLabel");
        if (theme is not null)
            FitCheckboxIcons(theme);
        StyleSelector(_recipeSelector, theme);
        StyleSelector(_trapSelector, theme);
        StyleSelector(_fishingBaitSelector, theme);
        StyleSelector(_calculationModel, theme);
        _calculationModel.AddItem("Expected (95%)", (int)CalculationModel.Expected);
        _calculationModel.AddItem("Conservative (99%)", (int)CalculationModel.Conservative);
        _calculationModel.AddItem("No Preservation", (int)CalculationModel.NoPreservation);
        _calculationModel.AddItem("No Preservation or Doubling", (int)CalculationModel.NoPreservationOrDoubling);
        _calculationModel.Select(0);
        _calculationOptions.AddChild(Text("Calculation Model", 13));
        _calculationOptions.AddChild(_calculationModel);
        _calculationOptions.AddChild(_useBankedMaterials);
        _huntingBait.AddThemeConstantOverride("icon_max_width", RecipeIconWidth);
        Root.AddThemeConstantOverride("separation", RowGap);
        _breakdown.AddThemeConstantOverride("separation", RowGap);
        Root.AddChild(_huntingRanking);
        Root.AddChild(_recipeSelector);
        Root.AddChild(_staticLootSource);
        Root.AddChild(_guaranteedAgility);
        Root.AddChild(_includeArenas);
        Root.AddChild(_trapSelector);
        Root.AddChild(_fishingBaitSelector);
        Root.AddChild(_huntingBait);
        Root.AddChild(_calculationOptions);
        Root.AddChild(_sacrificialAnvil);
        Root.AddChild(_breakdown);
        var disclaimer = _survivalDisclaimerLabel = WrappedText(SurvivalDisclaimer);
        if (_boldFont is not null)
            disclaimer.AddThemeFontOverride("font", _boldFont);
        disclaimer.HorizontalAlignment = HorizontalAlignment.Center;
        _survivalFooter.AddChild(BranchDivider());
        _damageFooterText.AddThemeFontSizeOverride("font_size", 12);
        _survivalFooter.AddChild(_damageFooterText);
        _survivalFooter.AddChild(disclaimer);
        Root.AddChild(_survivalFooter);
        _recipeSelector.ItemSelected += index => RecipeSelected?.Invoke((int)index);
        _guaranteedAgility.Toggled += enabled => GuaranteedAgilityChanged?.Invoke(enabled);
        _includeArenas.Toggled += enabled => IncludeArenasChanged?.Invoke(enabled);
        _trapSelector.ItemSelected += index => TrapSelected?.Invoke((int)index);
        _fishingBaitSelector.ItemSelected += index => FishingBaitSelected?.Invoke((int)index);
        _huntingBait.Toggled += useBait => HuntingBaitSelected?.Invoke(useBait);
        _calculationModel.ItemSelected += _ => CalculationModelChanged?.Invoke();
        _useBankedMaterials.Toggled += enabled =>
        {
            if (GodotObject.IsInstanceValid(_bankedLevelSection) && !enabled)
                _bankedLevelSection!.Hide();
            BankedMaterialsChanged?.Invoke(enabled);
        };
        _sacrificialAnvil.Toggled += value => SacrificialAnvilChanged?.Invoke(value);
    }

    public VBoxContainer Root { get; } = new() { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
    public VBoxContainer Summary { get; } = new();
    public void SetFindingBestMethod(bool finding)
    {
        if (finding)
            _huntingRanking.Text = "Reading game data...";
        _huntingRanking.Visible = finding;
    }

    internal void SetCalculationPhase(string phase)
    {
        if (_huntingRanking.Visible && _huntingRanking.Text != phase)
            _huntingRanking.Text = phase;
    }
    public CalculationModel Model => (CalculationModel)_calculationModel.GetSelectedId();
    internal bool UseBankedMaterials => _useBankedMaterials.ButtonPressed;
    internal void ShowBankedMaterialsOption(bool enabled)
    {
        _useBankedMaterials.SetPressedNoSignal(enabled);
        _useBankedMaterials.Show();
    }
    internal event Action<bool>? BankedMaterialsChanged;
    public event Action<int>? RecipeSelected;
    public event Action<bool>? GuaranteedAgilityChanged;
    public event Action<bool>? IncludeArenasChanged;
    public event Action<int>? TrapSelected;
    public event Action<int>? FishingBaitSelected;
    public event Action<bool>? HuntingBaitSelected;
    public event Action? CalculationModelChanged;
    public event Action<bool>? SacrificialAnvilChanged;

    public void SetSacrificialAnvil(bool visible, bool eligible = false, bool selected = false, string? reason = null)
    {
        _sacrificialAnvil.Visible = visible;
        _sacrificialAnvil.Disabled = !eligible;
        _sacrificialAnvil.SetPressedNoSignal(eligible && selected);
        _sacrificialAnvil.TooltipText = reason ?? "Include Sacrificial Anvil bonuses in this estimate.";
    }

    private void FitCheckboxIcons(Theme theme)
    {
        const int maxIconSize = 20;
        foreach (var state in new[] { "checked", "unchecked" })
        {
            if (!theme.HasIcon(state, "CheckBox"))
                continue;
            var icon = theme.GetIcon(state, "CheckBox");
            var size = Math.Max(icon.GetWidth(), icon.GetHeight());
            if (size <= maxIconSize || icon.GetImage() is not { } image || image.IsEmpty() ||
                (image.IsCompressed() && image.Decompress() != Error.Ok))
                continue;

            // Resize the image copy returned by Godot, leaving the shared texture intact.
            var scale = maxIconSize / (double)size;
            image.Resize(Math.Max(1, (int)Math.Round(image.GetWidth() * scale)),
                Math.Max(1, (int)Math.Round(image.GetHeight() * scale)), Image.Interpolation.Nearest);
            var resized = ImageTexture.CreateFromImage(image);
            _huntingBait.AddThemeIconOverride(state, resized);
            _sacrificialAnvil.AddThemeIconOverride(state, resized);
            _guaranteedAgility.AddThemeIconOverride(state, resized);
            _includeArenas.AddThemeIconOverride(state, resized);
        }
    }

    private static void StyleSelector(OptionButton selector, Theme? native)
    {
        const string variation = "TexturedOptionButtonLight";
        if (native?.HasStylebox("normal", variation) == true)
            selector.ThemeTypeVariation = variation;
        selector.AddThemeConstantOverride("icon_max_width", RecipeIconWidth);

        var popup = selector.GetPopup();
        var theme = AddonWindow.CreateTooltipTheme(native);
        theme.SetStylebox("panel", "PopupMenu", AddonWindow.CreatePanelStyle());
        popup.Theme = theme;
        popup.AboutToPopup += () =>
        {
            var viewport = selector.GetViewportRect().Size;
            if (viewport.X > 0 && viewport.Y > 0)
                popup.MaxSize = new Vector2I((int)viewport.X, (int)Math.Min(viewport.Y, 420));
        };
    }

    internal static Texture2D? GetRecipeIcon(ICategorizedRecipe<RecipeCategory> recipe)
    {
        var (icon, product) = recipe switch
        {
            ArtisanRecipe artisan => (artisan.Icon, artisan.Products.FirstOrDefault()?.Item.Icon),
            HerbloreRecipe herblore => (herblore.Icon, herblore.Products.FirstOrDefault()?.Item.Icon),
            FiremakingRecipe firemaking => (firemaking.Icon, firemaking.Products.FirstOrDefault()?.Item.Icon),
            _ => (null, null)
        };
        return HasArtwork(icon) ? icon : product ?? icon;
    }

    private static bool HasArtwork(Texture2D? icon) => icon is not null &&
        !icon.ResourcePath.Contains("missing_artwork.png", StringComparison.OrdinalIgnoreCase);

    public void SetRecipeOptions(IReadOnlyList<(string Label, Texture2D? Icon)> options, int selected) =>
        SetOptions(_recipeSelector, options, selected, "Select a recipe");

    public void SetLootSourceOptions(IReadOnlyList<(string Label, Texture2D? Icon)> options, int selected) =>
        SetOptions(_recipeSelector, options, selected, "Select an acquisition source");

    public void SetTrapOptions(IReadOnlyList<(string Label, Texture2D? Icon)> options, int selected) =>
        SetOptions(_trapSelector, options, selected, "Select a trap");

    public void SetFishingBaitOptions(IReadOnlyList<(string Label, Texture2D? Icon)> options, int selected) =>
        SetOptions(_fishingBaitSelector, options, selected, "Select Fishing bait");

    public void SetHuntingBait(Item? bait, bool useBait)
    {
        _huntingBait.Text = bait is null ? "" : $"Use {bait.DisplayName.GetPluralText(1)}";
        _huntingBait.Icon = bait?.Icon;
        _huntingBait.SetPressedNoSignal(bait is not null && useBait);
        _huntingBait.Visible = bait is not null;
    }

    private static void SetOptions(OptionButton selector, IReadOnlyList<(string Label, Texture2D? Icon)> options,
        int selected, string placeholder)
    {
        if (selector.ItemCount != options.Count)
        {
            var popup = selector.GetPopup();
            selector.Clear();
            foreach (var (label, icon) in options)
            {
                if (icon is null)
                    selector.AddItem(label);
                else
                    selector.AddIconItem(icon, label);
                popup.SetItemIconMaxWidth(selector.ItemCount - 1, RecipeIconWidth);
            }
        }
        else
        {
            for (var index = 0; index < options.Count; index++)
            {
                var (label, icon) = options[index];
                if (selector.GetItemText(index) != label)
                    selector.SetItemText(index, label);
                if (selector.GetItemIcon(index) != icon)
                    selector.SetItemIcon(index, icon);
            }
        }

        selected = ProductionPlanLabels.OptionIndex(selected, options.Count);
        selector.Visible = options.Count > 0;
        if (selector.Visible && selector.Selected != selected)
            selector.Select(selected);
        selector.TooltipText = ProductionPlanLabels.OptionTooltip(options, selected, option => option.Label, placeholder);
    }

    public void Clear()
    {
        _recommendedRouteExpanded = false;
        _expandedMaterialBranches.Clear();
        ClearChildren(_staticLootSource);
        _staticLootSource.Hide();
        _calculationOptions.Show();
        _useBankedMaterials.Hide();
        _useBankedMaterials.SetPressedNoSignal(true);
        _guaranteedAgility.Hide();
        _includeArenas.Hide();
        SetSacrificialAnvil(false);
        SetRecipeOptions([], 0);
        SetTrapOptions([], 0);
        SetFishingBaitOptions([], 0);
        SetHuntingBait(null, false);
        ClearChildren(Summary);
        ClearBreakdown();
    }

    public void ShowCompletion(string progress, string message)
    {
        Clear();
        _calculationOptions.Hide();

        var badge = new Control
        {
            CustomMinimumSize = new Vector2(64, 64), SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        badge.Draw += () =>
        {
            var center = badge.Size / 2;
            badge.DrawCircle(center, 28, new Color(0.17f, 0.33f, 0.16f), antialiased: true);
            badge.DrawCircle(center, 28, Sufficient, filled: false, width: 2, antialiased: true);
            badge.DrawPolyline([center + new Vector2(-13, 0), center + new Vector2(-4, 9), center + new Vector2(14, -10)],
                Sufficient, width: 4, antialiased: true);
        };
        _breakdown.AddChild(badge);

        var heading = Text("Objective Completed", 20, bold: true);
        heading.HorizontalAlignment = HorizontalAlignment.Center;
        _breakdown.AddChild(heading);
        var completedProgress = Text(progress, 16, bold: true);
        completedProgress.HorizontalAlignment = HorizontalAlignment.Center;
        completedProgress.AddThemeColorOverride("font_color", Sufficient);
        _breakdown.AddChild(completedProgress);
        _breakdown.AddChild(BranchDivider());
        AddItalicCaption(message);
    }

    private void AddItalicCaption(string message)
    {
        var caption = new RichTextLabel
        {
            Text = $"[i]{message}[/i]", BbcodeEnabled = true, FitContent = true, ScrollActive = false,
            HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        caption.AddThemeFontSizeOverride("italics_font_size", 15);
        _breakdown.AddChild(caption);
    }

    public void ShowEquipmentStatus(Game game, Item item, EquipmentMastery.Status status, bool toolbelt)
    {
        _calculationOptions.Hide();
        var row = RowWithIcon(item.Icon, 36);
        var labels = RowLabels(row);
        labels.AddChild(NameLabel(item.DisplayName.GetPluralText(1)));
        labels.AddChild(WrappedText(status.Text));
        if (status.ReadyToEquip)
            labels.AddChild(WrappedText(toolbelt ? "Equip in the Thieving toolbelt." : "Ready to equip"));
        AddEquipRequirements(game, labels, status.Requirements);
        Summary.AddChild(row);
        if (status.BankMessage is { } message)
        {
            _breakdown.AddChild(BranchDivider());
            AddItalicCaption(message);
        }
    }

    public void ShowEquipmentLoot(Game game, Item item, EquipmentLootReader.Source source, long? chestStock,
        RecipeRequirementGroup? acquisitionRequirements, RecipeRequirementGroup? openingRequirements,
        RecipeRequirementGroup? equipRequirements, EquipmentLoot.SourceControl presentation, bool unlocked,
        ThievingReader.EquipmentOdds? thieving = null)
    {
        _calculationOptions.Hide();
        var row = RowWithIcon(item.Icon, 36);
        var labels = RowLabels(row);
        var single = presentation == EquipmentLoot.SourceControl.StaticRow;
        labels.AddChild(NameLabel(single ? item.DisplayName.GetPluralText(1) : source.Name));
        labels.AddChild(WrappedText("Remaining 1 item"));
        AddEquipRequirements(game, labels, equipRequirements);
        AddRareItemSummary(row, single ? null : source.Artwork);
        if (single)
        {
            var sourceRow = RowWithIcon(source.Artwork, 36);
            var sourceLabels = RowLabels(sourceRow);
            sourceLabels.AddChild(NameLabel(unlocked ? source.Name : $"{source.Name} (Locked)"));
            sourceLabels.AddChild(TruncatedText(source.Location, 12));
            _staticLootSource.AddChild(sourceRow);
            _staticLootSource.Show();
        }
        var chest = source.Unit == EquipmentLoot.Unit.ChestOpening;
        AddRareItemLocation(single ? null : source.Location);
        if (thieving is not null)
            AddThievingLootOdds(thieving.Cycle, thieving.IsCommonStage, thieving.StageOdds);
        else
            _breakdown.AddChild(InformationHeading(CombatOdds(source), null, fontSize: 13));
        if (chest)
        {
            _breakdown.AddChild(InformationHeading($"Chests in bank · {Quantity(chestStock)}", null));
            if (source.ChestRewardProbability is { } dungeonOdds)
                _breakdown.AddChild(InformationHeading(dungeonOdds == 1 ? "Chest awarded on dungeon completion"
                    : $"Base chest chance per dungeon completion · {DropOdds(dungeonOdds)}", null));
        }
        AddRequirements(acquisitionRequirements, chest ? "Dungeon access requirements" : "Acquisition requirements");
        AddRequirements(openingRequirements, "Chest opening requirements");
        void AddRequirements(RecipeRequirementGroup? requirements, string title)
        {
            if (requirements is not { AreMet: false })
                return;
            var unmet = requirements.GetUnmetConditions().ToArray();
            _breakdown.AddChild(BranchDivider());
            AddPrerequisiteRows(game, _breakdown, unmet, unmet.Length > 0 ? title : $"{title} unavailable.");
        }
    }

    private static string CombatOdds(EquipmentLootReader.Source source)
    {
        var label = AcquisitionOddsLabel(source.Unit);
        return source.Probability is { } odds ? $"{label} · {DropOdds(odds)}" : $"{label} unavailable.";
    }

    private static string AcquisitionOddsLabel(EquipmentLoot.Unit unit) => unit switch
    {
        EquipmentLoot.Unit.ChestOpening => "Base chance per chest opening",
        EquipmentLoot.Unit.DungeonCompletion => "Base chance per dungeon completion",
        _ => "Base chance per kill"
    };

    private Control CreateDependencySources(Game game, DependencySources sources, string path,
        IReadOnlyList<RecipeRequirement>? chestPrerequisites = null)
    {
        var panel = new VBoxContainer();
        panel.AddThemeConstantOverride("separation", 8);
        panel.AddChild(BranchDivider(0.38f));
        panel.AddChild(Text("Acquisition Source", 12));
        var details = new VBoxContainer();
        details.AddThemeConstantOverride("separation", 6);
        var selected = ProductionPlanLabels.OptionIndex(sources.Select(path), sources.Routes.Count);
        if (EquipmentLoot.Presentation(sources.Routes.Count) == EquipmentLoot.SourceControl.Dropdown)
        {
            var selector = new OptionButton
            {
                FitToLongestItem = false,
                TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis
            };
            StyleSelector(selector, ThemeDB.GetProjectTheme());
            SetOptions(selector, sources.Routes.Select(route =>
                ($"{SourceLabel(route.Source)}{(route.Unlocked ? "" : " (Locked)")}",
                    route.Source.Artwork)).ToArray(), selected, "Select an acquisition source");
            selector.ItemSelected += index =>
            {
                if (ProductionPlanLabels.OptionIndex((int)index, sources.Routes.Count) is >= 0 and var choice)
                    sources.Remember(path, sources.Routes[choice].Source.Id);
            };
            panel.AddChild(selector);
        }
        panel.AddChild(details);
        if (selected >= 0)
            Show(sources.Routes[selected]);
        else if (sources.Routes.Count == 1)
            Show(sources.Routes[0]);
        else
            details.AddChild(WrappedText("Select a source to view its estimate."));
        return panel;

        static string SourceLabel(EquipmentLootReader.Source source) => string.IsNullOrEmpty(source.Location) ? source.Name
            : source.Unit == EquipmentLoot.Unit.Craft ? $"{source.Location} · {source.Name}" : $"{source.Name} · {source.Location}";

        void Show(DependencySource route)
        {
            ClearChildren(details);
            var source = route.Source;
            var row = RowWithIcon(source.Artwork, MaterialIconSize);
            var labels = RowLabels(row);
            labels.AddChild(NameLabel(route.Unlocked ? source.Name : $"{source.Name} (Locked)"));
            if (!string.IsNullOrEmpty(source.Location))
                labels.AddChild(TruncatedText(source.Location, 12));
            details.AddChild(row);
            if (source.Unit == EquipmentLoot.Unit.Craft)
            {
                details.AddChild(BranchDivider(0.38f));
                return;
            }
            details.AddChild(BranchDivider(0.38f));
            if (source.Unit == EquipmentLoot.Unit.Thieving)
            {
                if (route.ThievingOdds is { } odds)
                    AddThievingLootOdds(odds.Cycle, odds.IsCommonStage, odds.StageOdds, details);
                else
                    AddThievingLootOdds(null, destination: details);
                if (chestPrerequisites is { Count: > 0 })
                {
                    details.AddChild(BranchDivider(0.38f));
                    AddPrerequisiteRows(game, details, chestPrerequisites, "Acquisition requirements");
                }
                return;
            }
            var chest = source.Unit == EquipmentLoot.Unit.ChestOpening;
            AddAcquisitionOdds(details, AcquisitionOddsLabel(source.Unit), source.Probability);
            if (chest)
            {
                details.AddChild(WrappedText($"Chests in bank · {Quantity(route.Stock)}"));
                if (source.ChestRewardProbability is { } dungeonOdds)
                {
                    if (dungeonOdds == 1)
                        details.AddChild(WrappedText("Chest awarded on dungeon completion"));
                    else
                        AddAcquisitionOdds(details, "Base chest chance per dungeon completion", dungeonOdds);
                }
            }
            AddRequirements(route.Requirements, chest ? "Dungeon access requirements" : "Acquisition requirements");
            AddRequirements(route.Opening, "Chest opening requirements");
        }

        void AddRequirements(RecipeRequirementGroup? requirements, string title)
        {
            if (requirements is not { AreMet: false })
                return;
            var unmet = requirements.GetUnmetConditions().ToArray();
            details.AddChild(BranchDivider(0.38f));
            AddPrerequisiteRows(game, details, unmet, unmet.Length > 0 ? title : $"{title} unavailable.");
        }
    }

    private void AddAcquisitionOdds(VBoxContainer destination, string heading, decimal? chance)
    {
        if (chance is not { } probability)
        {
            destination.AddChild(WrappedText($"{heading} unavailable."));
            return;
        }

        var (percent, equivalent) = ProductionPlanLabels.DropOddsParts(probability);
        destination.AddChild(Text(heading, 12));
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 5);
        var percentage = Text(percent, 15, bold: true);
        percentage.VerticalAlignment = VerticalAlignment.Center;
        row.AddChild(percentage);
        if (equivalent is not null)
        {
            var odds = Text($"· {equivalent}", 12);
            odds.VerticalAlignment = VerticalAlignment.Center;
            row.AddChild(odds);
        }
        destination.AddChild(row);
    }

    public void ShowEquipmentSourceUnavailable()
    {
        _calculationOptions.Hide();
        _breakdown.AddChild(WrappedText("Acquisition source unavailable."));
    }

    private void AddRareItemSummary(HBoxContainer row, Texture2D? artwork)
    {
        if (artwork is not null)
            row.AddChild(RowWithIcon(artwork, 48));
        Summary.AddChild(BranchDivider());
        Summary.AddChild(row);
    }

    private void AddRareItemLocation(string? location)
    {
        _breakdown.AddChild(BranchDivider());
        if (!string.IsNullOrWhiteSpace(location))
            _breakdown.AddChild(InformationHeading(location, null, fontSize: 14));
    }

    private void AddEquipRequirements(Game game, VBoxContainer labels, RecipeRequirementGroup? requirements)
    {
        if (requirements is { AreMet: false })
        {
            var unmet = requirements.GetUnmetConditions().ToArray();
            AddPrerequisiteRows(game, labels, unmet,
                unmet.Length > 0 ? "Equip requirements" : "Equip requirements unavailable.");
        }
    }

    private static void ClearChildren(Control parent)
    {
        foreach (var child in parent.GetChildren())
        {
            parent.RemoveChild(child);
            child.QueueFree();
        }
    }

    internal void RenderWoodcuttingRoute(Game game, string skill, Texture2D? skillIcon, string progress,
        IReadOnlyList<(string Label, Texture2D? Icon)> options, int selected, string? activity, Texture2D? activityIcon,
        TimeSpan? duration, long? cuts, bool locked, IReadOnlyList<RecipeRequirement> prerequisites, string unit,
        IReadOnlyList<ProductionPlanLabels.LevelRouteRow>? route = null, IReadOnlyList<ProductionChainNode>? supplies = null, bool recommended = true)
    {
        RenderGatheringRoute(game, skill, skillIcon, progress, options, selected, activity, activityIcon, duration,
            cuts, locked, prerequisites, "cut", unit switch
            {
                "level" => ProductionPlanLabels.WoodcuttingLevelTooltip,
                "sticks" => null,
                _ => ProductionPlanLabels.WoodcuttingGoldTooltip
            }, unit == "level" ? "Effective XP or timing is unavailable." : "Effective rewards or timing are unavailable.", route, recommended: recommended);
        if (supplies is { Count: > 0 })
            RenderMaterialRows(game, _breakdown, supplies, true, false, "woodcutting-supplies");
    }

    internal void RenderMiningLevel(Game game, string skill, Texture2D? skillIcon, string progress,
        IReadOnlyList<(string Label, Texture2D? Icon)> options, int selected, string? activity, Texture2D? activityIcon,
        TimeSpan? duration, long? breaks, bool locked, IReadOnlyList<RecipeRequirement> prerequisites,
        IReadOnlyList<ProductionPlanLabels.LevelRouteRow>? route, IReadOnlyList<(string Item, MiningLogEstimate Supply)> logs,
        bool partial)
    {
        RenderGatheringRoute(game, skill, skillIcon, progress, options, selected, activity, activityIcon, duration, breaks,
            locked, prerequisites, "break",
            null,
            "Effective timing, XP or post-depletion stats are unavailable.", route);
        foreach (var (id, supply) in logs)
        {
            var name = game.Data.GetDataRegistryOutput<Item>()?.TryGetObjectById(id, out var item) == true
                ? item.DisplayName.GetPluralText(2) : id;
            _breakdown.AddChild(WrappedText($"{name} · {supply.Required:N0} estimated · {supply.Equipped:N0} equipped · Bank {Quantity(supply.Bank)}"));
            if (supply.RequiresManualReplenishment)
            {
                if (supply.Shortage is > 0 and var missing)
                    _breakdown.AddChild(WrappedText($"Obtain {missing:N0} more."));
                else if (supply.Shortage is null)
                    _breakdown.AddChild(WrappedText("Bank stock unavailable."));
                _breakdown.AddChild(WrappedText("Mining pauses when equipped logs run out. Refill time is excluded."));
            }
        }
    }
    internal void ShowGatheringRewardUnavailable()
    {
        ClearChildren(Summary);
        ClearBreakdown();
        _calculationOptions.Hide();
    }

    internal void RenderFishingLevelRoute(Game game, string skill, Texture2D? skillIcon, string progress,
        IReadOnlyList<(string Label, Texture2D? Icon)> options, int selected, string? activity, Texture2D? activityIcon,
        TimeSpan? duration, long? casts, bool locked, IReadOnlyList<RecipeRequirement> prerequisites,
        IReadOnlyList<ProductionPlanLabels.LevelRouteRow>? route, string? baitNote, bool partial)
    {
        RenderGatheringRoute(game, skill, skillIcon, progress, options, selected, activity, activityIcon, duration,
            casts, locked, prerequisites, "cast",
            null,
            "Effective XP, timing or bait stats are unavailable.", route);
        if (baitNote is not null)
            _breakdown.AddChild(WrappedText(baitNote));
    }

    internal void AddFishingLoadoutInstructions(ProductionChainCalculator.FishingLoadout? loadout,
        bool hasNativePotion, bool hasNativeBait)
    {
        if (loadout is null) return;
        if (hasNativePotion && loadout.PotionId is null)
            _breakdown.AddChild(WrappedText("Unequip Fishing potion."));
        if (hasNativeBait && loadout.BaitId is null)
            _breakdown.AddChild(WrappedText("Clear bait selection."));
    }

    internal void RenderAstrologyLevelRoute(Game game, string skill, Texture2D? icon, string progress,
        TimeSpan? duration, IReadOnlyList<ProductionPlanLabels.LevelRouteRow> route, TimeSpan? preparation)
    {
        RenderGatheringRoute(game, skill, icon, progress, [], 0, null, null, duration,
            null, false, [], "study",
            null,
            "Effective Astrology XP or study timing is unavailable.", route, "studies", showMaterials: route.Any(stage => stage.Materials.Count > 0), preparation: preparation);
        if (duration is null)
            _breakdown.AddChild(WrappedText("No complete study route available."));
    }

    private void RenderGatheringRoute(Game game, string skill, Texture2D? skillIcon, string progress,
        IReadOnlyList<(string Label, Texture2D? Icon)> options, int selected, string? activity, Texture2D? activityIcon,
        TimeSpan? duration, long? actions, bool locked, IReadOnlyList<RecipeRequirement> prerequisites,
        string action, string? tooltip, string unavailable, IReadOnlyList<ProductionPlanLabels.LevelRouteRow>? route,
        string? plural = null, bool showMaterials = true, bool recommended = true, TimeSpan? preparation = null)
    {
        ClearChildren(Summary);
        ClearBreakdown();
        _calculationOptions.Hide();
        SetRecipeOptions(options, selected);
        var skillRow = RowWithIcon(skillIcon, 36);
        var summary = RowLabels(skillRow);
        summary.AddChild(NameLabel(skill));
        summary.AddChild(TruncatedText(progress, 13));
        Summary.AddChild(skillRow);
        if (preparation is { Ticks: > 0 } prep)
            AddTimings(new(prep, duration, false, null), duration - prep, gathering: true,
                completionTooltip: tooltip, gatheringPreparation: "Production");
        else
            AddTimings(new(null, null, false, null), duration, gathering: true, completionTooltip: tooltip);
        if (route is { Count: > 0 })
            AddLevelRoute(game, route, action, plural ?? $"{action}s", showMaterials: showMaterials);
        else if (showMaterials || activity is not null)
        {
            var activityRow = RowWithIcon(activityIcon, 36);
            var activityLabels = RowLabels(activityRow);
            activityLabels.AddChild(NameLabel(activity ?? "Unavailable"));
            if (actions is { } count)
                activityLabels.AddChild(WrappedText($"Est. {action}s {count:N0}"));
            if (recommended && selected == 0 && activity is not null && duration is not null)
                _breakdown.AddChild(InformationHeading(ProductionPlanLabels.LevelRouteHeading(1), null));
            _breakdown.AddChild(activityRow);
        }
        if (locked)
            AddPrerequisiteRows(game, _breakdown, prerequisites,
                prerequisites.Count > 0 ? "Locked · Unmet requirements." : "Locked · Requirements unavailable.");
        else if (duration is null && activity is not null)
            _breakdown.AddChild(WrappedText(unavailable));
    }

    internal void RenderTechnique(Game game, string name, Texture2D? icon, int? level, int targetLevel,
        IReadOnlyList<(string Label, Texture2D? Icon)> options, int selected, IReadOnlyList<ProductionPlanLabels.LevelRouteRow> route,
        TimeSpan? duration, bool canDealDamage, bool locked, IReadOnlyList<RecipeRequirement> prerequisites,
        bool guaranteedOnly, bool? includeArenas, (AgilityTicketBudget Budget, long? Stock)? arenaTickets,
        string? limitation, Func<ProductionPlanLabels.LevelRouteRow, AgilitySuccessRequirements?> stageSuccess,
        Func<string, (string Name, Texture2D? Icon)> technique, AgilitySupplyResult? supplies = null, TimeSpan? preparation = null)
    {
        ClearChildren(Summary);
        ClearBreakdown();
        _calculationOptions.Hide();
        SetRecipeOptions(options, selected);
        _guaranteedAgility.SetPressedNoSignal(guaranteedOnly);
        _guaranteedAgility.Show();
        _includeArenas.SetPressedNoSignal(includeArenas == true);
        _includeArenas.Visible = includeArenas.HasValue;
        var row = RowWithIcon(icon, 36);
        var labels = RowLabels(row);
        labels.AddChild(NameLabel(name));
        labels.AddChild(TruncatedText($"Current level {level?.ToString("N0") ?? "Unavailable"} / {targetLevel:N0}", 13));
        Summary.AddChild(row);
        if (locked)
            AddPrerequisiteRows(game, _breakdown, prerequisites,
                prerequisites.Count > 0 ? "Locked · Requirements below." : "Locked · Requirements unavailable.");
        var ticketTooltip = arenaTickets.HasValue ? "Estimated time excludes obtaining additional Arena tickets." : null;
        if (preparation is { } prep && prep > TimeSpan.Zero && duration is { } total)
            AddTimings(new(prep, total, false, null), total - prep, gathering: true,
                completionTooltip: ticketTooltip, gatheringPreparation: "Production");
        else
            AddTimings(new(null, null, false, null), duration, gathering: true, completionTooltip: ticketTooltip);
        if (route.Count > 0)
            AddLevelRoute(game, route, "completion", "completions", showMaterials: false,
                stageDetails: stage => stageSuccess(stage) is { } success
                    ? rows => AddTechniqueSuccessRequirements(rows, success, technique) : null);
        else if (!locked && duration is null)
            _breakdown.AddChild(WrappedText(limitation ?? "Agility estimate unavailable."));
        var materials = supplies?.Materials.ToList() ?? [];
        if (arenaTickets is { } tickets)
        {
            var required = (decimal?)tickets.Budget.Required;
            var used = tickets.Stock is { } stock && required is { } quantity ? Math.Min(stock, quantity) : (decimal?)null;
            var shortage = required - used;
            materials.Add(new(ProductionMaterialKind.Item, AgilityProgressionReader.ArenaTicketId, required,
                used, 0, shortage, shortage, null, null, null, null, null, null, [], [])
            { AvailableStock = tickets.Stock });
        }
        if (materials.Count > 0)
        {
            _breakdown.AddChild(InformationHeading("Required Materials",
                arenaTickets is { } entry ? ProductionPlanLabels.AgilityTicketTooltip(entry.Budget) : null));
            RenderMaterialRows(game, _breakdown, materials, estimatedQuantities: true, showOwned: false, "agility-supplies");
        }
        if (supplies is not null)
        {
            if (supplies.Lethal)
                RegisterDamageWarning(AgilityFiniteForecast.LethalWarning);
        }
        else if (canDealDamage)
            RegisterDamageWarning(AgilityDamageWarning);
    }

    private void AddTechniqueSuccessRequirements(VBoxContainer rows, AgilitySuccessRequirements success,
        Func<string, (string Name, Texture2D? Icon)> technique)
    {
        var (status, levels, trapCap) = success;
        if (status == AgilitySuccessStatus.Guaranteed)
        {
            var guaranteed = Text("✓  100% obstacle success", 13, bold: true);
            guaranteed.HorizontalAlignment = HorizontalAlignment.Center;
            guaranteed.AddThemeColorOverride("font_color", Sufficient);
            rows.AddChild(guaranteed);
            return;
        }
        if (status is AgilitySuccessStatus.Unreachable or AgilitySuccessStatus.Unknown)
        {
            if (status == AgilitySuccessStatus.Unknown)
                rows.AddChild(InformationHeading("Requirements for 100% success", null));
            var note = WrappedText(status == AgilitySuccessStatus.Unreachable
                ? "100% obstacle success cannot be reached with current modifiers." : "Unavailable");
            note.HorizontalAlignment = HorizontalAlignment.Center;
            rows.AddChild(note);
            return;
        }
        rows.AddChild(InformationHeading(status == AgilitySuccessStatus.CappedTraps
            ? "Requirements for maximum obstacle success" : "Requirements for 100% success", null));
        foreach (var (id, current, required) in levels)
        {
            var (name, icon) = technique(id);
            var row = RowWithIcon(icon, 22);
            RowLabels(row).AddChild(NameLabel(name));
            var amount = Text($"{current:N0} / {required:N0}", 13, bold: true);
            amount.HorizontalAlignment = HorizontalAlignment.Right;
            amount.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            amount.AddThemeColorOverride("font_color", current < required ? Insufficient : Sufficient);
            row.AddChild(amount);
            rows.AddChild(row);
        }
        if (trapCap is { } cap)
        {
            rows.AddChild(BranchDivider());
            var capNote = WrappedText(ProductionPlanLabels.AgilityTrapSuccessCap(cap));
            capNote.HorizontalAlignment = HorizontalAlignment.Center;
            rows.AddChild(capNote);
        }
    }

    internal sealed record LevelProgress(string Skill, int Current, int Target, double? BankedLevel, double Fraction,
        IReadOnlyList<ProductionPlanLabels.LevelRouteRow> Route);

    internal void ShowLevelForecastUnavailable(bool cooking = false)
    {
        ClearChildren(Summary);
        ClearBreakdown();
        _calculationOptions.Visible = true;
        _breakdown.AddChild(WrappedText(cooking ? "Cooking level forecast unavailable for current recipe or equipment stats." :
            "Firemaking level forecast unavailable."));
    }

    internal sealed record MiningRewardPresentation(bool Gold, decimal? PerHitChance,
        IReadOnlyList<(string Name, ProductionChainCalculator.MiningGoldStep Step)>? Route);

    public void Render(Game game, ProductionTarget target, ProductionChainNode expected,
        bool isBrewing, string? progressNote, Texture2D? recipeIcon, bool isBurn,
        (string Name, string Unit)? gathering = null, ThievingCycle? thieving = null, bool failureFreeHunting = false,
        bool baitRequiredHunting = false, bool omitTimings = false, RecipeRequirementGroup? equipRequirements = null,
        bool equipmentPlan = false, IReadOnlyDictionary<string, DependencySources>? dependencySources = null, Item? chestKey = null,
        LevelProgress? levelProgress = null, MiningRewardPresentation? miningReward = null, double? remainingSmithingGp = null,
        bool exactCompletions = false)
    {
        ClearChildren(Summary);
        ClearBreakdown();
        var upgrade = target.ItemUpgradeId is not null;
        var fixedShop = (omitTimings || expected.ShopPurchase is not null) && !expected.HasProductionEstimate;
        _calculationOptions.Visible = gathering is null && chestKey is null && !fixedShop &&
            (!upgrade || expected.HasProductionEstimate);
        var items = game.Data.GetDataRegistryOutput<Item>();
        var currencies = game.Data.GetDataRegistryOutput<Currency>();
        var appearance = FindMaterialAppearance(game, expected);
        var rareItem = gathering?.Unit == "items" && miningReward is null;
        var oreArtwork = miningReward is { Gold: false };
        var targetIcon = rareItem || oreArtwork || HasArtwork(appearance.Icon) ? appearance.Icon : recipeIcon ?? appearance.Icon;
        var targetRow = RowWithIcon(targetIcon, 36);
        var targetLabels = RowLabels(targetRow);
        targetLabels.AddChild(NameLabel(levelProgress?.Skill ?? gathering?.Name ?? appearance.Name));
        var unit = target.Unit switch
        {
            ProductionTargetUnit.CompletedCrafts => " completions",
            ProductionTargetUnit.CreditedSteps => " steps",
            _ => ""
        };
        var actions = upgrade ? expected.UpgradeBatches is { } batches ? $"{batches:N0} {(batches == 1 ? "upgrade" : "upgrades")}" : "Upgrade unavailable"
            : expected.ShopPurchase is { } purchase ? ProductionPlanLabels.Shop(purchase) : isBrewing
            ? ProductionPlanLabels.BrewingBatches(expected.Brewing?.Batches)
            : $"Est. crafts {Quantity(expected.CraftsRequired)}";
        var targetAmounts = TruncatedText(levelProgress is { } level ? $"Current level {level.Current} / {level.Target}" : gathering is { } goal
            ? $"Remaining {target.Quantity:N0} {(target.Quantity == 1 && goal.Unit is ("items" or "pickpockets" or "heists" or "course completions" or "tokens" or "marks") ? goal.Unit[..^1] : goal.Unit)}" + (expected.Gathering?.CyclesRequired is { } cycles
                ? goal.Unit switch
                {
                    "catches" => $"  ·  Est. casts {cycles:N0}",
                    "GP" when expected.Gathering?.Identity?.SkillName == "Fishing" => $"  ·  Est. casts {cycles:N0}",
                    "GP" when expected.Gathering?.Identity?.SkillName == "Mining" => $"  ·  Est. breaks {cycles:N0}",
                    "GP" when expected.Gathering?.Identity?.SkillName == "Hunting" => $"  ·  Est. hunts {cycles:N0}",
                    "GP" when expected.Gathering?.Identity?.SkillName == "Thieving" => $"  ·  Est. attempts {cycles:N0}",
                    "pickpockets" or "heists" => $"  ·  Est. attempts {cycles:N0}",
                    "tokens" => $"  ·  Est. course completions {cycles:N0}",
                    "GP" => $"  ·  Est. cuts {cycles:N0}",
                    _ => ""
                }
                : "")
            : isBurn ? ProductionPlanLabels.RemainingBurns(target.Quantity)
            : remainingSmithingGp is { } gp ? $"Remaining {gp:N0} GP  ·  {actions}"
            : exactCompletions ? $"Remaining {target.Quantity:N0}{unit}"
            : $"Remaining {target.Quantity:N0}{unit}  ·  {actions}", 13);
        if (!upgrade && !exactCompletions)
            targetAmounts.TooltipText += "\nLuck can change how many attempts you need.";
        targetLabels.AddChild(targetAmounts);
        AddRoutePrerequisites(game, upgrade, targetLabels, expected, separateEquipRequirements: equipmentPlan);
        AddEquipRequirements(game, targetLabels, equipRequirements);
        if (rareItem || oreArtwork)
            AddRareItemSummary(targetRow, recipeIcon);
        else
            Summary.AddChild(targetRow);

        if (rareItem)
        {
            AddRareItemLocation(thieving?.Location);
            AddThievingLootOdds(thieving);
            AddDedicatedThievingDamageWarning();
            return;
        }
        if (thieving is not null)
            _breakdown.AddChild(WrappedText(thieving.Location));

        _useBankedMaterials.Visible = levelProgress is not null;
        if (levelProgress is not null && UseBankedMaterials)
            AddBankedLevelProgress(levelProgress);

        var timing = ProductionPlanLabels.SummarizeTimings(expected);
        var huntingPreparation = expected.Gathering?.HasHuntingPreparation == true;
        var fishingPreparation = expected.Gathering?.Identity?.SkillId == "MelvorBase:Fishing" &&
            expected.PreparationDuration is { Ticks: > 0 };
        var thievingPreparation = ProductionPlanLabels.ShowThievingPreparation(expected);
        string? completionTooltip = null;
        const string koExclusion = "Estimate excludes Ko’s extra pickpocket rewards.";
        if (thieving is not null)
        {
            var notes = expected.DataGaps.Where(gap => gap.Reason == koExclusion).Select(gap => gap.Reason).ToList();
            if (expected.Ingredients?.Any(node => node.Lockpicks?.RequiresManualReplenishment == true) == true)
                notes.Add("Estimated time excludes obtaining and equipping more lockpicks.");
            completionTooltip = notes.Count > 0 ? string.Join("\n\n", notes) : null;
        }
        var agility = gathering?.Unit is "course completions" or "tokens" or "marks";
        var agilityPreparation = agility && timing.Preparation is { Ticks: > 0 };
        if (agility)
            completionTooltip = ProductionPlanLabels.AgilityCompletionTooltip(
                excludesEntrySupplies: expected.Gathering?.AgilityTicketBudget is not null && expected.ProductionDuration is not null,
                locked: expected.IsLocked);
        if (!upgrade && !omitTimings && !fixedShop && gathering is not null &&
            expected.Ingredients?.Any(node => node.MiningLogs?.RequiresManualReplenishment == true) == true)
            completionTooltip = ProductionPlanLabels.TooltipParagraphs(completionTooltip,
                "Estimated time excludes obtaining and equipping additional sightings logs.");
        var timedUpgrade = upgrade && chestKey is null && timing.Preparation is { Ticks: > 0 };
        var lockedNote = chestKey is null && !agility && !fixedShop && HasLockedSteps(expected);
        if (levelProgress?.Skill == "Cooking")
            completionTooltip = ProductionPlanLabels.TooltipParagraphs(completionTooltip, ProductionPlanLabels.CookingLevelTimingTooltip);
        if (timedUpgrade)
            AddTimings(timing, null, false,
                ProductionPlanLabels.UpgradePreparationTooltip(lockedNote, timing.ExclusionNote, null),
                preparationOnly: true);
        else if (!upgrade && !omitTimings && !fixedShop)
            AddTimings(timing, expected.ProductionDuration, gathering is not null, completionTooltip,
                huntingPreparation: huntingPreparation, gatheringPreparation: thievingPreparation || agilityPreparation ? "Production" : fishingPreparation ? "Fishing" : null);
        if (_sacrificialAnvil.Visible)
            _sacrificialAnvil.Reparent(_breakdown);
        if (miningReward is { } mining)
        {
            if (mining.Route is { Count: > 1 } routeSteps)
            {
                var rows = AddRecommendedRoute(routeSteps.Count);
                foreach (var (name, step) in routeSteps)
                {
                    rows.AddChild(WrappedText($"{name} · {ProductionPlanLabels.Duration(step.Duration)} · {step.EstimatedCredit:N0} estimated GP"));
                    if (step.PotionPhases is { } potionPhases)
                        AddMiningPotionPhases(game, potionPhases, rows);
                }
            }
            else if (expected.Gathering?.MiningPhases is { } phases)
                AddMiningPotionPhases(game, phases);
            if (!mining.Gold)
                _breakdown.AddChild(RareItemOddsHeading(mining.PerHitChance is { } chance
                    ? $"Drop chance per hit · {DropOdds(chance)}" : "Effective drop odds are unavailable."));
        }
        if (!timedUpgrade && lockedNote)
            _breakdown.AddChild(WrappedText(ProductionPlanLabels.LockedPlanAssumption));
        if (progressNote is not null)
            _breakdown.AddChild(WrappedText(progressNote));
        const string agilityDamage = AgilityDamageWarning + " " + SurvivalDisclaimer;
        var visibleGaps = ProductionPlanLabels.VisibleDataGaps(expected.DataGaps).Where(gap =>
            (!agility || gap.Reason != agilityDamage) &&
            (thieving is null || gap.Reason != koExclusion)).ToArray();
        AddDedicatedThievingDamageWarning();
        if (agility && expected.Gathering?.AgilityTraining is { Count: > 0 } training &&
            game.Entities.TryGetObjectById("MelvorBase:Agility", out var entity) &&
            entity is GamesByMalcs.Melvor2.Entities.Agility.AgilityEntity skill)
        {
            _breakdown.AddChild(InformationHeading("Suggested Route", null, fontSize: 14, bold: true, parchment: true));
            foreach (var batch in training)
            {
                var pathName = (from course in skill.Config.Courses
                                from path in course.Paths
                                where path.Id == batch.PathId
                                select $"{course.DisplayName.Text} · {path.DisplayName.Text}").FirstOrDefault();
                if (pathName is not null)
                    _breakdown.AddChild(WrappedText($"{pathName} · {batch.Completions:N0} completions"));
            }
            if (expected.Gathering.CyclesRequired is null || expected.Gathering.CyclesRequired >
                training.Where(batch => expected.Gathering.ActivityId == batch.PathId).Sum(batch => batch.Completions))
                _breakdown.AddChild(WrappedText(gathering!.Value.Name));
        }
        if (agility && expected.Gathering?.AgilityLethalRisk == true)
            RegisterDamageWarning(AgilityFiniteForecast.LethalWarning);
        if (agility && expected.DataGaps.Any(gap => gap.Reason == agilityDamage))
            RegisterDamageWarning(AgilityDamageWarning);
        if (visibleGaps.Length > 0)
            _breakdown.AddChild(WrappedText(string.Join("\n", visibleGaps.Select(gap => gap.Reason))));

        void AddDedicatedThievingDamageWarning()
        {
            if (ProductionPlanLabels.HasThievingLethalRisk(expected))
                RegisterDamageWarning(ProductionPlanLabels.ThievingLethalWarning);
        }

        if (levelProgress is not null)
        {
            if (!UseBankedMaterials && levelProgress.Skill is not ("Beastcrafting" or "Crafting"))
                _breakdown.AddChild(WrappedText(ProductionPlanLabels.BankedMaterialsExcluded));
            if (levelProgress.Route is { Count: > 0 } route)
            AddLevelRoute(game, route, levelProgress.Skill switch { "Herblore" => "bottling action", "Hunting" => "capture", "Cooking" => "cook", "Smithing" or "Crafting" or "Fletching" or "Runecrafting" or "Beastcrafting" => "craft", _ => "action" },
                levelProgress.Skill switch { "Herblore" => "bottling actions", "Hunting" => "captures", "Cooking" => "cooks", "Smithing" or "Crafting" or "Fletching" or "Runecrafting" or "Beastcrafting" => "crafts", _ => "actions" },
                showBankExclusion: levelProgress.Skill is not ("Beastcrafting" or "Crafting"));
            return;
        }

        if (gathering is not null && expected.Ingredients is not { Count: > 0 })
            return;

        var materialsTooltip = ProductionPlanLabels.RequiredMaterialsTooltip(_calculationOptions.Visible,
            ProductionPlanLabels.UsesAverageGatheringYields(expected), ProductionPlanLabels.IncludesHerbFarming(expected));
        if (agility && expected.Ingredients is { Count: > 0 })
            materialsTooltip = ProductionPlanLabels.AgilityTicketTooltip(expected.Gathering?.AgilityTicketBudget);
        _breakdown.AddChild(InformationHeading("Required Materials", materialsTooltip,
            fontSize: 14, bold: true, parchment: true));
        if (expected.Ingredients is not { Count: > 0 } materials)
        {
            _breakdown.AddChild(Text(expected.Ingredients is null ||
                (expected.CraftsRequired is null && expected.ShopPurchase?.Batches is null && expected.UpgradeBatches is null &&
                    expected.Gathering?.CyclesRequired is null)
                ? "Unavailable" : "No materials required.", 13));
            return;
        }

        RenderMaterialRows(game, _breakdown, materials, chestKey is null && (!upgrade || expected.HasProductionEstimate),
            false, "", upgrade, dependencySources, chestKey);
        if (upgrade)
            _breakdown.AddChild(BranchDivider(0.38f));
    }

    private static (string Name, Texture2D? Icon) FindMaterialAppearance(Game game, ProductionChainNode node)
    {
        if (node.Kind == ProductionMaterialKind.Item &&
            game.Data.GetDataRegistryOutput<Item>()?.TryGetObjectById(node.Id, out var item) == true)
            return (item.DisplayName.GetPluralText(1), item.Icon);
        if (node.Kind == ProductionMaterialKind.Currency &&
            game.Data.GetDataRegistryOutput<Currency>()?.TryGetObjectById(node.Id, out var currency) == true)
            return (currency.DisplayName.Text, currency.Icon);
        return (node.Id, null);
    }

    private void RenderMaterialRows(Game game, VBoxContainer parent, IReadOnlyList<ProductionChainNode> materials,
        bool estimatedQuantities, bool showOwned, string scope, bool upgrade = false,
        IReadOnlyDictionary<string, DependencySources>? dependencySources = null, Item? chestKey = null,
        bool wholeRoute = false, bool showBankExclusion = true)
    {
        if (materials.Count == 0)
        {
            parent.AddChild(WrappedText("No materials required."));
            return;
        }
        var items = game.Data.GetDataRegistryOutput<Item>();
        var currencies = game.Data.GetDataRegistryOutput<Currency>();
        var bank = showOwned && game.Entities.TryGetObjectById("MelvorBase:Bank", out var bankEntity) ? bankEntity as BankEntity : null;
        var quantityHeading = showOwned ? ProductionPlanLabels.OwnedMaterialHeading :
            ProductionPlanLabels.MaterialQuantityHeading(estimatedQuantities);
        var columns = Text(quantityHeading, 12);
        columns.HorizontalAlignment = HorizontalAlignment.Right;
        parent.AddChild(columns);
        for (var index = 0; index < materials.Count; index++)
        {
            if (index != 0)
                parent.AddChild(MaterialBranchDivider(parent));

            // Each top-level material gets the same branch container, including passive leaves.
            var branch = new VBoxContainer();
            branch.AddThemeConstantOverride("separation", RowGap);
            var material = materials[index];
            var key = wholeRoute ? $"{material.Kind}:{material.Id}" : $"{index}:{material.Id}";
            AddMaterial(branch, material, 0, [], hasNextSibling: false, material.Id, $"{scope}/{key}");
            parent.AddChild(branch);
        }
        (string Name, Texture2D? Icon) FindAppearance(ProductionChainNode node)
        {
            if (node.Kind == ProductionMaterialKind.Item && items?.TryGetObjectById(node.Id, out var item) == true && item is not null)
                return (item.DisplayName.GetPluralText(1), item.Icon);
            if (node.Kind == ProductionMaterialKind.Currency && currencies?.TryGetObjectById(node.Id, out var currency) == true && currency is not null)
                return (currency.DisplayName.Text, currency.Icon);
            return (node.Id, null);
        }

        void AddMaterial(VBoxContainer branch, ProductionChainNode node, int depth, int[] continuingLanes, bool hasNextSibling,
            string path, string expansionKey, bool acquisitionStep = false)
        {
            var (name, icon) = FindAppearance(node);
            if (acquisitionStep && node.RecipeId is { } recipeId &&
                game.Data.GetDataRegistryOutput<ArtisanRecipe>()?.TryGetObjectById(recipeId, out var recipe) == true)
                name = recipe.DisplayName.Text;
            var row = RowWithIcon(icon, MaterialIconSize);
            var labels = RowLabels(row);
            var nameLabel = NameLabel(name);
            var gaps = node.PassiveAcquisitionSource is not null && node.RecipeId is null
                ? [] : ProductionPlanLabels.VisibleDataGaps(node.DataGaps).ToArray();
            if (gaps.Length > 0)
                nameLabel.TooltipText = name + "\n" + string.Join("\n", gaps.Select(gap => gap.Reason));
            labels.AddChild(nameLabel);

            var stock = node.AvailableStock;
            var displayedShortage = node.ShortageQuantity;
            if (wholeRoute)
                (stock, displayedShortage) = ProductionPlanLabels.ChecklistAvailability(stock, node.RequiredQuantity);
            else if (displayedShortage is > 0 && stock is { } partialStock)
                stock = decimal.Floor(partialStock);
            var showQuantities = !wholeRoute || node.RequiredQuantity != 0 || node.Ingredients is not { Count: > 0 };

            var equippedStatus = depth > 0 && showQuantities && !showOwned
                ? ProductionPlanLabels.NestedEquippedStatus(node, stock) : null;
            var note = equippedStatus ?? ((node.MiningLogs ?? node.Lockpicks) is { } logs ? $"Equipped {logs.Equipped:N0}  ·  Bank {Quantity(logs.Bank)}"
                : node.ManualFishingBait || node.ManualThievingFood ? $"From bank {Quantity(node.InventoryUsed)} · Missing {Quantity(node.ShortageQuantity)}"
                : node.ManualCookingSupply ? $"Equipped {node.CookingEquipped:N0} · From bank {Quantity(node.InventoryUsed)} · Missing {Quantity(node.ShortageQuantity)}"
                : node.EquippedConsumable ? $"Equipped {Quantity(node.AvailableStock)}"
                : node.AgilityStartingCost is { } entryCost ? $"Starting cost {entryCost:N0}"
                : node.FarmingHerbs is { } farm ? $"Farming  ·  {farm.Harvests:N0} {(farm.Harvests == 1 ? "harvest" : "harvests")}"
                : node.ShopPurchase is { } shop ? ProductionPlanLabels.Shop(shop) : node.Brewing is { } brewing
                ? ProductionPlanLabels.BrewingBatches(brewing.Batches)
                : node.UpgradeBatches is { } upgrades ? $"Upgrades {upgrades:N0}"
                : node.CraftsRequired is > 0 ? $"Est. crafts {node.CraftsRequired:N0}" : null);
            DependencySources? sources = null;
            if (node.ShortageQuantity > 0 && node.Kind == ProductionMaterialKind.Item && node.Lockpicks is null &&
                dependencySources?.TryGetValue(node.DependencyPath ?? node.Id, out var availableSources) == true &&
                availableSources.Routes.Count > 0)
                sources = availableSources;
            var chestSource = chestKey is not null && sources?.Routes[0].Source.Unit == EquipmentLoot.Unit.Thieving;
            var huntingSetup = node.Gathering?.HuntingSetup;
            var activity = sources is null && node.Gathering?.Identity is { } identity
                ? ProductionPlanLabels.Gathering(identity, name, huntingSetup,
                    id => items?.TryGetObjectById(id, out var item) == true ? item.DisplayName.GetPluralText(1) : null)
                : null;
            if ((activity ?? node.UntimedAcquisitionSource ?? node.PassiveAcquisitionSource) is { } source)
                note = note is null ? source : $"{note}  ·  {source}";
            if (note is not null)
                labels.AddChild(node.ManualCookingSupply || node.ManualFishingBait || node.ManualThievingFood ||
                    huntingSetup is not null && activity is not null ? WrappedText(note) : TruncatedText(note, 12));
            if (node.MiningLogs is { RequiresManualReplenishment: true } logUse)
            {
                var instruction = logUse.Shortage switch
                {
                    > 0 => $"Obtain {logUse.Shortage:N0} more.",
                    null => "Bank stock unavailable.",
                    _ => "Mining pauses when equipped logs run out."
                };
                var supplyNote = WrappedText(instruction);
                if (logUse.NeedsExternalSupply)
                    supplyNote.AddThemeColorOverride("font_color", Insufficient);
                labels.AddChild(supplyNote);
            }
            if (node.Lockpicks is { RequiresManualReplenishment: true } picks)
            {
                if (chestKey is not null)
                {
                    if (picks.Shortage != 0)
                    {
                        var shortageNote = WrappedText(picks.Shortage is { } missing
                            ? $"{missing:N0} more required." : "Bank stock unknown.");
                        shortageNote.AddThemeColorOverride("font_color", Insufficient);
                        labels.AddChild(shortageNote);
                    }
                    if (picks.Equipped == 0) labels.AddChild(WrappedText("Equip Lockpicks to open the chest."));
                }
                else if (picks.NeedsExternalSupply)
                {
                    var supplyNote = WrappedText(picks.Shortage switch
                    {
                        > 0 => $"Obtain {picks.Shortage:N0} more.",
                        null => "Bank stock unavailable.",
                        _ => ""
                    });
                    if (picks.NeedsExternalSupply)
                        supplyNote.AddThemeColorOverride("font_color", Insufficient);
                    labels.AddChild(supplyNote);
                }
            }
            if (!chestSource && node.SelectedRoute?.Kind != UpgradeRouteKind.Combat)
                AddRoutePrerequisites(game, upgrade, labels, node);

            var chestPicks = chestKey is not null && node.Lockpicks is not null;
            var required = Quantity(node.RequiredQuantity, compact: !wholeRoute);
            var quantities = Text($"{Quantity(stock, compact: !wholeRoute)} / {required}", 13, bold: true);
            quantities.HorizontalAlignment = HorizontalAlignment.Right;
            var rowHeading = showOwned && node.Kind == ProductionMaterialKind.Item ? quantityHeading :
                ProductionPlanLabels.MaterialQuantityHeading(estimatedQuantities || chestPicks);
            quantities.TooltipText = $"{rowHeading}: {Quantity(stock)} / {Quantity(node.RequiredQuantity)}";
            if (!wholeRoute)
                quantities.TooltipText += "\n" +
                (node.MiningLogs is not null
                    ? "One log is used per hit. Mining stops when equipped logs run out, and the rock keeps its progress."
                    : node.Lockpicks is not null ? "Lockpicks can be used on successful and failed attempts."
                    : "Available stock reflects earlier allocations and applicable surplus from preparation.");
            quantities.MouseFilter = Control.MouseFilterEnum.Pass;
            var quantityRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End, MouseFilter = Control.MouseFilterEnum.Pass };
            quantityRow.AddThemeConstantOverride("separation", 8);
            quantityRow.AddChild(quantities);
            var availability = new TextureRect
            {
                CustomMinimumSize = new Vector2(12, 12), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, MouseFilter = Control.MouseFilterEnum.Ignore
            };
            if (displayedShortage is { } shortage)
            {
                quantities.AddThemeColorOverride("font_color", shortage == 0 ? Sufficient : Insufficient);
                availability.Texture = shortage == 0 ? _stockSufficientIcon : _stockShortIcon;
            }
            if (!wholeRoute)
                quantities.TooltipText += displayedShortage switch
                {
                    0 => "\nAllocated stock covers this requirement.",
                    > 0 => "\nAllocated stock is short.",
                    _ => "\nStock or requirement is unknown."
                };
            if (showQuantities && showOwned && node.Kind == ProductionMaterialKind.Item)
            {
                var fallbackIcon = new Label { CustomMinimumSize = new Vector2(12, 12),
                    HorizontalAlignment = HorizontalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
                quantityRow.AddChild(availability);
                quantityRow.AddChild(fallbackIcon);
                void UpdateOwned()
                {
                    decimal? owned = items?.TryGetObjectById(node.Id, out var nativeItem) == true
                        ? bank?.Inventory.GetQuantity(nativeItem) : null;
                    var (available, shortage) = wholeRoute ? ProductionPlanLabels.ChecklistAvailability(owned, node.RequiredQuantity)
                        : (owned, ProductionPlanLabels.OwnedMaterialShortage(owned, node.RequiredQuantity));
                    quantities.Text = $"{Quantity(available, compact: !wholeRoute)} / {required}";
                    quantities.RemoveThemeColorOverride("font_color");
                    if (shortage is not null)
                        quantities.AddThemeColorOverride("font_color", shortage == 0 ? Sufficient : Insufficient);
                    availability.Texture = shortage switch { 0 => _stockSufficientIcon, > 0 => _stockShortIcon, _ => null };
                    availability.Visible = availability.Texture is not null;
                    fallbackIcon.Visible = !availability.Visible;
                    fallbackIcon.Text = shortage switch { 0 => "✓", > 0 => "×", _ => "·" };
                    quantities.TooltipText = $"{rowHeading}: {Quantity(available)} / {Quantity(node.RequiredQuantity)}";
                    if (!wholeRoute && showBankExclusion)
                        quantities.TooltipText += "\n" + ProductionPlanLabels.BankedMaterialsExcluded;
                }
                _ownedMaterialUpdates.Add(UpdateOwned);
                UpdateOwned();
            }
            else if (availability.Texture is not null || !showQuantities)
                quantityRow.AddChild(availability);
            else
                quantityRow.AddChild(new Label { Text = displayedShortage switch { 0 => "✓", > 0 => "×", _ => "·" },
                    CustomMinimumSize = new Vector2(12, 12), HorizontalAlignment = HorizontalAlignment.Center,
                    MouseFilter = Control.MouseFilterEnum.Ignore });
            if (chestPicks)
            {
                var amounts = new VBoxContainer();
                var heading = Text(rowHeading, 11);
                heading.HorizontalAlignment = HorizontalAlignment.Right;
                amounts.AddChild(heading);
                amounts.AddChild(quantityRow);
                row.AddChild(amounts);
            }
            else
            {
                quantityRow.Visible = showQuantities;
                row.AddChild(quantityRow);
            }

            var children = node.Ingredients ?? [];
            var indent = new MarginContainer();
            indent.AddThemeConstantOverride("margin_left", Math.Min(depth, MaximumIndentedDepth) * DependencyIndent);
            branch.AddChild(indent);
            VBoxContainer? details = null;
            if (children.Count > 0 || sources is not null)
            {
                details = AddExpandableSection(indent, branch, name, _expandedMaterialBranches.Contains(expansionKey), expanded =>
                {
                    if (expanded)
                        _expandedMaterialBranches.Add(expansionKey);
                    else
                        _expandedMaterialBranches.Remove(expansionKey);
                    indent.QueueRedraw();
                }, row);
                details.AddThemeConstantOverride("separation", RowGap);
            }
            else
                indent.AddChild(row);
            indent.Draw += () => DrawConnectors(indent, depth, continuingLanes, hasNextSibling,
                children.Count > 0 && _expandedMaterialBranches.Contains(expansionKey));
            indent.Resized += indent.QueueRedraw;
            if (sources is not null)
            {
                var acquisition = new MarginContainer();
                acquisition.AddThemeConstantOverride("margin_left", Math.Min(depth + 1, MaximumIndentedDepth + 1) * DependencyIndent + 8);
                acquisition.AddThemeConstantOverride("margin_top", 3);
                acquisition.AddThemeConstantOverride("margin_bottom", 4);
                var prerequisites = chestSource && chestKey is not null
                    ? ProductionPlanLabels.ChestAccessRequirements(node.Prerequisites, chestKey.Id, chestKey.DisplayName.GetPluralText(1))
                    : null;
                acquisition.AddChild(CreateDependencySources(game, sources, node.DependencyPath ?? path, prerequisites));
                details!.AddChild(acquisition);
            }

            // A rail remains visible through descendants when there is a later sibling at that depth.
            var childLanes = hasNextSibling && depth <= MaximumIndentedDepth
                ? continuingLanes.Append(depth).ToArray() : continuingLanes;
            for (var index = 0; index < children.Count; index++)
            {
                var child = children[index];
                var sourceStep = wholeRoute && node.Kind == child.Kind && node.Id == child.Id;
                var key = sourceStep ? $"{child.Id}:{child.RecipeId}:{child.Gathering?.ActivityId}:{child.ShopPurchase?.PurchaseId}" +
                    $":{child.PassiveAcquisitionSource}:{child.UntimedAcquisitionSource}:{child.SelectedRoute?.Key}"
                    : wholeRoute ? $"{child.Kind}:{child.Id}" : $"{index}:{child.Id}";
                AddMaterial(details!, child, depth + 1, childLanes, index + 1 < children.Count,
                    $"{path}/{node.RecipeId ?? node.Gathering?.ActivityId ?? node.ShopPurchase?.PurchaseId}/{child.Id}",
                    $"{expansionKey}/{key}", sourceStep);
            }
        }

    }

    private void AddRoutePrerequisites(Game game, bool upgrade, VBoxContainer labels, ProductionChainNode node, bool separateEquipRequirements = false)
    {
        if (node.UsesBaseStats)
            labels.AddChild(WrappedText("Base estimate · Bonuses aren’t included."));
        if (!node.IsLocked && !node.IsAcquisitionBlocked)
            return;

        AddPrerequisiteRows(game, labels, node.Prerequisites, node.IsAcquisitionBlocked
            ? node.Prerequisites.Count > 0 ? "One way to obtain this requires:" : "No known way to obtain this yet."
            : separateEquipRequirements ? node.Prerequisites.Count > 0
                ? upgrade ? "Upgrade requirements" : "Acquisition requirements"
                : upgrade ? "Upgrade requirements unavailable." : "Acquisition requirements unavailable."
            : node.Prerequisites.Count > 0 ? "Locked · Unmet requirements." : "Locked · Requirements unavailable.");
    }

    private void AddMiningPotionPhases(Game game, MiningRewardPhases phases, VBoxContainer? destination = null)
    {
        var supply = game.Data.GetDataRegistryOutput<Item>()?.TryGetObjectById(phases.ItemId, out var item) == true
            ? item.DisplayName.GetPluralText(1) : "equipped consumable";
        (destination ?? _breakdown).AddChild(WrappedText($"With {supply} · {ProductionPlanLabels.Duration(phases.Equipped)}"));
        (destination ?? _breakdown).AddChild(WrappedText($"After potion depletion · {ProductionPlanLabels.Duration(phases.AfterDepletion)}"));
    }
    private Control RareItemOddsHeading(string text) => InformationHeading(text, null, fontSize: 13);

    private void AddThievingLootOdds(ThievingCycle? cycle, bool commonStage = false, ThievingStageOdds? stageOdds = null,
        VBoxContainer? destination = null)
    {
        if (commonStage && stageOdds is { } stage)
        {
            foreach (var line in ProductionPlanLabels.ThievingStageOddsLines(stage, DropOdds))
                Add(line);
        }
        else if (!commonStage && cycle?.CompletionItemOdds is { } completion)
            AddOdds("Per completed heist", completion);
        else if (!commonStage && cycle?.RareItemOdds is { } odds)
        {
            if (odds.ConditionalOnSuccess != odds.PerAttempt)
                AddOdds("On success", odds.ConditionalOnSuccess);
            AddOdds(odds.ConditionalOnSuccess == odds.PerAttempt ? "Drop chance" : "Per attempt", odds.PerAttempt);
        }
        else
            Add("Effective drop odds are unavailable.");

        void Add(string text) => (destination ?? _breakdown).AddChild(destination is null
            ? RareItemOddsHeading(text) : WrappedText(text));

        void AddOdds(string heading, decimal chance)
        {
            if (destination is null)
                Add($"{heading} · {DropOdds(chance)}");
            else
                AddAcquisitionOdds(destination, heading, chance);
        }
    }

    private void RegisterDamageWarning(string message)
    {
        _damageSections[_breakdown] = message;
        UpdateDamageFooter();
    }

    private void UpdateDamageFooter()
    {
        _damageFooterText.Text = string.Join("\n", _damageSections.Values.Distinct(StringComparer.Ordinal));
        if (_boldFont is not null && _damageSections.Values.Any(warning =>
            warning is ProductionPlanLabels.ThievingLethalWarning or AgilityFiniteForecast.LethalWarning))
            _damageFooterText.AddThemeFontOverride("font", _boldFont);
        else
            _damageFooterText.RemoveThemeFontOverride("font");
        _survivalDisclaimerLabel.Visible = _damageSections.Values.Contains(AgilityDamageWarning);
        _survivalFooter.Visible = _damageSections.Count > 0;
    }

    private void ClearBreakdown()
    {
        if (_sacrificialAnvil.GetParent() == _breakdown)
            _sacrificialAnvil.Reparent(Root);
        _ownedMaterialUpdates.Clear();
        ClearChildren(_breakdown);
        _damageSections.Clear();
        UpdateDamageFooter();
    }

    private void AddPrerequisiteRows(Game game, VBoxContainer labels, IReadOnlyList<RecipeRequirement> prerequisites, string message)
    {
        var status = WrappedText(message);
        status.AddThemeColorOverride("font_color", Insufficient);
        labels.AddChild(status);
        foreach (var prerequisite in ProductionPlanLabels.ConsolidatePrerequisites(prerequisites))
        {
            var row = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            if (!prerequisite.HasInlineIcon && prerequisite.SkillId is { } skillId &&
                game.Entities.TryGetObjectById(skillId, out var skill) && skill.Icon is { } icon)
                row = RowWithIcon(icon, 16);
            var description = new RichTextLabel
            {
                Text = (prerequisite.ContinuesClause ? "or " : "") + prerequisite.Description,
                BbcodeEnabled = true, FitContent = true, ScrollActive = false,
                AutowrapMode = TextServer.AutowrapMode.WordSmart, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                MouseFilter = Control.MouseFilterEnum.Ignore
            };
            description.AddThemeColorOverride("default_color", Insufficient);
            description.AddThemeFontSizeOverride("normal_font_size", 12);
            row.AddChild(description);
            labels.AddChild(row);
        }
    }

    private static bool HasLockedSteps(ProductionChainNode node) =>
        node.IsLocked || node.Ingredients?.Any(HasLockedSteps) == true;

    private static void DrawConnectors(Control gutter, int depth, int[] continuingLanes, bool hasNextSibling, bool hasChildren)
    {
        var center = gutter.Size.Y / 2;
        var bottom = gutter.Size.Y + RowGap;
        foreach (var lane in continuingLanes)
        {
            var x = LaneCenter(lane);
            gutter.DrawLine(new Vector2(x, 0), new Vector2(x, bottom), ConnectorColor);
        }

        if (depth is > 0 and <= MaximumIndentedDepth)
        {
            var x = LaneCenter(depth);
            gutter.DrawLine(new Vector2(x, 0), new Vector2(x, hasNextSibling ? bottom : center), ConnectorColor);
            gutter.DrawLine(new Vector2(x, center), new Vector2(depth * DependencyIndent - 2, center), ConnectorColor);
        }

        if (hasChildren && depth < MaximumIndentedDepth)
        {
            var x = LaneCenter(depth + 1);
            gutter.DrawLine(new Vector2(x, center + MaterialIconSize / 2), new Vector2(x, bottom), ConnectorColor);
        }
    }

    private static float LaneCenter(int depth) => (depth - 0.5f) * DependencyIndent;

    private static string DropOdds(decimal chance)
    {
        var (percent, equivalent) = ProductionPlanLabels.DropOddsParts(chance);
        return equivalent is null ? percent : $"{percent} · {equivalent}";
    }

    private Control InformationHeading(string heading, string? tooltip, int fontSize = 12, bool bold = false,
        bool parchment = false, bool constrainTooltip = false)
    {
        var title = TruncatedText(heading, fontSize, bold: bold);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        const string infoIcon = "res://Assets/Icons/info.png";
        if (parchment)
            AddonWindow.ApplyParchmentHeading(title);
        if (string.IsNullOrWhiteSpace(tooltip))
            return title;
        if (constrainTooltip)
        {
            const float contentWidth = 340;
            var font = _breakdown.GetThemeFont("font", "TooltipLabel");
            var tooltipFontSize = _breakdown.GetThemeFontSize("font_size", "TooltipLabel");
            tooltip = ProductionPlanLabels.WrapTooltip(tooltip, line =>
                font.GetStringSize(line, fontSize: tooltipFontSize).X <= contentWidth);
        }
        if (!ResourceLoader.Exists(infoIcon) || ResourceLoader.Load<Texture2D>(infoIcon) is not { } icon)
        {
            title.TooltipText = tooltip;
            return title;
        }
        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        if (bold)
        {
            title.TextOverrunBehavior = TextServer.OverrunBehavior.NoTrimming;
            title.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        }
        row.AddThemeConstantOverride("separation", 4);
        row.AddChild(title);
        row.AddChild(new TextureRect
        {
            Texture = icon,
            CustomMinimumSize = new Vector2(14, 14),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            MouseFilter = Control.MouseFilterEnum.Stop,
            TooltipText = tooltip
        });
        if (!parchment || !title.HasThemeStyleboxOverride("normal"))
            return row;
        var banner = new PanelContainer();
        banner.AddThemeStyleboxOverride("panel", title.GetThemeStylebox("normal"));
        title.RemoveThemeStyleboxOverride("normal");
        banner.AddChild(row);
        return banner;
    }

    public void RenderHuntingDiscovery(Game game, double current, double required, bool collectables,
        IReadOnlyList<(string Label, Texture2D? Icon)> options, int selected, HuntingAnimal? animal,
        RecipeRequirementGroup? requirements)
    {
        ClearChildren(Summary);
        ClearBreakdown();
        _calculationOptions.Hide();
        Summary.AddChild(ObjectiveProgress(current, required));
        Summary.AddChild(Text(collectables ? "Collectable" : "Rare Species", 13, bold: true));
        SetOptions(_recipeSelector, options, selected, collectables ? "Select a collectable" : "Select a rare species");
        _breakdown.AddChild(BranchDivider());
        if (animal is null)
        {
            _breakdown.AddChild(WrappedText(collectables
                ? "No eligible undiscovered collectables." : "No eligible undiscovered rare species."));
            return;
        }

        _breakdown.AddChild(Text("Hunting Source", 14, bold: true));
        var row = RowWithIcon(animal.Icon, 36);
        var labels = RowLabels(row);
        labels.AddChild(NameLabel(animal.DisplayName.Text));
        if (animal.Location is { } location)
            labels.AddChild(WrappedText(location.DisplayName.Text));
        _breakdown.AddChild(row);
        if (requirements is { AreMet: false })
            AddPrerequisiteRows(game, _breakdown, requirements.GetUnmetConditions().ToArray(), "Hunting requirements");
    }

    public void AddRareObjectiveProgress(double current, double required) =>
        Summary.AddChild(ObjectiveProgress(current, required));

    private Control ObjectiveProgress(double current, double required)
    {
        var section = new VBoxContainer();
        var heading = new HBoxContainer();
        var title = Text("Objective Progress", 13);
        title.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        heading.AddChild(title);
        heading.AddChild(Text(MasteryCompletion.FormatProgress(current, required), 13, bold: true));
        section.AddChild(heading);
        section.AddChild(ForecastProgressBar(Math.Clamp(current / required, 0, 1), Sufficient));
        return section;
    }

    private static ProgressBar ForecastProgressBar(double fraction, Color color)
    {
        var bar = new ProgressBar { MinValue = 0, MaxValue = 100, Step = 0, ShowPercentage = false,
            CustomMinimumSize = new Vector2(0, 8), MouseFilter = Control.MouseFilterEnum.Pass };
        var track = new StyleBoxFlat { BgColor = new Color(0.13f, 0.12f, 0.09f) };
        track.SetCornerRadiusAll(4);
        var fill = (StyleBoxFlat)track.Duplicate();
        fill.BgColor = color;
        bar.AddThemeStyleboxOverride("background", track);
        bar.AddThemeStyleboxOverride("fill", fill);
        bar.Value = fraction * 100;
        return bar;
    }

    private void AddBankedLevelProgress(LevelProgress progress)
    {
        var section = new VBoxContainer();
        var heading = new HBoxContainer();
        var label = Text("Estimated level using banked materials", 13);
        label.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        heading.AddChild(label);
        heading.AddChild(Text(progress.BankedLevel is { } level ? (Math.Floor(level * 10) / 10).ToString("N1") : "Unavailable", 13, bold: true));
        section.AddChild(heading);
        var bar = ForecastProgressBar(progress.Fraction, new Color(0.77f, 0.64f, 0.32f));

        section.AddChild(bar);
        var endpoints = new HBoxContainer();
        var current = Text($"Current level {progress.Current}", 12);
        current.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        endpoints.AddChild(current);
        endpoints.AddChild(Text($"Target level {progress.Target}", 12));
        section.AddChild(endpoints);
        _breakdown.AddChild(section);
        _bankedLevelSection = section;
    }

    private void AddLevelRoute(Game game, IReadOnlyList<ProductionPlanLabels.LevelRouteRow> route,
        string singular = "action", string plural = "actions", bool showBankExclusion = true, bool showMaterials = true,
        Func<ProductionPlanLabels.LevelRouteRow, Action<VBoxContainer>?>? stageDetails = null)
    {
        _breakdown.AddChild(InformationHeading("Suggested Route", null, fontSize: 14, bold: true, parchment: true));
        for (var index = 0; index < route.Count; index++)
        {
            if (index > 0)
                _breakdown.AddChild(MaterialBranchDivider(_breakdown));
            var stage = route[index];
            var title = stage.Range is null ? stage.Method : $"{stage.Range} · {stage.Method}";
            var summary = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            summary.AddChild(WrappedText(title));
            if (stage.Actions != 0 || stage.Method != "Preparation")
                summary.AddChild(Text($"Est. {stage.Actions:N0} {(stage.Actions == 1 ? singular : plural)}", 12));
            var key = $"level:{index}:{stage.ExpansionId ?? stage.Method}";
            var addDetails = stageDetails?.Invoke(stage);
            var hasMaterials = showMaterials && stage.Materials.Count > 0;
            if (hasMaterials || stage.Duration.HasValue || !string.IsNullOrWhiteSpace(stage.Detail) || addDetails is not null)
                AddCard(title, key, summary, hasMaterials ? () => ProductionPlanLabels.ConsolidateLevelMaterials(stage.Materials) : () => [],
                    duration: stage.Duration, detail: stage.Detail, addDetails: addDetails);
            else
                _breakdown.AddChild(summary);
        }
        if (showMaterials && route.Any(stage => stage.Materials.Count > 0) &&
            ProductionPlanLabels.TotalLevelMaterialTree(route) is { Length: > 0 } totalMaterials)
        {
            _breakdown.AddChild(MaterialBranchDivider(_breakdown));
            AddCard("Total Materials", "level:total", null, () => totalMaterials, wholeRoute: true);
        }

        void AddCard(string title, string key, Control? header, Func<ProductionChainNode[]> materials, bool wholeRoute = false,
            TimeSpan? duration = null, string? detail = null, Action<VBoxContainer>? addDetails = null)
        {
            var expanded = _expandedMaterialBranches.Contains(key);
            VBoxContainer? body = null;
            var built = false;
            body = AddExpandableSection(_breakdown, _breakdown, title, expanded, Toggle, header);
            if (expanded)
                Build();

            void Toggle(bool open)
            {
                if (open)
                {
                    _expandedMaterialBranches.Add(key);
                    Build();
                }
                else
                    _expandedMaterialBranches.Remove(key);
            }

            void Build()
            {
                if (built)
                    return;
                built = true;
                var indent = new MarginContainer();
                indent.AddThemeConstantOverride("margin_left", DependencyIndent);
                var rows = new VBoxContainer();
                rows.AddThemeConstantOverride("separation", RowGap);
                indent.AddChild(rows);
                body!.AddChild(indent);
                if (detail is not null)
                    rows.AddChild(WrappedText(detail));
                var entries = showMaterials ? materials() : [];
                if (entries.Length > 0)
                    RenderMaterialRows(game, rows, entries, true, !UseBankedMaterials, key, wholeRoute: wholeRoute,
                        showBankExclusion: showBankExclusion);
                else if (duration is { } time)
                    rows.AddChild(WrappedText($"Est. time: {ProductionPlanLabels.Duration(time)}"));
                addDetails?.Invoke(rows);
            }
        }
    }

    private VBoxContainer AddRecommendedRoute(int stepCount) =>
        AddExpandableSection(_breakdown, _breakdown, ProductionPlanLabels.LevelRouteHeading(stepCount),
            _recommendedRouteExpanded, expanded => _recommendedRouteExpanded = expanded);

    private static VBoxContainer AddExpandableSection(Container headerParent, Container bodyParent, string heading,
        bool initiallyExpanded, Action<bool> expansionChanged, Control? header = null)
    {
        var rows = new VBoxContainer();
        var toggle = new Button { ToggleMode = true, Alignment = HorizontalAlignment.Left };
        var neutral = new StyleBoxFlat { BgColor = new Color(0.12f, 0.10f, 0.09f, 0.94f) };
        neutral.SetCornerRadiusAll(4);
        neutral.SetContentMarginAll(6);
        headerParent.AddChild(toggle);
        bodyParent.AddChild(rows);
        if (header is not null)
        {
            var content = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Pass };
            content.AddThemeConstantOverride("margin_left", 22);
            content.AddThemeConstantOverride("margin_right", 8);
            content.AddThemeConstantOverride("margin_top", 6);
            content.AddThemeConstantOverride("margin_bottom", 6);
            header.MouseFilter = Control.MouseFilterEnum.Pass;
            toggle.AddChild(content);
            content.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            content.AddChild(header);
            content.MinimumSizeChanged += FitHeader;
            toggle.AccessibilityName = heading;
            FitHeader();

            void FitHeader() => toggle.CustomMinimumSize = content.GetCombinedMinimumSize();
        }
        var gold = toggle.GetThemeStylebox("pressed");
        toggle.SetPressedNoSignal(initiallyExpanded);
        SetExpanded(initiallyExpanded);
        toggle.Toggled += expanded =>
        {
            SetExpanded(expanded);
            expansionChanged(expanded);
        };
        return rows;

        void SetExpanded(bool expanded)
        {
            rows.Visible = expanded;
            toggle.AddThemeStyleboxOverride("normal", expanded ? gold : neutral);
            toggle.AddThemeStyleboxOverride("hover", expanded ? gold : neutral);
            toggle.AddThemeStyleboxOverride("hover_pressed", expanded ? gold : neutral);
            var arrow = expanded ? "▾" : "▸";
            toggle.Text = header is null ? $"{arrow}  {heading}" : arrow;
        }
    }
    private static Texture2D? LoadAvailabilityIcon(string path) => ResourceLoader.Exists(path) ? ResourceLoader.Load<Texture2D>(path) : null;

    private void AddTimings(ProductionPlanLabels.TimingSummary timing, TimeSpan? production, bool gathering, string? completionTooltip,
        bool preparationOnly = false, bool huntingPreparation = false, string? gatheringPreparation = null)
    {
        var grid = new GridContainer { Columns = 1 };
        grid.AddThemeConstantOverride("h_separation", 6);
        grid.AddThemeConstantOverride("v_separation", 4);
        var preparationActivity = huntingPreparation ? "Hunting" : gatheringPreparation;
        var showTotal = preparationActivity is not null || !preparationOnly && !gathering && (timing.Preparation is not null || timing.Total is not null);
        if (preparationActivity is not null)
            AddTiming("Preparation", timing.Preparation, useCompletionTooltip: false);
        else if (!gathering && timing.Preparation is { } preparation)
            AddTiming(timing.Partial ? "Known preparation" : "Preparation", preparation);
        if (!preparationOnly)
            AddTiming(preparationActivity ?? (gathering ? "Est. Completion Time" : "Production"), production,
                !gathering && !showTotal ? ProductionPlanLabels.TooltipParagraphs(completionTooltip, timing.ExclusionNote) : null,
                useCompletionTooltip: preparationActivity is null);
        if (showTotal)
            AddTiming(timing.TotalHeading, timing.Total, ProductionPlanLabels.TooltipParagraphs(completionTooltip, timing.TotalTooltip));
        var cardCount = grid.GetChildCount();
        grid.Resized += () =>
        {
            var columns = grid.Size.X >= TimingRowWidth ? cardCount : 1;
            if (grid.Columns != columns)
                grid.Columns = columns;
        };
        _breakdown.AddChild(grid);

        void AddTiming(string heading, TimeSpan? duration, string? durationTooltip = null, bool useCompletionTooltip = true)
        {
            var card = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            var style = new StyleBoxFlat { BgColor = new Color(0.12f, 0.10f, 0.09f, 0.94f) };
            style.SetCornerRadiusAll(4);
            style.SetContentMarginAll(6);
            card.AddThemeStyleboxOverride("panel", style);
            var labels = new VBoxContainer();
            labels.AddThemeConstantOverride("separation", 1);
            labels.AddChild(InformationHeading(heading, null));
            labels.AddChild(InformationHeading(ProductionPlanLabels.Duration(duration),
                durationTooltip ?? (useCompletionTooltip ? completionTooltip : null), fontSize: 15, bold: true, constrainTooltip: true));
            card.AddChild(labels);
            grid.AddChild(card);
        }
    }

    private static HBoxContainer RowWithIcon(Texture2D? texture, float size)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 6);
        row.AddChild(new TextureRect
        {
            Texture = texture,
            CustomMinimumSize = new Vector2(size, size),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            MouseFilter = Control.MouseFilterEnum.Ignore
        });
        return row;
    }

    private static VBoxContainer RowLabels(HBoxContainer row)
    {
        var labels = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter
        };
        labels.AddThemeConstantOverride("separation", 0);
        row.AddChild(labels);
        return labels;
    }

    private static ColorRect BranchDivider(float opacity = 0.58f) => new()
    {
        Color = new Color(0.62f, 0.49f, 0.35f, opacity),
        CustomMinimumSize = new Vector2(0, 1),
        MouseFilter = Control.MouseFilterEnum.Ignore
    };

    private static Control MaterialBranchDivider(Control themeOwner)
    {
        const string themeType = nameof(HSeparator);
        var native = themeOwner.GetThemeStylebox("separator", themeType) as StyleBoxLine;
        var thickness = Math.Max(1, native?.Thickness ?? 1);
        var color = native?.Color ?? ConnectorColor;
        return ViewportAlignedDivider(color, thickness, Math.Max(thickness, themeOwner.GetThemeConstant("separation", themeType)));
    }

    private static Control ViewportAlignedDivider(Color color, int thickness, int minimumHeight)
    {
        var divider = new Control
        {
            CustomMinimumSize = new Vector2(0, minimumHeight),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        Rect2 bounds = default;
        SceneTree? tree = null;
        divider.TreeEntered += () =>
        {
            tree = divider.GetTree();
            tree.ProcessFrame += RefreshStroke;
        };
        divider.TreeExiting += () =>
        {
            if (tree is not null)
                tree.ProcessFrame -= RefreshStroke;
            tree = null;
        };
        divider.Resized += RefreshStroke;
        divider.Draw += () =>
        {
            bounds = StrokeBounds();
            if (bounds.HasArea())
                divider.DrawRect(bounds, color);
        };
        return divider;

        void RefreshStroke()
        {
            if (!divider.IsVisibleInTree())
                return;
            var next = StrokeBounds();
            if (bounds == next)
                return;
            bounds = next;
            divider.QueueRedraw();
        }

        Rect2 StrokeBounds()
        {
            // Align in the viewport receiving the clip, including canvas stretch. Window
            // placement, scrolling and container relayout can change this without resizing the divider.
            var viewport = divider.GetViewportTransform() * divider.GetGlobalTransform();
            var scale = viewport.Y.Y;
            if (!(scale > 0) || !float.IsFinite(scale))
                return default;
            var (top, height) = ProductionPlanLabels.MaterialDividerStroke(divider.Size.Y / 2, viewport.Origin.Y, scale, thickness);
            return new Rect2(0, top, divider.Size.X, height);
        }
    }

    private Label NameLabel(string value) => TruncatedText(value, 14, bold: true);

    private Label WrappedText(string value)
    {
        var label = Text(value, 12);
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        return label;
    }

    private Label TruncatedText(string value, int fontSize, bool bold = false)
    {
        var label = Text(value, fontSize, bold);
        label.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        label.TooltipText = value;
        label.MouseFilter = Control.MouseFilterEnum.Pass;
        return label;
    }

    private Label Text(string value, int fontSize, bool bold = false)
    {
        var label = new Label { Text = value };
        label.AddThemeFontSizeOverride("font_size", fontSize);
        if (bold && _boldFont is not null)
            label.AddThemeFontOverride("font", _boldFont);
        return label;
    }

    private static string Quantity(decimal? value, bool compact = false)
    {
        if (value is not { } quantity)
            return "—";

        var whole = decimal.Ceiling(quantity);
        return whole.ToString(compact && whole >= 1_000_000_000 ? "0.##E+0" : "N0");
    }

}
