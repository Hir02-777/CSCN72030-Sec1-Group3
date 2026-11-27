using NeuroGuard.Core.Messaging;
using NeuroGuard.Core.Time;

namespace NeuroGuard.Devices;

/// <summary>
/// Simulated bed motion sensor. CSV columns: <c>seconds,state</c> with state 0 = In bed, 1 = Restless, 2 = Bed exit.
/// The number travels on the bus; screens show <see cref="StateName"/>.
/// </summary>
public sealed class MotionSensor : SensorBase
{
    /// <summary>State code for "Bed exit".</summary>
    public const int BedExit = 2;

    private static readonly string[] Names = { "In bed", "Restless", "Bed exit" };

    /// <summary>Creates a sensor that replays <paramref name="csvLines"/>.</summary>
    public MotionSensor(string id, string patientId, IEnumerable<string> csvLines, IMessageBus bus,
        IClock? clock = null, Action<string>? onWarning = null)
        : base(id, patientId, csvLines, bus, clock, onWarning) { }

    /// <summary>Creates a sensor that replays the CSV file at <paramref name="csvPath"/>.</summary>
    public MotionSensor(string id, string patientId, string csvPath, IMessageBus bus,
        IClock? clock = null, Action<string>? onWarning = null)
        : base(id, patientId, csvPath, bus, clock, onWarning) { }

    /// <inheritdoc />
    public override string Name => "Motion";

    /// <inheritdoc />
    public override string DeviceType => "Motion";

    /// <inheritdoc />
    public override string Unit => "state";

    /// <summary>The word for a state code, e.g. 2 → "Bed exit"; "Unknown" for anything else.</summary>
    public static string StateName(double state) =>
        state is 0 or 1 or 2 ? Names[(int)state] : "Unknown";

    /// <inheritdoc />
    protected override (double Value, double? SecondaryValue) Parse(string[] fields)
    {
        var state = Field(fields, 1);
        return state is 0 or 1 or 2 ? (state, null) : throw new FormatException($"state {state} is not 0, 1 or 2");
    }
}
