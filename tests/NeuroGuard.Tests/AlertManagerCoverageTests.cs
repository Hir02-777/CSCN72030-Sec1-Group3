
using NeuroGuard.Core.Messaging;
using NeuroGuard.Monitoring;

namespace NeuroGuard.Tests;

[TestClass]
public class AlertManagerCoverageTests
{
    private static readonly DateTime T =
        new(2026, 1, 1, 8, 0, 0);

    [TestMethod]
    public void Acknowledge_UnknownAlarm_IsIgnored()
    {
        var bus = new MessageBus();
        using var manager = new AlertManager(bus);

        bus.Publish(new DeviceReading(
            "HR-01", "HeartRate", "P003", T, 135, "bpm"));

        var active = manager.CurrentAlarms.Single();

        bus.Publish(active with
        {
            AlarmId = Guid.NewGuid(),
            State = AlarmState.Acknowledged,
            NurseId = "N001",
            Source = "MainDashboard"
        });

        Assert.AreEqual(1, manager.CurrentAlarms.Count);
        Assert.AreEqual(active.AlarmId,
            manager.CurrentAlarms.Single().AlarmId);
        Assert.AreEqual(AlarmState.Active,
            manager.CurrentAlarms.Single().State);
    }

    [TestMethod]
    public void NonAcknowledgement_FromDashboard_IsIgnored()
    {
        var bus = new MessageBus();
        using var manager = new AlertManager(bus);

        bus.Publish(new DeviceReading(
            "HR-01", "HeartRate", "P003", T, 135, "bpm"));

        var active = manager.CurrentAlarms.Single();

        bus.Publish(active with
        {
            State = AlarmState.Cleared,
            NurseId = "N001",
            Source = "MainDashboard"
        });

        Assert.AreEqual(1, manager.CurrentAlarms.Count);
        Assert.AreEqual(AlarmState.Active,
            manager.CurrentAlarms.Single().State);
    }
}
