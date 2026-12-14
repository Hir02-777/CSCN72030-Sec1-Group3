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
using NeuroGuard.Data;
using NeuroGuard.Devices;
using NeuroGuard.Monitoring;

namespace NeuroGuard.Tests;

/// <summary>US-8: edit a patient's alert limits on Settings, wired as in App.axaml.cs. One region per SRS scenario.</summary>
[TestClass]
public class LimitEditorTests
{
    private static readonly string Config = Path.Combine(AppContext.BaseDirectory, "data", "devices.json");
    private readonly MessageBus _bus = new();
    private readonly FixedClock _clock = new(new DateTime(2026, 12, 14, 9, 0, 0));
    private readonly List<AlarmMessage> _alarms = new();
    private readonly List<ControlCommand> _commands = new();
    private readonly List<string> _failures = new();
    private string _dbPath = null!;
    private DatabaseLogger _logger = null!;
    private AlertManager _alerts = null!;
    private IReadOnlyList<IDevice> _devices = null!;
    private MonitoringSession _session = null!;
    private OverviewViewModel _overview = null!;
    private LogsViewModel _logs = null!;
    private SettingsViewModel _settings = null!;

    private LimitEditorViewModel Editor => _settings.LimitEditor;

    [TestInitialize]
    public void Init()
    {
        _dbPath = Path.Combine(Path.GetTempPath(), $"neuroguard-us8-{Guid.NewGuid():N}.db");
        _bus.HandlerFailed += (ex, m) => _failures.Add($"{m.GetType().Name}: {ex.Message}");
        _logger = new DatabaseLogger(_bus, _dbPath);
        _alerts = new AlertManager(_bus);
        _devices = new DeviceFactory(_bus, _clock).CreateAll(Config);
        _session = new MonitoringSession(_bus, _devices, _alerts);
        _overview = new OverviewViewModel(_bus, _devices, _clock, a => a(), "N001");
        _logs = new LogsViewModel(_bus, _devices, a => a());
        _settings = new SettingsViewModel(_bus, DeviceFactory.ReadConfig(Config), _devices, "N001", a => a(), null, "test", _clock);
        _bus.Subscribe<AlarmMessage>(_alarms.Add);
        _bus.Subscribe<ControlCommand>(_commands.Add);
    }

    [TestCleanup]
    public void Cleanup()
    {
        _settings.Dispose();
        _logs.Dispose();
        _overview.Dispose();
        _session.Dispose();
        foreach (var d in _devices) (d as IDisposable)?.Dispose();
        _alerts.Dispose();
        _logger.Dispose();
        foreach (var suffix in new[] { "", "-wal", "-shm" }) File.Delete(_dbPath + suffix);
        Assert.AreEqual("", string.Join("; ", _failures), "no bus handler failed");
    }

    private void SpO2(double value) =>
        _bus.Publish(new DeviceReading("OX-01", "SpO2", "P003", _clock.Now, value, "%"));

    private void Select(string vital) => Editor.Selected = Editor.Vitals.Single(v => v.Name == vital);

    private void SaveAndConfirm()
    {
        Editor.SaveCommand.Execute(null);
        Assert.IsNull(Editor.Error);
        Editor.Pending!.ConfirmCommand.Execute(null);
    }

    private void ChangeSpO2WarnLowTo90()
    {
        Select("SpO2");
        Editor.WarnLow = 90;
        SaveAndConfirm();
    }

    private void Mode(string from, string to) => _bus.Publish(new ModeChangeMessage("P003", from, to, "N001", _clock.Now));

    // --- Scenario 1: new limit used ---

    [TestMethod]
    public void ConfirmedLimit_IsUsedByTheNextReading()
    {
        SpO2(95);
        ChangeSpO2WarnLowTo90(); // was 94
        SpO2(92);
        Assert.AreEqual(0, _alarms.Count, "92 % is no longer below the warning limit");
        SpO2(89);
        Assert.AreEqual((AlarmSeverity.Alarm, "below 90"), (_alarms.Single().Severity, _alarms.Single().Limit));
    }

    [TestMethod]
    public void ConfirmedLimit_IsLoggedWithOldValueNewValueAndNurse()
    {
        ChangeSpO2WarnLowTo90();
        Assert.AreEqual(new ControlCommand("OX-01", "WarnLow", "94", "90", "N001", _clock.Now),
            new DatabaseHistory(_dbPath).ControlActions().Single());
        Assert.AreEqual(("WarnLow: 94 → 90", "OX-01", "Applied"), (_logs.Rows.Single().Description, _logs.Rows.Single().DeviceId, _logs.Rows.Single().ResultText));
    }

