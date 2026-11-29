namespace NeuroGuard.Monitoring;

/// <summary>
/// The alarm limits table, keyed by <see cref="NeuroGuard.Core.Devices.IDevice.DeviceType"/>.
/// DRAFT VALUES – TEAM TO CONFIRM against the SRS before any clinical-looking demo.
/// Sprint 2 monitoring modes will supply alternative tables.
/// </summary>
public static class DraftLimits
{
    /// <summary>Heart rate: alarm &lt; 40 or &gt; 130 bpm; warn &lt; 50 or &gt; 110 bpm. (draft)</summary>
    public static readonly AlarmLimits HeartRate =
        new("Heart rate", "bpm", WarnLow: 50, WarnHigh: 110, AlarmLow: 40, AlarmHigh: 130);

    /// <summary>Systolic blood pressure: alarm &lt; 90 or &gt; 180 mmHg; warn &lt; 100 or &gt; 160 mmHg. (draft)</summary>
    public static readonly AlarmLimits BloodPressure =
        new("Systolic BP", "mmHg", WarnLow: 100, WarnHigh: 160, AlarmLow: 90, AlarmHigh: 180);

    /// <summary>SpO2: alarm &lt; 90 %; warn &lt; 94 %. No upper limit. (draft)</summary>
    public static readonly AlarmLimits SpO2 =
        new("SpO2", "%", WarnLow: 94, WarnHigh: null, AlarmLow: 90, AlarmHigh: null);

    /// <summary>Cerebral blood flow (bioimpedance index): alarm &lt; 0.70; warn &lt; 0.85. No upper limit. (draft – team to confirm)</summary>
    public static readonly AlarmLimits CerebralBloodFlow =
        new("Brain blood flow", "index", WarnLow: 0.85, WarnHigh: null, AlarmLow: 0.70, AlarmHigh: null);

    /// <summary>
    /// Bed motion state (0 In bed, 1 Restless, 2 Bed exit): alarm on bed exit only. (draft – team to confirm)
    /// shortcut: "Bed 3" is fixed because the demo has one patient (P003); derive it from a patient→bed map when beds are added.
    /// </summary>
    public static readonly AlarmLimits Motion =
        new("Motion", "state", WarnLow: null, WarnHigh: null, AlarmLow: null, AlarmHigh: 1.5)
        {
            AlarmReason = "Bed 3: bed exit detected",
        };

    /// <summary>Body temperature: alarm &lt; 35.0 or &gt; 39.0 °C; warn &lt; 36.0 or &gt; 38.0 °C. (draft – values from Marcus's S2-02 tests)</summary>
    public static readonly AlarmLimits Temperature =
        new("Temperature", "°C", WarnLow: 36.0, WarnHigh: 38.0, AlarmLow: 35.0, AlarmHigh: 39.0);

    /// <summary>Default table used by the AlertManager.</summary>
    public static readonly IReadOnlyDictionary<string, AlarmLimits> Table = new Dictionary<string, AlarmLimits>
    {
        ["HeartRate"] = HeartRate,
        ["BloodPressure"] = BloodPressure,
        ["SpO2"] = SpO2,
        ["CerebralBloodFlow"] = CerebralBloodFlow,
        ["Motion"] = Motion,
        ["Thermometer"] = Temperature,
    };
}
