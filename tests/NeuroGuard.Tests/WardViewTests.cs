using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NeuroGuard.App;
using NeuroGuard.App.ViewModels;
using NeuroGuard.App.Views;
using NeuroGuard.Core.Devices;
using NeuroGuard.Core.Messaging;
using NeuroGuard.Devices;
using NeuroGuard.Monitoring;

namespace NeuroGuard.Tests;

/// <summary>US-12: the ward overview. One region per SRS scenario, with the shipped devices.json.</summary>
[TestClass]
public class WardViewTests
{
    private static readonly string Config = Path.Combine(AppContext.BaseDirectory, "data", "devices.json");
    private readonly MessageBus _bus = new();
    private readonly FixedClock _clock = new(new DateTime(2026, 12, 14, 9, 0, 0));
    private IReadOnlyList<IDevice> _devices = null!;
    private AlertManager _alerts = null!;
    private WardViewModel _ward = null!;
    private OverviewViewModel _overview = null!;
    private MainWindowViewModel _shell = null!;
    private IDisposable[] _pages = null!;

    [TestInitialize]
    public void Init()
    {
        _alerts = new AlertManager(_bus);
        _devices = new DeviceFactory(_bus, _clock).CreateAll(Config);
        _ward = new WardViewModel(_bus, DeviceFactory.ReadBeds(Config), _devices, a => a());
        _overview = new OverviewViewModel(_bus, _devices, _clock, a => a(), "N001");
        var alarms = new AlarmsViewModel(_bus, _devices, _clock, a => a(), "N001");
        var controls = new ControlsViewModel(_bus, _devices, _clock, a => a(), "N001");
        var logs = new LogsViewModel(_bus, _devices, a => a());
        var settings = new SettingsViewModel(_bus, DeviceFactory.ReadConfig(Config), _devices, "N001", a => a(), null, "test");
        _pages = new IDisposable[] { _ward, _overview, alarms, controls, logs, settings };
        _shell = new MainWindowViewModel(_ward, _overview, alarms, controls, logs, settings, "N001");
    }

    [TestCleanup]
    public void Cleanup()
    {
        foreach (var p in _pages) p.Dispose();
        foreach (var d in _devices) (d as IDisposable)?.Dispose();
        _alerts.Dispose();
    }

    private void HeartRate(double bpm) =>
        _bus.Publish(new DeviceReading("HR-01", "HeartRate", "P003", _clock.Now, bpm, "bpm"));

    private BedCardViewModel Bed(string name) => _ward.Beds.Single(b => b.Name == name);

    private string[] Order => _ward.Beds.Select(b => b.Name).ToArray();

