using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NeuroGuard.App.ViewModels;
using NeuroGuard.App.Views;
using NeuroGuard.Core.Devices;
using NeuroGuard.Core.Messaging;
using NeuroGuard.Data;
using NeuroGuard.Devices;

namespace NeuroGuard.Tests;

/// <summary>US-10: the hand-function test reminder on the tile and in the alarm list, and recording the Box and Blocks score.</summary>
[TestClass]
public class HandScoreEntryTests
{
    private static readonly DateTime T0 = new(2026, 12, 14, 9, 0, 0);

    private readonly MessageBus _bus = new();
    private readonly FixedClock _clock = new(T0);
    private readonly List<DeviceReading> _readings = new();
    private readonly List<AlarmMessage> _alarms = new();
    private string _dbPath = null!;
    private DatabaseLogger _logger = null!;
    private HandFunctionAssessor _hand = null!;
    private AlarmSystem _alarmSystem = null!;
    private OverviewViewModel _overview = null!;
    private AlarmsViewModel _alarmsPage = null!;

    [TestInitialize]
    public void Init()
    {
        _dbPath = Path.Combine(Path.GetTempPath(), $"neuroguard-us10-{Guid.NewGuid():N}.db");
        _logger = new DatabaseLogger(_bus, _dbPath);
        _hand = new HandFunctionAssessor("HFA-01", "P003", new[] { "s,score", "0,42" }, _bus, _clock); // due every 120 min
        _alarmSystem = new AlarmSystem("ALM-01", "P003", _bus, _clock);
        var devices = new IDevice[] { _hand, _alarmSystem };
        _overview = new OverviewViewModel(_bus, devices, _clock, a => a(), "N001");
        _alarmsPage = new AlarmsViewModel(_bus, devices, _clock, a => a(), "N001");
        _bus.Subscribe<DeviceReading>(_readings.Add);
        _bus.Subscribe<AlarmMessage>(_alarms.Add);
    }

    [TestCleanup]
    public void Cleanup()
    {
        _alarmsPage.Dispose();
        _overview.Dispose();
        _alarmSystem.Dispose();
        _hand.Dispose();
        _logger.Dispose();
        foreach (var suffix in new[] { "", "-wal", "-shm" }) File.Delete(_dbPath + suffix);
    }

    private void ReadAt(int minutes)
    {
        _clock.Now = T0.AddMinutes(minutes);
        _hand.ReadNext();
    }

    private void Save(decimal score)
    {
        _overview.ScoreEntry = score;
        _overview.SaveScoreCommand.Execute(null);
    }

    // --- Reminder ---

    [TestMethod]
    public void TestDue_ShowsOnTheTileAndInTheAlarmList()
    {
        ReadAt(119);
        Assert.AreEqual(("Normal", false), (_overview.HandFunction!.StatusText, _overview.HandFunction.IsWarning));
        ReadAt(120);
        Assert.AreEqual(("Test due", true, false),
            (_overview.HandFunction.StatusText, _overview.HandFunction.IsWarning, _overview.HandFunction.IsNormal));
        Assert.AreEqual("Box and Blocks test due (every 120 min)", _overview.Alarms.Single().Reason);
        Assert.AreEqual("Box and Blocks test due (every 120 min)", _alarmsPage.Rows.Single().Reason);
    }

    [TestMethod]
    public void AcknowledgingTheReminder_KeepsTheTileDue_UntilTheScoreIsSaved()
    {
        ReadAt(120);
        _overview.AcknowledgeCommand.Execute(null);
        Assert.IsTrue(_alarmsPage.Rows.Single().IsCleared);
        Assert.AreEqual("Test due", _overview.HandFunction!.StatusText);
        var cleared = _alarmsPage.Rows.Single().ClearedText;

        _clock.Now = T0.AddMinutes(125);
        Save(45);
        Assert.AreEqual("Normal", _overview.HandFunction.StatusText);
        Assert.AreEqual(cleared, _alarmsPage.Rows.Single().ClearedText, "the alarm list keeps the time it was acknowledged");
    }

    [TestMethod]
    public void MissedTest_IsRemindedAgain_WithOneOpenReminder()
    {
        ReadAt(120);
        ReadAt(240);
        Assert.AreEqual(2, _alarmsPage.Rows.Count);
        Assert.AreEqual(1, _alarmsPage.Rows.Count(r => r.IsOpen));
        Assert.AreEqual("Test due", _overview.HandFunction!.StatusText);
    }

    // --- Record the score ---

