using CommunityToolkit.Mvvm.ComponentModel;
using NeuroGuard.Core.Devices;
using NeuroGuard.Core.Messaging;

namespace NeuroGuard.App.ViewModels;

/// <summary>One row of the Vital Signs card: latest value of a device plus its alarm status.</summary>
public sealed partial class VitalRowViewModel : ObservableObject
{
    /// <summary>Creates an empty row for <paramref name="device"/>.</summary>
    public VitalRowViewModel(IDevice device)
    {
        DeviceId = device.Id;
        Label = device.Name;
        Unit = device.Unit;
    }

    /// <summary>Device this row shows.</summary>
    public string DeviceId { get; }

    /// <summary>Row label, e.g. "Heart Rate".</summary>
    public string Label { get; }

    /// <summary>Unit shown next to the value.</summary>
    public string Unit { get; }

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

    /// <summary>Shows a new reading.</summary>
    public void ShowReading(DeviceReading reading) => ValueText = reading.DisplayValue;

    /// <summary>Active/Acknowledged → the alarm's severity; Cleared → Normal.</summary>
    public void ApplyAlarm(AlarmMessage alarm) => Status = alarm.State switch
    {
        AlarmState.Cleared => DeviceStatus.Normal,
        _ => alarm.Severity == AlarmSeverity.Alarm ? DeviceStatus.Alarm : DeviceStatus.Warning,
    };
}
