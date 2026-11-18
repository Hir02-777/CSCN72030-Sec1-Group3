using NeuroGuard.Core.Messaging;
using NeuroGuard.Devices;

namespace NeuroGuard.Tests;

[TestClass]
public class SmartBedTests
{
    private static readonly DateTime T = new(2026, 11, 18, 9, 0, 0);

    private readonly MessageBus _bus = new();
    private readonly List<DeviceReading> _readings = new();
    private readonly List<AlarmMessage> _alarms = new();
    private SmartBed _bed = null!;

    [TestInitialize]
    public void Init()
    {
        _bus.Subscribe<DeviceReading>(_readings.Add);
        _bus.Subscribe<AlarmMessage>(_alarms.Add);
        _bed = new SmartBed("BED-01", "P003", new[] { "seconds,head_angle_degrees", "0,30" }, _bus, new FixedClock(T));
    }

    [TestCleanup]
    public void Cleanup() => _bed.Dispose();

    private static ControlCommand Angle(string value, string setting = SmartBed.HeadAngleSetting) =>
        new("BED-01", setting, "30", value, "N001", T);

    [TestMethod]
    public void ReportsCsvAngle_UntilANurseSetsOne()
    {
        Assert.AreEqual(("Smart Bed", "SmartBed", "°"), (_bed.Name, _bed.DeviceType, _bed.Unit));
        _bed.ReadNext();
        Assert.AreEqual(30, _readings.Single().Value);
        Assert.AreEqual("30", _bed.GetSettings()[SmartBed.HeadAngleSetting]);
    }

    [DataTestMethod]
    [DataRow("0", 0.0)]
    [DataRow("15", 15.0)]
    [DataRow("22.5", 22.5)]
    [DataRow("45", 45.0)]
    public void ValidAngle_IsApplied_AndPublishedBackAsAReading(string value, double expected)
    {
        Assert.IsTrue(_bed.ApplySetting(Angle(value)));

        var reading = _readings.Single();
        Assert.AreEqual(("BED-01", "SmartBed", "P003"), (reading.DeviceId, reading.DeviceType, reading.PatientId));
        Assert.AreEqual(expected, reading.Value);
        Assert.AreEqual(T, reading.Timestamp);
        Assert.AreEqual(expected, _bed.HeadAngle);
        Assert.AreEqual(0, _alarms.Count);

        _bed.ReadNext();
        Assert.AreEqual(expected, _readings.Last().Value, "later readings keep the set angle");
    }

    [DataTestMethod]
    [DataRow("-1")]
    [DataRow("45.1")]
    [DataRow("90")]
    [DataRow("NaN")]
    [DataRow("flat")]
    [DataRow("")]
    public void InvalidAngle_IsRejected_AndPublishedAsCommandRejected(string value)
    {
        _bed.ReadNext();
        _readings.Clear();
        Assert.IsFalse(_bed.ApplySetting(Angle(value)));

        Assert.AreEqual(0, _readings.Count, "no reading for a rejected command");
        Assert.AreEqual("30", _bed.GetSettings()[SmartBed.HeadAngleSetting], "angle unchanged");
        var rejected = _alarms.Single();
        Assert.AreEqual($"command rejected: HeadAngleDegrees must be 0–45° (got \"{value}\")", rejected.Reason);
        Assert.AreEqual(("BED-01", "P003", "N001"), (rejected.DeviceId, rejected.PatientId, rejected.NurseId));
        Assert.AreEqual(AlarmSeverity.Warning, rejected.Severity);
        Assert.AreEqual(AlarmState.Active, rejected.State);
        Assert.AreEqual("HeadAngleDegrees", rejected.Limit);
    }

    [TestMethod]
    public void UnknownSetting_IsRejected()
    {
        Assert.IsFalse(_bed.ApplySetting(Angle("10", setting: "FootAngle")));
        Assert.AreEqual("command rejected: unknown setting \"FootAngle\"", _alarms.Single().Reason);
    }

    [TestMethod]
    public void CommandOnTheBus_MovesTheBed()
    {
        _bus.Publish(Angle("40"));
        Assert.AreEqual(40, _bed.HeadAngle);
        Assert.AreEqual(40, _readings.Single().Value);
    }

    [TestMethod]
    public void RejectedCommandOnTheBus_KeepsTheOldAngle()
    {
        _bus.Publish(Angle("60"));
        _bed.ReadNext();
        Assert.AreEqual(30, _bed.HeadAngle);
        Assert.AreEqual(30, _readings.Single().Value);
        StringAssert.StartsWith(_alarms.Single().Reason, "command rejected:");
    }

    [TestMethod]
    public void ShippedCsv_ParsesCleanly()
    {
        var warnings = new List<string>();
        using var bed = new SmartBed("BED-02", "P003", Path.Combine(AppContext.BaseDirectory, "data", "smart_bed.csv"), _bus,
            onWarning: warnings.Add);
        for (var i = 0; i < 60; i++) Assert.IsTrue(bed.ReadNext());
        Assert.AreEqual(0, warnings.Count);
    }

    [TestMethod]
    public void Factory_CreatesTheSmartBed()
    {
        var devices = new DeviceFactory(_bus).CreateAll(Path.Combine(AppContext.BaseDirectory, "data", "devices.json"));
        Assert.IsInstanceOfType<SmartBed>(devices.Single(d => d.Id == "BED-01"));
        foreach (var d in devices) (d as IDisposable)?.Dispose();
    }
}
