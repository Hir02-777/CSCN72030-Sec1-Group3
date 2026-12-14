using NeuroGuard.App.ViewModels;
using NeuroGuard.Core.Devices;
using NeuroGuard.Core.Messaging;
using NeuroGuard.Devices;
using NeuroGuard.Monitoring;

namespace NeuroGuard.Tests;

[TestClass]
public class ViewModelTests
{
    private static readonly DateTime T = new(2026, 11, 13, 9, 30, 0);
    private readonly MessageBus _bus = new();
    private readonly FixedClock _clock = new(T);
    private IDevice[] _devices = null!;
    private OverviewViewModel _overview = null!;

    [TestInitialize]
    public void Init()
    {
        _devices = new IDevice[]
        {
            new HeartRateMonitor("HR-01", "P003", new[] { "s,bpm", "0,80" }, _bus),
            new BloodPressureMonitor("BP-01", "P003", new[] { "s,sys,dia", "0,120,80" }, _bus),
            new PulseOximeter("OX-01", "P003", new[] { "s,spo2", "0,98" }, _bus),
            new AlarmSystem("ALM-01", "P003", _bus, _clock),
        };
        _overview = new OverviewViewModel(_bus, _devices, _clock, post: a => a(), nurseId: "N001");
    }

    [TestCleanup]
    public void Cleanup()
    {
        _overview.Dispose();
        foreach (var d in _devices) (d as IDisposable)?.Dispose();
    }

    private void Reading(string id, string type, double value, double? secondary = null) =>
        _bus.Publish(new DeviceReading(id, type, "P003", _clock.Now, value, "u", SecondaryValue: secondary));

    private AlarmMessage Raise(string device, AlarmSeverity severity, string reason, DateTime? at = null)
    {
        var alarm = new AlarmMessage(Guid.NewGuid(), device, "P003", 0, "limit", severity, AlarmState.Active, null, at ?? _clock.Now, reason);
        _bus.Publish(alarm);
        return alarm;
    }

    // ---- Vital row status mapping ----

    [TestMethod]
    public void ModeLimits_MatchDraftLimits()
    {
        CollectionAssert.AreEqual(new[]
        {
            new LimitRowViewModel("SpO2", "%", "< 94", "< 90"),
            new LimitRowViewModel("Systolic BP", "mmHg", "< 100 / > 160", "< 90 / > 180"),
            new LimitRowViewModel("Temperature", "°C", "< 36 / > 38", "< 35 / > 39"),
            new LimitRowViewModel("Brain blood flow", "index", "< 0.85", "< 0.7"),
        }, _overview.ModeLimits.ToArray());
        CollectionAssert.AreEqual(
            new[] { DraftLimits.SpO2, DraftLimits.BloodPressure, DraftLimits.Temperature, DraftLimits.CerebralBloodFlow }
                .Select(LimitRowViewModel.From).ToArray(),
            _overview.ModeLimits.ToArray());
    }

    [TestMethod]
    public void TemperatureRow_ShowsThermometerReadings()
    {
        var bus = new MessageBus();
        var thermometer = new Thermometer("TEMP-01", "P003", new[] { "s,temp", "0,38.5" }, bus, _clock);
        using var overview = new OverviewViewModel(bus, new IDevice[] { thermometer }, _clock, post: a => a(), nurseId: "N001");
        var row = overview.Temperature!;
        Assert.AreEqual(("Temperature", "°C", "--"), (row.Label, row.Unit, row.ValueText));
        thermometer.ReadNext();
        Assert.AreEqual("38.5", row.ValueText);
    }

    [TestMethod]
    public void VitalRow_StartsNormal_WithPlaceholderValue()
    {
        var hr = _overview.HeartRate!;
        Assert.AreEqual("--", hr.ValueText);
        Assert.AreEqual(DeviceStatus.Normal, hr.Status);
        Assert.AreEqual("Normal", hr.StatusText);
        Assert.IsTrue(hr.IsNormal);
    }

    [TestMethod]
    public void VitalRow_ShowsReadingsFromTheBus_IncludingBpPair()
    {
        Reading("HR-01", "HeartRate", 82);
        Reading("BP-01", "BloodPressure", 186, 94);
        Assert.AreEqual("82", _overview.HeartRate!.ValueText);
        Assert.AreEqual("186/94", _overview.BloodPressure!.ValueText);
        Assert.AreEqual("--", _overview.SpO2!.ValueText);
    }

