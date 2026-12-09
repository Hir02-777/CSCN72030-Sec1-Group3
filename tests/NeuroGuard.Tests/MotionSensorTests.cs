using NeuroGuard.Core.Messaging;
using NeuroGuard.Devices;
using NeuroGuard.Monitoring;

namespace NeuroGuard.Tests;

[TestClass]
public class MotionSensorTests
{
    private readonly MessageBus _bus = new();
    private readonly List<DeviceReading> _readings = new();
    private readonly List<AlarmMessage> _alarms = new();

    [TestInitialize]
    public void Init()
    {
        _bus.Subscribe<DeviceReading>(_readings.Add);
        _bus.Subscribe<AlarmMessage>(_alarms.Add);
    }

    private MotionSensor Sensor(params string[] states) =>
        new("MOT-01", "P003", new[] { "seconds,state" }.Concat(states.Select((s, i) => $"{i},{s}")), _bus);

    [DataTestMethod]
    [DataRow(0.0, "In bed")]
    [DataRow(1.0, "Restless")]
    [DataRow(2.0, "Bed exit")]
    [DataRow(3.0, "Unknown")]
    public void StateName_IsAWord(double state, string expected) => Assert.AreEqual(expected, MotionSensor.StateName(state));

    [TestMethod]
    public void PublishesStateCode()
    {
        var motion = Sensor("1");
        Assert.AreEqual(("Motion", "Motion", "state"), (motion.Name, motion.DeviceType, motion.Unit));
        Assert.IsTrue(motion.ReadNext());
        Assert.AreEqual(1, _readings.Single().Value);
    }

    [DataTestMethod]
    [DataRow("3")]
    [DataRow("-1")]
    [DataRow("1.5")]
    [DataRow("restless")]
    public void InvalidState_IsSkippedWithWarning(string state)
    {
        var warnings = new List<string>();
        var motion = new MotionSensor("MOT-01", "P003", new[] { "seconds,state", $"0,{state}" }, _bus, onWarning: warnings.Add);
        Assert.IsFalse(motion.ReadNext());
        Assert.AreEqual(0, _readings.Count);
        Assert.AreEqual(1, warnings.Count);
    }

    [TestMethod]
    public void BedExit_RaisesAlarm_RestlessDoesNot_InBedClears()
    {
        using var manager = new AlertManager(_bus);
        var motion = Sensor("0", "1", "2", "2", "0");

        motion.ReadNext();
        motion.ReadNext();
        Assert.AreEqual(0, _alarms.Count, "In bed and Restless are normal");

        motion.ReadNext();
        motion.ReadNext();
        var raised = _alarms.Single();
        Assert.AreEqual(AlarmSeverity.Alarm, raised.Severity);
        Assert.AreEqual(AlarmState.Active, raised.State);
        Assert.AreEqual("Bed 3: bed exit detected", raised.Reason);

        motion.ReadNext();
        Assert.AreEqual(AlarmState.ResolvedNotAcknowledged, _alarms.Last().State, "unacknowledged bed exit stays latched");
        Assert.AreEqual(raised.AlarmId, _alarms.Last().AlarmId);
    }

    [TestMethod]
    public void ShippedCsv_ParsesCleanly_AndHasEveryState()
    {
        var warnings = new List<string>();
        var motion = new MotionSensor("MOT-01", "P003", Path.Combine(AppContext.BaseDirectory, "data", "motion.csv"), _bus,
            onWarning: warnings.Add);
        for (var i = 0; i < 60; i++) Assert.IsTrue(motion.ReadNext());

        CollectionAssert.AreEquivalent(new[] { 0.0, 1.0, 2.0 }, _readings.Select(r => r.Value).Distinct().ToArray());
        Assert.AreEqual(0, warnings.Count);
    }
}
