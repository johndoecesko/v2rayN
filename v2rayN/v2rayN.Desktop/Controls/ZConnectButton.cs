using System.Diagnostics;
using Avalonia.Input;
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
/// Tactile Zen-style Z-snake connect toggle: the user drags a glowing thumb along a
/// recessed rounded "Z" groove from top-left to bottom-right to connect (and back to
/// disconnect), or activates it via click / Space / Enter.
/// Animation is frame-driven via <see cref="TopLevel.RequestAnimationFrame"/> and pauses
/// when hidden, detached, or when <see cref="ReduceMotion"/> is enabled.
/// </summary>
public sealed class ZConnectButton : Button, ICustomHitTest
{
    private const double TransitionMs = 220;
    private const double PopMs = 280;
    private const double ConnectingLoopMs = 1100;
    private const double IdlePulseMs = 2600;
    private const double SpringBackMs = 260;
    private const double MinConnectingMs = 600;

    private const int SampleCount = 96;
    private const double DragThresholdPx = 6.0;
    private const double SearchWindowT = 0.28;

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

    public static readonly StyledProperty<IBrush?> TrackGrooveBrushProperty =
        AvaloniaProperty.Register<ZConnectButton, IBrush?>(nameof(TrackGrooveBrush));

    private ZConnectState _visualState;
    private ZConnectState _fromState;
    private ZConnectState? _pendingState;
    private double _visualChangedAt = -100_000;
    private double _popStartedAt = -100_000;
    private double _connectingStartedAt;

    private bool _isDragging;
    private bool _dragMoved;
    private Point _pressPoint;
    private double _dragStartT;
    private double _dragT;

    private bool _isSpringing;
    private double _springFromT;
    private double _springToT;
    private double _springStartedAt;

    private bool _attached;
    private bool _frameRequested;
    private TopLevel? _topLevel;

    private Size _cacheSize;
    private IBrush? _zGradient;
    private Point[] _samples = [];
    private double[] _cumLen = [];
    private double _totalLen;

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
            TrackGrooveBrushProperty,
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

    /// <summary>When true every state is drawn statically: no pulse, no loop, no pop, no spring.</summary>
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

    public IBrush? TrackGrooveBrush
    {
        get => GetValue(TrackGrooveBrushProperty);
        set => SetValue(TrackGrooveBrushProperty, value);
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
            _isSpringing = false;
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
        if (_pendingState != null || _isSpringing)
        {
            return true;
        }

        var elapsed = Now - _visualChangedAt;
        if (elapsed < TransitionMs || Now - _popStartedAt < PopMs)
        {
            return true;
        }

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

        var now = Now;
        if (_isSpringing && now - _springStartedAt >= SpringBackMs)
        {
            _isSpringing = false;
            _dragT = _springToT;
        }

        if (_pendingState is { } pending && now - _connectingStartedAt >= MinConnectingMs)
        {
            _pendingState = null;
            ApplyVisualState(pending);
        }

        InvalidateVisual();
        EnsureFrames();
    }

    #endregion Frame loop

    #region Pointer and keyboard interaction

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (!IsEffectivelyEnabled)
        {
            return;
        }

        var point = e.GetCurrentPoint(this);
        if (!point.Properties.IsLeftButtonPressed)
        {
            base.OnPointerPressed(e);
            return;
        }

        Focus();
        e.Handled = true;

        if (State == ZConnectState.Connecting)
        {
            return;
        }

        EnsureGeometryCache(Bounds.Size);
        _isSpringing = false;
        _isDragging = true;
        _dragMoved = false;
        _pressPoint = point.Position;
        _dragStartT = State == ZConnectState.Disconnected ? 0.0 : 1.0;
        _dragT = _dragStartT;

        e.Pointer.Capture(this);
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (!_isDragging)
        {
            base.OnPointerMoved(e);
            return;
        }

