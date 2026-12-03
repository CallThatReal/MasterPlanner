// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Drawing;
using static MasterPlanner.Core.Tests.ProductionModelTests;

namespace MasterPlanner.Core.Tests;

internal static class PlanButtonLayoutTests
{
    internal static readonly (string Name, Action Run)[] Cases =
    [
        (nameof(PlanButtonReservesObjectiveWidthAboveThePercentage), PlanButtonReservesObjectiveWidthAboveThePercentage),
        (nameof(PlanButtonKeepsItsPositionOnNarrowCards), PlanButtonKeepsItsPositionOnNarrowCards),
        (nameof(PlanButtonWaitsForMeasuredLayout), PlanButtonWaitsForMeasuredLayout),
        (nameof(PlanButtonReservesSpaceForTheEllipsis), PlanButtonReservesSpaceForTheEllipsis),
        (nameof(CompletedCheckStaysAtTheRightWithHiddenProgress), CompletedCheckStaysAtTheRightWithHiddenProgress)
    ];

    private static readonly RectangleF Card = new(0, 0, 280, 60);
    private static readonly RectangleF Objective = new(26, 5, 240, 20);
    private static readonly RectangleF Percentage = new(235, 30, 30, 18);
    private static readonly SizeF Button = new(38, 18);

    private static void PlanButtonReservesObjectiveWidthAboveThePercentage()
    {
        Equal(true, PlanButtonLayout.TryReserve(Card, Objective, Percentage, Button, out var overlay, out var textWidth));
        Equal(new RectangleF(227, 6, 38, 18), overlay);
        Equal(195f, textWidth);
        Equal(6f, overlay.Left - (Objective.Left + textWidth));
        Equal(true, overlay.Bottom <= Percentage.Top);
    }

    private static void PlanButtonKeepsItsPositionOnNarrowCards()
    {
        var narrowCard = new RectangleF(0, 0, 200, 60);
        Equal(true, PlanButtonLayout.TryReserve(narrowCard, Objective, Percentage, Button, out var overlay, out var textWidth));
        Equal(200f, overlay.Right);
        Equal(130f, textWidth);
        Equal(true, overlay.Bottom <= Percentage.Top);

        Equal(true, PlanButtonLayout.TryReserve(Card, new RectangleF(26, 5, 110, 20), Percentage, Button,
            out _, out var shortWidth));
        Equal(110f, shortWidth);
    }

    private static void PlanButtonWaitsForMeasuredLayout()
    {
        Equal(false, PlanButtonLayout.TryReserve(Card, Objective, RectangleF.Empty, Button, out _, out _));
        Equal(false, PlanButtonLayout.TryReserve(Card, Objective, new RectangleF(235, 23, 30, 18), Button, out _, out _));
    }

    private static void PlanButtonReservesSpaceForTheEllipsis()
    {
        Equal(110f, PlanButtonLayout.WidthBeforeEllipsis(126, 16));
        Equal(0f, PlanButtonLayout.WidthBeforeEllipsis(8, 16));
    }

    private static void CompletedCheckStaysAtTheRightWithHiddenProgress()
    {
        Equal(true, PlanButtonLayout.TryPlaceCompleted(Card, Objective, RectangleF.Empty, Button, out var fallback));
        Equal(new RectangleF(228, 6, 38, 18), fallback);
        Equal(true, PlanButtonLayout.TryPlaceCompleted(Card, Objective, Percentage, Button, out var retained));
        Equal(new RectangleF(227, 6, 38, 18), retained);
        Equal(false, PlanButtonLayout.TryPlaceCompleted(Card, RectangleF.Empty, Percentage, Button, out _));
    }
}
