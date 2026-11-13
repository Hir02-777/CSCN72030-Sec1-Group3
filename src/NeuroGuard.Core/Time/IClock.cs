namespace NeuroGuard.Core.Time;

/// <summary>Source of the current time, so tests can use a fixed clock.</summary>
public interface IClock
{
    /// <summary>The current time.</summary>
    DateTime Now { get; }
}

/// <summary><see cref="IClock"/> backed by the system clock (local time).</summary>
public sealed class SystemClock : IClock
{
    /// <summary>Shared instance.</summary>
    public static readonly SystemClock Instance = new();

    /// <inheritdoc />
    public DateTime Now => DateTime.Now;
}
