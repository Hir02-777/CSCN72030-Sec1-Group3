using NeuroGuard.Core.Messaging;
using NeuroGuard.Devices;

namespace NeuroGuard.Tests;

[TestClass]
public class DeviceFactoryTests
{
    private static readonly string ShippedConfig = Path.Combine(AppContext.BaseDirectory, "data", "devices.json");

    private readonly MessageBus _bus = new();
    private readonly List<string> _warnings = new();
    private string _dir = null!;

    [TestInitialize]
    public void Init()
    {
        _dir = Path.Combine(Path.GetTempPath(), "ng-factory-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        File.WriteAllLines(Path.Combine(_dir, "hr.csv"), new[] { "seconds,bpm", "0,77" });
    }

    [TestCleanup]
    public void Cleanup() => Directory.Delete(_dir, recursive: true);

    private DeviceFactory Factory() => new(_bus, new FixedClock(new DateTime(2026, 11, 18, 9, 0, 0)), _warnings.Add);

    private string Config(string json)
    {
        var path = Path.Combine(_dir, "devices.json");
        File.WriteAllText(path, json);
        return path;
    }

    [TestMethod]
    public void KnowsAll13DeviceTypes()
    {
        CollectionAssert.AreEquivalent(new[]
        {
            "HeartRate", "BloodPressure", "SpO2", "Thermometer", "CerebralBloodFlow", "Motion", "LocationTag",
            "InfusionPump", "OxygenValve", "SmartBed", "RoomLight", "AlarmSystem", "HandFunction",
        }, DeviceFactory.KnownTypes.ToArray());
    }

    [TestMethod]
    public void ShippedConfig_CreatesEveryBuiltDevice_AndSkipsPendingOnesWithAWarning()
    {
        var devices = Factory().CreateAll(ShippedConfig);

        Assert.AreEqual(13 - DeviceFactory.PendingTypes.Count, devices.Count);
        Assert.AreEqual(DeviceFactory.PendingTypes.Count, _warnings.Count);
        Assert.IsInstanceOfType<Thermometer>(devices.Single(d => d.Id == "TEMP-01"));
        Assert.IsTrue(devices.Single(d => d.Id == "TEMP-01").ReadNext(), "TEMP-01 reads data/thermometer.csv");
        Assert.IsInstanceOfType<OxygenValve>(devices.Single(d => d.Id == "O2-01"));
        Assert.IsTrue(devices.Single(d => d.Id == "O2-01").ReadNext(), "O2-01 reads data/oxygen_valve.csv");
        Assert.IsTrue(devices.All(d => d.PatientId == "P003"));
        Assert.IsTrue(devices.Select(d => d.DeviceType).All(DeviceFactory.KnownTypes.Contains));
        foreach (var d in devices) (d as IDisposable)?.Dispose();
    }

    [TestMethod]
    public void ReadConfig_ListsEveryEntry_WithoutCreatingDevices()
    {
        var configs = DeviceFactory.ReadConfig(ShippedConfig);
        Assert.AreEqual(13, configs.Count);
        Assert.AreEqual(new DeviceConfig("HR-01", "HeartRate", "P003", "heart_rate.csv"), configs[0]);
        Assert.ThrowsException<InvalidDataException>(() => DeviceFactory.ReadConfig(Config("""{ "id": "A" }""")));
    }

    [TestMethod]
    public void CreatedDevices_PublishOnTheInjectedBus_WithCsvRelativeToTheConfig()
    {
        var readings = new List<DeviceReading>();
        _bus.Subscribe<DeviceReading>(readings.Add);

        var hr = Factory().CreateAll(Config("""[{ "id": "HR-09", "type": "HeartRate", "patientId": "P007", "csv": "hr.csv" }]""")).Single();
        Assert.IsInstanceOfType<HeartRateMonitor>(hr);
        Assert.AreEqual(("HR-09", "P007"), (hr.Id, hr.PatientId));

        Assert.IsTrue(hr.ReadNext());
        Assert.AreEqual(77, readings.Single().Value);
        Assert.AreEqual(new DateTime(2026, 11, 18, 9, 0, 0), readings.Single().Timestamp, "factory passes its clock on");
    }

    [TestMethod]
    public void UnknownType_ThrowsAClearError()
    {
        var path = Config("""[{ "id": "X-01", "type": "Toaster", "patientId": "P003", "csv": "hr.csv" }]""");
        var ex = Assert.ThrowsException<InvalidDataException>(() => Factory().CreateAll(path));
        StringAssert.Contains(ex.Message, "device \"X-01\" has unknown type \"Toaster\"");
        StringAssert.Contains(ex.Message, "Known types: HeartRate");
    }

    [DataTestMethod]
    [DataRow("""[{ "type": "HeartRate", "patientId": "P003", "csv": "hr.csv" }]""", "needs id, type and patientId")]
    [DataRow("""[{ "id": "HR-01", "patientId": "P003", "csv": "hr.csv" }]""", "needs id, type and patientId")]
    [DataRow("""[{ "id": "HR-01", "type": "HeartRate", "csv": "hr.csv" }]""", "needs id, type and patientId")]
    [DataRow("""[{ "id": "HR-01", "type": "HeartRate", "patientId": "P003" }]""", "needs a csv file")]
    [DataRow("""[{ "id": "A", "type": "HeartRate", "patientId": "P003", "csv": "hr.csv" }, { "id": "A", "type": "HeartRate", "patientId": "P003", "csv": "hr.csv" }]""", "used twice")]
    [DataRow("""{ "id": "A" }""", "not valid device JSON")]
    [DataRow("""[{ "id": "A", """, "not valid device JSON")]
    public void BadConfig_ThrowsAClearError(string json, string expected)
    {
        var path = Config(json);
        var ex = Assert.ThrowsException<InvalidDataException>(() => Factory().CreateAll(path));
        StringAssert.Contains(ex.Message, expected);
    }

    [TestMethod]
    public void MissingCsvFile_Throws()
    {
        var path = Config("""[{ "id": "HR-01", "type": "HeartRate", "patientId": "P003", "csv": "nope.csv" }]""");
        Assert.ThrowsException<FileNotFoundException>(() => Factory().CreateAll(path));
    }

    [TestMethod]
    public void NullBus_Throws() => Assert.ThrowsException<ArgumentNullException>(() => new DeviceFactory(null!));
}
