using NeuroGuard.Core.Messaging;

namespace NeuroGuard.Tests;

[TestClass]
public class MessageTypesTests
{
    private static readonly DateTime T = new(2026, 1, 1, 8, 0, 0, DateTimeKind.Utc);

    [TestMethod]
    public void DeviceReading_DefaultsAndSource()
    {
        var r = new DeviceReading("HR-01", "HeartRate", "P003", T, 82, "bpm");
        Assert.AreEqual(DeviceStatus.Normal, r.Status);
        Assert.IsNull(r.SecondaryValue);
        Assert.AreEqual("HR-01", r.Source);
        Assert.AreEqual(T, r.Timestamp);
    }

    [TestMethod]
    public void DeviceReading_DisplayValue_SingleAndPair()
    {
        Assert.AreEqual("82", new DeviceReading("HR-01", "HeartRate", "P003", T, 82, "bpm").DisplayValue);
        Assert.AreEqual("97.5", new DeviceReading("OX-01", "SpO2", "P003", T, 97.5, "%").DisplayValue);
        Assert.AreEqual("186/94",
            new DeviceReading("BP-01", "BloodPressure", "P003", T, 186, "mmHg", SecondaryValue: 94).DisplayValue);
    }

    [TestMethod]
    public void ControlCommand_SourceIsNurse()
    {
        var c = new ControlCommand("HR-01", "Interval", "1", "5", "N001", T);
        Assert.AreEqual("N001", c.Source);
    }

    [TestMethod]
    public void AlarmMessage_DefaultSourceIsAlertManager_AndCanBeOverridden()
    {
        var a = new AlarmMessage(Guid.NewGuid(), "HR-01", "P003", 135, "above 130", AlarmSeverity.Alarm,
            AlarmState.Active, null, T, "Heart rate 135 bpm, above 130");
        Assert.AreEqual("AlertManager", a.Source);

        var ack = a with { State = AlarmState.Acknowledged, NurseId = "N001", Source = "MainDashboard" };
        Assert.AreEqual("MainDashboard", ack.Source);
        Assert.AreEqual(a.AlarmId, ack.AlarmId);
    }

    [TestMethod]
    public void ModeChangeMessage_SourceIsNurse()
    {
        var m = new ModeChangeMessage("P003", "Standard", "Critical", "N001", T);
        Assert.AreEqual("N001", m.Source);
    }

    [TestMethod]
    public void Records_HaveValueEquality()
    {
        Assert.AreEqual(new DeviceReading("HR-01", "HeartRate", "P003", T, 82, "bpm"),
            new DeviceReading("HR-01", "HeartRate", "P003", T, 82, "bpm"));
    }
}
