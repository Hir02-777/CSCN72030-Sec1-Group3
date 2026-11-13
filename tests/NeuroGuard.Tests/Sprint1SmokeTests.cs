using NeuroGuard.Core.Messaging;
using NeuroGuard.Data;
using NeuroGuard.Devices;
using NeuroGuard.Monitoring;

namespace NeuroGuard.Tests;

/// <summary>End-to-end slice without the GUI: CSV → HeartRateMonitor → bus → AlertManager + DatabaseLogger.</summary>
[TestClass]
public class Sprint1SmokeTests
{
    [TestMethod]
    public void HeartRateCsv_ProducesAlarm_AndEverythingIsLogged()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"neuroguard-smoke-{Guid.NewGuid():N}.db");
        try
        {
            var bus = new MessageBus();
            var failures = new List<Exception>();
            bus.HandlerFailed += (ex, _) => failures.Add(ex);
            var alarms = new List<AlarmMessage>();
            bus.Subscribe<AlarmMessage>(alarms.Add);

            using (var logger = new DatabaseLogger(bus, dbPath))
            using (var alertManager = new AlertManager(bus))
            {
                var hr = new HeartRateMonitor("HR-01", "P003", HeartRateMonitorTests.CsvPath, bus);

                // Feed the CSV until the first real Alarm (bounded so a bad CSV cannot hang the test).
                for (var i = 0; i < 200 && !alarms.Any(a => a.Severity == AlarmSeverity.Alarm); i++) hr.ReadNext();

                var alarm = alarms.Single(a => a.Severity == AlarmSeverity.Alarm);
                Assert.AreEqual(AlarmState.Active, alarm.State);
                StringAssert.StartsWith(alarm.Reason, "Heart rate 1");
                StringAssert.EndsWith(alarm.Reason, "above 130");

                // The dashboard acknowledges it; AlertManager records the ack.
                bus.Publish(alarm with { State = AlarmState.Acknowledged, NurseId = "N001", Source = "MainDashboard" });
                Assert.AreEqual(AlarmState.Acknowledged, alertManager.CurrentAlarms.Single().State);
            }

            Assert.AreEqual(0, failures.Count, string.Join("; ", failures.Select(f => f.Message)));
            var readings = (long)DatabaseLoggerTests.Scalar(dbPath, "SELECT COUNT(*) FROM Readings")!;
            Assert.IsTrue(readings >= 25, $"expected the readings up to the alarm, got {readings}");
            Assert.AreEqual(1L, DatabaseLoggerTests.Scalar(dbPath, "SELECT COUNT(*) FROM Devices"));
            Assert.AreEqual(1L, DatabaseLoggerTests.Scalar(dbPath, "SELECT COUNT(*) FROM Alarms WHERE Severity='Alarm' AND State='Active'"));
            Assert.AreEqual(1L, DatabaseLoggerTests.Scalar(dbPath, "SELECT COUNT(*) FROM Alarms WHERE State='Acknowledged' AND NurseId='N001'"));
        }
        finally
        {
            foreach (var suffix in new[] { "", "-wal", "-shm" }) File.Delete(dbPath + suffix);
        }
    }
}
