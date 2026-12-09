namespace NeuroGuard.Monitoring;

/// <summary>Settings applied together when the nurse selects a simulated monitoring mode.</summary>
public interface IMonitoringMode
{
    string Name { get; }
    TimeSpan ReadInterval { get; }
    int ReminderMinutes { get; }
    IReadOnlyDictionary<string, AlarmLimits> Limits { get; }
}

public static class MonitoringModes
{
    private sealed record Profile(string Name, TimeSpan ReadInterval, int ReminderMinutes,
        IReadOnlyDictionary<string, AlarmLimits> Limits) : IMonitoringMode;

    // Simulation only. Keep Critical at the original demo values and widen the other bands.
    private static IReadOnlyDictionary<string, AlarmLimits> WithHeartRate(AlarmLimits heartRate) =>
        new System.Collections.ObjectModel.ReadOnlyDictionary<string, AlarmLimits>(
            new Dictionary<string, AlarmLimits>(DraftLimits.Table) { ["HeartRate"] = heartRate });

    public static IMonitoringMode Critical { get; } = new Profile("Critical", TimeSpan.FromSeconds(1), 60,
        WithHeartRate(DraftLimits.HeartRate));
    public static IMonitoringMode Acute { get; } = new Profile("Acute", TimeSpan.FromSeconds(5), 120,
        WithHeartRate(DraftLimits.HeartRate with { WarnLow = 48, WarnHigh = 115, AlarmLow = 38, AlarmHigh = 135 }));
    public static IMonitoringMode Stable { get; } = new Profile("Stable", TimeSpan.FromSeconds(30), 480,
        WithHeartRate(DraftLimits.HeartRate with { WarnLow = 45, WarnHigh = 120, AlarmLow = 35, AlarmHigh = 140 }));

    public static IMonitoringMode Default => Critical;

    public static IReadOnlyList<IMonitoringMode> All { get; } = Array.AsReadOnly(new[] { Critical, Acute, Stable });
}
