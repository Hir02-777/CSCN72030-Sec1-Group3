using System.Globalization;
using NeuroGuard.Core.Devices;
using NeuroGuard.Core.Messaging;
using NeuroGuard.Core.Time;

namespace NeuroGuard.Devices;

/// <summary>
/// The ward alarm system: follows every open alarm on the bus and applies nurse actions sent as
/// <see cref="ControlCommand"/>s (Setting = action, NewValue = alarm id):
/// <list type="bullet">
/// <item>Acknowledge: Active / Silenced / Escalated → Acknowledged</item>
/// <item>Silence: Active → Silenced for <see cref="SilenceDuration"/>; Active again if it has not cleared by then</item>
/// <item>Escalate: Active / Silenced / Acknowledged → Escalated (highlighted on the ward overview)</item>
/// <item>Acknowledge a ResolvedNotAcknowledged alarm (value back to normal, never acknowledged) → Cleared with the nurse id</item>
/// </list>
/// Each action is published as an <see cref="AlarmMessage"/> with the nurse id and <c>Source = "AlarmSystem"</c>.
/// Alarms raised by the AlertManager clear when the value is back to normal; alarms raised by a device
/// (score drop, reminder, rejected command) are one-off events and clear when acknowledged.
/// An invalid action is published as a "command rejected:" Warning.
/// </summary>
public sealed class AlarmSystem : IDevice, IControllable, IDisposable
{
    /// <summary>Source stamped on the AlarmSystem's messages.</summary>
    public const string SourceName = "AlarmSystem";

    /// <summary>Action name: acknowledge.</summary>
    public const string Acknowledge = "Acknowledge";

    /// <summary>Action name: silence for <see cref="SilenceDuration"/>.</summary>
    public const string Silence = "Silence";

    /// <summary>Action name: escalate.</summary>
    public const string Escalate = "Escalate";

    /// <summary>How long a silence lasts.</summary>
    public static readonly TimeSpan SilenceDuration = TimeSpan.FromMinutes(2);

    private const string AlertManagerSource = "AlertManager";

    private sealed class Tracked(AlarmMessage last, bool isEvent)
    {
        public AlarmMessage Last { get; set; } = last;
        public bool IsEvent { get; } = isEvent;
        public DateTime? SilencedUntil { get; set; }
    }

    private readonly IMessageBus _bus;
    private readonly IClock _clock;
    private readonly object _gate = new();
    private readonly Dictionary<Guid, Tracked> _open = new();
    private readonly IDisposable[] _subscriptions;
    private Timer? _timer;

    /// <summary>Creates the alarm system and starts following alarms and commands on <paramref name="bus"/>.</summary>
    public AlarmSystem(string id, string patientId, IMessageBus bus, IClock? clock = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(patientId);
        Id = id;
        PatientId = patientId;
        _bus = bus ?? throw new ArgumentNullException(nameof(bus));
        _clock = clock ?? SystemClock.Instance;
        _subscriptions = new[]
        {
            bus.Subscribe<AlarmMessage>(OnAlarm),
            bus.Subscribe<ControlCommand>(c => { if (c.DeviceId == Id) ApplySetting(c); }),
        };
    }

    /// <inheritdoc />
    public string Id { get; }

    /// <inheritdoc />
    public string Name => "Alarm System";

    /// <inheritdoc />
    public string DeviceType => "AlarmSystem";

    /// <inheritdoc />
    public string Unit => "alarms";

    /// <inheritdoc />
    public string PatientId { get; }

    /// <inheritdoc />
    public bool IsRunning => Volatile.Read(ref _timer) is not null;

    /// <summary>State of an open alarm, or null if it is unknown or cleared.</summary>
    public AlarmState? StateOf(Guid alarmId)
    {
        lock (_gate) return _open.TryGetValue(alarmId, out var t) ? t.Last.State : null;
    }

    /// <inheritdoc />
    public IReadOnlyDictionary<string, string> GetSettings()
    {
        lock (_gate)
            return new Dictionary<string, string>
            {
                ["SilenceMinutes"] = SilenceDuration.TotalMinutes.ToString(CultureInfo.InvariantCulture),
                ["OpenAlarms"] = _open.Count.ToString(CultureInfo.InvariantCulture),
            };
    }

