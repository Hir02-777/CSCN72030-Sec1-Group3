using NeuroGuard.App.ViewModels;
using NeuroGuard.Core.Devices;
using NeuroGuard.Core.Messaging;
using NeuroGuard.Devices;
using NeuroGuard.Monitoring;

namespace NeuroGuard.Tests;

/// <summary>
/// Latching alarms: an ALARM that returns to normal before anyone acknowledged it stays as ResolvedNotAcknowledged
/// until a nurse acknowledges it. AlertManager + AlarmSystem on one bus, as in the app.
/// </summary>
[TestClass]
public class LatchingAlarmTests
{
    private static readonly DateTime T = new(2026, 12, 9, 9, 0, 0);
    private readonly MessageBus _bus = new();
    private readonly FixedClock _clock = new(T);
    private readonly List<AlarmMessage> _alarms = new();
    private AlertManager _manager = null!;
    private AlarmSystem _system = null!;

    [TestInitialize]
    public void Init()
    {
        _manager = new AlertManager(_bus);
        _system = new AlarmSystem("ALM-01", "P003", _bus, _clock);
        _bus.Subscribe<AlarmMessage>(_alarms.Add);
    }

    [TestCleanup]
    public void Cleanup() { _system.Dispose(); _manager.Dispose(); }

    private void Hr(double bpm) => _bus.Publish(new DeviceReading("HR-01", "HeartRate", "P003", _clock.Now, bpm, "bpm"));

    private bool Ack(Guid id, string nurse = "N007") =>
        _system.ApplySetting(new ControlCommand("ALM-01", AlarmSystem.Acknowledge, "", id.ToString(), nurse, _clock.Now));

    [TestMethod]
    public void Alarm_BackToNormalBeforeAck_IsResolvedNotAcknowledged()
    {
        Hr(135);
        var id = _alarms.Single().AlarmId;
        Hr(80);

        var last = _alarms.Last();
        Assert.AreEqual((id, AlarmState.ResolvedNotAcknowledged, "AlertManager"), (last.AlarmId, last.State, last.Source));
        Assert.AreEqual("Heart rate 80 bpm, back to normal", last.Reason);
        Assert.AreEqual(AlarmState.ResolvedNotAcknowledged, _system.StateOf(id), "still open in the AlarmSystem");
        Assert.AreEqual(0, _manager.CurrentAlarms.Count, "a new crossing can raise a new alarm");
    }

    [TestMethod]
    public void ResolvedAlarm_Acknowledged_ClearsWithNurseId()
    {
        Hr(135);
        var id = _alarms.Single().AlarmId;
        Hr(80);
        _clock.Now = T.AddSeconds(30);

        Assert.IsTrue(Ack(id));

        var cleared = _alarms.Last();
        Assert.AreEqual((id, AlarmState.Cleared, "N007", T.AddSeconds(30)), (cleared.AlarmId, cleared.State, cleared.NurseId, cleared.Timestamp));
        Assert.IsNull(_system.StateOf(id), "no longer open");
        Assert.IsFalse(Ack(id), "a second acknowledge is rejected");
    }

    [TestMethod]
    public void ResolvedAlarm_CannotBeSilencedOrEscalated()
    {
        Hr(135);
        var id = _alarms.Single().AlarmId;
        Hr(80);
        foreach (var action in new[] { AlarmSystem.Silence, AlarmSystem.Escalate })
            Assert.IsFalse(_system.ApplySetting(new ControlCommand("ALM-01", action, "", id.ToString(), "N007", _clock.Now)), action);
        Assert.AreEqual(AlarmState.ResolvedNotAcknowledged, _system.StateOf(id));
    }

    [TestMethod]
    public void Alarm_AckedThenBackToNormal_ClearsAsBefore()
    {
        Hr(135);
        var id = _alarms.Single().AlarmId;
        Assert.IsTrue(Ack(id));
        Hr(80);

        var last = _alarms.Last();
        Assert.AreEqual((id, AlarmState.Cleared, "N007"), (last.AlarmId, last.State, last.NurseId));
        Assert.IsFalse(_alarms.Any(a => a.State == AlarmState.ResolvedNotAcknowledged));
        Assert.IsNull(_system.StateOf(id));
    }