    [DataTestMethod]
    [DataRow(AlarmSeverity.Warning, AlarmState.Active, DeviceStatus.Warning, "Warning")]
    [DataRow(AlarmSeverity.Alarm, AlarmState.Active, DeviceStatus.Alarm, "ALARM")]
    [DataRow(AlarmSeverity.Alarm, AlarmState.Acknowledged, DeviceStatus.Alarm, "ALARM")]
    [DataRow(AlarmSeverity.Alarm, AlarmState.Cleared, DeviceStatus.Normal, "Normal")]
    public void VitalRow_StatusComesFromAlarmMessages(AlarmSeverity severity, AlarmState state, DeviceStatus expected, string word)
    {
        var alarm = Raise("HR-01", severity, "x");
        if (state != AlarmState.Active) _bus.Publish(alarm with { State = state });

        var row = _overview.HeartRate!;
        Assert.AreEqual(expected, row.Status);
        Assert.AreEqual(word, row.StatusText);
        Assert.AreEqual(DeviceStatus.Normal, _overview.SpO2!.Status, "other rows untouched");
    }

    // ---- Alarm list ordering and banner ----

    [TestMethod]
    public void Timeline_IsNewestFirst_AndEmptyStateFlips()
    {
        Assert.IsTrue(_overview.HasNoAlarms);
        Raise("HR-01", AlarmSeverity.Warning, "first", T);
        Raise("OX-01", AlarmSeverity.Warning, "second", T.AddSeconds(5));
        Raise("BP-01", AlarmSeverity.Alarm, "third", T.AddSeconds(9));

        CollectionAssert.AreEqual(new[] { "third", "second", "first" }, _overview.Alarms.Select(a => a.Reason).ToArray());
        Assert.IsFalse(_overview.HasNoAlarms);
    }

    [TestMethod]
    public void Timeline_ClearedAlarm_StaysListedWithTimeRange()
    {
        var alarm = Raise("HR-01", AlarmSeverity.Alarm, "Heart rate 135 bpm, above 130", T);
        _bus.Publish(alarm with { State = AlarmState.Cleared, Timestamp = T.AddSeconds(10) });

        var item = _overview.Alarms.Single();
        Assert.IsTrue(item.IsCleared);
        Assert.IsFalse(item.IsAlarmTone);
        Assert.AreEqual("09:30:00 – 09:30:10", item.TimeRange);
        Assert.AreEqual("ALARM · Cleared", item.StateText);
        Assert.IsFalse(_overview.HasBanner);
    }

    [TestMethod]
    public void Timeline_IsCapped()
    {
        for (var i = 0; i < OverviewViewModel.MaxTimelineItems + 5; i++) Raise("HR-01", AlarmSeverity.Warning, $"#{i}", T.AddSeconds(i));
        Assert.AreEqual(OverviewViewModel.MaxTimelineItems, _overview.Alarms.Count);
        Assert.AreEqual($"#{OverviewViewModel.MaxTimelineItems + 4}", _overview.Alarms[0].Reason);
    }

    [TestMethod]
    public void Banner_ShowsMostSevereThenNewestActiveAlarm()
    {
        Assert.IsFalse(_overview.HasBanner);
        Raise("HR-01", AlarmSeverity.Alarm, "older alarm", T);
        Raise("OX-01", AlarmSeverity.Warning, "newer warning", T.AddSeconds(5));
        Assert.AreEqual("older alarm", _overview.BannerAlarm!.Reason);
        Assert.IsFalse(_overview.BannerIsWarning);

        Raise("BP-01", AlarmSeverity.Alarm, "newest alarm", T.AddSeconds(9));
        Assert.AreEqual("newest alarm", _overview.BannerAlarm!.Reason);
    }

    // ---- Acknowledge ----

    [TestMethod]
    public void Acknowledge_SendsTheCommandToTheAlarmSystem_AndHidesBanner()
    {
        var raised = Raise("HR-01", AlarmSeverity.Alarm, "Heart rate 135 bpm, above 130", T);
        var commands = new List<ControlCommand>();
        var published = new List<AlarmMessage>();
        _bus.Subscribe<ControlCommand>(commands.Add);
        _bus.Subscribe<AlarmMessage>(published.Add);
        _clock.Now = T.AddSeconds(4);

        Assert.IsTrue(_overview.AcknowledgeCommand.CanExecute(null));
        _overview.AcknowledgeCommand.Execute(null);

        Assert.AreEqual(new ControlCommand("ALM-01", "Acknowledge", "Active", raised.AlarmId.ToString(), "N001", T.AddSeconds(4)),
            commands.Single());
        var ack = published.Single();
        Assert.AreEqual(raised with { State = AlarmState.Acknowledged, NurseId = "N001", Source = "AlarmSystem", Timestamp = T.AddSeconds(4) }, ack);
        Assert.IsFalse(_overview.HasBanner);
        Assert.IsFalse(_overview.AcknowledgeCommand.CanExecute(null));
        Assert.AreEqual("ALARM · Acknowledged by N001", _overview.Alarms.Single().StateText);
    }

