using NeuroGuard.App.ViewModels;
using NeuroGuard.Core.Devices;
using NeuroGuard.Core.Messaging;
using NeuroGuard.Devices;

namespace NeuroGuard.Tests;

[TestClass]
public class PumpLightControlTests
{
    private static readonly DateTime Now = new(2026, 11, 19, 15, 0, 0, DateTimeKind.Utc);
    private readonly MessageBus _bus = new();
    private readonly FixedClock _clock = new(Now);
    private readonly List<DeviceReading> _readings = new();
    private readonly List<AlarmMessage> _alarms = new();
    private InfusionPump _pump = null!;
    private RoomLight _light = null!;

    [TestInitialize]
    public void Init()
    {
        _bus.Subscribe<DeviceReading>(_readings.Add);
        _bus.Subscribe<AlarmMessage>(_alarms.Add);
        _pump = new InfusionPump("IV-01", "P003", new[]
        {
            "seconds,rate_ml_per_hour,remaining_percent,blocked", "0,50,75,0", "1,20,50,0",
            "2,0,8,1", "3,0,0,0", "4,30,100,0",
        }, _bus, _clock);
        _light = new RoomLight("LIGHT-01", "P003",
            new[] { "seconds,brightness_percent", "0,60", "1,30" }, _bus, _clock);
    }

    [TestCleanup]
    public void Cleanup()
    {
        _pump.Dispose();
        _light.Dispose();
    }

    private static ControlCommand Command(bool pump, string value) =>
        new(pump ? "IV-01" : "LIGHT-01", pump ? InfusionPump.RateSetting : RoomLight.BrightnessSetting,
            "0", value, "N001", Now);

    [DataTestMethod]
    [DataRow(true, "0", 0.0)]
    [DataRow(true, "75.125", 75.125)]
    [DataRow(true, "250", 250.0)]
    [DataRow(false, "0", 0.0)]
    [DataRow(false, "42.125", 42.125)]
    [DataRow(false, "100", 100.0)]
    public void ValidCommand_ReturnsTrue_PublishesAndSurvivesCsvReplay(bool pump, string value, double expected)
    {
        ControllableSensor device = pump ? _pump : _light;
        device.ReadNext();
        _readings.Clear();

        Assert.IsTrue(device.ApplySetting(Command(pump, value)));
        var reading = _readings.Single();
        Assert.AreEqual(expected, reading.Value);
        Assert.AreEqual((device.Id, "P003", device.DeviceType, device.Unit, Now),
            (reading.DeviceId, reading.PatientId, reading.DeviceType, reading.Unit, reading.Timestamp));
        Assert.AreEqual(value, device.GetSettings()[Command(pump, value).Setting]);
        Assert.AreEqual(0, _alarms.Count);

        Assert.IsTrue(device.ReadNext());
        Assert.AreEqual(expected, _readings.Last().Value, "next CSV row must not undo the accepted setting");
        if (pump)
        {
            Assert.AreEqual(50.0, _readings.Last().SecondaryValue, "remaining volume still follows the CSV");
            Assert.AreEqual(expected == 0 ? "Stopped" : "Running", _readings.Last().TextValue);
        }
    }

    [DataTestMethod]
    [DataRow(true, "-0.1")]
    [DataRow(true, "250.1")]
    [DataRow(true, "NaN")]
    [DataRow(true, "Infinity")]
    [DataRow(true, "-Infinity")]
    [DataRow(true, "fast")]
    [DataRow(true, "")]
    [DataRow(false, "-0.1")]
    [DataRow(false, "100.1")]
    [DataRow(false, "NaN")]
    [DataRow(false, "Infinity")]
    [DataRow(false, "-Infinity")]
    [DataRow(false, "bright")]
    [DataRow(false, "")]
    public void InvalidCommand_ReturnsFalse_KeepsAcceptedSetting_AndReportsNurse(bool pump, string value)
    {
        ControllableSensor device = pump ? _pump : _light;
        Assert.IsTrue(device.ApplySetting(Command(pump, "40")));
        _readings.Clear();
        Assert.IsFalse(device.ApplySetting(Command(pump, value)));
        Assert.AreEqual("40", device.GetSettings()[Command(pump, value).Setting]);
        Assert.AreEqual(0, _readings.Count, "a rejection must not publish an accepted reading");
        var alarm = _alarms.Single();
        Assert.AreEqual((device.Id, "P003", "N001", Now),
            (alarm.DeviceId, alarm.PatientId, alarm.NurseId, alarm.Timestamp));
        Assert.AreEqual(Command(pump, value).Setting, alarm.Limit);
        Assert.AreEqual(AlarmSeverity.Warning, alarm.Severity);
        Assert.AreEqual(AlarmState.Active, alarm.State);
        StringAssert.StartsWith(alarm.Reason, "command rejected:");
        device.ReadNext();
        Assert.AreEqual(40.0, _readings.Single().Value);
    }

    [TestMethod]
    public void CommandsOnBus_ReachOnlyTheirAddressedDevice_AndDisposeUnsubscribes()
    {
        _bus.Publish(Command(true, "80"));
        Assert.AreEqual(80.0, _pump.RateMlPerHour);
        Assert.AreEqual(0.0, _light.BrightnessPercent);
        _bus.Publish(Command(false, "25"));
        Assert.AreEqual(25.0, _light.BrightnessPercent);
        Assert.AreEqual(80.0, _pump.RateMlPerHour);
        _bus.Publish(Command(true, "10") with { DeviceId = "OTHER" });
        Assert.AreEqual(2, _readings.Count);
        Assert.AreEqual(0, _alarms.Count);

        _pump.Dispose();
        _light.Dispose();
        _bus.Publish(Command(true, "90"));
        _bus.Publish(Command(false, "90"));
        Assert.AreEqual(2, _readings.Count);
        Assert.AreEqual(80.0, _pump.RateMlPerHour);
        Assert.AreEqual(25.0, _light.BrightnessPercent);
    }

