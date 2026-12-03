// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using System.Collections.Generic;
using Godot;

namespace MasterPlanner.GameIntegration;

internal sealed class AddonWindow
{
    private const string TexturedButton = "TexturedButton8x";
    private const float PanelPadding = 12;
    private const float ResizeMargin = 8;
    private const float CornerReach = 18;
    private const float WindowButtonSize = 26;
    private static readonly Vector2 MinimumExpandedSize = new(320, 132);

    [Flags]
    private enum ResizeEdge { None = 0, Left = 1, Right = 2, Top = 4, Bottom = 8 }
    internal enum SizeProfile { Default, Compact, TallCompact, Agility, AgilityTechnique, AgilityOverall, Herblore }

    // The game uses Godot Windows for native modals. Keep this panel on a regular
    // canvas below embedded windows and let Godot manage modal input.
    private readonly CanvasLayer _layer = new() { Visible = false };
    private readonly Control _area = new() { MouseFilter = Control.MouseFilterEnum.Ignore, ClipContents = true };
    private readonly PanelContainer _panel = new();
    private readonly Control _details;
    private readonly Control? _content;
    private readonly Control? _summary;
    private readonly Label _title;
    private readonly Button _minimize;
    private readonly Button _close;
    private readonly HBoxContainer _header;
    private readonly ScrollContainer _scroll;
    private readonly Button? _refresh;
    private readonly bool _fitTitle;
    private Vector2 _preferredSize;
    private readonly Dictionary<SizeProfile, (Vector2 Size, bool WidthCustomized)> _savedSizes = new();
    private SizeProfile _sizeProfile;
    private Vector2? _position;
    private Vector2 _minimizedPosition;
    private Vector2 _resizePointer;
    private Rect2 _resizeStart;
    private ResizeEdge _resizeEdges;
    private bool _widthCustomized;
    private bool _minimized;
    private bool _dragging;
    private bool _placeQueued;

