// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System.Drawing;

namespace MasterPlanner;

internal static class PlanButtonLayout
{
    internal const string Ellipsis = "\u2026";

    internal static bool NeedsEllipsis(int lineCount, float lineWidth, float usableWidth) =>
        lineCount > 1 || lineCount == 1 && lineWidth > usableWidth;

    internal static bool TryReserve(RectangleF card, RectangleF objective, RectangleF percentage,
        SizeF button, out RectangleF overlay, out float textWidth)
    {
        overlay = default;
        textWidth = 0;
        if (card.IsEmpty || objective.IsEmpty || percentage.IsEmpty || button.Width <= 0 || button.Height <= 0)
            return false;

        const float textGap = 6;
        var right = System.Math.Min(card.Right, percentage.Right);
        var top = System.Math.Max(card.Top, objective.Top + (objective.Height - button.Height) / 2);
        overlay = new RectangleF(right - button.Width, top, button.Width, button.Height);
        if (!card.Contains(overlay) || overlay.Bottom > percentage.Top)
            return false;

        textWidth = System.Math.Max(0, System.Math.Min(objective.Right, overlay.Left - textGap) - objective.Left);
        return true;
    }

    internal static bool TryPlaceCompleted(RectangleF card, RectangleF completedLabel, RectangleF percentage,
        SizeF button, out RectangleF overlay)
    {
        overlay = default;
        if (card.IsEmpty || completedLabel.IsEmpty || button.Width <= 0 || button.Height <= 0)
            return false;

        // Completed cards can hide the progress row. Keep its right edge when it still has a usable rect.
        var right = percentage.Width > 0 && percentage.Right > completedLabel.Left && percentage.Right <= card.Right
            ? percentage.Right : System.Math.Min(card.Right, completedLabel.Right);
        var top = System.Math.Max(card.Top, completedLabel.Top + (completedLabel.Height - button.Height) / 2);
        overlay = new RectangleF(right - button.Width, top, button.Width, button.Height);
        return card.Contains(overlay);
    }

    internal static float WidthBeforeEllipsis(float textWidth, float ellipsisWidth) =>
        System.Math.Max(0, textWidth - ellipsisWidth);
}
