using System.Globalization;
using NeuroGuard.Core.Messaging;
using NeuroGuard.Core.Time;

namespace NeuroGuard.Devices;

/// <summary>
/// Simulated smart bed. CSV columns: <c>seconds,head_angle_degrees</c> (the angle the bed reports on its own).
/// Setting <see cref="HeadAngleSetting"/> (0–45°) moves the head of the bed: the new angle is published at once
/// as a <see cref="DeviceReading"/>, and later readings report it instead of the CSV value.
/// </summary>
public sealed class SmartBed : ControllableSensor
{
    /// <summary>Name of the head-angle setting.</summary>
    public const string HeadAngleSetting = "HeadAngleDegrees";

    /// <summary>Lowest allowed angle.</summary>
    public const double MinAngle = 0;

    /// <summary>Highest allowed angle.</summary>
    public const double MaxAngle = 45;

    private readonly object _gate = new();
    private double? _setAngle;
    private double _lastAngle;

    /// <summary>Creates a bed that replays <paramref name="csvLines"/>.</summary>
    public SmartBed(string id, string patientId, IEnumerable<string> csvLines, IMessageBus bus,
        IClock? clock = null, Action<string>? onWarning = null)
        : base(id, patientId, csvLines, bus, clock, onWarning) { }

    /// <summary>Creates a bed that replays the CSV file at <paramref name="csvPath"/>.</summary>
    public SmartBed(string id, string patientId, string csvPath, IMessageBus bus,
        IClock? clock = null, Action<string>? onWarning = null)
        : base(id, patientId, csvPath, bus, clock, onWarning) { }

    /// <inheritdoc />
    public override string Name => "Smart Bed";

    /// <inheritdoc />
    public override string DeviceType => "SmartBed";

    /// <inheritdoc />
    public override string Unit => "°";

    /// <summary>Current head angle: the nurse's setting, else the last reported angle.</summary>
    public double HeadAngle
    {
        get { lock (_gate) return _setAngle ?? _lastAngle; }
    }

    /// <inheritdoc />
    public override IReadOnlyDictionary<string, string> GetSettings() =>
        new Dictionary<string, string> { [HeadAngleSetting] = HeadAngle.ToString("0.#", CultureInfo.InvariantCulture) };

    /// <inheritdoc />
    protected override string? TryApply(ControlCommand command)
    {
        if (!double.TryParse(command.NewValue, NumberStyles.Float, CultureInfo.InvariantCulture, out var angle)
            || !(angle >= MinAngle && angle <= MaxAngle)) // also rejects NaN
            return $"{HeadAngleSetting} must be {MinAngle}–{MaxAngle}° (got \"{command.NewValue}\")";

        lock (_gate) _setAngle = angle;
        Bus.Publish(new DeviceReading(Id, DeviceType, PatientId, Clock.Now, angle, Unit));
        return null;
    }

    /// <inheritdoc />
    protected override (double Value, double? SecondaryValue) Parse(string[] fields)
    {
        var reported = Field(fields, 1);
        lock (_gate)
        {
            _lastAngle = reported;
            return (_setAngle ?? reported, null);
        }
    }
}
