namespace NeuroGuard.Core.Messaging;

/// <summary>Classification of a single reading.</summary>
public enum DeviceStatus { Normal, Warning, Alarm }

/// <summary>How serious an alarm is.</summary>
public enum AlarmSeverity { Warning, Alarm }

/// <summary>
/// Lifecycle of an alarm: Active → Acknowledged / Silenced / Escalated → Cleared.
/// A silenced alarm becomes Active again if it has not cleared when the silence ends.
/// </summary>
public enum AlarmState { Active, Acknowledged, Cleared, Silenced, Escalated }
