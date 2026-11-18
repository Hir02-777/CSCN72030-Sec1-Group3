using NeuroGuard.Core.Messaging;
using NeuroGuard.Devices;
using NeuroGuard.Monitoring;

namespace NeuroGuard.Tests;

[TestClass]
public class AlarmSystemTests
{
    private static readonly DateTime T0 = new(2026, 11, 18, 9, 0, 0);

    private readonly MessageBus _bus = new();
    private readonly FixedClock _clock = new(T0);
    private readonly List<AlarmMessage> _alarms = new();
    private AlarmSystem _system = null!;

    [TestInitialize]
    public void Init()
    {
        _system = new AlarmSystem("ALM-01", "P003", _bus, _clock);
        _bus.Subscribe<AlarmMessage>(_alarms.Add);
    }

    [TestCleanup]
    public void Cleanup() => _system.Dispose();

    private AlarmMessage Raise(string source = "AlertManager")
    {
        var alarm = new AlarmMessage(Guid.NewGuid(), "HR-01", "P003", 135, "above 130", AlarmSeverity.Alarm,
            AlarmState.Active, null, _clock.Now, "Heart rate 135 bpm, above 130", source);
        _bus.Publish(alarm);
        _alarms.Clear();
        return alarm;
    }

    private void ClearFromAlertManager(AlarmMessage alarm) =>
        _bus.Publish(alarm with { State = AlarmState.Cleared, Timestamp = _clock.Now });

    private bool Act(string action, Guid alarmId, string nurse = "N001") =>
        _system.ApplySetting(new ControlCommand("ALM-01", action, "", alarmId.ToString(), nurse, _clock.Now));

    // Brings a fresh AlertManager alarm into the given state.
    private AlarmMessage InState(AlarmState state)
    {
        var alarm = Raise();
        switch (state)
        {
            case AlarmState.Acknowledged: Act(AlarmSystem.Acknowledge, alarm.AlarmId); break;
            case AlarmState.Silenced: Act(AlarmSystem.Silence, alarm.AlarmId); break;
            case AlarmState.Escalated: Act(AlarmSystem.Escalate, alarm.AlarmId); break;
            case AlarmState.Cleared: ClearFromAlertManager(alarm); break;
        }
        _alarms.Clear();
        return alarm;
    }

    [TestMethod]
    public void Basics()
    {
        Assert.AreEqual(("Alarm System", "AlarmSystem", "ALM-01", "P003"), (_system.Name, _system.DeviceType, _system.Id, _system.PatientId));
        Assert.AreEqual("2", _system.GetSettings()["SilenceMinutes"]);
        Assert.IsTrue(_system.ReadNext());
    }

    [TestMethod]
    public void FollowsActiveAndClearedAlarmsFromTheBus()
    {
        var alarm = Raise();
        Assert.AreEqual(AlarmState.Active, _system.StateOf(alarm.AlarmId));
        Assert.AreEqual("1", _system.GetSettings()["OpenAlarms"]);

        ClearFromAlertManager(alarm);
        Assert.IsNull(_system.StateOf(alarm.AlarmId));
        Assert.AreEqual("0", _system.GetSettings()["OpenAlarms"]);
    }

    // ---- every (state, action) pair ----

    [DataTestMethod]
    [DataRow(AlarmState.Active, AlarmSystem.Acknowledge, AlarmState.Acknowledged)]
    [DataRow(AlarmState.Active, AlarmSystem.Silence, AlarmState.Silenced)]
    [DataRow(AlarmState.Active, AlarmSystem.Escalate, AlarmState.Escalated)]
    [DataRow(AlarmState.Silenced, AlarmSystem.Acknowledge, AlarmState.Acknowledged)]
    [DataRow(AlarmState.Silenced, AlarmSystem.Escalate, AlarmState.Escalated)]
    [DataRow(AlarmState.Escalated, AlarmSystem.Acknowledge, AlarmState.Acknowledged)]
    [DataRow(AlarmState.Acknowledged, AlarmSystem.Escalate, AlarmState.Escalated)]
    public void ValidAction_ChangesStateAndIsPublishedWithTheNurse(AlarmState from, string action, AlarmState to)
    {
        var alarm = InState(from);
        _clock.Now = T0.AddSeconds(5);

        Assert.IsTrue(Act(action, alarm.AlarmId, nurse: "N042"));

        Assert.AreEqual(to, _system.StateOf(alarm.AlarmId));
        var published = _alarms.Single();
        Assert.AreEqual(alarm.AlarmId, published.AlarmId);
        Assert.AreEqual(to, published.State);
        Assert.AreEqual("N042", published.NurseId);
        Assert.AreEqual(AlarmSystem.SourceName, published.Source);
        Assert.AreEqual(T0.AddSeconds(5), published.Timestamp);
        Assert.AreEqual(alarm.Reason, published.Reason, "reason is kept");
    }

