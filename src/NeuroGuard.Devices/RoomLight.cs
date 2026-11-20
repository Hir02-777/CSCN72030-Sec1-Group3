using System.Globalization;
using NeuroGuard.Core.Messaging;
using NeuroGuard.Core.Time;

namespace NeuroGuard.Devices;

/// <summary>
/// Replays seconds,brightness_percent. An accepted command overrides subsequent CSV brightness values.
/// Zero is off and 100 is full brightness.
/// </summary>
public sealed class RoomLight : ControllableSensor
{
    /// <summary>Name of the brightness setting.</summary>
    public const string BrightnessSetting = "BrightnessPercent";

    /// <summary>Lowest brightness (off).</summary>
    public const double MinBrightness = 0;

    /// <summary>Highest brightness (fully on).</summary>
    public const double MaxBrightness = 100;

    private readonly object _gate = new();
    private double? _setBrightness;
    private double _lastBrightness;

    /// <summary>Creates a light using in-memory CSV lines.</summary>
    public RoomLight(string id, string patientId, IEnumerable<string> csvLines, IMessageBus bus,
        IClock? clock = null, Action<string>? onWarning = null)
        : base(id, patientId, csvLines, bus, clock, onWarning) { }

    /// <summary>Creates a light using a CSV file.</summary>
    public RoomLight(string id, string patientId, string csvPath, IMessageBus bus,
        IClock? clock = null, Action<string>? onWarning = null)
        : base(id, patientId, csvPath, bus, clock, onWarning) { }

    /// <inheritdoc />
    public override string Name => "Room Light";

    /// <inheritdoc />
    public override string DeviceType => "RoomLight";

    /// <inheritdoc />
    public override string Unit => "%";

    /// <summary>Accepted brightness, or the most recent CSV brightness before a command.</summary>
    public double BrightnessPercent
    {
        get { lock (_gate) return _setBrightness ?? _lastBrightness; }
    }

    /// <inheritdoc />
    public override IReadOnlyDictionary<string, string> GetSettings() =>
        new Dictionary<string, string> { [BrightnessSetting] = BrightnessPercent.ToString(CultureInfo.InvariantCulture) };

    /// <inheritdoc />
    protected override string? TryApply(ControlCommand command)
    {
        if (!double.TryParse(command.NewValue, NumberStyles.Float, CultureInfo.InvariantCulture, out var brightness)
            || !double.IsFinite(brightness) || brightness < MinBrightness || brightness > MaxBrightness)
            return $"{BrightnessSetting} must be 0-100% (got \"{command.NewValue}\")";

        lock (_gate) _setBrightness = brightness;
        Bus.Publish(new DeviceReading(Id, DeviceType, PatientId, Clock.Now, brightness, Unit));
        return null;
    }

    /// <inheritdoc />
    protected override (double Value, double? SecondaryValue) Parse(string[] fields)
    {
        if (fields.Length != 2) throw new FormatException("expected seconds and brightness percent");
        var brightness = Field(fields, 1);
        if (!double.IsFinite(brightness) || brightness < MinBrightness || brightness > MaxBrightness)
            throw new FormatException("brightness percent must be between 0 and 100");
        lock (_gate)
        {
            _lastBrightness = brightness;
            return (_setBrightness ?? brightness, null);
        }
    }
}
