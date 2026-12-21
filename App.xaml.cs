using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using OurDock.Services;

namespace OurDock;

public partial class App : System.Windows.Application
{
    private static Mutex? _singleInstanceMutex;
    private bool _ownsMutex;

    public static void ReleaseSingleInstanceMutexStatic()
    {
        if (_singleInstanceMutex is null) return;
        try { _singleInstanceMutex.ReleaseMutex(); } catch { }
        _singleInstanceMutex.Dispose();
        _singleInstanceMutex = null;
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        _singleInstanceMutex = new Mutex(true, @"Local\OurDock_SingleInstance_Mutex", out _ownsMutex);
        if (!_ownsMutex)
        {
            _singleInstanceMutex.Dispose();
            _singleInstanceMutex = null;
            Shutdown();
            return;
        }

        var cfg = ConfigManager.Load();
        LogService.VerboseEnabled = cfg.EnableDebugLogging;
        LogService.Info("App", $"OurDock starting (OS={Environment.OSVersion}, Debug={cfg.EnableDebugLogging})");
        ConfigManager.Saved += TelegramBotService.StartOrReload;
        TelegramBotService.StartOrReload(cfg);

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
        base.OnStartup(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        ConfigManager.Saved -= TelegramBotService.StartOrReload;
        TelegramBotService.Stop();
        LogService.Info("App", $"OurDock exiting (code={e.ApplicationExitCode})");
        if (_ownsMutex && _singleInstanceMutex is not null)
        {
            try { _singleInstanceMutex.ReleaseMutex(); } catch { }
            _singleInstanceMutex.Dispose();
            _singleInstanceMutex = null;
        }
        base.OnExit(e);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        LogService.Error("Dispatcher", "Unhandled UI exception", e.Exception);
        e.Handled = true;
    }

    private static void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception ex)
            LogService.Error("AppDomain", $"Unhandled exception (IsTerminating={e.IsTerminating})", ex);
    }

    private static void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        LogService.Error("TaskScheduler", "Unobserved task exception", e.Exception);
        e.SetObserved();
    }
}