    [TestMethod]
    public void Warning_StillAutoClears()
    {
        Hr(115);
        var id = _alarms.Single().AlarmId;
        Hr(80);

        Assert.AreEqual((id, AlarmState.Cleared), (_alarms.Last().AlarmId, _alarms.Last().State));
        Assert.IsNull(_system.StateOf(id));
    }

    [TestMethod]
    public void SilencedAlarm_BackToNormal_LatchesAndDoesNotComeBackAsActive()
    {
        Hr(135);
        var id = _alarms.Single().AlarmId;
        _system.ApplySetting(new ControlCommand("ALM-01", AlarmSystem.Silence, "", id.ToString(), "N007", _clock.Now));
        Hr(80);
        _clock.Now = T + AlarmSystem.SilenceDuration + TimeSpan.FromSeconds(1);
        _system.ReadNext();

        Assert.AreEqual(AlarmState.ResolvedNotAcknowledged, _alarms.Last().State);
        Assert.AreEqual(AlarmState.ResolvedNotAcknowledged, _system.StateOf(id));
    }

    [TestMethod]
    public void Pages_KeepTheResolvedAlarm_WithOnlyAcknowledge_BelowActiveAlarms()
    {
        var devices = new IDevice[] { _system };
        using var overview = new OverviewViewModel(_bus, devices, _clock, a => a(), "N001");
        using var page = new AlarmsViewModel(_bus, devices, _clock, a => a(), "N001") { StateFilter = "Open" };

        Hr(135);
        Hr(80); // resolved, not acknowledged
        var row = page.Rows.Single();
        Assert.AreEqual(("Resolved", "not acknowledged"), (row.StateName, row.StateCaption));
        Assert.AreEqual((false, false, true), (row.ShowSilence, row.ShowEscalate, row.ShowAcknowledge));
        Assert.AreEqual("ALARM · Resolved – not acknowledged", overview.BannerAlarm?.StateText);
        Assert.IsFalse(overview.CanSilence || overview.CanEscalate);

        _clock.Now = T.AddSeconds(5);
        _bus.Publish(new DeviceReading("SPO2-01", "SpO2", "P003", _clock.Now, 80, "%")); // a new, active alarm
        Assert.AreEqual(2, page.Rows.Count, "Open includes the resolved alarm");
        Assert.IsFalse(overview.BannerAlarm!.IsResolved, "active alarm shown before the resolved one");

        page.AcknowledgeCommand.Execute(page.Rows.Single(r => r.IsResolved));
        Assert.AreEqual(1, page.Rows.Count, "acknowledged resolved alarm leaves the Open filter");
        page.StateFilter = "All";
        var cleared = page.Rows.Single(r => r.IsCleared);
        Assert.AreEqual(("Cleared", "N001"), (cleared.StateName, cleared.NurseText));
    }

    private void Temp(double celsius) => _bus.Publish(new DeviceReading("TEMP-01", "Thermometer", "P003", _clock.Now, celsius, "°C"));

    [TestMethod]
    public void RepeatBreach_WhileResolved_ReactivatesTheSameAlarm()
    {
        Temp(34.5);
        var first = _alarms.Single();
        Temp(36.8); // resolved, not acknowledged
        _clock.Now = T.AddSeconds(14);
        Temp(34.4); // same condition again

        Assert.AreEqual(3, _alarms.Count);
        var again = _alarms.Last();
        Assert.AreEqual((first.AlarmId, AlarmState.Active, "below 35", T.AddSeconds(14)), (again.AlarmId, again.State, again.Limit, again.Timestamp));
        Assert.AreEqual("Temperature 34.4 °C, below 35", again.Reason);
        Assert.AreEqual(AlarmState.Active, _system.StateOf(first.AlarmId), "AlarmSystem follows the re-activation");
        Assert.AreEqual(first.AlarmId, _manager.CurrentAlarms.Single().AlarmId);
    }

    [TestMethod]
    public void RepeatBreach_OtherCondition_IsANewAlarm()
    {
        Temp(34.5);
        var low = _alarms.Single().AlarmId;
        Temp(36.8);
        Temp(39.5); // above 39: a different condition
        Assert.AreNotEqual(low, _alarms.Last().AlarmId);
        Assert.AreEqual(AlarmState.ResolvedNotAcknowledged, _system.StateOf(low), "the low alarm stays latched");
    }

