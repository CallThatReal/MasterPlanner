// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Entities.Thieving;
using GamesByMalcs.Melvor2.CustomControls;
using Godot;
using MasterPlanner.Core;
using MasterPlanner.GameIntegration;
using MelvorModLoader;

namespace MasterPlanner;

internal sealed class ThievingSessionWindow(ModContext context)
{
    private static readonly PropertyInfo? HistoryButton = typeof(ThievingActionView)
        .GetProperty("ViewLootHistoryButton", BindingFlags.Instance | BindingFlags.NonPublic);
    private readonly Dictionary<ThievingActionView, Button?> _views = [];
    private AddonWindow? _window;
    private ProductionPlanView? _plan;
    private OptionButton? _selector;
    private Label? _location;
    private SpinBox? _hours;
    private SpinBox? _minutes;
    private ThievingRecipe[] _recipes = [];
    private Game? _game;
    private ThievingEntity? _skill;
    private ThievingLocation? _openedLocation;
    private ThievingActionView? _sourceView;
    private static readonly PropertyInfo? BoundRecipe = typeof(ThievingRecipeView)
        .GetProperty("Active", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly PropertyInfo? NativeSuccess = typeof(ThievingRecipeView)
        .GetProperty("SuccessChance", BindingFlags.Instance | BindingFlags.NonPublic);
    private CancellationTokenSource? _cancellation;
    private IEnumerator<ProductionPlanRequest?>? _capture;
    private Task<Session>? _work;
    private Session? _pending;
    private bool _polling;
    private bool _warned;
    private bool _queued;
    private ulong _nextForecastCheck;
    private readonly Dictionary<string, string> _manualTargets = new(StringComparer.Ordinal);
    private string[] _equipment = [];

    private sealed record Session(ThievingTraining.Result Result, ThievingTraining.Food Food, bool Gold, double OpeningSuccess,
        IReadOnlyList<ProductionChainNode> Supplies, TimeSpan Preparation, bool Partial);

    internal void Start()
    {
        context.Tree.NodeAdded += Added;
        context.Tree.NodeRemoved += Removed;
        Visit(context.Tree.Root);

        void Visit(Node node)
        {
            Added(node);
            foreach (var child in node.GetChildren())
                Visit(child);
        }
    }

    private void Added(Node node)
    {
        if (node is not ThievingActionView view || !_views.TryAdd(view, null))
            return;
        Callable.From(() => Attach(view)).CallDeferred();
    }

    private void Removed(Node node)
    {
        if (node is ThievingActionView view && _views.Remove(view, out var button) && GodotObject.IsInstanceValid(button))
        {
            button!.Hide();
            button.QueueFree();
        }
    }

    private void Attach(ThievingActionView view)
    {
        if (!GodotObject.IsInstanceValid(view) || !_views.TryGetValue(view, out var present) || present is not null)
            return;
        var anchor = HistoryButton?.GetValue(view) as PanelButtonContainer ??
            view.FindChild("ViewLootHistoryButton", recursive: true, owned: false) as PanelButtonContainer;
        if (anchor?.GetParent() is not Control row)
        {
            if (!_warned)
            {
                context.Log("[WARNING] Thieving Loot History toolbar unavailable. Session button was not added.");
                _warned = true;
            }
            return;
        }
        var button = new Button
        {
            Name = "MasterPlannerThievingSession",
            TooltipText = "Plan Thieving Session",
            Theme = AddonWindow.CreateTooltipTheme(anchor.Theme ?? ThemeDB.GetProjectTheme()),
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            FocusMode = Control.FocusModeEnum.None,
            TopLevel = true
        };
        foreach (var (style, property) in new[] { ("normal", "NormalStyle"), ("hover", "HoverStyle"), ("pressed", "PressedStyle") })
        {
            if (typeof(PanelButtonContainer).GetProperty(property, BindingFlags.Instance | BindingFlags.NonPublic)
                ?.GetValue(anchor) is StyleBox nativeStyle)
                button.AddThemeStyleboxOverride(style, nativeStyle);
        }
        var icon = new TextureRect
        {
            Texture = ResourceLoader.Load<Texture2D>("res://Assets/Icons/TimeInterval_48.png"),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        button.AddChild(icon);
        icon.SetAnchorsPreset(Control.LayoutPreset.Center);
        icon.OffsetLeft = icon.OffsetTop = -8;
        icon.OffsetRight = icon.OffsetBottom = 8;
        anchor.AddChild(button);
        anchor.ItemRectChanged += Align;
        anchor.VisibilityChanged += Align;
        row.ItemRectChanged += Align;
        button.TreeExiting += () =>
        {
            if (GodotObject.IsInstanceValid(anchor))
            {
                anchor.ItemRectChanged -= Align;
                anchor.VisibilityChanged -= Align;
            }
            if (GodotObject.IsInstanceValid(row))
                row.ItemRectChanged -= Align;
        };
        Align();

        void Align()
        {
            if (!GodotObject.IsInstanceValid(button) || !GodotObject.IsInstanceValid(anchor) || !anchor.IsInsideTree())
                return;
            var height = Math.Max(anchor.Size.Y, anchor.GetCombinedMinimumSize().Y);
            button.CustomMinimumSize = new Vector2(height, height);
            button.Size = button.CustomMinimumSize;
            var separation = row.GetThemeConstant("separation", nameof(HBoxContainer));
            button.GlobalPosition = anchor.GlobalPosition + new Vector2(anchor.Size.X + separation, (anchor.Size.Y - height) / 2);
            button.Visible = anchor.IsVisibleInTree();
        }
        button.Pressed += () => Open(view);
        _views[view] = button;
    }

    internal void Refresh(bool loaded)
    {
        if (!loaded)
        {
            _window?.Hide();
            return;
        }
        foreach (var (view, button) in _views.ToArray())
            if (button is null && view.IsVisibleInTree())
                Attach(view);
        if (_window is not { Visible: true, OpeningPending: false } || _skill is not { } skill)
            return;
        if (SyncTargets(skill) || (!_polling && Time.GetTicksMsec() >= _nextForecastCheck))
            QueueForecast();
    }

    internal void Close()
    {
        Stop();
        _window?.Hide();
        _game = null;
        _skill = null;
        _openedLocation = null;
        _recipes = [];
        _equipment = [];
        _manualTargets.Clear();
    }

    private void Open(ThievingActionView view)
    {
        if (GameAccess.IsComputingOffline || GameAccess.CurrentGame is not { IsSaveLoaded: true } game ||
            !game.Entities.TryGetObjectById("MelvorBase:Thieving", out var entity) || entity is not ThievingEntity skill)
            return;
        var location = skill.Action.SelectedCategory?.Data;
        if (location is null || _window?.Visible == true && ReferenceEquals(_openedLocation, location))
            return;
        _game = game;
        _skill = skill;
        _sourceView = view;
        if (_window is null)
            CreateWindow();
        var window = _window!;
        Stop();
        if (!window.Visible)
            context.Tree.ProcessFrame += RefreshOpeningSuccess;
        window.ShowCalculating();
        window.RunAfterOpeningFrame(() =>
        {
            if (!Current())
            {
                window.Hide();
                return;
            }

            SyncTargets(skill, restoreDefault: true);
            window.ShowContent();
            window.SetRefreshEnabled(true);
            QueueForecast();
        });
    }

    private void CreateWindow()
    {
        _plan = new ProductionPlanView();
        var content = new VBoxContainer();
        _selector = new OptionButton { FitToLongestItem = false, TooltipText = "Select a Thieving target" };
        ProductionPlanView.StyleThievingSessionSelector(_selector);
        _selector.ItemSelected += index =>
        {
            if (_openedLocation is { } location && index >= 0 && index < _recipes.Length)
                _manualTargets[location.Id] = _recipes[index].Id;
            QueueForecast();
        };
        content.AddChild(_selector);
        _location = new Label();
        content.AddChild(_location);
        var duration = new HBoxContainer();
        duration.AddChild(new Label { Text = "Duration", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
        _hours = DurationInput(99, 8, " h");
        _minutes = DurationInput(59, 0, " min");
        duration.AddChild(_hours);
        duration.AddChild(_minutes);
        content.AddChild(duration);
        content.AddChild(_plan.Root);
        _window = new AddonWindow(context.Tree.Root, "MasterPlannerThievingSessionWindow", "Thieving Session",
            new Vector2(475, 445), 3, fitTitle: true, refresh: QueueForecast, content: content);
        _window.Closed += () =>
        {
            Stop();
            context.Tree.ProcessFrame -= RefreshOpeningSuccess;
        };
    }

    private SpinBox DurationInput(int maximum, int initial, string suffix)
    {
        var input = new SpinBox { MinValue = 0, MaxValue = maximum, Step = 1, Value = initial };
        if (input.HasMethod("set_format"))
            input.Set("format", $"%s{suffix}");
        else
            input.Set("suffix", suffix);
        input.ValueChanged += _ => QueueForecast();
        return input;
    }

    private bool SyncTargets(ThievingEntity skill, bool restoreDefault = false)
    {
        var location = skill.Action.SelectedCategory?.Data;
        var equipment = EffectiveArtisanRecipeReader.ReadConsumableSlots(skill.Toolbelt)
            .Select(slot => slot.Equipped?.Item.Id is { } id ? $"{id}:{slot.Quantity > 0}" : "")
            .Append(skill.Food.SelectedFood?.Item.Id ?? "").ToArray();
        var recipes = ThievingReader.Eligible(skill.Action).Where(recipe => location is not null &&
            ReferenceEquals(recipe.Category, location) && recipe.Stages == 1 &&
            recipe.RecipeType.Id is ("MelvorBase:NPC" or "MelvorBase:Stall" or "MelvorBase:Chest") &&
            ThievingReader.ReadSourceRequirements(recipe)?.AreMet != false &&
            skill.Action.ActiveRecipes.ContainsKey(recipe)).ToArray();
        var changed = !ReferenceEquals(location, _openedLocation) || !_recipes.SequenceEqual(recipes);
        var equipmentChanged = !_equipment.SequenceEqual(equipment);
        _equipment = equipment;
        if (!changed && !restoreDefault)
            return equipmentChanged;

        _openedLocation = location;
        _recipes = recipes;
        var remembered = location is null ? null : _manualTargets.GetValueOrDefault(location.Id);
        var index = ProductionPlanLabels.ThievingSessionTargetIndex(recipes.Select(recipe => recipe.Id).ToArray(),
            remembered, skill.Action.CurrentRecipe?.Recipe.Id);
        ProductionPlanView.SetThievingSessionTargets(_selector!, recipes, index);
        _nativeSuccessLabel = null;
        return true;
    }

    private GamesByMalcs.Melvor2.Localization.DoubleFormattedRichTextLabel? _nativeSuccessLabel;

    private void BindOpeningSuccess(ActiveThievingRecipe recipe)
    {
        _nativeSuccessLabel = null;
        if (!GodotObject.IsInstanceValid(_sourceView))
            return;
        foreach (var node in _sourceView!.FindChildren("*", "", true, false))
            if (node is ThievingRecipeView row && ReferenceEquals(BoundRecipe?.GetValue(row), recipe))
            {
                _nativeSuccessLabel = NativeSuccess?.GetValue(row) as GamesByMalcs.Melvor2.Localization.DoubleFormattedRichTextLabel;
                break;
            }
    }

    private void RefreshOpeningSuccess()
    {
        if (_window?.OpeningPending == true || !Current() || _skill is not { } skill || _selector?.Selected is not >= 0 ||
            _selector.Selected >= _recipes.Length ||
            !skill.Action.ActiveRecipes.TryGetValue(_recipes[_selector.Selected], out var recipe))
            return;
        _plan!.UpdateThievingOpeningSuccess(GodotObject.IsInstanceValid(_nativeSuccessLabel)
            ? _nativeSuccessLabel!.Value : skill.Action.GetSuccessChance(recipe));
    }

    private void QueueForecast()
    {
        if (_window?.OpeningPending == true)
            return;

        Stop();
        if (_queued)
            return;
        _queued = true;
        Callable.From(() =>
        {
            _queued = false;
            if (_window is { Visible: true, OpeningPending: false })
                Forecast();
        }).CallDeferred();
    }

    private void Forecast()
    {
        if (!Current() || _game is not { } game || _skill is not { } skill)
            return;
        _nextForecastCheck = Time.GetTicksMsec() + CharacterMonitor.PlanRefreshIntervalMilliseconds;
        SyncTargets(skill);
        var selected = _selector!.Selected;
        if (selected < 0 || selected >= _recipes.Length)
        {
            _location!.Text = "";
            _plan!.RenderUnavailableThievingSession();
            return;
        }
        var recipe = _recipes[selected];
        _location!.Text = recipe.Category.DisplayName.Text;
        var level = skill.Experience.Level;
        if (ThievingReader.ReadTraining(skill, recipe, level, level, gold: true) is not { } method)
        {
            _plan!.RenderUnavailableThievingSession();
            return;
        }
        var food = ThievingReader.ReadFood(skill);
        var active = skill.Action.ActiveRecipes[recipe];
        BindOpeningSuccess(active);
        var openingSuccess = skill.Action.GetSuccessChance(active);
        var duration = TimeSpan.FromMinutes(_hours!.Value * 60 + _minutes!.Value);
        var items = game.Data.GetDataRegistryOutput<GamesByMalcs.Melvor2.Data.Items.Item>();
        var bankPicks = method.Supplies.Select(supply => supply.Required &&
            items?.TryGetObjectById(supply.Id, out var item) == true
            ? (long?)skill.Food.Inventory.GetQuantity(item) : null).ToArray();
        var cancellation = new CancellationTokenSource();
        _cancellation = cancellation;
        var token = cancellation.Token;
        _work = Task.Run(() =>
        {
            var estimate = ThievingTraining.Session(method, level, food, duration.TotalMilliseconds, token);
            var supplies = new List<ProductionChainNode>();
            if (food.Id.Length > 0)
                supplies.Add(Supply(food.Id, food.Stock, estimate.Budget95, false));
            var budget = ThievingTraining.IntendedSessionSupplies(method, level, food.AddsStealth, duration.TotalMilliseconds);
            for (var index = 0; index < method.Supplies.Length; index++)
            {
                var supply = method.Supplies[index];
                var required = budget[index];
                if (required <= 0)
                    continue;
                if (supply.Required)
                {
                    var picks = new MiningLogEstimate(required, supply.Equipped, bankPicks[index]);
                    supplies.Add(Supply(supply.Id, supply.Equipped + (bankPicks[index] ?? 0), required, true)
                        with { Lockpicks = picks });
                }
                else
                    supplies.Add(Supply(supply.Id, supply.Equipped, required, true));
            }
            return new Session(estimate, food, method.Phases.All(rates => rates.Gp.HasValue), openingSuccess, supplies, TimeSpan.Zero,
                supplies.Any(supply => supply.ShortageQuantity > 0));
        }, token);
        _polling = true;
        context.Tree.ProcessFrame += Poll;
    }

    private static ProductionChainNode Supply(string id, long owned, long required, bool equipped)
    {
        var used = Math.Min(owned, required);
        return new(ProductionMaterialKind.Item, id, required, used, 0, required - used, required - used,
            null, null, null, null, null, null, [], [])
        { AvailableStock = owned, StartingStock = owned, EquippedConsumable = equipped };
    }

    private void Poll()
    {
        if (!Current())
        {
            Close();
            return;
        }
        try
        {
            if (_work is { IsCompleted: true } completed)
            {
                _work = null;
                var result = completed.GetAwaiter().GetResult();
                if (_pending is null && result.Food.Id.Length > 0 &&
                    result.Supplies.FirstOrDefault()?.ShortageQuantity > 0)
                {
                    _pending = result;
                    var target = new ProductionTarget(result.Food.Id, result.Result.Budget95);
                    _capture = ProductionPlanRequestReader.Capture(_game, target, model: CalculationModel.Expected).GetEnumerator();
                }
                else
                {
                    _plan!.RenderThievingSession(_game!, result.Result, result.Supplies, result.Food, result.Preparation,
                        result.Partial, result.Gold, result.OpeningSuccess);
                    Stop();
                }
            }
            if (_capture is null)
                return;

            var start = Stopwatch.GetTimestamp();
            do
            {
                if (!_capture.MoveNext())
                {
                    var result = _pending!;
                    _plan!.RenderThievingSession(_game!, result.Result, result.Supplies, result.Food,
                        TimeSpan.Zero, partial: true, result.Gold, result.OpeningSuccess);
                    Stop();
                    return;
                }
                if (_capture.Current is { } request)
                {
                    _capture.Dispose();
                    _capture = null;
                    var pending = _pending!;
                    var token = _cancellation!.Token;
                    _work = Task.Run(() =>
                    {
                        var preparation = ProductionChainCalculator.PrepareThievingSession(request, pending.Supplies, token);
                        return pending with { Supplies = preparation.Materials, Preparation = preparation.KnownTime,
                            Partial = preparation.Partial };
                    }, token);
                    return;
                }
            } while (Stopwatch.GetElapsedTime(start).TotalMilliseconds < 3);
        }
        catch (Exception error)
        {
            context.Log($"[WARNING] Thieving session forecast failed: {error.GetType().Name}");
            _plan!.RenderUnavailableThievingSession();
            Stop();
        }
    }

    private bool Current() => _window?.Visible == true && _game is { IsSaveLoaded: true } &&
        ReferenceEquals(_game, GameAccess.CurrentGame) && !GameAccess.IsComputingOffline;

    private void Stop()
    {
        if (_polling)
            context.Tree.ProcessFrame -= Poll;
        _polling = false;
        _capture?.Dispose();
        _capture = null;
        _cancellation?.Cancel();
        _cancellation?.Dispose();
        _cancellation = null;
        _work = null;
        _pending = null;
    }
}
