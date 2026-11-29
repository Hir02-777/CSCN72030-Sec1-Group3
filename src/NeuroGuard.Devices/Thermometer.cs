
using NeuroGuard.Core.Messaging;
using NeuroGuard.Core.Time;

namespace NeuroGuard.Devices;
public sealed class Thermometer : SensorBase
{
    public Thermometer(
        string id,
        string patientId,
        IEnumerable<string> csvLines,
        IMessageBus bus,
        IClock? clock = null,
        Action<string>? onWarning = null)
        : base(id, patientId, csvLines, bus, clock, onWarning)
    {
    }

    public Thermometer(
        string id,
        string patientId,
        string csvPath,
        IMessageBus bus,
        IClock? clock = null,
        Action<string>? onWarning = null)
        : base(id, patientId, csvPath, bus, clock, onWarning)
    {
    }

    public override string Name => "Temperature"; // tile label, like "Heart Rate"

    public override string DeviceType => "Thermometer";

    public override string Unit => "°C";

    protected override (double Value, double? SecondaryValue)
        Parse(string[] fields)
    {
        return (Field(fields, 1), null);
    }
}
