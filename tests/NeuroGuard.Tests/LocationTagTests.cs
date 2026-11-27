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

    [TestMethod]
    public void PublishesLocationNameAndElapsedMinutes_WhileLocationsChange()
    {
        var tag = new LocationTag("LOC-01", "P003", new[]
        {
            "seconds,location,elapsed_minutes", "0,Room 3,0", "1,CT scan,55.5", "2,Room 3,61"
        }, _bus, _clock);
        Assert.IsTrue(tag.ReadNext());
        _clock.Now = _clock.Now.AddSeconds(1);
        Assert.IsTrue(tag.ReadNext());
        Assert.AreEqual(("LOC-01", "P003", "LocationTag", "min"),
            (_readings[1].DeviceId, _readings[1].PatientId, _readings[1].DeviceType, _readings[1].Unit));
        Assert.AreEqual(_clock.Now, _readings[1].Timestamp);
        Assert.AreEqual(55.5, _readings[1].Value);
        Assert.IsNull(_readings[1].SecondaryValue);
        Assert.IsTrue(tag.ReadNext());
        CollectionAssert.AreEqual(new[] { "Room 3", "CT scan", "Room 3" }, _readings.Select(r => r.TextValue).ToArray());
        CollectionAssert.AreEqual(new[] { 0.0, 55.5, 61.0 }, _readings.Select(r => r.Value).ToArray());
    }

    [DataTestMethod]
    [DataRow("0,,55")]
    [DataRow("0, ,55")]
    [DataRow("0,CT scan,-1")]
    [DataRow("0,CT scan,NaN")]
    [DataRow("0,CT scan,Infinity")]
    [DataRow("0,CT scan,minutes")]
    [DataRow("0,CT scan")]
    [DataRow("0,CT scan,55,extra")]
    public void InvalidRow_IsSkippedWithoutPublishingStaleLocation(string row)
    {
        var warnings = new List<string>();
        var tag = new LocationTag("LOC-01", "P003",
            new[] { "seconds,location,elapsed_minutes", row, "1,Room 3,56" }, _bus, onWarning: warnings.Add);
        Assert.IsFalse(tag.ReadNext());
        Assert.AreEqual(0, _readings.Count);
        Assert.AreEqual(1, warnings.Count);
        Assert.IsTrue(tag.ReadNext());
        Assert.AreEqual("Room 3", _readings.Single().TextValue);
    }

    [TestMethod]
    public void ShippedCsv_CoversTimerBoundary_AndRestartsScenarioAtEof()
    {
        var warnings = new List<string>();
        var tag = new LocationTag("LOC-01", "P003",
            Path.Combine(AppContext.BaseDirectory, "data", "location.csv"), _bus, onWarning: warnings.Add);
        for (int i = 0; i < 9; i++) Assert.IsTrue(tag.ReadNext());
        Assert.AreEqual(0, warnings.Count);
        Assert.IsTrue(_readings.Any(r => r.Value == 59));
        Assert.IsTrue(_readings.Any(r => r.Value == 60));
        Assert.IsTrue(_readings.Any(r => r.Value > 60));
        Assert.AreEqual(_readings[0].Value, _readings[8].Value);
        Assert.AreEqual(_readings[0].TextValue, _readings[8].TextValue);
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
