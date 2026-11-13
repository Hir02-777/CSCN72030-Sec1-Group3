using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using NeuroGuard.Core.Devices;
using NeuroGuard.Core.Messaging;
using NeuroGuard.Core.Time;

namespace NeuroGuard.App.ViewModels;

/// <summary>
/// The Overview page for one bed. Listens to the bus and applies every change through <c>post</c>,
/// which the app sets to the UI dispatcher (tests run it inline).
/// </summary>
public sealed partial class OverviewViewModel : ObservableObject, IDisposable
{
    private readonly IClock _clock;
    private readonly Action<Action> _post;
    private readonly Dictionary<string, VitalRowViewModel> _rows;
    private readonly IDisposable[] _subscriptions;

    /// <summary>Creates the page and subscribes to <paramref name="bus"/>.</summary>
    /// <param name="post">Runs an action on the UI thread.</param>
    public OverviewViewModel(IMessageBus bus, IEnumerable<IDevice> devices, IClock clock, Action<Action> post)
    {
        ArgumentNullException.ThrowIfNull(bus);
        _clock = clock;
        _post = post;
        _rows = devices.ToDictionary(d => d.Id, d => new VitalRowViewModel(d));
        HeartRate = Row("HeartRate");
        BloodPressure = Row("BloodPressure");
        SpO2 = Row("SpO2");
        Tick();

        _subscriptions = new[]
        {
            bus.Subscribe<DeviceReading>(r => _post(() => OnReading(r))),
            bus.Subscribe<AlarmMessage>(a => _post(() => OnAlarm(a))),
        };

        VitalRowViewModel? Row(string type) =>
            devices.FirstOrDefault(d => d.DeviceType == type) is { } d ? _rows[d.Id] : null;
    }

    /// <summary>Page title.</summary>
    public string Title => "Overview";

    /// <summary>Bed and patient line under the title.</summary>
    public string Subtitle => "Bed 3 · Patient P-003";

    /// <summary>Current monitoring mode (fixed until Sprint 2 modes).</summary>
    public string Mode => "Critical";

    /// <summary>Heart-rate row, if a heart-rate monitor is attached.</summary>
    public VitalRowViewModel? HeartRate { get; }

    /// <summary>Blood-pressure row, if attached.</summary>
    public VitalRowViewModel? BloodPressure { get; }

    /// <summary>SpO2 row, if attached.</summary>
    public VitalRowViewModel? SpO2 { get; }

    /// <summary>Live clock text in the header.</summary>
    [ObservableProperty]
    private string _clockText = "";

    /// <summary>Refreshes the clock; called once a second by the app.</summary>
    public void Tick() => ClockText = _clock.Now.ToString("ddd d MMM · HH:mm:ss", CultureInfo.InvariantCulture);

    private void OnReading(DeviceReading reading)
    {
        if (_rows.TryGetValue(reading.DeviceId, out var row)) row.ShowReading(reading);
    }

    private void OnAlarm(AlarmMessage alarm)
    {
        if (_rows.TryGetValue(alarm.DeviceId, out var row)) row.ApplyAlarm(alarm);
    }

    /// <summary>Unsubscribes from the bus.</summary>
    public void Dispose()
    {
        foreach (var s in _subscriptions) s.Dispose();
    }
}
