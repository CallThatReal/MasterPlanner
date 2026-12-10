// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using GamesByMalcs.Melvor2;
using Godot;
using MelvorModLoader;

namespace MasterPlanner.GameIntegration;

internal enum CharacterState { Loaded, Unloaded, Offline, Unavailable }

internal sealed class CharacterMonitor(ModContext context, Action<Game?, Game?> onChange,
    Action<Game?, CharacterState> onRefresh)
{
    internal const ulong PlanRefreshIntervalMilliseconds = 30_000;

    private Game? _loadedGame;
    private bool _accessFailureLogged;

    public void Start(string timerName)
    {
        // Loader frame callbacks pause during offline progression. This timer can still suspend the UI.
        var timer = new Timer
        {
            Name = timerName,
            ProcessMode = Node.ProcessModeEnum.Always,
            WaitTime = 0.25,
            Autostart = true
        };
        timer.Timeout += Refresh;
        context.Tree.Root.AddChild(timer);
    }

    public void Refresh()
    {
        if (GameAccess.IsComputingOffline)
        {
            onRefresh(null, CharacterState.Offline);
            return;
        }

        try
        {
            var game = GameAccess.CurrentGame;
            var loaded = game is { IsSaveLoaded: true } ? game : null;
            TrackCharacter(loaded);
            onRefresh(loaded, loaded is null ? CharacterState.Unloaded : CharacterState.Loaded);
        }
        catch (MissingMemberException ex)
        {
            TrackCharacter(null);
            onRefresh(null, CharacterState.Unavailable);
            if (!_accessFailureLogged)
            {
                context.Log($"[WARNING] Character data unavailable: {ex.Message}");
                _accessFailureLogged = true;
            }
        }
    }

    private void TrackCharacter(Game? game)
    {
        if (ReferenceEquals(_loadedGame, game))
            return;

        var previous = _loadedGame;
        _loadedGame = game;
        onChange(previous, game);
    }
}
