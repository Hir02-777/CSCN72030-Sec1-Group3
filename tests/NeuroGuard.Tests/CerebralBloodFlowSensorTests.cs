using NeuroGuard.Core.Messaging;
using NeuroGuard.Devices;
using NeuroGuard.Monitoring;

namespace NeuroGuard.Tests;

[TestClass]
public class CerebralBloodFlowSensorTests
{
    private readonly MessageBus _bus = new();
    private readonly List<DeviceReading> _readings = new();
    private readonly List<AlarmMessage> _alarms = new();

    [TestInitialize]
    public void Init()
    {
        _bus.Subscribe<DeviceReading>(_readings.Add);
        _bus.Subscribe<AlarmMessage>(_alarms.Add);
    }

    [TestMethod]
    public void ParsesIndex_WithTwoDecimals()
    {
        var cbf = new CerebralBloodFlowSensor("CBF-01", "P003", new[] { "seconds,cbf_index", "0,0.82" }, _bus);
        Assert.AreEqual(("Brain Blood Flow", "CerebralBloodFlow", "index"), (cbf.Name, cbf.DeviceType, cbf.Unit));
        Assert.IsTrue(cbf.ReadNext());
        Assert.AreEqual(0.82, _readings.Single().Value);
        Assert.AreEqual("0.82", _readings.Single().DisplayValue);
    }

    [TestMethod]
    public void NonNumericLine_IsSkippedWithWarning()
    {
        var warnings = new List<string>();
        var cbf = new CerebralBloodFlowSensor("CBF-01", "P003", new[] { "seconds,cbf_index", "0,low" }, _bus, onWarning: warnings.Add);
        Assert.IsFalse(cbf.ReadNext());
        Assert.AreEqual(0, _readings.Count);
        Assert.AreEqual(1, warnings.Count);
    }

    [DataTestMethod]
    [DataRow(0.69, DeviceStatus.Alarm, "below 0.7")]
    [DataRow(0.70, DeviceStatus.Warning, "below 0.85")]
    [DataRow(0.84, DeviceStatus.Warning, "below 0.85")]
    [DataRow(0.85, DeviceStatus.Normal, null)]
    [DataRow(1.20, DeviceStatus.Normal, null)]
    public void DraftLimits_BoundariesAreStrict(double index, DeviceStatus expected, string? limit)
    {
        Assert.AreEqual(expected, DraftLimits.CerebralBloodFlow.Classify(index));
        Assert.AreEqual(limit, DraftLimits.CerebralBloodFlow.CrossedLimit(index));
        Assert.AreSame(DraftLimits.CerebralBloodFlow, DraftLimits.Table["CerebralBloodFlow"]);
    }

    [TestMethod]
    public void AlertManager_RaisesWarningWithReadableReason()
    {
        using var manager = new AlertManager(_bus);
        var cbf = new CerebralBloodFlowSensor("CBF-01", "P003", new[] { "seconds,cbf_index", "0,0.82" }, _bus);
        cbf.ReadNext();
        var alarm = _alarms.Single();
        Assert.AreEqual(AlarmSeverity.Warning, alarm.Severity);
        Assert.AreEqual("Brain blood flow 0.82 index, below 0.85", alarm.Reason);
    }

    [TestMethod]
    public void ShippedCsv_ParsesCleanly_AndCoversEveryStatus()
    {
        var warnings = new List<string>();
        var cbf = new CerebralBloodFlowSensor("CBF-01", "P003",
            Path.Combine(AppContext.BaseDirectory, "data", "cerebral_blood_flow.csv"), _bus, onWarning: warnings.Add);
        for (var i = 0; i < 60; i++) Assert.IsTrue(cbf.ReadNext());

        var statuses = _readings.Select(r => DraftLimits.CerebralBloodFlow.Classify(r.Value)).ToHashSet();
        CollectionAssert.AreEquivalent(Enum.GetValues<DeviceStatus>(), statuses.ToArray());
        Assert.AreEqual(0, warnings.Count);
    }
}
