// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using System.Collections.Generic;
using System.Reflection;
using GamesByMalcs.Melvor2.Core;
using GamesByMalcs.Melvor2.Entities.Astrology;
using Godot;
using MasterPlanner.Core;
using MelvorModLoader;

namespace MasterPlanner;

internal sealed class AstrologyNodeTiming(ModContext context)
{
    private const string ClockIcon = "res://Assets/Icons/TimeInterval_48.png";
    private const string RowName = "MasterPlannerMinorNodeEta";
    private const BindingFlags NativeViewMembers = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly PropertyInfo? ActionProperty = typeof(CurrentConstellationView).GetProperty("Action", NativeViewMembers);
    private static readonly PropertyInfo? ConstellationProperty = typeof(CurrentConstellationView).GetProperty("Constellation", NativeViewMembers);
    private readonly Dictionary<CurrentConstellationView, RichTextLabel?> _views = [];
    private bool _layoutWarningLogged;

    internal void Start()
    {
        context.Tree.NodeAdded += Track;
        context.Tree.NodeRemoved += Untrack;
        TrackExisting(context.Tree.Root);
    }

    private void TrackExisting(Node node)
    {
        Track(node);
        foreach (var child in node.GetChildren())
            TrackExisting(child);
    }

    private void Track(Node node)
    {
        if (node is CurrentConstellationView view)
            _views.TryAdd(view, null);
    }

    private void Untrack(Node node)
    {
        if (node is CurrentConstellationView view && _views.Remove(view, out var row) && GodotObject.IsInstanceValid(row))
            row!.Hide();
    }

    internal void Refresh(bool loaded)
    {
        // Use the existing character refresh timer so native view bindings and queued layout updates can settle.
        foreach (var (view, currentRow) in _views)
        {
            if (!loaded || !view.IsVisibleInTree())
            {
                currentRow?.Hide();
                continue;
            }

            var row = currentRow ?? Attach(view);
            if (row is null)
                continue;
            if (currentRow is null)
                _views[view] = row;

            var text = ReadEstimate(view, row.GetThemeFontSize("normal_font_size"));
            if (text is not null && row.Text != text)
                row.Text = text;
            row.Visible = text is not null;
        }
    }

    private RichTextLabel? Attach(CurrentConstellationView view)
    {
        if (ActionProperty is null || ConstellationProperty is null ||
            view.FindChild("NextMinorNodeCost", recursive: true, owned: false) is not RichTextLabel anchor ||
            anchor.GetParent() is not VBoxContainer column)
        {
            if (!_layoutWarningLogged)
            {
                context.Log("[WARNING] Astrology Minor Nodes layout unavailable. Next-node estimate was not added.");
                _layoutWarningLogged = true;
            }
            return null;
        }

        if (column.GetNodeOrNull<RichTextLabel>(RowName) is { } existing)
            return existing;

        var row = new RichTextLabel
        {
            Name = RowName,
            BbcodeEnabled = true,
            FitContent = true,
            ScrollActive = false,
            AutowrapMode = anchor.AutowrapMode,
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            HorizontalAlignment = anchor.HorizontalAlignment,
            SizeFlagsHorizontal = anchor.SizeFlagsHorizontal
        };
        row.AddThemeFontOverride("normal_font", anchor.GetThemeFont("normal_font"));
        row.AddThemeFontOverride("bold_font", anchor.GetThemeFont("bold_font"));
        row.AddThemeFontSizeOverride("normal_font_size", anchor.GetThemeFontSize("normal_font_size"));
        row.AddThemeFontSizeOverride("bold_font_size", anchor.GetThemeFontSize("normal_font_size"));
        row.AddThemeColorOverride("default_color", new Color("#c7c7c7"));
        column.AddChild(row);
        column.MoveChild(row, anchor.GetIndex() + 1);
        return row;
    }

    private static string? ReadEstimate(CurrentConstellationView view, int fontSize)
    {
        if (ActionProperty?.GetValue(view) is not AstrologyActionComponent action ||
            ConstellationProperty?.GetValue(view) is not ActiveAstrologyConstellation constellation)
            return null;

        var definition = constellation.Constellation;
        if (constellation.MinorNodeUnlockCount >= definition.MinorNodes.Count ||
            AstrologyStudyTiming.NextMinorThreshold(constellation.AvailableMinorNodeCount,
                definition.MinorNodeUnlockKnowledge) is not { } threshold ||
            constellation.Stats.Knowledge?.Value is not { } gain ||
            constellation.Stats.Interval?.Value is not { } interval)
            return null;

        var timer = action.ActionTimer;
        int? remaining = ReferenceEquals(action.StudiedConstellation, constellation) && timer.IsRunning
            ? timer.TicksLeft
            : null;
        var duration = AstrologyStudyTiming.UntilThreshold(constellation.Knowledge,
            threshold, gain, interval, Constants.TickInterval, remaining);
        var iconSize = Math.Max(1, fontSize - 1);
        return duration is not null
            ? $"[img={iconSize}x{iconSize}]{ClockIcon}[/img] Est. time: [color=white][b]{ProductionPlanLabels.Duration(duration)}[/b][/color]"
            : null;
    }
}
