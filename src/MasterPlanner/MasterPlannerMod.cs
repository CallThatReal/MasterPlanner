// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using MelvorModLoader;
using MasterPlanner.GameIntegration;

namespace MasterPlanner;

public sealed class MasterPlannerMod : IMod
{
    public void OnLoad(ModContext context)
    {
        var plan = new MasteryPlan(context);
        var astrology = new AstrologyNodeTiming(context);
        astrology.Start();
        var thieving = new ThievingSessionWindow(context);
        thieving.Start();
        var monitor = new CharacterMonitor(context, (_, _) =>
        {
            NativeResourceCatalog.Invalidate();
            plan.Clear();
            thieving.Close();
        }, (game, state) =>
        {
            astrology.Refresh(state == CharacterState.Loaded);
            thieving.Refresh(state == CharacterState.Loaded);
            switch (state)
            {
                case CharacterState.Loaded:
                    plan.Refresh(game);
                    break;
                case CharacterState.Offline:
                    NativeResourceCatalog.Invalidate();
                    plan.Suspend();
                    break;
                default:
                    plan.Clear();
                    break;
            }
        });
        monitor.Start("MasterPlannerRefresh");
        context.Log("Mastery Plan integration initialized for item-gained, Beastcrafting step, Cooking, artisan recipe creation, tagged Runecrafting, Herblore brewing, and Firemaking objectives.");
    }
}
