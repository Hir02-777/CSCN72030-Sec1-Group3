using NeuroGuard.App.ViewModels;
using NeuroGuard.Core.Devices;
using NeuroGuard.Core.Messaging;
using NeuroGuard.Data;
using NeuroGuard.Devices;

namespace NeuroGuard.Tests;

[TestClass]
public class LogsViewModelTests
{
    private static readonly DateTime T = new(2026, 12, 9, 9, 0, 0);
    private readonly MessageBus _bus = new();
    private readonly FixedClock _clock = new(T);
    private string _dbPath = null!;

    [TestInitialize]
    public void Init() => _dbPath = Path.Combine(Path.GetTempPath(), $"neuroguard-logs-{Guid.NewGuid():N}.db");

    [TestCleanup]
    public void Cleanup()
    {
        foreach (var suffix in new[] { "", "-wal", "-shm" }) File.Delete(_dbPath + suffix);
    }

    private ControlCommand Bed(string from, string to, int second) =>
        new("BED-01", SmartBed.HeadAngleSetting, from, to, "N001", T.AddSeconds(second));

    [DataTestMethod]
    [DataRow(true, DisplayName = "devices subscribed first (as in the app)")]
    [DataRow(false, DisplayName = "page subscribed first")]
    public void Timeline_ShowsControlsModesAndAlarmActions_NewestFirst_WithRejections(bool devicesFirst)
    {
        SmartBed bed = null!;
        AlarmSystem alarms = null!;
        void CreateDevices()
        {
            bed = new SmartBed("BED-01", "P003", new[] { "s,angle", "0,30" }, _bus, _clock);
            alarms = new AlarmSystem("ALM-01", "P003", _bus, _clock);
        }
        LogsViewModel? page = null;
        if (devicesFirst) CreateDevices();
        page = new LogsViewModel(_bus, devicesFirst ? new IDevice[] { bed, alarms } : Array.Empty<IDevice>(), a => a());
        if (!devicesFirst) CreateDevices();
        using var _ = page;
        using var __ = bed;
        using var ___ = alarms;

        var raised = new AlarmMessage(Guid.NewGuid(), "HR-01", "P003", 135, "above 130", AlarmSeverity.Alarm, AlarmState.Active,
            null, T, "Heart rate 135 bpm, above 130");
        _bus.Publish(raised);
        _bus.Publish(Bed("30", "35", 1));
        _bus.Publish(Bed("35", "60", 2));
        _bus.Publish(new ModeChangeMessage("P003", "Critical", "Acute", "N001", T.AddSeconds(3)));
        _bus.Publish(new ControlCommand("ALM-01", "Acknowledge", "Active", raised.AlarmId.ToString(), "N001", T.AddSeconds(4)));

        CollectionAssert.AreEqual(new[]
        {
            "Acknowledge · Heart rate 135 bpm, above 130",
            "Monitoring mode: Critical → Acute",
            "HeadAngleDegrees: 35 → 60",
            "HeadAngleDegrees: 30 → 35",
        }, page.Rows.Select(r => r.Description).ToArray());
        CollectionAssert.AreEqual(new[] { "Alarm action", "Mode", "Control", "Control" }, page.Rows.Select(r => r.KindText).ToArray());
        CollectionAssert.AreEqual(new[] { "Applied", "Applied", "Rejected", "Applied" }, page.Rows.Select(r => r.ResultText).ToArray());
        StringAssert.StartsWith(page.Rows[2].Rejection, "HeadAngleDegrees must be 0–45°");
        Assert.AreEqual("–", page.Rows[1].DeviceText);
        Assert.AreEqual("9 Dec 09:00:04", page.Rows[0].TimeText);
    }

    [TestMethod]
    public void DefaultView_ShowsEveryNurseAction_ButNoLocationChanges()
    {
        using var page = new LogsViewModel(_bus, Array.Empty<IDevice>(), a => a());
        _bus.Publish(Bed("30", "35", 1));
        _bus.Publish(new ModeChangeMessage("P003", "Critical", "Stable", "N001", T.AddSeconds(2)));
        _bus.Publish(new ControlCommand("ALM-01", "Acknowledge", "Active", Guid.NewGuid().ToString(), "N001", T.AddSeconds(3)));
        _bus.Publish(new LocationChangeMessage("LOC-01", "P003", "CT scan", "Room 3", T.AddSeconds(4)));

        Assert.AreEqual("Nurse actions", page.TypeFilter);
        Assert.AreEqual("Nurse actions", LogsViewModel.TypeFilters[0]);
        CollectionAssert.AreEqual(new[] { "Alarm action", "Mode", "Control" }, page.Rows.Select(r => r.KindText).ToArray());

        page.TypeFilter = "Locations";
        CollectionAssert.AreEqual(new[] { "Location" }, page.Rows.Select(r => r.KindText).ToArray());
        page.TypeFilter = "All";
        Assert.AreEqual(4, page.Rows.Count);
    }

    [TestMethod]
    public void TypeAndDeviceFilters_Combine()
    {
        using var page = new LogsViewModel(_bus, Array.Empty<IDevice>(), a => a());
        _bus.Publish(Bed("30", "35", 1));
        _bus.Publish(new ControlCommand("LIGHT-01", RoomLight.BrightnessSetting, "60", "80", "N001", T.AddSeconds(2)));
        _bus.Publish(new ModeChangeMessage("P003", "Critical", "Stable", "N001", T.AddSeconds(3)));
        CollectionAssert.AreEqual(new[] { LogsViewModel.AllDevices, "BED-01", "LIGHT-01" }, page.DeviceFilters.ToArray());

        page.TypeFilter = "Modes";
        CollectionAssert.AreEqual(new[] { "Mode" }, page.Rows.Select(r => r.KindText).ToArray());

        page.TypeFilter = "Controls";
        page.DeviceFilter = "LIGHT-01";
        CollectionAssert.AreEqual(new[] { "BrightnessPercent: 60 → 80" }, page.Rows.Select(r => r.Description).ToArray());

        page.TypeFilter = "All";
        Assert.AreEqual(1, page.Rows.Count, "a device filter hides mode changes");

        page.TypeFilter = "Alarm actions";
        Assert.IsTrue(page.HasNoRows);
        Assert.AreEqual("0 entries", page.CountText);
    }

    [TestMethod]
    public void History_IsReplayedFromTheDatabase_IncludingRejections()
    {
        using (var logger = new DatabaseLogger(_bus, _dbPath))
        using (var bed = new SmartBed("BED-01", "P003", new[] { "s,angle", "0,30" }, _bus, _clock))
        {
            _bus.Publish(Bed("30", "35", 1));
            _bus.Publish(Bed("35", "99", 2)); // rejected by the bed; the rejection warning lands in Alarms
            _bus.Publish(new ModeChangeMessage("P003", "Critical", "Acute", "N001", T.AddSeconds(3)));
        }

        using var page = new LogsViewModel(new MessageBus(), Array.Empty<IDevice>(), a => a(), new DatabaseHistory(_dbPath));

        CollectionAssert.AreEqual(new[] { "Mode", "Control", "Control" }, page.Rows.Select(r => r.KindText).ToArray());
        CollectionAssert.AreEqual(new[] { "Applied", "Rejected", "Applied" }, page.Rows.Select(r => r.ResultText).ToArray());
        CollectionAssert.Contains(page.DeviceFilters.ToArray(), "BED-01");
    }
}