    [TestMethod]
    public void NothingChanges_UntilTheDialogIsConfirmed()
    {
        Select("SpO2");
        Editor.WarnLow = 90;
        Editor.SaveCommand.Execute(null);
        Assert.AreEqual(("SpO2 (OX-01) · %", "Warn low: 94", "90"), (Editor.Pending!.Subject, Editor.Pending.OldText, Editor.Pending.NewText));
        Assert.AreEqual(0, _commands.Count);

        Editor.Pending.CancelCommand.Execute(null);
        Assert.IsFalse(Editor.HasPending);
        Assert.AreEqual(94m, Editor.WarnLow, "cancel puts the current limit back");
        Assert.AreEqual(0, _commands.Count);
        Assert.AreEqual(94, _alerts.Limits["SpO2"].WarnLow);
    }

    [TestMethod]
    public void EveryPageShowsTheNewLimit()
    {
        ChangeSpO2WarnLowTo90();
        Assert.AreEqual("< 90", _settings.ModeLimits.Single(r => r.Name == "SpO2").WarnText);
        Assert.AreEqual("< 90", _overview.ModeLimits.Single(r => r.Name == "SpO2").WarnText);

        Select("Heart rate");
        Editor.WarnHigh = 120;
        SaveAndConfirm();
        Assert.AreEqual("< 50 / > 120", _settings.HeartRateLimit.WarnText);
        Assert.AreEqual("50–120", _overview.WarnRangeText);
        Assert.AreEqual("< 90", _settings.ModeLimits.Single(r => r.Name == "SpO2").WarnText, "the other custom limit stays");
    }

    [DataTestMethod]
    [DataRow(140, 150, 160, 170, DisplayName = "whole band moved up past the old one")]
    [DataRow(10, 20, 30, 35, DisplayName = "whole band moved down past the old one")]
    [DataRow(60, 70, 80, 90, DisplayName = "narrower")]
    [DataRow(30, 35, 150, 160, DisplayName = "wider")]
    public void SeveralLimitsAtOnce_AreAllApplied(int alarmLow, int warnLow, int warnHigh, int alarmHigh)
    {
        Select("Heart rate");
        (Editor.AlarmLow, Editor.WarnLow, Editor.WarnHigh, Editor.AlarmHigh) = (alarmLow, warnLow, warnHigh, alarmHigh);
        SaveAndConfirm();
        var hr = _alerts.Limits["HeartRate"];
        Assert.AreEqual((alarmLow, warnLow, warnHigh, alarmHigh), (hr.AlarmLow, hr.WarnLow, hr.WarnHigh, hr.AlarmHigh));
        Assert.AreEqual(4, _commands.Count);
        Assert.AreEqual(0, _alarms.Count, "no step was rejected on the way");
    }

    [TestMethod]
    public void SaveWithoutAChange_SaysSo()
    {
        Select("SpO2");
        Editor.SaveCommand.Execute(null);
        Assert.AreEqual("No limit was changed.", Editor.Error);
        Assert.IsFalse(Editor.HasPending);
    }

    // --- Scenario 2: invalid limits ---

    [DataTestMethod]
    [DataRow(110)] // equal
    [DataRow(115)] // higher
    public void LowNotBelowHigh_IsRejectedWithAClearMessage(int warnLow)
    {
        Select("Heart rate"); // warn high is 110
        Editor.WarnLow = warnLow;
        Editor.SaveCommand.Execute(null);
        Assert.AreEqual($"Heart rate: the low limit ({warnLow}) must be lower than the high limit (110).", Editor.Error);
        Assert.IsFalse(Editor.HasPending, "no confirmation for invalid limits");
        Assert.AreEqual(0, _commands.Count);

        Editor.WarnLow = 55;
        Assert.IsNull(Editor.Error, "the message goes away when the value is corrected");
    }

    [DataTestMethod]
    [DataRow("SpO2", 95.0, 94.0, "SpO2: the alarm low limit (95) cannot be above the warn low limit (94).")]
    [DataRow("SpO2", 90.0, 100.0, "SpO2: limits must be from 0 to below 100 %.")]
    [DataRow("SpO2", -1.0, 94.0, "SpO2: limits must be from 0 to below 100 %.")]
    [DataRow("Temperature", -1.0, 36.0, "Temperature: limits cannot be negative.")]
    public void OtherImpossibleLimits_AreRejected(string vital, double alarmLow, double warnLow, string message)
    {
        Select(vital);
        (Editor.AlarmLow, Editor.WarnLow) = ((decimal)alarmLow, (decimal)warnLow);
        Editor.SaveCommand.Execute(null);
        Assert.AreEqual(message, Editor.Error);
    }

