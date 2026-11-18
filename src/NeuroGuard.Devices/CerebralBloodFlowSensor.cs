using NeuroGuard.Core.Messaging;
using NeuroGuard.Core.Time;

namespace NeuroGuard.Devices;

/// <summary>Simulated cerebral blood flow sensor (bioimpedance index). CSV columns: <c>seconds,cbf_index</c>.</summary>
public sealed class CerebralBloodFlowSensor : SensorBase
{
    /// <summary>Creates a sensor that replays <paramref name="csvLines"/>.</summary>
    public CerebralBloodFlowSensor(string id, string patientId, IEnumerable<string> csvLines, IMessageBus bus,
        IClock? clock = null, Action<string>? onWarning = null)
        : base(id, patientId, csvLines, bus, clock, onWarning) { }

    /// <summary>Creates a sensor that replays the CSV file at <paramref name="csvPath"/>.</summary>
    public CerebralBloodFlowSensor(string id, string patientId, string csvPath, IMessageBus bus,
        IClock? clock = null, Action<string>? onWarning = null)
        : base(id, patientId, csvPath, bus, clock, onWarning) { }

    /// <inheritdoc />
    public override string Name => "Brain Blood Flow";

    /// <inheritdoc />
    public override string DeviceType => "CerebralBloodFlow";

    /// <inheritdoc />
    public override string Unit => "index";

    /// <inheritdoc />
    protected override (double Value, double? SecondaryValue) Parse(string[] fields) => (Field(fields, 1), null);
}
