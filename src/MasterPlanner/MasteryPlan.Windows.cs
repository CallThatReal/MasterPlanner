// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using System.Collections.Generic;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Components.MasteryGuild;
using Godot;
using MelvorModLoader;
using MasterPlanner.GameIntegration;

namespace MasterPlanner;

internal sealed partial class MasteryPlan
{
    private readonly MasteryPlan? _windowOwner;
    private readonly List<MasteryPlan> _openPlanners = [];
    private readonly Dictionary<AddonWindow.SizeProfile, (Vector2 Size, bool WidthCustomized, bool ManuallySized)> _windowSizes = new();
    private MasteryPlan? _activePlanner;

    private MasteryPlan(ModContext context, MasteryPlan owner) : this(context)
    {
        _windowOwner = owner;
        _recipeSelection = owner._recipeSelection;
        _smithingAnvilChoices = owner._smithingAnvilChoices;
        _agilityArenaChoices = owner._agilityArenaChoices;
        _retainedHuntingMethods = owner._retainedHuntingMethods;
    }

    private void OpenPlanner(Game game, ActiveMasteryGuildTask task, string id, Objective objective)
    {
        var existing = _openPlanners.Find(planner => planner._selection is { } selection &&
            ReferenceEquals(selection.Game, game) && ReferenceEquals(selection.Task, task));
        if (existing?._window is { Visible: true } window)
        {
            window.Restore();
            return;
        }

        var planner = _activePlanner;
        if (planner is null)
        {
            planner = new MasteryPlan(context, this);
            _openPlanners.Add(planner);
            _activePlanner = planner;
        }

        planner.OpenObjective(game, task, id, objective);
        if (planner._window?.Visible != true)
            RemovePlanner(planner);
    }

    private void OnPlannerClosed()
    {
        ResetPlan();
        _windowOwner?.RemovePlanner(this);
    }

    private void RemovePlanner(MasteryPlan planner)
    {
        if (!_openPlanners.Remove(planner))
            return;
        if (ReferenceEquals(_activePlanner, planner))
            _activePlanner = null;
        planner._window?.DisposeWindow();
        ArrangeDockedPlanners();
    }

    private void OnPlannerMinimized(MasteryPlan planner, bool minimized)
    {
        if (minimized)
        {
            if (ReferenceEquals(_activePlanner, planner))
                _activePlanner = null;
        }
        else
        {
            _activePlanner?._window?.Minimize();
            _activePlanner = planner;
        }
        ArrangeDockedPlanners();
    }

    private Control[] _nativeDockBoundaries = [];
    private Node? _dockGameView;

    private void ArrangeDockedPlanners()
    {
        const float edge = 12;
        const float gap = 6;
        var first = _openPlanners.Find(planner => planner._window is
            { Visible: true, IsMinimized: true, IsManuallyDocked: false })?._window;
        if (first is null)
            return;

        var viewport = first.ViewportSize;
        var gameView = GameAccess.FindGameView();
        if (!ReferenceEquals(_dockGameView, gameView))
        {
            _dockGameView = gameView;
            var boundaries = new List<Control>();
            if (gameView is not null)
                foreach (var node in gameView.FindChildren("*", "Control", true, false))
                    if (node is Control control && control.GetType().Name is "GameSidebar" or "GameSidebarLegacy" or "GameFooter")
                        boundaries.Add(control);
            _nativeDockBoundaries = boundaries.ToArray();
        }

        var left = 0f;
        var bottom = viewport.Y;
        foreach (var control in _nativeDockBoundaries)
        {
            if (!GodotObject.IsInstanceValid(control) || !control.IsVisibleInTree())
                continue;
            var bounds = first.LocalBounds(control);
            if (control.GetType().Name == "GameFooter")
                bottom = Math.Min(bottom, bounds.Position.Y);
            else
                left = Math.Max(left, bounds.End.X);
        }

        left += edge;
        bottom -= edge;
        var x = left;
        var rowHeight = 0f;
        var slot = 0;
        var reserved = new Dictionary<int, AddonWindow>();
        foreach (var planner in _openPlanners)
            if (planner._window is { Visible: true, IsMinimized: true, IsManuallyDocked: true } moved)
                reserved.Add(moved.DockSlot, moved);

        foreach (var planner in _openPlanners)
        {
            if (planner._window is not { Visible: true, IsMinimized: true, IsManuallyDocked: false } window)
                continue;
            while (reserved.TryGetValue(slot, out var moved))
                Advance(moved, positionHeader: false);
            Advance(window, positionHeader: true);
        }

        void Advance(AddonWindow window, bool positionHeader)
        {
            var size = window.DockSize;
            if (x > left && x + size.X > viewport.X - edge)
            {
                x = left;
                bottom -= rowHeight + gap;
                rowHeight = 0;
            }
            if (positionHeader)
            {
                window.DockSlot = slot;
                window.DockAt(new Vector2(x, bottom - size.Y));
            }
            slot++;
            x += size.X + gap;
            rowHeight = Math.Max(rowHeight, size.Y);
        }
    }

    private void SetCalculationPhase(string phase)
    {
        _window?.SetCalculationPhase(phase);
        _productionView?.SetCalculationPhase(phase);
    }
}
