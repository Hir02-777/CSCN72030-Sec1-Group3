
using NeuroGuard.Core.Devices;
using NeuroGuard.Core.Messaging;
using NeuroGuard.Core.Time;
using NeuroGuard.Devices;
using NeuroGuard.Data;
using NeuroGuard.Monitoring;
using NeuroGuard.App.ViewModels;

namespace NeuroGuard.Tests;

[TestClass]
public class Sprint2IntegrationTests
{
    private string _dbPath = null!;

    [TestInitialize]
    public void Init()
    {
        _dbPath = Path.Combine(
            Path.GetTempPath(),
            $"neuroguard-integration-{Guid.NewGuid():N}.db");
    }

    [TestCleanup]
    public void Cleanup()
    {
        foreach (var suffix in new[] { "", "-wal", "-shm" })
        {
            File.Delete(_dbPath + suffix);
        }
    }

    
    [TestMethod]
    public void DeviceReading_ReachesSQLite()
    {
        var bus = new MessageBus();

        using (var logger = new DatabaseLogger(bus, _dbPath))
        {
            var device = new BloodPressureMonitor(
                "BP-01",
                "P003",
                new[]
                {
                    "seconds,systolic,diastolic",
                    "0,120,80",
                    "5,165,90",
                    "10,190,100"
                },
                bus);

            Assert.IsTrue(device.ReadNext());
            Assert.IsTrue(device.ReadNext());
            Assert.IsTrue(device.ReadNext());
        }

        Assert.AreEqual(3L, DatabaseLoggerTests.Scalar(
            _dbPath, "SELECT COUNT(*) FROM Readings"));

        Assert.AreEqual(1L, DatabaseLoggerTests.Scalar(
            _dbPath, "SELECT COUNT(*) FROM Devices"));

        Assert.AreEqual(190.0, DatabaseLoggerTests.Scalar(
            _dbPath, "SELECT MAX(Value) FROM Readings"));

        Assert.AreEqual("mmHg", DatabaseLoggerTests.Scalar(
            _dbPath, "SELECT Unit FROM Devices"));

        Assert.AreEqual(100.0, DatabaseLoggerTests.Scalar(
            _dbPath,
            "SELECT SecondaryValue FROM Readings WHERE Value=190"));
    }

    
    [TestMethod]
    public void DeviceReading_UpdatesDashboard()
    {
        var bus = new MessageBus();

        var device = new BloodPressureMonitor(
            "BP-01",
            "P003",
            new[]
            {
                "seconds,systolic,diastolic",
                "0,120,80",
                "5,165,90",
                "10,190,100"
            },
            bus);

        using var dashboard = new OverviewViewModel(
            bus,
            new IDevice[] { device },
            SystemClock.Instance,
            action => action(),
            "N001");

        Assert.IsNotNull(dashboard.BloodPressure);

        device.ReadNext();
        device.ReadNext();
        device.ReadNext();

        Assert.AreEqual(3, dashboard.SystolicTrend.Count);

        Assert.AreEqual(120.0, dashboard.SystolicTrend[0]);
        Assert.AreEqual(165.0, dashboard.SystolicTrend[1]);
        Assert.AreEqual(190.0, dashboard.SystolicTrend[2]);
    }

   
    [TestMethod]
    public void DeviceAlarm_ReachesDashboardAndDatabase()
    {
        var bus = new MessageBus();

        using (var logger = new DatabaseLogger(bus, _dbPath))
        using (var manager = new AlertManager(bus))
        {

            using var alarmSystem = new AlarmSystem(
                "ALM-01", "P003", bus);

            var device = new BloodPressureMonitor(
                "BP-01",
                "P003",
                new[]
                {
                    "seconds,systolic,diastolic",
                    "0,120,80",
                    "5,190,100",
                    "10,195,105",
                    "15,120,80"
                },
                bus);

            using var dashboard = new OverviewViewModel(
                bus,
                new IDevice[] { device, alarmSystem },
                SystemClock.Instance,
                action => action(),
                "N001");

            
            device.ReadNext();

            Assert.AreEqual(0, manager.CurrentAlarms.Count);
            Assert.IsFalse(dashboard.HasBanner);

           
            device.ReadNext();

            Assert.AreEqual(1, manager.CurrentAlarms.Count);
            Assert.IsTrue(dashboard.HasBanner);
            Assert.AreEqual(
                AlarmSeverity.Alarm,
                manager.CurrentAlarms[0].Severity);

            
            device.ReadNext();

            Assert.AreEqual(1, manager.CurrentAlarms.Count);
            Assert.AreEqual(1, dashboard.Alarms.Count);

            
            dashboard.AcknowledgeCommand.Execute(null);

            Assert.AreEqual(
                AlarmState.Acknowledged,
                manager.CurrentAlarms[0].State);

            Assert.AreEqual(
                "N001",
                manager.CurrentAlarms[0].NurseId);

            Assert.IsFalse(dashboard.HasBanner);

            
            device.ReadNext();

            Assert.AreEqual(0, manager.CurrentAlarms.Count);
            Assert.IsFalse(dashboard.HasBanner);
        }

        Assert.AreEqual(4L, DatabaseLoggerTests.Scalar(
            _dbPath, "SELECT COUNT(*) FROM Readings"));

        Assert.AreEqual(1L, DatabaseLoggerTests.Scalar(
            _dbPath,
            "SELECT COUNT(*) FROM Alarms WHERE State='Active'"));

        Assert.AreEqual(1L, DatabaseLoggerTests.Scalar(
            _dbPath,
            "SELECT COUNT(*) FROM Alarms WHERE State='Acknowledged'"));

        Assert.AreEqual(1L, DatabaseLoggerTests.Scalar(
            _dbPath,
            "SELECT COUNT(*) FROM Alarms WHERE State='Cleared'"));
    }
}
