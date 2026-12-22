using WindowHoster;

namespace UnitedSets.Tabs;

partial class WindowHostTab
{
    public override void UpdateStatusLoop()
    {
        // One window that stopped responding must not hold up the other tabs
        if (HostLog.IsNotResponding(Window.Handle)) return;
        if (_Title != DefaultTitle)
        {
            _Title = DefaultTitle;
            UIDispatcher?.TryEnqueue(() => InvokePropertyChanged(nameof(DefaultTitle)));
            if (!string.IsNullOrWhiteSpace(CustomTitle))
                UIDispatcher?.TryEnqueue(() => TitleChanged());
        }
        var icon = Window.LargeIcon;
        if (icon == default) icon = Window.SmallIcon;
        if (_Icon != icon)
        {
            _Icon = icon;
            UIDispatcher?.TryEnqueue(UpdateAppIcon);
        }
    }
}
