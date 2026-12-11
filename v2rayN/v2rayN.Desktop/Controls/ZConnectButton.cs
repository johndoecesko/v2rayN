using System.Diagnostics;
using Avalonia.Media.Immutable;
using Avalonia.Rendering;

namespace v2rayN.Desktop.Controls;

public enum ZConnectState
{
    Disconnected,
    Connecting,
    Connected,
    Error,
}

/// <summary>
/// Hero connect toggle drawn as a bold rounded "Z" (three stroke segments) inside a glow ring.
/// It is a <see cref="Button"/> (Command, keyboard activation and automation peer are inherited),
/// but it has no control theme or template: everything is drawn in <see cref="Render"/>.
/// Animation is frame driven through <see cref="TopLevel.RequestAnimationFrame"/> and only runs
/// while something actually moves (idle pulse, connecting loop, state transitions).
/// </summary>
public sealed class ZConnectButton : Button, ICustomHitTest
{
    private const double TransitionMs = 220;
    private const double PopMs = 280;
    private const double ConnectingLoopMs = 1200;
    private const double IdlePulseMs = 2600;

    // A Connecting phase shorter than this is held so that the user sees at least part of the loop.
    private const double MinConnectingMs = 600;

    private static readonly Stopwatch FrameClock = Stopwatch.StartNew();

    public static readonly StyledProperty<ZConnectState> StateProperty =
        AvaloniaProperty.Register<ZConnectButton, ZConnectState>(nameof(State));

    public static readonly StyledProperty<bool> ReduceMotionProperty =
        AvaloniaProperty.Register<ZConnectButton, bool>(nameof(ReduceMotion));

    public static readonly StyledProperty<IBrush?> AccentBrushProperty =
        AvaloniaProperty.Register<ZConnectButton, IBrush?>(nameof(AccentBrush));

    public static readonly StyledProperty<IBrush?> IdleBrushProperty =
        AvaloniaProperty.Register<ZConnectButton, IBrush?>(nameof(IdleBrush));

    public static readonly StyledProperty<IBrush?> RingIdleBrushProperty =
        AvaloniaProperty.Register<ZConnectButton, IBrush?>(nameof(RingIdleBrush));

    public static readonly StyledProperty<IBrush?> HoverRingBrushProperty =
        AvaloniaProperty.Register<ZConnectButton, IBrush?>(nameof(HoverRingBrush));

    public static readonly StyledProperty<IBrush?> DiscBrushProperty =
        AvaloniaProperty.Register<ZConnectButton, IBrush?>(nameof(DiscBrush));

    public static readonly StyledProperty<IBrush?> DiscHoverBrushProperty =
        AvaloniaProperty.Register<ZConnectButton, IBrush?>(nameof(DiscHoverBrush));

    public static readonly StyledProperty<IBrush?> GlowBrushProperty =
        AvaloniaProperty.Register<ZConnectButton, IBrush?>(nameof(GlowBrush));

    public static readonly StyledProperty<IBrush?> WarningBrushProperty =
        AvaloniaProperty.Register<ZConnectButton, IBrush?>(nameof(WarningBrush));

    private ZConnectState _visualState;
    private ZConnectState _fromState;
    private ZConnectState? _pendingState;
    private double _visualChangedAt = -100_000;
    private double _popStartedAt = -100_000;
    private double _connectingStartedAt;

    private bool _attached;
    private bool _frameRequested;
    private TopLevel? _topLevel;

    private Size _cacheSize;
    private IBrush? _zGradient;
    private IBrush? _ringGradient;

    static ZConnectButton()
    {
        AffectsRender<ZConnectButton>(
            AccentBrushProperty,
            IdleBrushProperty,
            RingIdleBrushProperty,
            HoverRingBrushProperty,
            DiscBrushProperty,
            DiscHoverBrushProperty,
            GlowBrushProperty,
            WarningBrushProperty,
            IsPointerOverProperty,
            IsPressedProperty,
            IsFocusedProperty,
            IsEnabledProperty);
    }

    public ZConnectButton()
    {
        Cursor = new Cursor(StandardCursorType.Hand);
        ClipToBounds = false;
    }

    public ZConnectState State
    {
        get => GetValue(StateProperty);
        set => SetValue(StateProperty, value);
    }

    /// <summary>When true every state is drawn statically: no pulse, no loop, no pop, no cross-fade.</summary>
    public bool ReduceMotion
    {
        get => GetValue(ReduceMotionProperty);
        set => SetValue(ReduceMotionProperty, value);
    }

