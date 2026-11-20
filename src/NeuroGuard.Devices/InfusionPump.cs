using NeuroGuard.Core.Messaging;
using NeuroGuard.Core.Time;

namespace NeuroGuard.Devices;

/// <summary>
/// Replays simulated IV telemetry from seconds,rate_ml_per_hour,remaining_percent,blocked.
/// Value is flow in mL/h, SecondaryValue is remaining percent and TextValue is the pump state.
/// This telemetry class does not yet accept control commands.
/// </summary>
public sealed class InfusionPump : SensorBase
{
    /// <summary>Creates a pump using in-memory CSV lines.</summary>
    public InfusionPump(string id, string patientId, IEnumerable<string> csvLines, IMessageBus bus,
        IClock? clock = null, Action<string>? onWarning = null)
        : base(id, patientId, csvLines, bus, clock, onWarning) { }

    /// <summary>Creates a pump using a CSV file.</summary>
    public InfusionPump(string id, string patientId, string csvPath, IMessageBus bus,
        IClock? clock = null, Action<string>? onWarning = null)
        : base(id, patientId, csvPath, bus, clock, onWarning) { }

    /// <inheritdoc />
    public override string Name => "IV Infusion Pump";

    /// <inheritdoc />
    public override string DeviceType => "InfusionPump";

    /// <inheritdoc />
    public override string Unit => "mL/h";

    /// <inheritdoc />
    protected override (double Value, double? SecondaryValue) Parse(string[] fields)
    {
        if (fields.Length != 4) throw new FormatException("expected seconds, rate, remaining percent and blocked (0 or 1)");
        var rate = Field(fields, 1);
        var remaining = Field(fields, 2);
        var blocked = Field(fields, 3);
        if (!double.IsFinite(rate) || rate < 0)
            throw new FormatException("flow rate must be a finite nonnegative number");
        if (!double.IsFinite(remaining) || remaining < 0 || remaining > 100)
            throw new FormatException("remaining percent must be between 0 and 100");
        if (blocked is not (0 or 1)) throw new FormatException("blocked must be 0 or 1");
        return (rate, remaining);
    }

    /// <inheritdoc />
    protected override DeviceReading ParseReading(string[] fields)
    {
        var reading = base.ParseReading(fields);
        // Derive the state from this same row, without mutable parsing state shared by timer callbacks.
        return reading with { TextValue = Field(fields, 3) == 1 ? "Blocked" : reading.Value == 0 ? "Stopped" : "Running" };
    }
}
