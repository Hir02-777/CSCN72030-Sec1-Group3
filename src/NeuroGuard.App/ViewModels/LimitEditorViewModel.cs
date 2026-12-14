using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NeuroGuard.Core.Devices;
using NeuroGuard.Core.Messaging;
using NeuroGuard.Core.Time;
using NeuroGuard.Monitoring;

namespace NeuroGuard.App.ViewModels;

/// <summary>One vital whose limits can be edited, with the device the change is logged for.</summary>
public sealed record EditableVital(string Name, string DeviceId, string DeviceType, string Unit);

/// <summary>
/// Editor for a patient's alert limits (US-8). Save validates, then asks for confirmation ("old → new"), then publishes one
/// <see cref="ControlCommand"/> per changed limit; the MonitoringSession applies them and every command is logged.
/// </summary>
public sealed partial class LimitEditorViewModel : ObservableObject
{
    private sealed record Change(string Bound, string Label, double Old, double New, int Step);

    private static readonly string[] EditableTypes = { "HeartRate", "BloodPressure", "SpO2", "Thermometer", "CerebralBloodFlow" };

    private readonly IMessageBus _bus;
    private readonly string _nurseId;
    private readonly IClock _clock;
    private IReadOnlyDictionary<string, AlarmLimits> _limits = MonitoringModes.Default.Limits;

    /// <summary>Creates the editor for the vitals that have a device.</summary>
    public LimitEditorViewModel(IMessageBus bus, IEnumerable<IDevice> devices, string nurseId, IClock clock)
    {
        _bus = bus;
        _nurseId = nurseId;
        _clock = clock;
        Vitals = EditableTypes
            .Select(type => devices.FirstOrDefault(d => d.DeviceType == type))
            .OfType<IDevice>()
            .Select(d => new EditableVital(_limits[d.DeviceType].Label, d.Id, d.DeviceType, _limits[d.DeviceType].Unit))
            .ToArray();
        Selected = Vitals.FirstOrDefault();
    }

    /// <summary>Vitals to choose from.</summary>
    public IReadOnlyList<EditableVital> Vitals { get; }

    /// <summary>Vital being edited.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasHigh), nameof(Increment))]
    private EditableVital? _selected;

    /// <summary>Alarm below this value.</summary>
    [ObservableProperty]
    private decimal? _alarmLow;

    /// <summary>Warn below this value.</summary>
    [ObservableProperty]
    private decimal? _warnLow;

    /// <summary>Warn above this value.</summary>
    [ObservableProperty]
    private decimal? _warnHigh;

    /// <summary>Alarm above this value.</summary>
    [ObservableProperty]
    private decimal? _alarmHigh;

    /// <summary>Why the limits cannot be saved, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string? _error;

    /// <summary>True while an error is shown.</summary>
    public bool HasError => Error is not null;

    /// <summary>Open confirmation dialog, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPending))]
    private ConfirmationViewModel? _pending;

    /// <summary>True while the confirmation dialog is open.</summary>
    public bool HasPending => Pending is not null;

    /// <summary>False for vitals without high limits (SpO2, brain blood flow). Every editable vital has low limits.</summary>
    public bool HasHigh => Selected is { } vital && _limits[vital.DeviceType].WarnHigh is not null;

    /// <summary>Step of the number boxes.</summary>
    public decimal Increment => Selected?.DeviceType switch { "CerebralBloodFlow" => 0.05m, "Thermometer" => 0.1m, _ => 1m };

    /// <summary>Takes over the limits now in use; an unsaved edit or open dialog was based on the old ones, so it is dropped.</summary>
    public void Show(IReadOnlyDictionary<string, AlarmLimits> limits)
    {
        _limits = limits;
        Pending = null;
        Load();
    }

    partial void OnSelectedChanged(EditableVital? value) => Load();

    partial void OnAlarmLowChanged(decimal? value) => Error = null;

    partial void OnWarnLowChanged(decimal? value) => Error = null;

    partial void OnWarnHighChanged(decimal? value) => Error = null;

    partial void OnAlarmHighChanged(decimal? value) => Error = null;

    private void Load()
    {
        var limits = Selected is { } vital ? _limits[vital.DeviceType] : null;
        AlarmLow = (decimal?)limits?.AlarmLow;
        WarnLow = (decimal?)limits?.WarnLow;
        WarnHigh = (decimal?)limits?.WarnHigh;
        AlarmHigh = (decimal?)limits?.AlarmHigh;
        Error = null;
    }

    [RelayCommand]
    private void Save()
    {
        if (Selected is not { } vital) return;
        var current = _limits[vital.DeviceType];
        var edited = current with
        {
            AlarmLow = (double?)AlarmLow, WarnLow = (double?)WarnLow, WarnHigh = (double?)WarnHigh, AlarmHigh = (double?)AlarmHigh,
        };
        var changes = new[]
            {
                Compare(nameof(AlarmLimits.AlarmLow), "Alarm low", current.AlarmLow, edited.AlarmLow, isLow: true, isAlarm: true),
                Compare(nameof(AlarmLimits.WarnLow), "Warn low", current.WarnLow, edited.WarnLow, isLow: true, isAlarm: false),
                Compare(nameof(AlarmLimits.WarnHigh), "Warn high", current.WarnHigh, edited.WarnHigh, isLow: false, isAlarm: false),
                Compare(nameof(AlarmLimits.AlarmHigh), "Alarm high", current.AlarmHigh, edited.AlarmHigh, isLow: false, isAlarm: true),
            }
            .OfType<Change>().ToArray();

        Error = IsMissing(current.AlarmLow, edited.AlarmLow) || IsMissing(current.WarnLow, edited.WarnLow)
                || IsMissing(current.WarnHigh, edited.WarnHigh) || IsMissing(current.AlarmHigh, edited.AlarmHigh)
            ? $"{vital.Name}: enter a value for every limit."
            : edited.Validate() ?? (changes.Length == 0 ? "No limit was changed." : null);
        if (HasError) return;

        Pending = new ConfirmationViewModel("Change alert limits", $"{vital.Name} ({vital.DeviceId}) · {vital.Unit}",
            string.Join("\n", changes.Select(c => $"{c.Label}: {AlarmLimits.Format(c.Old)}")),
            string.Join("\n", changes.Select(c => AlarmLimits.Format(c.New))),
            $"Sent as Nurse {_nurseId}",
            onConfirm: () =>
            {
                Pending = null;
                foreach (var c in changes.OrderBy(c => c.Step))
                    _bus.Publish(new ControlCommand(vital.DeviceId, c.Bound, c.Old.ToString(CultureInfo.InvariantCulture),
                        c.New.ToString(CultureInfo.InvariantCulture), _nurseId, _clock.Now));
            },
            onCancel: () => { Pending = null; Load(); });
    }

    private static bool IsMissing(double? current, double? edited) => current is not null && edited is null;

    // Each command is checked on its own, so widen first (alarm, then warn) and narrow last (warn, then alarm):
    // the limits stay valid after every step.
    private static Change? Compare(string bound, string label, double? current, double? edited, bool isLow, bool isAlarm)
    {
        if (current is not { } from || edited is not { } to || from == to) return null;
        var widens = isLow ? to < from : to > from;
        return new Change(bound, label, from, to, widens ? (isAlarm ? 0 : 1) : (isAlarm ? 3 : 2));
    }
}
