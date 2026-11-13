using NeuroGuard.Core.Devices;
using NeuroGuard.Core.Messaging;
using NeuroGuard.Devices;
using NeuroGuard.Monitoring;

namespace NeuroGuard.Tests;

[TestClass]
public class VitalSignMonitorsTests
{
    private static string Csv(string name) => Path.Combine(AppContext.BaseDirectory, "data", name);

    private readonly MessageBus _bus = new();
    private readonly List<DeviceReading> _published = new();

    [TestInitialize]
    public void Init() => _bus.Subscribe<DeviceReading>(_published.Add);

    [TestMethod]
    public void BloodPressure_ParsesSystolicAndDiastolic()
    {
        var bp = new BloodPressureMonitor("BP-01", "P003", new[] { "seconds,systolic,diastolic", "0,186,94" }, _bus);
        Assert.AreEqual(("Blood Pressure", "BloodPressure", "mmHg"), (bp.Name, bp.DeviceType, bp.Unit));
        Assert.IsTrue(bp.ReadNext());
        var r = _published.Single();
        Assert.AreEqual(186, r.Value);
        Assert.AreEqual(94, r.SecondaryValue);
        Assert.AreEqual("186/94", r.DisplayValue);
    }

    [TestMethod]
    public void BloodPressure_MissingDiastolic_IsSkipped()
    {
        var warnings = new List<string>();
        var bp = new BloodPressureMonitor("BP-01", "P003", new[] { "seconds,systolic,diastolic", "0,186" }, _bus, onWarning: warnings.Add);
        Assert.IsFalse(bp.ReadNext());
        Assert.AreEqual(0, _published.Count);
        Assert.AreEqual(1, warnings.Count);
    }

    [TestMethod]
    public void PulseOximeter_ParsesPercent()
    {
        var ox = new PulseOximeter("OX-01", "P003", new[] { "seconds,spo2", "0,97" }, _bus);
        Assert.AreEqual(("SpO2", "SpO2", "%"), (ox.Name, ox.DeviceType, ox.Unit));
        Assert.IsTrue(ox.ReadNext());
        Assert.AreEqual(97, _published.Single().Value);
        Assert.IsNull(_published.Single().SecondaryValue);
    }

    [TestMethod]
    public void ShippedCsvs_ParseCleanly_AndCoverEveryStatus()
    {
        var warnings = new List<string>();
        IDevice[] devices =
        {
            new BloodPressureMonitor("BP-01", "P003", Csv("blood_pressure.csv"), _bus, onWarning: warnings.Add),
            new PulseOximeter("OX-01", "P003", Csv("spo2.csv"), _bus, onWarning: warnings.Add),
        };

        foreach (var device in devices)
        {
            _published.Clear();
            for (var i = 0; i < 60; i++) Assert.IsTrue(device.ReadNext(), device.Id);

            var limits = DraftLimits.Table[device.DeviceType];
            var statuses = _published.Select(r => limits.Classify(r.Value)).ToHashSet();
            CollectionAssert.AreEquivalent(Enum.GetValues<DeviceStatus>(), statuses.ToArray(), device.Id);
        }
        Assert.AreEqual(0, warnings.Count);
    }
}
