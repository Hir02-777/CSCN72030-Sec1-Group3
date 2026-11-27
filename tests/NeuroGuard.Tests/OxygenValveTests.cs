
using System;
using System.Collections.Generic;
using NeuroGuard.Core.Messaging;
using NeuroGuard.Devices;

namespace NeuroGuard.Tests;

[TestClass]
public class OxygenValveTests
{
    private static readonly DateTime Now =
        new(2026, 11, 20, 12, 0, 0);

    private static void Send(
        IMessageBus bus,
        string value,
        string deviceId = "O2-01")
    {
        bus.Publish(new ControlCommand(
            deviceId,
            "FlowRate",
            "0",
            value,
            "Nurse01",
            Now));
    }

    [TestMethod]
    public void ValidFlow_UpdatesValve()
    {
        var bus = new MessageBus();
        using var valve = new OxygenValve("O2-01", "P003", bus);

        Send(bus, "5");

        Assert.AreEqual(5.0, valve.FlowRate);
    }

    [TestMethod]
    public void BoundaryValues_AreAccepted()
    {
        var bus = new MessageBus();
        using var valve = new OxygenValve("O2-01", "P003", bus);

        Send(bus, "15");
        Assert.AreEqual(15.0, valve.FlowRate);

        Send(bus, "0");
        Assert.AreEqual(0.0, valve.FlowRate);
    }

    [TestMethod]
    public void InvalidFlow_IsRejected()
    {
        var bus = new MessageBus();
        using var valve = new OxygenValve("O2-01", "P003", bus);

        Send(bus, "5");
        Send(bus, "-1");
        Send(bus, "16");
        Send(bus, "invalid");
        Send(bus, "NaN");

        Assert.AreEqual(5.0, valve.FlowRate);
    }

    [TestMethod]
    public void ValidCommand_PublishesDeviceReading()
    {
        var bus = new MessageBus();
        var readings = new List<DeviceReading>();

        using var valve = new OxygenValve("O2-01", "P003", bus);
        using var subscription =
            bus.Subscribe<DeviceReading>(readings.Add);

        Send(bus, "7.5");

        Assert.AreEqual(1, readings.Count);
        Assert.AreEqual("OxygenValve", readings[0].DeviceType);
        Assert.AreEqual("O2-01", readings[0].DeviceId);
        Assert.AreEqual("P003", readings[0].PatientId);
        Assert.AreEqual(7.5, readings[0].Value);
        Assert.AreEqual("L/min", readings[0].Unit);
    }

    [TestMethod]
    public void InvalidCommand_DoesNotPublishReading()
    {
        var bus = new MessageBus();
        var readings = new List<DeviceReading>();

        using var valve = new OxygenValve("O2-01", "P003", bus);
        using var subscription =
            bus.Subscribe<DeviceReading>(readings.Add);

        Send(bus, "20");
        Send(bus, "-5");

        Assert.AreEqual(0, readings.Count);
        Assert.AreEqual(0.0, valve.FlowRate);
    }

    [TestMethod]
    public void OtherDeviceCommand_IsIgnored()
    {
        var bus = new MessageBus();
        using var valve = new OxygenValve("O2-01", "P003", bus);

        Send(bus, "10", "O2-02");

        Assert.AreEqual(0.0, valve.FlowRate);
    }
}
