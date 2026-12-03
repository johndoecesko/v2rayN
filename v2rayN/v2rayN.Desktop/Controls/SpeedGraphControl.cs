using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using ServiceLib.Common;

namespace v2rayN.Desktop.Controls;

public sealed class SpeedGraphControl : Control
{
    private const int MaxSamples = 60;
    private const long MinScaleKbps = 16;

    private readonly List<(long DownBps, long UpBps)> _samples = new(MaxSamples);

    public static readonly StyledProperty<IBrush?> DownloadStrokeBrushProperty =
        AvaloniaProperty.Register<SpeedGraphControl, IBrush?>(nameof(DownloadStrokeBrush));

    public static readonly StyledProperty<IBrush?> DownloadFillBrushProperty =
        AvaloniaProperty.Register<SpeedGraphControl, IBrush?>(nameof(DownloadFillBrush));

    public static readonly StyledProperty<IBrush?> UploadStrokeBrushProperty =
        AvaloniaProperty.Register<SpeedGraphControl, IBrush?>(nameof(UploadStrokeBrush));

    public static readonly StyledProperty<IBrush?> UploadFillBrushProperty =
        AvaloniaProperty.Register<SpeedGraphControl, IBrush?>(nameof(UploadFillBrush));

    public static readonly StyledProperty<IBrush?> GridBrushProperty =
        AvaloniaProperty.Register<SpeedGraphControl, IBrush?>(nameof(GridBrush));

    public static readonly StyledProperty<IBrush?> LabelBrushProperty =
        AvaloniaProperty.Register<SpeedGraphControl, IBrush?>(nameof(LabelBrush));

    static SpeedGraphControl()
    {
        AffectsRender<SpeedGraphControl>(
            DownloadStrokeBrushProperty,
            DownloadFillBrushProperty,
            UploadStrokeBrushProperty,
            UploadFillBrushProperty,
            GridBrushProperty,
            LabelBrushProperty);
    }

    public IBrush? DownloadStrokeBrush
    {
        get => GetValue(DownloadStrokeBrushProperty);
        set => SetValue(DownloadStrokeBrushProperty, value);
    }

    public IBrush? DownloadFillBrush
    {
        get => GetValue(DownloadFillBrushProperty);
        set => SetValue(DownloadFillBrushProperty, value);
    }

    public IBrush? UploadStrokeBrush
    {
        get => GetValue(UploadStrokeBrushProperty);
        set => SetValue(UploadStrokeBrushProperty, value);
    }

    public IBrush? UploadFillBrush
    {
        get => GetValue(UploadFillBrushProperty);
        set => SetValue(UploadFillBrushProperty, value);
    }

    public IBrush? GridBrush
    {
        get => GetValue(GridBrushProperty);
        set => SetValue(GridBrushProperty, value);
    }

    public IBrush? LabelBrush
    {
        get => GetValue(LabelBrushProperty);
        set => SetValue(LabelBrushProperty, value);
    }

    public void PushSample(long downBps, long upBps)
    {
        var down = Math.Max(0, downBps);
        var up = Math.Max(0, upBps);
        if (_samples.Count >= MaxSamples)
        {
            _samples.RemoveAt(0);
        }
        _samples.Add((down, up));
        InvalidateVisual();
    }

    public void SetSamples(IEnumerable<(long DownKbps, long UpKbps)> samples)
    {
        _samples.Clear();
        foreach (var (downKbps, upKbps) in samples.TakeLast(MaxSamples))
        {
            _samples.Add((Math.Max(0, downKbps), Math.Max(0, upKbps)));
        }
        InvalidateVisual();
    }

    public void ClearSamples()
    {
        _samples.Clear();
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        var width = Bounds.Width;
        var height = Bounds.Height;
        if (width < 20 || height < 20)
        {
            return;
        }

        const double padTop = 10;
        const double padBottom = 8;
        var plotHeight = Math.Max(10, height - padTop - padBottom);

        var gridBrush = GridBrush ?? new SolidColorBrush(Color.FromArgb(24, 128, 128, 128));
        var gridPen = new Pen(gridBrush, 1);
        for (var i = 0; i <= 3; i++)
        {
            var y = padTop + (plotHeight * i / 3.0);
            context.DrawLine(gridPen, new Point(0, y), new Point(width, y));
        }

        long maxKbps = MinScaleKbps;
        for (var i = 0; i < _samples.Count; i++)
        {
            if (_samples[i].DownBps > maxKbps)
            {
                maxKbps = _samples[i].DownBps;
            }
            if (_samples[i].UpBps > maxKbps)
            {
                maxKbps = _samples[i].UpBps;
            }
        }

        var peakLabel = $"{Utils.HumanFy(maxKbps)}/s";
        var labelBrush = LabelBrush ?? new SolidColorBrush(Color.FromArgb(180, 120, 124, 145));
        var formatted = new FormattedText(
            peakLabel,
            CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight,
            Typeface.Default,
            11,
            labelBrush);
        context.DrawText(formatted, new Point(Math.Max(0, width - formatted.Width - 6), 2));

        if (_samples.Count < 2)
        {
            return;
        }

        DrawSeries(
            context,
            width,
            padTop,
            plotHeight,
            maxKbps,
            useUpload: true,
            UploadStrokeBrush ?? new SolidColorBrush(Color.Parse("#BA7517")),
            UploadFillBrush ?? new SolidColorBrush(Color.FromArgb(36, 186, 117, 23)));

        DrawSeries(
            context,
            width,
            padTop,
            plotHeight,
            maxKbps,
            useUpload: false,
            DownloadStrokeBrush ?? new SolidColorBrush(Color.Parse("#534AB7")),
            DownloadFillBrush ?? new SolidColorBrush(Color.FromArgb(46, 83, 74, 183)));
    }

    private void DrawSeries(
        DrawingContext context,
        double width,
        double padTop,
        double plotHeight,
        long maxBps,
        bool useUpload,
        IBrush stroke,
        IBrush fill)
    {
        var count = _samples.Count;
        var bottomY = padTop + plotHeight;
        var points = new List<Point>(count);

        for (var i = 0; i < count; i++)
        {
            var slot = MaxSamples - count + i;
            var x = width * slot / (MaxSamples - 1.0);
            var val = useUpload ? _samples[i].UpBps : _samples[i].DownBps;
            var ratio = Math.Clamp(val / (double)maxBps, 0.0, 1.0);
            var y = bottomY - (ratio * plotHeight);
            points.Add(new Point(x, y));
        }

        var areaGeometry = new StreamGeometry();
        using (var ctx = areaGeometry.Open())
        {
            ctx.BeginFigure(new Point(points[0].X, bottomY), isFilled: true);
            for (var i = 0; i < points.Count; i++)
            {
                ctx.LineTo(points[i]);
            }
            ctx.LineTo(new Point(points[^1].X, bottomY));
            ctx.EndFigure(isClosed: true);
        }
        context.DrawGeometry(fill, null, areaGeometry);

        var strokeGeometry = new StreamGeometry();
        using (var ctx = strokeGeometry.Open())
        {
            ctx.BeginFigure(points[0], isFilled: false);
            for (var i = 1; i < points.Count; i++)
            {
                ctx.LineTo(points[i]);
            }
            ctx.EndFigure(isClosed: false);
        }
        context.DrawGeometry(null, new Pen(stroke, 2, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), strokeGeometry);
    }
}
