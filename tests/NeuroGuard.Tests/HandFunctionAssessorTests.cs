using NeuroGuard.Core.Messaging;
using NeuroGuard.Devices;

namespace NeuroGuard.Tests;

[TestClass]
public class HandFunctionAssessorTests
{
    private static readonly DateTime T0 = new(2026, 11, 18, 9, 0, 0);

    private readonly MessageBus _bus = new();
    private readonly FixedClock _clock = new(T0);
    private readonly List<DeviceReading> _readings = new();
    private readonly List<AlarmMessage> _alarms = new();

    [TestInitialize]
    public void Init()
    {
        _bus.Subscribe<DeviceReading>(_readings.Add);
        _bus.Subscribe<AlarmMessage>(_alarms.Add);
    }

    private HandFunctionAssessor Assessor(params double[] scores) =>
        new("HFA-01", "P003", new[] { "seconds,score" }.Concat(scores.Select((s, i) => $"{i},{s}")), _bus, _clock);

    private ControlCommand Schedule(string value, string deviceId = "HFA-01", string setting = HandFunctionAssessor.ScheduleSetting) =>
        new(deviceId, setting, "120", value, "N001", T0);

    [TestMethod]
    public void PublishesLatestScore()
    {
        using var hfa = Assessor(42);
        Assert.AreEqual(("Hand Function", "HandFunction", "blocks/min"), (hfa.Name, hfa.DeviceType, hfa.Unit));
        Assert.IsTrue(hfa.ReadNext());
        Assert.AreEqual(42, _readings.Single().Value);
        Assert.AreEqual(0, _alarms.Count);
    }

    [TestMethod]
    public void DropOfMoreThan10_RaisesWarningWithBothScores()
    {
        using var hfa = Assessor(42, 31);
        hfa.ReadNext();
        hfa.ReadNext();
        var warning = _alarms.Single();
        Assert.AreEqual(AlarmSeverity.Warning, warning.Severity);
        Assert.AreEqual(AlarmState.Active, warning.State);
        Assert.AreEqual("Hand score dropped from 42 to 31 blocks/min", warning.Reason);
        Assert.AreEqual("HFA-01", warning.Source);
        Assert.AreEqual(31, warning.Value);
    }

    [DataTestMethod]
    [DataRow(42.0, 32.0)] // exactly 10: not more than 10
    [DataRow(42.0, 42.0)]
    [DataRow(30.0, 45.0)] // a rise
    public void DropOf10OrLess_RaisesNothing(double first, double second)
    {
        using var hfa = Assessor(first, second);
        hfa.ReadNext();
        hfa.ReadNext();
        Assert.AreEqual(0, _alarms.Count);
    }

    [TestMethod]
    public void FirstScore_NeverCountsAsADrop()
    {
        using var hfa = Assessor(5);
        hfa.ReadNext();
        Assert.AreEqual(0, _alarms.Count);
    }

    [DataTestMethod]
    [DataRow("60")]
    [DataRow("240")]
    [DataRow("480")]
    public void ValidSchedule_IsApplied(string minutes)
    {
        using var hfa = Assessor(42);
        Assert.IsTrue(hfa.ApplySetting(Schedule(minutes)));
        Assert.AreEqual(minutes, hfa.GetSettings()[HandFunctionAssessor.ScheduleSetting]);
        Assert.AreEqual(T0.AddMinutes(int.Parse(minutes)), hfa.NextTestDue);
        Assert.AreEqual(0, _alarms.Count);
    }

    [DataTestMethod]
    [DataRow("59")]
    [DataRow("481")]
    [DataRow("0")]
    [DataRow("90.5")]
    [DataRow("abc")]
    [DataRow("")]
    public void InvalidSchedule_IsRejectedAndPublished(string minutes)
    {
        using var hfa = Assessor(42);
        Assert.IsFalse(hfa.ApplySetting(Schedule(minutes)));
        Assert.AreEqual("120", hfa.GetSettings()[HandFunctionAssessor.ScheduleSetting]);

        var rejected = _alarms.Single();
        StringAssert.StartsWith(rejected.Reason, "command rejected: TestScheduleMinutes must be 60–480 minutes");
        Assert.AreEqual(AlarmSeverity.Warning, rejected.Severity);
        Assert.AreEqual("N001", rejected.NurseId);
    }

