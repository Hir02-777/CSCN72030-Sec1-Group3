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
    public void ReadingBatch_CommitsOnlyWhenFull_WhileActionsRemainImmediate()
    {
        using var logger = new DatabaseLogger(_bus, _dbPath, readingBatchSize: 2);
        _bus.Publish(new DeviceReading("HR-01", "HeartRate", "P003", T, 82, "bpm"));
        Assert.AreEqual(0L, Count("Readings"), "A partial batch should remain buffered.");

        // Alarms and nurse actions must not wait for a full telemetry batch.
        _bus.Publish(new ControlCommand("IV-01", "RateMlPerHour", "10", "20", "N001", T));
        _bus.Publish(new ModeChangeMessage("P003", "Acute", "Critical", "N001", T));
        _bus.Publish(new AlarmMessage(Guid.NewGuid(), "HR-01", "P003", 135, "above 130",
            AlarmSeverity.Alarm, AlarmState.Active, null, T, "High heart rate"));
        Assert.AreEqual(1L, Count("ControlActions"));
        Assert.AreEqual(1L, Count("ModeChanges"));
        Assert.AreEqual(1L, Count("Alarms"));
        Assert.AreEqual(0L, Count("Readings"));

        _bus.Publish(new DeviceReading("HR-01", "HeartRate", "P003", T.AddSeconds(1), 83, "bpm"));
        Assert.AreEqual(2L, Count("Readings"), "A separate connection must see the committed batch.");
        Assert.AreEqual(1L, Count("Devices"));
    }

    [TestMethod]
    public void Flush_PersistsPartialBatch_WithoutDuplicatingReadings()
    {
        using var logger = new DatabaseLogger(_bus, _dbPath);
        _bus.Publish(new DeviceReading("HR-01", "HeartRate", "P003", T, 82, "bpm"));
        logger.Flush();
        logger.Flush();
        Assert.AreEqual(1L, Count("Readings"));
    }

    [TestMethod]
    public void FullAndPartialBatches_PersistAfterDisposeAndReopen()
    {
        using (new DatabaseLogger(_bus, _dbPath, readingBatchSize: 2))
        {
            for (int i = 0; i < 5; i++)
                _bus.Publish(new DeviceReading("HR-01", "HeartRate", "P003", T.AddSeconds(i), 80 + i, "bpm"));
            Assert.AreEqual(4L, Count("Readings"));
        }

        using var reopened = new DatabaseLogger(new MessageBus(), _dbPath);
        Assert.AreEqual(5L, Count("Readings"), "Shutdown must flush the last incomplete batch.");
        Assert.AreEqual(84.0, Scalar(_dbPath, "SELECT Value FROM Readings ORDER BY Id DESC LIMIT 1"));
    }

    [TestMethod]
    public void FailedBatch_RollsBackAllRows_AndCanBeRetried()
    {
        using var logger = new DatabaseLogger(_bus, _dbPath, readingBatchSize: 2);
        // Fail on the second reading to prove that the first insert also rolls back.
        ExecuteSql("""
            CREATE TRIGGER reject_test_reading BEFORE INSERT ON Readings
            WHEN NEW.Value = 83 BEGIN SELECT RAISE(ABORT, 'test write failure'); END;
            """);
        var errors = new List<Exception>();
        _bus.HandlerFailed += (error, _) => errors.Add(error);
        _bus.Publish(new DeviceReading("HR-01", "HeartRate", "P003", T, 82, "bpm"));
        _bus.Publish(new DeviceReading("HR-01", "HeartRate", "P003", T, 83, "bpm"));
        Assert.AreEqual(1, errors.Count);
        Assert.IsInstanceOfType<SqliteException>(errors[0]);
        Assert.AreEqual(0L, Count("Readings"));
        Assert.AreEqual(0L, Count("Devices"));

        ExecuteSql("DROP TRIGGER reject_test_reading;");
        logger.Flush();
        Assert.AreEqual(2L, Count("Readings"), "The failed batch must remain available for retry.");
        Assert.AreEqual(1L, Count("Devices"));
    }

    [TestMethod]
    public void ConcurrentPublishers_LogEveryReadingOnce()
    {
        using var logger = new DatabaseLogger(_bus, _dbPath, readingBatchSize: 10);
        var errors = new System.Collections.Concurrent.ConcurrentBag<Exception>();
        _bus.HandlerFailed += (error, _) => errors.Add(error);
        Parallel.For(0, 100, i =>
            _bus.Publish(new DeviceReading("HR-01", "HeartRate", "P003", T.AddSeconds(i), i, "bpm")));
        logger.Flush();
        Assert.AreEqual(0, errors.Count);
        Assert.AreEqual(100L, Count("Readings"));
        Assert.AreEqual(100L, Scalar(_dbPath, "SELECT COUNT(DISTINCT Timestamp) FROM Readings"));
    }

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    public void InvalidBatchSize_IsRejected(int batchSize)
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            new DatabaseLogger(_bus, _dbPath, batchSize));
    }

    private void ExecuteSql(string sql)
    {
        using var connection = new SqliteConnection($"Data Source={_dbPath};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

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