    public IBrush? AccentBrush
    {
        get => GetValue(AccentBrushProperty);
        set => SetValue(AccentBrushProperty, value);
    }

    public IBrush? IdleBrush
    {
        get => GetValue(IdleBrushProperty);
        set => SetValue(IdleBrushProperty, value);
    }

    public IBrush? RingIdleBrush
    {
        get => GetValue(RingIdleBrushProperty);
        set => SetValue(RingIdleBrushProperty, value);
    }

    public IBrush? HoverRingBrush
    {
        get => GetValue(HoverRingBrushProperty);
        set => SetValue(HoverRingBrushProperty, value);
    }

    public IBrush? DiscBrush
    {
        get => GetValue(DiscBrushProperty);
        set => SetValue(DiscBrushProperty, value);
    }

    public IBrush? DiscHoverBrush
    {
        get => GetValue(DiscHoverBrushProperty);
        set => SetValue(DiscHoverBrushProperty, value);
    }

    public IBrush? GlowBrush
    {
        get => GetValue(GlowBrushProperty);
        set => SetValue(GlowBrushProperty, value);
    }

    public IBrush? WarningBrush
    {
        get => GetValue(WarningBrushProperty);
        set => SetValue(WarningBrushProperty, value);
    }

    private static double Now => FrameClock.Elapsed.TotalMilliseconds;

