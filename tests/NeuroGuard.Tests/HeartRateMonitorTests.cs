using NeuroGuard.Core.Messaging;
using NeuroGuard.Devices;

namespace NeuroGuard.Tests;

[TestClass]
public class HeartRateMonitorTests
{
    internal static readonly string CsvPath = Path.Combine(AppContext.BaseDirectory, "data", "heart_rate.csv");

    private readonly MessageBus _bus = new();
    private readonly List<DeviceReading> _published = new();

    [TestInitialize]
    public void Init() => _bus.Subscribe<DeviceReading>(_published.Add);

    [TestMethod]
    public void Metadata_IsHeartRateInBpm()
    {
        var hr = new HeartRateMonitor("HR-01", "P003", new[] { "seconds,bpm", "0,80" }, _bus);
        Assert.AreEqual("Heart Rate", hr.Name);
        Assert.AreEqual("HeartRate", hr.DeviceType);
        Assert.AreEqual("bpm", hr.Unit);
        Assert.IsFalse(hr.IsRunning);
    }

    [TestMethod]
    public void ReadNext_PublishesBpmReading()
    {
        var hr = new HeartRateMonitor("HR-01", "P003", new[] { "seconds,bpm", "0,82" }, _bus, new FixedClock(DateTime.MinValue));
        Assert.IsTrue(hr.ReadNext());
        Assert.AreEqual(1, _published.Count);
        Assert.AreEqual(new DeviceReading("HR-01", "HeartRate", "P003", DateTime.MinValue, 82, "bpm"), _published[0]);
    }

    [TestMethod]
    public void ShippedCsv_HasOneMalformedLine_AndReachesBothAlarmZones()
    {
        var warnings = new List<string>();
        var hr = new HeartRateMonitor("HR-01", "P003", CsvPath, _bus, onWarning: warnings.Add);

        var lines = File.ReadAllLines(CsvPath).Count(l => l.Length > 0 && char.IsDigit(l[0]));
        for (var i = 0; i < lines; i++) hr.ReadNext();

        Assert.AreEqual(1, warnings.Count);
        Assert.IsTrue(_published.Count >= 59, $"expected ~60 readings, got {_published.Count}");
        Assert.IsTrue(_published.Any(r => r.Value > 130), "needs a high alarm segment");
        Assert.IsTrue(_published.Any(r => r.Value < 40), "needs a low alarm segment");
    }
}