    [TestMethod]
    public void Acknowledge_IsRecordedByTheRealAlertManager()
    {
        using var alertManager = new AlertManager(_bus);
        Reading("HR-01", "HeartRate", 135);
        Assert.AreEqual("Heart rate 135 bpm, above 130", _overview.BannerAlarm!.Reason);

        _overview.AcknowledgeCommand.Execute(null);

        Assert.AreEqual(AlarmState.Acknowledged, alertManager.CurrentAlarms.Single().State);
        Assert.AreEqual("N001", alertManager.CurrentAlarms.Single().NurseId);
    }

    // ---- Heart Rate Range card and trend ----

    [TestMethod]
    public void HeartRateRange_TextsFollowTheLimits()
    {
        Assert.AreEqual("50–110", _overview.WarnRangeText);
        Assert.AreEqual("< 40 / > 130", _overview.AlarmRangeText);
        Assert.AreEqual("Waiting for data", _overview.HeartRateRangeText);

        Reading("HR-01", "HeartRate", 80);
        Assert.AreEqual("Within normal range", _overview.HeartRateRangeText);
        Reading("HR-01", "HeartRate", 131);
        Assert.AreEqual("ALARM – above 130", _overview.HeartRateRangeText);
        Assert.IsTrue(_overview.HeartRateIsAlarm);
        Reading("HR-01", "HeartRate", 45);
        Assert.AreEqual("Warning – below 50", _overview.HeartRateRangeText);
    }

    [TestMethod]
    public void Trend_KeepsLastSixtyReadingsPerDevice()
    {
        for (var i = 0; i < 70; i++) Reading("HR-01", "HeartRate", i);
        Reading("BP-01", "BloodPressure", 120, 80);

        Assert.AreEqual(OverviewViewModel.TrendCapacity, _overview.HeartRateTrend.Count);
        Assert.AreEqual(10, _overview.HeartRateTrend[0]);
        Assert.AreEqual(69, _overview.HeartRateTrend[^1]);
        CollectionAssert.AreEqual(new[] { 120.0 }, _overview.SystolicTrend.ToArray());
        Assert.AreEqual(0, _overview.SpO2Trend.Count);
    }

    [TestMethod]
    public void Dispose_StopsListening()
    {
        _overview.Dispose();
        Reading("HR-01", "HeartRate", 99);
        Assert.AreEqual("--", _overview.HeartRate!.ValueText);
    }

    // ---- Shell navigation ----

    [TestMethod]
    public void Navigation_ShowsAllSixPages_LogoutIsStillAPlaceholder()
    {
        using var alarms = new AlarmsViewModel(_bus, _devices, _clock, a => a(), "N001");
        using var controls = new ControlsViewModel(_bus, _devices, _clock, a => a(), "N001");
        using var logs = new LogsViewModel(_bus, _devices, a => a());
        using var settings = new SettingsViewModel(_bus, Array.Empty<DeviceConfig>(), _devices, "N001", a => a(), null, "test");
        using var ward = new WardViewModel(_bus, Array.Empty<BedConfig>(), _devices, a => a());
        var shell = new MainWindowViewModel(ward, _overview, alarms, controls, logs, settings, "N001");
        Assert.AreSame(_overview, shell.CurrentPage, "the app still starts on the live bed");
        Assert.AreEqual(1, shell.SelectedIndex);
        Assert.AreEqual("Nurse N001", shell.AccountName);

        var pages = new object[] { ward, _overview, alarms, controls, logs, settings };
        for (var i = 0; i < pages.Length; i++)
        {
            shell.SelectedIndex = i;
            Assert.AreSame(pages[i], shell.CurrentPage);
        }

        shell.LogoutCommand.Execute(null);
        Assert.AreEqual(-1, shell.SelectedIndex);
        Assert.AreEqual("Logout", ((PlaceholderViewModel)shell.CurrentPage).Title);

        shell.SelectedIndex = 1;
        Assert.AreSame(_overview, shell.CurrentPage);
    }
}
