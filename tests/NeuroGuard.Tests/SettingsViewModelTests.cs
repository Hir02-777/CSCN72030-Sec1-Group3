using NeuroGuard.App.ViewModels;
using NeuroGuard.Core.Devices;
using NeuroGuard.Core.Messaging;
using NeuroGuard.Data;
using NeuroGuard.Devices;
using NeuroGuard.Monitoring;

namespace NeuroGuard.Tests;

[TestClass]
public class SettingsViewModelTests
{
    private static readonly string ShippedConfig = Path.Combine(AppContext.BaseDirectory, "data", "devices.json");
    private static readonly DateTime T = new(2026, 12, 9, 9, 0, 0);
    private readonly MessageBus _bus = new();
    private string _dbPath = null!;

    [TestInitialize]
    public void Init() => _dbPath = Path.Combine(Path.GetTempPath(), $"neuroguard-settings-{Guid.NewGuid():N}.db");

    [TestCleanup]
    public void Cleanup()
    {
        foreach (var suffix in new[] { "", "-wal", "-shm" }) File.Delete(_dbPath + suffix);
    }

    [TestMethod]
    public void Devices_ListEveryConfigEntry_WithTheirStatus()
    {
        var configs = DeviceFactory.ReadConfig(ShippedConfig);
        var devices = new DeviceFactory(_bus, new FixedClock(T)).CreateAll(ShippedConfig);
        try
        {
            using var page = new SettingsViewModel(_bus, configs, devices, "N001", a => a(), null, "1.2.3");
            CollectionAssert.AreEqual(configs.Select(c => (c.Id, c.Type)).ToArray(),
                page.DevicesTable.Select(d => (d.Id, d.Type)).ToArray());
            Assert.IsTrue(page.DevicesTable.All(d => d.IsStopped), "nothing started yet");
            Assert.AreEqual("13 stopped", page.DevicesSummary);

            devices.Single(d => d.Id == "HR-01").Start(TimeSpan.FromHours(1));
            page.Refresh();
            Assert.AreEqual("Running", page.DevicesTable.Single(d => d.Id == "HR-01").Status);
            Assert.AreEqual("1 running · 12 stopped", page.DevicesSummary);
        }
        finally { foreach (var d in devices) { d.Stop(); (d as IDisposable)?.Dispose(); } }
    }

    [TestMethod]
    public void PatientNurseAndMode_FollowTheBus_WithTheOverviewsLimits()
    {
        using var page = new SettingsViewModel(_bus, Array.Empty<DeviceConfig>(), Array.Empty<IDevice>(), "N001", a => a(), null, "1.2.3");
        Assert.AreEqual(("Bed 3", "Patient P-003", "Nurse N001"), (page.BedText, page.PatientText, page.NurseText));
        Assert.AreEqual(MonitoringModes.Default.Name, page.Mode);

        _bus.Publish(new ModeChangeMessage("P003", "Critical", "Stable", "N001", T));
        Assert.AreEqual("Stable", page.Mode);
        CollectionAssert.AreEqual(LimitRowViewModel.ForDraftLimits().ToArray(), page.ModeLimits.ToArray());
    }

    [TestMethod]
    public void MonitoringMode_ShowsTheModesHeartRateLimitsAndReadInterval_SharedRowsStay()
    {
        using var page = new SettingsViewModel(_bus, Array.Empty<DeviceConfig>(), Array.Empty<IDevice>(), "N001", a => a(), null, "1.2.3");
        var changed = new List<string?>();
        page.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        Assert.AreEqual(LimitRowViewModel.From(MonitoringModes.Default.Limits["HeartRate"]), page.HeartRateLimit);
        Assert.AreEqual("Sensors read every 1 s", page.ReadIntervalText);

        foreach (var mode in MonitoringModes.All.Reverse())
        {
            _bus.Publish(new ModeChangeMessage("P003", page.Mode, mode.Name, "N001", T));
            Assert.AreEqual(mode.Name, page.Mode);
            Assert.AreEqual(LimitRowViewModel.From(mode.Limits["HeartRate"]), page.HeartRateLimit, mode.Name);
            Assert.AreEqual($"Sensors read every {mode.ReadInterval.TotalSeconds:0} s", page.ReadIntervalText);
            CollectionAssert.AreEqual(LimitRowViewModel.ForDraftLimits().ToArray(), page.ModeLimits.ToArray(), "four shared rows");
        }
        Assert.AreNotEqual(LimitRowViewModel.From(MonitoringModes.Acute.Limits["HeartRate"]),
            LimitRowViewModel.From(MonitoringModes.Stable.Limits["HeartRate"]), "modes really differ");
        CollectionAssert.IsSubsetOf(new[] { "Mode", "HeartRateLimit", "ReadIntervalText" }, changed, "the view is told");

        _bus.Publish(new ModeChangeMessage("P999", "Critical", "Stable", "N001", T));
        _bus.Publish(new ModeChangeMessage("P003", "Critical", "Unknown", "N001", T));
        Assert.AreEqual(MonitoringModes.Critical.Name, page.Mode, "other patients and unknown modes are ignored");
    }

    [TestMethod]
    public void System_ShowsDatabasePathRowCountsAndVersion_RefreshedOnDemand()
    {
        using var logger = new DatabaseLogger(_bus, _dbPath);
        var history = new DatabaseHistory(_dbPath);
        using var page = new SettingsViewModel(_bus, Array.Empty<DeviceConfig>(), Array.Empty<IDevice>(), "N001", a => a(), history, "1.2.3");
        Assert.AreEqual(Path.GetFullPath(_dbPath), page.DatabasePath);
        Assert.AreEqual("1.2.3", page.AppVersion);
        CollectionAssert.AreEqual(DatabaseHistory.Tables.ToArray(), page.TableCounts.Select(t => t.Table).ToArray());
        Assert.IsTrue(page.TableCounts.All(t => t.CountText == "0"));

        _bus.Publish(new ModeChangeMessage("P003", "Critical", "Acute", "N001", T));
        page.Refresh();
        Assert.AreEqual("1", page.TableCounts.Single(t => t.Table == "ModeChanges").CountText);
    }

    [TestMethod]
    public void WithoutADatabase_SystemSaysSo()
    {
        using var page = new SettingsViewModel(_bus, Array.Empty<DeviceConfig>(), Array.Empty<IDevice>(), "N001", a => a(), null, "1.2.3");
        Assert.AreEqual("No database", page.DatabasePath);
        Assert.AreEqual(0, page.TableCounts.Count);
    }
}
