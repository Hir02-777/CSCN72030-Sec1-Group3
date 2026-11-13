using Microsoft.Data.Sqlite;
using NeuroGuard.Core.Messaging;
using NeuroGuard.Data;

namespace NeuroGuard.Tests;

[TestClass]
public class DatabaseLoggerTests
{
    private static readonly DateTime T = new(2026, 1, 1, 8, 0, 0, DateTimeKind.Utc);
    private readonly MessageBus _bus = new();
    private string _dbPath = null!;

    [TestInitialize]
    public void Init() => _dbPath = Path.Combine(Path.GetTempPath(), $"neuroguard-test-{Guid.NewGuid():N}.db");

    [TestCleanup]
    public void Cleanup()
    {
        foreach (var suffix in new[] { "", "-wal", "-shm" }) File.Delete(_dbPath + suffix);
    }

    internal static object? Scalar(string dbPath, string sql)
    {
        using var c = new SqliteConnection($"Data Source={dbPath};Pooling=False");
        c.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        return cmd.ExecuteScalar();
    }

    private long Count(string table) => (long)Scalar(_dbPath, $"SELECT COUNT(*) FROM {table}")!;

    [TestMethod]
    public void CreatesAllTables_AndUsesWal()
    {
        using (new DatabaseLogger(_bus, _dbPath)) { }
        foreach (var t in new[] { "Devices", "Readings", "Alarms", "ControlActions", "ModeChanges" })
            Assert.AreEqual(0L, Count(t), t);
        Assert.AreEqual("wal", Scalar(_dbPath, "PRAGMA journal_mode;"));
    }

    [TestMethod]
    public void DeviceReading_GoesToReadings_AndDevicesOnce()
    {
        using (new DatabaseLogger(_bus, _dbPath))
        {
            _bus.Publish(new DeviceReading("HR-01", "HeartRate", "P003", T, 82, "bpm"));
            _bus.Publish(new DeviceReading("HR-01", "HeartRate", "P003", T, 83, "bpm"));
            _bus.Publish(new DeviceReading("BP-01", "BloodPressure", "P003", T, 186, "mmHg", SecondaryValue: 94));
        }
        Assert.AreEqual(3L, Count("Readings"));
        Assert.AreEqual(2L, Count("Devices"));
        Assert.AreEqual(94.0, Scalar(_dbPath, "SELECT SecondaryValue FROM Readings WHERE DeviceId='BP-01'"));
        Assert.AreEqual(T.ToString("O"), Scalar(_dbPath, "SELECT Timestamp FROM Readings LIMIT 1"));
        Assert.AreEqual("Normal", Scalar(_dbPath, "SELECT Status FROM Readings LIMIT 1"));
    }

    [TestMethod]
    public void EachOtherMessageType_LandsInItsTable()
    {
        var id = Guid.NewGuid();
        using (new DatabaseLogger(_bus, _dbPath))
        {
            _bus.Publish(new AlarmMessage(id, "HR-01", "P003", 135, "above 130", AlarmSeverity.Alarm,
                AlarmState.Active, null, T, "Heart rate 135 bpm, above 130"));
            _bus.Publish(new ControlCommand("HR-01", "Interval", "1", "5", "N001", T));
            _bus.Publish(new ModeChangeMessage("P003", "Standard", "Critical", "N001", T));
        }
        Assert.AreEqual(0L, Count("Readings"));
        Assert.AreEqual(1L, Count("Alarms"));
        Assert.AreEqual(1L, Count("ControlActions"));
        Assert.AreEqual(1L, Count("ModeChanges"));
        Assert.AreEqual(id.ToString(), Scalar(_dbPath, "SELECT AlarmId FROM Alarms"));
        Assert.AreEqual(DBNull.Value, Scalar(_dbPath, "SELECT NurseId FROM Alarms"));
        Assert.AreEqual("Critical", Scalar(_dbPath, "SELECT NewMode FROM ModeChanges"));
    }

    [TestMethod]
    public void TextWithQuotes_IsStoredVerbatim()
    {
        const string nasty = "x'); DROP TABLE Readings; --";
        using (new DatabaseLogger(_bus, _dbPath))
            _bus.Publish(new ControlCommand("HR-01", nasty, "1", "5", "N001", T));
        Assert.AreEqual(nasty, Scalar(_dbPath, "SELECT Setting FROM ControlActions"));
        Assert.AreEqual(0L, Count("Readings"));
    }

    [TestMethod]
    public void Data_PersistsAfterReopening()
    {
        using (new DatabaseLogger(_bus, _dbPath))
            _bus.Publish(new DeviceReading("HR-01", "HeartRate", "P003", T, 82, "bpm"));

        using (new DatabaseLogger(new MessageBus(), _dbPath)) { }

        Assert.AreEqual(1L, Count("Readings"));
    }

    [TestMethod]
    public void Dispose_Unsubscribes()
    {
        new DatabaseLogger(_bus, _dbPath).Dispose();
        _bus.Publish(new DeviceReading("HR-01", "HeartRate", "P003", T, 82, "bpm")); // must not hit a closed connection
        Assert.AreEqual(0L, Count("Readings"));
    }
}
