using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;

namespace UnitedSets.UI.AppWindows;

partial class MainWindow
{
    DispatcherQueueTimer? saveSizeTimer;

    void SetupWindowSize()
    {
        var size = Settings.InitialWindowSize.Value;
        if (size is { } value)
            WinUIEx.WindowExtensions.SetWindowSize(this, value.Width, value.Height);
        if (Settings.StartMaximized.Value && AppWindow.Presenter is OverlappedPresenter presenter)
            presenter.Maximize();

        saveSizeTimer = DispatcherQueue.CreateTimer();
        saveSizeTimer.Interval = TimeSpan.FromMilliseconds(500);
        saveSizeTimer.IsRepeating = false;
        saveSizeTimer.Tick += (_, _) => SaveWindowSize();
        AppWindow.Changed += (_, e) =>
        {
            if (e.DidSizeChange || e.DidPresenterChange)
                // Resizing raises this continuously. Starting the timer again postpones it.
                saveSizeTimer.Start();
        };
    }

    void SaveWindowSize()
    {
        saveSizeTimer?.Stop();
        if (AppWindow.Presenter is not OverlappedPresenter presenter || presenter.State is OverlappedPresenterState.Minimized) return;
        var isMaximized = presenter.State is OverlappedPresenterState.Maximized;
        Settings.StartMaximized.Value = isMaximized;
        if (isMaximized) return;
        var scale = Win32Window.CurrentDisplay.ScaleFactor / 100d;
        Settings.InitialWindowSize.Value = new SizeInt((int)Math.Round(AppWindow.Size.Width / scale), (int)Math.Round(AppWindow.Size.Height / scale));
    }
}