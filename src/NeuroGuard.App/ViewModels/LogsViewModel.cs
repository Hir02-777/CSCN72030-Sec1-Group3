using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using NeuroGuard.Core.Devices;
using NeuroGuard.Core.Messaging;
using NeuroGuard.Data;

namespace NeuroGuard.App.ViewModels;

/// <summary>
/// Logs page: one timeline of nurse actions (device controls, mode changes, alarm actions) and patient location changes, newest first.
/// It opens on the nurse actions; location changes have their own filter.
/// Earlier sessions come from the database when the page is created; this session follows the bus.
/// A command is shown as Applied unless a "command rejected:" warning for the same device, setting and value arrives
/// within a few seconds, before or after it (devices that subscribed first reject before this page sees the command).
/// </summary>
public sealed partial class LogsViewModel : ObservableObject, IDisposable
{
    private const string NurseActions = "Nurse actions";

    /// <summary>Type filter choices; the first is the default.</summary>
    public static readonly IReadOnlyList<string> TypeFilters = new[] { NurseActions, "All", "Controls", "Modes", "Alarm actions", "Locations" };

    /// <summary>Device filter choice that shows every device.</summary>
    public const string AllDevices = "All devices";

    private const string RejectedPrefix = "command rejected: ";

    // A rejection is published straight after its command; 5 s also covers a slow handler.
    private static readonly TimeSpan MatchWindow = TimeSpan.FromSeconds(5);

    // shortcut: keeps the newest 2000 entries in memory; page the database instead if sessions get longer.
    private const int MaxEntries = 2000;

    private readonly string _alarmSystemId;
    private readonly List<LogEntryViewModel> _all = new();
    private readonly List<AlarmMessage> _unmatchedRejections = new();
    private readonly Dictionary<Guid, string> _alarmReasons = new();
    private readonly IDisposable[] _subscriptions;

    /// <summary>Loads earlier actions from <paramref name="history"/> (if any), then follows the bus.</summary>
    public LogsViewModel(IMessageBus bus, IEnumerable<IDevice> devices, Action<Action> post, DatabaseHistory? history = null)
    {
        ArgumentNullException.ThrowIfNull(bus);
        var list = devices.ToList();
        _alarmSystemId = list.FirstOrDefault(d => d.DeviceType == "AlarmSystem")?.Id ?? "ALM-01";
        foreach (var id in list.OfType<IControllable>().Cast<IDevice>().Select(d => d.Id).Order()) DeviceFilters.Add(id);

        if (history is not null)
        {
            // Replay in time order; on equal times the command goes before its rejection.
            var messages = history.ControlActions().Select(m => (m.Timestamp, Rank: 0, Message: (IMessage)m))
                .Concat(history.ModeChanges().Select(m => (m.Timestamp, Rank: 1, Message: (IMessage)m)))
                .Concat(history.LocationChanges().Select(m => (m.Timestamp, Rank: 1, Message: (IMessage)m)))
                .Concat(history.Alarms().Select(m => (m.Timestamp, Rank: 2, Message: (IMessage)m)))
                .OrderBy(x => x.Timestamp).ThenBy(x => x.Rank);
            foreach (var (_, _, message) in messages) Handle(message);
            _unmatchedRejections.Clear();
        }
        Refresh();

        _subscriptions = new[]
        {
            bus.Subscribe<ControlCommand>(m => post(() => { Handle(m); Refresh(); })),
            bus.Subscribe<ModeChangeMessage>(m => post(() => { Handle(m); Refresh(); })),
            bus.Subscribe<LocationChangeMessage>(m => post(() => { Handle(m); Refresh(); })),
            bus.Subscribe<AlarmMessage>(m => post(() => { Handle(m); Refresh(); })),
        };
    }

    /// <summary>Page title.</summary>
    public string Title => "Logs";

    /// <summary>Line under the title.</summary>
    public string Subtitle => "Nurse actions and location changes · this session and earlier sessions";

    /// <summary>Device filter choices: All devices, then every device that takes commands (more appear from history).</summary>
    public ObservableCollection<string> DeviceFilters { get; } = new() { AllDevices };

    /// <summary>Selected type filter.</summary>
    [ObservableProperty]
    private string _typeFilter = NurseActions;

    /// <summary>Selected device filter.</summary>
    [ObservableProperty]
    private string _deviceFilter = AllDevices;

    /// <summary>Entries passing the filters, newest first.</summary>
    public ObservableCollection<LogEntryViewModel> Rows { get; } = new();

