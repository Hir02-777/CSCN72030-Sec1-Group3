using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using NeuroGuard.Core.Devices;
using NeuroGuard.Core.Messaging;

namespace NeuroGuard.App;

/// <summary>
/// The MainDashboard window. Every update comes from a bus subscription and is marshalled to the UI thread;
/// the only thing it publishes is an acknowledgement.
/// </summary>
public partial class MainWindow : Window
{
    /// <summary>Nurse id used for acknowledgements until login exists.</summary>
    private const string NurseId = "N001";

    private readonly IMessageBus? _bus;
    private readonly Dictionary<string, DeviceTile> _tiles = new();
    private readonly Dictionary<Guid, AlarmMessage> _openAlarms = new(); // Active or Acknowledged, UI thread only
    private readonly List<IDisposable> _subscriptions = new();
    private AlarmMessage? _shownAlarm;

    /// <summary>Designer-only constructor.</summary>
    public MainWindow() => InitializeComponent();

    /// <summary>Creates the dashboard for <paramref name="devices"/> and subscribes to <paramref name="bus"/>.</summary>
    public MainWindow(IMessageBus bus, IEnumerable<IDevice> devices) : this()
    {
        _bus = bus;
        foreach (var device in devices)
        {
            var tile = new DeviceTile(device);
            _tiles[device.Id] = tile;
            Tiles.Children.Add(tile);
        }

        _subscriptions.Add(bus.Subscribe<DeviceReading>(r => Dispatcher.UIThread.Post(() => OnReading(r))));
        _subscriptions.Add(bus.Subscribe<AlarmMessage>(a => Dispatcher.UIThread.Post(() => OnAlarm(a))));
        Closed += (_, _) => _subscriptions.ForEach(s => s.Dispose());
    }

    private void OnReading(DeviceReading reading)
    {
        if (_tiles.TryGetValue(reading.DeviceId, out var tile)) tile.ShowValue(reading);
    }

    private void OnAlarm(AlarmMessage alarm)
    {
        if (alarm.State == AlarmState.Cleared) _openAlarms.Remove(alarm.AlarmId);
        else if (alarm.State == AlarmState.Active || _openAlarms.ContainsKey(alarm.AlarmId)) _openAlarms[alarm.AlarmId] = alarm;

        if (_tiles.TryGetValue(alarm.DeviceId, out var tile))
            tile.ShowStatus(_openAlarms.Values.FirstOrDefault(a => a.DeviceId == alarm.DeviceId));

        RefreshAlarmBar();
    }

    // Shows the most severe, then newest, unacknowledged alarm.
    private void RefreshAlarmBar()
    {
        _shownAlarm = _openAlarms.Values
            .Where(a => a.State == AlarmState.Active)
            .OrderByDescending(a => a.Severity)
            .ThenByDescending(a => a.Timestamp)
            .FirstOrDefault();

        var acknowledged = _openAlarms.Count - _openAlarms.Values.Count(a => a.State == AlarmState.Active);
        AlarmText.Text = _shownAlarm is { } shown
            ? $"{shown.Severity.ToString().ToUpperInvariant()}: {shown.Reason}"
            : acknowledged > 0 ? $"No unacknowledged alarms ({acknowledged} acknowledged)" : "No active alarms";
        AlarmBar.Background = Brush.Parse(_shownAlarm?.Severity switch
        {
            AlarmSeverity.Alarm => "#FDECEA",
            AlarmSeverity.Warning => "#FFF4E5",
            _ => "#EEEEEE",
        });
        AcknowledgeButton.IsVisible = _shownAlarm is not null;
    }

    private void OnAcknowledgeClick(object? sender, RoutedEventArgs e)
    {
        if (_shownAlarm is null || _bus is null) return;
        _bus.Publish(_shownAlarm with
        {
            State = AlarmState.Acknowledged,
            NurseId = NurseId,
            Source = "MainDashboard",
            Timestamp = DateTime.Now,
        });
    }
}
