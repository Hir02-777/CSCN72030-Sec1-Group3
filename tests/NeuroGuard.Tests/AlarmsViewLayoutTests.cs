using Avalonia;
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

namespace NeuroGuard.Tests;

/// <summary>
/// The Alarms table keeps every action inside its card: banner-sized buttons when the card is wide enough,
/// one "Actions" menu per row when it is not.
/// </summary>
[TestClass]
public class AlarmsViewLayoutTests
{
    private static HeadlessUnitTestSession _session = null!;

    [ClassInitialize]
    public static void Start(TestContext _) => _session = HeadlessUnitTestSession.StartNew(typeof(ModeSelectorViewTests));

    [ClassCleanup]
    public static void Stop() => _session.Dispose();

    private static IReadOnlyList<IDevice> Devices(MessageBus bus, FixedClock clock) =>
        new DeviceFactory(bus, clock).CreateAll(Path.Combine(AppContext.BaseDirectory, "data", "devices.json"));

    private static void PublishAlarms(MessageBus bus, FixedClock clock)
    {
        for (var i = 0; i < 6; i++)
            bus.Publish(new AlarmMessage(Guid.NewGuid(), "HR-01", "P003", 135, "above 130", i % 2 == 0 ? AlarmSeverity.Alarm : AlarmSeverity.Warning,
                AlarmState.Active, null, clock.Now.AddSeconds(i),
                $"Heart rate 135 bpm, above the 130 bpm limit for this monitoring mode, check the patient (#{i})", "AlertManager"));
    }

    private static double Right(Visual v, Visual relativeTo) => v.TranslatePoint(new Point(v.Bounds.Width, 0), relativeTo)!.Value.X;

    [DataTestMethod]
    [DataRow(1280, 800, true, DisplayName = "default window: buttons")]
    [DataRow(1200, 760, false, DisplayName = "minimum window: menu")]
    public void Actions_FitInsideTheCard_InTheShell(int width, int height, bool inline)
    {
        _session.Dispatch(() =>
        {
            var bus = new MessageBus();
            var clock = new FixedClock(new DateTime(2026, 12, 9, 9, 0, 0));
            var devices = Devices(bus, clock);
            using var overview = new OverviewViewModel(bus, devices, clock, a => a(), "N001");
            using var alarmsPage = new AlarmsViewModel(bus, devices, clock, a => a(), "N001");
            using var controls = new ControlsViewModel(bus, devices, clock, a => a(), "N001");
            using var logs = new LogsViewModel(bus, devices, a => a());
            using var settings = new SettingsViewModel(bus, DeviceFactory.ReadConfig(Path.Combine(AppContext.BaseDirectory, "data", "devices.json")),
                devices, "N001", a => a(), null, "test");
            var shell = new MainWindowViewModel(overview, alarmsPage, controls, logs, settings, "N001") { SelectedIndex = 1 };
            PublishAlarms(bus, clock);
            var window = new MainWindow { Width = width, Height = height, DataContext = shell };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout(); // the width class set during the first layout needs a second pass
            try
            {
                var view = window.GetVisualDescendants().OfType<AlarmsView>().First();
                var card = view.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("card"));
                var contentRight = card.Bounds.Width - card.Padding.Right;
                var panels = card.GetVisualDescendants().OfType<StackPanel>().Where(p => p.Classes.Contains("inlineActions")).ToList();
                var menus = card.GetVisualDescendants().OfType<Panel>().Where(p => p.Classes.Contains("menuActions")).ToList();
                var shown = inline ? (IEnumerable<Control>)panels : menus;
                var widest = shown.Max(p => Right(p, card));
                var sizes = $"card {card.Bounds.Width:0}, content right {contentRight:0}, actions right {widest:0}";

                Assert.AreEqual(6, panels.Count);
                Assert.AreEqual(!inline, card.Classes.Contains("narrow"), sizes);
                Assert.IsTrue(shown.All(p => p.IsEffectivelyVisible), $"inline buttons or menu shown ({sizes})");
                Assert.IsTrue(widest <= contentRight + 0.5, $"actions stay inside the card padding ({sizes})");
                var acknowledge = panels[0].Children.OfType<Button>().Last();
                Assert.AreEqual(new Thickness(16, 8), acknowledge.Padding, "same size as the banner buttons");
            }
            finally { window.Close(); foreach (var d in devices) (d as IDisposable)?.Dispose(); }
        }, CancellationToken.None).GetAwaiter().GetResult();
    }

    [DataTestMethod]
    [DataRow(1048, true, DisplayName = "card at the threshold: buttons")]
    [DataRow(860, false, DisplayName = "narrow card: menu")]
    public void NarrowCard_ShowsOneActionsMenu_ThatSendsTheAction(int width, bool inline)
    {
        _session.Dispatch(() =>
        {
            var bus = new MessageBus();
            var clock = new FixedClock(new DateTime(2026, 12, 9, 9, 0, 0));
            var devices = Devices(bus, clock);
            using var page = new AlarmsViewModel(bus, devices, clock, a => a(), "N001");
            PublishAlarms(bus, clock);
            var sent = new List<ControlCommand>();
            bus.Subscribe<ControlCommand>(sent.Add);
            var window = new Window { Width = width, Height = 700, Content = new AlarmsView { DataContext = page } };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout(); // the width class set during the first layout needs a second pass
            try
            {
                var card = window.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("card"));
                var contentRight = card.Bounds.Width - card.Padding.Right;
                var menus = card.GetVisualDescendants().OfType<Panel>().Where(p => p.Classes.Contains("menuActions")).ToList();
                var inlinePanels = card.GetVisualDescendants().OfType<StackPanel>().Where(p => p.Classes.Contains("inlineActions")).ToList();
                var shown = inline ? (IEnumerable<Control>)inlinePanels : menus;
                var sizes = $"card {card.Bounds.Width:0}, content right {contentRight:0}, actions right {shown.Max(p => Right(p, card)):0}";
                Assert.AreEqual(!inline, card.Classes.Contains("narrow"), sizes);
                Assert.IsTrue(inlinePanels.All(p => p.IsEffectivelyVisible == inline) && menus.All(p => p.IsEffectivelyVisible != inline), sizes);
                Assert.IsTrue(shown.All(p => Right(p, card) <= contentRight + 0.5), $"actions stay inside the card ({sizes})");
                if (inline) return;

                var menuButton = menus[0].Children.OfType<Button>().Single();
                menuButton.Flyout!.ShowAt(menuButton);
                Dispatcher.UIThread.RunJobs();
                var items = ((MenuFlyout)menuButton.Flyout).Items.OfType<MenuItem>().ToList();
                CollectionAssert.AreEqual(new[] { "Silence 2 min", "Escalate", "Acknowledge" }, items.Select(i => (string)i.Header!).ToList());
                Assert.IsNotNull(items[2].Command, "menu items reach the page commands");
                items[2].Command!.Execute(items[2].CommandParameter);
                Assert.AreEqual("Acknowledge", sent.Single().Setting);
                Assert.AreEqual(page.Rows[0].AlarmId.ToString(), sent.Single().NewValue);
            }
            finally { window.Close(); foreach (var d in devices) (d as IDisposable)?.Dispose(); }
        }, CancellationToken.None).GetAwaiter().GetResult();
    }
}
