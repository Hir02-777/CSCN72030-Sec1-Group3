using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace NeuroGuard.App.Controls;

/// <summary>
/// Horizontal gradient bar (red – amber – green – amber – red) with tick labels at the limits and a marker
/// at the current value. Limits are nullable; a missing limit is not drawn.
/// </summary>
public sealed class RangeBar : Control
{
    /// <summary>Lowest value on the scale.</summary>
    public static readonly StyledProperty<double> MinimumProperty = AvaloniaProperty.Register<RangeBar, double>(nameof(Minimum));
    /// <summary>Highest value on the scale.</summary>
    public static readonly StyledProperty<double> MaximumProperty = AvaloniaProperty.Register<RangeBar, double>(nameof(Maximum), 100);
    /// <summary>Current value; null hides the marker.</summary>
    public static readonly StyledProperty<double?> ValueProperty = AvaloniaProperty.Register<RangeBar, double?>(nameof(Value));
    /// <summary>Alarm below this value.</summary>
    public static readonly StyledProperty<double?> AlarmLowProperty = AvaloniaProperty.Register<RangeBar, double?>(nameof(AlarmLow));
    /// <summary>Warning below this value.</summary>
    public static readonly StyledProperty<double?> WarnLowProperty = AvaloniaProperty.Register<RangeBar, double?>(nameof(WarnLow));
    /// <summary>Warning above this value.</summary>
    public static readonly StyledProperty<double?> WarnHighProperty = AvaloniaProperty.Register<RangeBar, double?>(nameof(WarnHigh));
    /// <summary>Alarm above this value.</summary>
    public static readonly StyledProperty<double?> AlarmHighProperty = AvaloniaProperty.Register<RangeBar, double?>(nameof(AlarmHigh));
    /// <summary>Colour of the normal zone.</summary>
    public static readonly StyledProperty<Color> NormalColorProperty = AvaloniaProperty.Register<RangeBar, Color>(nameof(NormalColor), Colors.Green);
    /// <summary>Colour of the warning zones.</summary>
    public static readonly StyledProperty<Color> WarningColorProperty = AvaloniaProperty.Register<RangeBar, Color>(nameof(WarningColor), Colors.Orange);
    /// <summary>Colour of the alarm zones.</summary>
    public static readonly StyledProperty<Color> AlarmColorProperty = AvaloniaProperty.Register<RangeBar, Color>(nameof(AlarmColor), Colors.Red);
    /// <summary>Brush for tick labels.</summary>
    public static readonly StyledProperty<IBrush?> TickBrushProperty = AvaloniaProperty.Register<RangeBar, IBrush?>(nameof(TickBrush), Brushes.Gray);

    private const double BarTop = 8, BarHeight = 8, MarkerRadius = 7, LabelTop = 24, LabelSize = 10;

    static RangeBar() => AffectsRender<RangeBar>(MinimumProperty, MaximumProperty, ValueProperty, AlarmLowProperty,
        WarnLowProperty, WarnHighProperty, AlarmHighProperty, NormalColorProperty, WarningColorProperty, AlarmColorProperty,
        TickBrushProperty);

    /// <summary>Lowest value on the scale.</summary>
    public double Minimum { get => GetValue(MinimumProperty); set => SetValue(MinimumProperty, value); }
    /// <summary>Highest value on the scale.</summary>
    public double Maximum { get => GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }
    /// <summary>Current value; null hides the marker.</summary>
    public double? Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    /// <summary>Alarm below this value.</summary>
    public double? AlarmLow { get => GetValue(AlarmLowProperty); set => SetValue(AlarmLowProperty, value); }
    /// <summary>Warning below this value.</summary>
    public double? WarnLow { get => GetValue(WarnLowProperty); set => SetValue(WarnLowProperty, value); }
    /// <summary>Warning above this value.</summary>
    public double? WarnHigh { get => GetValue(WarnHighProperty); set => SetValue(WarnHighProperty, value); }
    /// <summary>Alarm above this value.</summary>
    public double? AlarmHigh { get => GetValue(AlarmHighProperty); set => SetValue(AlarmHighProperty, value); }
    /// <summary>Colour of the normal zone.</summary>
    public Color NormalColor { get => GetValue(NormalColorProperty); set => SetValue(NormalColorProperty, value); }
    /// <summary>Colour of the warning zones.</summary>
    public Color WarningColor { get => GetValue(WarningColorProperty); set => SetValue(WarningColorProperty, value); }
    /// <summary>Colour of the alarm zones.</summary>
    public Color AlarmColor { get => GetValue(AlarmColorProperty); set => SetValue(AlarmColorProperty, value); }
    /// <summary>Brush for tick labels.</summary>
    public IBrush? TickBrush { get => GetValue(TickBrushProperty); set => SetValue(TickBrushProperty, value); }

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize) => new(0, LabelTop + LabelSize + 4);

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        var width = Bounds.Width;
        if (width <= 0 || Maximum <= Minimum) return;
        double Fraction(double v) => Math.Clamp((v - Minimum) / (Maximum - Minimum), 0, 1);

        // Gradient: alarm at the ends, warning at the alarm limits, normal between the warning limits.
        var stops = new GradientStops { new(AlarmColor, 0) };
        void Stop(double? at, Color color) { if (at is { } v) stops.Add(new GradientStop(color, Fraction(v))); }
        Stop(AlarmLow, WarningColor);
        Stop(WarnLow, NormalColor);
        Stop(WarnHigh, NormalColor);
        Stop(AlarmHigh, WarningColor);
        stops.Add(new GradientStop(AlarmColor, 1));
        var gradient = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
            GradientStops = stops,
        };
        context.DrawRectangle(gradient, null, new Rect(0, BarTop, width, BarHeight), BarHeight / 2, BarHeight / 2);

        // Tick labels at the scale ends and at every limit.
        var typeface = new Typeface(TextElement.GetFontFamily(this));
        var previousEnd = double.NegativeInfinity;
        foreach (var tick in new[] { Minimum, AlarmLow, WarnLow, WarnHigh, AlarmHigh, Maximum }.OfType<double>().Distinct().Order())
        {
            var text = new FormattedText(tick.ToString("0.#", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, typeface, LabelSize, TickBrush);
            // Centre on the tick, but keep inside the bar and at least 4 px clear of the previous label.
            var x = Math.Clamp(Math.Max(Fraction(tick) * width - text.Width / 2, previousEnd + 4), 0, width - text.Width);
            context.DrawText(text, new Point(x, LabelTop));
            previousEnd = x + text.Width;
        }

        // Marker: white dot ringed in the zone colour.
        if (Value is { } value)
        {
            var zone = value < AlarmLow || value > AlarmHigh ? AlarmColor
                : value < WarnLow || value > WarnHigh ? WarningColor
                : NormalColor;
            var cx = Math.Clamp(Fraction(value) * width, MarkerRadius, width - MarkerRadius);
            context.DrawEllipse(Brushes.White, new Pen(new SolidColorBrush(zone), 3),
                new Point(cx, BarTop + BarHeight / 2), MarkerRadius, MarkerRadius);
        }
    }
}
