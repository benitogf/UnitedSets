using Microsoft.UI.Dispatching;
using UnitedSets.Apps;
using UnitedSets.Helpers;
using UnitedSets.PostProcessing;
using WindowHoster;
using WinWrapper;

namespace UnitedSets.Tabs;

public partial class WindowHostTab : TabBase
{
    Icon _Icon = default;
    string _Title;
	private readonly DispatcherQueue UIDispatcher;
	private WindowHostTab(RegisteredWindow Window, DispatcherQueue UIDispatcher, WindowEx WindowEx, bool IsTabSwitcherVisibile) : base(IsTabSwitcherVisibile)
    {
		this.UIDispatcher = UIDispatcher;

		this.Window = WindowEx;
		RegisteredWindow = Window;
		//RegisteredWindow.SetVisible(false);


		RegisteredWindow.BecomesInvalid += DoRemoveTab;
        RegisteredWindow.ShownByUser += AttemptToSelectTab;
        _Title = DefaultTitle;
        UpdateAppIcon();
    }

    private void AttemptToSelectTab()
    {
        UIDispatcher.TryEnqueue(() =>
        {
            // Activating the app only brings its own window to the front, not ours around it
            WindowAccess.PlaceBehind(UnitedSetsApp.Current.MainWindow.Win32Window, Window);
            if (UnitedSetsApp.Current.SelectedTab == this) return;
            HostLog.Write("tab", $"hwnd=0x{Window.Handle:X} became the active window, selecting its tab");
            UnitedSetsApp.Current.SelectedTab = this;
        });
    }

    public override Task CancelStartAsync()
    {
        HostLog.Write("launch", $"window=0x{Window.Handle:X} cancelled while starting");
        try { Window.OwnerProcess.GetDotNetProcess.Kill(); }
        catch (Exception e) { HostLog.Write("launch", $"could not end it: {e.Message}"); }
        DoRemoveTab();
        return Task.CompletedTask;
    }

    LaunchingTab? launchedFrom;
    LoadingView? loadingView;
    public override LoadingView? LoadingView => loadingView;
    /// <summary>
    /// Raised when the app has started and can be shown.
    /// </summary>
    public event Action? Started;

    async void RevealWhenStarted()
    {
        await RegisteredWindow.WaitUntilPlacedAsync();
        await WindowContent.WaitUntilDrawnAsync(Window, TimeSpan.FromSeconds(8));
        if (Started is { } started)
            started();
        else
            FinishLoading();
    }
    public void FinishLoading()
    {
        loadingView = null;
        RegisteredWindow.Reveal();
    }

    /// <param name="launching">The tab to take over from when the app has started. The window has to be concealed.</param>
    public static WindowHostTab? Create(WindowEx newWindow, LaunchingTab? launching = null)
    {
        if (!newWindow.IsValid)
            return null;
        newWindow = newWindow.Root;
        if (newWindow.Handle == IntPtr.Zero)
            return null;
        if (UnitedSetsApp.Current.AllUnitedSetsWindows.Contains(newWindow))
            return null;
        if (Constants.ShouldBeBlacklisted(newWindow))
            return null;
        // Check if United Sets has owner (United Sets in United Sets)
        if (UnitedSetsApp.Current.MainWindow.Win32Window.Root.Children.Any(x => x == newWindow))
            return null;
        if (UnitedSetsApp.Current.Tabs.ToArray().Any(x => x.Windows.Any(y => y == newWindow)))
            return null;
        if (WindowAccess.IsBlocked(newWindow))
        {
            UnitedSetsApp.Current.ShowMessage(
                $"Windows does not allow United Sets to move \"{newWindow.TitleText}\". It is probably running as administrator. Run United Sets as administrator to add it as a tab."
            );
            return null;
        }
        using var _ = HostLog.Measure("Add window", newWindow.Handle);
        var registeredWindow = PostProcessingRegisteredWindow.Register(newWindow, concealed: launching is not null);
        if (registeredWindow is null)
            return null;
        var tab = new WindowHostTab(registeredWindow, UnitedSetsApp.Current.DispatcherQueue, newWindow, Constants.IsAltTabVisible)
        {
            loadingView = launching?.LoadingView,
            launchedFrom = launching,
            _IconBmpImg = launching?.Icon
        };
        if (launching is not null)
            tab.RevealWhenStarted();
        return tab;
    }

    async void UpdateAppIcon()
    {
        // Asks the window for its icon, so it waits if the window is busy
        var icon = await Task.Run(() => Window.LargeIconAsBitmap ?? Window.SmallIconAsBitmap);
        if (icon is not null)
        {
            var oldIcon = _BitmapIcon;
            _IconBmpImg = await icon.ToXAMLBitmapImageAsync();
            _BitmapIcon = icon;
            launchedFrom?.RememberIcon(_IconBmpImg);
            OnIconChanged();
            oldIcon?.Dispose();
        }
    }
}
