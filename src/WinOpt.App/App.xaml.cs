using System.IO;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using WinOpt.App.Orchestration;
using WinOpt.App.Services;
using WinOpt.App.ViewModels;
using WinOpt.App.Views;
using WinOpt.Benchmarks;
using WinOpt.Benchmarks.Implementations;
using WinOpt.Core.Abstractions;
using WinOpt.Core.Tuning;
using WinOpt.Infrastructure.Generation;
using WinOpt.Infrastructure.Hardware;
using WinOpt.Infrastructure.Network;
using WinOpt.Infrastructure.Power;
using WinOpt.Infrastructure.Tunables;
using WinOpt.Monitoring;
using WinOpt.Gaming;
using WinOpt.Gaming.PerGame;
using WinOpt.Gaming.Tunables;
using WinOpt.Gaming.Tweaks;
using WinOpt.Gaming.Tweaks.Advanced;
using WinOpt.Gaming.Tweaks.Debloat;
using WinOpt.Gaming.Tweaks.Filesystem;
using WinOpt.Gaming.Tweaks.Graphics;
using WinOpt.Gaming.Tweaks.Latency;

namespace WinOpt.App;

public partial class App : Application
{
    private IHost? _host;
    public static IServiceProvider Services => ((App)Current)._host!.Services;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _host = Host.CreateDefaultBuilder()
            .ConfigureLogging(lb =>
            {
                lb.ClearProviders();
                lb.AddDebug();
                lb.AddSimpleConsole(o => { o.SingleLine = true; o.TimestampFormat = "HH:mm:ss "; });
                lb.SetMinimumLevel(LogLevel.Information);
            })
            .ConfigureServices((_, services) =>
            {
                // Infrastructure services
                services.AddSingleton<IPowerCfg, PowerCfgRunner>();
                services.AddSingleton<IPowerPlanService, PowerPlanService>();
                services.AddSingleton<IPlanBackupService, PlanBackupService>();
                services.AddSingleton<IHardwareAnalyzer, WmiHardwareAnalyzer>();
                services.AddSingleton<IPlanGenerator, AdaptivePlanGenerator>();
                services.AddSingleton<PlanApplicationService>();

                // UI services
                services.AddSingleton<IDialogService, WpfDialogService>();

                // Benchmarks
                services.AddSingleton<BenchmarkRunner>();
                services.AddSingleton<BenchmarkHistory>();
                services.AddSingleton<IBenchmark, CpuSingleCoreBenchmark>();
                services.AddSingleton<IBenchmark, CpuMultiCoreBenchmark>();
                services.AddSingleton<IBenchmark, MemoryBandwidthBenchmark>();
                services.AddSingleton<IBenchmark, StorageRandom4kBenchmark>();
                services.AddSingleton<IBenchmark, SchedulerJitterBenchmark>();

                // Monitoring (singleton — keeps state across page navigations)
                services.AddSingleton<IMonitoringService, MonitoringService>();

                // Gaming tweaks
                services.AddSingleton<Win32PrioritySeparationTweak>();
                services.AddSingleton<IGamingTweak>(sp => sp.GetRequiredService<Win32PrioritySeparationTweak>());
                services.AddSingleton<IGamingTweak, SystemResponsivenessTweak>();
                services.AddSingleton<IGamingTweak, NetworkThrottlingIndexTweak>();
                services.AddSingleton<IGamingTweak, GamesTaskProfileTweak>();
                services.AddSingleton<IGamingTweak, PowerThrottlingOffTweak>();
                services.AddSingleton<IGamingTweak, TdrDelayTweak>();
                services.AddSingleton<IGamingTweak, DisablePagingExecutiveTweak>();
                services.AddSingleton<IGamingTweak, MouseAccelerationTweak>();
                services.AddSingleton<IGamingTweak, GameBarDvrTweak>();
                services.AddSingleton<IGamingTweak, HwSchModeTweak>();

                // Windows debloat tweaks (services + registry)
                services.AddSingleton<IGamingTweak, DiagTrackServiceTweak>();
                services.AddSingleton<IGamingTweak, DmwappushServiceTweak>();
                services.AddSingleton<IGamingTweak, SysMainServiceTweak>();
                services.AddSingleton<IGamingTweak, WSearchServiceTweak>();
                services.AddSingleton<IGamingTweak, XblAuthManagerServiceTweak>();
                services.AddSingleton<IGamingTweak, XblGameSaveServiceTweak>();
                services.AddSingleton<IGamingTweak, TelemetryRegTweak>();
                services.AddSingleton<IGamingTweak, CortanaRegTweak>();
                services.AddSingleton<IGamingTweak, VisualEffectsPerfTweak>();
                services.AddSingleton<IGamingTweak, FullscreenOptimizationsGlobalTweak>();
                services.AddSingleton<IGamingTweak, GameModeAutoTweak>();
                services.AddSingleton<IGamingTweak, BackgroundAppsOffTweak>();

                // More services
                services.AddSingleton<IGamingTweak, SpoolerServiceTweak>();
                services.AddSingleton<IGamingTweak, ThemesServiceTweak>();
                services.AddSingleton<IGamingTweak, BluetoothServiceTweak>();
                services.AddSingleton<IGamingTweak, WerSvcServiceTweak>();
                services.AddSingleton<IGamingTweak, BitsServiceTweak>();
                services.AddSingleton<IGamingTweak, RemoteRegistryServiceTweak>();

                // Latency / scheduling
                services.AddSingleton<IGamingTweak, MouseDataQueueSizeTweak>();
                services.AddSingleton<IGamingTweak, KeyboardDataQueueSizeTweak>();
                services.AddSingleton<IGamingTweak, NoLazyModeTweak>();
                services.AddSingleton<IGamingTweak, UsbSelectiveSuspendOffTweak>();

                // Graphics
                services.AddSingleton<IGamingTweak, MultiPlaneOverlayDisableTweak>();
                services.AddSingleton<IGamingTweak, HwSchModeToggleTweak>();
                services.AddSingleton<IGamingTweak, GamesTaskExtendedTweak>();

                // Filesystem / cleanup
                services.AddSingleton<IGamingTweak, NtfsDisableLastAccessTweak>();
                services.AddSingleton<IGamingTweak, Ntfs8dot3DisableTweak>();
                services.AddSingleton<IGamingTweak, StorageSenseOffTweak>();

                // Advanced (mitigations)
                services.AddSingleton<IGamingTweak, MitigationsOffTweak>();

                // Per-game profile tweaks — one IGamingTweak per known game
                foreach (var profile in KnownGameProfiles.All)
                {
                    var captured = profile;
                    services.AddSingleton<IGamingTweak>(sp =>
                        new PerGameTweak(captured, sp.GetService<ILogger<PerGameTweak>>()));
                }

                services.AddSingleton<GamingBackupService>();
                services.AddSingleton<GamingOrchestrator>();

                // Cross-cutting orchestration + auto-tune
                services.AddSingleton<OneClickOptimizer>();
                services.AddSingleton<IBenchmarkProbe, ContentionProbe>();
                services.AddSingleton<AutoTuneEngine>();
                services.AddSingleton<MaximumOptimizer>();

                // Network adapter tuning
                services.AddSingleton<NetworkAdapterService>();

                // Tunables — registered as ITunable so MaximumOptimizer receives them via IEnumerable<ITunable>
                services.AddSingleton<ITunable, SystemResponsivenessTunable>();
                services.AddSingleton<ITunable, BoostModeTunable>();
                services.AddSingleton<ITunable, MinProcessorStateTunable>();

                // ViewModels
                services.AddSingleton<MainWindowViewModel>();
                services.AddTransient<DashboardViewModel>();
                services.AddTransient<HardwareViewModel>();
                services.AddTransient<PowerPlansViewModel>();
                services.AddTransient<GeneratorViewModel>();
                services.AddTransient<BackupsViewModel>();
                services.AddTransient<BenchmarksViewModel>();
                services.AddTransient<MonitoringViewModel>();
                services.AddTransient<GamingViewModel>();
                services.AddTransient<NetworkViewModel>();

                // Views
                services.AddSingleton<MainWindow>();
                services.AddTransient<DashboardPage>();
                services.AddTransient<HardwarePage>();
                services.AddTransient<PowerPlansPage>();
                services.AddTransient<GeneratorPage>();
                services.AddTransient<BackupsPage>();
                services.AddTransient<BenchmarksPage>();
                services.AddTransient<MonitoringPage>();
                services.AddTransient<GamingPage>();
                services.AddTransient<NetworkPage>();
            })
            .Build();

        await _host.StartAsync();

        var window = _host.Services.GetRequiredService<MainWindow>();
        window.Show();
    }

    protected override async void OnExit(ExitEventArgs e)
    {
        if (_host is not null)
        {
            await _host.StopAsync(TimeSpan.FromSeconds(2));
            _host.Dispose();
        }
        base.OnExit(e);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        var logger = _host?.Services.GetService<ILogger<App>>();
        logger?.LogError(e.Exception, "Unhandled dispatcher exception.");

        // Last-ditch crash log if logging is dead too.
        try
        {
            var dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinOpt", "Logs");
            Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir, "crash.log"),
                $"[{DateTimeOffset.Now:o}] {e.Exception}{Environment.NewLine}");
        }
        catch { /* swallow — we're already in the crash handler */ }

        MessageBox.Show(
            $"An unexpected error occurred:\n\n{e.Exception.Message}\n\nThe app will continue running.",
            "WinOpt — Error", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