    [DataTestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void UnknownSettingAndWrongDirectTarget_AreRejected(bool pump)
    {
        ControllableSensor device = pump ? _pump : _light;
        var command = Command(pump, "50");
        Assert.IsFalse(device.ApplySetting(command with { Setting = "Unknown" }));
        Assert.IsFalse(device.ApplySetting(command with { DeviceId = "OTHER" }));
        Assert.AreEqual("0", device.GetSettings()[command.Setting]);
        Assert.AreEqual(2, _alarms.Count);
        Assert.AreEqual(0, _readings.Count);
    }

    [TestMethod]
    public void PumpCommand_DoesNotClearBlockageOrEmptyVolume_AndResumesAfterRecovery()
    {
        _pump.ReadNext();
        _pump.ReadNext();
        _pump.ReadNext(); // blocked CSV row
        Assert.IsTrue(_pump.ApplySetting(Command(true, "80")));
        Assert.AreEqual(0.0, _readings.Last().Value);
        Assert.AreEqual("Blocked", _readings.Last().TextValue);
        Assert.AreEqual(8.0, _readings.Last().SecondaryValue);
        Assert.AreEqual(80.0, _pump.RateMlPerHour, "requested rate is separate from actual flow");

        _pump.ReadNext(); // empty CSV row
        Assert.AreEqual(0.0, _readings.Last().Value);
        Assert.AreEqual("Stopped", _readings.Last().TextValue);
        _pump.ReadNext(); // recovery
        Assert.AreEqual(80.0, _readings.Last().Value);
        Assert.AreEqual("Running", _readings.Last().TextValue);
        _pump.ReadNext(); // EOF loops but does not reset the command
        Assert.AreEqual(80.0, _readings.Last().Value);
    }

    [TestMethod]
    public void PumpCommandBeforeFirstReading_DoesNotInventRemainingVolume()
    {
        Assert.IsTrue(_pump.ApplySetting(Command(true, "80")));
        Assert.IsNull(_readings.Single().SecondaryValue);
        _pump.ReadNext();
        Assert.AreEqual(75.0, _readings.Last().SecondaryValue);
    }

    [TestMethod]
    public void ControlsPage_UsesRealDevices_ConfirmsPumpAndAppliesLightImmediately()
    {
        _pump.ReadNext();
        _light.ReadNext();
        using var controls = new ControlsViewModel(_bus, new IDevice[] { _pump, _light }, _clock, a => a(), "N001");
        Assert.IsFalse(controls.InfusionRate.IsPlaceholder);
        Assert.IsFalse(controls.RoomLights.IsPlaceholder);
        Assert.IsTrue(controls.OxygenFlow.IsPlaceholder);
        Assert.AreEqual(50.0, controls.InfusionRate.Value);
        Assert.AreEqual(60.0, controls.RoomLights.Value);

        controls.InfusionRate.Value = 75;
        controls.InfusionRate.ApplyCommand.Execute(null);
        Assert.IsTrue(controls.HasPending);
        Assert.AreEqual(50.0, _pump.RateMlPerHour);
        controls.Pending!.CancelCommand.Execute(null);
        Assert.AreEqual(50.0, controls.InfusionRate.Value);
        controls.InfusionRate.Value = 75;
        controls.InfusionRate.ApplyCommand.Execute(null);
        controls.Pending!.ConfirmCommand.Execute(null);
        Assert.AreEqual(75.0, _pump.RateMlPerHour);
        Assert.AreEqual(75.0, controls.InfusionRate.AppliedValue);

        controls.RoomLights.Value = 20;
        controls.RoomLights.ApplyCommand.Execute(null);
        Assert.IsFalse(controls.HasPending);
        Assert.AreEqual(20.0, _light.BrightnessPercent);
        Assert.AreEqual(20.0, controls.RoomLights.AppliedValue);

        // Device validation also protects callers that bypass the slider's limits.
        controls.InfusionRate.Value = 251;
        controls.InfusionRate.ApplyCommand.Execute(null);
        controls.Pending!.ConfirmCommand.Execute(null);
        Assert.AreEqual(75.0, _pump.RateMlPerHour);
        Assert.AreEqual(75.0, controls.InfusionRate.Value);
        Assert.IsTrue(controls.InfusionRate.HasError);
    }

    [TestMethod]
    public void ControlsPage_TracksReadingsWithoutOverwritingEditsOrBlockedPumpSetpoint()
    {
        using var controls = new ControlsViewModel(_bus, new IDevice[] { _pump, _light }, _clock, a => a(), "N001");
        _pump.ReadNext();
        _light.ReadNext();
        Assert.AreEqual(50.0, controls.InfusionRate.Value);
        Assert.AreEqual(60.0, controls.RoomLights.Value);
        controls.RoomLights.Value = 90;
        _light.ReadNext();
        Assert.AreEqual(90.0, controls.RoomLights.Value);
        Assert.AreEqual(30.0, controls.RoomLights.AppliedValue);
        _bus.Publish(Command(true, "80"));
        _pump.ReadNext();
        _pump.ReadNext();
        Assert.AreEqual(80.0, controls.InfusionRate.AppliedValue);
        Assert.AreEqual(0.0, _readings.Last().Value);
    }
}
