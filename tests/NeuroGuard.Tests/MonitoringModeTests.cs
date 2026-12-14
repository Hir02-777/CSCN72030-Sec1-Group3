using NeuroGuard.App;
using NeuroGuard.App.ViewModels;
using NeuroGuard.Core.Devices;
using NeuroGuard.Core.Messaging;
using NeuroGuard.Devices;
using NeuroGuard.Monitoring;

namespace NeuroGuard.Tests;

[TestClass]
public class MonitoringModeTests
{
    [DataTestMethod]
    [DataRow("Critical", 1, 60)]
    [DataRow("Acute", 5, 120)]
    [DataRow("Stable", 30, 480)]
    public void ModeAppliesCadenceLimitsAndOneReminder(string name, int seconds, int reminderMinutes)
    {
        var clock = new FixedClock(new DateTime(2026, 11, 20));
        var bus = new MessageBus();
        var hand = new HandFunctionAssessor("HFA", "P003", new[] { "s,score", "0,42", "1,43" }, bus, clock);
        using var alerts = new AlertManager(bus);
        var warnings = new List<AlarmMessage>();
        using var subscription = bus.Subscribe<AlarmMessage>(warnings.Add);
        var scores = new List<double>();
        using var readings = bus.Subscribe<DeviceReading>(r => scores.Add(r.Value));
        hand.ReadNext();
        var profile = MonitoringModes.All.Single(p => p.Name == name);
        using var session = new MonitoringSession(bus, new[] { hand }, alerts);
        if (name != MonitoringModes.Default.Name)
            bus.Publish(new ModeChangeMessage("P003", MonitoringModes.Default.Name, name, "N001", clock.Now));
        Assert.AreEqual(TimeSpan.FromSeconds(seconds), hand.Interval);
        Assert.IsFalse(hand.IsRunning);
        CollectionAssert.IsSubsetOf(profile.Limits.ToArray(), alerts.Limits.ToArray()); // plus the scenario rules
        Assert.AreEqual(clock.Now.AddMinutes(reminderMinutes), hand.NextTestDue);
        clock.Now = hand.NextTestDue.AddSeconds(-1);
        hand.ReadNext();
        Assert.AreEqual(43d, scores.Last());
        Assert.AreEqual(0, warnings.Count);
        clock.Now = clock.Now.AddSeconds(1);
        hand.ReadNext();
        hand.ReadNext();
        Assert.AreEqual(1, warnings.Count);
    }

    [TestMethod]
    public void ConfirmSwitchUpdatesRunningSensorAndPublishesOnce()
    {
        var bus = new MessageBus();
        var clock = new FixedClock(new DateTime(2026, 11, 20));
        var heart = new HeartRateMonitor("HR", "P003", new[] { "s,bpm", "0,80" }, bus, clock);
        IDevice[] devices = { heart };
        using var alerts = new AlertManager(bus);
        using var session = new MonitoringSession(bus, devices, alerts);
        using var overview = new OverviewViewModel(bus, devices, clock, action => action(), "N001");
        var events = new List<ModeChangeMessage>();
        using var subscription = bus.Subscribe<ModeChangeMessage>(events.Add);
        heart.Start(MonitoringModes.Default.ReadInterval);
        try
        {
            overview.RequestModeCommand.Execute("Acute");
            overview.Pending!.ConfirmCommand.Execute(null);
            Assert.IsTrue(heart.IsRunning);
            Assert.AreEqual(TimeSpan.FromSeconds(5), heart.Interval);
            Assert.AreSame(alerts.Limits["HeartRate"], overview.HeartRateLimits);
            Assert.AreEqual(new ModeChangeMessage("P003", "Critical", "Acute", "N001", clock.Now), events.Single());
        }
        finally { heart.Stop(); }
    }

