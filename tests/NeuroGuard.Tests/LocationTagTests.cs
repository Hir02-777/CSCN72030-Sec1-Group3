using NeuroGuard.Core.Messaging;
using NeuroGuard.Devices;

namespace NeuroGuard.Tests;

[TestClass]
public class LocationTagTests
{
    private readonly MessageBus _bus = new();
    private readonly List<DeviceReading> _readings = new();
    private readonly FixedClock _clock = new(new DateTime(2026, 11, 19, 9, 0, 0, DateTimeKind.Utc));

    [TestInitialize]
    public void Init() => _bus.Subscribe<DeviceReading>(_readings.Add);

    private const string Header = "minutes_since_stroke_alert,location";

    private LocationTag Tag(params string[] rows) => new("LOC-01", "P003", rows.Prepend(Header), _bus, _clock);

    private DeviceReading ReadAfter(LocationTag tag, double minutes)
    {
        _clock.Now = _clock.Now.AddMinutes(minutes);
        Assert.IsTrue(tag.ReadNext());
        return _readings[^1];
    }

    [TestMethod]
    public void PublishesLocationAndElapsedMinutes_WithDeviceIdentity()
    {
        var reading = ReadAfter(Tag("55,CT scan"), 0);
        Assert.AreEqual(("LOC-01", "P003", "LocationTag", "min"),
            (reading.DeviceId, reading.PatientId, reading.DeviceType, reading.Unit));
        Assert.AreEqual((55.0, "CT scan", _clock.Now), (reading.Value, reading.TextValue, reading.Timestamp));
        Assert.IsNull(reading.SecondaryValue);
    }

    [TestMethod]
    public void ElapsedTimeAndLocation_FollowTheClock_NotTheNumberOfReadings()
    {
        var tag = Tag("55,CT scan", "58,Room 3");
        for (var i = 0; i < 5; i++) Assert.AreEqual((55.0, "CT scan"), (ReadAfter(tag, 0).Value, _readings[^1].TextValue));
        Assert.AreEqual(57.5, ReadAfter(tag, 2.5).Value, 1e-6);
        Assert.AreEqual("CT scan", _readings[^1].TextValue);
        Assert.AreEqual("Room 3", ReadAfter(tag, 0.5).TextValue, "the move happens at minute 58");
        Assert.AreEqual(158, ReadAfter(tag, 100).Value, 1e-6, "the timer never restarts");
        Assert.AreEqual("Room 3", _readings[^1].TextValue, "the patient stays at the last place");
    }

    [TestMethod]
    public void ElapsedTime_NeverGoesBack_WhenTheClockIsCorrected()
    {
        var tag = Tag("55,CT scan");
        ReadAfter(tag, 2);
        Assert.AreEqual(57, ReadAfter(tag, -1).Value, 1e-6, "a lower value would look like a new stroke alert");
    }

    [DataTestMethod]
    [DataRow("55,")]
    [DataRow("55, ")]
    [DataRow("-1,CT scan")]
    [DataRow("NaN,CT scan")]
    [DataRow("Infinity,CT scan")]
    [DataRow("minutes,CT scan")]
    [DataRow("55")]
    [DataRow("55,CT scan,extra")]
    public void InvalidRow_IsReportedOnce_AndSkipped(string row)
    {
        var warnings = new List<string>();
        var tag = new LocationTag("LOC-01", "P003", new[] { Header, row, "56,Room 3" }, _bus, _clock, warnings.Add);
        for (var i = 0; i < 3; i++) Assert.IsTrue(tag.ReadNext());
        Assert.AreEqual(1, warnings.Count);
        StringAssert.Contains(warnings[0], "LOC-01: skipped malformed line 2");
        Assert.IsTrue(_readings.All(r => r.TextValue == "Room 3"));
        Assert.ThrowsException<ArgumentException>(() => Tag(row), "nothing left to show");
    }

    [TestMethod]
    public void ShippedCsv_StartsBeforeTheLimit_AndMovesOnlyEveryFewMinutes()
    {
        var warnings = new List<string>();
        var tag = new LocationTag("LOC-01", "P003",
            Path.Combine(AppContext.BaseDirectory, "data", "location.csv"), _bus, _clock, warnings.Add);
        for (var s = 0; s <= 30 * 60; s++) ReadAfter(tag, s == 0 ? 0 : 1 / 60.0);
        Assert.AreEqual(0, warnings.Count);
        Assert.IsTrue(_readings[0].Value is >= 50 and < 60, "the 60-minute warning can be shown in a demo");
        var moves = _readings.Zip(_readings.Skip(1)).Where(p => p.First.TextValue != p.Second.TextValue).Select(p => p.Second.Value).ToArray();
        Assert.IsTrue(moves.Length >= 2);
        Assert.IsTrue(moves.Zip(moves.Skip(1)).All(p => p.Second - p.First >= 2), string.Join(", ", moves));
    }

    [TestMethod]
    public void FactoryCreatesBothNewDevices_FromShippedConfiguration()
    {
        var devices = new DeviceFactory(_bus, _clock).CreateAll(
            Path.Combine(AppContext.BaseDirectory, "data", "devices.json"));
        try
        {
            Assert.IsInstanceOfType<InfusionPump>(devices.Single(d => d.Id == "IV-01"));
            Assert.IsInstanceOfType<LocationTag>(devices.Single(d => d.Id == "LOC-01"));
            Assert.IsFalse(DeviceFactory.PendingTypes.Contains("InfusionPump"));
            Assert.IsFalse(DeviceFactory.PendingTypes.Contains("LocationTag"));
            Assert.IsTrue(devices.Single(d => d.Id == "IV-01").ReadNext());
            Assert.IsTrue(devices.Single(d => d.Id == "LOC-01").ReadNext());
            Assert.AreEqual(2, _readings.Count);
        }
        finally
        {
            foreach (var device in devices) (device as IDisposable)?.Dispose();
        }
    }
}
