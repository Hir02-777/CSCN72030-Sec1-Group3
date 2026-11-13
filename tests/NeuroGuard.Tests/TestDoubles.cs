using NeuroGuard.Core.Time;

namespace NeuroGuard.Tests;

/// <summary>Clock frozen at a known time.</summary>
internal sealed class FixedClock(DateTime now) : IClock
{
    public DateTime Now { get; set; } = now;
}
