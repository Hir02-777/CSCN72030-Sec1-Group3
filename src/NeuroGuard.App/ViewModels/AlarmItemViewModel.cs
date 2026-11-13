using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using NeuroGuard.Core.Messaging;

namespace NeuroGuard.App.ViewModels;

/// <summary>One alarm in the banner and the Alarm Timeline, followed from Active to Cleared.</summary>
public sealed partial class AlarmItemViewModel : ObservableObject
{
    /// <summary>Starts tracking the alarm raised by <paramref name="active"/>.</summary>
    public AlarmItemViewModel(AlarmMessage active)
    {
        Raised = active;
        _state = active.State;
    }

    /// <summary>The message that raised the alarm (used to build the acknowledgement).</summary>
    public AlarmMessage Raised { get; }

    /// <summary>Alarm id shared by all messages about this alarm.</summary>
    public Guid AlarmId => Raised.AlarmId;

    /// <summary>Plain-words reason, e.g. "Heart rate 135 bpm, above 130".</summary>
    public string Reason => Raised.Reason;

    /// <summary>When the alarm was raised.</summary>
    public DateTime Started => Raised.Timestamp;

    /// <summary>Warning or Alarm.</summary>
    public AlarmSeverity Severity => Raised.Severity;

    /// <summary>Current lifecycle state.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StateText), nameof(TimeRange), nameof(IsActive), nameof(IsCleared),
        nameof(IsAlarmTone), nameof(IsWarningTone))]
    private AlarmState _state;

    /// <summary>When the alarm cleared, if it has.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TimeRange))]
    private DateTime? _ended;

    /// <summary>Nurse who acknowledged the alarm, if any.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StateText))]
    private string? _acknowledgedBy;

    /// <summary>"09:30:25 – now" or "09:30:25 – 09:30:35".</summary>
    public string TimeRange => $"{Time(Started)} – {(Ended is { } end ? Time(end) : "now")}";

    /// <summary>Raise time for the banner.</summary>
    public string StartedText => $"Since {Time(Started)}";

    /// <summary>Severity word: "ALARM" or "Warning".</summary>
    public string SeverityText => Severity == AlarmSeverity.Alarm ? "ALARM" : "Warning";

    /// <summary>Severity and state in words, e.g. "ALARM · Acknowledged by N001".</summary>
    public string StateText => $"{SeverityText} · " + State switch
    {
        AlarmState.Acknowledged => $"Acknowledged by {AcknowledgedBy}",
        AlarmState.Cleared => AcknowledgedBy is null ? "Cleared" : $"Cleared (acknowledged by {AcknowledgedBy})",
        _ => "Active",
    };

    /// <summary>True while not yet acknowledged or cleared.</summary>
    public bool IsActive => State == AlarmState.Active;

    /// <summary>True once the value is back to normal.</summary>
    public bool IsCleared => State == AlarmState.Cleared;

    /// <summary>Red bar: an alarm-severity alarm that has not cleared.</summary>
    public bool IsAlarmTone => !IsCleared && Severity == AlarmSeverity.Alarm;

    /// <summary>Amber bar: a warning that has not cleared.</summary>
    public bool IsWarningTone => !IsCleared && Severity == AlarmSeverity.Warning;

    /// <summary>Applies a later message about this alarm (Acknowledged or Cleared).</summary>
    public void Apply(AlarmMessage message)
    {
        if (message.State == AlarmState.Acknowledged)
        {
            AcknowledgedBy = message.NurseId;
            if (State == AlarmState.Active) State = AlarmState.Acknowledged;
        }
        else if (message.State == AlarmState.Cleared)
        {
            Ended = message.Timestamp;
            State = AlarmState.Cleared;
        }
    }

    private static string Time(DateTime t) => t.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
}
