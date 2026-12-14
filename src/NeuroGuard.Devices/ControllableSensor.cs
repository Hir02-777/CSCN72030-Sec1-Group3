using System.Globalization;
using NeuroGuard.Core.Devices;
using NeuroGuard.Core.Messaging;
using NeuroGuard.Core.Time;

namespace NeuroGuard.Devices;

/// <summary>
/// A <see cref="SensorBase"/> that nurses can control. It listens for <see cref="ControlCommand"/>s addressed
/// to its <see cref="SensorBase.Id"/>. A rejected command is published as a Warning <see cref="AlarmMessage"/>
/// whose reason starts with "command rejected:".
/// </summary>
public abstract class ControllableSensor : SensorBase, IControllable, IDisposable
{
    private readonly IDisposable _subscription;

    /// <summary>Creates a sensor that replays <paramref name="csvLines"/> and listens for its commands.</summary>
    protected ControllableSensor(string id, string patientId, IEnumerable<string> csvLines, IMessageBus bus,
        IClock? clock = null, Action<string>? onWarning = null)
        : base(id, patientId, csvLines, bus, clock, onWarning)
    {
        _subscription = bus.Subscribe<ControlCommand>(c => { if (c.DeviceId == Id) ApplySetting(c); });
    }

    /// <summary>Creates a sensor that replays the CSV file at <paramref name="csvPath"/> and listens for its commands.</summary>
    protected ControllableSensor(string id, string patientId, string csvPath, IMessageBus bus,
        IClock? clock = null, Action<string>? onWarning = null)
        : this(id, patientId, File.ReadAllLines(csvPath), bus, clock, onWarning) { }

    /// <inheritdoc />
    public abstract IReadOnlyDictionary<string, string> GetSettings();

    /// <inheritdoc />
    public bool ApplySetting(ControlCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        var error = command.DeviceId != Id ? $"command is for {command.DeviceId}, not {Id}"
            : !GetSettings().ContainsKey(command.Setting) ? $"unknown setting \"{command.Setting}\""
            : TryApply(command);
        if (error is null) return true;

        var value = double.TryParse(command.NewValue, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;
        RaiseWarning(value, command.Setting, $"command rejected: {error}", command.NurseId);
        return false;
    }

    /// <summary>Validates and applies a command for a known setting. Returns null on success, else why it was rejected.</summary>
    protected abstract string? TryApply(ControlCommand command);

    /// <summary>Publishes an Active Warning raised by this device and returns it.</summary>
    protected AlarmMessage RaiseWarning(double value, string limit, string reason, string? nurseId = null)
    {
        var warning = new AlarmMessage(Guid.NewGuid(), Id, PatientId, value, limit, AlarmSeverity.Warning, AlarmState.Active,
            nurseId, Clock.Now, reason, Source: Id);
        Bus.Publish(warning);
        return warning;
    }

    /// <summary>Stops listening for commands.</summary>
    public void Dispose()
    {
        Stop();
        _subscription.Dispose();
    }
}