    [TestMethod]
    public void UnknownSetting_IsRejected()
    {
        using var hfa = Assessor(42);
        Assert.IsFalse(hfa.ApplySetting(Schedule("120", setting: "Volume")));
        Assert.AreEqual("command rejected: unknown setting \"Volume\"", _alarms.Single().Reason);
    }

    [TestMethod]
    public void CommandForAnotherDevice_IsRejectedWhenCalledDirectly()
    {
        using var hfa = Assessor(42);
        Assert.IsFalse(hfa.ApplySetting(Schedule("240", deviceId: "BED-01")));
        Assert.AreEqual("command rejected: command is for BED-01, not HFA-01", _alarms.Single().Reason);
    }

    [TestMethod]
    public void CommandOnTheBus_IsAppliedOnlyByTheAddressedDevice()
    {
        using var hfa = Assessor(42);
        _bus.Publish(Schedule("240", deviceId: "BED-01"));
        Assert.AreEqual("120", hfa.GetSettings()[HandFunctionAssessor.ScheduleSetting]);
        Assert.AreEqual(0, _alarms.Count, "other devices' commands are ignored, not rejected");

        _bus.Publish(Schedule("240"));
        Assert.AreEqual("240", hfa.GetSettings()[HandFunctionAssessor.ScheduleSetting]);
    }

    [TestMethod]
    public void DisposedDevice_StopsListening()
    {
        var hfa = Assessor(42);
        hfa.Dispose();
        _bus.Publish(Schedule("240"));
        Assert.AreEqual("120", hfa.GetSettings()[HandFunctionAssessor.ScheduleSetting]);
    }

    [TestMethod]
    public void TestDue_PublishesOneReminder_ThenSchedulesTheNext()
    {
        using var hfa = Assessor(42);
        _clock.Now = T0.AddMinutes(119);
        hfa.ReadNext();
        Assert.AreEqual(0, _alarms.Count, "not due yet");

        _clock.Now = T0.AddMinutes(120);
        hfa.ReadNext();
        var reminder = _alarms.Single();
        Assert.AreEqual(AlarmSeverity.Warning, reminder.Severity);
        Assert.AreEqual("Box and Blocks test due (every 120 min)", reminder.Reason);
        Assert.AreEqual(T0.AddMinutes(240), hfa.NextTestDue);

        hfa.ReadNext();
        Assert.AreEqual(1, _alarms.Count, "no duplicate reminder");
    }

    [TestMethod]
    public void ChangingSchedule_MovesTheNextTest()
    {
        using var hfa = Assessor(42);
        _clock.Now = T0.AddMinutes(100);
        Assert.IsTrue(hfa.ApplySetting(Schedule("60")));

        _clock.Now = T0.AddMinutes(130); // old schedule would be due, new one is not
        hfa.ReadNext();
        Assert.AreEqual(0, _alarms.Count);

        _clock.Now = T0.AddMinutes(160);
        hfa.ReadNext();
        Assert.AreEqual("Box and Blocks test due (every 60 min)", _alarms.Single().Reason);
    }

    [TestMethod]
    public void ShippedCsv_ParsesCleanly_AndHasOneDropPerLoop()
    {
        var warnings = new List<string>();
        using var hfa = new HandFunctionAssessor("HFA-01", "P003",
            Path.Combine(AppContext.BaseDirectory, "data", "hand_function.csv"), _bus, _clock, warnings.Add);
        for (var i = 0; i < 120; i++) Assert.IsTrue(hfa.ReadNext());

        Assert.AreEqual(0, warnings.Count);
        Assert.AreEqual(2, _alarms.Count(a => a.Reason.StartsWith("Hand score dropped")));
    }
}
