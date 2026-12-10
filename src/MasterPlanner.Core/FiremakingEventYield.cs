// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;

namespace MasterPlanner.Core;

public static class FiremakingEventYield
{
    public static (int Quantity, double Milliseconds)? Read(double interval, double tickMilliseconds,
        int baseQuantity, double chance)
    {
        if (baseQuantity <= 0 || chance is not (> 0 and <= 1) ||
            tickMilliseconds is not (> 0 and < double.PositiveInfinity) || interval < tickMilliseconds)
            return null;

        var ticks = Math.Round(interval / tickMilliseconds);
        var milliseconds = ticks * tickMilliseconds;
        // The game multiplies by the timer's wait in seconds, then truncates.
        var quantity = Math.Truncate(baseQuantity * (milliseconds / 1000));
        return ticks is >= 1 and <= int.MaxValue && milliseconds <= int.MaxValue && quantity <= int.MaxValue
            ? (Math.Max(1, (int)quantity), milliseconds) : null;
    }
}
