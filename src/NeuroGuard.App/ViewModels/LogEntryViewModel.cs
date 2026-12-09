using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace NeuroGuard.App.ViewModels;

/// <summary>Kind of nurse action on the Logs page.</summary>
public enum LogKind
{
    /// <summary>A device setting change (ControlCommand to a device).</summary>
    Control,

    /// <summary>A monitoring-mode change.</summary>
    Mode,

    /// <summary>Acknowledge / Silence / Escalate sent to the AlarmSystem.</summary>
    AlarmAction,
}

/// <summary>One row of the Logs timeline. Commands start as Applied and turn Rejected when the device rejects them.</summary>
public sealed partial class LogEntryViewModel : ObservableObject
{
    /// <summary>Creates a row.</summary>
    public LogEntryViewModel(LogKind kind, DateTime time, string nurseId, string? deviceId, string? setting, string description,
        double requestedValue = 0)
    {
        RequestedValue = requestedValue;
        Kind = kind;
        Time = time;
        NurseId = nurseId;
        DeviceId = deviceId;
        Setting = setting;
        Description = description;
    }

    /// <summary>Kind of action.</summary>
    public LogKind Kind { get; }

    /// <summary>When the nurse acted.</summary>
    public DateTime Time { get; }

    /// <summary>Nurse who acted.</summary>
    public string NurseId { get; }

    /// <summary>Target device, or null for a mode change.</summary>
    public string? DeviceId { get; }

    /// <summary>Setting or alarm action name, used to match a rejection; null for a mode change.</summary>
    public string? Setting { get; }

    /// <summary>The command's new value as a number (0 if it is not one); a rejection warning carries the same value.</summary>
    public double RequestedValue { get; }

    /// <summary>What was done, e.g. "HeadAngleDegrees: 30 → 35".</summary>
    public string Description { get; }

    /// <summary>e.g. "9 Dec 14:03:22".</summary>
    public string TimeText => Time.ToString("d MMM HH:mm:ss", CultureInfo.InvariantCulture);

    /// <summary>Type column text.</summary>
    public string KindText => Kind switch
    {
        LogKind.Control => "Control",
        LogKind.Mode => "Mode",
        _ => "Alarm action",
    };

    /// <summary>Device column text.</summary>
    public string DeviceText => DeviceId ?? "–";

    /// <summary>Why the device rejected the command, or null if it was applied.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRejected), nameof(IsApplied), nameof(ResultText))]
    private string? _rejection;

    /// <summary>True when the device rejected the command.</summary>
    public bool IsRejected => Rejection is not null;

    /// <summary>True when nothing rejected the command.</summary>
    public bool IsApplied => Rejection is null;

    /// <summary>Result pill word.</summary>
    public string ResultText => IsRejected ? "Rejected" : "Applied";
}
