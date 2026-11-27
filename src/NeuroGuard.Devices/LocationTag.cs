using NeuroGuard.Core.Messaging;
using NeuroGuard.Core.Time;

namespace NeuroGuard.Devices;

/// <summary>
/// Replays seconds,location,elapsed_minutes from a simulated stroke-alert timeline.
/// Value is elapsed minutes since the alert and TextValue is the location name.
/// Reaching EOF restarts the simulated scenario, including its elapsed time.
/// </summary>
public sealed class LocationTag : SensorBase
{
    /// <summary>Creates a tag using in-memory CSV lines.</summary>
    public LocationTag(string id, string patientId, IEnumerable<string> csvLines, IMessageBus bus,
        IClock? clock = null, Action<string>? onWarning = null)
        : base(id, patientId, csvLines, bus, clock, onWarning) { }

    /// <summary>Creates a tag using a CSV file.</summary>
    public LocationTag(string id, string patientId, string csvPath, IMessageBus bus,
        IClock? clock = null, Action<string>? onWarning = null)
        : base(id, patientId, csvPath, bus, clock, onWarning) { }

    /// <inheritdoc />
    public override string Name => "Patient Location";

    /// <inheritdoc />
    public override string DeviceType => "LocationTag";

    /// <inheritdoc />
    public override string Unit => "min";

    /// <inheritdoc />
    protected override (double Value, double? SecondaryValue) Parse(string[] fields)
    {
        if (fields.Length != 3 || string.IsNullOrWhiteSpace(fields[1]))
            throw new FormatException("expected seconds, a location name and elapsed minutes");
        var minutes = Field(fields, 2);
        if (!double.IsFinite(minutes) || minutes < 0)
            throw new FormatException("elapsed minutes must be a finite nonnegative number");
        return (minutes, null);
    }

    /// <inheritdoc />
    protected override DeviceReading ParseReading(string[] fields) =>
        base.ParseReading(fields) with { TextValue = fields[1] };
}
