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

    long activatedByHostAt = -10_000;
    public void NoteActivatedByHost() => activatedByHostAt = Environment.TickCount64;

    private void AttemptToSelectTab()
    {
        UIDispatcher.TryEnqueue(() =>
        {
            if (loadingView is not null) return;
            // Busy games take the focus long after we gave it to them. The user can be in another tab by then.
            if (Environment.TickCount64 - activatedByHostAt < 2000 && UnitedSetsApp.Current.SelectedTab is (WindowHostTab or TerminalTab) and { } selected && selected != this)
            {
                HostLog.Write("tab", $"hwnd=0x{Window.Handle:X} became the active window too late, going back to {selected.GetType().Name}");
                UnitedSetsApp.Current.ReturnFocusToSelectedTab();
                return;
            }
            _ = KeepHostBehindAsync();
            if (UnitedSetsApp.Current.SelectedTab == this) return;
            HostLog.Write("tab", $"hwnd=0x{Window.Handle:X} became the active window, selecting its tab");
            UnitedSetsApp.Current.SelectedTab = this;
        });
    }

    bool isKeepingHostBehind, failedToPlaceHost;
    // Activating the app only brings its own window to the front, not ours around it. We hear about that before
    // it happens: games come to the front when they handle the message, which can take a second. So placing our
    // window once is not enough, because the game would still be further back.
    async Task KeepHostBehindAsync()
    {
        if (isKeepingHostBehind) return;
        isKeepingHostBehind = true;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (clock.ElapsedMilliseconds < 4000 && WindowEx.ForegroundWindow == Window)
        {
            EnsureHostIsBehind();
            await Task.Delay(clock.ElapsedMilliseconds < 1500 ? 16 : 100);
        }
        isKeepingHostBehind = false;
    }
    void EnsureHostIsBehind()
    {
        var host = UnitedSetsApp.Current.MainWindow.Win32Window;
        if (loadingView is not null || HostDrag.IsActive || host.IsMinimized || !host.IsVisible) return;
        if (WindowAccess.IsDirectlyBehind(host, Window, IsInAnotherTab)) return;
        WindowAccess.PlaceBehind(host, Window);
        var corrected = WindowAccess.IsDirectlyBehind(host, Window, IsInAnotherTab);
        if (corrected || !failedToPlaceHost)
            HostLog.Write("tab", $"hwnd=0x{Window.Handle:X} came to the front without our window, corrected={corrected}");
        failedToPlaceHost = !corrected;
    }
    /// <summary>For what does not raise an event, or was too late to be noticed.</summary>
    void CheckForeground()
    {
        if (WindowEx.ForegroundWindow != Window) return;
        if (UnitedSetsApp.Current.SelectedTab == this)
            EnsureHostIsBehind();
        else if (Environment.TickCount64 - activatedByHostAt > 2000 &&
            (UnitedSetsApp.Current.SelectedTab is not WindowHostTab selected || Environment.TickCount64 - selected.activatedByHostAt > 2000))
            AttemptToSelectTab();
    }
    bool IsInAnotherTab(nint window) => UnitedSetsApp.Current.Tabs.Any(x => x != this && x.Windows.Any(y => y.Handle == window));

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
    /// <summary>
    /// Puts the app at its place behind our window and waits until it can be shown. Games stay black off screen,
    /// and for up to a second after they come back.
    /// </summary>
    public async Task PrepareBehindAsync()
    {
        var host = UnitedSetsApp.Current.MainWindow.Win32Window;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        // Starting apps bring themselves to the front, so once is not always enough
        var behindInARow = 0;
        while (clock.ElapsedMilliseconds < 3000 && Window.IsValid && behindInARow < 3)
        {
            if (WindowAccess.IsBehind(Window, host))
                behindInARow++;
            else
            {
                behindInARow = 0;
                await Task.WhenAny(Task.Run(() => WindowAccess.PlaceBehind(Window, host)), Task.Delay(1000));
            }
            await Task.Delay(15);
        }
        RegisteredWindow.Reveal();
        while (clock.ElapsedMilliseconds < 4000 && Window.IsValid && !RegisteredWindow.IsAway && !Window.Bounds.IntersectsWith(host.Bounds))
            await Task.Delay(15);
        await WindowContent.WaitUntilDrawnAsync(Window, TimeSpan.FromSeconds(3));
    }
    public void FinishLoading()
    {
        loadingView = null;
        RegisteredWindow.Reveal();
    }

    /// <param name="launching">The tab to take over from.</param>
    /// <param name="concealed">Whether the window is hidden until the app has started.</param>
    public static WindowHostTab? Create(WindowEx newWindow, LaunchingTab? launching = null, bool concealed = false)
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
        var registeredWindow = PostProcessingRegisteredWindow.Register(newWindow, concealed: concealed);
        if (registeredWindow is null)
            return null;
        var tab = new WindowHostTab(registeredWindow, UnitedSetsApp.Current.DispatcherQueue, newWindow, Constants.IsAltTabVisible)
        {
            loadingView = concealed ? launching?.LoadingView : null,
            launchedFrom = launching,
            _IconBmpImg = launching?.Icon
        };
        if (launching is not null)
        {
            tab.LaunchedApp = launching.LaunchedApp;
            tab.Appearance = launching.Appearance;
        }
        if (concealed)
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
