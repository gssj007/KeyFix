using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using KeyFix.App.Services;
using KeyFix.App.UI;

namespace KeyFix.App;

public partial class App : Application
{
    private const string MutexName = @"Local\KeyFix.SingleInstance.v1";
    private const string ShowEventName = @"Local\KeyFix.ShowWindow.v1";
    private const string ExitEventName = @"Local\KeyFix.ExitForElevation.v1";

    private Mutex? _instanceMutex;
    private bool _ownsMutex;
    private EventWaitHandle? _showEvent;
    private EventWaitHandle? _exitEvent;
    private RegisteredWaitHandle? _showWait;
    private RegisteredWaitHandle? _exitWait;
    private AppLogger? _logger;
    private KeyFixController? _controller;
    private MainViewModel? _mainViewModel;
    private MainWindow? _mainWindow;
    private SettingsWindow? _settingsWindow;
    private TestWindow? _testWindow;
    private bool _exiting;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        string[] args = e.Args ?? Array.Empty<string>();
        if (!AcquireInstance(args))
        {
            Shutdown();
            return;
        }

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;

        var settingsService = new SettingsService();
        _logger = new AppLogger(settingsService.LogDirectory);
        _logger.Info($"Application startup. Args={string.Join(' ', args)}");

        try
        {
            var autostart = new AutostartService();
            var suggestions = new SuggestionService();
            _controller = new KeyFixController(settingsService, autostart, _logger, suggestions);
            _controller.ShowMainRequested += (_, _) => Dispatcher.BeginInvoke(ShowMainWindow);
            _controller.ShowSettingsRequested += (_, _) => Dispatcher.BeginInvoke(ShowSettingsWindow);
            _controller.RunAsAdminRequested += (_, _) => RelaunchElevated();
            _controller.ExitRequested += (_, _) => ExitApplication();
            _controller.Initialize();

            bool autostartLaunch = args.Contains("--autostart", StringComparer.OrdinalIgnoreCase);
            bool show = args.Contains("--show", StringComparer.OrdinalIgnoreCase) ||
                        (!autostartLaunch &&
                         (_controller.IsFirstRun
                             ? _controller.Settings.ShowMainWindowOnFirstRun
                             : !_controller.Settings.StartMinimized));

            if (show) ShowMainWindow();

            if (args.Contains("--settings", StringComparer.OrdinalIgnoreCase))
                Dispatcher.BeginInvoke(ShowSettingsWindow);
            if (args.Contains("--test", StringComparer.OrdinalIgnoreCase))
                Dispatcher.BeginInvoke(ShowTestWindow);
        }
        catch (Exception ex)
        {
            _logger.Error("Fatal startup error.", ex);
            MessageBox.Show(
                "KeyFix نتوانست راه‌اندازی شود. جزئیات در فایل گزارش ذخیره شد.\n\n" + ex.Message,
                "KeyFix", MessageBoxButton.OK, MessageBoxImage.Error,
                MessageBoxResult.OK, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
            ExitApplication();
        }
    }

    private bool AcquireInstance(string[] args)
    {
        _instanceMutex = new Mutex(false, MutexName);
        bool acquired;
        try
        {
            acquired = _instanceMutex.WaitOne(0);
        }
        catch (AbandonedMutexException)
        {
            acquired = true;
        }

        if (acquired)
        {
            _ownsMutex = true;
            _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
            _exitEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ExitEventName);
            _showWait = ThreadPool.RegisterWaitForSingleObject(
                _showEvent, (_, _) => Dispatcher.BeginInvoke(ShowMainWindow), null, Timeout.Infinite, false);
            _exitWait = ThreadPool.RegisterWaitForSingleObject(
                _exitEvent, (_, _) => Dispatcher.BeginInvoke(() => ExitApplication()), null, Timeout.Infinite, false);
            return true;
        }

        bool restartElevated = args.Contains("--restart-elevated", StringComparer.OrdinalIgnoreCase);
        if (restartElevated)
        {
            try
            {
                using var exitEvent = EventWaitHandle.OpenExisting(ExitEventName);
                exitEvent.Set();
            }
            catch
            {
                try
                {
                    using var created = new EventWaitHandle(false, EventResetMode.AutoReset, ExitEventName);
                    created.Set();
                }
                catch { /* ignored */ }
            }

            for (int i = 0; i < 60; i++)
            {
                try
                {
                    if (_instanceMutex.WaitOne(100))
                    {
                        _ownsMutex = true;
                        _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
                        _exitEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ExitEventName);
                        _showWait = ThreadPool.RegisterWaitForSingleObject(
                            _showEvent, (_, _) => Dispatcher.BeginInvoke(ShowMainWindow), null, Timeout.Infinite, false);
                        _exitWait = ThreadPool.RegisterWaitForSingleObject(
                            _exitEvent, (_, _) => Dispatcher.BeginInvoke(() => ExitApplication()), null, Timeout.Infinite, false);
                        return true;
                    }
                }
                catch (AbandonedMutexException)
                {
                    _ownsMutex = true;
                    return true;
                }
            }

