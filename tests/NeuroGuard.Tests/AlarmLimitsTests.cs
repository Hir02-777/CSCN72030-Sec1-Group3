using NeuroGuard.Core.Messaging;
using NeuroGuard.Monitoring;

namespace NeuroGuard.Tests;

[TestClass]
public class AlarmLimitsTests
{
    [DataTestMethod]
    [DataRow(39.0, DeviceStatus.Alarm, "below 40")]
    [DataRow(40.0, DeviceStatus.Warning, "below 50")]
    [DataRow(41.0, DeviceStatus.Warning, "below 50")]
    [DataRow(49.0, DeviceStatus.Warning, "below 50")]
    [DataRow(50.0, DeviceStatus.Normal, null)]
    [DataRow(80.0, DeviceStatus.Normal, null)]
    [DataRow(110.0, DeviceStatus.Normal, null)]
    [DataRow(111.0, DeviceStatus.Warning, "above 110")]
    [DataRow(129.0, DeviceStatus.Warning, "above 110")]
    [DataRow(130.0, DeviceStatus.Warning, "above 110")]
    [DataRow(131.0, DeviceStatus.Alarm, "above 130")]
    public void HeartRate_BoundariesAreStrict(double bpm, DeviceStatus expected, string? limit)
    {
        Assert.AreEqual(expected, DraftLimits.HeartRate.Classify(bpm));
        Assert.AreEqual(limit, DraftLimits.HeartRate.CrossedLimit(bpm));
    }

    [DataTestMethod]
    [DataRow(89.0, DeviceStatus.Alarm)]
    [DataRow(95.0, DeviceStatus.Warning)]
    [DataRow(120.0, DeviceStatus.Normal)]
    [DataRow(170.0, DeviceStatus.Warning)]
    [DataRow(181.0, DeviceStatus.Alarm)]
    public void BloodPressure_Systolic(double mmHg, DeviceStatus expected) =>
        Assert.AreEqual(expected, DraftLimits.BloodPressure.Classify(mmHg));

    [DataTestMethod]
    [DataRow(89.0, DeviceStatus.Alarm)]
    [DataRow(90.0, DeviceStatus.Warning)]
    [DataRow(93.0, DeviceStatus.Warning)]
    [DataRow(94.0, DeviceStatus.Normal)]
    [DataRow(100.0, DeviceStatus.Normal)]
    public void SpO2_HasNoUpperLimit(double pct, DeviceStatus expected) =>
        Assert.AreEqual(expected, DraftLimits.SpO2.Classify(pct));

    [TestMethod]
    public void Table_HasEveryDeviceType()
    {
        Assert.AreSame(DraftLimits.HeartRate, DraftLimits.Table["HeartRate"]);
        Assert.AreSame(DraftLimits.BloodPressure, DraftLimits.Table["BloodPressure"]);
        Assert.AreSame(DraftLimits.SpO2, DraftLimits.Table["SpO2"]);
    }
}
