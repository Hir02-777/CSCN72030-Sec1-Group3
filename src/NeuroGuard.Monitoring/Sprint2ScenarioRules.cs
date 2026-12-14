
using NeuroGuard.Core.Messaging;

namespace NeuroGuard.Monitoring;

/// <summary>
/// Adds the scenario limits to the mode's table and feeds them from the live devices: pump telemetry becomes separate
/// IV level and IV blockage readings, and the location tag's minutes since the stroke alert warn past 60 until a
/// treatment start is recorded (US-9). Also publishes a <see cref="LocationChangeMessage"/> when the patient moves.
/// shortcut: one patient's location and treatment state; key them by PatientId when beds are added.
/// </summary>
public sealed class Sprint2ScenarioRules : IDisposable
{
    /// <summary>Setting of the <see cref="ControlCommand"/> to the location tag that records the treatment start.</summary>
    public const string TreatmentStartSetting = "TreatmentStart";

    /// <summary>IV bag volume left: warn &lt; 25 %, alarm &lt; 10 %. (draft - team to confirm)</summary>
    private static readonly AlarmLimits IVLevel = new("IV volume left", "%", 25, null, 10, null);

    /// <summary>Minutes since the stroke alert: warn &gt; 60 (SRS US-9).</summary>
    private static readonly AlarmLimits DoorToNeedle = new("No treatment after", "min", null, 60, null, null)
    {
        AlarmReason = "No treatment start 60 min after the stroke alert",
    };

    private readonly object _gate = new(); // device timer threads and the UI thread both get here
    private readonly IDisposable[] _subscriptions;
    private IReadOnlyDictionary<string, AlarmLimits> _modeLimits;
    private DeviceReading? _lastLocation;
    private bool _treatmentStarted;

    private readonly AlertManager _manager;
    private readonly IMessageBus _bus;

    public Sprint2ScenarioRules(AlertManager manager, IMessageBus bus)
    {
        _manager = manager ?? throw new ArgumentNullException(nameof(manager));
        _bus = bus ?? throw new ArgumentNullException(nameof(bus));
        _modeLimits = manager.Limits;
        _subscriptions = new[]
        {
            bus.Subscribe<DeviceReading>(OnReading),
            bus.Subscribe<ControlCommand>(OnCommand),
        };
    }

   
    public void SetMode(IReadOnlyDictionary<string, AlarmLimits> modeLimits)
    {
        ArgumentNullException.ThrowIfNull(modeLimits);
        lock (_gate)
        {
            _modeLimits = modeLimits;
            ApplyLimits();
        }
    }

    private void ApplyLimits()
    {
        var limits = new Dictionary<string, AlarmLimits>(_modeLimits);
        foreach (var (key, label) in new[]
        {
            ("Fall", "Fall detected"),
            ("BedExit", "Bed exit detected"),
            ("IVBlocked", "IV blockage detected")
        })
            limits.TryAdd(key, new AlarmLimits(label, "event", null, null, null, 0) { AlarmReason = label });
        limits.TryAdd("IVLevel", IVLevel);
        // Once treatment is recorded the timer has no limit; setting the table clears a warning that is already showing.
        limits["LocationTag"] = _treatmentStarted ? DoorToNeedle with { WarnHigh = null } : DoorToNeedle;
        _manager.Limits = limits;
    }

    private void OnReading(DeviceReading reading)
    {
        if (reading.DeviceType == "InfusionPump")
        {
            if (reading.SecondaryValue is { } remaining) ReportIVLevel(reading.PatientId, remaining, reading.Timestamp);
            ReportIVBlocked(reading.PatientId, reading.TextValue == "Blocked", reading.Timestamp);
        }
        else if (reading.DeviceType == "LocationTag") OnLocation(reading);
    }

    private void OnLocation(DeviceReading reading)
    {
        DeviceReading? previous;
        lock (_gate)
        {
            previous = _lastLocation;
            _lastLocation = reading;
            if (_treatmentStarted && reading.Value < previous?.Value) // the timer restarted: a new stroke alert
            {
                _treatmentStarted = false;
                ApplyLimits();
            }
        }
        if (previous?.TextValue is { } from && reading.TextValue is { } to && from != to)
            _bus.Publish(new LocationChangeMessage(reading.DeviceId, reading.PatientId, from, to, reading.Timestamp));
    }

    private void OnCommand(ControlCommand command)
    {
        lock (_gate)
        {
            if (command.Setting != TreatmentStartSetting || command.DeviceId != _lastLocation?.DeviceId) return;
            _treatmentStarted = true;
            ApplyLimits();
        }
    }

   
    public void Report(string deviceId, string deviceType, string patientId, double value,
        string unit, DateTime timestamp)
    {
        _bus.Publish(new DeviceReading(deviceId, deviceType, patientId, timestamp, value, unit));
    }

    public void ReportFall(string patientId, bool detected, DateTime timestamp) =>
        Report($"{patientId}-Fall", "Fall", patientId, detected ? 1 : 0, "event", timestamp);

    public void ReportBedExit(string patientId, bool detected, DateTime timestamp) =>
        Report($"{patientId}-BedExit", "BedExit", patientId, detected ? 1 : 0, "event", timestamp);

    public void ReportIVBlocked(string patientId, bool blocked, DateTime timestamp) =>
        Report($"{patientId}-IVBlocked", "IVBlocked", patientId, blocked ? 1 : 0, "event", timestamp);

    public void ReportIVLevel(string patientId, double level, DateTime timestamp) =>
        Report($"{patientId}-IVLevel", "IVLevel", patientId, level, "%", timestamp);

    public void ReportLocationMinutes(string patientId, double minutes, DateTime timestamp) =>
        Report($"{patientId}-LocationMinutes", "LocationMinutes", patientId, minutes, "min", timestamp);

    /// <summary>Unsubscribes from the bus.</summary>
    public void Dispose()
    {
        foreach (var s in _subscriptions) s.Dispose();
    }
}