    private static string WriteConfig(string json)
    {
        var path = Path.Combine(Path.GetTempPath(), $"ng-beds-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, json);
        return path;
    }

    // --- Scenario 1: all beds shown ---

    [TestMethod]
    public void EveryConfiguredBed_HasACard_WithPatientModeAndStatus()
    {
        CollectionAssert.AreEquivalent(new[]
        {
            ("Bed 1", "P001", "Acute", "Normal", false),
            ("Bed 2", "P002", "Stable", "Warning", false),
            ("Bed 3", "P003", "Critical", "Normal", true),
            ("Bed 4", "P004", "Stable", "Normal", false),
        }, _ward.Beds.Select(b => (b.Name, b.PatientId, b.Mode, b.StatusText, b.IsLive)).ToArray());
    }

    [TestMethod]
    public void LiveBed_FollowsItsModeChanges_OtherBedsDoNot()
    {
        _bus.Publish(new ModeChangeMessage("P003", "Critical", "Stable", "N001", _clock.Now));
        Assert.AreEqual("Stable", Bed("Bed 3").Mode);
        Assert.AreEqual("Acute", Bed("Bed 1").Mode);
    }

    [TestMethod]
    public void BedEntries_AreNotDevices()
    {
        Assert.AreEqual(13, _devices.Count);
        Assert.IsFalse(DeviceFactory.ReadConfig(Config).Any(c => c.Type == "Bed"), "Settings lists devices only");
    }

    [DataTestMethod]
    [DataRow("""[{ "id": "Bed 1", "type": "Bed" }]""", "needs id and patientId")]
    [DataRow("""[{ "id": "Bed 1", "type": "Bed", "patientId": "P1" }, { "id": "Bed 2", "type": "Bed", "patientId": "P1" }]""", "P1 is in two beds")]
    [DataRow("""[{ "id": "HR-1", "type": "HeartRate", "patientId": "P7", "csv": "x" }]""", "P7 has devices but no bed")]
    [DataRow("""[{ "id": "Bed 1", "type": "Bed", "patientId": "P1", "status": "Fine" }]""", "not valid device JSON")]
    public void BadBeds_ThrowAClearError(string json, string expected)
    {
        var path = WriteConfig(json);
        try
        {
            var ex = Assert.ThrowsException<InvalidDataException>(() => DeviceFactory.ReadBeds(path));
            StringAssert.Contains(ex.Message, expected);
        }
        finally { File.Delete(path); }
    }

    // --- Scenario 2: alarm on a bed ---

    [TestMethod]
    public void AlarmBed_SaysAlarm_AndMovesToTheFront_ThenBack()
    {
        CollectionAssert.AreEqual(new[] { "Bed 2", "Bed 1", "Bed 3", "Bed 4" }, Order, "warning before normal, then config order");
        HeartRate(135);
        Assert.AreEqual(("ALARM", true, false, false), (Bed("Bed 3").StatusText, Bed("Bed 3").IsAlarm, Bed("Bed 3").IsWarning, Bed("Bed 3").IsNormal));
        CollectionAssert.AreEqual(new[] { "Bed 3", "Bed 2", "Bed 1", "Bed 4" }, Order);

        HeartRate(80);
        Assert.AreEqual("Normal", Bed("Bed 3").StatusText, "current status, like the tiles");
        CollectionAssert.AreEqual(new[] { "Bed 2", "Bed 1", "Bed 3", "Bed 4" }, Order);
    }

    [TestMethod]
    public void WorstStatusOfAllVitalsWins_UntilThatOneEnds()
    {
        HeartRate(135); // alarm
        _bus.Publish(new DeviceReading("OX-01", "SpO2", "P003", _clock.Now, 92, "%")); // warning, later
        Assert.AreEqual("ALARM", Bed("Bed 3").StatusText);
        HeartRate(80);
        Assert.AreEqual("Warning", Bed("Bed 3").StatusText);
    }

    [TestMethod]
    public void AcknowledgedAlarm_IsStillTheCurrentStatus()
    {
        HeartRate(135);
        _overview.AcknowledgeCommand.Execute(null);
        Assert.AreEqual("ALARM", Bed("Bed 3").StatusText);
    }

    [TestMethod]
    public void AlarmOfAnotherPatient_DoesNotTouchBed3()
    {
        _bus.Publish(new AlarmMessage(Guid.NewGuid(), "X", "P999", 1, "x", AlarmSeverity.Alarm, AlarmState.Active, null, _clock.Now, "x"));
        Assert.AreEqual("Normal", Bed("Bed 3").StatusText);
    }

    // --- Scenario 3: open detail view ---

    [TestMethod]
    public void ClickingBed3_OpensItsOverview()
    {
        _shell.SelectedIndex = 0;
        Assert.AreSame(_ward, _shell.CurrentPage);
        _ward.OpenCommand.Execute(Bed("Bed 3"));
        Assert.AreSame(_overview, _shell.CurrentPage);
        Assert.AreEqual(1, _shell.SelectedIndex, "the sidebar follows");
    }

    [TestMethod]
    public void ClickingADemoBed_NeverShowsBed3sData()
    {
        _shell.SelectedIndex = 0;
        _ward.OpenCommand.Execute(Bed("Bed 1"));
        Assert.AreEqual(new PlaceholderViewModel("Bed 1 · Patient P001"), _shell.CurrentPage);
        _shell.SelectedIndex = 0;
        Assert.AreSame(_ward, _shell.CurrentPage, "back through the sidebar");
    }

    [TestMethod]
    public void WardView_ShowsWordAndIcon_AndOneClickOpensTheBed() => HeadlessSession.Current.Dispatch(() =>
    {
        HeartRate(135);
        _shell.SelectedIndex = 0;
        var window = new MainWindow { Width = 1280, Height = 800, DataContext = _shell };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            var page = window.GetVisualDescendants().OfType<WardView>().Single();
            var cards = page.GetVisualDescendants().OfType<Button>().ToList();
            Assert.AreEqual(4, cards.Count);
            var first = cards.OrderBy(c => c.TranslatePoint(default, page)!.Value.Y).ThenBy(c => c.TranslatePoint(default, page)!.Value.X).First();
            Assert.AreEqual("Bed 3, patient P003, Critical mode, ALARM", AutomationProperties.GetName(first));
            var pill = first.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("pill"));
            Assert.IsTrue(pill.Classes.Contains("alarm"));
            Assert.AreEqual("ALARM", pill.GetVisualDescendants().OfType<TextBlock>().Single().Text);
            Assert.AreEqual(1, pill.GetVisualDescendants().OfType<PathIcon>().Count(i => i.IsEffectivelyVisible), "one status icon");

            ((IInvokeProvider)ControlAutomationPeer.CreatePeerForElement(first)).Invoke();
            Dispatcher.UIThread.RunJobs();
            Assert.AreEqual(1, window.GetVisualDescendants().OfType<OverviewView>().Count());
        }
        finally { window.Close(); }
    }, CancellationToken.None).GetAwaiter().GetResult();
}
