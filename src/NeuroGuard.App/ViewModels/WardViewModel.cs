using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NeuroGuard.Core.Devices;
using NeuroGuard.Core.Messaging;
using NeuroGuard.Devices;
using NeuroGuard.Monitoring;

namespace NeuroGuard.App.ViewModels;

/// <summary>One bed of the ward overview.</summary>
public sealed partial class BedCardViewModel : ObservableObject
{
    private readonly Dictionary<Guid, AlarmSeverity> _ongoing = new(); // alarms whose condition is still there

    /// <summary>Creates the card. A bed without devices keeps the mode and status of its configuration.</summary>
    public BedCardViewModel(BedConfig bed, bool isLive)
    {
        Name = bed.Id;
        PatientId = bed.PatientId;
        IsLive = isLive;
        _mode = isLive ? MonitoringModes.Default.Name : bed.Mode ?? "–";
        _status = isLive ? DeviceStatus.Normal : bed.Status;
    }

    /// <summary>Bed name, e.g. "Bed 3".</summary>
    public string Name { get; }

    /// <summary>Patient in the bed.</summary>
    public string PatientId { get; }

    /// <summary>True when the bed has devices; false for a demo bed with a fixed status.</summary>
    public bool IsLive { get; }

    /// <summary>Says where the status comes from, so a demo bed is never mistaken for a monitored one.</summary>
    public string SourceText => IsLive ? "Live" : "Demo bed – fixed status";

    /// <summary>Monitoring mode.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Summary))]
    private string _mode;

    /// <summary>Worst current status of the patient's vitals.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText), nameof(IsNormal), nameof(IsWarning), nameof(IsAlarm), nameof(Summary))]
    private DeviceStatus _status;

    /// <summary>Status word (never colour alone).</summary>
    public string StatusText => Status == DeviceStatus.Alarm ? "ALARM" : Status.ToString();

    /// <summary>True when the status is Normal.</summary>
    public bool IsNormal => Status == DeviceStatus.Normal;

    /// <summary>True when the status is Warning.</summary>
    public bool IsWarning => Status == DeviceStatus.Warning;

    /// <summary>True when the status is Alarm.</summary>
    public bool IsAlarm => Status == DeviceStatus.Alarm;

    /// <summary>The whole card in words, for screen readers.</summary>
    public string Summary => $"{Name}, patient {PatientId}, {Mode} mode, {StatusText}";

    /// <summary>Follows an alarm: it counts until it is cleared or resolved, also while acknowledged or silenced (same rule as the Overview tiles).</summary>
    public void Apply(AlarmMessage alarm)
    {
        if (alarm.State is AlarmState.Cleared or AlarmState.ResolvedNotAcknowledged) _ongoing.Remove(alarm.AlarmId);
        else _ongoing[alarm.AlarmId] = alarm.Severity;
        Status = _ongoing.Count == 0 ? DeviceStatus.Normal
            : _ongoing.ContainsValue(AlarmSeverity.Alarm) ? DeviceStatus.Alarm : DeviceStatus.Warning;
    }
}

/// <summary>
/// Ward page (US-12): a card per configured bed, worst status first. A bed with devices follows the bus;
/// the other beds show the fixed mode and status of devices.json.
/// </summary>
public sealed partial class WardViewModel : ObservableObject, IDisposable
{
    private readonly BedCardViewModel[] _inConfigOrder;
    private readonly IDisposable[] _subscriptions;

    /// <summary>Creates the page and follows <paramref name="bus"/>.</summary>
    /// <param name="post">Runs an action on the UI thread.</param>
    public WardViewModel(IMessageBus bus, IReadOnlyList<BedConfig> beds, IEnumerable<IDevice> devices, Action<Action> post)
    {
        ArgumentNullException.ThrowIfNull(bus);
        var livePatients = devices.Select(d => d.PatientId).ToHashSet();
        _inConfigOrder = beds.Select(b => new BedCardViewModel(b, livePatients.Contains(b.PatientId))).ToArray();
        Beds = new ObservableCollection<BedCardViewModel>(_inConfigOrder);
        Sort();
        _subscriptions = new[]
        {
            bus.Subscribe<AlarmMessage>(a =>
            {
                if (LiveBed(a.PatientId) is { } bed) post(() => { bed.Apply(a); Sort(); });
            }),
            bus.Subscribe<ModeChangeMessage>(m =>
            {
                if (LiveBed(m.PatientId) is { } bed && MonitoringModes.All.Any(p => p.Name == m.NewMode)) post(() => bed.Mode = m.NewMode);
            }),
        };
    }

    /// <summary>Page title.</summary>
    public string Title => "Ward";

    /// <summary>Line under the title.</summary>
    public string Subtitle => "Beds with an alarm come first · click a bed to open it";

    /// <summary>Beds, worst status first, then in configuration order.</summary>
    public ObservableCollection<BedCardViewModel> Beds { get; }

    /// <summary>Raised when the nurse clicks a bed; the shell shows its page.</summary>
    public event Action<BedCardViewModel>? BedOpened;

    [RelayCommand]
    private void Open(BedCardViewModel bed) => BedOpened?.Invoke(bed);

    private BedCardViewModel? LiveBed(string patientId) => _inConfigOrder.FirstOrDefault(b => b.IsLive && b.PatientId == patientId);

    private void Sort()
    {
        var sorted = _inConfigOrder.OrderByDescending(b => b.Status).ToArray(); // stable: equal beds keep the configuration order
        for (var i = 0; i < sorted.Length; i++)
            if (Beds[i] != sorted[i]) Beds.Move(Beds.IndexOf(sorted[i]), i);
    }

    /// <summary>Unsubscribes from the bus.</summary>
    public void Dispose()
    {
        foreach (var s in _subscriptions) s.Dispose();
    }
}
