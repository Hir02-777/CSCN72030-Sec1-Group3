using System.Globalization;
using NeuroGuard.Core.Devices;
using NeuroGuard.Core.Messaging;
using NeuroGuard.Devices;
using NeuroGuard.Monitoring;

namespace NeuroGuard.App;

/// <summary>
/// Applies a strategy to the devices and, with the scenario rules added, to the alarm manager for the simulated bed.
/// A <see cref="ControlCommand"/> whose setting is a limit name (e.g. "WarnLow") sets a custom limit for the patient on top of
/// the mode's defaults; switching mode drops the custom limits and says so in a Warning.
/// </summary>
public sealed class MonitoringSession : IDisposable
{
    private readonly IMessageBus _bus;
    private readonly IDevice[] _bed;
    private readonly string _patientId;
    private readonly Dictionary<string, AlarmLimits> _custom = new(); // device type → the patient's own limits
    private IMonitoringMode _mode = MonitoringModes.Default;
    private readonly IDisposable[] _subscriptions;
    private readonly Sprint2ScenarioRules _rules;

    public MonitoringSession(IMessageBus bus, IEnumerable<IDevice> devices, AlertManager alerts)
    {
        _bus = bus;
        _bed = devices.ToArray();
        _patientId = _bed.FirstOrDefault()?.PatientId ?? "P003";
        _rules = new Sprint2ScenarioRules(alerts, bus);
        Apply(MonitoringModes.Default);
        _subscriptions = new[]
        {
            bus.Subscribe<ModeChangeMessage>(OnModeChange),
            bus.Subscribe<ControlCommand>(OnCommand),
        };
    }

    public void Dispose()
    {
        foreach (var s in _subscriptions) s.Dispose();
        _rules.Dispose();
    }

    private void OnModeChange(ModeChangeMessage message)
    {
        if (message.PatientId != _patientId) return;
        var mode = MonitoringModes.All.FirstOrDefault(p => p.Name == message.NewMode);
        if (mode is null) return;

        var reset = string.Join(", ", CustomVitals());
        _custom.Clear();
        Apply(mode);
        PublishLimits(message.Timestamp);
        if (reset.Length > 0)
            Warn($"{_patientId}-Limits", 0, "mode change", $"Custom limits reset to {mode.Name} defaults: {reset}", message.NurseId, message.Timestamp);
    }

    private void OnCommand(ControlCommand command)
    {
        if (_bed.FirstOrDefault(d => d.Id == command.DeviceId)?.DeviceType is not { } type) return;
        if (!CurrentLimits().TryGetValue(type, out var current)) return;
        var isNumber = double.TryParse(command.NewValue, NumberStyles.Float, CultureInfo.InvariantCulture, out var value);
        if (current.With(command.Setting, isNumber ? value : double.NaN) is not { } changed) return; // not a limit command

        if (changed.Validate() is { } error)
        {
            Warn(command.DeviceId, double.IsFinite(value) ? value : 0, command.Setting, $"command rejected: {error}", command.NurseId, command.Timestamp);
            return;
        }
        if (changed == _mode.Limits[type]) _custom.Remove(type);
        else _custom[type] = changed;
        _rules.SetMode(CurrentLimits());
        PublishLimits(command.Timestamp);
    }

    private Dictionary<string, AlarmLimits> CurrentLimits()
    {
        var limits = new Dictionary<string, AlarmLimits>(_mode.Limits);
        foreach (var (type, custom) in _custom) limits[type] = custom;
        return limits;
    }

    private string[] CustomVitals() => _custom.Values.Select(l => l.Label).ToArray();

    private void PublishLimits(DateTime timestamp) =>
        _bus.Publish(new AlertLimitsMessage(_patientId, CurrentLimits(), CustomVitals(), timestamp));

    private void Warn(string deviceId, double value, string limit, string reason, string nurseId, DateTime timestamp) =>
        _bus.Publish(new AlarmMessage(Guid.NewGuid(), deviceId, _patientId, value, limit, AlarmSeverity.Warning, AlarmState.Active,
            nurseId, timestamp, reason, Source: nameof(MonitoringSession)));

    private void Apply(IMonitoringMode mode)
    {
        _mode = mode;
        _rules.SetMode(mode.Limits);
        foreach (var sensor in _bed.OfType<SensorBase>())
        {
            sensor.ChangeInterval(mode.ReadInterval);
            if (sensor is HandFunctionAssessor hand && !hand.ApplyReminderSchedule(mode.ReminderMinutes))
                throw new InvalidOperationException($"Invalid reminder interval for {mode.Name}.");
        }
    }
}