            MessageBox.Show(
                "نمونه قبلی KeyFix بسته نشد. برنامه را دستی ببندید و دوباره اجرا کنید.",
                "KeyFix", MessageBoxButton.OK, MessageBoxImage.Warning,
                MessageBoxResult.OK, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
            return false;
        }

        try
        {
            using var showEvent = EventWaitHandle.OpenExisting(ShowEventName);
            showEvent.Set();
        }
        catch
        {
            // The first instance may still be initializing; it will show itself on first run.
        }

        return false;
    }

    private void ShowMainWindow()
    {
        if (_exiting || _controller is null) return;

        if (_mainWindow is null)
        {
            _mainViewModel = new MainViewModel(_controller, ShowSettingsWindow, ShowTestWindow);
            _mainWindow = new MainWindow(_mainViewModel);
            _mainWindow.Closed += (sender, _) =>
            {
                _mainWindow = null;
                _mainViewModel?.Dispose();
                _mainViewModel = null;
                if (ReferenceEquals(MainWindow, sender)) MainWindow = null;
            };
            MainWindow = _mainWindow;
        }

        _mainWindow.ShowAndActivate();
    }

    private void ShowSettingsWindow()
    {
        if (_controller is null || _exiting) return;

        if (_settingsWindow is { IsVisible: true })
        {
            _settingsWindow.Activate();
            return;
        }

        var window = new SettingsWindow(_controller);
        _settingsWindow = window;
        if (_mainWindow is { IsVisible: true }) window.Owner = _mainWindow;
        else window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(_settingsWindow, window)) _settingsWindow = null;
            _mainViewModel?.Refresh();
        };

        window.ShowDialog();
    }

    private void ShowTestWindow()
    {
        if (_controller is null || _exiting) return;

        if (_testWindow is { IsVisible: true })
        {
            _testWindow.Activate();
            return;
        }

        var window = new TestWindow(_controller);
        _testWindow = window;
        if (_mainWindow is { IsVisible: true }) window.Owner = _mainWindow;
        else window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(_testWindow, window)) _testWindow = null;
        };
        window.Show();
    }

    private void RelaunchElevated()
    {
        if (_exiting) return;
        try
        {
            string? exe = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exe))
            {
                _controller?.Logger.Warn("Cannot relaunch elevated: process path unavailable.");
                return;
            }

            var startInfo = new ProcessStartInfo
            {
                FileName = exe,
                Arguments = "--show --restart-elevated",
                UseShellExecute = true,
                Verb = "runas"
            };
            Process.Start(startInfo);
            // The elevated instance signals ExitEventName and waits for this process to release the mutex.
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            // User cancelled the UAC prompt; keep running normally.
        }
        catch (Exception ex)
        {
            _logger?.Error("Elevated relaunch failed.", ex);
            if (_controller is not null && _controller.Settings.NotificationsEnabled)
                _controller.ShowBalloon("KeyFix", "اجرای مجدد با دسترسی مدیر ناموفق بود.");
        }
    }

    private void ExitApplication()
    {
        if (_exiting) return;
        _exiting = true;

        try { _controller?.Dispose(); }
        catch (Exception ex) { _logger?.Error("Controller dispose failed.", ex); }
        _controller = null;

        try
        {
            _showWait?.Unregister(null);
            _exitWait?.Unregister(null);
        }
        catch { /* ignored */ }

        try
        {
            if (_settingsWindow is not null) { _settingsWindow.Close(); _settingsWindow = null; }
        }
        catch { /* ignored */ }

        try
        {
            if (_testWindow is not null) { _testWindow.Close(); _testWindow = null; }
        }
        catch { /* ignored */ }

        try
        {
            if (_mainWindow is not null)
            {
                _mainWindow.Close();
                _mainWindow = null;
            }
        }
        catch { /* ignored */ }

        ReleaseInstance();
        Shutdown();
    }

    private void ReleaseInstance()
    {
        try
        {
            if (_ownsMutex && _instanceMutex is not null)
            {
                _instanceMutex.ReleaseMutex();
                _ownsMutex = false;
            }
        }
        catch { /* ignored */ }

        try { _instanceMutex?.Dispose(); } catch { }
        _instanceMutex = null;

        try { _showEvent?.Dispose(); } catch { }
        _showEvent = null;
        try { _exitEvent?.Dispose(); } catch { }
        _exitEvent = null;
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        _logger?.Error("Unhandled dispatcher exception.", e.Exception);
        e.Handled = true;
        try
        {
            if (_controller is not null && _controller.Settings.NotificationsEnabled)
                _controller.ShowBalloon("KeyFix", "خطای غیرمنتظره‌ای رخ داد؛ برنامه فعال ماند.");
        }
        catch { /* ignored */ }
    }

    private void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        _logger?.Error("Unhandled domain exception.", e.ExceptionObject as Exception);
    }

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        _logger?.Error("Unobserved task exception.", e.Exception);
        e.SetObserved();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try { _controller?.Dispose(); } catch { }
        ReleaseInstance();
        base.OnExit(e);
    }
}
