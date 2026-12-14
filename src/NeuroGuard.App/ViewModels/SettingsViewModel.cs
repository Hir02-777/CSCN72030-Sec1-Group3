using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using NeuroGuard.Core.Devices;
using NeuroGuard.Core.Messaging;
using NeuroGuard.Core.Time;
using NeuroGuard.Data;
using NeuroGuard.Devices;
using NeuroGuard.Monitoring;

namespace NeuroGuard.App.ViewModels;

/// <summary>One device of devices.json with its status: Running, Stopped or Pending (type not merged yet).</summary>
public sealed record DeviceRowViewModel(string Id, string Type, string Status)
{
    /// <summary>Green pill.</summary>
    public bool IsRunning => Status == "Running";

    /// <summary>Amber pill.</summary>
    public bool IsPending => Status == "Pending";

    /// <summary>Grey pill (created but not started).</summary>
    public bool IsStopped => Status == "Stopped";
}

/// <summary>One database table and its row count.</summary>
public sealed record TableCountViewModel(string Table, string CountText);

/// <summary>
/// Settings page: the alert-limit editor; read-only: patient and nurse, the current monitoring mode with its limits, every device of
/// devices.json with its status, and the database file with its row counts. Call <see cref="Refresh"/> when the page is shown.
/// </summary>
public sealed partial class SettingsViewModel : ObservableObject, IDisposable
{
    private readonly IReadOnlyList<DeviceConfig> _configs;
    private readonly IReadOnlyList<IDevice> _devices;
    private readonly DatabaseHistory? _history;
    private readonly IDisposable[] _subscriptions;

    /// <summary>Creates the page. <paramref name="configs"/> are the devices.json entries; <paramref name="devices"/> those the factory created.</summary>
    public SettingsViewModel(IMessageBus bus, IReadOnlyList<DeviceConfig> configs, IEnumerable<IDevice> devices, string nurseId,
        Action<Action> post, DatabaseHistory? history, string appVersion, IClock? clock = null)
    {
        ArgumentNullException.ThrowIfNull(bus);
        _configs = configs;
        _devices = devices.ToList();
        _history = history;
        NurseText = $"Nurse {nurseId}";
        AppVersion = appVersion;
        Refresh();
        var patientId = _devices.FirstOrDefault()?.PatientId ?? "P003";
        LimitEditor = new LimitEditorViewModel(bus, _devices, nurseId, clock ?? SystemClock.Instance);
        _subscriptions = new[]
        {
            bus.Subscribe<ModeChangeMessage>(m =>
            {
                if (m.PatientId != patientId) return;
                var mode = MonitoringModes.All.FirstOrDefault(p => p.Name == m.NewMode);
                if (mode is not null) post(() => { CurrentMode = mode; Limits = mode.Limits; });
            }),
            bus.Subscribe<AlertLimitsMessage>(m =>
            {
                if (m.PatientId == patientId) post(() => { Limits = m.Limits; LimitEditor.Show(m.Limits); });
            }),
        };
    }

    /// <summary>Editor for the patient's alert limits.</summary>
    public LimitEditorViewModel LimitEditor { get; }

    /// <summary>Page title.</summary>
    public string Title => "Settings";

    /// <summary>Line under the title.</summary>
    public string Subtitle => "Alert limits can be changed here; everything else is read-only";

    // shortcut: one simulated bed, as on the Overview; read these from a patient record when beds are added.
    /// <summary>Bed of the patient.</summary>
    public string BedText => "Bed 3";

    /// <summary>Patient shown on every page.</summary>
    public string PatientText => "Patient P-003";

    /// <summary>Signed-in nurse.</summary>
    public string NurseText { get; }

    /// <summary>Current monitoring mode: the app's default at start, then follows mode changes on the bus.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Mode), nameof(ReadIntervalText))]
    private IMonitoringMode _currentMode = MonitoringModes.Default;

    /// <summary>Limits now in use: the mode's defaults with any custom limits.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HeartRateLimit), nameof(ModeLimits))]
    private IReadOnlyDictionary<string, AlarmLimits> _limits = MonitoringModes.Default.Limits;

    /// <summary>Name of the current mode, e.g. "Critical".</summary>
    public string Mode => CurrentMode.Name;

    /// <summary>Heart-rate limits in use (the only default limits that change with the mode).</summary>
    public LimitRowViewModel HeartRateLimit => LimitRowViewModel.From(Limits["HeartRate"]);

    /// <summary>How often the sensors read in the current mode, e.g. "Sensors read every 5 s".</summary>
    public string ReadIntervalText =>
        $"Sensors read every {CurrentMode.ReadInterval.TotalSeconds.ToString("0.#", CultureInfo.InvariantCulture)} s";

    /// <summary>Limits shared by every mode (same rows as the Overview's "Limits in this mode" card).</summary>
    public IReadOnlyList<LimitRowViewModel> ModeLimits => LimitRowViewModel.For(Limits);

    /// <summary>Every device of devices.json with its status.</summary>
    [ObservableProperty]
    private IReadOnlyList<DeviceRowViewModel> _devicesTable = Array.Empty<DeviceRowViewModel>();

    /// <summary>e.g. "12 running · 1 pending".</summary>
    [ObservableProperty]
    private string _devicesSummary = "";

    /// <summary>Full path of the database file, or "No database" without one.</summary>
    public string DatabasePath => _history?.DatabasePath ?? "No database";

    /// <summary>Row count of each table.</summary>
    [ObservableProperty]
    private IReadOnlyList<TableCountViewModel> _tableCounts = Array.Empty<TableCountViewModel>();

    /// <summary>Application version.</summary>
    public string AppVersion { get; }

    /// <summary>Re-reads device statuses and database row counts.</summary>
    public void Refresh()
    {
        DevicesTable = _configs.Select(c => new DeviceRowViewModel(c.Id, c.Type,
                DeviceFactory.PendingTypes.Contains(c.Type) ? "Pending"
                : _devices.FirstOrDefault(d => d.Id == c.Id) is { IsRunning: true } ? "Running" : "Stopped"))
            .ToArray();
        DevicesSummary = string.Join(" · ", DevicesTable.GroupBy(d => d.Status).OrderBy(g => g.Key)
            .Select(g => $"{g.Count()} {g.Key.ToLowerInvariant()}"));
        TableCounts = _history is null
            ? Array.Empty<TableCountViewModel>()
            : _history.RowCounts().Select(kv => new TableCountViewModel(kv.Key, kv.Value.ToString("N0", CultureInfo.InvariantCulture))).ToArray();
    }

    /// <summary>Unsubscribes from the bus.</summary>
    public void Dispose()
    {
        foreach (var s in _subscriptions) s.Dispose();
    }
}
