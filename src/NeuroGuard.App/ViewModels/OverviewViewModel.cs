using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NeuroGuard.Core.Devices;
using NeuroGuard.Core.Messaging;
using NeuroGuard.Core.Time;
using NeuroGuard.Devices;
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
    private readonly string _patientId;
    private readonly string _alarmSystemId;
    private readonly IDisposable[] _subscriptions;

    /// <summary>Creates the page and subscribes to <paramref name="bus"/>.</summary>
    /// <param name="post">Runs an action on the UI thread.</param>
    /// <param name="nurseId">Nurse recorded on acknowledgements.</param>
    /// <param name="heartRateLimits">Limits of the current mode; defaults to <see cref="DraftLimits.HeartRate"/>.</param>
    public OverviewViewModel(IMessageBus bus, IEnumerable<IDevice> devices, IClock clock, Action<Action> post, string nurseId,
        AlarmLimits? heartRateLimits = null)
    {
        _heartRateLimits = heartRateLimits ?? MonitoringModes.Default.Limits["HeartRate"];
        _bus = bus ?? throw new ArgumentNullException(nameof(bus));
        _nurseId = nurseId;
        _clock = clock;
        _post = post;
        _rows = devices.ToDictionary(d => d.Id, d => new VitalRowViewModel(d));
        _patientId = devices.FirstOrDefault()?.PatientId ?? "P003";
        _alarmSystemId = devices.FirstOrDefault(d => d.DeviceType == "AlarmSystem")?.Id ?? "ALM-01";
        HeartRate = Row("HeartRate");
        BloodPressure = Row("BloodPressure");
        SpO2 = Row("SpO2");
        Temperature = Row("Thermometer");
        CerebralBloodFlow = Row("CerebralBloodFlow");
        Motion = Row("Motion");
        HandFunction = Row("HandFunction");
        Location = Row("LocationTag");
        Tick();

        _subscriptions = new[]
        {
            bus.Subscribe<ModeChangeMessage>(message =>
            {
                if (message.PatientId != _patientId) return;
                var profile = MonitoringModes.All.FirstOrDefault(p => p.Name == message.NewMode);
                if (profile == null) return;
                _post(() =>
                {
                    HeartRateLimits = profile.Limits["HeartRate"];
                    Mode = profile.Name;
                });
            }),
            bus.Subscribe<AlertLimitsMessage>(m =>
            {
                if (m.PatientId != _patientId) return;
                _post(() =>
                {
                    HeartRateLimits = m.Limits["HeartRate"];
                    ModeLimits = LimitRowViewModel.For(m.Limits);
                    _customVitals = m.CustomVitals;
                });
            }),
            bus.Subscribe<DeviceReading>(r => _post(() => OnReading(r))),
            bus.Subscribe<AlarmMessage>(a => _post(() => OnAlarm(a))),
            bus.Subscribe<ControlCommand>(c =>
            {
                if (c.DeviceId == Location?.DeviceId && c.Setting == Sprint2ScenarioRules.TreatmentStartSetting)
                    _post(() => TreatmentStarted = true);
            }),
        };

        VitalRowViewModel? Row(string type) =>
            devices.FirstOrDefault(d => d.DeviceType == type) is { } d ? _rows[d.Id] : null;
    }

    /// <summary>Page title.</summary>
    public string Title => "Overview";

    /// <summary>Bed and patient line under the title.</summary>
    public string Subtitle => "Bed 3 · Patient P-003";

    /// <summary>Monitoring modes the nurse can choose.</summary>
    public static readonly IReadOnlyList<string> Modes = MonitoringModes.All.Select(profile => profile.Name).ToArray();

    /// <summary>Current monitoring mode.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ModeIsAcute), nameof(ModeIsStable))]
    private string _mode = MonitoringModes.Default.Name;

    /// <summary>True in Acute mode (amber chip).</summary>
    public bool ModeIsAcute => Mode == "Acute";

    /// <summary>True in Stable mode (green chip).</summary>
    public bool ModeIsStable => Mode == "Stable";

    /// <summary>Open confirmation dialog (mode change), or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPending))]
    private ConfirmationViewModel? _pending;

    /// <summary>True while the confirmation dialog is open.</summary>
    public bool HasPending => Pending is not null;

    /// <summary>Heart-rate row, if a heart-rate monitor is attached.</summary>
    public VitalRowViewModel? HeartRate { get; }

    /// <summary>Blood-pressure row, if attached.</summary>
    public VitalRowViewModel? BloodPressure { get; }

    /// <summary>SpO2 row, if attached.</summary>
    public VitalRowViewModel? SpO2 { get; }

    /// <summary>Read-only limits per vital for the "Limits in this mode" card.</summary>
    [ObservableProperty]
    private IReadOnlyList<LimitRowViewModel> _modeLimits = LimitRowViewModel.ForDraftLimits(); // heart rate has its own card

    private IReadOnlyList<string> _customVitals = Array.Empty<string>();

    /// <summary>Body temperature row, if a thermometer is attached.</summary>
    public VitalRowViewModel? Temperature { get; }

    /// <summary>Brain blood flow (bioimpedance index) row, if attached.</summary>
    public VitalRowViewModel? CerebralBloodFlow { get; }

    /// <summary>Motion row (state shown as a word), if attached.</summary>
    public VitalRowViewModel? Motion { get; }

    /// <summary>Hand-function (Box and Blocks score) row, if attached.</summary>
    public VitalRowViewModel? HandFunction { get; }

    /// <summary>Box and Blocks score being entered, or null.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveScoreCommand))]
    private decimal? _scoreEntry;

    private bool CanSaveScore => ScoreEntry is not null;

    /// <summary>Sends the entered score to the hand-function assessor.</summary>
    [RelayCommand(CanExecute = nameof(CanSaveScore))]
    private void SaveScore()
    {
        if (HandFunction is not { } hand || ScoreEntry is not { } score) return;
        ScoreEntry = null;
        _bus.Publish(new ControlCommand(hand.DeviceId, HandFunctionAssessor.ScoreSetting, hand.ValueText,
            score.ToString(CultureInfo.InvariantCulture), _nurseId, _clock.Now));
    }

    /// <summary>Patient location row with the time since the stroke alert, if a location tag is attached.</summary>
    public VitalRowViewModel? Location { get; }

    /// <summary>True once a treatment start is recorded for the current stroke alert.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RecordTreatmentStartCommand))]
    private bool _treatmentStarted;

    private double? _strokeMinutes; // latest time since the stroke alert

    private bool CanRecordTreatmentStart => _strokeMinutes is not null && !TreatmentStarted;

    /// <summary>Records that treatment started, which ends the door-to-needle warning for this stroke alert.</summary>
    [RelayCommand(CanExecute = nameof(CanRecordTreatmentStart))]
    private void RecordTreatmentStart() => _bus.Publish(new ControlCommand(Location!.DeviceId,
        Sprint2ScenarioRules.TreatmentStartSetting, "not started", "started", _nurseId, _clock.Now));

    /// <summary>Heart-rate limits of the current mode, shown on the Heart Rate Range card.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WarnRangeText), nameof(AlarmRangeText), nameof(HeartRateRangeText),
        nameof(HeartRateStatus), nameof(HeartRateIsNormal), nameof(HeartRateIsWarning), nameof(HeartRateIsAlarm))]
    private AlarmLimits _heartRateLimits;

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

    /// <summary>
    /// Alarm shown in the banner: escalated first, then active, then silenced, then resolved-not-acknowledged;
    /// within those the most severe, then newest.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasBanner), nameof(BannerIsWarning))]
    private AlarmItemViewModel? _bannerAlarm;

    /// <summary>True while an alarm still needs action (Active, Silenced or Escalated).</summary>
    public bool HasBanner => BannerAlarm is not null;

    /// <summary>True while the banner alarm can be silenced.</summary>
    public bool CanSilence => BannerAlarm?.CanSilence == true;

    /// <summary>True while the banner alarm can be escalated.</summary>
    public bool CanEscalate => BannerAlarm?.CanEscalate == true;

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
        if (row == Location)
        {
            if (reading.Value < _strokeMinutes) TreatmentStarted = false; // the timer restarted: a new stroke alert
            _strokeMinutes = reading.Value;
            RecordTreatmentStartCommand.NotifyCanExecuteChanged();
        }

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

        BannerAlarm = Alarms.Where(a => a.NeedsAction)
            .OrderByDescending(a => a.IsEscalated)
            .ThenBy(a => a.IsResolved) // a condition still going on comes before one that already ended
            .ThenBy(a => a.IsSilenced)
            .ThenByDescending(a => a.Severity)
            .ThenByDescending(a => a.Started)
            .FirstOrDefault();
        // The banner item's own state may have changed even if it is the same item.
        OnPropertyChanged(nameof(CanSilence));
        OnPropertyChanged(nameof(CanEscalate));
        AcknowledgeCommand.NotifyCanExecuteChanged();
        SilenceCommand.NotifyCanExecuteChanged();
        EscalateCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Asks the AlarmSystem to acknowledge the banner alarm.</summary>
    [RelayCommand(CanExecute = nameof(HasBanner))]
    private void Acknowledge() => SendAlarmAction("Acknowledge");

    /// <summary>Asks the AlarmSystem to silence the banner alarm for 2 minutes.</summary>
    [RelayCommand(CanExecute = nameof(CanSilence))]
    private void Silence() => SendAlarmAction("Silence");

    /// <summary>Asks the AlarmSystem to escalate the banner alarm.</summary>
    [RelayCommand(CanExecute = nameof(CanEscalate))]
    private void Escalate() => SendAlarmAction("Escalate");

    // Alarm actions are ControlCommands for the AlarmSystem: Setting = action, NewValue = alarm id.
    private void SendAlarmAction(string action)
    {
        if (BannerAlarm is not { } shown) return;
        _bus.Publish(shown.ActionCommand(_alarmSystemId, action, _nurseId, _clock.Now));
    }

    /// <summary>Opens the confirmation dialog for switching to <paramref name="mode"/>.</summary>
    [RelayCommand]
    private void RequestMode(string mode)
    {
        if (mode == Mode || !Modes.Contains(mode)) return;
        var old = Mode;
        Pending = new ConfirmationViewModel("Change monitoring mode", $"Bed 3 · Patient {_patientId}", old, mode,
            (_customVitals.Count > 0 ? $"Custom limits will be reset: {string.Join(", ", _customVitals)} · " : "") + $"Sent as Nurse {_nurseId}",
            onConfirm: () =>
            {
                Pending = null;
                _bus.Publish(new ModeChangeMessage(_patientId, old, mode, _nurseId, _clock.Now));
            },
            onCancel: () => Pending = null);
    }

    private static string Num(double? v) => v?.ToString("0.#", CultureInfo.InvariantCulture) ?? "–";

    /// <summary>Unsubscribes from the bus.</summary>
    public void Dispose()
    {
        foreach (var s in _subscriptions) s.Dispose();
    }
}
