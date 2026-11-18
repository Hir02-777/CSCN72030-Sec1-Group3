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

    private static string Format(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
}
