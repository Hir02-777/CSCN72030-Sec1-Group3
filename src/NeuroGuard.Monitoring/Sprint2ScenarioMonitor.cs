
using System;
using System.Collections.Generic;

namespace NeuroGuard.Monitoring;

public sealed class Sprint2ScenarioMonitor
{
    private readonly AlertManager _alertManager;

    public Sprint2ScenarioMonitor(AlertManager alertManager)
    {
        _alertManager = alertManager
            ?? throw new ArgumentNullException(nameof(alertManager));
    }

    public void Configure(
        IReadOnlyDictionary<string, AlarmLimits> modeLimits)
    {
        if (modeLimits is null)
            throw new ArgumentNullException(nameof(modeLimits));

        var combined =
            new Dictionary<string, AlarmLimits>(modeLimits);

       
        combined.TryAdd("Fall", new AlarmLimits(
            "Fall detected", "event",
            null, null, null, 0));

        combined.TryAdd("BedExit", new AlarmLimits(
            "Bed exit", "event",
            null, null, null, 0));

        _alertManager.Limits = combined;
    }
}
