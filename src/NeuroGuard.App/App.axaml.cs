using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using NeuroGuard.App.ViewModels;
using NeuroGuard.Core.Devices;
using NeuroGuard.Core.Messaging;
using NeuroGuard.Core.Time;
using NeuroGuard.Data;
using NeuroGuard.Devices;
using NeuroGuard.Monitoring;

namespace NeuroGuard.App;

/// <summary>Avalonia application and composition root: creates the bus and every component on it.</summary>
public partial class App : Application
{
    private const string NurseId = "N001"; // until login exists

    /// <inheritdoc />
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    /// <inheritdoc />
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var baseDir = AppContext.BaseDirectory;
            var bus = new MessageBus();
            bus.HandlerFailed += (ex, message) => Console.Error.WriteLine($"Handler failed for {message.GetType().Name}: {ex.Message}");

            var logger = new DatabaseLogger(bus, Path.Combine(baseDir, "neuroguard.db"));
            var alertManager = new AlertManager(bus);
            Action<string> warn = Console.Error.WriteLine;
            var devices = new DeviceFactory(bus, SystemClock.Instance, warn).CreateAll(Path.Combine(baseDir, "data", "devices.json"));

            var session = new MonitoringSession(bus, devices, alertManager);
            var overview = new OverviewViewModel(bus, devices, SystemClock.Instance, a => Dispatcher.UIThread.Post(a), NurseId);
            var clockTimer = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Normal, (_, _) => overview.Tick());
            var controls = new ControlsViewModel(bus, devices, SystemClock.Instance, a => Dispatcher.UIThread.Post(a), NurseId);
            var window = new MainWindow { DataContext = new MainWindowViewModel(overview, controls, NurseId) };
            window.Opened += (_, _) => { foreach (var d in devices) d.Start(MonitoringModes.Default.ReadInterval); };
            desktop.MainWindow = window;
            desktop.Exit += (_, _) =>
            {
                session.Dispose();
                foreach (var d in devices) { d.Stop(); (d as IDisposable)?.Dispose(); }
                clockTimer.Stop();
                overview.Dispose();
                controls.Dispose();
                alertManager.Dispose();
                logger.Dispose();
            };
        }

        base.OnFrameworkInitializationCompleted();
    }
}
