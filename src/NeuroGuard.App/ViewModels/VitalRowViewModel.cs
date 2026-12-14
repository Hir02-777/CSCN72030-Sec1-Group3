using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using NeuroGuard.Core.Devices;
using NeuroGuard.Core.Messaging;
using NeuroGuard.Devices;

namespace NeuroGuard.App.ViewModels;

/// <summary>One row of the Vital Signs card: latest value of a device plus its alarm status.</summary>
public sealed partial class VitalRowViewModel : ObservableObject
{
    /// <summary>Creates an empty row for <paramref name="device"/>.</summary>
    public VitalRowViewModel(IDevice device)
    {
        DeviceId = device.Id;
        _label = device.Name;
        _isMotion = device.DeviceType == "Motion";
        _isLocation = device.DeviceType == "LocationTag";
        Unit = _isMotion ? "" : _isLocation ? "min since stroke alert" : device.Unit; // the state word needs no unit
    }

    private readonly bool _isMotion;
    private readonly bool _isLocation;
    private string? _place;
    private double _arrived; // minutes since the stroke alert when the patient got to _place
    private double _minutes;

    /// <summary>Device this row shows.</summary>
    public string DeviceId { get; }

    /// <summary>Row label, e.g. "Heart Rate" or "Location: CT scan".</summary>
    [ObservableProperty]
    private string _label;

    /// <summary>Unit shown next to the value.</summary>
    public string Unit { get; }

    /// <summary>Extra line of the location tile, e.g. "20 min here".</summary>
    [ObservableProperty]
    private string _detailText = "";

    /// <summary>Latest value, e.g. "82" or "186/94"; "--" before the first reading.</summary>
    [ObservableProperty]
    private string _valueText = "--";

    /// <summary>Status from the AlertManager's alarms (devices themselves always report Normal).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText), nameof(IsNormal), nameof(IsWarning), nameof(IsAlarm))]
    private DeviceStatus _status;

    /// <summary>Status word for the pill (never colour alone).</summary>
    public string StatusText => Status switch
    {
        DeviceStatus.Alarm => "ALARM",
        DeviceStatus.Warning => "Warning",
        _ => "Normal",
    };

    /// <summary>True when the status is Normal.</summary>
    public bool IsNormal => Status == DeviceStatus.Normal;

    /// <summary>True when the status is Warning.</summary>
    public bool IsWarning => Status == DeviceStatus.Warning;

    /// <summary>True when the status is Alarm.</summary>
    public bool IsAlarm => Status == DeviceStatus.Alarm;

    /// <summary>Shows a new reading; motion states are shown as words ("In bed"), never as numbers.</summary>
    public void ShowReading(DeviceReading reading)
    {
        ValueText = _isMotion ? MotionSensor.StateName(reading.Value) : reading.DisplayValue;
        if (!_isLocation) return;
        // A new place, or a timer that went back (new stroke alert), restarts the time spent there.
        if (reading.TextValue != _place || reading.Value < _minutes) _arrived = reading.Value;
        _place = reading.TextValue;
        _minutes = reading.Value;
        Label = $"Location: {_place}";
        DetailText = string.Create(CultureInfo.InvariantCulture, $"{_minutes - _arrived:0.##} min here");
    }

    private Guid? _alarmId; // alarm currently setting the status

    /// <summary>
    /// Active/Acknowledged/Silenced/Escalated → the alarm's severity; Cleared or resolved → Normal, but only for the alarm
    /// that set the status (acknowledging an older latched alarm must not hide a newer one).
    /// </summary>
    public void ApplyAlarm(AlarmMessage alarm)
    {
        if (alarm.State is AlarmState.Cleared or AlarmState.ResolvedNotAcknowledged)
        {
            if (_alarmId != alarm.AlarmId) return;
            _alarmId = null;
            Status = DeviceStatus.Normal;
            return;
        }
        _alarmId = alarm.AlarmId;
        Status = alarm.Severity == AlarmSeverity.Alarm ? DeviceStatus.Alarm : DeviceStatus.Warning;
    }
}
