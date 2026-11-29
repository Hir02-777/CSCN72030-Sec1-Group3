using NeuroGuard.App.ViewModels;
using NeuroGuard.Core.Devices;
using NeuroGuard.Core.Messaging;
using NeuroGuard.Devices;

namespace NeuroGuard.Tests;

/// <summary>Controls page (confirmation flow, rejected commands), alarm bar actions and the mode selector.</summary>
[TestClass]
public class Sprint2ViewModelTests
{
    private static readonly DateTime T = new(2026, 11, 18, 9, 30, 0);

    private readonly MessageBus _bus = new();
    private readonly FixedClock _clock = new(T);
    private readonly List<ControlCommand> _commands = new();
    private readonly List<AlarmMessage> _alarms = new();
    private SmartBed _bed = null!;
    private HandFunctionAssessor _hand = null!;
    private AlarmSystem _alarmSystem = null!;
    private IDevice[] _devices = null!;
    private ControlsViewModel _controls = null!;
    private OverviewViewModel _overview = null!;

    [TestInitialize]
    public void Init()
    {
        _bed = new SmartBed("BED-01", "P003", new[] { "s,angle", "0,30" }, _bus, _clock);
        _hand = new HandFunctionAssessor("HFA-01", "P003", new[] { "s,score", "0,42" }, _bus, _clock);
        _alarmSystem = new AlarmSystem("ALM-01", "P003", _bus, _clock);
        _bed.ReadNext();
        _devices = new IDevice[] { _bed, _hand, _alarmSystem };
        _controls = new ControlsViewModel(_bus, _devices, _clock, a => a(), "N001");
        _overview = new OverviewViewModel(_bus, _devices, _clock, a => a(), "N001");
        _bus.Subscribe<ControlCommand>(_commands.Add);
        _bus.Subscribe<AlarmMessage>(_alarms.Add);
    }

    [TestCleanup]
    public void Cleanup()
    {
        _controls.Dispose();
        _overview.Dispose();
        foreach (var d in _devices) ((IDisposable)d).Dispose();
    }

    private AlarmMessage Raise(AlarmSeverity severity = AlarmSeverity.Alarm, string source = "AlertManager", string reason = "Heart rate 135 bpm, above 130")
    {
        var alarm = new AlarmMessage(Guid.NewGuid(), "HR-01", "P003", 135, "above 130", severity, AlarmState.Active, null,
            _clock.Now, reason, source);
        _bus.Publish(alarm);
        _alarms.Clear();
        return alarm;
    }

    // ---- Controls: initial state ----

    [TestMethod]
    public void Cards_StartFromTheDevicesCurrentSettings()
    {
        Assert.AreEqual(30, _controls.SmartBed.Value);
        Assert.AreEqual("Current: 30 °", _controls.SmartBed.AppliedText);
        Assert.AreEqual(120, _controls.HandSchedule.Value);
        Assert.AreEqual(5, _controls.Cards.Count);
        Assert.IsFalse(_controls.SmartBed.ApplyCommand.CanExecute(null), "nothing to apply yet");
        Assert.IsFalse(_controls.SmartBed.IsPlaceholder);
        Assert.IsTrue(new[] { _controls.InfusionRate, _controls.OxygenFlow, _controls.RoomLights }.All(c => c.IsPlaceholder));
    }

    [TestMethod]
    public void OxygenCard_UsesTheValve_WhenItIsAttached()
    {
        using var valve = new OxygenValve("O2-01", "P003", new[] { "s,flow", "0,3" }, _bus, _clock);
        valve.ReadNext();
        using var controls = new ControlsViewModel(_bus, new IDevice[] { valve }, _clock, a => a(), "N001");
        var card = controls.OxygenFlow;
        Assert.IsFalse(card.IsPlaceholder);
        Assert.AreEqual((OxygenValve.FlowSetting, 3.0), (card.Setting, card.AppliedValue));

        _bus.Publish(new ControlCommand("O2-01", OxygenValve.FlowSetting, "3", "16", "N001", _clock.Now));
        StringAssert.StartsWith(card.Error, "Command rejected – FlowLitresPerMinute must be 0–15 L/min");

        _bus.Publish(new ControlCommand("O2-01", OxygenValve.FlowSetting, "3", "5", "N001", _clock.Now));
        Assert.AreEqual(5.0, valve.FlowRate);
        Assert.AreEqual(5.0, card.AppliedValue, "card follows the valve's reading");
    }

    // ---- Controls: confirmation flow ----

