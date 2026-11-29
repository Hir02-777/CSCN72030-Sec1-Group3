using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NeuroGuard.App;
using NeuroGuard.App.Controls;
using NeuroGuard.App.ViewModels;
using NeuroGuard.Core.Messaging;
using NeuroGuard.Devices;

namespace NeuroGuard.Tests;

/// <summary>
/// Lays out the real main window with every shipped device at the default window size (1280×800) and checks
/// that the Overview fits without scrolling, the vitals tiles fill their card and the trend chart keeps its room.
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
    [DataRow(1280, 800)]
    public void Overview_FitsOneScreen_WithSevenTiles(int width, int height)
    {
        _session.Dispatch(() =>
        {
            var bus = new MessageBus();
            var clock = new FixedClock(new DateTime(2026, 11, 20, 9, 0, 0));
            var devices = new DeviceFactory(bus, clock).CreateAll(Path.Combine(AppContext.BaseDirectory, "data", "devices.json"));
            using var overview = new OverviewViewModel(bus, devices, clock, a => a(), "N001");
            using var controls = new ControlsViewModel(bus, devices, clock, a => a(), "N001");
            var window = new MainWindow { Width = width, Height = height, DataContext = new MainWindowViewModel(overview, controls, "N001") };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            try
            {
                var scroll = window.GetVisualDescendants().OfType<ScrollViewer>().First(s => s.FindAncestorOfType<App.Views.OverviewView>() is not null);
                var chart = window.GetVisualDescendants().OfType<TrendChart>().Single();
                var cards = window.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("card")).ToList();
                var vitals = cards[0];
                var tiles = vitals.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("row")).ToList();
                var lastTileBottom = tiles.Max(t => t.TranslatePoint(new Point(0, t.Bounds.Height), vitals)!.Value.Y);
                var sizes = $"content {scroll.Extent.Height:0} / viewport {scroll.Viewport.Height:0}, chart {chart.Bounds.Height:0}, " +
                    $"vitals card {vitals.Bounds.Height:0} / last tile bottom {lastTileBottom:0}";

                Assert.IsTrue(scroll.Extent.Height <= scroll.Viewport.Height + 0.5, $"no scrolling at {width}×{height} ({sizes})");
                Assert.IsTrue(chart.Bounds.Height >= chart.MinHeight, $"trend chart keeps its minimum height, so axis labels do not overlap ({sizes})");
                Assert.IsTrue(vitals.Bounds.Height - vitals.Padding.Bottom - lastTileBottom <= 1, $"tiles fill the vitals card ({sizes})");
            }
            finally { window.Close(); foreach (var d in devices) (d as IDisposable)?.Dispose(); }
        }, CancellationToken.None).GetAwaiter().GetResult();
    }
}
