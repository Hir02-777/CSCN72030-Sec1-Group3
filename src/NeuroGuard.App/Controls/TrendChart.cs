using System.Collections.Specialized;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace NeuroGuard.App.Controls;

/// <summary>
/// Small line chart of the last <see cref="Capacity"/> readings for heart rate, systolic BP and SpO2:
/// thin lines with dots, light gridlines, y-axis <see cref="Minimum"/>–<see cref="Maximum"/>.
/// Redraws whenever one of the bound collections changes.
/// </summary>
public sealed class TrendChart : Control
{
    /// <summary>Heart-rate values, oldest first.</summary>
    public static readonly StyledProperty<IReadOnlyList<double>?> HeartRateProperty =
        AvaloniaProperty.Register<TrendChart, IReadOnlyList<double>?>(nameof(HeartRate));
    /// <summary>Systolic BP values, oldest first.</summary>
    public static readonly StyledProperty<IReadOnlyList<double>?> SystolicProperty =
        AvaloniaProperty.Register<TrendChart, IReadOnlyList<double>?>(nameof(Systolic));
    /// <summary>SpO2 values, oldest first.</summary>
    public static readonly StyledProperty<IReadOnlyList<double>?> SpO2Property =
        AvaloniaProperty.Register<TrendChart, IReadOnlyList<double>?>(nameof(SpO2));
    /// <summary>Line colour for heart rate.</summary>
    public static readonly StyledProperty<IBrush?> HeartRateBrushProperty = AvaloniaProperty.Register<TrendChart, IBrush?>(nameof(HeartRateBrush));
    /// <summary>Line colour for systolic BP.</summary>
    public static readonly StyledProperty<IBrush?> SystolicBrushProperty = AvaloniaProperty.Register<TrendChart, IBrush?>(nameof(SystolicBrush));
    /// <summary>Line colour for SpO2.</summary>
    public static readonly StyledProperty<IBrush?> SpO2BrushProperty = AvaloniaProperty.Register<TrendChart, IBrush?>(nameof(SpO2Brush));
    /// <summary>Gridline colour.</summary>
    public static readonly StyledProperty<IBrush?> GridBrushProperty = AvaloniaProperty.Register<TrendChart, IBrush?>(nameof(GridBrush), Brushes.LightGray);
    /// <summary>Axis label colour.</summary>
    public static readonly StyledProperty<IBrush?> LabelBrushProperty = AvaloniaProperty.Register<TrendChart, IBrush?>(nameof(LabelBrush), Brushes.Gray);
    /// <summary>Bottom of the y-axis.</summary>
    public static readonly StyledProperty<double> MinimumProperty = AvaloniaProperty.Register<TrendChart, double>(nameof(Minimum));
    /// <summary>Top of the y-axis.</summary>
    public static readonly StyledProperty<double> MaximumProperty = AvaloniaProperty.Register<TrendChart, double>(nameof(Maximum), 200);
    /// <summary>Number of readings across the x-axis (newest at the right edge).</summary>
    public static readonly StyledProperty<int> CapacityProperty = AvaloniaProperty.Register<TrendChart, int>(nameof(Capacity), 60);

    private const double AxisLeft = 30, AxisBottom = 20, LabelSize = 10, DotRadius = 2.5, LineWidth = 1.5;

    static TrendChart() => AffectsRender<TrendChart>(HeartRateProperty, SystolicProperty, SpO2Property, HeartRateBrushProperty,
        SystolicBrushProperty, SpO2BrushProperty, GridBrushProperty, LabelBrushProperty, MinimumProperty, MaximumProperty, CapacityProperty);