    [TestMethod]
    public void RiskyChange_OpensDialogWithOldAndNew_AndSendsNothingYet()
    {
        _controls.SmartBed.Value = 10;
        Assert.IsTrue(_controls.SmartBed.ApplyCommand.CanExecute(null));
        _controls.SmartBed.ApplyCommand.Execute(null);

        Assert.IsTrue(_controls.HasPending);
        var dialog = _controls.Pending!;
        Assert.AreEqual("Confirm change", dialog.Title);
        Assert.AreEqual("Smart Bed – head angle (BED-01)", dialog.Subject);
        Assert.AreEqual("30 ° → 10 °", dialog.ChangeText);
        Assert.AreEqual("Sent as Nurse N001", dialog.Note);
        Assert.AreEqual(0, _commands.Count);
        Assert.AreEqual(30, _bed.HeadAngle);
    }

    [TestMethod]
    public void Confirm_PublishesTheControlCommand_AndClosesTheDialog()
    {
        _controls.SmartBed.Value = 10;
        _controls.SmartBed.ApplyCommand.Execute(null);
        _controls.Pending!.ConfirmCommand.Execute(null);

        Assert.IsFalse(_controls.HasPending);
        Assert.AreEqual(new ControlCommand("BED-01", "HeadAngleDegrees", "30", "10", "N001", T), _commands.Single());
        Assert.AreEqual(10, _bed.HeadAngle);
        Assert.AreEqual(10, _controls.SmartBed.AppliedValue);
        Assert.IsFalse(_controls.SmartBed.HasError);
    }

    [TestMethod]
    public void Cancel_SendsNothing_AndPutsTheSliderBack()
    {
        _controls.SmartBed.Value = 10;
        _controls.SmartBed.ApplyCommand.Execute(null);
        _controls.Pending!.CancelCommand.Execute(null);

        Assert.IsFalse(_controls.HasPending);
        Assert.AreEqual(0, _commands.Count);
        Assert.AreEqual(30, _controls.SmartBed.Value);
        Assert.AreEqual(30, _bed.HeadAngle);
    }

    [DataTestMethod]
    [DataRow(35.0, false)] // 5° is below the 10° risky step
    [DataRow(25.0, false)]
    [DataRow(40.0, true)]  // 10° needs confirmation
    [DataRow(0.0, true)]
    public void OnlyRiskyChanges_AskForConfirmation(double target, bool asks)
    {
        _controls.SmartBed.Value = target;
        _controls.SmartBed.ApplyCommand.Execute(null);

        Assert.AreEqual(asks, _controls.HasPending);
        Assert.AreEqual(asks ? 0 : 1, _commands.Count);
    }

    [TestMethod]
    public void PlaceholderControls_AlwaysOrNeverConfirm_AndSendOnTheBus()
    {
        _controls.InfusionRate.Value = 55; // any IV change is risky
        _controls.InfusionRate.ApplyCommand.Execute(null);
        Assert.AreEqual("50 mL/h → 55 mL/h", _controls.Pending!.ChangeText);
        _controls.Pending.ConfirmCommand.Execute(null);
        Assert.AreEqual(new ControlCommand("IV-01", "RateMlPerHour", "50", "55", "N001", T), _commands.Single());
        Assert.IsFalse(_controls.InfusionRate.HasError, "no device answers yet, so no error");

        _controls.RoomLights.Value = 0; // lights never ask
        _controls.RoomLights.ApplyCommand.Execute(null);
        Assert.IsFalse(_controls.HasPending);
        Assert.AreEqual("LIGHT-01", _commands.Last().DeviceId);
    }

    // ---- Controls: rejected commands ----

    [TestMethod]
    public void RejectedCommand_ShowsInlineError_AndRevertsTheCard()
    {
        _controls.HandSchedule.Value = 30;
        _controls.HandSchedule.ApplyCommand.Execute(null); // 90 min change: not risky, sent at once

        Assert.AreEqual("30", _commands.Single().NewValue);
        Assert.IsTrue(_controls.HandSchedule.HasError);
        Assert.AreEqual("Command rejected – TestScheduleMinutes must be 60–480 minutes (got \"30\")", _controls.HandSchedule.Error);
        Assert.AreEqual(120, _controls.HandSchedule.AppliedValue);
        Assert.AreEqual(120, _controls.HandSchedule.Value);
        Assert.AreEqual("120", _hand.GetSettings()[HandFunctionAssessor.ScheduleSetting]);
        Assert.IsFalse(_controls.SmartBed.HasError, "only the card that sent the command shows it");
    }

    [TestMethod]
    public void NextAcceptedCommand_ClearsTheError()
    {
        _controls.HandSchedule.Value = 30;
        _controls.HandSchedule.ApplyCommand.Execute(null);
        _controls.HandSchedule.Value = 180;
        _controls.HandSchedule.ApplyCommand.Execute(null);

        Assert.IsFalse(_controls.HandSchedule.HasError);
        Assert.AreEqual(180, _controls.HandSchedule.AppliedValue);
        Assert.AreEqual("180", _hand.GetSettings()[HandFunctionAssessor.ScheduleSetting]);
    }