    [TestMethod]
    public void RepeatBreaches_AreOneRow_WithAnOccurrenceCount()
    {
        using var page = new AlarmsViewModel(_bus, new IDevice[] { _system }, _clock, a => a(), "N001");
        Temp(34.5);
        var raised = page.Rows.Single().RaisedText;
        for (var i = 1; i <= 3; i++)
        {
            Temp(36.8);
            _clock.Now = T.AddSeconds(10 * i);
            Temp(34.5);
        }

        var row = page.Rows.Single();
        Assert.AreEqual((4, AlarmState.Active, raised), (row.Occurrences, row.State, row.RaisedText), "raised time unchanged");
        Assert.AreEqual("Temperature 34.5 °C, below 35 ×4", row.ReasonText);
        Temp(36.8);
        Assert.AreEqual(4, page.Rows.Single().Occurrences, "resolving does not count");
    }

    [TestMethod]
    public void AfterAcknowledge_ANewBreach_IsANewAlarm()
    {
        Temp(34.5);
        var first = _alarms.Single().AlarmId;
        Temp(36.8);
        Assert.IsTrue(Ack(first)); // resolved → cleared
        Temp(34.5);

        var newest = _alarms.Last();
        Assert.AreNotEqual(first, newest.AlarmId);
        Assert.AreEqual(AlarmState.Active, newest.State);
        Assert.IsNull(_system.StateOf(first));
    }

    [TestMethod]
    public void AckedWhileActive_ThenRepeat_IsANewAlarm()
    {
        Temp(34.5);
        var first = _alarms.Single().AlarmId;
        Assert.IsTrue(Ack(first));
        Temp(36.8); // acknowledged → cleared
        Temp(34.5);
        Assert.AreNotEqual(first, _alarms.Last().AlarmId);
    }

    [TestMethod]
    public void AcknowledgeAllResolved_AcksEachResolvedAlarm_WithTheNurseId()
    {
        using var page = new AlarmsViewModel(_bus, new IDevice[] { _system }, _clock, a => a(), "N001");
        var commands = new List<ControlCommand>();
        _bus.Subscribe<ControlCommand>(commands.Add);
        Assert.IsFalse(page.AcknowledgeAllResolvedCommand.CanExecute(null), "nothing resolved yet");

        Temp(34.5); Temp(36.8); // resolved
        Hr(135); Hr(80);        // resolved
        _bus.Publish(new DeviceReading("SPO2-01", "SpO2", "P003", _clock.Now, 80, "%")); // still active: left alone
        Assert.IsTrue(page.HasResolved);
        Assert.IsTrue(page.AcknowledgeAllResolvedCommand.CanExecute(null));

        page.AcknowledgeAllResolvedCommand.Execute(null);

        Assert.AreEqual(2, commands.Count);
        Assert.IsTrue(commands.All(c => c is { DeviceId: "ALM-01", Setting: AlarmSystem.Acknowledge, OldValue: "ResolvedNotAcknowledged", NurseId: "N001" }));
        Assert.IsTrue(page.Rows.Where(r => r.DeviceId != "SPO2-01").All(r => r.IsCleared && r.NurseText == "N001"));
        Assert.AreEqual(AlarmState.Active, page.Rows.Single(r => r.DeviceId == "SPO2-01").State);
        Assert.IsFalse(page.HasResolved);
        Assert.IsFalse(page.AcknowledgeAllResolvedCommand.CanExecute(null), "disabled again");
    }

    [TestMethod]
    public void VitalTile_GoesNormalOnResolve_AndAckingTheOldAlarmKeepsANewOne()
    {
        var row = new VitalRowViewModel(new AlarmSystem("HR-01", "P003", new MessageBus()));
        var old = new AlarmMessage(Guid.NewGuid(), "HR-01", "P003", 135, "above 130", AlarmSeverity.Alarm, AlarmState.Active, null, T, "r");
        row.ApplyAlarm(old);
        row.ApplyAlarm(old with { State = AlarmState.ResolvedNotAcknowledged });
        Assert.AreEqual(DeviceStatus.Normal, row.Status);

        row.ApplyAlarm(old with { AlarmId = Guid.NewGuid(), Severity = AlarmSeverity.Warning });
        row.ApplyAlarm(old with { State = AlarmState.Cleared, NurseId = "N001" });
        Assert.AreEqual(DeviceStatus.Warning, row.Status, "clearing the latched alarm does not hide the new warning");
    }
}