        var pos = e.GetPosition(this);
        if (!_dragMoved && Distance(_pressPoint, pos) > DragThresholdPx)
        {
            _dragMoved = true;
        }

        if (_dragMoved && _samples.Length > 1)
        {
            _dragT = ProjectPointerToT(pos, _dragT);
            InvalidateVisual();

            if (_dragStartT <= 0.01 && _dragT >= 0.88)
            {
                CommitDrag(e.Pointer, 1.0);
            }
            else if (_dragStartT >= 0.99 && _dragT <= 0.12)
            {
                CommitDrag(e.Pointer, 0.0);
            }
        }

        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        if (!_isDragging)
        {
            base.OnPointerReleased(e);
            return;
        }

        e.Handled = true;
        var moved = _dragMoved;
        _isDragging = false;
        _dragMoved = false;
        if (e.Pointer.Captured == this)
        {
            e.Pointer.Capture(null);
        }

        if (!moved)
        {
            var target = _dragStartT <= 0.01 ? 1.0 : 0.0;
            StartSpring(_dragStartT, target);
            ExecuteToggleCommand();
            return;
        }

        var shouldToggle = _dragStartT <= 0.01 ? _dragT >= 0.75 : _dragT <= 0.25;
        if (shouldToggle)
        {
            var target = _dragStartT <= 0.01 ? 1.0 : 0.0;
            StartSpring(_dragT, target);
            ExecuteToggleCommand();
        }
        else
        {
            StartSpring(_dragT, _dragStartT);
        }
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (_isDragging)
        {
            _isDragging = false;
            _dragMoved = false;
            StartSpring(_dragT, _dragStartT);
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key is Key.Space or Key.Enter && IsEffectivelyEnabled)
        {
            e.Handled = true;
            if (State != ZConnectState.Connecting)
            {
                ExecuteToggleCommand();
            }
            return;
        }