    public AddonWindow(Window root, string name, string title, Vector2 preferredSize, int layer, bool fitTitle = false,
        Action? refresh = null, bool richDetails = false, Control? content = null, Control? summary = null)
    {
        _layer.Name = name;
        _layer.Layer = layer;
        _preferredSize = preferredSize;
        _fitTitle = fitTitle;
        _content = content;
        _summary = summary;
        _panel.AddThemeStyleboxOverride("panel", CreatePanelStyle());
        _panel.GuiInput += ResizeFromBorder;
        _panel.MouseExited += () => _panel.MouseDefaultCursorShape = Control.CursorShape.Arrow;

        _title = new Label
        {
            Text = title,
            TooltipText = title,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Stop,
            MouseDefaultCursorShape = Control.CursorShape.Move
        };
        _title.GuiInput += DragTitle;
        _minimize = WindowButton("−", "Minimize");
        _minimize.Pressed += () => SetMinimized(!_minimized);
        _close = WindowButton("×", "Close");
        _close.Pressed += Hide;
        _header = new HBoxContainer();
        _header.AddChild(_title);
        _header.AddChild(_minimize);
        _header.AddChild(_close);

        _scroll = new ScrollContainer
        {
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            VerticalScrollMode = content is null ? ScrollContainer.ScrollMode.Auto : ScrollContainer.ScrollMode.Reserve,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        _details = richDetails
            ? new RichTextLabel { BbcodeEnabled = true, FitContent = true, ScrollActive = false,
                AutowrapMode = TextServer.AutowrapMode.WordSmart, MouseFilter = Control.MouseFilterEnum.Ignore }
            : new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _details.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        var body = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        if (summary is not null || refresh is not null)
        {
            var targetRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End };
            targetRow.AddThemeConstantOverride("separation", 8);
            if (summary is not null)
            {
                summary.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                summary.Hide();
                targetRow.AddChild(summary);
            }
            if (refresh is not null)
            {
                _refresh = new Button { Text = "Refresh", SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
                _refresh.Pressed += refresh;
                targetRow.AddChild(_refresh);
            }
            body.AddChild(targetRow);
        }
        body.AddChild(_details);
        if (content is not null)
        {
            content.Hide();
            body.AddChild(content);
            var inset = new MarginContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            inset.AddThemeConstantOverride("margin_right", 8);
            inset.AddChild(body);
            _scroll.AddChild(inset);
        }
        else
            _scroll.AddChild(body);

        var column = new VBoxContainer();
        column.AddChild(_header);
        column.AddChild(_scroll);
        _panel.AddChild(column);
        _area.AddChild(_panel);
        _layer.AddChild(_area);
        root.AddChild(_layer);
        ApplyNativeStyles();
        _area.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _area.Resized += Place;
        _panel.MinimumSizeChanged += QueuePlace;
    }

    internal static StyleBox CreatePanelStyle()
    {
        // Keep the game's texture and nine-patch margins. Override padding on our own stylebox.
        var native = LoadResource<StyleBoxTexture>("res://Assets/UI/StyleBoxes/panel_textured_popup_16x.tres");
        StyleBox style = native is { Texture: not null } && native.Duplicate() is StyleBoxTexture copy
            ? copy : new StyleBoxFlat { BgColor = new Color(0.08f, 0.09f, 0.12f) };
        style.SetContentMarginAll(PanelPadding);
        return style;
    }

    private void ApplyNativeStyles()
    {
        ApplyParchmentHeading(_title);

        var theme = ThemeDB.GetProjectTheme();
        _panel.Theme = CreateTooltipTheme(theme);
        var font = theme?.DefaultFont ?? LoadResource<Font>(ProjectSettings.GetSetting("gui/theme/custom_font").AsString());
        if (font is not null)
            _details.AddThemeFontOverride(_details is RichTextLabel ? "normal_font" : "font", font);

        if (theme?.HasStylebox("normal", TexturedButton) == true)
        {
            _close.ThemeTypeVariation = TexturedButton;
            _minimize.ThemeTypeVariation = TexturedButton;
            if (_refresh is not null)
                _refresh.ThemeTypeVariation = TexturedButton;
        }

        const string closeStyles = "res://Assets/Styles/Panel/UI/Buttons/";
        var closeNormal = LoadResource<StyleBox>(closeStyles + "button_close_normal.tres");
        var closeHover = LoadResource<StyleBox>(closeStyles + "button_close_hover.tres");
        if (closeNormal is not null && closeHover is not null)
        {
            _close.AddThemeStyleboxOverride("normal", closeNormal);
            _close.AddThemeStyleboxOverride("hover", closeHover);
            _close.AddThemeStyleboxOverride("pressed", closeHover);
            _close.AddThemeStyleboxOverride("hover_pressed", closeHover);
        }
        FitWindowButtonStyles(_minimize);
        FitWindowButtonStyles(_close);
    }

    internal static Theme CreateTooltipTheme(Theme? native)
    {
        var theme = native?.Duplicate() as Theme ?? new Theme();
        var background = new StyleBoxFlat
        {
            BgColor = new Color(0.13f, 0.10f, 0.08f),
            BorderColor = new Color(0.44f, 0.34f, 0.23f)
        };
        background.SetBorderWidthAll(1);
        background.SetCornerRadiusAll(4);
        background.SetContentMarginAll(8);
        theme.SetStylebox("panel", "TooltipPanel", background);
        theme.SetColor("font_color", "TooltipLabel", new Color(0.96f, 0.91f, 0.82f));
        theme.SetFontSize("font_size", "TooltipLabel", 14);
        return theme;
    }

    private static Button WindowButton(string symbol, string tooltip) => new()
    {
        Text = symbol,
        TooltipText = tooltip,
        Alignment = HorizontalAlignment.Center,
        CustomMinimumSize = new Vector2(WindowButtonSize, WindowButtonSize),
        SizeFlagsVertical = Control.SizeFlags.ShrinkCenter
    };

    private static void FitWindowButtonStyles(Button button)
    {
        button.AddThemeFontSizeOverride("font_size", 16);
        foreach (var state in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled", "focus" })
        {
            if (button.GetThemeStylebox(state).Duplicate() is StyleBox compact)
            {
                compact.SetContentMarginAll(0);
                button.AddThemeStyleboxOverride(state, compact);
            }
        }
    }

    internal static void ApplyParchmentHeading(Label label)
    {
        var heading = LoadResource<StyleBoxTexture>("res://Assets/UI/StyleBoxes/panel_textured_artisan_header_16x.tres");
        var lettering = LoadResource<LabelSettings>("res://Assets/UI/artisan_header_fs14_bold.tres");
        if (heading is { Texture: not null } && lettering is not null)
        {
            label.AddThemeStyleboxOverride("normal", heading);
            label.LabelSettings = lettering;
        }
    }

    private static T? LoadResource<T>(string path) where T : Resource =>
        !string.IsNullOrEmpty(path) && ResourceLoader.Exists(path) ? ResourceLoader.Load(path) as T : null;

    public bool Visible => _layer.Visible;
    public event Action? Closed;

    public void SetRefreshEnabled(bool enabled)
    {
        if (_refresh is not null)
            _refresh.Disabled = !enabled;
    }

    public void SetRefreshVisible(bool visible)
    {
        if (_refresh is not null)
            _refresh.Visible = visible;
    }

    internal void SetSizeProfile(SizeProfile profile, Vector2 defaultSize)
    {
        if (_sizeProfile == profile)
            return;

        _savedSizes[_sizeProfile] = (_preferredSize, _widthCustomized);
        (_preferredSize, _widthCustomized) = _savedSizes.GetValueOrDefault(profile, (defaultSize, false));
        _sizeProfile = profile;
        Place();
    }

    public void ScrollToTop() => _scroll.ScrollVertical = 0;

    public void SetTitle(string title)
    {
        if (_title.Text == title)
            return;

        _title.Text = title;
        _title.TooltipText = title;
        Place();
    }

    public void Show()
    {
        Place();
        _layer.Show();
        QueuePlace();
    }

    public void Hide()
    {
        _dragging = false;
        _resizeEdges = ResizeEdge.None;
        if (!Visible)
            return;
        _layer.Hide();
        SetMinimized(false);
        Closed?.Invoke();
    }

    public void SetDetails(string text)
    {
        _content?.Hide();
        _summary?.Hide();
        _details.Show();
        switch (_details)
        {
            case Label label when label.Text != text:
                label.Text = text;
                break;
            case RichTextLabel rich when rich.Text != text:
                rich.Text = text;
                break;
        }
    }

    public void ShowContent()
    {
        if (_content is null)
            return;

        _details.Hide();
        _content.Show();
        _summary?.Show();
    }

    private void SetMinimized(bool minimized)
    {
        if (_minimized == minimized)
            return;

        if (minimized)
        {
            _position = _panel.Position;
            _minimizedPosition = _panel.Position;
        }
        _minimized = minimized;
        _dragging = false;
        _resizeEdges = ResizeEdge.None;
        _panel.MouseDefaultCursorShape = Control.CursorShape.Arrow;
        _minimize.Text = minimized ? "□" : "−";
        _minimize.TooltipText = minimized ? "Restore" : "Minimize";
        _scroll.Visible = !minimized;
        if (Visible)
        {
            Place();
            QueuePlace();
        }
    }

    private void DragTitle(InputEvent input)
    {
        if (input is InputEventMouseButton { ButtonIndex: MouseButton.Left } button)
        {
            _dragging = button.Pressed;
        }
        else if (input is InputEventMouseMotion motion && _dragging)
        {
            _dragging = (motion.ButtonMask & MouseButtonMask.Left) != 0;
            if (_dragging)
            {
                if (_minimized)
                    _minimizedPosition = _panel.Position + motion.Relative;
                else
                    _position = _panel.Position + motion.Relative;
                Place();
            }
        }
    }

    private void ResizeFromBorder(InputEvent input)
    {
        if (_minimized)
            return;

        if (input is InputEventMouseButton { ButtonIndex: MouseButton.Left } button)
        {
            _resizeEdges = button.Pressed ? EdgesAt(button.Position, _panel.Size) : ResizeEdge.None;
            _resizeStart = new Rect2(_panel.Position, _panel.Size);
            _resizePointer = _area.GetLocalMousePosition();
            if (_resizeEdges != ResizeEdge.None)
                _panel.AcceptEvent();
            return;
        }

        if (input is not InputEventMouseMotion motion)
            return;
        if ((motion.ButtonMask & MouseButtonMask.Left) == 0)
            _resizeEdges = ResizeEdge.None;
        _panel.MouseDefaultCursorShape = ResizeCursor(_resizeEdges == ResizeEdge.None ? EdgesAt(motion.Position, _panel.Size) : _resizeEdges);
        if (_resizeEdges == ResizeEdge.None)
            return;

        var delta = _area.GetLocalMousePosition() - _resizePointer;
        var available = _area.Size;
        var minimum = ExpandedMinimum();
        var horizontal = (_resizeEdges & (ResizeEdge.Left | ResizeEdge.Right)) != 0;
        var vertical = (_resizeEdges & (ResizeEdge.Top | ResizeEdge.Bottom)) != 0;
        var position = _panel.Position;
        if (horizontal)
        {
            var result = ResizeAxis(_resizeStart.Position.X, _resizeStart.End.X, delta.X, minimum.X, available.X,
                (_resizeEdges & ResizeEdge.Left) != 0);
            position.X = result.Start;
            _preferredSize.X = result.End - result.Start;
            _widthCustomized = true;
        }
        if (vertical)
        {
            var result = ResizeAxis(_resizeStart.Position.Y, _resizeStart.End.Y, delta.Y, minimum.Y, available.Y,
                (_resizeEdges & ResizeEdge.Top) != 0);
            position.Y = result.Start;
            _preferredSize.Y = result.End - result.Start;
        }
        _position = position;
        Place();
        _panel.AcceptEvent();
    }

    private static ResizeEdge EdgesAt(Vector2 point, Vector2 size)
    {
        var horizontal = point.X < ResizeMargin ? ResizeEdge.Left
            : point.X >= size.X - ResizeMargin ? ResizeEdge.Right : ResizeEdge.None;
        var vertical = point.Y < ResizeMargin ? ResizeEdge.Top
            : point.Y >= size.Y - ResizeMargin ? ResizeEdge.Bottom : ResizeEdge.None;
        if (horizontal != ResizeEdge.None)
            vertical = point.Y < CornerReach ? ResizeEdge.Top : point.Y >= size.Y - CornerReach ? ResizeEdge.Bottom : vertical;
        if (vertical != ResizeEdge.None)
            horizontal = point.X < CornerReach ? ResizeEdge.Left : point.X >= size.X - CornerReach ? ResizeEdge.Right : horizontal;
        return horizontal | vertical;
    }

    private static Control.CursorShape ResizeCursor(ResizeEdge edges) => edges switch
    {
        ResizeEdge.Left or ResizeEdge.Right => Control.CursorShape.Hsize,
        ResizeEdge.Top or ResizeEdge.Bottom => Control.CursorShape.Vsize,
        (ResizeEdge.Left | ResizeEdge.Top) or (ResizeEdge.Right | ResizeEdge.Bottom) => Control.CursorShape.Fdiagsize,
        (ResizeEdge.Right | ResizeEdge.Top) or (ResizeEdge.Left | ResizeEdge.Bottom) => Control.CursorShape.Bdiagsize,
        _ => Control.CursorShape.Arrow
    };

    private static (float Start, float End) ResizeAxis(float start, float end, float delta, float minimum, float limit,
        bool moveStart)
    {
        minimum = Math.Min(minimum, limit);
        if (moveStart)
        {
            end = Math.Clamp(end, minimum, limit);
            return (Math.Clamp(start + delta, 0, end - minimum), end);
        }

        start = Math.Clamp(start, 0, limit - minimum);
        return (start, Math.Clamp(end + delta, Math.Min(start + minimum, limit), limit));
    }

    private Vector2 ExpandedMinimum()
    {
        var content = _panel.GetCombinedMinimumSize();
        return new Vector2(Math.Max(MinimumExpandedSize.X, content.X), Math.Max(MinimumExpandedSize.Y, content.Y + 24));
    }

    private void Place()
    {
        var available = _area.Size;
        if (available.X <= 0 || available.Y <= 0)
            return;

        var titleFont = _title.LabelSettings?.Font ?? _title.GetThemeFont("font");
        var titleFontSize = _title.LabelSettings?.FontSize ?? _title.GetThemeFontSize("font_size");
        var titleWidth = titleFont.GetStringSize(_title.Text, fontSize: titleFontSize).X;
        if (_title.HasThemeStyleboxOverride("normal"))
            titleWidth += _title.GetThemeStylebox("normal").GetMinimumSize().X;
        var headerWidth = titleWidth + _close.GetCombinedMinimumSize().X + _minimize.GetCombinedMinimumSize().X +
            2 * _header.GetThemeConstant("separation");
        var titleFitWidth = MathF.Ceiling(headerWidth) + 2 * PanelPadding + 8;
        var minimum = ExpandedMinimum();
        var preferredWidth = _minimized ? Math.Max(MinimumExpandedSize.X, titleFitWidth) : _preferredSize.X;
        if (!_minimized && _fitTitle && !_widthCustomized)
            preferredWidth = Math.Max(preferredWidth, titleFitWidth);
        var width = Math.Min(Math.Max(preferredWidth, minimum.X), available.X);
        var height = _minimized ? _header.GetCombinedMinimumSize().Y + 2 * PanelPadding : Math.Max(_preferredSize.Y, minimum.Y);
        _panel.Size = new Vector2(width, Math.Min(height, available.Y));
        var remaining = available - _panel.Size;
        var position = _minimized ? _minimizedPosition : _position ?? remaining / 2;
        _panel.Position = new Vector2(
            Math.Clamp(position.X, 0, Math.Max(0, remaining.X)),
            Math.Clamp(position.Y, 0, Math.Max(0, remaining.Y)));
        if (_minimized)
            _minimizedPosition = _panel.Position;
        else if (_position.HasValue)
            _position = _panel.Position;
    }

    private void QueuePlace()
    {
        if (_placeQueued || !Visible)
            return;

        // Containers settle their content minimum sizes after laying out their width.
        _placeQueued = true;
        Callable.From(() =>
        {
            _placeQueued = false;
            if (Visible)
                Place();
        }).CallDeferred();
    }
}
