using System.Reflection;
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

            var dbPath = Path.Combine(baseDir, "neuroguard.db");
            var logger = new DatabaseLogger(bus, dbPath);
            var history = new DatabaseHistory(dbPath); // read-only; pages load earlier sessions from it
            var alertManager = new AlertManager(bus);
            Action<string> warn = Console.Error.WriteLine;
            var configPath = Path.Combine(baseDir, "data", "devices.json");
            var devices = new DeviceFactory(bus, SystemClock.Instance, warn).CreateAll(configPath);
            var version = Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "dev";
            Action<Action> post = a => Dispatcher.UIThread.Post(a);

            // Applies the mode (limits with the scenario rules, read interval, reminder schedule) now and on every ModeChangeMessage.
            var session = new MonitoringSession(bus, devices, alertManager);
            // Pages are created before the devices start, so history holds earlier sessions only and this session comes from the bus.
            var overview = new OverviewViewModel(bus, devices, SystemClock.Instance, post, NurseId);
            var clockTimer = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Normal, (_, _) => overview.Tick());
            var alarms = new AlarmsViewModel(bus, devices, SystemClock.Instance, post, NurseId, history);
            var controls = new ControlsViewModel(bus, devices, SystemClock.Instance, post, NurseId);
            var logs = new LogsViewModel(bus, devices, post, history);
            var settings = new SettingsViewModel(bus, DeviceFactory.ReadConfig(configPath), devices, NurseId, post, history, version);
            var ward = new WardViewModel(bus, DeviceFactory.ReadBeds(configPath), devices, post);
            var window = new MainWindow { DataContext = new MainWindowViewModel(ward, overview, alarms, controls, logs, settings, NurseId) };
            window.Opened += (_, _) => { foreach (var d in devices) d.Start(MonitoringModes.Default.ReadInterval); };
            desktop.MainWindow = window;
            desktop.Exit += (_, _) =>
            {
                session.Dispose();
                foreach (var d in devices) { d.Stop(); (d as IDisposable)?.Dispose(); }
                clockTimer.Stop();
                ward.Dispose();
                overview.Dispose();
                alarms.Dispose();
                controls.Dispose();
                logs.Dispose();
                settings.Dispose();
                alertManager.Dispose();
                logger.Dispose();
            };
        }

        base.OnFrameworkInitializationCompleted();
    }
}
