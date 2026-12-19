using System.Windows;
using System.Windows.Threading;
using CastDeck.Services;
using CastDeck.ViewModels;
using CastDeck.Views;

namespace CastDeck;

public partial class App : Application
{
    private Mutex? _instanceMutex;
    private MainViewModel? _viewModel;
    private AdbClient? _adb;
    private LogService? _log;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var createdNew = false;
        try
        {
            _instanceMutex = new Mutex(initiallyOwned: true, @"Local\CastDeck.SingleInstance", out createdNew);
        }
        catch
        {
            createdNew = true;
        }

        if (!createdNew)
        {
            MessageBox.Show(
                "CastDeck is already running. Switch to the existing window.",
                "CastDeck",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            Shutdown();
            return;
        }

        DispatcherUnhandledException += OnDispatcherUnhandledException;

        try
        {
            var demo = string.Equals(Environment.GetEnvironmentVariable("CASTDECK_DEMO"), "1", StringComparison.Ordinal);
            var paths = demo
                ? new AppPaths(Path.Combine(Path.GetTempPath(), "CastDeck-demo"))
                : new AppPaths();
            paths.EnsureCreated();

            var log = new LogService(paths.LogFile);
            _log = log;

            AdbClient? adb = null;
            if (!demo)
            {
                var adbPath = AdbProvisioner.EnsureExtracted(paths, log);
                if (!string.IsNullOrEmpty(adbPath))
                {
                    adb = new AdbClient(adbPath, log);
                }
            }

            _adb = adb;
            var store = new LocalStore(paths, log);
            var discovery = new DiscoveryService(log);
            var viewModel = new MainViewModel(adb, store, log, discovery, paths, new NullWatchPartyBackend());

            if (demo)
            {
                viewModel.LoadDemoData();
                var section = Environment.GetEnvironmentVariable("CASTDECK_DEMO_SECTION");
                if (!string.IsNullOrWhiteSpace(section) && Enum.TryParse<AppSection>(section, true, out var parsed))
                {
                    viewModel.SetSection(parsed);
                }
            }

            _viewModel = viewModel;
            var window = new MainWindow { DataContext = viewModel };
            MainWindow = window;
            window.Show();

            _ = viewModel.StartAsync();
        }
        catch (Exception ex)
        {
            _log?.Error($"CastDeck could not start: {ex.Message}");
            MessageBox.Show(
                $"CastDeck couldn't start.\n\n{ex.Message}",
                "CastDeck",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _viewModel?.Cancel();
        try
        {
            if (_adb is not null)
            {
                // Stop the private ADB server so no background process is left behind.
                Task.Run(() => _adb.KillServerAsync()).Wait(TimeSpan.FromSeconds(3));
            }
        }
        catch
        {
            // Shutdown must never block exit.
        }

        _instanceMutex?.Dispose();
        base.OnExit(e);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        try
        {
            _log?.Error($"Unexpected error: {e.Exception.Message}");
            _viewModel?.ShowBanner($"Something went wrong: {e.Exception.Message}", Models.BannerKind.Error);
        }
        catch
        {
            // Ignore secondary failures while reporting.
        }

        e.Handled = true;
    }
}
