using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NeuroGuard.App.ViewModels;
using NeuroGuard.App.Views;
using NeuroGuard.Core.Devices;
using NeuroGuard.Core.Messaging;

namespace NeuroGuard.Tests;

/// <summary>
/// Drives the real Overview view with mouse clicks; the ViewModel tests call RequestModeCommand directly and
/// never open the chip's menu. Headless always draws popups in-window, so the macOS z-order bug itself
/// (fixed by OverlayPopups in Program) can only be checked by running the app.
/// </summary>
[TestClass]
public class ModeSelectorViewTests
{
    private static HeadlessUnitTestSession _session = null!;

    /// <summary>Headless app with the real styles and fonts.</summary>
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<NeuroGuard.App.App>().UseSkia().WithInterFont()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });

    [ClassInitialize]
    public static void Start(TestContext _) => _session = HeadlessUnitTestSession.StartNew(typeof(ModeSelectorViewTests));

    [ClassCleanup]
    public static void Stop() => _session.Dispose();

    [TestMethod]
    public void ClickingChip_ThenAcute_OpensConfirmation_AndConfirmPublishesModeChange()
    {
        _session.Dispatch(() =>
        {
            var bus = new MessageBus();
            var changes = new List<ModeChangeMessage>();
            bus.Subscribe<ModeChangeMessage>(changes.Add);
            using var vm = new OverviewViewModel(bus, Array.Empty<IDevice>(), new FixedClock(new DateTime(2026, 11, 20, 9, 0, 0)), a => a(), "N001");
            var window = new Window { Width = 1280, Height = 800, Content = new OverviewView { DataContext = vm } };
            window.Show();
            Dispatcher.UIThread.RunJobs();

            var chip = window.GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("chip"));
            Click(window, chip);
            var menu = (MenuFlyout)chip.Flyout!;
            Assert.IsTrue(menu.IsOpen, "clicking the chip opens the mode menu");

            var acute = menu.Items.OfType<MenuItem>().Single(i => (string?)i.Header == "Acute");
            Assert.IsTrue(acute.IsEffectivelyVisible && acute.Bounds.Height > 0, "menu items are rendered");
            Click(window, acute);
            Assert.IsTrue(vm.HasPending, "choosing a mode asks for confirmation");
            Assert.AreEqual("Critical", vm.Mode, "mode does not change before confirming");

            vm.Pending!.ConfirmCommand.Execute(null);
            Assert.AreEqual("Acute", vm.Mode);
            Assert.AreEqual(1, changes.Count);
            Assert.AreEqual(("Critical", "Acute", "N001"), (changes[0].OldMode, changes[0].NewMode, changes[0].NurseId));
            window.Close();
        }, CancellationToken.None).GetAwaiter().GetResult();
    }

    private static void Click(Window window, Visual target)
    {
        // Hit testing uses the last rendered frame: render once so a just-opened menu can be clicked.
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        var p = target.TranslatePoint(new Point(target.Bounds.Width / 2, target.Bounds.Height / 2), window)!.Value;
        window.MouseDown(p, MouseButton.Left);
        window.MouseUp(p, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }
}