    [TestMethod]
    public void RejectedCommand_RevertsEvenWhenTheAnswerArrivesLater()
    {
        // The app posts bus handlers to the UI thread, so the rejection lands after Apply has returned.
        var queue = new Queue<Action>();
        using var controls = new ControlsViewModel(_bus, _devices, _clock, queue.Enqueue, "N001");
        controls.HandSchedule.Value = 600;
        controls.HandSchedule.ApplyCommand.Execute(null);
        Assert.IsTrue(controls.HasPending, "480 min more is risky");
        controls.Pending!.ConfirmCommand.Execute(null);
        Assert.AreEqual(600, controls.HandSchedule.AppliedValue, "optimistic until the answer arrives");

        while (queue.Count > 0) queue.Dequeue()();
        Assert.AreEqual(120, controls.HandSchedule.AppliedValue);
        Assert.AreEqual(120, controls.HandSchedule.Value);
        StringAssert.Contains(controls.HandSchedule.Error, "got \"600\"");
    }

    [TestMethod]
    public void BedReadings_MoveTheSlider_UnlessTheNurseIsEditingIt()
    {
        _bus.Publish(new DeviceReading("BED-01", "SmartBed", "P003", T, 20, "°"));
        Assert.AreEqual((20.0, 20.0), (_controls.SmartBed.Value, _controls.SmartBed.AppliedValue));

        _controls.SmartBed.Value = 40;
        _bus.Publish(new DeviceReading("BED-01", "SmartBed", "P003", T, 25, "°"));
        Assert.AreEqual((40.0, 25.0), (_controls.SmartBed.Value, _controls.SmartBed.AppliedValue));
    }

    // ---- Alarm bar actions ----

    [TestMethod]
    public void NoBanner_AllActionsDisabled()
    {
        Assert.IsFalse(_overview.HasBanner);
        Assert.IsFalse(_overview.AcknowledgeCommand.CanExecute(null));
        Assert.IsFalse(_overview.SilenceCommand.CanExecute(null));
        Assert.IsFalse(_overview.EscalateCommand.CanExecute(null));
    }

    [TestMethod]
    public void Silence_KeepsTheBanner_ThenResumesAfterTwoMinutes()
    {
        var alarm = Raise();
        Assert.IsTrue(_overview.SilenceCommand.CanExecute(null));
        _overview.SilenceCommand.Execute(null);

        Assert.AreEqual(new ControlCommand("ALM-01", "Silence", "Active", alarm.AlarmId.ToString(), "N001", T), _commands.Single());
        Assert.IsTrue(_overview.HasBanner, "a silenced alarm still needs action");
        Assert.AreEqual("ALARM · Silenced by N001 (2 min)", _overview.BannerAlarm!.StateText);
        Assert.IsFalse(_overview.SilenceCommand.CanExecute(null));
        Assert.IsTrue(_overview.EscalateCommand.CanExecute(null));
        Assert.IsTrue(_overview.AcknowledgeCommand.CanExecute(null));

        _clock.Now = T.AddMinutes(2);
        _alarmSystem.ReadNext();
        Assert.AreEqual("ALARM · Active", _overview.BannerAlarm!.StateText);
        Assert.IsTrue(_overview.SilenceCommand.CanExecute(null));
    }

    [TestMethod]
    public void Escalate_HighlightsTheAlarm_AndPutsItFirstInTheBanner()
    {
        var older = Raise(AlarmSeverity.Warning, reason: "older warning");
        _overview.EscalateCommand.Execute(null);
        _clock.Now = T.AddSeconds(5);
        Raise(AlarmSeverity.Alarm, reason: "newer alarm");

        Assert.AreEqual(older.AlarmId, _overview.BannerAlarm!.AlarmId, "escalated beats a newer, more severe alarm");
        Assert.IsTrue(_overview.BannerAlarm.IsEscalated);
        Assert.AreEqual("Warning · ESCALATED by N001", _overview.BannerAlarm.StateText);
        Assert.IsTrue(_overview.Alarms.Single(a => a.AlarmId == older.AlarmId).IsEscalated);
        Assert.IsFalse(_overview.SilenceCommand.CanExecute(null));
        Assert.IsFalse(_overview.EscalateCommand.CanExecute(null));
    }

