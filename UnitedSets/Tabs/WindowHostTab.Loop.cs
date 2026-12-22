using WindowHoster;

namespace UnitedSets.Tabs;

partial class WindowHostTab
{
    long nextIconCheck;
    public override void UpdateStatusLoop()
    {
        if (WindowEx.ForegroundWindow == Window)
            UIDispatcher?.TryEnqueue(CheckForeground);
        // One window that stopped responding must not hold up the other tabs
        if (HostLog.IsNotResponding(Window.Handle)) return;
        if (_Title != DefaultTitle)
        {
            _Title = DefaultTitle;
            UIDispatcher?.TryEnqueue(() => InvokePropertyChanged(nameof(DefaultTitle)));
            if (string.IsNullOrWhiteSpace(CustomTitle))
                UIDispatcher?.TryEnqueue(() => TitleChanged());
        }
        // Every question wakes the window up, and icons hardly ever change
        if (Environment.TickCount64 < nextIconCheck) return;
        nextIconCheck = Environment.TickCount64 + 15_000;
        var icon = Window.LargeIcon;
        if (icon == default) icon = Window.SmallIcon;
        if (_Icon != icon)
        {
            _Icon = icon;
            UIDispatcher?.TryEnqueue(UpdateAppIcon);
        }
    }
}
