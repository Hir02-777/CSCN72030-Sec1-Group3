using System.Globalization;
using NeuroGuard.Core.Messaging;

namespace NeuroGuard.Monitoring;

/// <summary>
/// Warning and alarm thresholds for one vital sign. A null bound is not checked.
/// Comparisons are strict: "above 130" means &gt; 130, "below 40" means &lt; 40.
/// </summary>
public sealed record AlarmLimits(
    string Label,
    string Unit,
    double? WarnLow,
    double? WarnHigh,
    double? AlarmLow,
    double? AlarmHigh)
{
    /// <summary>Fixed reason for a raised alarm (e.g. "Bed 3: bed exit detected"), used instead of "label value unit, limit".</summary>
    public string? AlarmReason { get; init; }

    /// <summary>Classifies <paramref name="value"/> as Normal, Warning or Alarm.</summary>
    public DeviceStatus Classify(double value) => Evaluate(value).Status;

    /// <summary>
    /// Returns the crossed limit in plain words (e.g. "above 130"), the alarm limit taking priority,
    /// or null when the value is normal.
    /// </summary>
    public string? CrossedLimit(double value) => Evaluate(value).Limit;

    private (DeviceStatus Status, string? Limit) Evaluate(double value)
    {
        if (value > AlarmHigh) return (DeviceStatus.Alarm, $"above {Format(AlarmHigh.Value)}");
        if (value < AlarmLow) return (DeviceStatus.Alarm, $"below {Format(AlarmLow.Value)}");
        if (value > WarnHigh) return (DeviceStatus.Warning, $"above {Format(WarnHigh.Value)}");
        if (value < WarnLow) return (DeviceStatus.Warning, $"below {Format(WarnLow.Value)}");
        return (DeviceStatus.Normal, null);
    }

    /// <summary>These limits with one changed, or null if <paramref name="bound"/> is not a limit this vital has.</summary>
    /// <param name="bound">Property name, e.g. "WarnLow"; also the Setting of the command that changes it.</param>
    public AlarmLimits? With(string bound, double value) => bound switch
    {
        nameof(WarnLow) when WarnLow is not null => this with { WarnLow = value },
        nameof(WarnHigh) when WarnHigh is not null => this with { WarnHigh = value },
        nameof(AlarmLow) when AlarmLow is not null => this with { AlarmLow = value },
        nameof(AlarmHigh) when AlarmHigh is not null => this with { AlarmHigh = value },
        _ => null,
    };

    /// <summary>Why these limits cannot be used, in plain words, or null if they are valid: alarm low ≤ warn low &lt; warn high ≤ alarm high.</summary>
    public string? Validate()
    {
        var values = new[] { AlarmLow, WarnLow, WarnHigh, AlarmHigh }.OfType<double>().ToArray();
        if (!values.All(double.IsFinite)) return $"{Label}: limits must be numbers.";
        if (Unit == "%" && values.Any(v => v is < 0 or >= 100)) return $"{Label}: limits must be from 0 to below 100 %.";
        if (values.Any(v => v < 0)) return $"{Label}: limits cannot be negative.";
        if (WarnLow >= WarnHigh)
            return $"{Label}: the low limit ({Format(WarnLow.Value)}) must be lower than the high limit ({Format(WarnHigh.Value)}).";
        if (AlarmLow > WarnLow)
            return $"{Label}: the alarm low limit ({Format(AlarmLow.Value)}) cannot be above the warn low limit ({Format(WarnLow.Value)}).";
        if (AlarmHigh < WarnHigh)
            return $"{Label}: the alarm high limit ({Format(AlarmHigh.Value)}) cannot be below the warn high limit ({Format(WarnHigh.Value)}).";
        return null;
    }

    /// <summary>Limit as text, e.g. "0.85".</summary>
    public static string Format(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
}
