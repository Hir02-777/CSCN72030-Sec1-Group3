using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NeuroGuard.App;
using NeuroGuard.App.ViewModels;
using NeuroGuard.App.Views;
using NeuroGuard.Core.Devices;
using NeuroGuard.Core.Messaging;
using NeuroGuard.Data;
using NeuroGuard.Devices;
using NeuroGuard.Monitoring;

namespace NeuroGuard.Tests;

/// <summary>
/// US-9 (location and door-to-needle timer) and the IV scenario rules, wired as in App.axaml.cs:
/// every shipped device and CSV, the AlertManager, the MonitoringSession and the pages on one bus.
/// </summary>
[TestClass]
public class LocationTimerAndScenarioWiringTests
{
    private readonly MessageBus _bus = new();
    private readonly FixedClock _clock = new(new DateTime(2026, 12, 14, 9, 0, 0));
    private readonly List<AlarmMessage> _alarms = new();
    private readonly List<string> _failures = new();
    private string _dbPath = null!;
    private DatabaseLogger _logger = null!;
    private AlertManager _alerts = null!;
    private IReadOnlyList<IDevice> _devices = null!;
    private MonitoringSession _session = null!;
    private OverviewViewModel _overview = null!;
    private LogsViewModel _logs = null!;

    [TestInitialize]
    public void Init()
    {
        _dbPath = Path.Combine(Path.GetTempPath(), $"neuroguard-us9-{Guid.NewGuid():N}.db");
        _bus.HandlerFailed += (ex, m) => _failures.Add($"{m.GetType().Name}: {ex.Message}");
        _logger = new DatabaseLogger(_bus, _dbPath);
        _alerts = new AlertManager(_bus);
        _devices = new DeviceFactory(_bus, _clock).CreateAll(Path.Combine(AppContext.BaseDirectory, "data", "devices.json"));
        _session = new MonitoringSession(_bus, _devices, _alerts);
        _overview = new OverviewViewModel(_bus, _devices, _clock, a => a(), "N001");
        _logs = new LogsViewModel(_bus, _devices, a => a());
        _bus.Subscribe<AlarmMessage>(_alarms.Add);
    }

    [TestCleanup]
    public void Cleanup()
    {
        _logs.Dispose();
        _overview.Dispose();
        _session.Dispose();
        foreach (var d in _devices) (d as IDisposable)?.Dispose();
        _alerts.Dispose();
        _logger.Dispose();
        foreach (var suffix in new[] { "", "-wal", "-shm" }) File.Delete(_dbPath + suffix);
        Assert.AreEqual("", string.Join("; ", _failures), "no bus handler failed");
    }

    private void Read(string type, int lines = 1)
    {
        for (var i = 0; i < lines; i++) _devices.Single(d => d.DeviceType == type).ReadNext();
    }

    private void Location(string place, double minutes) =>
        _bus.Publish(new DeviceReading("LOC-01", "LocationTag", "P003", _clock.Now, minutes, "min") { TextValue = place });

    private void Mode(string from, string to) => _bus.Publish(new ModeChangeMessage("P003", from, to, "N001", _clock.Now));

    private AlarmMessage[] Raised(string deviceId) =>
        _alarms.Where(a => a.DeviceId == deviceId && a.State == AlarmState.Active).ToArray();

    // --- IV rules ---

    [TestMethod]
    public void Iv_FromTheShippedCsv_RaisesEachAlarmOnce_AndEndsItWithTheNextBag()
    {
        Read("InfusionPump", 400); // under 7 minutes in Critical mode: blockage, low bag, new bag
        Assert.AreEqual((AlarmSeverity.Alarm, "IV blockage detected"),
            (Raised("P003-IVBlocked").Single().Severity, Raised("P003-IVBlocked").Single().Reason));
        CollectionAssert.AreEqual(new[] { (AlarmSeverity.Warning, "below 25"), (AlarmSeverity.Alarm, "below 10") },
            Raised("P003-IVLevel").Select(a => (a.Severity, a.Limit)).ToArray());
        foreach (var id in new[] { "P003-IVBlocked", "P003-IVLevel" })
            Assert.AreEqual(AlarmState.ResolvedNotAcknowledged, _alarms.Last(a => a.DeviceId == id).State);
    }

    [TestMethod]
    public void ScenarioRules_KeepWorkingAfterAModeChange()
    {
        Mode("Critical", "Stable");
        Read("InfusionPump", 60);
        Location("CT scan", 61);
        Assert.AreEqual(1, Raised("P003-IVBlocked").Length);
        Assert.AreEqual(1, Raised("LOC-01").Length);
    }

    // --- US-9: location shown ---

    [TestMethod]
    public void Overview_ShowsLocation_TimeSinceStrokeAlert_AndTimeSpentThere()
    {
        Location("CT scan", 40);
        Location("CT scan", 60.99);
        var tile = _overview.Location!;
        Assert.AreEqual(("Location: CT scan", "60", "min since stroke alert", "20 min here"),
            (tile.Label, tile.ValueText, tile.Unit, tile.DetailText));

        Location("Room 3", 61.02);
        Assert.AreEqual(("Location: Room 3", "61", "0 min here"), (tile.Label, tile.ValueText, tile.DetailText));
    }

    [TestMethod]
    public void TimeSpentThere_RestartsWithANewStrokeAlertInTheSameRoom()
    {
        Location("Room 3", 30);
        Location("Room 3", 0);
        Location("Room 3", 5);
        Assert.AreEqual("5 min here", _overview.Location!.DetailText);
    }

