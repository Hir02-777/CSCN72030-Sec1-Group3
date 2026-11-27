
using NeuroGuard.Core.Messaging;

namespace NeuroGuard.Monitoring;

public sealed class Sprint2ScenarioRules
{
    private readonly AlertManager _manager;
    private readonly IMessageBus _bus;

    public Sprint2ScenarioRules(AlertManager manager, IMessageBus bus)
    {
        _manager = manager ?? throw new ArgumentNullException(nameof(manager));
        _bus = bus ?? throw new ArgumentNullException(nameof(bus));
    }

   
    public void SetMode(IReadOnlyDictionary<string, AlarmLimits> modeLimits)
    {
        ArgumentNullException.ThrowIfNull(modeLimits);
        var limits = new Dictionary<string, AlarmLimits>(modeLimits);
        foreach (var (key, label) in new[]
        {
            ("Fall", "Fall detected"),
            ("BedExit", "Bed exit detected"),
            ("IVBlocked", "IV blockage detected")
        })
            limits.TryAdd(key, new AlarmLimits(label, "event", null, null, null, 0));
        _manager.Limits = limits;
    }

   
    public void Report(string deviceId, string deviceType, string patientId, double value,
        string unit, DateTime timestamp)
    {
        _bus.Publish(new DeviceReading(deviceId, deviceType, patientId, timestamp, value, unit));
    }

    public void ReportFall(string patientId, bool detected, DateTime timestamp) =>
        Report($"{patientId}-Fall", "Fall", patientId, detected ? 1 : 0, "event", timestamp);

    public void ReportBedExit(string patientId, bool detected, DateTime timestamp) =>
        Report($"{patientId}-BedExit", "BedExit", patientId, detected ? 1 : 0, "event", timestamp);

    public void ReportIVBlocked(string patientId, bool blocked, DateTime timestamp) =>
        Report($"{patientId}-IVBlocked", "IVBlocked", patientId, blocked ? 1 : 0, "event", timestamp);

    public void ReportIVLevel(string patientId, double level, DateTime timestamp) =>
        Report($"{patientId}-IVLevel", "IVLevel", patientId, level, "%", timestamp);

    public void ReportLocationMinutes(string patientId, double minutes, DateTime timestamp) =>
        Report($"{patientId}-LocationMinutes", "LocationMinutes", patientId, minutes, "min", timestamp);
}
