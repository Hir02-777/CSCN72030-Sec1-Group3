using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NeuroGuard.Core.Devices;
using NeuroGuard.Core.Messaging;
using NeuroGuard.Core.Time;
using NeuroGuard.Data;

namespace NeuroGuard.App.ViewModels;

/// <summary>
/// Alarms page: every alarm of this session (live from the bus) plus earlier ones from the database, newest first,
/// filtered by severity and state. Row actions send the same AlarmSystem commands as the Overview banner.
/// </summary>
public sealed partial class AlarmsViewModel : ObservableObject, IDisposable
{
    /// <summary>Severity filter choices.</summary>
    public static readonly IReadOnlyList<string> SeverityFilters = new[] { "All", "Warning", "Alarm" };

    /// <summary>State filter choices: Open = not cleared yet.</summary>
    public static readonly IReadOnlyList<string> StateFilters = new[] { "Open", "All" };

    // shortcut: keeps the newest 1000 alarms in memory; page the database instead if sessions get longer.
    private const int MaxAlarms = 1000;

    private readonly IMessageBus _bus;
    private readonly IClock _clock;
    private readonly string _nurseId;
    private readonly string _alarmSystemId;
    private readonly List<AlarmItemViewModel> _all = new();
    private readonly Dictionary<Guid, AlarmItemViewModel> _byId = new();
    private readonly IDisposable _subscription;

    /// <summary>Loads earlier alarms from <paramref name="history"/> (if any), then follows the bus.</summary>
    public AlarmsViewModel(IMessageBus bus, IEnumerable<IDevice> devices, IClock clock, Action<Action> post, string nurseId,
        DatabaseHistory? history = null)
    {
        _bus = bus ?? throw new ArgumentNullException(nameof(bus));
        _clock = clock;
        _nurseId = nurseId;
        _alarmSystemId = devices.FirstOrDefault(d => d.DeviceType == "AlarmSystem")?.Id ?? "ALM-01";

        if (history is not null)
        {
            foreach (var alarm in history.Alarms()) Add(alarm);
            foreach (var item in _all.Where(a => !a.IsCleared)) item.FromEarlierSession = true;
        }
        Refresh();
        _subscription = bus.Subscribe<AlarmMessage>(a => post(() => { Add(a); Refresh(); }));
    }

    /// <summary>Page title.</summary>
    public string Title => "Alarms";

    /// <summary>Line under the title.</summary>
    public string Subtitle => "Bed 3 · Patient P-003 · this session and earlier sessions";

    /// <summary>Selected severity filter: All, Warning or Alarm.</summary>
    [ObservableProperty]
    private string _severityFilter = "All";

    /// <summary>Selected state filter: Open or All.</summary>
    [ObservableProperty]
    private string _stateFilter = "All";

    /// <summary>Alarms passing the filters, newest first.</summary>
    public ObservableCollection<AlarmItemViewModel> Rows { get; } = new();

    /// <summary>True when no alarm passes the filters.</summary>
    public bool HasNoRows => Rows.Count == 0;

    /// <summary>e.g. "12 alarms".</summary>
    public string CountText => Rows.Count == 1 ? "1 alarm" : $"{Rows.Count} alarms";

    partial void OnSeverityFilterChanged(string value) => Refresh();

    partial void OnStateFilterChanged(string value) => Refresh();

    /// <summary>Asks the AlarmSystem to silence <paramref name="item"/> for 2 minutes.</summary>
    [RelayCommand]
    private void Silence(AlarmItemViewModel item) { if (item.ShowSilence) Send(item, "Silence"); }

    /// <summary>Asks the AlarmSystem to escalate <paramref name="item"/>.</summary>
    [RelayCommand]
    private void Escalate(AlarmItemViewModel item) { if (item.ShowEscalate) Send(item, "Escalate"); }

    /// <summary>Asks the AlarmSystem to acknowledge <paramref name="item"/>.</summary>
    [RelayCommand]
    private void Acknowledge(AlarmItemViewModel item) { if (item.ShowAcknowledge) Send(item, "Acknowledge"); }

    /// <summary>True while an alarm of this session is resolved but not acknowledged (enables "Acknowledge all resolved").</summary>
    public bool HasResolved => _all.Any(IsResolvedToAcknowledge);

    /// <summary>Acknowledges every resolved-not-acknowledged alarm through the AlarmSystem, one command per alarm, like the row button.</summary>
    [RelayCommand(CanExecute = nameof(HasResolved))]
    private void AcknowledgeAllResolved()
    {
        foreach (var item in _all.Where(IsResolvedToAcknowledge).ToList()) Send(item, "Acknowledge");
    }

    private static bool IsResolvedToAcknowledge(AlarmItemViewModel a) => a.IsResolved && a.ShowAcknowledge;

    private void Send(AlarmItemViewModel item, string action) =>
        _bus.Publish(item.ActionCommand(_alarmSystemId, action, _nurseId, _clock.Now));

    // Same folding as the Overview timeline: an alarm starts with its Active message; later messages change its state.
    private void Add(AlarmMessage alarm)
    {
        if (_byId.TryGetValue(alarm.AlarmId, out var item)) { item.Apply(alarm); return; }
        if (alarm.State != AlarmState.Active) return;
        item = new AlarmItemViewModel(alarm);
        _byId[alarm.AlarmId] = item;
        _all.Add(item);
        if (_all.Count > MaxAlarms)
        {
            var oldest = _all.MinBy(a => a.Started)!;
            _all.Remove(oldest);
            _byId.Remove(oldest.AlarmId);
        }
    }

    private void Refresh()
    {
        Rows.SyncTo(_all
            .Where(a => SeverityFilter switch
            {
                "Warning" => a.Severity == AlarmSeverity.Warning,
                "Alarm" => a.Severity == AlarmSeverity.Alarm,
                _ => true,
            })
            .Where(a => StateFilter != "Open" || a.IsOpen)
            .OrderByDescending(a => a.Started)
            .ToList());
        OnPropertyChanged(nameof(HasNoRows));
        OnPropertyChanged(nameof(CountText));
        OnPropertyChanged(nameof(HasResolved));
        AcknowledgeAllResolvedCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Unsubscribes from the bus.</summary>
    public void Dispose() => _subscription.Dispose();
}
