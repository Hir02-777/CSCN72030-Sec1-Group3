using NeuroGuard.Core.Devices;
using NeuroGuard.Core.Messaging;
using NeuroGuard.Devices;
using NeuroGuard.Monitoring;

namespace NeuroGuard.App;

/// <summary>Applies a strategy to the devices and alarm manager for the simulated bed.</summary>
public sealed class MonitoringSession : IDisposable
{
    private readonly IDisposable _subscription;

    public MonitoringSession(IMessageBus bus, IEnumerable<IDevice> devices, AlertManager alerts)
    {
        var bed = devices.ToArray();
        var patientId = bed.FirstOrDefault()?.PatientId ?? "P003";
        Apply(MonitoringModes.Default, bed, alerts);
        _subscription = bus.Subscribe<ModeChangeMessage>(message =>
        {
            if (message.PatientId != patientId) return;
            var mode = MonitoringModes.All.FirstOrDefault(p => p.Name == message.NewMode);
            if (mode != null) Apply(mode, bed, alerts);
        });
    }

    public void Dispose() => _subscription.Dispose();

    private static void Apply(IMonitoringMode mode, IEnumerable<IDevice> devices, AlertManager alerts)
    {
        alerts.Limits = mode.Limits;
        foreach (var sensor in devices.OfType<SensorBase>())
        {
            sensor.ChangeInterval(mode.ReadInterval);
            if (sensor is HandFunctionAssessor hand && !hand.ApplyReminderSchedule(mode.ReminderMinutes))
                throw new InvalidOperationException($"Invalid reminder interval for {mode.Name}.");
        }
    }
}
