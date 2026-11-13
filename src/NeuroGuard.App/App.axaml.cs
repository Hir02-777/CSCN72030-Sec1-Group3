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
    private const string PatientId = "P003"; // Bed 3
    private const string NurseId = "N001"; // until login exists
    private static readonly TimeSpan ReadInterval = TimeSpan.FromSeconds(1);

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
            IDevice[] devices =
            {
                new HeartRateMonitor("HR-01", PatientId, Path.Combine(baseDir, "data", "heart_rate.csv"), bus, onWarning: warn),
                new BloodPressureMonitor("BP-01", PatientId, Path.Combine(baseDir, "data", "blood_pressure.csv"), bus, onWarning: warn),
                new PulseOximeter("OX-01", PatientId, Path.Combine(baseDir, "data", "spo2.csv"), bus, onWarning: warn),
            };

            var overview = new OverviewViewModel(bus, devices, SystemClock.Instance, a => Dispatcher.UIThread.Post(a), NurseId);
            var clockTimer = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Normal, (_, _) => overview.Tick());
            var window = new MainWindow { DataContext = new MainWindowViewModel(overview, NurseId) };
            window.Opened += (_, _) => { foreach (var d in devices) d.Start(ReadInterval); };
            desktop.MainWindow = window;
            desktop.Exit += (_, _) =>
            {
                foreach (var d in devices) d.Stop();
                clockTimer.Stop();
                overview.Dispose();
                alertManager.Dispose();
                logger.Dispose();
            };
        }

        base.OnFrameworkInitializationCompleted();
    }
}
