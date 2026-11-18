using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NeuroGuard.Core.Devices;
using NeuroGuard.Core.Messaging;
using NeuroGuard.Core.Time;
using NeuroGuard.Monitoring;

namespace NeuroGuard.App.ViewModels;

/// <summary>
/// The Overview page for one bed. Listens to the bus and applies every change through <c>post</c>,
/// which the app sets to the UI dispatcher (tests run it inline).
/// </summary>
public sealed partial class OverviewViewModel : ObservableObject, IDisposable
{
    /// <summary>Most alarms kept in the timeline.</summary>
    public const int MaxTimelineItems = 50;

    /// <summary>Readings kept per trend line.</summary>
    public const int TrendCapacity = 60;

    private readonly IMessageBus _bus;
    private readonly string _nurseId;
    private readonly IClock _clock;
    private readonly Action<Action> _post;
    private readonly Dictionary<string, VitalRowViewModel> _rows;
    private readonly IDisposable[] _subscriptions;

    /// <summary>Creates the page and subscribes to <paramref name="bus"/>.</summary>
    /// <param name="post">Runs an action on the UI thread.</param>
    /// <param name="nurseId">Nurse recorded on acknowledgements.</param>
    /// <param name="heartRateLimits">Limits of the current mode; defaults to <see cref="DraftLimits.HeartRate"/>.</param>
    public OverviewViewModel(IMessageBus bus, IEnumerable<IDevice> devices, IClock clock, Action<Action> post, string nurseId,
        AlarmLimits? heartRateLimits = null)
    {
        HeartRateLimits = heartRateLimits ?? DraftLimits.HeartRate;
        _bus = bus ?? throw new ArgumentNullException(nameof(bus));
        _nurseId = nurseId;
        _clock = clock;
        _post = post;
        _rows = devices.ToDictionary(d => d.Id, d => new VitalRowViewModel(d));
        HeartRate = Row("HeartRate");
        BloodPressure = Row("BloodPressure");
        SpO2 = Row("SpO2");
        CerebralBloodFlow = Row("CerebralBloodFlow");
        Motion = Row("Motion");
        HandFunction = Row("HandFunction");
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

    /// <summary>Brain blood flow (bioimpedance index) row, if attached.</summary>
    public VitalRowViewModel? CerebralBloodFlow { get; }

    /// <summary>Motion row (state shown as a word), if attached.</summary>
    public VitalRowViewModel? Motion { get; }

    /// <summary>Hand-function (Box and Blocks score) row, if attached.</summary>
    public VitalRowViewModel? HandFunction { get; }

    /// <summary>Heart-rate limits of the current mode, shown on the Heart Rate Range card.</summary>
    public AlarmLimits HeartRateLimits { get; }

    /// <summary>Normal band between the warning limits, e.g. "50–110" (shown under the word "Warn").</summary>
    public string WarnRangeText => $"{Num(HeartRateLimits.WarnLow)}–{Num(HeartRateLimits.WarnHigh)}";

    /// <summary>Alarm limits, e.g. "&lt; 40 / &gt; 130" (shown under the word "Alarm").</summary>
    public string AlarmRangeText => $"< {Num(HeartRateLimits.AlarmLow)} / > {Num(HeartRateLimits.AlarmHigh)}";

    /// <summary>Latest heart rate, or null before the first reading.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HeartRateValueText), nameof(HeartRateStatus), nameof(HeartRateRangeText),
        nameof(HeartRateIsNormal), nameof(HeartRateIsWarning), nameof(HeartRateIsAlarm))]
    private double? _heartRateValue;

    /// <summary>Latest heart rate as text.</summary>
    public string HeartRateValueText => HeartRateValue is { } v ? Num(v) : "--";

    /// <summary>Where the latest heart rate sits against <see cref="HeartRateLimits"/>.</summary>
    public DeviceStatus HeartRateStatus => HeartRateValue is { } v ? HeartRateLimits.Classify(v) : DeviceStatus.Normal;

    /// <summary>E.g. "Within normal range" or "ALARM – above 130".</summary>
    public string HeartRateRangeText => HeartRateValue switch
    {
        null => "Waiting for data",
        { } v when HeartRateStatus == DeviceStatus.Normal => "Within normal range",
        { } v => $"{(HeartRateStatus == DeviceStatus.Alarm ? "ALARM" : "Warning")} – {HeartRateLimits.CrossedLimit(v)}",
    };

    /// <summary>True when the latest heart rate is normal (or there is none yet).</summary>
    public bool HeartRateIsNormal => HeartRateStatus == DeviceStatus.Normal;

    /// <summary>True when the latest heart rate is in a warning band.</summary>
    public bool HeartRateIsWarning => HeartRateStatus == DeviceStatus.Warning;

    /// <summary>True when the latest heart rate is past an alarm limit.</summary>
    public bool HeartRateIsAlarm => HeartRateStatus == DeviceStatus.Alarm;

    /// <summary>Last <see cref="TrendCapacity"/> heart-rate values, oldest first.</summary>
    public ObservableCollection<double> HeartRateTrend { get; } = new();

    /// <summary>Last <see cref="TrendCapacity"/> systolic BP values, oldest first.</summary>
    public ObservableCollection<double> SystolicTrend { get; } = new();

    /// <summary>Last <see cref="TrendCapacity"/> SpO2 values, oldest first.</summary>
    public ObservableCollection<double> SpO2Trend { get; } = new();

    /// <summary>Alarm Timeline, newest first.</summary>
    public ObservableCollection<AlarmItemViewModel> Alarms { get; } = new();

    /// <summary>True when the timeline is empty.</summary>
    public bool HasNoAlarms => Alarms.Count == 0;

    /// <summary>Alarm shown in the banner: the most severe, then newest, Active alarm.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasBanner), nameof(BannerIsWarning))]
    [NotifyCanExecuteChangedFor(nameof(AcknowledgeCommand))]
    private AlarmItemViewModel? _bannerAlarm;

    /// <summary>True while an alarm is Active (not acknowledged, not cleared).</summary>
    public bool HasBanner => BannerAlarm is not null;

    /// <summary>True when the banner shows a warning rather than an alarm.</summary>
    public bool BannerIsWarning => BannerAlarm?.Severity == AlarmSeverity.Warning;

    /// <summary>Live clock text in the header.</summary>
    [ObservableProperty]
    private string _clockText = "";

    /// <summary>Refreshes the clock; called once a second by the app.</summary>
    public void Tick() => ClockText = _clock.Now.ToString("ddd d MMM · HH:mm:ss", CultureInfo.InvariantCulture);

    private void OnReading(DeviceReading reading)
    {
        if (_rows.TryGetValue(reading.DeviceId, out var row)) row.ShowReading(reading);
        if (row is null) return;
        if (row == HeartRate) HeartRateValue = reading.Value;

        var trend = row == HeartRate ? HeartRateTrend : row == BloodPressure ? SystolicTrend : row == SpO2 ? SpO2Trend : null;
        trend?.Add(reading.Value); // BP: Value is systolic
        if (trend?.Count > TrendCapacity) trend.RemoveAt(0);
    }

    private void OnAlarm(AlarmMessage alarm)
    {
        if (_rows.TryGetValue(alarm.DeviceId, out var row)) row.ApplyAlarm(alarm);

        var item = Alarms.FirstOrDefault(a => a.AlarmId == alarm.AlarmId);
        if (item is not null) item.Apply(alarm);
        else if (alarm.State == AlarmState.Active)
        {
            Alarms.Insert(0, new AlarmItemViewModel(alarm));
            if (Alarms.Count > MaxTimelineItems) Alarms.RemoveAt(Alarms.Count - 1);
            OnPropertyChanged(nameof(HasNoAlarms));
        }

        BannerAlarm = Alarms.Where(a => a.IsActive)
            .OrderByDescending(a => a.Severity)
            .ThenByDescending(a => a.Started)
            .FirstOrDefault();
    }

    /// <summary>Publishes an acknowledgement for the banner alarm; the AlertManager records it.</summary>
    [RelayCommand(CanExecute = nameof(HasBanner))]
    private void Acknowledge()
    {
        if (BannerAlarm is not { } shown) return;
        _bus.Publish(shown.Raised with
        {
            State = AlarmState.Acknowledged,
            NurseId = _nurseId,
            Source = "MainDashboard",
            Timestamp = _clock.Now,
        });
    }

    private static string Num(double? v) => v?.ToString("0.#", CultureInfo.InvariantCulture) ?? "–";

    /// <summary>Unsubscribes from the bus.</summary>
    public void Dispose()
    {
        foreach (var s in _subscriptions) s.Dispose();
    }
}
