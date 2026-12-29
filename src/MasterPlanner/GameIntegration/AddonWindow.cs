// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later WITH AdditionRef-MasterPlanner-Linking-Exception

using System;
using System.Collections.Generic;
using Godot;

namespace MasterPlanner.GameIntegration;

internal sealed class AddonWindow
{
    internal const string CalculatingPlanText = "Calculating plan...";
    private const string TexturedButton = "TexturedButton8x";
    private const float PanelPadding = 12;
    private const float ResizeMargin = 8;
    private const float CornerReach = 18;
    private const float WindowButtonSize = 26;
    private static readonly Vector2 MinimumExpandedSize = new(320, 132);
    private static readonly Vector2 MaximumInitialSize = new(720, 840);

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
    private readonly VBoxContainer _body;
    private readonly VBoxContainer _column;
    private readonly Button? _refresh;
    private readonly bool _fitTitle;
    private readonly int _expandedLayer;
    private Vector2 _preferredSize;
    private Vector2 _defaultSize;
    private SizeProfile _sizeProfile;
    private Vector2? _position;
    private Vector2? _dockPosition;
    private bool _showingCalculation;
    private Vector2 _resizePointer;
    private Rect2 _resizeStart;
    private ResizeEdge _resizeEdges;
    private bool _widthCustomized;
    private bool _manuallySized;
    private bool _resultReady;
    private bool _initialFitPending = true;
    private Action? _cancelInitialFit;
    private bool _minimized;
    private bool _dragging;
    private bool _placeQueued;

    public AddonWindow(Window root, string name, string title, Vector2 preferredSize, int layer, bool fitTitle = false,
        Action? refresh = null, bool richDetails = false, Control? content = null, Control? summary = null)
    {
        _layer.Name = name;
        _layer.Layer = _expandedLayer = layer;
        _preferredSize = _defaultSize = preferredSize;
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
            HorizontalScrollMode = ScrollContainer.ScrollMode.Auto,
            VerticalScrollMode = ScrollContainer.ScrollMode.Auto,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        _details = richDetails
            ? new RichTextLabel { BbcodeEnabled = true, FitContent = true, ScrollActive = false,
                AutowrapMode = TextServer.AutowrapMode.WordSmart, MouseFilter = Control.MouseFilterEnum.Ignore }
            : new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _details.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        var body = _body = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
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
        }
        var inset = new MarginContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        inset.AddChild(body);
        _scroll.AddChild(inset);
        var verticalBar = _scroll.GetVScrollBar();
        verticalBar.VisibilityChanged += () =>
            inset.AddThemeConstantOverride("margin_right", verticalBar.Visible ? (int)PanelPadding : 0);

        var column = _column = new VBoxContainer();
        column.AddChild(_header);
        column.AddChild(_scroll);
        _panel.AddChild(column);
        _area.AddChild(_panel);
        _layer.AddChild(_area);
        root.AddChild(_layer);
        ApplyNativeStyles();
        _area.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _area.Resized += () =>
        {
            Place();
            ViewportChanged?.Invoke();
        };
        _panel.MinimumSizeChanged += QueuePlace;
        _body.MinimumSizeChanged += QueuePlace;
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

    private Action? _cancelOpening;

    internal bool OpeningPending => _cancelOpening is not null;
    public bool Visible => _layer.Visible;
    public event Action? Closed;
    internal event Action<bool>? MinimizationChanged;
    internal event Action? ViewportChanged;
    internal bool IsMinimized => _minimized;
    internal bool IsManuallyDocked { get; private set; }
    internal int DockSlot { get; set; }

    internal Rect2 LocalBounds(Control control)
    {
        var transform = _area.GetGlobalTransformWithCanvas().AffineInverse() * control.GetGlobalTransformWithCanvas();
        return new Rect2(transform * Vector2.Zero, transform.BasisXform(control.Size)).Abs();
    }
    internal Vector2 DockSize => new(MinimumExpandedSize.X, _header.GetCombinedMinimumSize().Y + 2 * PanelPadding);
    internal Vector2 ViewportSize => _area.Size;

    internal void DockAt(Vector2 position)
    {
        _dockPosition = position;
        if (_minimized && Visible)
            Place();
    }

    internal void Minimize() => SetMinimized(true);
    internal void Restore() => SetMinimized(false);

