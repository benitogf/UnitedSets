using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;

namespace UnitedSets.UI.AppWindows;

partial class MainWindow
{
    DispatcherQueueTimer? saveSizeTimer;

    void SetupWindowSize()
    {
        // First, because the size depends on the scale of the display
        if (Settings.WindowPosition.Value is { } position && IsReachable(position))
            AppWindow.Move(new(position.X, position.Y));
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
            if (e.DidSizeChange || e.DidPositionChange || e.DidPresenterChange)
                // Moving and resizing raise this continuously. Starting the timer again postpones it.
                saveSizeTimer.Start();
        };
    }

    /// <summary>Whether the tabs are on a display. It could have been turned off since the last time.</summary>
    static bool IsReachable(PointInt position)
    {
        const int width = 300, height = 30;
        var area = DisplayArea.GetFromRect(new(position.X, position.Y, width, height), DisplayAreaFallback.None)?.WorkArea;
        return area is { } display && position.Y >= display.Y - height && position.Y + height <= display.Y + display.Height;
    }

    void SaveWindowSize()
    {
        saveSizeTimer?.Stop();
        if (AppWindow.Presenter is not OverlappedPresenter presenter || presenter.State is OverlappedPresenterState.Minimized) return;
        var isMaximized = presenter.State is OverlappedPresenterState.Maximized;
        Settings.StartMaximized.Value = isMaximized;
        if (isMaximized) return;
        Settings.WindowPosition.Value = new PointInt(AppWindow.Position.X, AppWindow.Position.Y);
        var scale = Win32Window.CurrentDisplay.ScaleFactor / 100d;
        Settings.InitialWindowSize.Value = new SizeInt((int)Math.Round(AppWindow.Size.Width / scale), (int)Math.Round(AppWindow.Size.Height / scale));
    }
}