
using NeuroGuard.Core.Messaging;
using NeuroGuard.Monitoring;

namespace NeuroGuard.Tests;

[TestClass]
public class Sprint2ScenarioRulesTests
{
    private static readonly DateTime Now = new(2026, 11, 20, 12, 0, 0);

    private static (MessageBus Bus, AlertManager Manager, Sprint2ScenarioRules Rules, List<AlarmMessage> Alarms) Setup()
    {
        var bus = new MessageBus();
        var manager = new AlertManager(bus);
        var rules = new Sprint2ScenarioRules(manager, bus);
        rules.SetMode(new Dictionary<string, AlarmLimits>
        {
            ["BloodPressure"] = DraftLimits.BloodPressure,
            ["SpO2"] = DraftLimits.SpO2,
            ["IVLevel"] = new("IV level", "%", 25, null, 10, null),
            ["LocationMinutes"] = new("Location time", "min", null, 55, null, 60)
        });
        var alarms = new List<AlarmMessage>();
        bus.Subscribe<AlarmMessage>(alarms.Add);
        return (bus, manager, rules, alarms);
    }

    [TestMethod]
    public void BloodPressureSpike_TriggersAlarm()
    {
        var x = Setup(); using var manager = x.Manager;
        x.Rules.Report("BP-01", "BloodPressure", "P003", 181, "mmHg", Now);
        Assert.AreEqual(AlarmSeverity.Alarm, x.Alarms.Single().Severity);
    }

    [TestMethod]
    public void LowSpO2_TriggersAlarm()
    {
        var x = Setup(); using var manager = x.Manager;
        x.Rules.Report("OX-01", "SpO2", "P003", 89, "%", Now);
        Assert.AreEqual(AlarmSeverity.Alarm, x.Alarms.Single().Severity);
    }

    [TestMethod]
    public void FallAndBedExit_TriggerIndependentAlarms()
    {
        var x = Setup(); using var manager = x.Manager;
        x.Rules.ReportFall("P003", true, Now);
        x.Rules.ReportBedExit("P003", true, Now);
        Assert.AreEqual(2, x.Alarms.Count(a => a.State == AlarmState.Active));
    }

    [TestMethod]
    public void LowIVAndBlockedIV_TriggerIndependentAlarms()
    {
        var x = Setup(); using var manager = x.Manager;
        x.Rules.ReportIVLevel("P003", 9, Now);
        x.Rules.ReportIVBlocked("P003", true, Now);
        Assert.AreEqual(2, x.Alarms.Count(a => a.State == AlarmState.Active));
    }

    [TestMethod]
    public void LocationNearLimit_WarnsAndThenAlarms()
    {
        var x = Setup(); using var manager = x.Manager;
        x.Rules.ReportLocationMinutes("P003", 56, Now);
        x.Rules.ReportLocationMinutes("P003", 61, Now);
        CollectionAssert.AreEqual(
            new[] { AlarmState.Active, AlarmState.Cleared, AlarmState.Active },
            x.Alarms.Select(a => a.State).ToArray());
        Assert.AreEqual(AlarmSeverity.Warning, x.Alarms[0].Severity);
        Assert.AreEqual(AlarmSeverity.Alarm, x.Alarms[2].Severity);
    }

    [TestMethod]
    public void RepeatedCondition_IsNotDuplicated_AndCanClear()
    {
        var x = Setup(); using var manager = x.Manager;
        x.Rules.ReportFall("P003", true, Now);
        x.Rules.ReportFall("P003", true, Now);
        Assert.AreEqual(1, x.Alarms.Count);
        x.Rules.ReportFall("P003", false, Now);
        Assert.AreEqual(AlarmState.ResolvedNotAcknowledged, x.Alarms.Last().State, "unacknowledged fall alarm stays latched");
        Assert.AreEqual(x.Alarms[0].AlarmId, x.Alarms[1].AlarmId);
    }

    [TestMethod]
    public void ModeChange_UsesNewLimits()
    {
        var x = Setup(); using var manager = x.Manager;
        x.Rules.SetMode(new Dictionary<string, AlarmLimits>
        {
            ["SpO2"] = new("SpO2", "%", 97, null, 95, null)
        });
        x.Rules.Report("OX-01", "SpO2", "P003", 94, "%", Now);
        Assert.AreEqual(AlarmSeverity.Alarm, x.Alarms.Single().Severity);
    }
}
