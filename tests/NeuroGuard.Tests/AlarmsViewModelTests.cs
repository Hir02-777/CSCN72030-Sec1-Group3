using NeuroGuard.App.ViewModels;
using NeuroGuard.Core.Devices;
using NeuroGuard.Core.Messaging;
using NeuroGuard.Data;
using NeuroGuard.Devices;

namespace NeuroGuard.Tests;

[TestClass]
public class AlarmsViewModelTests
{
    private static readonly DateTime T = new(2026, 12, 9, 9, 0, 0);
    private readonly MessageBus _bus = new();
    private readonly FixedClock _clock = new(T);
    private readonly List<ControlCommand> _commands = new();
    private AlarmSystem _alarmSystem = null!;
    private string _dbPath = null!;

    [TestInitialize]
    public void Init()
    {
        _dbPath = Path.Combine(Path.GetTempPath(), $"neuroguard-alarms-{Guid.NewGuid():N}.db");
        _alarmSystem = new AlarmSystem("ALM-01", "P003", _bus, _clock);
        _bus.Subscribe<ControlCommand>(_commands.Add);
    }

    [TestCleanup]
    public void Cleanup()
    {
        _alarmSystem.Dispose();
        foreach (var suffix in new[] { "", "-wal", "-shm" }) File.Delete(_dbPath + suffix);
    }

    private AlarmsViewModel Page(DatabaseHistory? history = null) =>
        new(_bus, new IDevice[] { _alarmSystem }, _clock, a => a(), "N001", history);

    private AlarmMessage Raise(string reason, AlarmSeverity severity, int secondsAfterT, string device = "HR-01")
    {
        var alarm = new AlarmMessage(Guid.NewGuid(), device, "P003", 0, "limit", severity, AlarmState.Active, null,
            T.AddSeconds(secondsAfterT), reason);
        _bus.Publish(alarm);
        return alarm;
    }

    [TestMethod]
    public void Rows_AreNewestFirst_AndFollowTheBus()
    {
        using var page = Page();
        var older = Raise("older", AlarmSeverity.Warning, 1);
        Raise("newer", AlarmSeverity.Alarm, 5);

        CollectionAssert.AreEqual(new[] { "newer", "older" }, page.Rows.Select(r => r.Reason).ToArray());
        Assert.AreEqual("2 alarms", page.CountText);

        _bus.Publish(older with { State = AlarmState.Cleared, Timestamp = T.AddSeconds(9) });
        Assert.AreEqual("Cleared", page.Rows[1].StateName);
        Assert.AreEqual("9 Dec 09:00:09", page.Rows[1].ClearedText);
    }

    [TestMethod]
    public void SeverityAndStateFilters_Combine()
    {
        using var page = Page();
        var warning = Raise("warning", AlarmSeverity.Warning, 1);
        Raise("alarm", AlarmSeverity.Alarm, 2);
        _bus.Publish(warning with { State = AlarmState.Cleared });

        page.SeverityFilter = "Warning";
        CollectionAssert.AreEqual(new[] { "warning" }, page.Rows.Select(r => r.Reason).ToArray());

        page.StateFilter = "Open";
        Assert.IsTrue(page.HasNoRows, "the only warning is cleared");

        page.SeverityFilter = "Alarm";
        CollectionAssert.AreEqual(new[] { "alarm" }, page.Rows.Select(r => r.Reason).ToArray());

        page.SeverityFilter = "All";
        page.StateFilter = "All";
        Assert.AreEqual(2, page.Rows.Count);
    }

    [TestMethod]
    public void RowActions_SendTheBannersCommands_AndTheAlarmSystemAppliesThem()
    {
        using var page = Page();
        Raise("heart rate", AlarmSeverity.Alarm, 1);
        var row = page.Rows.Single();
        var expected = row.ActionCommand("ALM-01", "Silence", "N001", T); // what the Overview banner sends

        page.SilenceCommand.Execute(row);
        Assert.AreEqual(expected, _commands.Single());
        Assert.AreEqual("Silenced", row.StateName);
        Assert.AreEqual("N001", row.NurseText);
        Assert.IsFalse(row.ShowSilence, "a silenced alarm cannot be silenced again");

        page.EscalateCommand.Execute(row);
        Assert.AreEqual("Escalated", row.StateName);

        page.AcknowledgeCommand.Execute(row);
        Assert.AreEqual("Acknowledged", row.StateName);
        Assert.IsFalse(row.ShowAcknowledge || row.ShowSilence);
        Assert.IsTrue(row.HasActions, "an acknowledged alarm can still be escalated");
        CollectionAssert.AreEqual(new[] { "Silence", "Escalate", "Acknowledge" }, _commands.Select(c => c.Setting).ToArray());
    }

    [TestMethod]
    public void History_IsMergedWithThisSession_AndOldOpenAlarmsOfferNoActions()
    {
        AlarmMessage stale, done;
        using (var logger = new DatabaseLogger(new MessageBus(), _dbPath))
        {
            stale = new AlarmMessage(Guid.NewGuid(), "BP-01", "P003", 190, "above 180", AlarmSeverity.Alarm, AlarmState.Active,
                null, T.AddDays(-1), "Systolic BP 190 mmHg, above 180");
            done = stale with { AlarmId = Guid.NewGuid(), Severity = AlarmSeverity.Warning, Timestamp = T.AddDays(-1).AddMinutes(1), Reason = "done" };
            foreach (var m in new[] { stale, done, done with { State = AlarmState.Cleared, Timestamp = T.AddDays(-1).AddMinutes(2) } })
                logger.Log(m);
        }

        using var page = Page(new DatabaseHistory(_dbPath));
        Raise("this session", AlarmSeverity.Alarm, 1);

        CollectionAssert.AreEqual(new[] { "this session", "done", stale.Reason }, page.Rows.Select(r => r.Reason).ToArray());
        var old = page.Rows.Single(r => r.AlarmId == stale.AlarmId);
        Assert.AreEqual(("Active", true), (old.StateName, old.FromEarlierSession));
        Assert.IsFalse(old.HasActions);

        page.AcknowledgeCommand.Execute(old);
        Assert.AreEqual(0, _commands.Count, "no command for an alarm the AlarmSystem no longer tracks");

        page.StateFilter = "Open";
        CollectionAssert.AreEqual(new[] { "this session" }, page.Rows.Select(r => r.Reason).ToArray());
    }
}
