// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using System.Collections.Generic;
using System.Linq;
using GamesByMalcs.Melvor2;
using GamesByMalcs.Melvor2.Entities.Thieving;
using Godot;
using MasterPlanner.Core;

namespace MasterPlanner;

internal sealed partial class ProductionPlanView
{
    internal static void StyleThievingSessionSelector(OptionButton selector) =>
        StyleSelector(selector, ThemeDB.GetProjectTheme());

    internal static void SetThievingSessionTargets(OptionButton selector, IReadOnlyList<ThievingRecipe> recipes,
        int selected) => SetOptions(selector, recipes.Select(recipe => (recipe.DisplayName.Text, (Texture2D?)recipe.Icon)).ToArray(),
            selected, "Select a Thieving target");

    private Control? _sessionSuccessValue;

    internal void UpdateThievingOpeningSuccess(double success)
    {
        if (GodotObject.IsInstanceValid(_sessionSuccessValue) && _sessionSuccessValue is Label label)
        {
            var text = $"{success:P2}";
            if (label.Text != text)
                label.Text = text;
        }
    }

    internal void RenderThievingLevelRoute(Game game, ThievingEntity skill, int target,
        IReadOnlyList<ProductionPlanLabels.LevelRouteRow> route, double milliseconds, ThievingTraining.Food food,
        double foodUsed, bool exhausted, bool lethal)
    {
        TimeSpan? duration = route.Count > 0 && milliseconds < TimeSpan.MaxValue.TotalMilliseconds
            ? TimeSpan.FromMilliseconds(milliseconds) : null;
        RenderGatheringRoute(game, skill.DisplayName.Text, skill.Icon, $"Current level {skill.Experience.Level:N0} / {target:N0}",
            [], 0, null, null, duration, null, false, [], "attempt",
            "Includes projected unlocks and equipped supply depletion. Heist XP is averaged over a full heist. Food use is estimated from average damage. Training time assumes you survive.",
            "Effective Thieving timing is unavailable.", route, showMaterials: route.Any(stage => stage.Materials.Count > 0));
        if (duration is null)
            _breakdown.AddChild(WrappedText("No complete training route available."));
        else
        {
            if (food.Id.Length > 0 && foodUsed > 0)
            {
                var name = FindMaterialAppearance(game, new(ProductionMaterialKind.Item, food.Id, null, null, 0,
                    null, null, null, null, null, null, null, null, null, [])).Name;
                _breakdown.AddChild(WrappedText($"Est. {name} used {foodUsed:N0}"));
            }
            if (exhausted)
                _breakdown.AddChild(WrappedText("Selected food runs out during this route."));
            if (lethal)
                AddBoldWarning("A failed attempt may deal lethal damage.");
        }
    }

    internal void RenderThievingSession(Game game, ThievingTraining.Result result,
        IReadOnlyList<ProductionChainNode> materials, ThievingTraining.Food food,
        TimeSpan preparation, bool partial, bool hasGp, double openingSuccess)
    {
        ClearBreakdown();
        var grid = new GridContainer { Columns = 2 };
        _breakdown.AddChild(grid);
        AddCard("Est. XP", $"{result.Xp:N0}");
        AddCard("Est. GP", hasGp ? $"{result.Gp:N0}" : "Unavailable");
        _sessionSuccessValue = AddCard("Success Chance", $"{openingSuccess:P2}");
        AddCard("Est. Failures", $"{result.Attempts - result.Successes:N0}");
        var suppliesTooltip = "Supplies cover the requested duration.\n" +
            "Equip extra Lockpicks manually when needed.\n" +
            (food.Id.Length == 0 ? "Preparation time excludes Lockpick acquisition."
                : $"Food uses the 95% budget (99%: {result.Budget99:N0}).\nPreparation covers the selected food shortage.");
        _breakdown.AddChild(InformationHeading("Required Supplies", suppliesTooltip, fontSize: 14, bold: true,
            parchment: true));
        RenderMaterialRows(game, _breakdown, materials, estimatedQuantities: true, showOwned: false, "thieving-session");
        if (materials.Count > 0)
        {
            var line = new HBoxContainer();
            var label = Text(partial ? "Known preparation" : "Est. Preparation Time", 14);
            label.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            line.AddChild(label);
            line.AddChild(Text(partial && preparation == TimeSpan.Zero ? "Unavailable" : ProductionPlanLabels.Duration(preparation), 14, bold: true));
            _breakdown.AddChild(line);
        }
        if (result.ActiveMilliseconds is { } active && (result.StopsOnDeath || result.StopsOnAccessDepletion))
        {
            var reason = result.StopsOnDeath && result.StopsOnAccessDepletion ? "death or Lockpick depletion"
                : result.StopsOnDeath ? "death" : "Lockpick depletion";
            _breakdown.AddChild(WrappedText($"Est. active time {ProductionPlanLabels.Duration(TimeSpan.FromMilliseconds(active))}. " +
                $"The session can end early due to {reason}."));
        }
        if (result.Lethal)
            AddBoldWarning("A failed attempt may deal lethal damage.");

        Control AddCard(string heading, string value)
        {
            var card = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            var style = new StyleBoxFlat { BgColor = new Color(0.12f, 0.10f, 0.09f, 0.94f) };
            style.SetCornerRadiusAll(4);
            style.SetContentMarginAll(6);
            card.AddThemeStyleboxOverride("panel", style);
            var labels = new VBoxContainer();
            labels.AddChild(InformationHeading(heading, null));
            var amount = InformationHeading(value, null, fontSize: 15, bold: true);
            labels.AddChild(amount);
            card.AddChild(labels);
            grid.AddChild(card);
            return amount;
        }
    }

    private void AddBoldWarning(string message)
    {
        var warning = WrappedText(message);
        if (_boldFont is not null)
            warning.AddThemeFontOverride("font", _boldFont);
        _breakdown.AddChild(warning);
    }

    internal void RenderUnavailableThievingSession()
    {
        ClearBreakdown();
        _breakdown.AddChild(WrappedText("Effective session statistics are unavailable."));
    }
}