    #region State handling

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == StateProperty)
        {
            OnStateChanged(State);
        }
        else if (change.Property == AccentBrushProperty)
        {
            _zGradient = null;
            _ringGradient = null;
        }
        else if (change.Property == ReduceMotionProperty)
        {
            if (_pendingState is { } pending)
            {
                _pendingState = null;
                ApplyVisualState(pending);
            }
            InvalidateVisual();
            EnsureFrames();
        }
    }

    private void OnStateChanged(ZConnectState state)
    {
        if (state == ZConnectState.Connecting)
        {
            _pendingState = null;
            if (_visualState != ZConnectState.Connecting)
            {
                ApplyVisualState(state);
            }
            return;
        }

        if (_visualState == ZConnectState.Connecting
            && !ReduceMotion
            && _attached
            && Now - _connectingStartedAt < MinConnectingMs)
        {
            _pendingState = state;
            EnsureFrames();
            return;
        }

        _pendingState = null;
        ApplyVisualState(state);
    }

    private void ApplyVisualState(ZConnectState state)
    {
        if (state == _visualState)
        {
            return;
        }

        var now = Now;
        _fromState = _visualState;
        _visualState = state;
        _visualChangedAt = now;

        if (state == ZConnectState.Connecting)
        {
            _connectingStartedAt = now;
        }
        if (state == ZConnectState.Connected)
        {
            _popStartedAt = now;
        }

        InvalidateVisual();
        EnsureFrames();
    }

    #endregion State handling

    #region Frame loop

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _attached = true;
        _topLevel = TopLevel.GetTopLevel(this);
        if (_topLevel != null)
        {
            _topLevel.PropertyChanged += OnTopLevelPropertyChanged;
        }
        EnsureFrames();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _attached = false;
        if (_topLevel != null)
        {
            _topLevel.PropertyChanged -= OnTopLevelPropertyChanged;
            _topLevel = null;
        }
    }

    private void OnTopLevelPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == IsVisibleProperty || e.Property == Window.WindowStateProperty)
        {
            EnsureFrames();
        }
    }

    private bool IsHostPaused =>
        _topLevel is Window { IsVisible: false } or Window { WindowState: WindowState.Minimized };

    private bool NeedsFrames()
    {
        if (!_attached || ReduceMotion)
        {
            return false;
        }
        if (_pendingState != null)
        {
            return true;
        }

        var elapsed = Now - _visualChangedAt;
        if (elapsed < TransitionMs || Now - _popStartedAt < PopMs)
        {
            return true;
        }

        // Disconnected has a slow idle pulse; Connecting loops; Connected and Error are steady.
        return _visualState is ZConnectState.Disconnected or ZConnectState.Connecting;
    }

    private void EnsureFrames()
    {
        if (_frameRequested || _topLevel == null || IsHostPaused || !NeedsFrames())
        {
            return;
        }
        _frameRequested = true;
        _topLevel.RequestAnimationFrame(OnFrame);
    }

    private void OnFrame(TimeSpan _)
    {
        _frameRequested = false;
        if (!_attached)
        {
            return;
        }

        if (_pendingState is { } pending && Now - _connectingStartedAt >= MinConnectingMs)
        {
            _pendingState = null;
            ApplyVisualState(pending);
        }

        InvalidateVisual();
        EnsureFrames();
    }

    #endregion Frame loop

    #region Hit test

    public bool HitTest(Point point)
    {
        var size = Bounds.Size;
        var center = new Point(size.Width / 2, size.Height / 2);
        var radius = Math.Min(size.Width, size.Height) / 2;
        var dx = point.X - center.X;
        var dy = point.Y - center.Y;
        return (dx * dx) + (dy * dy) <= radius * radius;
    }

    #endregion Hit test

    #region Rendering

    public override void Render(DrawingContext context)
    {
        var size = Bounds.Size;
        if (size.Width < 24 || size.Height < 24)
        {
            return;
        }

        var now = Now;
        var reduce = ReduceMotion;
        var side = Math.Min(size.Width, size.Height);
        var center = new Point(size.Width / 2, size.Height / 2);
        var ringRadius = (side / 2) - 8;
        var discRadius = ringRadius - 3;
        var zSide = side * 0.30;
        var zStroke = Math.Max(4, side * 0.085);
        var zBox = new Rect(center.X - (zSide / 2), center.Y - (zSide / 2), zSide, zSide);
        var ringBox = new Rect(center.X - ringRadius, center.Y - ringRadius, ringRadius * 2, ringRadius * 2);

        if (_cacheSize != size)
        {
            _cacheSize = size;
            _zGradient = null;
            _ringGradient = null;
        }
        _zGradient ??= BuildAbsoluteGradient(AccentBrush, zBox, Color.Parse("#387DFF"));
        _ringGradient ??= BuildAbsoluteGradient(AccentBrush, ringBox, Color.Parse("#387DFF"));

        var hot = IsPointerOver && IsEffectivelyEnabled;
        var pressed = IsPressed;

        var transition = reduce ? 1.0 : Math.Clamp((now - _visualChangedAt) / TransitionMs, 0, 1);
        transition = EaseOutCubic(transition);

        // Whole-button scale: press feedback plus the "pop" on entering Connected.
        var scale = pressed ? 0.96 : 1.0;
        if (!reduce && _visualState == ZConnectState.Connected)
        {
            var popT = (now - _popStartedAt) / PopMs;
            if (popT is >= 0 and < 1)
            {
                scale *= 1 + (0.08 * Math.Sin(Math.PI * popT));
            }
        }

        using (context.PushTransform(ScaleAround(center, scale)))
        {
            // Disc with an optional glow (box shadow) behind it.
            var glowStrength = GlowStrength(_visualState, now, reduce) * transition
                               + (transition < 1 ? GlowStrength(_fromState, now, reduce) * (1 - transition) : 0);
            var glowColor = ColorOf(_visualState == ZConnectState.Error ? WarningBrush : GlowBrush, Color.Parse("#1EC5F8"));
            var discBrush = (hot ? DiscHoverBrush : null) ?? DiscBrush ?? Brushes.Transparent;
            var discRect = new RoundedRect(
                new Rect(center.X - discRadius, center.Y - discRadius, discRadius * 2, discRadius * 2),
                discRadius);
            if (glowStrength > 0.01)
            {
                var shadow = new BoxShadow
                {
                    Blur = 22,
                    Spread = 2,
                    Color = WithAlpha(glowColor, 0.55 * glowStrength),
                };
                context.DrawRectangle(discBrush, null, discRect, new BoxShadows(shadow));
            }
            else
            {
                context.DrawRectangle(discBrush, null, discRect);
            }

            if (transition < 1)
            {
                using (context.PushOpacity(1 - transition))
                {
                    DrawLayer(context, _fromState, now, reduce, hot, center, ringRadius, zBox, zStroke);
                }
                using (context.PushOpacity(transition))
                {
                    DrawLayer(context, _visualState, now, reduce, hot, center, ringRadius, zBox, zStroke);
                }
            }
            else
            {
                DrawLayer(context, _visualState, now, reduce, hot, center, ringRadius, zBox, zStroke);
            }

            if (IsFocused && Classes.Contains(":focus-visible"))
            {
                var focusPen = new Pen(HoverRingBrush ?? Brushes.DodgerBlue, 2);
                context.DrawEllipse(null, focusPen, center, ringRadius + 5, ringRadius + 5);
            }
        }
    }

    private void DrawLayer(
        DrawingContext context,
        ZConnectState state,
        double now,
        bool reduce,
        bool hot,
        Point center,
        double ringRadius,
        Rect zBox,
        double zStroke)
    {
        var idleColor = ColorOf(IdleBrush, Color.Parse("#93A4C3"));
        var ringIdle = (hot ? HoverRingBrush : null) ?? RingIdleBrush ?? new ImmutableSolidColorBrush(idleColor, 0.5);

        switch (state)
        {
            case ZConnectState.Disconnected:
            {
                context.DrawEllipse(null, new Pen(ringIdle, 3), center, ringRadius, ringRadius);

                // Subtle idle "breathing": opacity and a hint of scale.
                var pulse = reduce ? 0.5 : 0.5 + (0.5 * Math.Sin(2 * Math.PI * (now % IdlePulseMs) / IdlePulseMs));
                var opacity = (hot ? 0.95 : 0.70) + (reduce || hot ? 0 : 0.22 * pulse);
                var zScale = reduce ? 1.0 : 1.0 + (0.02 * pulse);
                var zBrush = new ImmutableSolidColorBrush(idleColor, opacity);
                using (context.PushTransform(ScaleAround(center, zScale)))
                {
                    DrawZ(context, zBrush, zBox, zStroke, 0, 1);
                }
                break;
            }

            case ZConnectState.Connecting:
            {
                context.DrawEllipse(null, new Pen(ringIdle, 3), center, ringRadius, ringRadius);

                // Faint full Z as a guide, then the brand-coloured stroke drawn along the path.
                DrawZ(context, new ImmutableSolidColorBrush(idleColor, 0.22), zBox, zStroke, 0, 1);

                if (reduce)
                {
                    using (context.PushOpacity(0.65))
                    {
                        DrawZ(context, _zGradient!, zBox, zStroke, 0, 1);
                    }
                    DrawArc(context, new Pen(_ringGradient!, 4, lineCap: PenLineCap.Round), center, ringRadius, -90, 120);
                    break;
                }

                var p = (now - _connectingStartedAt) % ConnectingLoopMs / ConnectingLoopMs;
                var head = EaseInOutCubic(Math.Clamp(p / 0.70, 0, 1));
                var tail = EaseInOutCubic(Math.Clamp((p - 0.55) / 0.45, 0, 1));
                if (head - tail > 0.001)
                {
                    DrawZ(context, _zGradient!, zBox, zStroke, tail, head);
                }

                // Rotating gradient arc on the ring, one turn per loop.
                var angle = (p * 360) - 90;
                DrawArc(context, new Pen(_ringGradient!, 4, lineCap: PenLineCap.Round), center, ringRadius, angle, 110);
                break;
            }

            case ZConnectState.Connected:
            {
                context.DrawEllipse(null, new Pen(_ringGradient!, 4), center, ringRadius, ringRadius);
                DrawZ(context, _zGradient!, zBox, zStroke, 0, 1);
                break;
            }

            case ZConnectState.Error:
            {
                var warning = WarningBrush ?? new ImmutableSolidColorBrush(Color.Parse("#F59E0B"));
                context.DrawEllipse(null, new Pen(warning, 4), center, ringRadius, ringRadius);
                DrawZ(context, warning, zBox, zStroke, 0, 1);
                break;
            }
        }
    }

    private static double GlowStrength(ZConnectState state, double now, bool reduce)
    {
        return state switch
        {
            ZConnectState.Connected => 1.0,
            ZConnectState.Connecting => reduce ? 0.45 : 0.35 + (0.2 * Math.Sin(2 * Math.PI * (now % ConnectingLoopMs) / ConnectingLoopMs)),
            ZConnectState.Error => 0.6,
            _ => 0.0,
        };
    }

    /// <summary>
    /// Draws the part of the Z polyline between <paramref name="from"/> and <paramref name="to"/>
    /// (fractions of its total length): top bar, diagonal, bottom bar.
    /// </summary>
    private static void DrawZ(DrawingContext context, IBrush brush, Rect box, double thickness, double from, double to)
    {
        Point[] pts =
        [
            box.TopLeft,
            box.TopRight,
            box.BottomLeft,
            box.BottomRight,
        ];

        var lengths = new double[3];
        var total = 0.0;
        for (var i = 0; i < 3; i++)
        {
            lengths[i] = Distance(pts[i], pts[i + 1]);
            total += lengths[i];
        }

        var start = Math.Clamp(from, 0, 1) * total;
        var end = Math.Clamp(to, 0, 1) * total;
        if (end - start < 0.01)
        {
            return;
        }

        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            var begun = false;
            var walked = 0.0;
            for (var i = 0; i < 3; i++)
            {
                var segStart = walked;
                var segEnd = walked + lengths[i];
                walked = segEnd;
                if (segEnd < start || segStart > end)
                {
                    continue;
                }

                var a = Lerp(pts[i], pts[i + 1], (Math.Max(start, segStart) - segStart) / lengths[i]);
                var b = Lerp(pts[i], pts[i + 1], (Math.Min(end, segEnd) - segStart) / lengths[i]);
                if (!begun)
                {
                    ctx.BeginFigure(a, isFilled: false);
                    begun = true;
                }
                ctx.LineTo(b);
            }
            if (begun)
            {
                ctx.EndFigure(isClosed: false);
            }
        }

        var pen = new Pen(brush, thickness, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        context.DrawGeometry(null, pen, geometry);
    }

    private static void DrawArc(DrawingContext context, IPen pen, Point center, double radius, double startDeg, double sweepDeg)
    {
        var startRad = startDeg * Math.PI / 180;
        var endRad = (startDeg + sweepDeg) * Math.PI / 180;
        var start = new Point(center.X + (radius * Math.Cos(startRad)), center.Y + (radius * Math.Sin(startRad)));
        var end = new Point(center.X + (radius * Math.Cos(endRad)), center.Y + (radius * Math.Sin(endRad)));

        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            ctx.BeginFigure(start, isFilled: false);
            ctx.ArcTo(end, new Size(radius, radius), 0, sweepDeg > 180, SweepDirection.Clockwise);
            ctx.EndFigure(isClosed: false);
        }
        context.DrawGeometry(null, pen, geometry);
    }

    private static IBrush BuildAbsoluteGradient(IBrush? source, Rect box, Color fallback)
    {
        // Theme gradients use relative points; a partially drawn Z would make them shift with the
        // geometry bounds, so the stops are re-anchored to a fixed box.
        var brush = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(box.TopLeft, RelativeUnit.Absolute),
            EndPoint = new RelativePoint(box.BottomRight, RelativeUnit.Absolute),
        };

        if (source is IGradientBrush { GradientStops.Count: > 0 } gradient)
        {
            foreach (var stop in gradient.GradientStops)
            {
                brush.GradientStops.Add(new GradientStop(stop.Color, stop.Offset));
            }
        }
        else
        {
            var color = ColorOf(source, fallback);
            brush.GradientStops.Add(new GradientStop(color, 0));
            brush.GradientStops.Add(new GradientStop(color, 1));
        }
        return brush;
    }

    private static Color ColorOf(IBrush? brush, Color fallback)
    {
        return brush switch
        {
            ISolidColorBrush solid => solid.Color,
            IGradientBrush { GradientStops.Count: > 0 } gradient => gradient.GradientStops[gradient.GradientStops.Count / 2].Color,
            _ => fallback,
        };
    }

    private static Color WithAlpha(Color color, double factor)
    {
        var alpha = (byte)Math.Clamp(color.A * factor, 0, 255);
        // Glow resources are already translucent; make sure the glow stays visible.
        if (color.A < 128)
        {
            alpha = (byte)Math.Clamp(255 * factor, 0, 255);
        }
        return Color.FromArgb(alpha, color.R, color.G, color.B);
    }

    private static Matrix ScaleAround(Point center, double scale)
    {
        return Matrix.CreateTranslation(-center.X, -center.Y)
               * Matrix.CreateScale(scale, scale)
               * Matrix.CreateTranslation(center.X, center.Y);
    }

    private static double Distance(Point a, Point b)
    {
        var dx = b.X - a.X;
        var dy = b.Y - a.Y;
        return Math.Sqrt((dx * dx) + (dy * dy));
    }

    private static Point Lerp(Point a, Point b, double t)
    {
        return new Point(a.X + ((b.X - a.X) * t), a.Y + ((b.Y - a.Y) * t));
    }

    private static double EaseOutCubic(double t)
    {
        return 1 - Math.Pow(1 - t, 3);
    }

    private static double EaseInOutCubic(double t)
    {
        return t < 0.5 ? 4 * t * t * t : 1 - (Math.Pow((-2 * t) + 2, 3) / 2);
    }

    #endregion Rendering
}