        base.OnKeyDown(e);
    }

    private void CommitDrag(IPointer pointer, double snapT)
    {
        _isDragging = false;
        _dragMoved = false;
        _dragT = snapT;
        if (pointer.Captured == this)
        {
            pointer.Capture(null);
        }
        ExecuteToggleCommand();
        InvalidateVisual();
    }

    private void StartSpring(double fromT, double toT)
    {
        if (ReduceMotion || Math.Abs(fromT - toT) < 0.01)
        {
            _isSpringing = false;
            _dragT = toT;
            InvalidateVisual();
            return;
        }

        _isSpringing = true;
        _springFromT = fromT;
        _springToT = toT;
        _springStartedAt = Now;
        InvalidateVisual();
        EnsureFrames();
    }

    private void ExecuteToggleCommand()
    {
        var cmd = Command;
        var param = CommandParameter;
        if (cmd != null && cmd.CanExecute(param))
        {
            cmd.Execute(param);
        }
    }

    #endregion Pointer and keyboard interaction

    #region Hit test

    public bool HitTest(Point point)
    {
        return new Rect(Bounds.Size).Contains(point);
    }

    #endregion Hit test

    #region Z Path Geometry

    private void EnsureGeometryCache(Size size)
    {
        if (_cacheSize == size && _samples.Length > 0)
        {
            return;
        }

        _cacheSize = size;
        _zGradient = null;

        var padX = Math.Max(22, size.Width * 0.16);
        var padY = Math.Max(20, size.Height * 0.16);
        var zBox = new Rect(
            padX,
            padY,
            Math.Max(24, size.Width - (padX * 2)),
            Math.Max(24, size.Height - (padY * 2)));

        _zGradient = BuildAbsoluteGradient(AccentBrush, zBox, Color.Parse("#4F8BFF"));

        // Rounded Z corners via quadratic Bezier fillets at TopRight and BottomLeft.
        var p0 = zBox.TopLeft;
        var p1 = zBox.TopRight;
        var p2 = zBox.BottomLeft;
        var p3 = zBox.BottomRight;

        var fillet = Math.Min(zBox.Width, zBox.Height) * 0.18;
        var p1In = MoveTowards(p1, p0, fillet);
        var p1Out = MoveTowards(p1, p2, fillet);
        var p2In = MoveTowards(p2, p1, fillet);
        var p2Out = MoveTowards(p2, p3, fillet);

        var dense = new List<Point>(180);
        AppendLine(dense, p0, p1In, 24);
        AppendQuadBezier(dense, p1In, p1, p1Out, 14);
        AppendLine(dense, p1Out, p2In, 32);
        AppendQuadBezier(dense, p2In, p2, p2Out, 14);
        AppendLine(dense, p2Out, p3, 24);

        // Compute cumulative arc length and resample to uniform SampleCount points.
        var denseLen = new double[dense.Count];
        var total = 0.0;
        for (var i = 1; i < dense.Count; i++)
        {
            total += Distance(dense[i - 1], dense[i]);
            denseLen[i] = total;
        }

        _samples = new Point[SampleCount];
        _cumLen = new double[SampleCount];
        _totalLen = total;

        var denseIdx = 1;
        for (var i = 0; i < SampleCount; i++)
        {
            var targetLen = total * i / (SampleCount - 1);
            while (denseIdx < dense.Count - 1 && denseLen[denseIdx] < targetLen)
            {
                denseIdx++;
            }

            var prevLen = denseLen[denseIdx - 1];
            var segLen = denseLen[denseIdx] - prevLen;
            var alpha = segLen > 1e-6 ? (targetLen - prevLen) / segLen : 0.0;
            _samples[i] = Lerp(dense[denseIdx - 1], dense[denseIdx], alpha);
            _cumLen[i] = targetLen;
        }
    }

    private Point PointAt(double t)
    {
        if (_samples.Length == 0)
        {
            return default;
        }

        t = Math.Clamp(t, 0, 1);
        var scaled = t * (_samples.Length - 1);
        var idx = (int)Math.Floor(scaled);
        if (idx >= _samples.Length - 1)
        {
            return _samples[^1];
        }
        return Lerp(_samples[idx], _samples[idx + 1], scaled - idx);
    }

    private double ProjectPointerToT(Point pt, double currentT)
    {
        if (_samples.Length < 2)
        {
            return currentT;
        }

        var minT = Math.Clamp(currentT - SearchWindowT, 0, 1);
        var maxT = Math.Clamp(currentT + SearchWindowT, 0, 1);
        var minIdx = Math.Max(0, (int)Math.Floor(minT * (_samples.Length - 1)));
        var maxIdx = Math.Min(_samples.Length - 2, (int)Math.Ceiling(maxT * (_samples.Length - 1)));

        var bestDistSq = double.MaxValue;
        var bestT = currentT;

        for (var i = minIdx; i <= maxIdx; i++)
        {
            var a = _samples[i];
            var b = _samples[i + 1];
            var abx = b.X - a.X;
            var aby = b.Y - a.Y;
            var lenSq = (abx * abx) + (aby * aby);
            var segFrac = lenSq > 1e-6
                ? Math.Clamp((((pt.X - a.X) * abx) + ((pt.Y - a.Y) * aby)) / lenSq, 0, 1)
                : 0.0;

            var proj = Lerp(a, b, segFrac);
            var dx = pt.X - proj.X;
            var dy = pt.Y - proj.Y;
            var distSq = (dx * dx) + (dy * dy);

            if (distSq < bestDistSq)
            {
                bestDistSq = distSq;
                bestT = (i + segFrac) / (_samples.Length - 1);
            }
        }

        return Math.Clamp(bestT, 0, 1);
    }

    #endregion Z Path Geometry

    #region Rendering

    public override void Render(DrawingContext context)
    {
        var size = Bounds.Size;
        if (size.Width < 40 || size.Height < 40)
        {
            return;
        }

        EnsureGeometryCache(size);
        if (_samples.Length < 2)
        {
            return;
        }

        var now = Now;
        var reduce = ReduceMotion;
        var center = new Point(size.Width / 2, size.Height / 2);
        var hot = IsPointerOver && IsEffectivelyEnabled;

        var transition = reduce ? 1.0 : EaseOutCubic(Math.Clamp((now - _visualChangedAt) / TransitionMs, 0, 1));

        var scale = 1.0;
        if (!reduce && _visualState == ZConnectState.Connected)
        {
            var popT = (now - _popStartedAt) / PopMs;
            if (popT is >= 0 and < 1)
            {
                scale *= 1 + (0.04 * Math.Sin(Math.PI * popT));
            }
        }

        var displayT = ComputeDisplayT(now, reduce);
        var glowStrength = ComputeGlowStrength(now, reduce, displayT, transition);
        var glowColor = ColorOf(_visualState == ZConnectState.Error ? WarningBrush : GlowBrush, Color.Parse("#22D3EE"));

        using (context.PushTransform(ScaleAround(center, scale)))
        {
            // Outer rounded Zen pad with ambient glow.
            var padRect = new RoundedRect(new Rect(2, 2, size.Width - 4, size.Height - 4), 26);
            var padBrush = (hot || _isDragging ? DiscHoverBrush : null) ?? DiscBrush ?? new ImmutableSolidColorBrush(Color.Parse("#111A2E"));
            var padBorderColor = _isDragging || _visualState == ZConnectState.Connected
                ? WithAlpha(glowColor, 0.45)
                : ColorOf(RingIdleBrush, Color.Parse("#223254"));
            var padBorder = new Pen(new ImmutableSolidColorBrush(padBorderColor), 1.2);

            if (glowStrength > 0.01)
            {
                var shadow = new BoxShadow
                {
                    Blur = 24,
                    Spread = 1,
                    Color = WithAlpha(glowColor, 0.45 * glowStrength),
                };
                context.DrawRectangle(padBrush, padBorder, padRect, new BoxShadows(shadow));
            }
            else
            {
                context.DrawRectangle(padBrush, padBorder, padRect);
            }

            // Recessed Z groove track.
            var grooveColor = ColorOf(TrackGrooveBrush, Color.Parse("#17233B"));
            var grooveBrush = new ImmutableSolidColorBrush(grooveColor);
            var groovePen = new Pen(grooveBrush, 18, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
            DrawSampledPath(context, groovePen, 0, 1);

            // Subtle inner guide & endpoint dots when disconnected or dragging.
            var idleColor = ColorOf(IdleBrush, Color.Parse("#93A4C3"));
            if (_visualState == ZConnectState.Disconnected || _isDragging)
            {
                var guidePen = new Pen(
                    new ImmutableSolidColorBrush(idleColor, hot || _isDragging ? 0.28 : 0.16),
                    2,
                    new DashStyle([4, 6], 0),
                    PenLineCap.Round);
                DrawSampledPath(context, guidePen, 0, 1);

                // Idle directional shimmer pulse along the Z groove.
                if (!_isDragging && !reduce && _visualState == ZConnectState.Disconnected)
                {
                    var pulse = (now % IdlePulseMs) / IdlePulseMs;
                    var shimmerStart = Math.Clamp(pulse - 0.18, 0, 1);
                    var shimmerEnd = Math.Clamp(pulse, 0, 1);
                    if (shimmerEnd - shimmerStart > 0.01)
                    {
                        var shimmerPen = new Pen(
                            new ImmutableSolidColorBrush(glowColor, 0.24 * Math.Sin(Math.PI * pulse)),
                            10,
                            lineCap: PenLineCap.Round,
                            lineJoin: PenLineJoin.Round);
                        DrawSampledPath(context, shimmerPen, shimmerStart, shimmerEnd);
                    }
                }

                // Target endpoint dot at BottomRight.
                var endPt = _samples[^1];
                context.DrawEllipse(new ImmutableSolidColorBrush(idleColor, 0.35), null, endPt, 5, 5);
            }

            // Active glowing Z-snake fill.
            var snakeBrush = _visualState == ZConnectState.Error && !_isDragging
                ? (WarningBrush ?? new ImmutableSolidColorBrush(Color.Parse("#F59E0B")))
                : _zGradient!;
            var snakePen = new Pen(snakeBrush, 13, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);

            if (_visualState == ZConnectState.Connecting && !_isDragging)
            {
                if (reduce)
                {
                    using (context.PushOpacity(0.75))
                    {
                        DrawSampledPath(context, snakePen, 0, 1);
                    }
                }
                else
                {
                    var p = (now - _connectingStartedAt) % ConnectingLoopMs / ConnectingLoopMs;
                    var head = EaseInOutCubic(Math.Clamp(p / 0.72, 0, 1));
                    var tail = EaseInOutCubic(Math.Clamp((p - 0.42) / 0.58, 0, 1));
                    if (head - tail > 0.005)
                    {
                        DrawSampledPath(context, snakePen, tail, head);
                        var headPt = PointAt(head);
                        context.DrawEllipse(new ImmutableSolidColorBrush(glowColor, 0.45), null, headPt, 12, 12);
                        context.DrawEllipse(Brushes.White, null, headPt, 5, 5);
                    }
                }
            }
            else if (displayT > 0.005)
            {
                DrawSampledPath(context, snakePen, 0, displayT);
            }

            // Tactile draggable thumb knob (hidden during Connecting loop where the snake glides freely).
            if (_visualState != ZConnectState.Connecting || _isDragging)
            {
                DrawThumb(context, PointAt(displayT), glowColor, idleColor, now, reduce, hot);
            }

            if (IsFocused && Classes.Contains(":focus-visible"))
            {
                var focusPen = new Pen(HoverRingBrush ?? Brushes.DodgerBlue, 2);
                context.DrawRectangle(null, focusPen, padRect);
            }
        }
    }

    private void DrawThumb(
        DrawingContext context,
        Point pt,
        Color glowColor,
        Color idleColor,
        double now,
        bool reduce,
        bool hot)
    {
        var active = _isDragging || _visualState is ZConnectState.Connected or ZConnectState.Error;
        var thumbRadius = _isDragging ? 16.5 : 14.5;

        // Idle breathing halo when disconnected.
        if (!_isDragging && _visualState == ZConnectState.Disconnected)
        {
            var pulse = reduce ? 0.5 : 0.5 + (0.5 * Math.Sin(2 * Math.PI * (now % IdlePulseMs) / IdlePulseMs));
            var haloAlpha = hot ? 0.34 : 0.16 + (0.14 * pulse);
            context.DrawEllipse(
                new ImmutableSolidColorBrush(glowColor, haloAlpha),
                null,
                pt,
                thumbRadius + 6 + (2 * pulse),
                thumbRadius + 6 + (2 * pulse));
        }

        var thumbRect = new RoundedRect(
            new Rect(pt.X - thumbRadius, pt.Y - thumbRadius, thumbRadius * 2, thumbRadius * 2),
            thumbRadius);
        var thumbShadow = new BoxShadow
        {
            Blur = _isDragging ? 14 : 9,
            Spread = 1,
            OffsetY = 2,
            Color = active ? WithAlpha(glowColor, 0.55) : Color.FromArgb(120, 0, 0, 0),
        };

        var ringBrush = _visualState == ZConnectState.Error && !_isDragging
            ? (WarningBrush ?? new ImmutableSolidColorBrush(Color.Parse("#F59E0B")))
            : active
                ? (GlowBrush ?? new ImmutableSolidColorBrush(glowColor))
                : (hot ? HoverRingBrush : null) ?? new ImmutableSolidColorBrush(idleColor, 0.85);

        var thumbFill = new ImmutableSolidColorBrush(Color.Parse("#FFFFFF"));
        context.DrawRectangle(thumbFill, new Pen(ringBrush, 3), thumbRect, new BoxShadows(thumbShadow));

        var coreColor = _visualState == ZConnectState.Error && !_isDragging
            ? Color.Parse("#F59E0B")
            : active
                ? glowColor
                : idleColor;
        context.DrawEllipse(new ImmutableSolidColorBrush(coreColor), null, pt, 4.5, 4.5);
    }

    private double ComputeDisplayT(double now, bool reduce)
    {
        if (_isDragging)
        {
            return _dragT;
        }

        if (_isSpringing && !reduce)
        {
            var t = Math.Clamp((now - _springStartedAt) / SpringBackMs, 0, 1);
            return _springFromT + ((_springToT - _springFromT) * EaseOutCubic(t));
        }

        return _visualState switch
        {
            ZConnectState.Connected or ZConnectState.Error => 1.0,
            _ => 0.0,
        };
    }

    private double ComputeGlowStrength(double now, bool reduce, double displayT, double transition)
    {
        if (_isDragging)
        {
            return 0.25 + (0.75 * displayT);
        }

        return _visualState switch
        {
            ZConnectState.Connected => 0.9 * transition,
            ZConnectState.Connecting => reduce ? 0.5 : 0.4 + (0.25 * Math.Sin(2 * Math.PI * (now % ConnectingLoopMs) / ConnectingLoopMs)),
            ZConnectState.Error => 0.65,
            _ => 0.0,
        };
    }

    private void DrawSampledPath(DrawingContext context, IPen pen, double fromT, double toT)
    {
        fromT = Math.Clamp(fromT, 0, 1);
        toT = Math.Clamp(toT, 0, 1);
        if (toT - fromT < 0.002 || _samples.Length < 2)
        {
            return;
        }

        var maxIdx = _samples.Length - 1;
        var fStart = fromT * maxIdx;
        var fEnd = toT * maxIdx;
        var iStart = (int)Math.Floor(fStart);
        var iEnd = (int)Math.Ceiling(fEnd);

        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            var startPt = iStart >= maxIdx
                ? _samples[maxIdx]
                : Lerp(_samples[iStart], _samples[iStart + 1], fStart - iStart);
            ctx.BeginFigure(startPt, isFilled: false);

            for (var i = iStart + 1; i < iEnd && i < _samples.Length; i++)
            {
                ctx.LineTo(_samples[i]);
            }

            var endIdx = Math.Min(maxIdx, Math.Max(0, iEnd - 1));
            var endPt = iEnd > maxIdx
                ? _samples[maxIdx]
                : Lerp(_samples[endIdx], _samples[Math.Min(maxIdx, endIdx + 1)], fEnd - endIdx);
            ctx.LineTo(endPt);
            ctx.EndFigure(isClosed: false);
        }

        context.DrawGeometry(null, pen, geometry);
    }

    private static void AppendLine(List<Point> dest, Point a, Point b, int steps)
    {
        var start = dest.Count == 0 ? 0 : 1;
        for (var i = start; i <= steps; i++)
        {
            dest.Add(Lerp(a, b, (double)i / steps));
        }
    }

    private static void AppendQuadBezier(List<Point> dest, Point p0, Point p1, Point p2, int steps)
    {
        for (var i = 1; i <= steps; i++)
        {
            var t = (double)i / steps;
            var u = 1 - t;
            var x = (u * u * p0.X) + (2 * u * t * p1.X) + (t * t * p2.X);
            var y = (u * u * p0.Y) + (2 * u * t * p1.Y) + (t * t * p2.Y);
            dest.Add(new Point(x, y));
        }
    }

    private static Point MoveTowards(Point from, Point to, double distance)
    {
        var d = Distance(from, to);
        if (d < 1e-6)
        {
            return from;
        }
        return Lerp(from, to, Math.Min(1.0, distance / d));
    }

    private static IBrush BuildAbsoluteGradient(IBrush? source, Rect box, Color fallback)
    {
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
