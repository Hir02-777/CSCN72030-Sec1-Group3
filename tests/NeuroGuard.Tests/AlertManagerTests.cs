using NeuroGuard.Core.Messaging;
using NeuroGuard.Monitoring;

namespace NeuroGuard.Tests;

[TestClass]
public class AlertManagerTests
{
    private static readonly DateTime T = new(2026, 1, 1, 8, 0, 0);
    private readonly MessageBus _bus = new();
    private readonly List<AlarmMessage> _alarms = new();
    private AlertManager _manager = null!;

    [TestInitialize]
    public void Init()
    {
        _manager = new AlertManager(_bus);
        _bus.Subscribe<AlarmMessage>(_alarms.Add);
    }

    [TestCleanup]
    public void Cleanup() => _manager.Dispose();

    [DataTestMethod]
    [DataRow(37.0, null, null)]
    [DataRow(38.5, AlarmSeverity.Warning, "above 38")]
    [DataRow(39.5, AlarmSeverity.Alarm, "above 39")]
    public void Temperature_UsesDraftLimits(double celsius, AlarmSeverity? severity, string? limit)
    {
        _bus.Publish(new DeviceReading("TEMP-01", "Thermometer", "P003", T, celsius, "°C"));
        Assert.AreEqual(severity, _alarms.SingleOrDefault()?.Severity);
        Assert.AreEqual(limit, _alarms.SingleOrDefault()?.Limit);
    }

    private void Hr(double bpm) => _bus.Publish(new DeviceReading("HR-01", "HeartRate", "P003", T, bpm, "bpm"));

    [DataTestMethod]
    [DataRow(129.0, AlarmSeverity.Warning, "above 110")]
    [DataRow(130.0, AlarmSeverity.Warning, "above 110")]
    [DataRow(131.0, AlarmSeverity.Alarm, "above 130")]
    [DataRow(39.0, AlarmSeverity.Alarm, "below 40")]
    [DataRow(40.0, AlarmSeverity.Warning, "below 50")]
    [DataRow(41.0, AlarmSeverity.Warning, "below 50")]
    public void Boundaries_RaiseExpectedSeverity(double bpm, AlarmSeverity severity, string limit)
    {
        Hr(bpm);
        Assert.AreEqual(1, _alarms.Count);
        var a = _alarms[0];
        Assert.AreEqual(severity, a.Severity);
        Assert.AreEqual(AlarmState.Active, a.State);
        Assert.AreEqual(limit, a.Limit);
        Assert.AreEqual("AlertManager", a.Source);
        Assert.AreEqual("HR-01", a.DeviceId);
        Assert.AreEqual("P003", a.PatientId);
    }

    [TestMethod]
    public void Reason_IsPlainWords()
    {
        Hr(135);
        Assert.AreEqual("Heart rate 135 bpm, above 130", _alarms.Single().Reason);
    }

    [TestMethod]
    public void NormalReading_RaisesNothing()
    {
        Hr(80);
        Assert.AreEqual(0, _alarms.Count);
    }

    [TestMethod]
    public void NoDuplicate_WhileSameAlarmActive()
    {
        Hr(135);
        Hr(138);
        Hr(132);
        Assert.AreEqual(1, _alarms.Count);
    }

    [TestMethod]
    public void BackToNormal_UnacknowledgedAlarm_LatchesForSameAlarmId()
    {
        Hr(135);
        Hr(80);
        Assert.AreEqual(2, _alarms.Count);
        Assert.AreEqual(AlarmState.ResolvedNotAcknowledged, _alarms[1].State);
        Assert.AreEqual(_alarms[0].AlarmId, _alarms[1].AlarmId);
        Assert.AreEqual(0, _manager.CurrentAlarms.Count);

        Hr(81);
        Assert.AreEqual(2, _alarms.Count, "no second message");
    }

    [TestMethod]
    public void Escalation_ClearsWarning_AndRaisesAlarm()
    {
        Hr(115);
        Hr(135);
        Assert.AreEqual(3, _alarms.Count);
        Assert.AreEqual(AlarmState.Cleared, _alarms[1].State);
        Assert.AreEqual(_alarms[0].AlarmId, _alarms[1].AlarmId);
        Assert.AreEqual(AlarmSeverity.Alarm, _alarms[2].Severity);
        Assert.AreEqual(AlarmState.Active, _alarms[2].State);
    }

    [TestMethod]
    public void Acknowledge_FromDashboard_MarksAlarm_AndStillClearsLater()
    {
        Hr(135);
        var active = _alarms[0];
        _bus.Publish(active with { State = AlarmState.Acknowledged, NurseId = "N001", Source = "MainDashboard" });

        var current = _manager.CurrentAlarms.Single();
        Assert.AreEqual(AlarmState.Acknowledged, current.State);
        Assert.AreEqual("N001", current.NurseId);

        Hr(136); // still high: no re-raise after acknowledge
        Assert.AreEqual(2, _alarms.Count, "only Active + the ack itself");

        Hr(80);
        var cleared = _alarms.Last();
        Assert.AreEqual(AlarmState.Cleared, cleared.State);
        Assert.AreEqual("N001", cleared.NurseId);
        Assert.AreEqual("AlertManager", cleared.Source);
    }

    [TestMethod]
    public void Acknowledge_FromOtherSource_IsIgnored()
    {
        Hr(135);
        _bus.Publish(_alarms[0] with { State = AlarmState.Acknowledged, NurseId = "N001", Source = "Somebody" });
        Assert.AreEqual(AlarmState.Active, _manager.CurrentAlarms.Single().State);
    }

    [TestMethod]
    public void UnknownDeviceType_IsIgnored()
    {
        _bus.Publish(new DeviceReading("X-01", "Unknown", "P003", T, 999, "?"));
        Assert.AreEqual(0, _alarms.Count);
    }

    [TestMethod]
    public void SwappedLimitsTable_IsUsed()
    {
        _manager.Limits = new Dictionary<string, AlarmLimits>
        {
            ["HeartRate"] = DraftLimits.HeartRate with { AlarmHigh = 150, WarnHigh = 140 },
        };
        Hr(135);
        Assert.AreEqual(0, _alarms.Count);
    }

    [TestMethod]
    public void Dispose_StopsListening()
    {
        _manager.Dispose();
        Hr(135);
        Assert.AreEqual(0, _alarms.Count);
    }
}