    internal void DisposeWindow()
    {
        CancelOpening();
        CancelInitialFit();
        _layer.QueueFree();
    }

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

    internal Dictionary<SizeProfile, (Vector2 Size, bool WidthCustomized, bool ManuallySized)> SizePreferences
        { get; init; } = new();

    internal void SetSizeProfile(SizeProfile profile, Vector2 defaultSize)
    {
        if (_sizeProfile != profile || !Visible)
            (_preferredSize, _widthCustomized, _manuallySized) =
                SizePreferences.GetValueOrDefault(profile, (defaultSize, false, false));
        _defaultSize = defaultSize;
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
        if (!Visible)
        {
            var loading = _showingCalculation;
            BeginInitialFit();
            if (loading && !_manuallySized)
                _preferredSize.Y = MinimumExpandedSize.Y;
        }
        Place();
        _layer.Show();
        QueuePlace();
        if (ReadyForInitialFit())
            QueueInitialFit();
    }

    internal void BeginInitialFit()
    {
        CancelInitialFit();
        _resultReady = false;
        _initialFitPending = !_manuallySized;
        if (_initialFitPending)
            _preferredSize = _defaultSize;
    }

    private bool DetailsAreReady() => !_showingCalculation && _details switch
    {
        Label label => !string.IsNullOrWhiteSpace(label.Text) && label.Text != CalculatingPlanText,
        RichTextLabel rich => !string.IsNullOrWhiteSpace(rich.Text) && rich.Text != CalculatingPlanText,
        _ => false
    };

    private bool ReadyForInitialFit() =>
        _content?.Visible == true && _resultReady || _details.Visible && DetailsAreReady();

    private void CancelInitialFit()
    {
        StopInitialFit();
        _initialFitPending = false;
    }

    private void QueueInitialFit()
    {
        if (!_initialFitPending || !Visible || _minimized || !ReadyForInitialFit() || _cancelInitialFit is not null)
            return;

        var tree = _layer.GetTree();
        // Let the containers apply the working width before measuring wrapped content.
        var frames = 4;
        tree.ProcessFrame += Fit;
        _cancelInitialFit = () => tree.ProcessFrame -= Fit;

        void Fit()
        {
            if (!Visible || _minimized || _manuallySized ||
                !ReadyForInitialFit())
            {
                StopInitialFit();
                return;
            }

            var viewport = _area.Size;
            var maximum = new Vector2(Math.Min(MaximumInitialSize.X, viewport.X),
                Math.Min(MaximumInitialSize.Y, viewport.Y));
            if (--frames is 3 or 1)
                return;
            if (frames == 2)
            {
                var bar = _scroll.GetVScrollBar();
                var scrollbarWidth = bar.Visible ? bar.GetCombinedMinimumSize().X + PanelPadding : 0;
                var naturalWidth = _body.GetCombinedMinimumSize().X + 2 * PanelPadding + scrollbarWidth;
                _preferredSize.X = Math.Min(maximum.X, Math.Max(_panel.Size.X, MathF.Ceiling(naturalWidth)));
                Place();
                return;
            }

            CancelInitialFit();
            var content = _body.GetCombinedMinimumSize();
            var minimum = ExpandedMinimum();
            var chrome = _header.GetCombinedMinimumSize().Y + _column.GetThemeConstant("separation") + 2 * PanelPadding;
            var horizontalBar = _scroll.GetHScrollBar();
            if (horizontalBar.Visible)
                chrome += horizontalBar.GetCombinedMinimumSize().Y;
            _preferredSize = new Vector2(
                Math.Min(maximum.X, Math.Max(minimum.X, _panel.Size.X)),
                Math.Min(maximum.Y, Math.Max(minimum.Y, MathF.Ceiling(content.Y + chrome))));
            Place();
        }
    }

    private void StopInitialFit()
    {
        _cancelInitialFit?.Invoke();
        _cancelInitialFit = null;
    }

    internal void ShowCalculating()
    {
        if (!_manuallySized)
            _preferredSize.Y = MinimumExpandedSize.Y;
        _showingCalculation = true;
        SetCalculationPhase(CalculatingPlanText);
        ShowDetails(CalculatingPlanText);
        SetRefreshEnabled(false);
        Show();
    }

    internal void SetCalculationPhase(string phase)
    {
        _title.TooltipText = $"{_title.Text}\n{phase}";
        if (_showingCalculation)
        {
            SetDetailsText(phase);
        }
    }