    [TestMethod]
    public void BusUpdatesHeartRateCardAndAlarmClassificationTogether()
    {
        var bus = new MessageBus();
        var clock = new FixedClock(new DateTime(2026, 11, 20));
        var devices = new[] { new HeartRateMonitor("HR", "P003", new[] { "s,bpm", "0,80" }, bus, clock) };
        using var alerts = new AlertManager(bus);
        using var session = new MonitoringSession(bus, devices, alerts);
        using var overview = new OverviewViewModel(bus, devices, clock, a => a(), "N001");

        Check("Critical", "50–110", "< 40 / > 130", DeviceStatus.Alarm, DeviceStatus.Warning);
        bus.Publish(new ModeChangeMessage("P003", "Critical", "Acute", "N001", clock.Now));
        Check("Acute", "48–115", "< 38 / > 135", DeviceStatus.Warning, DeviceStatus.Warning);
        bus.Publish(new ModeChangeMessage("P003", "Acute", "Stable", "N001", clock.Now));
        Check("Stable", "45–120", "< 35 / > 140", DeviceStatus.Warning, DeviceStatus.Normal);

        void Check(string mode, string warn, string alarm, DeviceStatus at132, DeviceStatus at118)
        {
            Assert.AreEqual(mode, overview.Mode);
            Assert.AreEqual(warn, overview.WarnRangeText);
            Assert.AreEqual(alarm, overview.AlarmRangeText);
            Assert.AreSame(alerts.Limits["HeartRate"], overview.HeartRateLimits);
            Assert.AreEqual(at132, alerts.Limits["HeartRate"].Classify(132));
            Assert.AreEqual(at118, alerts.Limits["HeartRate"].Classify(118));
            Assert.AreSame(DraftLimits.Temperature, alerts.Limits["Thermometer"]);
        }
    }

    [TestMethod]
    public void CancelDoesNotChangeTimersLimitsScheduleOrPublish()
    {
        var bus = new MessageBus();
        var clock = new FixedClock(new DateTime(2026, 11, 20));
        var hand = new HandFunctionAssessor("HFA", "P003", new[] { "s,score", "0,42" }, bus, clock);
        var devices = new[] { hand };
        using var alerts = new AlertManager(bus);
        using var session = new MonitoringSession(bus, devices, alerts);
        using var overview = new OverviewViewModel(bus, devices, clock, a => a(), "N001");
        using var controls = new ControlsViewModel(bus, devices, clock, a => a(), "N001");
        bus.Publish(new ModeChangeMessage("P003", "Critical", "Acute", "N001", clock.Now));
        var due = hand.NextTestDue;
        var events = new List<ModeChangeMessage>();
        using var subscription = bus.Subscribe<ModeChangeMessage>(events.Add);
        clock.Now = clock.Now.AddMinutes(1);
        overview.RequestModeCommand.Execute("Stable");
        overview.Pending!.CancelCommand.Execute(null);
        Assert.IsFalse(overview.HasPending);
        Assert.AreEqual(0, events.Count);
        Assert.AreEqual("Acute", overview.Mode);
        CollectionAssert.IsSubsetOf(MonitoringModes.Acute.Limits.ToArray(), alerts.Limits.ToArray());
        Assert.AreSame(alerts.Limits["HeartRate"], overview.HeartRateLimits);
        Assert.AreEqual(TimeSpan.FromSeconds(5), hand.Interval);
        Assert.AreEqual(due, hand.NextTestDue);
        Assert.AreEqual(120d, controls.HandSchedule.AppliedValue);
    }

    [DataTestMethod]
    [DataRow(15)]
    [DataRow(59)]
    [DataRow(481)]
    [DataRow(1440)]
    public void InvalidReminderLeavesScheduleUnchanged(int minutes)
    {
        var clock = new FixedClock(new DateTime(2026, 11, 20));
        var hand = new HandFunctionAssessor("HFA", "P003", new[] { "s,score", "0,42" }, new MessageBus(), clock);
        var due = hand.NextTestDue;
        Assert.IsFalse(hand.ApplyReminderSchedule(minutes));
        Assert.AreEqual(due, hand.NextTestDue);
    }
}
