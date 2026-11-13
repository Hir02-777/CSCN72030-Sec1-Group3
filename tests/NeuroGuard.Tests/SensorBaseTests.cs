using NeuroGuard.Core.Messaging;
using NeuroGuard.Devices;

namespace NeuroGuard.Tests;

[TestClass]
public class SensorBaseTests
{
    private sealed class FakeSensor(IEnumerable<string> lines, IMessageBus bus, Action<string>? onWarning = null)
        : SensorBase("FAKE-01", "P003", lines, bus, new FixedClock(Now), onWarning)
    {
        public override string Name => "Fake";
        public override string DeviceType => "Fake";
        public override string Unit => "u";
        protected override (double, double?) Parse(string[] f) => (Field(f, 1), null);
    }

    private static readonly DateTime Now = new(2026, 1, 1, 8, 0, 0);
    private readonly MessageBus _bus = new();
    private readonly List<DeviceReading> _published = new();

    [TestInitialize]
    public void Init() => _bus.Subscribe<DeviceReading>(_published.Add);

    [TestMethod]
    public void ReadNext_SkipsHeaderCommentsAndBlanks_AndPublishesOneReading()
    {
        var sensor = new FakeSensor(new[] { "# comment", "", "seconds,value", "0,10", "1,11" }, _bus);

        Assert.IsTrue(sensor.ReadNext());

        Assert.AreEqual(1, _published.Count);
        var r = _published[0];
        Assert.AreEqual(10, r.Value);
        Assert.AreEqual("FAKE-01", r.DeviceId);
        Assert.AreEqual("P003", r.PatientId);
        Assert.AreEqual("u", r.Unit);
        Assert.AreEqual(Now, r.Timestamp);
        Assert.AreEqual(DeviceStatus.Normal, r.Status);
    }

    [TestMethod]
    public void ReadNext_LoopsBackToFirstDataLineAtEof()
    {
        var sensor = new FakeSensor(new[] { "seconds,value", "0,10", "1,11" }, _bus);
        for (var i = 0; i < 5; i++) sensor.ReadNext();
        CollectionAssert.AreEqual(new double[] { 10, 11, 10, 11, 10 }, _published.Select(r => r.Value).ToArray());
    }

    [TestMethod]
    public void ReadNext_MalformedLine_IsSkippedWithWarning_AndDeviceContinues()
    {
        var warnings = new List<string>();
        var sensor = new FakeSensor(new[] { "seconds,value", "0,10", "1,abc", "2", "3,13" }, _bus, warnings.Add);

        var results = Enumerable.Range(0, 4).Select(_ => sensor.ReadNext()).ToArray();

        CollectionAssert.AreEqual(new[] { true, false, false, true }, results);
        CollectionAssert.AreEqual(new double[] { 10, 13 }, _published.Select(r => r.Value).ToArray());
        Assert.AreEqual(2, warnings.Count);
        StringAssert.Contains(warnings[0], "line 3");
    }

    [TestMethod]
    public void Constructor_WithoutDataLines_Throws() =>
        Assert.ThrowsException<ArgumentException>(() => new FakeSensor(new[] { "seconds,value" }, _bus));

    [TestMethod]
    public void StartAndStop_PublishOnTimer()
    {
        var sensor = new FakeSensor(new[] { "seconds,value", "0,10" }, _bus);
        using var got = new SemaphoreSlim(0);
        _bus.Subscribe<DeviceReading>(_ => got.Release());

        sensor.Start(TimeSpan.FromMilliseconds(20));
        Assert.IsTrue(sensor.IsRunning);
        Assert.IsTrue(got.Wait(TimeSpan.FromSeconds(2)) && got.Wait(TimeSpan.FromSeconds(2)), "expected two timer ticks");

        sensor.ChangeInterval(TimeSpan.FromMilliseconds(30));
        Assert.AreEqual(TimeSpan.FromMilliseconds(30), sensor.Interval);

        sensor.Stop();
        Assert.IsFalse(sensor.IsRunning);
    }
}