    [DataTestMethod]
    [DataRow(AlarmState.Silenced, AlarmSystem.Silence)]
    [DataRow(AlarmState.Escalated, AlarmSystem.Silence)]
    [DataRow(AlarmState.Escalated, AlarmSystem.Escalate)]
    [DataRow(AlarmState.Acknowledged, AlarmSystem.Acknowledge)]
    [DataRow(AlarmState.Acknowledged, AlarmSystem.Silence)]
    public void InvalidAction_IsRejected_StateUnchanged(AlarmState from, string action)
    {
        var alarm = InState(from);

        Assert.IsFalse(Act(action, alarm.AlarmId));

        Assert.AreEqual(from, _system.StateOf(alarm.AlarmId));
        var rejected = _alarms.Single();
        Assert.AreEqual($"command rejected: cannot {action} an alarm that is {from}", rejected.Reason);
        Assert.AreEqual(("ALM-01", AlarmSeverity.Warning, AlarmState.Active, "N001"),
            (rejected.DeviceId, rejected.Severity, rejected.State, rejected.NurseId));
    }

    [DataTestMethod]
    [DataRow(AlarmSystem.Acknowledge)]
    [DataRow(AlarmSystem.Silence)]
    [DataRow(AlarmSystem.Escalate)]
    public void AnyAction_OnAClearedAlarm_IsRejected(string action)
    {
        var alarm = InState(AlarmState.Cleared);
        Assert.IsFalse(Act(action, alarm.AlarmId));
        StringAssert.Contains(_alarms.Single().Reason, "is not open (already cleared or unknown)");
    }

    [TestMethod]
    public void UnknownAction_BadIdAndWrongDevice_AreRejected()
    {
        var alarm = Raise();
        Assert.IsFalse(Act("Snooze", alarm.AlarmId));
        Assert.IsFalse(_system.ApplySetting(new ControlCommand("ALM-01", AlarmSystem.Acknowledge, "", "not-a-guid", "N001", T0)));
        Assert.IsFalse(_system.ApplySetting(new ControlCommand("BED-01", AlarmSystem.Acknowledge, "", alarm.AlarmId.ToString(), "N001", T0)));

        CollectionAssert.AreEqual(new[]
        {
            "command rejected: unknown alarm action \"Snooze\" (use Acknowledge, Silence or Escalate)",
            "command rejected: \"not-a-guid\" is not an alarm id",
            "command rejected: command is for BED-01, not ALM-01",
        }, _alarms.Select(a => a.Reason).ToArray());
        Assert.AreEqual(AlarmState.Active, _system.StateOf(alarm.AlarmId));
    }

    [TestMethod]
    public void RejectedCommand_IsItselfAnEvent_ThatClearsWhenAcknowledged()
    {
        Act("Snooze", Guid.NewGuid());
        var rejected = _alarms.Single();
        _alarms.Clear();

        Assert.IsTrue(Act(AlarmSystem.Acknowledge, rejected.AlarmId));
        CollectionAssert.AreEqual(new[] { AlarmState.Acknowledged, AlarmState.Cleared }, _alarms.Select(a => a.State).ToArray());
        Assert.IsNull(_system.StateOf(rejected.AlarmId));
    }

    // ---- silence timing (fake clock, no waiting) ----

    [TestMethod]
    public void Silence_ResumesAfterTwoMinutes_IfStillActive()
    {
        var alarm = InState(AlarmState.Silenced);

        _clock.Now = T0 + AlarmSystem.SilenceDuration - TimeSpan.FromSeconds(1);
        _system.ReadNext();
        Assert.AreEqual(0, _alarms.Count);
        Assert.AreEqual(AlarmState.Silenced, _system.StateOf(alarm.AlarmId));

        _clock.Now = T0 + AlarmSystem.SilenceDuration;
        _system.ReadNext();
        var resumed = _alarms.Single();
        Assert.AreEqual(AlarmState.Active, resumed.State);
        Assert.AreEqual(alarm.AlarmId, resumed.AlarmId);
        Assert.AreEqual(AlarmSystem.SourceName, resumed.Source);
        Assert.AreEqual(AlarmState.Active, _system.StateOf(alarm.AlarmId));

        _system.ReadNext();
        Assert.AreEqual(1, _alarms.Count, "resumes once");
    }

    [TestMethod]
    public void Silence_DoesNotResume_IfClearedMeanwhile()
    {
        var alarm = InState(AlarmState.Silenced);
        ClearFromAlertManager(alarm);
        _alarms.Clear();

        _clock.Now = T0.AddMinutes(5);
        _system.ReadNext();
        Assert.AreEqual(0, _alarms.Count);
    }