    /// <summary>Heart-rate values, oldest first.</summary>
    public IReadOnlyList<double>? HeartRate { get => GetValue(HeartRateProperty); set => SetValue(HeartRateProperty, value); }
    /// <summary>Systolic BP values, oldest first.</summary>
    public IReadOnlyList<double>? Systolic { get => GetValue(SystolicProperty); set => SetValue(SystolicProperty, value); }
    /// <summary>SpO2 values, oldest first.</summary>
    public IReadOnlyList<double>? SpO2 { get => GetValue(SpO2Property); set => SetValue(SpO2Property, value); }
    /// <summary>Line colour for heart rate.</summary>
    public IBrush? HeartRateBrush { get => GetValue(HeartRateBrushProperty); set => SetValue(HeartRateBrushProperty, value); }
    /// <summary>Line colour for systolic BP.</summary>
    public IBrush? SystolicBrush { get => GetValue(SystolicBrushProperty); set => SetValue(SystolicBrushProperty, value); }
    /// <summary>Line colour for SpO2.</summary>
    public IBrush? SpO2Brush { get => GetValue(SpO2BrushProperty); set => SetValue(SpO2BrushProperty, value); }
    /// <summary>Gridline colour.</summary>
    public IBrush? GridBrush { get => GetValue(GridBrushProperty); set => SetValue(GridBrushProperty, value); }
    /// <summary>Axis label colour.</summary>
    public IBrush? LabelBrush { get => GetValue(LabelBrushProperty); set => SetValue(LabelBrushProperty, value); }
    /// <summary>Bottom of the y-axis.</summary>
    public double Minimum { get => GetValue(MinimumProperty); set => SetValue(MinimumProperty, value); }
    /// <summary>Top of the y-axis.</summary>
    public double Maximum { get => GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }
    /// <summary>Number of readings across the x-axis.</summary>
    public int Capacity { get => GetValue(CapacityProperty); set => SetValue(CapacityProperty, value); }

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != HeartRateProperty && change.Property != SystolicProperty && change.Property != SpO2Property) return;
        if (change.OldValue is INotifyCollectionChanged oldList) oldList.CollectionChanged -= OnSeriesChanged;
        if (change.NewValue is INotifyCollectionChanged newList) newList.CollectionChanged += OnSeriesChanged;
    }

    private void OnSeriesChanged(object? sender, NotifyCollectionChangedEventArgs e) => InvalidateVisual();

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        var plot = new Rect(AxisLeft, LabelSize / 2, Bounds.Width - AxisLeft - 4, Bounds.Height - AxisBottom - LabelSize / 2);
        if (plot.Width <= 0 || plot.Height <= 0 || Maximum <= Minimum || Capacity < 2) return;

        var typeface = new Typeface(TextElement.GetFontFamily(this));
        var grid = new Pen(GridBrush, 1);
        FormattedText Label(string text) => new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, LabelSize, LabelBrush);
        double Y(double v) => plot.Bottom - (Math.Clamp(v, Minimum, Maximum) - Minimum) / (Maximum - Minimum) * plot.Height;
        double X(int slot) => plot.Left + plot.Width * slot / (Capacity - 1);

        // Horizontal gridlines + y labels every quarter of the range (0, 50, 100, 150, 200).
        for (var i = 0; i <= 4; i++)
        {
            var value = Minimum + (Maximum - Minimum) * i / 4;
            var y = Y(value);
            context.DrawLine(grid, new Point(plot.Left, y), new Point(plot.Right, y));
            var label = Label(value.ToString("0", CultureInfo.InvariantCulture));
            context.DrawText(label, new Point(AxisLeft - 8 - label.Width, y - label.Height / 2));
        }

        // Vertical gridlines + x labels in seconds before now.
        for (var i = 0; i <= 4; i++)
        {
            var slot = (Capacity - 1) * i / 4;
            var x = X(slot);
            context.DrawLine(grid, new Point(x, plot.Top), new Point(x, plot.Bottom));
            var secondsAgo = Capacity - 1 - slot;
            var label = Label(secondsAgo == 0 ? "now" : $"-{secondsAgo} s");
            context.DrawText(label, new Point(Math.Clamp(x - label.Width / 2, plot.Left, plot.Right - label.Width), plot.Bottom + 6));
        }

        DrawSeries(context, SpO2, SpO2Brush, X, Y);
        DrawSeries(context, Systolic, SystolicBrush, X, Y);
        DrawSeries(context, HeartRate, HeartRateBrush, X, Y);
    }

    private void DrawSeries(DrawingContext context, IReadOnlyList<double>? values, IBrush? brush, Func<int, double> x, Func<double, double> y)
    {
        if (values is null || values.Count == 0 || brush is null) return;
        var first = Math.Max(0, values.Count - Capacity);
        var offset = Capacity - (values.Count - first); // newest value sits at the right edge
        var points = Enumerable.Range(first, values.Count - first)
            .Select(i => new Point(x(offset + i - first), y(values[i])))
            .ToArray();

        var line = new StreamGeometry();
        using (var g = line.Open())
        {
            g.BeginFigure(points[0], false);
            foreach (var p in points.Skip(1)) g.LineTo(p);
            g.EndFigure(false);
        }
        context.DrawGeometry(null, new Pen(brush, LineWidth, lineJoin: PenLineJoin.Round), line);
        foreach (var p in points) context.DrawEllipse(brush, null, p, DotRadius, DotRadius);
    }
}
