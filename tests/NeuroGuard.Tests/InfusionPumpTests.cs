using NeuroGuard.Core.Messaging;
using NeuroGuard.Devices;

namespace NeuroGuard.Tests;

[TestClass]
public class InfusionPumpTests
{
    private readonly MessageBus _bus = new();
    private readonly List<DeviceReading> _readings = new();
    private static readonly DateTime Now = new(2026, 11, 19, 9, 0, 0, DateTimeKind.Utc);

    [TestInitialize]
    public void Init() => _bus.Subscribe<DeviceReading>(_readings.Add);

    private InfusionPump Pump(params string[] rows) => new("IV-01", "P003",
        new[] { "seconds,rate_ml_per_hour,remaining_percent,blocked" }.Concat(rows), _bus, new FixedClock(Now));

    [TestMethod]
    public void PublishesFlowRemainingVolumeAndState_WithDeviceIdentity()
    {
        var pump = Pump("0,50.5,9,0");
        Assert.IsTrue(pump.ReadNext());
        var reading = _readings.Single();
        Assert.AreEqual(("IV-01", "P003", "InfusionPump", "mL/h"),
            (reading.DeviceId, reading.PatientId, reading.DeviceType, reading.Unit));
        Assert.AreEqual(50.5, reading.Value);
        Assert.AreEqual(9.0, reading.SecondaryValue);
        Assert.AreEqual("Running", reading.TextValue);
        Assert.AreEqual(Now, reading.Timestamp);
        Assert.AreEqual(DeviceStatus.Normal, reading.Status, "AlertManager owns alarm classification.");
    }

    [TestMethod]
    public void BlockageIsExplicit_AndIsDifferentFromAStoppedPump()
    {
        var pump = Pump("0,0,8,1", "1,0,8,0", "2,25,8,0");
        for (int i = 0; i < 3; i++) Assert.IsTrue(pump.ReadNext());
        CollectionAssert.AreEqual(new[] { "Blocked", "Stopped", "Running" }, _readings.Select(r => r.TextValue).ToArray());
    }

    [DataTestMethod]
    [DataRow("0,-1,50,0")]
    [DataRow("0,NaN,50,0")]
    [DataRow("0,Infinity,50,0")]
    [DataRow("0,10,-1,0")]
    [DataRow("0,10,101,0")]
    [DataRow("0,10,NaN,0")]
    [DataRow("0,10,50,2")]
    [DataRow("0,10,50,0.5")]
    [DataRow("0,10,50")]
    [DataRow("0,10,50,0,extra")]
    [DataRow("0,abc,50,0")]
    public void InvalidRow_IsSkipped_AndNextValidRowStillPublishes(string row)
    {
        var warnings = new List<string>();
        var pump = new InfusionPump("IV-01", "P003",
            new[] { "seconds,rate_ml_per_hour,remaining_percent,blocked", row, "1,25,100,0" },
            _bus, onWarning: warnings.Add);
        Assert.IsFalse(pump.ReadNext());
        Assert.AreEqual(0, _readings.Count);
        Assert.AreEqual(1, warnings.Count);
        Assert.IsTrue(pump.ReadNext());
        Assert.AreEqual(25.0, _readings.Single().Value);
    }

    [TestMethod]
    public void ShippedCsv_VolumeFallsSteadily_WithOneNewBagAndOneBlockagePerLoop()
    {
        var warnings = new List<string>();
        var path = Path.Combine(AppContext.BaseDirectory, "data", "infusion_pump.csv");
        var rows = File.ReadAllLines(path).Count(l => l.Length > 0 && char.IsDigit(l[0]));
        var pump = new InfusionPump("IV-01", "P003", path, _bus, onWarning: warnings.Add);
        for (var i = 0; i <= rows; i++) Assert.IsTrue(pump.ReadNext()); // one loop and the first row again
        Assert.AreEqual(0, warnings.Count);

        var steps = _readings.Zip(_readings.Skip(1), (a, b) => b.SecondaryValue!.Value - a.SecondaryValue!.Value).ToArray();
        Assert.AreEqual(100.0, steps.Single(d => d > 0), "only a new bag raises the volume, from empty to full");
        Assert.IsTrue(steps.All(d => d is 100 or 0 or -1), "otherwise it falls 1 % at a time, also across the end of the file");
        Assert.AreEqual(1, _readings.Zip(_readings.Skip(1)).Count(p => p.First.TextValue != "Blocked" && p.Second.TextValue == "Blocked"));
    }
}