    /// <summary>True when no entry passes the filters.</summary>
    public bool HasNoRows => Rows.Count == 0;

    /// <summary>e.g. "8 entries".</summary>
    public string CountText => Rows.Count == 1 ? "1 entry" : $"{Rows.Count} entries";

    partial void OnTypeFilterChanged(string value) => Refresh();

    partial void OnDeviceFilterChanged(string value) => Refresh();

    private void Handle(IMessage message)
    {
        switch (message)
        {
            case ControlCommand c when c.DeviceId == _alarmSystemId:
                Add(new LogEntryViewModel(LogKind.AlarmAction, c.Timestamp, c.NurseId, c.DeviceId, c.Setting,
                    $"{c.Setting} · {AlarmName(c.NewValue)}", Number(c.NewValue)));
                break;
            case ControlCommand c:
                Add(new LogEntryViewModel(LogKind.Control, c.Timestamp, c.NurseId, c.DeviceId, c.Setting,
                    $"{c.Setting}: {c.OldValue} → {c.NewValue}", Number(c.NewValue)));
                break;
            case ModeChangeMessage m:
                Add(new LogEntryViewModel(LogKind.Mode, m.Timestamp, m.NurseId, null, null,
                    $"Monitoring mode: {m.OldMode} → {m.NewMode}"));
                break;
            case LocationChangeMessage l:
                Add(new LogEntryViewModel(LogKind.Location, l.Timestamp, "–", l.DeviceId, null,
                    $"Location: {l.OldLocation} → {l.NewLocation}"));
                break;
            case AlarmMessage a when a.Reason.StartsWith(RejectedPrefix, StringComparison.Ordinal):
                if (a.State == AlarmState.Active && !TryReject(a)) _unmatchedRejections.Add(a);
                break;
            case AlarmMessage a when a.State == AlarmState.Active:
                _alarmReasons[a.AlarmId] = a.Reason;
                break;
        }
    }

    private void Add(LogEntryViewModel entry)
    {
        if (entry.DeviceId is { } id && !DeviceFilters.Contains(id)) DeviceFilters.Add(id);
        _all.Add(entry);
        if (_all.Count > MaxEntries) _all.RemoveAt(0);

        // The device may have rejected the command before this page saw it (devices subscribe first).
        _unmatchedRejections.RemoveAll(r => r.Timestamp < entry.Time - MatchWindow);
        var rejection = _unmatchedRejections.FirstOrDefault(r => Matches(entry, r));
        if (rejection is null) return;
        _unmatchedRejections.Remove(rejection);
        entry.Rejection = rejection.Reason[RejectedPrefix.Length..];
    }

    private bool TryReject(AlarmMessage rejection)
    {
        var entry = _all.LastOrDefault(e => e.IsApplied && Matches(e, rejection));
        if (entry is null) return false;
        entry.Rejection = rejection.Reason[RejectedPrefix.Length..];
        return true;
    }

    private static bool Matches(LogEntryViewModel entry, AlarmMessage rejection) =>
        entry.Kind != LogKind.Mode && entry.DeviceId == rejection.DeviceId && entry.Setting == rejection.Limit
        && entry.RequestedValue.Equals(rejection.Value) && (rejection.Timestamp - entry.Time).Duration() <= MatchWindow;

    // Same rule as ControllableSensor uses for the rejection warning's value; AlarmSystem rejections carry 0.
    private static double Number(string value) =>
        double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;

    private string AlarmName(string alarmId) =>
        Guid.TryParse(alarmId, out var id) && _alarmReasons.TryGetValue(id, out var reason) ? reason : $"alarm {alarmId[..Math.Min(8, alarmId.Length)]}";

    private void Refresh()
    {
        Rows.SyncTo(_all
            .Where(e => TypeFilter switch
            {
                NurseActions => e.Kind != LogKind.Location,
                "Controls" => e.Kind == LogKind.Control,
                "Modes" => e.Kind == LogKind.Mode,
                "Alarm actions" => e.Kind == LogKind.AlarmAction,
                "Locations" => e.Kind == LogKind.Location,
                _ => true,
            })
            .Where(e => DeviceFilter == AllDevices || e.DeviceId == DeviceFilter)
            .OrderByDescending(e => e.Time)
            .ToList());
        OnPropertyChanged(nameof(HasNoRows));
        OnPropertyChanged(nameof(CountText));
    }

    /// <summary>Unsubscribes from the bus.</summary>
    public void Dispose()
    {
        foreach (var s in _subscriptions) s.Dispose();
    }
}
