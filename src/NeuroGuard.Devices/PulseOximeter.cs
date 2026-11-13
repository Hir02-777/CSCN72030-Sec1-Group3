using NeuroGuard.Core.Messaging;
using NeuroGuard.Core.Time;

namespace NeuroGuard.Devices;

/// <summary>Simulated pulse oximeter. CSV columns: <c>seconds,spo2</c> (percent).</summary>
public sealed class PulseOximeter : SensorBase
{
    /// <summary>Creates a monitor that replays <paramref name="csvLines"/>.</summary>
    public PulseOximeter(string id, string patientId, IEnumerable<string> csvLines, IMessageBus bus,
        IClock? clock = null, Action<string>? onWarning = null)
        : base(id, patientId, csvLines, bus, clock, onWarning) { }

    /// <summary>Creates a monitor that replays the CSV file at <paramref name="csvPath"/>.</summary>
    public PulseOximeter(string id, string patientId, string csvPath, IMessageBus bus,
        IClock? clock = null, Action<string>? onWarning = null)
        : base(id, patientId, csvPath, bus, clock, onWarning) { }

    /// <inheritdoc />
    public override string Name => "SpO2";

    /// <inheritdoc />
    public override string DeviceType => "SpO2";

    /// <inheritdoc />
    public override string Unit => "%";

    /// <inheritdoc />
    protected override (double Value, double? SecondaryValue) Parse(string[] fields) => (Field(fields, 1), null);
}