    [TestMethod]
    public void SavingTheScore_EndsTheReminder_AndShowsItWithThePreviousScore()
    {
        ReadAt(120);
        _clock.Now = T0.AddMinutes(130);
        Save(45);
        var tile = _overview.HandFunction!;
        Assert.AreEqual(("45", "previous 42", "Normal"), (tile.ValueText, tile.PreviousText, tile.StatusText));
        Assert.IsTrue(_alarmsPage.Rows.Single().IsCleared);
        Assert.AreEqual(T0.AddMinutes(250), _hand.NextTestDue, "the next test is counted from this one");
        Assert.IsNull(_overview.ScoreEntry, "the entry is empty for the next test");
    }

    [TestMethod]
    public void SavedScore_IsNotOverwrittenByTheSimulatedCsv()
    {
        ReadAt(0);
        Save(45);
        ReadAt(1);
        Assert.AreEqual((45d, 42d), (_readings.Last().Value, _readings.Last().SecondaryValue));
        Assert.AreEqual(("45", "previous 42"), (_overview.HandFunction!.ValueText, _overview.HandFunction.PreviousText));
    }

    [TestMethod]
    public void SameScoreAgain_StillShowsThePreviousScore()
    {
        ReadAt(0);
        Assert.AreEqual("", _overview.HandFunction!.PreviousText);
        Save(42);
        Assert.AreEqual(("42", "previous 42"), (_overview.HandFunction.ValueText, _overview.HandFunction.PreviousText));
    }

    [TestMethod]
    public void SavedScore_IsInControlActions_WithOldValueNewValueAndNurse()
    {
        ReadAt(0);
        Save(45);
        Assert.AreEqual(new ControlCommand("HFA-01", HandFunctionAssessor.ScoreSetting, "42", "45", "N001", T0),
            new DatabaseHistory(_dbPath).ControlActions().Single());
    }

    [TestMethod]
    public void SavedScoreMoreThan10Lower_RaisesTheDropWarning()
    {
        ReadAt(120);
        Save(30);
        Assert.AreEqual("Hand score dropped from 42 to 30 blocks/min", _alarms.Last().Reason);
        Assert.AreEqual("Warning", _overview.HandFunction!.StatusText, "no longer due, but the drop needs attention");
    }

    [DataTestMethod]
    [DataRow("-1")]
    [DataRow("151")] // the test box holds 150 blocks
    [DataRow("45.5")]
    [DataRow("abc")]
    [DataRow("")]
    public void InvalidScore_IsRejected_AndTheTestStaysDue(string score)
    {
        ReadAt(120);
        _bus.Publish(new ControlCommand("HFA-01", HandFunctionAssessor.ScoreSetting, "42", score, "N001", _clock.Now));
        StringAssert.StartsWith(_alarms.Last().Reason, "command rejected: BoxAndBlocksScore must be a whole number 0–150");
        Assert.AreEqual(("42", "Test due"), (_overview.HandFunction!.ValueText, _overview.HandFunction.StatusText));
    }

    [TestMethod]
    public void Save_NeedsAScore()
    {
        Assert.IsFalse(_overview.SaveScoreCommand.CanExecute(null));
        _overview.ScoreEntry = 0; // zero blocks is a valid result
        Assert.IsTrue(_overview.SaveScoreCommand.CanExecute(null));
    }

    [TestMethod]
    public void OverviewView_TypeTheScoreAndSave() => HeadlessSession.Current.Dispatch(() =>
    {
        ReadAt(120);
        var window = new Window { Width = 1280, Height = 800, Content = new OverviewView { DataContext = _overview } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            var enter = window.GetVisualDescendants().OfType<Button>().SingleOrDefault(b => b.Content as string == "Enter score");
            Assert.IsNotNull(enter, "the tile has an Enter score button");
            enter.Flyout!.ShowAt(enter);
            Dispatcher.UIThread.RunJobs();
            var panel = (Control)((Flyout)enter.Flyout).Content!;
            var box = panel.GetVisualDescendants().OfType<NumericUpDown>().Single();
            box.GetVisualDescendants().OfType<TextBox>().Single().Text = "45"; // typed, focus still in the box
            Dispatcher.UIThread.RunJobs();
            var save = panel.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Save score");
            Assert.IsTrue(save.IsEffectivelyEnabled, "Save is enabled as soon as a score is typed");
            ((IInvokeProvider)ControlAutomationPeer.CreatePeerForElement(save)).Invoke(); // a real click
            Dispatcher.UIThread.RunJobs();
            Assert.IsFalse(enter.Flyout.IsOpen, "saving closes the entry");
            Assert.AreEqual(("45", "previous 42"), (_overview.HandFunction!.ValueText, _overview.HandFunction.PreviousText));
            var texts = window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();
            CollectionAssert.Contains(texts, "previous 42");
        }
        finally { window.Close(); }
    }, CancellationToken.None).GetAwaiter().GetResult();
}