    [TestMethod]
    public void OverviewView_ShowsTheLocationTile() => HeadlessSession.Current.Dispatch(() =>
    {
        Location("CT scan", 61);
        var window = new Window { Width = 1280, Height = 800, Content = new OverviewView { DataContext = _overview } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            var texts = window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();
            CollectionAssert.IsSubsetOf(new[] { "Location: CT scan", "min since stroke alert", "0 min here", "Record treatment start" }, texts);
        }
        finally { window.Close(); }
    }, CancellationToken.None).GetAwaiter().GetResult();

    // --- US-9: timer warning ---

    [TestMethod]
    public void TimerPasses60Minutes_WithoutTreatment_WarnsOnTheTileAndTheOverview()
    {
        Location("CT scan", 55);
        Location("CT scan", 60);
        Assert.AreEqual(DeviceStatus.Normal, _overview.Location!.Status, "60 is the limit, not past it");
        Location("CT scan", 61);
        Location("CT scan", 62);
        Assert.AreEqual(DeviceStatus.Warning, _overview.Location.Status);
        Assert.AreEqual((AlarmSeverity.Warning, "above 60"), (Raised("LOC-01").Single().Severity, Raised("LOC-01").Single().Limit));
        Assert.AreEqual("LOC-01", _overview.BannerAlarm!.DeviceId);
    }

    [TestMethod]
    public void TreatmentRecordedBefore60Minutes_NoWarning_EvenAfterAModeChange()
    {
        Location("CT scan", 55);
        _overview.RecordTreatmentStartCommand.Execute(null);
        Location("Treatment room", 65);
        Mode("Critical", "Acute");
        Assert.AreEqual(0, Raised("LOC-01").Length);
        Assert.AreEqual(DeviceStatus.Normal, _overview.Location!.Status);
    }

    [TestMethod]
    public void RecordingTreatment_ClearsTheWarningAtOnce_AndIsLoggedWithTheNurse()
    {
        Assert.IsFalse(_overview.RecordTreatmentStartCommand.CanExecute(null), "nothing to record before the first location reading");
        Location("CT scan", 61);
        _overview.RecordTreatmentStartCommand.Execute(null);

        Assert.AreEqual(AlarmState.Cleared, _alarms.Last(a => a.DeviceId == "LOC-01").State);
        Assert.AreEqual(DeviceStatus.Normal, _overview.Location!.Status);
        Assert.IsTrue(_overview.TreatmentStarted);
        Assert.IsFalse(_overview.RecordTreatmentStartCommand.CanExecute(null), "recorded once per stroke alert");
        var saved = new DatabaseHistory(_dbPath).ControlActions().Single();
        Assert.AreEqual(("LOC-01", "TreatmentStart", "N001", _clock.Now), (saved.DeviceId, saved.Setting, saved.NurseId, saved.Timestamp));
    }

    [TestMethod]
    public void NewStrokeAlert_NeedsItsOwnTreatmentRecord()
    {
        Location("CT scan", 61);
        _overview.RecordTreatmentStartCommand.Execute(null);
        Location("Room 3", 0); // the timer restarted
        Assert.IsFalse(_overview.TreatmentStarted);
        Location("CT scan", 61);
        Assert.AreEqual(DeviceStatus.Warning, _overview.Location!.Status);
    }

    [TestMethod]
    public void RunningApp_TimerRisesSteadily_AndWarnsOnceUntilTreatmentIsRecorded()
    {
        var minutes = new List<double>();
        _bus.Subscribe<DeviceReading>(r => { if (r.DeviceId == "LOC-01") minutes.Add(r.Value); });
        for (var s = 0; s < 15 * 60; s++)
        {
            if (s == 10 * 60) Mode("Critical", "Acute"); // must not restart the warning
            Read("LocationTag");
            _clock.Now = _clock.Now.AddSeconds(1);
        }
        Assert.IsTrue(minutes.Zip(minutes.Skip(1)).All(p => Math.Abs(p.Second - p.First - 1 / 60.0) < 1e-6), "one second per second");
        var warning = _alarms.Single(a => a.DeviceId == "LOC-01");
        Assert.AreEqual((AlarmState.Active, AlarmSeverity.Warning, "No treatment start 60 min after the stroke alert"),
            (warning.State, warning.Severity, warning.Reason));
        Assert.IsTrue(warning.Value is > 60 and < 60.1, "raised as soon as 60 minutes have passed");

        _overview.RecordTreatmentStartCommand.Execute(null);
        Read("LocationTag", 5);
        CollectionAssert.AreEqual(new[] { AlarmState.Active, AlarmState.Cleared },
            _alarms.Where(a => a.DeviceId == "LOC-01").Select(a => a.State).ToArray());
    }

    // --- US-9: location changes logged ---

    [TestMethod]
    public void LocationChanges_AreSavedAndShownInTheLogs_OncePerMove()
    {
        foreach (var place in new[] { "Room 3", "Transfer corridor", "CT scan", "CT scan", "CT scan", "Room 3", "Room 3" })
            Location(place, 30);
        var expected = new[] { ("Room 3", "Transfer corridor"), ("Transfer corridor", "CT scan"), ("CT scan", "Room 3") };
        var history = new DatabaseHistory(_dbPath);
        CollectionAssert.AreEqual(expected, history.LocationChanges().Select(c => (c.OldLocation, c.NewLocation)).ToArray());
        Assert.AreEqual(3L, history.RowCounts()["LocationChanges"]);

        _logs.TypeFilter = "Locations";
        Assert.AreEqual(3, _logs.Rows.Count);
        Assert.IsTrue(_logs.Rows.Any(r => r.Description == "Location: CT scan → Room 3" && r.KindText == "Location" && r.DeviceId == "LOC-01"));

        using var nextSession = new LogsViewModel(new MessageBus(), _devices, a => a(), history);
        nextSession.TypeFilter = "Locations";
        Assert.AreEqual(3, nextSession.Rows.Count, "earlier location changes are loaded from the database");
    }
}
