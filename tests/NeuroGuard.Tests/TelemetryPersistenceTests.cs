using Microsoft.Data.Sqlite;
using NeuroGuard.Core.Messaging;
using NeuroGuard.Data;
using NeuroGuard.Devices;

namespace NeuroGuard.Tests;

[TestClass]
public class TelemetryPersistenceTests
{
    private string _path = null!;

    [TestInitialize]
    public void Init() => _path = Path.Combine(Path.GetTempPath(), $"ng-telemetry-{Guid.NewGuid():N}.db");

    [TestCleanup]
    public void Cleanup()
    {
        foreach (var suffix in new[] { "", "-wal", "-shm" }) File.Delete(_path + suffix);
    }

    [TestMethod]
    public void NewDeviceMessages_PreserveTextAndNumbersAfterReopening()
    {
        var bus = new MessageBus();
        using (new DatabaseLogger(bus, _path))
        {
            // An apostrophe in the name also checks that text is passed as a SQL parameter.
            var tag = new LocationTag("LOC-01", "P003",
                new[] { "minutes_since_stroke_alert,location", "61,Patient's room" }, bus, new FixedClock(new DateTime(2026, 11, 19, 9, 0, 0)));
            var pump = new InfusionPump("IV-01", "P003",
                new[] { "seconds,rate_ml_per_hour,remaining_percent,blocked", "0,0,8,1" }, bus);
            Assert.IsTrue(tag.ReadNext());
            Assert.IsTrue(pump.ReadNext());
        }
        using (new DatabaseLogger(new MessageBus(), _path)) { }
        Assert.AreEqual("Patient's room", DatabaseLoggerTests.Scalar(_path, "SELECT TextValue FROM Readings WHERE DeviceId='LOC-01'"));
        Assert.AreEqual(61.0, DatabaseLoggerTests.Scalar(_path, "SELECT Value FROM Readings WHERE DeviceId='LOC-01'"));
        Assert.AreEqual("Blocked", DatabaseLoggerTests.Scalar(_path, "SELECT TextValue FROM Readings WHERE DeviceId='IV-01'"));
        Assert.AreEqual(8.0, DatabaseLoggerTests.Scalar(_path, "SELECT SecondaryValue FROM Readings WHERE DeviceId='IV-01'"));
    }

    [TestMethod]
    public void ExistingDatabase_IsUpgradedWithoutLosingOldReadings()
    {
        using (var connection = new SqliteConnection($"Data Source={_path};Pooling=False"))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = """
                CREATE TABLE Readings (Id INTEGER PRIMARY KEY AUTOINCREMENT, DeviceId TEXT NOT NULL,
                    PatientId TEXT NOT NULL, Timestamp TEXT NOT NULL, Value REAL NOT NULL,
                    SecondaryValue REAL, Unit TEXT NOT NULL, Status TEXT NOT NULL);
                INSERT INTO Readings (DeviceId, PatientId, Timestamp, Value, Unit, Status)
                    VALUES ('HR-01', 'P003', '2026-11-19T09:00:00Z', 82, 'bpm', 'Normal');
                """;
            command.ExecuteNonQuery();
        }
        var bus = new MessageBus();
        using (new DatabaseLogger(bus, _path))
            bus.Publish(new DeviceReading("LOC-01", "LocationTag", "P003", DateTime.UtcNow, 55, "min") { TextValue = "CT scan" });
        // Reopening must not attempt to add the column a second time.
        using (new DatabaseLogger(new MessageBus(), _path)) { }
        Assert.AreEqual(2L, DatabaseLoggerTests.Scalar(_path, "SELECT COUNT(*) FROM Readings"));
        Assert.AreEqual(82.0, DatabaseLoggerTests.Scalar(_path, "SELECT Value FROM Readings WHERE DeviceId='HR-01'"));
        Assert.AreEqual(DBNull.Value, DatabaseLoggerTests.Scalar(_path, "SELECT TextValue FROM Readings WHERE DeviceId='HR-01'"));
        Assert.AreEqual("CT scan", DatabaseLoggerTests.Scalar(_path, "SELECT TextValue FROM Readings WHERE DeviceId='LOC-01'"));
    }
}