    [DataTestMethod]
    [DataRow(AlarmSystem.Acknowledge, AlarmState.Acknowledged)]
    [DataRow(AlarmSystem.Escalate, AlarmState.Escalated)]
    public void Silence_DoesNotResume_AfterAnotherAction(string action, AlarmState expected)
    {
        var alarm = InState(AlarmState.Silenced);
        Act(action, alarm.AlarmId);
        _alarms.Clear();

        _clock.Now = T0.AddMinutes(5);
        _system.ReadNext();
        Assert.AreEqual(0, _alarms.Count);
        Assert.AreEqual(expected, _system.StateOf(alarm.AlarmId));
    }

    [TestMethod]
    public void SilenceAgain_AfterResume_StartsANewTwoMinutes()
    {
        var alarm = InState(AlarmState.Silenced);
        _clock.Now = T0.AddMinutes(2);
        _system.ReadNext();
        Assert.IsTrue(Act(AlarmSystem.Silence, alarm.AlarmId));
        _alarms.Clear();

        _clock.Now = T0.AddMinutes(3);
        _system.ReadNext();
        Assert.AreEqual(0, _alarms.Count);
        _clock.Now = T0.AddMinutes(4);
        _system.ReadNext();
        Assert.AreEqual(AlarmState.Active, _alarms.Single().State);
    }

    // ---- events vs. conditions ----

    [TestMethod]
    public void DeviceEvent_ClearsWhenAcknowledged()
    {
        var reminder = Raise(source: "HFA-01");
        Assert.IsTrue(Act(AlarmSystem.Acknowledge, reminder.AlarmId));

        CollectionAssert.AreEqual(new[] { AlarmState.Acknowledged, AlarmState.Cleared }, _alarms.Select(a => a.State).ToArray());
        Assert.IsTrue(_alarms.All(a => a.NurseId == "N001"));
        Assert.IsNull(_system.StateOf(reminder.AlarmId));
    }

    [TestMethod]
    public void AlertManagerAlarm_StaysOpenWhenAcknowledged_UntilTheValueIsNormal()
    {
        var alarm = Raise();
        Act(AlarmSystem.Acknowledge, alarm.AlarmId);
        Assert.AreEqual(AlarmState.Acknowledged, _alarms.Single().State);
        Assert.AreEqual(AlarmState.Acknowledged, _system.StateOf(alarm.AlarmId));
    }

    [TestMethod]
    public void DashboardAcknowledgement_IsFollowed()
    {
        var alarm = Raise();
        _bus.Publish(alarm with { State = AlarmState.Acknowledged, NurseId = "N001", Source = "MainDashboard" });
        Assert.AreEqual(AlarmState.Acknowledged, _system.StateOf(alarm.AlarmId));
    }

    // ---- with the real AlertManager and the bus ----

    [TestMethod]
    public void EndToEnd_AlertManagerRecordsTheAcknowledgingNurse()
    {
        using var manager = new AlertManager(_bus);
        var hr = new HeartRateMonitor("HR-01", "P003", new[] { "s,bpm", "0,140", "1,80" }, _bus, _clock);
        hr.ReadNext();
        var raised = _alarms.Single();

        _bus.Publish(new ControlCommand("ALM-01", AlarmSystem.Acknowledge, "Active", raised.AlarmId.ToString(), "N007", _clock.Now));
        Assert.AreEqual(AlarmState.Acknowledged, manager.CurrentAlarms.Single().State);

        hr.ReadNext();
        var cleared = _alarms.Last();
        Assert.AreEqual(AlarmState.Cleared, cleared.State);
        Assert.AreEqual("N007", cleared.NurseId);
        Assert.IsNull(_system.StateOf(raised.AlarmId));
    }

    [TestMethod]
    public void CommandsForOtherDevices_AreIgnored()
    {
        var alarm = Raise();
        _bus.Publish(new ControlCommand("BED-01", AlarmSystem.Acknowledge, "", alarm.AlarmId.ToString(), "N001", T0));
        Assert.AreEqual(0, _alarms.Count);
        Assert.AreEqual(AlarmState.Active, _system.StateOf(alarm.AlarmId));
    }

    [TestMethod]
    public void Dispose_StopsListening()
    {
        _system.Dispose();
        var alarm = Raise();
        Assert.IsNull(_system.StateOf(alarm.AlarmId));
    }

    [TestMethod]
    public void Factory_CreatesTheAlarmSystem_WithoutACsv()
    {
        var devices = new DeviceFactory(_bus).CreateAll(Path.Combine(AppContext.BaseDirectory, "data", "devices.json"));
        Assert.IsInstanceOfType<AlarmSystem>(devices.Single(d => d.Id == "ALM-01"));
        foreach (var d in devices) (d as IDisposable)?.Dispose();
    }
}
