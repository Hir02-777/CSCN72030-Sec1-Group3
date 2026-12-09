using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NeuroGuard.App;
using NeuroGuard.App.Controls;
using NeuroGuard.App.ViewModels;
using NeuroGuard.App.Views;
using NeuroGuard.Core.Messaging;
using NeuroGuard.Devices;

namespace NeuroGuard.Tests;

/// <summary>
/// Lays out the real main window with every shipped device at the default window size (1280×800) and checks
/// that the whole Overview fits on screen, the vitals tiles fill their card, the trend chart stays inside its card
/// and a long alarm list scrolls inside the Alarm Timeline instead of growing the page.
/// </summary>
[TestClass]
public class OverviewLayoutViewTests
{
    private static HeadlessUnitTestSession _session = null!;

    [ClassInitialize]
    public static void Start(TestContext _) => _session = HeadlessUnitTestSession.StartNew(typeof(ModeSelectorViewTests));

    [ClassCleanup]
    public static void Stop() => _session.Dispose();

    [DataTestMethod]
    [DataRow(1280, 800, 0, DisplayName = "no alarms")]
    [DataRow(1280, 800, 30, DisplayName = "30 alarms, banner showing")]
    public void Overview_FitsOneScreen(int width, int height, int alarms)
    {
        _session.Dispatch(() =>
        {
            var bus = new MessageBus();
            var clock = new FixedClock(new DateTime(2026, 11, 20, 9, 0, 0));
            var devices = new DeviceFactory(bus, clock).CreateAll(Path.Combine(AppContext.BaseDirectory, "data", "devices.json"));
            using var overview = new OverviewViewModel(bus, devices, clock, a => a(), "N001");
            using var alarmsPage = new AlarmsViewModel(bus, devices, clock, a => a(), "N001");
            using var controls = new ControlsViewModel(bus, devices, clock, a => a(), "N001");
            using var logs = new LogsViewModel(bus, devices, a => a());
            using var settings = new SettingsViewModel(bus, DeviceFactory.ReadConfig(Path.Combine(AppContext.BaseDirectory, "data", "devices.json")),
                devices, "N001", a => a(), null, "test");
            var shell = new MainWindowViewModel(overview, alarmsPage, controls, logs, settings, "N001");
            for (var i = 0; i < alarms; i++)
                bus.Publish(new AlarmMessage(Guid.NewGuid(), "HR-01", "P003", 135, "above 130", AlarmSeverity.Alarm, AlarmState.Active,
                    null, clock.Now, $"Heart rate 135 bpm, above 130 (#{i})", "AlertManager"));
            var window = new MainWindow { Width = width, Height = height, DataContext = shell };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            try
            {
                var page = window.GetVisualDescendants().OfType<OverviewView>().Single();
                var chart = page.GetVisualDescendants().OfType<TrendChart>().Single();
                var cards = page.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("card")).ToList();
                var vitals = cards[0];
                var trend = chart.FindAncestorOfType<Border>()!;
                var timeline = cards.Last();
                var timelineScroll = timeline.GetVisualDescendants().OfType<ScrollViewer>().Single();
                double Bottom(Visual v) => v.TranslatePoint(new Point(0, v.Bounds.Height), page)!.Value.Y;
                var tiles = vitals.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("row")).ToList();
                var lastTileBottom = tiles.Max(Bottom) - vitals.TranslatePoint(default, page)!.Value.Y;
                var sizes = $"page {page.Bounds.Height:0}, trend bottom {Bottom(trend):0}, timeline bottom {Bottom(timeline):0}, " +
                    $"chart {chart.Bounds.Height:0} in card {trend.Bounds.Height:0}, vitals card {vitals.Bounds.Height:0} / last tile {lastTileBottom:0}, " +
                    $"timeline list {timelineScroll.Extent.Height:0} / {timelineScroll.Viewport.Height:0}";

                Assert.IsFalse(page.GetVisualDescendants().OfType<ScrollViewer>().Any(s => s != timelineScroll), $"no page scrolling ({sizes})");
                Assert.IsTrue(Bottom(trend) <= page.Bounds.Height && Bottom(timeline) <= page.Bounds.Height, $"bottom row fits on screen ({sizes})");
                Assert.IsTrue(chart.Bounds.Height >= chart.MinHeight && chart.Bounds.Height < trend.Bounds.Height,
                    $"chart keeps its minimum height and stays inside its card, so labels do not overlap ({sizes})");
                Assert.IsTrue(vitals.Bounds.Height - vitals.Padding.Bottom - lastTileBottom <= 1, $"tiles fill the vitals card ({sizes})");
                if (alarms > 0)
                {
                    Assert.IsTrue(overview.HasBanner, "banner is showing");
                    Assert.IsTrue(timelineScroll.Extent.Height > timelineScroll.Viewport.Height, $"long alarm list scrolls inside its card ({sizes})");
                }

                // Every sidebar page shows its real view; the Alarms and Logs tables stay inside the window and scroll in their card.
                var expected = new[] { typeof(OverviewView), typeof(AlarmsView), typeof(ControlsView), typeof(LogsView), typeof(SettingsView) };
                for (var index = 0; index < expected.Length; index++)
                {
                    shell.SelectedIndex = index;
                    Dispatcher.UIThread.RunJobs();
                    var view = window.GetVisualDescendants().OfType<UserControl>().First(v => v.GetType().Namespace == typeof(OverviewView).Namespace); // outermost: pages may nest a ConfirmDialog
                    Assert.AreEqual(expected[index], view.GetType());
                    if (view is AlarmsView or LogsView)
                    {
                        var card = view.GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("card"));
                        var cardBottom = card.TranslatePoint(new Point(0, card.Bounds.Height), view)!.Value.Y;
                        Assert.IsTrue(cardBottom <= view.Bounds.Height, $"{view.GetType().Name} card ends inside the window ({cardBottom:0} / {view.Bounds.Height:0})");
                    }
                }
                Assert.AreEqual(alarms, alarmsPage.Rows.Count);
            }
            finally { window.Close(); foreach (var d in devices) (d as IDisposable)?.Dispose(); }
        }, CancellationToken.None).GetAwaiter().GetResult();
    }
}
