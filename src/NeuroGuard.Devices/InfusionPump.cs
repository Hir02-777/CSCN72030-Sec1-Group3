using System.Globalization;
using NeuroGuard.Core.Messaging;
using NeuroGuard.Core.Time;

namespace NeuroGuard.Devices;

/// <summary>
/// Replays simulated IV telemetry from seconds,rate_ml_per_hour,remaining_percent,blocked.
/// Value is flow in mL/h, SecondaryValue is remaining percent and TextValue is the pump state.
/// A rate command overrides subsequent CSV rates; a blocked or empty pump still reports zero flow.
/// </summary>
public sealed class InfusionPump : ControllableSensor
{
    /// <summary>Name of the requested flow-rate setting.</summary>
    public const string RateSetting = "RateMlPerHour";

    /// <summary>Minimum requested flow rate; zero stops the pump.</summary>
    public const double MinRate = 0;

    /// <summary>Maximum simulated flow rate, matching the existing Controls page.</summary>
    public const double MaxRate = 250;

    private readonly object _gate = new();
    private double? _setRate;
    private double _lastRate;
    private double? _remaining;
    private bool _blocked;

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

    /// <summary>Requested rate, or the last CSV rate before a command has been accepted.</summary>
    public double RateMlPerHour
    {
        get { lock (_gate) return _setRate ?? _lastRate; }
    }

    /// <inheritdoc />
    public override IReadOnlyDictionary<string, string> GetSettings() =>
        new Dictionary<string, string> { [RateSetting] = RateMlPerHour.ToString(CultureInfo.InvariantCulture) };

    /// <inheritdoc />
    protected override string? TryApply(ControlCommand command)
    {
        if (!double.TryParse(command.NewValue, NumberStyles.Float, CultureInfo.InvariantCulture, out var rate)
            || !double.IsFinite(rate) || rate < MinRate || rate > MaxRate)
            return $"{RateSetting} must be 0-250 mL/h (got \"{command.NewValue}\")";

        DeviceReading reading;
        lock (_gate)
        {
            _setRate = rate;
            reading = CurrentReading();
        }
        Bus.Publish(reading);
        return null;
    }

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
        var (rate, remaining) = Parse(fields);
        lock (_gate)
        {
            _lastRate = rate;
            _remaining = remaining;
            _blocked = Field(fields, 3) == 1;
            return CurrentReading();
        }
    }

    // The setting is a requested rate, not proof of delivered fluid. CSV blockage and empty volume win.
    private DeviceReading CurrentReading()
    {
        var rate = _blocked || _remaining == 0 ? 0 : _setRate ?? _lastRate;
        return new DeviceReading(Id, DeviceType, PatientId, Clock.Now, rate, Unit,
            DeviceStatus.Normal, _remaining)
        {
            TextValue = _blocked ? "Blocked" : rate == 0 ? "Stopped" : "Running",
        };
    }
}
