using System.Threading;
using System.Windows;
using WindowsOpenCanvas.Configuration;
using WindowsOpenCanvas.Core;
using WindowsOpenCanvas.UI;

namespace WindowsOpenCanvas;

public partial class App : System.Windows.Application
{
    private Mutex? _singleInstanceMutex;
    private OpenCanvasManager? _manager;
    private TrayIconManager? _tray;
    private MainWindow? _mainWindow;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstanceMutex = new Mutex(true, "WindowsOpenCanvas_SingleInstance_Mutex", out bool createdNew);
        if (!createdNew)
        {
            System.Windows.MessageBox.Show(
                "Fiynd Canvas is already running in the system tray.",
                "Fiynd Canvas",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            Shutdown();
            return;
        }

        var settingsService = new SettingsService();
        _manager = new OpenCanvasManager(Dispatcher, settingsService);
        _manager.Start();

        _tray = new TrayIconManager(_manager, ShowSettingsWindow, ExitApplication);
        SessionEnding += (_, _) => _manager?.RestoreAllWindows();

        bool startMinimized = e.Args.Any(a => string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase));
        if (!startMinimized)
        {
            ShowSettingsWindow();
        }
    }

    private void ShowSettingsWindow()
    {
        if (_manager == null) return;

        if (_mainWindow == null)
        {
            _mainWindow = new MainWindow(_manager, ExitApplication);
        }

        _mainWindow.Show();
        if (_mainWindow.WindowState == WindowState.Minimized)
            _mainWindow.WindowState = WindowState.Normal;
        _mainWindow.Activate();
    }

    private void ExitApplication()
    {
        if (_manager != null)
        {
            _manager.RestoreAllWindows();
            _manager.Dispose();
            _manager = null;
        }

        _tray?.Dispose();
        _tray = null;

        _mainWindow?.ForceClose();
        _singleInstanceMutex?.ReleaseMutex();
        _singleInstanceMutex?.Dispose();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _manager?.RestoreAllWindows();
        _manager?.Dispose();
        _tray?.Dispose();
        base.OnExit(e);
    }
}