    internal void RunAfterOpeningFrame(Action work)
    {
        CancelOpening();
        var tree = _layer.GetTree();
        var openingFrame = true;
        tree.ProcessFrame += Advance;
        _cancelOpening = () => tree.ProcessFrame -= Advance;

        void Advance()
        {
            // ProcessFrame precedes drawing. Let the first frame draw the opening status.
            if (openingFrame)
            {
                openingFrame = false;
                return;
            }

            CancelOpening();
            work();
        }
    }

    internal void CancelOpening()
    {
        _cancelOpening?.Invoke();
        _cancelOpening = null;
    }

    public void Hide()
    {
        CancelOpening();
        CancelInitialFit();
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
        _showingCalculation = false;
        _title.TooltipText = _title.Text;
        ShowDetails(text);
    }

    private void ShowDetails(string text)
    {
        _content?.Hide();
        _summary?.Hide();
        _details.Show();
        SetDetailsText(text);
        if (DetailsAreReady())
            QueueInitialFit();
    }

    private void SetDetailsText(string text)
    {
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

    public void ShowContent(bool resultReady = true)
    {
        if (_content is null)
            return;

        _showingCalculation = false;
        _resultReady = resultReady;
        _title.TooltipText = resultReady ? _title.Text : $"{_title.Text}\nReading game data...";
        _details.Hide();
        _content.Show();
        _summary?.Show();
        QueuePlace();
        QueueInitialFit();
    }

    private void SetMinimized(bool minimized)
    {
        if (_minimized == minimized)
            return;

        if (minimized)
        {
            _position = _panel.Position;
            IsManuallyDocked = false;
        }
        _minimized = minimized;
        _layer.Layer = minimized ? _expandedLayer - 1 : _expandedLayer;
        _dragging = false;
        _resizeEdges = ResizeEdge.None;
        _panel.MouseDefaultCursorShape = Control.CursorShape.Arrow;
        _minimize.Text = minimized ? "□" : "−";
        _minimize.TooltipText = minimized ? "Restore" : "Minimize";
        _scroll.Visible = !minimized;
        if (Visible)
            MinimizationChanged?.Invoke(minimized);
        if (Visible)
        {
            Place();
            QueuePlace();
            if (!minimized && ReadyForInitialFit())
                QueueInitialFit();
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
                {
                    IsManuallyDocked = true;
                    _dockPosition = _panel.Position + motion.Relative;
                    ViewportChanged?.Invoke();
                }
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

        CancelInitialFit();
        _manuallySized = true;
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
        SizePreferences[_sizeProfile] = (_preferredSize, _widthCustomized, _manuallySized);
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
        var titleFitWidth = MathF.Ceiling(headerWidth) + 2 * PanelPadding;
        var minimum = ExpandedMinimum();
        var preferredWidth = _minimized ? DockSize.X : _preferredSize.X;
        if (!_minimized && _fitTitle && !_widthCustomized)
            preferredWidth = Math.Max(preferredWidth, titleFitWidth);
        if (!_minimized && !_manuallySized)
            preferredWidth = Math.Min(preferredWidth, MaximumInitialSize.X);
        var width = Math.Min(Math.Max(preferredWidth, minimum.X), available.X);
        var preferredHeight = _preferredSize.Y;
        if (_initialFitPending && !_manuallySized && !ReadyForInitialFit())
        {
            var chrome = _header.GetCombinedMinimumSize().Y + _column.GetThemeConstant("separation") + 2 * PanelPadding;
            preferredHeight = Math.Min(MaximumInitialSize.Y, MathF.Ceiling(chrome + _body.GetCombinedMinimumSize().Y));
        }
        var height = _minimized ? _header.GetCombinedMinimumSize().Y + 2 * PanelPadding : Math.Max(preferredHeight, minimum.Y);
        _panel.Size = new Vector2(width, Math.Min(height, available.Y));
        var remaining = available - _panel.Size;
        var position = _minimized ? _dockPosition ?? new Vector2(12, remaining.Y - 12) : _position ?? remaining / 2;
        _panel.Position = new Vector2(
            Math.Clamp(position.X, 0, Math.Max(0, remaining.X)),
            Math.Clamp(position.Y, 0, Math.Max(0, remaining.Y)));
        if (!_minimized && _position.HasValue)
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
