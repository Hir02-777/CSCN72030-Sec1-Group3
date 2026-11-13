using NeuroGuard.Core.Messaging;
using NeuroGuard.Core.Time;

namespace NeuroGuard.Devices;

/// <summary>Simulated blood-pressure monitor. CSV columns: <c>seconds,systolic,diastolic</c>. Value = systolic, SecondaryValue = diastolic.</summary>
public sealed class BloodPressureMonitor : SensorBase
{
    /// <summary>Creates a monitor that replays <paramref name="csvLines"/>.</summary>
    public BloodPressureMonitor(string id, string patientId, IEnumerable<string> csvLines, IMessageBus bus,
        IClock? clock = null, Action<string>? onWarning = null)
        : base(id, patientId, csvLines, bus, clock, onWarning) { }

    /// <summary>Creates a monitor that replays the CSV file at <paramref name="csvPath"/>.</summary>
    public BloodPressureMonitor(string id, string patientId, string csvPath, IMessageBus bus,
        IClock? clock = null, Action<string>? onWarning = null)
        : base(id, patientId, csvPath, bus, clock, onWarning) { }

    /// <inheritdoc />
    public override string Name => "Blood Pressure";

    /// <inheritdoc />
    public override string DeviceType => "BloodPressure";

    /// <inheritdoc />
    public override string Unit => "mmHg";

    /// <inheritdoc />
    protected override (double Value, double? SecondaryValue) Parse(string[] fields) => (Field(fields, 1), Field(fields, 2));
}
