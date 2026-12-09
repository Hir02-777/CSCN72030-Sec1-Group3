using NeuroGuard.Core.Messaging;
using NeuroGuard.Data;

namespace NeuroGuard.Tests;

[TestClass]
public class DatabaseHistoryTests
{
    private static readonly DateTime T = new(2026, 1, 1, 8, 0, 0, DateTimeKind.Utc);
    private readonly MessageBus _bus = new();
    private string _dbPath = null!;

    [TestInitialize]
    public void Init() => _dbPath = Path.Combine(Path.GetTempPath(), $"neuroguard-history-{Guid.NewGuid():N}.db");

    [TestCleanup]
    public void Cleanup()
    {
        foreach (var suffix in new[] { "", "-wal", "-shm" }) File.Delete(_dbPath + suffix);
    }

    [TestMethod]
    public void ReadsBackWhatTheLoggerWrote_OldestFirst_WhileTheLoggerIsOpen()
    {
        using var logger = new DatabaseLogger(_bus, _dbPath);
        var raised = new AlarmMessage(Guid.NewGuid(), "HR-01", "P003", 135, "above 130", AlarmSeverity.Alarm, AlarmState.Active,
            null, T, "Heart rate 135 bpm, above 130");
        var acknowledged = raised with { State = AlarmState.Acknowledged, NurseId = "N001", Timestamp = T.AddSeconds(5), Source = "AlarmSystem" };
        var command = new ControlCommand("BED-01", "HeadAngleDegrees", "30", "35", "N001", T.AddSeconds(1));
        var mode = new ModeChangeMessage("P003", "Critical", "Acute", "N001", T.AddSeconds(2));
        foreach (IMessage m in new IMessage[] { raised, command, mode, acknowledged }) _bus.Publish(m);

        var history = new DatabaseHistory(_dbPath);

        CollectionAssert.AreEqual(new[] { raised, acknowledged }, history.Alarms().ToArray());
        CollectionAssert.AreEqual(new[] { command }, history.ControlActions().ToArray());
        CollectionAssert.AreEqual(new[] { mode }, history.ModeChanges().ToArray());
    }

    [TestMethod]
    public void Limit_ReturnsTheNewestRows_StillOldestFirst()
    {
        using var logger = new DatabaseLogger(_bus, _dbPath);
        for (var i = 0; i < 5; i++)
            _bus.Publish(new ControlCommand("BED-01", "HeadAngleDegrees", $"{i}", $"{i + 1}", "N001", T.AddSeconds(i)));

        var rows = new DatabaseHistory(_dbPath).ControlActions(limit: 2);

        CollectionAssert.AreEqual(new[] { "4", "5" }, rows.Select(r => r.NewValue).ToArray());
    }

    [TestMethod]
    public void RowCounts_CountEveryTable()
    {
        using (var logger = new DatabaseLogger(_bus, _dbPath))
        {
            _bus.Publish(new DeviceReading("HR-01", "HeartRate", "P003", T, 82, "bpm"));
            _bus.Publish(new ModeChangeMessage("P003", "Critical", "Stable", "N001", T));
        } // Dispose flushes the buffered reading

        var counts = new DatabaseHistory(_dbPath).RowCounts();

        CollectionAssert.AreEqual(DatabaseHistory.Tables.ToArray(), counts.Keys.ToArray());
        Assert.AreEqual((1L, 1L, 0L, 0L, 1L),
            (counts["Devices"], counts["Readings"], counts["Alarms"], counts["ControlActions"], counts["ModeChanges"]));
    }

    [TestMethod]
    public void MissingFile_ReadsAsEmpty_AndIsNotCreated()
    {
        var history = new DatabaseHistory(_dbPath);

        Assert.AreEqual(0, history.Alarms().Count + history.ControlActions().Count + history.ModeChanges().Count);
        Assert.IsTrue(history.RowCounts().Values.All(c => c == 0));
        Assert.IsFalse(File.Exists(_dbPath), "a read-only query never creates the database");
    }

    [TestMethod]
    public void BadArguments_Throw()
    {
        Assert.ThrowsException<ArgumentException>(() => new DatabaseHistory(" "));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => new DatabaseHistory(_dbPath).Alarms(limit: 0));
    }
}
