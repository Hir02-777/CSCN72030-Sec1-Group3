using NeuroGuard.Core.Messaging;

namespace NeuroGuard.Monitoring;

/// <summary>The limits now in use for a patient, published whenever a limit or the monitoring mode changes so every page shows them.</summary>
/// <param name="Limits">Limits per device type: the mode's defaults with the patient's custom limits on top.</param>
/// <param name="CustomVitals">Names of the vitals with a custom limit, e.g. "SpO2"; empty after a mode change.</param>
public sealed record AlertLimitsMessage(
    string PatientId,
    IReadOnlyDictionary<string, AlarmLimits> Limits,
    IReadOnlyList<string> CustomVitals,
    DateTime Timestamp) : IMessage
{
    /// <inheritdoc />
    public string Source => "MonitoringSession";
}