    [TestMethod]
    public void AcknowledgeAfterEscalate_HidesTheAlarmFromTheBanner()
    {
        Raise();
        _overview.EscalateCommand.Execute(null);
        _overview.AcknowledgeCommand.Execute(null);

        Assert.IsFalse(_overview.HasBanner);
        Assert.AreEqual("ALARM · Acknowledged by N001", _overview.Alarms.Single().StateText);
        CollectionAssert.AreEqual(new[] { "Escalate", "Acknowledge" }, _commands.Select(c => c.Setting).ToArray());
    }

    [TestMethod]
    public void AcknowledgingADeviceEvent_ClearsIt()
    {
        Raise(AlarmSeverity.Warning, source: "HFA-01", reason: "Hand score dropped from 42 to 30 blocks/min");
        _overview.AcknowledgeCommand.Execute(null);

        var item = _overview.Alarms.Single();
        Assert.IsTrue(item.IsCleared);
        Assert.AreEqual("Warning · Cleared (acknowledged by N001)", item.StateText);
        Assert.AreEqual(T, item.Ended);
    }

    [TestMethod]
    public void BannerOrder_ActiveBeforeSilenced()
    {
        var first = Raise(reason: "first");
        _overview.SilenceCommand.Execute(null);
        _clock.Now = T.AddSeconds(1);
        var second = Raise(AlarmSeverity.Warning, reason: "second");

        Assert.AreEqual(second.AlarmId, _overview.BannerAlarm!.AlarmId);
        Assert.AreNotEqual(first.AlarmId, second.AlarmId);
    }

    [TestMethod]
    public void ClearedAlarm_StaysCleared_WhenALateActionArrives()
    {
        var alarm = Raise();
        _bus.Publish(alarm with { State = AlarmState.Cleared });
        _bus.Publish(alarm with { State = AlarmState.Escalated, NurseId = "N001", Source = "AlarmSystem" });

        Assert.IsTrue(_overview.Alarms.Single().IsCleared);
        Assert.IsFalse(_overview.HasBanner);
    }

    // ---- Mode selector ----

    [TestMethod]
    public void ModeChange_AsksFirst_ThenPublishesTheMessage()
    {
        var modes = new List<ModeChangeMessage>();
        _bus.Subscribe<ModeChangeMessage>(modes.Add);

        _overview.RequestModeCommand.Execute("Stable");
        Assert.AreEqual("Change monitoring mode", _overview.Pending!.Title);
        Assert.AreEqual("Critical → Stable", _overview.Pending.ChangeText);
        Assert.AreEqual(0, modes.Count);
        Assert.AreEqual("Critical", _overview.Mode);

        _overview.Pending.ConfirmCommand.Execute(null);
        Assert.IsFalse(_overview.HasPending);
        Assert.AreEqual(new ModeChangeMessage("P003", "Critical", "Stable", "N001", T), modes.Single());
        Assert.AreEqual("Stable", _overview.Mode);
        Assert.IsTrue(_overview.ModeIsStable);
    }

    [TestMethod]
    public void ModeChange_Cancel_KeepsTheMode()
    {
        var modes = new List<ModeChangeMessage>();
        _bus.Subscribe<ModeChangeMessage>(modes.Add);

        _overview.RequestModeCommand.Execute("Acute");
        _overview.Pending!.CancelCommand.Execute(null);

        Assert.IsFalse(_overview.HasPending);
        Assert.AreEqual(0, modes.Count);
        Assert.AreEqual("Critical", _overview.Mode);
    }

    [DataTestMethod]
    [DataRow("Critical")] // already the mode
    [DataRow("Turbo")]    // not a mode
    public void ModeChange_SameOrUnknownMode_DoesNothing(string mode)
    {
        _overview.RequestModeCommand.Execute(mode);
        Assert.IsFalse(_overview.HasPending);
    }

    // ---- New vital tiles ----

    [TestMethod]
    public void NewTiles_ShowTheirReadings_MotionAsAWord()
    {
        var motion = new MotionSensor("MOT-01", "P003", new[] { "s,state", "0,2" }, _bus);
        var cbf = new CerebralBloodFlowSensor("CBF-01", "P003", new[] { "s,i", "0,0.82" }, _bus);
        using var overview = new OverviewViewModel(_bus, new IDevice[] { motion, cbf, _hand }, _clock, a => a(), "N001");

        motion.ReadNext();
        cbf.ReadNext();
        _hand.ReadNext();

        Assert.AreEqual("Bed exit", overview.Motion!.ValueText);
        Assert.AreEqual("", overview.Motion.Unit, "the word needs no unit");
        Assert.AreEqual("0.82", overview.CerebralBloodFlow!.ValueText);
        Assert.AreEqual("index", overview.CerebralBloodFlow.Unit);
        Assert.AreEqual("42", overview.HandFunction!.ValueText);
        Assert.AreEqual("blocks/min", overview.HandFunction.Unit);
    }
}
