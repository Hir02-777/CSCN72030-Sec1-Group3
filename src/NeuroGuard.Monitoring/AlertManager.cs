using System.Globalization;
using NeuroGuard.Core.Messaging;

namespace NeuroGuard.Monitoring;

/// <summary>
/// Classifies every <see cref="DeviceReading"/> on the bus against an alarm limits table and publishes
/// <see cref="AlarmMessage"/>s: Active when a limit is first crossed (no duplicates while it stays crossed),
/// Cleared when the value returns to normal. An ALARM-severity alarm that ends before it was acknowledged is latched
/// instead: published as <see cref="AlarmState.ResolvedNotAcknowledged"/> so a nurse still sees it, and the AlarmSystem
/// clears it when it is acknowledged. Acknowledgements from the MainDashboard are recorded.
/// </summary>
public sealed class AlertManager : IDisposable
{
    /// <summary>Source name the AlertManager stamps on its own messages.</summary>
    public const string SourceName = "AlertManager";

    /// <summary>Source name of acknowledgements the AlertManager accepts.</summary>
    public const string DashboardSource = "MainDashboard";

    /// <summary>Source name of the AlarmSystem, whose acknowledgements are accepted too.</summary>
    public const string AlarmSystemSource = "AlarmSystem";

    private readonly IMessageBus _bus;
    private readonly object _gate = new();
    private readonly Dictionary<string, AlarmMessage> _current = new(); // DeviceId → current alarm
    private readonly IDisposable[] _subscriptions;
    private IReadOnlyDictionary<string, AlarmLimits> _limits;

    /// <summary>Starts listening on <paramref name="bus"/>; uses <see cref="DraftLimits.Table"/> unless a table is given.</summary>
    public AlertManager(IMessageBus bus, IReadOnlyDictionary<string, AlarmLimits>? limits = null)
    {
        _bus = bus ?? throw new ArgumentNullException(nameof(bus));
        _limits = limits ?? DraftLimits.Table;
        _subscriptions = new[]
        {
            bus.Subscribe<DeviceReading>(OnReading),
            bus.Subscribe<AlarmMessage>(OnAlarmMessage),
        };
    }

    /// <summary>Limits table keyed by device type. Sprint 2 monitoring modes swap it.</summary>
    public IReadOnlyDictionary<string, AlarmLimits> Limits
    {
        get => Volatile.Read(ref _limits);
        set => Volatile.Write(ref _limits, value ?? throw new ArgumentNullException(nameof(value)));
    }

    /// <summary>Snapshot of alarms whose limit is still crossed, Active or Acknowledged (latched alarms are followed by the AlarmSystem).</summary>
    public IReadOnlyList<AlarmMessage> CurrentAlarms
    {
        get { lock (_gate) return _current.Values.ToList(); }
    }

    private void OnReading(DeviceReading reading)
    {
        if (!Limits.TryGetValue(reading.DeviceType, out var limits)) return;

        var status = limits.Classify(reading.Value);
        var limit = limits.CrossedLimit(reading.Value);
        var toPublish = new List<AlarmMessage>(2);

        lock (_gate)
        {
            _current.TryGetValue(reading.DeviceId, out var existing);
            if (existing is not null && existing.Limit == limit) return; // same alarm still active: no duplicate

            if (existing is not null)
            {
                // Back to normal, or a different limit crossed (e.g. warning → alarm): close the old one.
                // An unacknowledged ALARM latches until a nurse acknowledges it; warnings and acknowledged alarms clear.
                var phrase = status == DeviceStatus.Normal ? "back to normal" : $"now {limit}";
                var latch = existing.Severity == AlarmSeverity.Alarm && existing.State != AlarmState.Acknowledged;
                toPublish.Add(existing with
                {
                    State = latch ? AlarmState.ResolvedNotAcknowledged : AlarmState.Cleared,
                    Value = reading.Value,
                    Timestamp = reading.Timestamp,
                    Reason = Describe(limits, reading, phrase),
                    Source = SourceName,
                });
                _current.Remove(reading.DeviceId);
            }

            if (limit is not null)
            {
                var alarm = new AlarmMessage(Guid.NewGuid(), reading.DeviceId, reading.PatientId, reading.Value, limit,
                    status == DeviceStatus.Alarm ? AlarmSeverity.Alarm : AlarmSeverity.Warning,
                    AlarmState.Active, null, reading.Timestamp, limits.AlarmReason ?? Describe(limits, reading, limit));
                _current[reading.DeviceId] = alarm;
                toPublish.Add(alarm);
            }
        }

        foreach (var message in toPublish) _bus.Publish(message); // outside the lock
    }

    private void OnAlarmMessage(AlarmMessage message)
    {
        // Only acknowledgements from the dashboard or the AlarmSystem matter; this also ignores our own Active/Cleared messages.
        if (message.Source is not (DashboardSource or AlarmSystemSource) || message.State != AlarmState.Acknowledged) return;

        lock (_gate)
        {
            var entry = _current.FirstOrDefault(kv => kv.Value.AlarmId == message.AlarmId);
            if (entry.Value is null) return; // already cleared or unknown
            _current[entry.Key] = entry.Value with { State = AlarmState.Acknowledged, NurseId = message.NurseId };
        }
    }

    // e.g. "Heart rate 135 bpm, above 130"
    private static string Describe(AlarmLimits limits, DeviceReading reading, string phrase) =>
        $"{limits.Label} {reading.Value.ToString("0.##", CultureInfo.InvariantCulture)} {limits.Unit}, {phrase}";

    /// <summary>Unsubscribes from the bus.</summary>
    public void Dispose()
    {
        foreach (var s in _subscriptions) s.Dispose();
    }
}
