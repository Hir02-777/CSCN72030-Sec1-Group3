using System.Globalization;

namespace NeuroGuard.Core.Messaging;

/// <summary>One measurement published by a device.</summary>
/// <param name="SecondaryValue">Optional second value, e.g. diastolic pressure when <paramref name="Value"/> is systolic.</param>
public sealed record DeviceReading(
    string DeviceId,
    string DeviceType,
    string PatientId,
    DateTime Timestamp,
    double Value,
    string Unit,
    DeviceStatus Status = DeviceStatus.Normal,
    double? SecondaryValue = null) : IMessage
{
    /// <summary>Optional descriptive telemetry, such as a location name or pump state.</summary>
    public string? TextValue { get; init; }

    /// <inheritdoc />
    public string Source => DeviceId;

    /// <summary>Value formatted for display, e.g. "82" or "186/94".</summary>
    public string DisplayValue => SecondaryValue is { } second
        ? $"{Format(Value)}/{Format(second)}"
        : Format(Value);

    private static string Format(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
}

/// <summary>A nurse changing a device setting. Values are strings so any setting type fits.</summary>
public sealed record ControlCommand(
    string DeviceId,
    string Setting,
    string OldValue,
    string NewValue,
    string NurseId,
    DateTime Timestamp) : IMessage
{
    /// <inheritdoc />
    public string Source => NurseId;
}

/// <summary>An alarm raised, acknowledged or cleared for a device reading.</summary>
/// <param name="Limit">The limit that was crossed, in plain words, e.g. "above 130".</param>
/// <param name="Reason">Human-readable explanation shown on the dashboard.</param>
public sealed record AlarmMessage(
    Guid AlarmId,
    string DeviceId,
    string PatientId,
    double Value,
    string Limit,
    AlarmSeverity Severity,
    AlarmState State,
    string? NurseId,
    DateTime Timestamp,
    string Reason,
    string Source = "AlertManager") : IMessage;

/// <summary>A nurse switching a patient's monitoring mode.</summary>
public sealed record ModeChangeMessage(
    string PatientId,
    string OldMode,
    string NewMode,
    string NurseId,
    DateTime Timestamp) : IMessage
{
    /// <inheritdoc />
    public string Source => NurseId;
}

/// <summary>The patient's location tag reporting a different place than before.</summary>
public sealed record LocationChangeMessage(
    string DeviceId,
    string PatientId,
    string OldLocation,
    string NewLocation,
    DateTime Timestamp) : IMessage
{
    /// <inheritdoc />
    public string Source => DeviceId;
}
