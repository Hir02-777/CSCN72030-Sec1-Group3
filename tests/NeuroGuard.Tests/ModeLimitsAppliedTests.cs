using NeuroGuard.App;
using NeuroGuard.App.ViewModels;
using NeuroGuard.Core.Messaging;
using NeuroGuard.Devices;
using NeuroGuard.Monitoring;

namespace NeuroGuard.Tests;

/// <summary>
/// The mode chosen on the Overview chip must change what the AlertManager evaluates, wired as in App.axaml.cs
/// (every shipped device, the AlertManager, the MonitoringSession and the Overview on one bus).
/// </summary>
[TestClass]
public class ModeLimitsAppliedTests
{
    [TestMethod]
    public void StableFromTheModeChip_JudgesTheLastReadingAgainAtOnce_38IsAWarning_34IsAnAlarm()
    {
        var bus = new MessageBus();
        var clock = new FixedClock(new DateTime(2026, 12, 10, 9, 0, 0));
        var devices = new DeviceFactory(bus, clock).CreateAll(Path.Combine(AppContext.BaseDirectory, "data", "devices.json"));
        using var alerts = new AlertManager(bus);
        using var session = new MonitoringSession(bus, devices, alerts);
        using var overview = new OverviewViewModel(bus, devices, clock, a => a(), "N001");
        var failures = new List<string>();
        bus.HandlerFailed += (ex, m) => failures.Add($"{m.GetType().Name}: {ex.Message}");
        var alarms = new List<AlarmMessage>();
        bus.Subscribe<AlarmMessage>(alarms.Add);
        try
        {
            var hr = devices.Single(d => d.DeviceType == "HeartRate");
            void Hr(double bpm) => bus.Publish(new DeviceReading(hr.Id, "HeartRate", hr.PatientId, clock.Now, bpm, "bpm"));
            Hr(38); // still Critical: below 40 is an Alarm
            Assert.AreEqual((AlarmSeverity.Alarm, "below 40"), (alarms.Last().Severity, alarms.Last().Limit));
            Assert.AreEqual(DeviceStatus.Alarm, overview.HeartRate!.Status);

            overview.RequestModeCommand.Execute("Stable");
            overview.Pending!.ConfirmCommand.Execute(null);

            Assert.AreEqual("", string.Join("; ", failures), "no handler failed while applying the mode");
            CollectionAssert.IsSubsetOf(MonitoringModes.Stable.Limits.ToArray(), alerts.Limits.ToArray(), "the AlertManager evaluates with Stable's table");
            Assert.IsTrue(devices.OfType<SensorBase>().All(s => s.Interval == MonitoringModes.Stable.ReadInterval), "every sensor reads every 30 s");

            // No new reading yet (the next one is up to 30 s away): the last 38 bpm is judged again with Stable limits now.
            Assert.AreEqual((AlarmSeverity.Warning, "below 45", AlarmState.Active), (alarms.Last().Severity, alarms.Last().Limit, alarms.Last().State),
                "38 bpm in Stable is a Warning as soon as the mode changes");
            Assert.AreEqual(DeviceStatus.Warning, overview.HeartRate!.Status, "the tile agrees with the Heart Rate Range card");
            Assert.AreEqual(DeviceStatus.Warning, overview.HeartRateStatus);
            Assert.AreEqual("below 45", alerts.CurrentAlarms.Single(a => a.DeviceId == hr.Id).Limit);

            Hr(34);
            Assert.AreEqual((AlarmSeverity.Alarm, "below 35"), (alarms.Last().Severity, alarms.Last().Limit), "34 bpm in Stable");
            Assert.AreEqual(DeviceStatus.Alarm, overview.HeartRate!.Status);
        }
        finally { foreach (var d in devices) (d as IDisposable)?.Dispose(); }
    }
}
