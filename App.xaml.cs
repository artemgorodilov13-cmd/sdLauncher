using System.Windows;

namespace GameLauncher;

public partial class App : Application
{
    private Mutex? _mutex;
    private EventWaitHandle? _showEvent;
    private MainWindow? _main;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        // Применяем тему до создания окон, чтобы MainWindow сразу стартовала в нужных цветах
        ThemeManager.Apply(ThemeManager.ThemeForToday());

        DispatcherUnhandledException += (_, args) =>
        {
            Log.Error("Необработанная ошибка в окне", args.Exception);
            MessageBox.Show(
                Loc.T("ErrUnhandled", args.Exception.Message, Log.FilePath),
                "SDLauncher", MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            Log.Error("Критическая ошибка", args.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            Log.Error("Ошибка в фоновой задаче", args.Exception);
            args.SetObserved();
        };

        _mutex = new Mutex(true, "SDLauncher_SingleInstance", out bool isNew);
        _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, "SDLauncher_ShowEvent");
        if (!isNew)
        {
            _showEvent.Set();
            Shutdown();
            return;
        }

        ThreadPool.RegisterWaitForSingleObject(
            _showEvent,
            (_, _) => Dispatcher.Invoke(() => _main?.ShowFromTray()),
            null, Timeout.Infinite, false);

        try
        {
            _main = new MainWindow();
        }
        catch (Exception ex)
        {
            Log.Error("Не удалось запустить лаунчер", ex);
            MessageBox.Show(
                Loc.T("ErrStartup", ex.Message, Log.FilePath),
                "SDLauncher", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown();
            return;
        }

        if (!e.Args.Contains("--tray")) _main.Show();
    }
}