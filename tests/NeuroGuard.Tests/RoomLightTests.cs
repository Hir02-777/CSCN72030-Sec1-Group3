using NeuroGuard.Core.Messaging;
using NeuroGuard.Devices;

namespace NeuroGuard.Tests;

[TestClass]
public class RoomLightTests
{
    [DataTestMethod]
    [DataRow("0,-1")]
    [DataRow("0,101")]
    [DataRow("0,NaN")]
    [DataRow("0,Infinity")]
    [DataRow("0,bright")]
    [DataRow("0")]
    [DataRow("0,50,extra")]
    public void MalformedCsv_IsSkipped_ThenValidRowPublishes(string row)
    {
        var bus = new MessageBus();
        var readings = new List<DeviceReading>();
        var warnings = new List<string>();
        bus.Subscribe<DeviceReading>(readings.Add);
        using var light = new RoomLight("LIGHT-01", "P003",
            new[] { "seconds,brightness_percent", row, "1,60" }, bus, onWarning: warnings.Add);
        Assert.IsFalse(light.ReadNext());
        Assert.AreEqual(0, readings.Count);
        Assert.AreEqual(1, warnings.Count);
        Assert.IsTrue(light.ReadNext());
        Assert.AreEqual(60.0, readings.Single().Value);
        Assert.AreEqual("60", light.GetSettings()[RoomLight.BrightnessSetting]);
    }

    [TestMethod]
    public void FactoryCreatesRoomLight_AndShippedCsvLoopsCleanly()
    {
        var bus = new MessageBus();
        var readings = new List<DeviceReading>();
        var warnings = new List<string>();
        bus.Subscribe<DeviceReading>(readings.Add);
        var devices = new DeviceFactory(bus, onWarning: warnings.Add).CreateAll(
            Path.Combine(AppContext.BaseDirectory, "data", "devices.json"));
        try
        {
            var light = devices.Single(d => d.Id == "LIGHT-01");
            Assert.IsInstanceOfType<RoomLight>(light);
            Assert.IsFalse(DeviceFactory.PendingTypes.Contains("RoomLight"));
            Assert.IsFalse(warnings.Any(w => w.Contains("LIGHT-01")));
            warnings.Clear();
            for (int i = 0; i < 12; i++) Assert.IsTrue(light.ReadNext());
            Assert.AreEqual(0, warnings.Count);
            Assert.AreEqual(("Room Light", "RoomLight", "%", "P003"),
                (light.Name, light.DeviceType, light.Unit, light.PatientId));
            Assert.IsTrue(readings.Any(r => r.Value == 0));
            Assert.IsTrue(readings.Any(r => r.Value == 100));
            CollectionAssert.AreEqual(readings.Take(6).Select(r => r.Value).ToArray(),
                readings.Skip(6).Select(r => r.Value).ToArray());
        }
        finally
        {
            foreach (var device in devices) (device as IDisposable)?.Dispose();
        }
    }
}
