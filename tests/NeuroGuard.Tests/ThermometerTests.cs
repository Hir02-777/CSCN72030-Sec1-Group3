
using NeuroGuard.Core.Messaging;
using NeuroGuard.Devices;
using NeuroGuard.Monitoring;

namespace NeuroGuard.Tests;

[TestClass]
public class ThermometerTests
{
    [TestMethod]
    public void Thermometer_PublishesCorrectReadings()
    {
        var bus = new MessageBus();
        var readings = new List<DeviceReading>();

        bus.Subscribe<DeviceReading>(readings.Add);

        var sensor = new Thermometer(
            "TEMP-01",
            "P003",
            new[]
            {
                "seconds,temperature",
                "0,36.8",
                "5,38.2",
                "10,40.2"
            },
            bus);

        sensor.ReadNext();
        sensor.ReadNext();
        sensor.ReadNext();

        Assert.AreEqual(3, readings.Count);
        Assert.AreEqual("Thermometer", readings[0].DeviceType);
        Assert.AreEqual("°C", readings[0].Unit);
        Assert.AreEqual(36.8, readings[0].Value);
        Assert.AreEqual(38.2, readings[1].Value);
        Assert.AreEqual(40.2, readings[2].Value);
    }

    [TestMethod]
    public void Thermometer_ClassifiesNormalWarningAndAlarm()
    {
        var bus = new MessageBus();
        var alarms = new List<AlarmMessage>();

        var limits = new Dictionary<string, AlarmLimits>
        {
            ["Thermometer"] = new AlarmLimits(
                "Temperature", "°C",
                WarnLow: 36.0,
                WarnHigh: 38.0,
                AlarmLow: 35.0,
                AlarmHigh: 39.0)
        };

        using var manager = new AlertManager(bus, limits);

        bus.Subscribe<AlarmMessage>(alarms.Add);

        var sensor = new Thermometer(
            "TEMP-01",
            "P003",
            new[]
            {
                "seconds,temperature",
                "0,36.8",
                "5,38.2",
                "10,40.2"
            },
            bus);

        sensor.ReadNext();
        Assert.AreEqual(0, alarms.Count);

        sensor.ReadNext();
        Assert.AreEqual(AlarmSeverity.Warning, alarms.Last().Severity);

        sensor.ReadNext();
        Assert.AreEqual(AlarmSeverity.Alarm, alarms.Last().Severity);
    }

    [TestMethod]
    public void Thermometer_RejectsMalformedReadings()
    {
        var bus = new MessageBus();
        var readings = new List<DeviceReading>();

        bus.Subscribe<DeviceReading>(readings.Add);

        var sensor = new Thermometer(
            "TEMP-01",
            "P003",
            new[]
            {
                "seconds,temperature",
                "0,invalid",
                "5,37.0"
            },
            bus);

        Assert.IsFalse(sensor.ReadNext());
        Assert.IsTrue(sensor.ReadNext());

        Assert.AreEqual(1, readings.Count);
        Assert.AreEqual(37.0, readings[0].Value);
    }
}
