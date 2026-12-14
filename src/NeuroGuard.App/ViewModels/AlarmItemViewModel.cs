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

    /// <summary>How often the condition happened: 1, plus one each time it came back while resolved-not-acknowledged.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ReasonText))]
    private int _occurrences = 1;

    /// <summary>Reason with the occurrence count when it repeated, e.g. "Temperature 34.5 °C, below 35 ×3".</summary>
    public string ReasonText => Occurrences > 1 ? $"{Reason} ×{Occurrences}" : Reason;

    /// <summary>When the alarm was raised.</summary>
    public DateTime Started => Raised.Timestamp;

    /// <summary>Warning or Alarm.</summary>
    public AlarmSeverity Severity => Raised.Severity;

    /// <summary>Current lifecycle state.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StateText), nameof(TimeRange), nameof(IsActive), nameof(IsCleared),
        nameof(IsAlarmTone), nameof(IsWarningTone), nameof(NeedsAction), nameof(IsSilenced), nameof(IsEscalated),
        nameof(CanSilence), nameof(CanEscalate), nameof(StateName), nameof(IsOpen), nameof(ShowSilence),
        nameof(ShowEscalate), nameof(ShowAcknowledge), nameof(HasActions), nameof(IsResolved), nameof(StateCaption))]
    private AlarmState _state;

    /// <summary>Device that raised the alarm.</summary>
    public string DeviceId => Raised.DeviceId;

    /// <summary>Nurse of the latest action (acknowledge, silence or escalate), or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NurseText))]
    private string? _lastNurse;

    /// <summary>
    /// True for an alarm loaded from the database that was still open when an earlier session ended. The AlarmSystem
    /// no longer tracks it, so it offers no actions and does not count as open.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOpen), nameof(ShowSilence), nameof(ShowEscalate), nameof(ShowAcknowledge), nameof(HasActions), nameof(StateCaption))]
    private bool _fromEarlierSession;

    /// <summary>Nurse who last silenced or escalated the alarm, if any.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StateText))]
    private string? _actionBy;

    /// <summary>When the alarm cleared, if it has.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TimeRange), nameof(ClearedText))]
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
        AlarmState.Silenced => $"Silenced by {ActionBy} (2 min)",
        AlarmState.Escalated => $"ESCALATED by {ActionBy}",
        AlarmState.ResolvedNotAcknowledged => "Resolved – not acknowledged",
        AlarmState.Cleared => AcknowledgedBy is null ? "Cleared" : $"Cleared (acknowledged by {AcknowledgedBy})",
        _ => "Active",
    };

    /// <summary>True while not yet acknowledged or cleared.</summary>
    public bool IsActive => State == AlarmState.Active;

    /// <summary>True while a nurse still has to act: Active, Silenced, Escalated or resolved but not acknowledged.</summary>
    public bool NeedsAction => State is AlarmState.Active or AlarmState.Silenced or AlarmState.Escalated or AlarmState.ResolvedNotAcknowledged;

    /// <summary>True for an ALARM whose value is back to normal but that nobody acknowledged yet (only Acknowledge applies).</summary>
    public bool IsResolved => State == AlarmState.ResolvedNotAcknowledged;

    /// <summary>True while silenced.</summary>
    public bool IsSilenced => State == AlarmState.Silenced;

    /// <summary>True while escalated (highlighted on the overview).</summary>
    public bool IsEscalated => State == AlarmState.Escalated;

    /// <summary>Silence is allowed from Active only.</summary>
    public bool CanSilence => State == AlarmState.Active;

    /// <summary>Escalate is allowed from Active, Silenced or Acknowledged.</summary>
    public bool CanEscalate => State is AlarmState.Active or AlarmState.Silenced or AlarmState.Acknowledged;

    /// <summary>True once the value is back to normal.</summary>
    public bool IsCleared => State == AlarmState.Cleared;

    /// <summary>Red bar: an alarm-severity alarm that has not cleared.</summary>
    public bool IsAlarmTone => !IsCleared && Severity == AlarmSeverity.Alarm;

    /// <summary>Amber bar: a warning that has not cleared.</summary>
    public bool IsWarningTone => !IsCleared && Severity == AlarmSeverity.Warning;

    /// <summary>Severity pill colour: alarm (kept after the alarm clears).</summary>
    public bool IsAlarmSeverity => Severity == AlarmSeverity.Alarm;

    /// <summary>Severity pill colour: warning (kept after the alarm clears).</summary>
    public bool IsWarningSeverity => Severity == AlarmSeverity.Warning;

    /// <summary>Raised time with date, for the Alarms table, e.g. "9 Dec 14:03:22".</summary>
    public string RaisedText => Dated(Started);

    /// <summary>Cleared time with date, or "–" while open.</summary>
    public string ClearedText => Ended is { } end ? Dated(end) : "–";

    /// <summary>Nurse of the latest action, or "–".</summary>
    public string NurseText => LastNurse ?? "–";

    /// <summary>Plain state word for the Alarms table; <see cref="StateCaption"/> is shown on a second line.</summary>
    public string StateName => IsResolved ? "Resolved" : State.ToString();

    /// <summary>Second line under the state: "earlier session", "not acknowledged" or null.</summary>
    public string? StateCaption => FromEarlierSession ? "earlier session" : IsResolved ? "not acknowledged" : null;

    /// <summary>Not cleared yet and still tracked by the AlarmSystem.</summary>
    public bool IsOpen => !IsCleared && !FromEarlierSession;

    /// <summary>Row action visible: Silence 2 min.</summary>
    public bool ShowSilence => CanSilence && !FromEarlierSession;

    /// <summary>Row action visible: Escalate.</summary>
    public bool ShowEscalate => CanEscalate && !FromEarlierSession;

    /// <summary>Row action visible: Acknowledge.</summary>
    public bool ShowAcknowledge => NeedsAction && !FromEarlierSession;

    /// <summary>At least one row action is available (shows the narrow-window "Actions" menu button).</summary>
    public bool HasActions => ShowSilence || ShowEscalate || ShowAcknowledge;

    /// <summary>
    /// The command that asks the AlarmSystem to apply <paramref name="action"/> to this alarm
    /// (Setting = action, OldValue = current state, NewValue = alarm id). Used by the banner and the Alarms page.
    /// </summary>
    public ControlCommand ActionCommand(string alarmSystemId, string action, string nurseId, DateTime now) =>
        new(alarmSystemId, action, State.ToString(), AlarmId.ToString(), nurseId, now);

    /// <summary>Applies a later message about this alarm (Acknowledged, Silenced, Escalated, Active again, resolved or Cleared).</summary>
    public void Apply(AlarmMessage message)
    {
        if (State == AlarmState.Cleared) return; // a cleared alarm stays cleared
        if (message.State == AlarmState.Cleared)
        {
            if (State == AlarmState.ResolvedNotAcknowledged && message.NurseId is not null) LastNurse = AcknowledgedBy = message.NurseId;
            Ended = message.Timestamp;
            State = AlarmState.Cleared;
            return;
        }

        if (message.State == AlarmState.Acknowledged) LastNurse = AcknowledgedBy = message.NurseId;
        else if (message.State is AlarmState.Silenced or AlarmState.Escalated) LastNurse = ActionBy = message.NurseId;
        else if (message.State == AlarmState.ResolvedNotAcknowledged) { } // latched until acknowledged
        else if (State == AlarmState.ResolvedNotAcknowledged) Occurrences++; // same condition breached again
        else if (State != AlarmState.Silenced) return; // Active again only ends a silence or a resolved latch
        State = message.State;
    }

    private static string Time(DateTime t) => t.ToString("HH:mm:ss", CultureInfo.InvariantCulture);

    private static string Dated(DateTime t) => t.ToString("d MMM HH:mm:ss", CultureInfo.InvariantCulture);
}