    /// <inheritdoc />
    public bool ApplySetting(ControlCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        var toPublish = new List<AlarmMessage>(2);
        string? error;
        lock (_gate)
        {
            error = command.DeviceId != Id ? $"command is for {command.DeviceId}, not {Id}"
                : command.Setting is not (Acknowledge or Silence or Escalate)
                    ? $"unknown alarm action \"{command.Setting}\" (use {Acknowledge}, {Silence} or {Escalate})"
                : !Guid.TryParse(command.NewValue, out var alarmId) ? $"\"{command.NewValue}\" is not an alarm id"
                : !_open.TryGetValue(alarmId, out var alarm) ? $"alarm {alarmId} is not open (already cleared or unknown)"
                : Transition(alarm, command, toPublish);

            if (error is not null)
            {
                var rejected = new AlarmMessage(Guid.NewGuid(), Id, PatientId, 0, command.Setting, AlarmSeverity.Warning,
                    AlarmState.Active, command.NurseId, _clock.Now, $"command rejected: {error}", SourceName);
                _open[rejected.AlarmId] = new Tracked(rejected, isEvent: true);
                toPublish.Add(rejected);
            }
        }

        foreach (var m in toPublish) _bus.Publish(m); // outside the lock
        return error is null;
    }

    // Applies a valid action (or returns why it is not allowed) and queues the messages to publish.
    private string? Transition(Tracked alarm, ControlCommand command, List<AlarmMessage> toPublish)
    {
        var from = alarm.Last.State;
        var to = (command.Setting, from) switch
        {
            (Acknowledge, AlarmState.Active or AlarmState.Silenced or AlarmState.Escalated) => AlarmState.Acknowledged,
            (Acknowledge, AlarmState.ResolvedNotAcknowledged) => AlarmState.Cleared,
            (Silence, AlarmState.Active) => AlarmState.Silenced,
            (Escalate, AlarmState.Active or AlarmState.Silenced or AlarmState.Acknowledged) => AlarmState.Escalated,
            _ => (AlarmState?)null,
        };
        if (to is null) return $"cannot {command.Setting} an alarm that is {from}";

        var now = _clock.Now;
        alarm.SilencedUntil = to == AlarmState.Silenced ? now + SilenceDuration : null;
        alarm.Last = alarm.Last with { State = to.Value, NurseId = command.NurseId, Timestamp = now, Source = SourceName };
        toPublish.Add(alarm.Last);

        if (to == AlarmState.Cleared) _open.Remove(alarm.Last.AlarmId); // latched alarm acknowledged: done
        else if (alarm.IsEvent && to == AlarmState.Acknowledged)
        {
            toPublish.Add(alarm.Last with { State = AlarmState.Cleared });
            _open.Remove(alarm.Last.AlarmId);
        }
        return null;
    }

    private void OnAlarm(AlarmMessage message)
    {
        if (message.Source == SourceName) return; // our own messages
        lock (_gate)
        {
            if (message.State == AlarmState.Cleared) _open.Remove(message.AlarmId);
            else if (_open.TryGetValue(message.AlarmId, out var tracked)) tracked.Last = tracked.Last with { State = message.State };
            else if (message.State == AlarmState.Active)
                _open[message.AlarmId] = new Tracked(message, isEvent: message.Source != AlertManagerSource);
        }
    }

    /// <summary>
    /// The AlarmSystem has no CSV: each tick ends expired silences, publishing the alarm as Active again
    /// if it has not cleared. Always returns true.
    /// </summary>
    public bool ReadNext()
    {
        var resumed = new List<AlarmMessage>();
        lock (_gate)
        {
            var now = _clock.Now;
            foreach (var t in _open.Values.Where(t => t.Last.State == AlarmState.Silenced && t.SilencedUntil <= now))
            {
                t.SilencedUntil = null;
                t.Last = t.Last with { State = AlarmState.Active, NurseId = null, Timestamp = now, Source = SourceName };
                resumed.Add(t.Last);
            }
        }
        foreach (var m in resumed) _bus.Publish(m);
        return true;
    }

    /// <inheritdoc />
    public void Start(TimeSpan interval)
    {
        if (interval <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(interval), "Interval must be positive.");
        lock (_gate)
        {
            if (_timer is null) _timer = new Timer(_ => ReadNext(), null, interval, interval);
            else _timer.Change(interval, interval);
        }
    }

    /// <inheritdoc />
    public void Stop()
    {
        lock (_gate)
        {
            _timer?.Dispose();
            _timer = null;
        }
    }

    /// <summary>Stops the timer and unsubscribes from the bus.</summary>
    public void Dispose()
    {
        Stop();
        foreach (var s in _subscriptions) s.Dispose();
    }
}