    [TestMethod]
    public void EmptyLimit_IsRejected_SoAnAlarmCannotBeSwitchedOff()
    {
        Select("SpO2");
        Editor.AlarmLow = null;
        Editor.SaveCommand.Execute(null);
        Assert.AreEqual("SpO2: enter a value for every limit.", Editor.Error);
    }

    [DataTestMethod]
    [DataRow("120")]
    [DataRow("abc")]
    public void InvalidCommandOnTheBus_IsRejectedToo(string value)
    {
        _bus.Publish(new ControlCommand("HR-01", "WarnLow", "50", value, "N001", _clock.Now));
        Assert.AreEqual(50, _alerts.Limits["HeartRate"].WarnLow);
        StringAssert.StartsWith(_alarms.Single().Reason, "command rejected: Heart rate: ");
        Assert.AreEqual("Rejected", _logs.Rows.Single().ResultText);
    }

    // --- Scenario 3: mode reset ---

    [TestMethod]
    public void ModeSwitch_LoadsTheModeDefaults_AndTellsTheNurse()
    {
        ChangeSpO2WarnLowTo90();
        Select("Heart rate");
        Editor.WarnHigh = 120;
        SaveAndConfirm();

        _overview.RequestModeCommand.Execute("Acute");
        Assert.AreEqual("Custom limits will be reset: SpO2, Heart rate · Sent as Nurse N001", _overview.Pending!.Note);
        _overview.Pending.ConfirmCommand.Execute(null);

        CollectionAssert.IsSubsetOf(MonitoringModes.Acute.Limits.ToArray(), _alerts.Limits.ToArray());
        Assert.AreEqual("Custom limits reset to Acute defaults: SpO2, Heart rate", _overview.BannerAlarm!.Reason);
        Assert.AreEqual(AlarmSeverity.Warning, _overview.BannerAlarm.Severity);
        Assert.AreEqual("< 94", _settings.ModeLimits.Single(r => r.Name == "SpO2").WarnText);
        Assert.AreEqual("< 94", _overview.ModeLimits.Single(r => r.Name == "SpO2").WarnText);
        Assert.AreEqual("48–115", _overview.WarnRangeText);
        Assert.AreEqual(115m, Editor.WarnHigh, "the open editor shows the new default");
    }

    [TestMethod]
    public void ModeSwitchWithoutCustomLimits_SaysNothing_AlsoAfterAReset()
    {
        ChangeSpO2WarnLowTo90();
        Mode("Critical", "Acute");
        Assert.AreEqual(1, _alarms.Count);
        _overview.RequestModeCommand.Execute("Stable");
        Assert.AreEqual("Sent as Nurse N001", _overview.Pending!.Note);
        _overview.Pending.ConfirmCommand.Execute(null);
        Assert.AreEqual(1, _alarms.Count, "nothing left to reset");
    }

    // --- View ---

    [TestMethod]
    public void SettingsView_EditConfirm() => HeadlessSession.Current.Dispatch(() =>
    {
        Select("SpO2");
        var window = new Window { Width = 1280, Height = 800, Content = new SettingsView { DataContext = _settings } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            void Click(string text)
            {
                var button = window.GetVisualDescendants().OfType<Button>().Single(b => b.IsEffectivelyVisible && (b.Content as string == text
                    || b.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == text)));
                ((IInvokeProvider)ControlAutomationPeer.CreatePeerForElement(button)).Invoke();
                Dispatcher.UIThread.RunJobs();
            }
            var boxes = window.GetVisualDescendants().OfType<NumericUpDown>().Where(b => b.IsEffectivelyVisible).ToList();
            Assert.AreEqual(2, boxes.Count, "SpO2 has no high limits to edit");
            boxes[1].GetVisualDescendants().OfType<TextBox>().Single().Text = "90";
            Click("Save limits");
            Assert.IsTrue(window.GetVisualDescendants().OfType<ConfirmDialog>().Single().IsEffectivelyVisible);
            Click("Confirm");
            Assert.AreEqual(90, _alerts.Limits["SpO2"].WarnLow);
        }
        finally { window.Close(); }
    }, CancellationToken.None).GetAwaiter().GetResult();
}
