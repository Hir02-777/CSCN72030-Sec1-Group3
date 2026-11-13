using NeuroGuard.Core.Messaging;
using NeuroGuard.Core.Time;

namespace NeuroGuard.Devices;

/// <summary>Simulated heart-rate monitor. CSV columns: <c>seconds,bpm</c>.</summary>
public sealed class HeartRateMonitor : SensorBase
{
    /// <summary>Creates a monitor that replays <paramref name="csvLines"/>.</summary>
    public HeartRateMonitor(string id, string patientId, IEnumerable<string> csvLines, IMessageBus bus,
        IClock? clock = null, Action<string>? onWarning = null)
        : base(id, patientId, csvLines, bus, clock, onWarning) { }

    /// <summary>Creates a monitor that replays the CSV file at <paramref name="csvPath"/>.</summary>
    public HeartRateMonitor(string id, string patientId, string csvPath, IMessageBus bus,
        IClock? clock = null, Action<string>? onWarning = null)
        : base(id, patientId, csvPath, bus, clock, onWarning) { }

    /// <inheritdoc />
    public override string Name => "Heart Rate";

    /// <inheritdoc />
    public override string DeviceType => "HeartRate";

    /// <inheritdoc />
    public override string Unit => "bpm";

    /// <inheritdoc />
    protected override (double Value, double? SecondaryValue) Parse(string[] fields) => (Field(fields, 1), null);
}
