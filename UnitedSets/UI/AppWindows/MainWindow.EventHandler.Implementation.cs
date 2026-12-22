using Microsoft.UI.Windowing;
using WinUIEx.Messaging;
using UnitedSets.Tabs;
using UnitedSets.UI.Popups;
using CommunityToolkit.Mvvm.Input;
using WinWrapper.Windowing;
using UnitedSets.Cells.Data;
using UnitedSets.PostProcessing;
using UnitedSets.Apps;
using UnitedSets.Helpers;
using UnitedSets.UI.Controls;
using WindowHoster;

namespace UnitedSets.UI.AppWindows;

/// <summary>
/// An empty window that can be used on its own or navigated to within a Frame.
/// </summary>
public sealed partial class MainWindow
{
    bool _shutdownStarted;
    [RelayCommand]
    public async Task ExportData()
    {
        var res = await ExportImportInputPage.ShowExportImport(true, this);
        if (res == null)
            return;
        UnitedSetsApp.Current.Configuration.PersistantService.ExportSettings(res.FullFilename!, res.OnlyExportNonDefault);
    }
    [CommunityToolkit.Mvvm.Input.RelayCommand]
    public async Task ImportData()
    {
        var res = await ExportImportInputPage.ShowExportImport(false, this);
        if (res == null)
            return;
        await UnitedSetsApp.Current.Configuration.PersistantService.ImportSettings(res.FullFilename!);
    }

    private partial void OnDropOverCell(EmptyCell cell, nint hwnd)
    {
        var window = WindowEx.FromWindowHandle(hwnd);
        if (window.Owner == Win32Window)
        {
            if (UnitedSetsApp.Current.Tabs.ToArray().FirstOrDefault(x => x.Windows.Any(y => y == hwnd)) is TabBase Tab)
            {
                Tab.DetachAndDispose(false);
            }
        }
        else
        {
            _ = window.Owner.SendMessage(
            Constants.UnitedSetCommunicationChangeWindowOwnership, new(), window);
        }
        // TODO: actually use old tab style
        var r = PostProcessingRegisteredWindow.Register(window);
        if (r != null)
            cell.RegisterWindow(r);
    }

    private partial void TabSelectionChanged()
    {
        UnitedSetsHomeBackground.Visibility =
                UnitedSetsApp.Current.SelectedTab is null ?
                Visibility.Visible :
                Visibility.Collapsed;
        UpdateTitle();
    }
    static readonly TimeSpan CloseTimeout = TimeSpan.FromSeconds(10);
    private static async Task SafeClose(TabBase tab)
    {
        if (tab is LaunchingTab)
        {
            await tab.TryCloseAsync();
            return;
        }
        await Task.WhenAll(tab.HostedWindows.ToArray().Select(CloseOrLetGoAsync));
    }
    static async Task CloseOrLetGoAsync(RegisteredWindow window)
    {
        if (await window.CloseAsync(CloseTimeout)) return;
        if (HostLog.IsNotResponding(window.Window.Handle))
        {
            HostLog.Write("window", $"hwnd=0x{window.Window.Handle:X} stopped responding while closing, ending its process");
            try { window.Window.OwnerProcess.GetDotNetProcess.Kill(); }
            catch (Exception e) { HostLog.Write("window", $"could not end it: {e.Message}"); }
            return;
        }
        // It is probably asking about unsaved work, so give it back to the user
        await Task.WhenAny(window.DetachAsync(), Task.Delay(CloseTimeout));
    }

    private partial void OnWindowClosing(AppWindowClosingEventArgs e)
    {
        e.Cancel = true;//as we will just exit if we want to actually close
        var tabCount = UnitedSetsApp.Current.Tabs.Count + UnitedSetsApp.Current.HiddenTabs.Sum(x => x.Tabs.Count);
        if (tabCount > 0 && Settings.CloseTabBehavior.Value is Mvvm.Services.CloseTabBehaviors.CloseWindow)
        {
            // When closed from the taskbar, the hosted app is still in front and would cover the question
            CoveredLauncher.BringToFront(Win32Window);
            Win32Window.SetAsForegroundWindow();
            new ConfirmFlyout(
                tabCount == 1 ? "Close United Sets and the app inside it?" : $"Close United Sets and the {tabCount} apps inside it?",
                "Close all",
                () => RequestCloseAsync(UnitedSetsCloseMode.CloseWindow)
            ).ShowAt(RootGrid, new()
            {
                Position = new(RootGrid.ActualWidth - 12, 44),
                Placement = Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.BottomEdgeAlignedRight
            });
        }
        else if (tabCount > 0)
        {
            Win32Window.Focus();
            ClosingFlyout.XamlRoot = Content.XamlRoot;
            MainAreaPanel.ShowClosingFlyout(ClosingFlyout);
        }
        else
            RequestCloseAsync(UnitedSetsCloseMode.ReleaseWindow);
    }
    public async void RequestCloseAsync(UnitedSetsCloseMode closeMode)
    {
        if (_shutdownStarted) return;
        _shutdownStarted = true;
        SaveWindowSize();
        ClosingFlyout.Hide();
        var tabs = UnitedSetsApp.Current.Tabs
            .Concat(UnitedSetsApp.Current.HiddenTabs.SelectMany(x => x.Tabs))
            .Distinct()
            .ToArray();
        switch (closeMode)
        {
            case UnitedSetsCloseMode.ReleaseWindow:
                await TimerStop();
                // A window that stopped responding must not keep United Sets open
                await Task.WhenAny(
                    Task.WhenAll(tabs.Select(x => x.DetachAndDisposeAsync(JumpToCursor: false))),
                    Task.Delay(5000)
                );
                UnitedSetsApp.Current.Tabs.Clear();
                UnitedSetsApp.Current.HiddenTabs.Clear();
                await UnitedSetsApp.Current.Suicide();
                return;
            case UnitedSetsCloseMode.CloseWindow:
                await TimerStop();
                await Task.WhenAll(tabs.Select(SafeClose));
                await UnitedSetsApp.Current.Suicide();
                return;
            case UnitedSetsCloseMode.SaveCloseWindow:
                await Task.Run(UnitedSetsApp.Current.Configuration.SaveCurrentSession);
                goto case UnitedSetsCloseMode.CloseWindow;
            default:
                throw new ArgumentOutOfRangeException(nameof(closeMode));
        }
    }
    private partial void OnWindowMessageReceived(WindowMessageEventArgs e)
    {
        var id = (WindowMessages)e.Message.MessageId;
        if (id == Constants.UnitedSetCommunicationChangeWindowOwnership)
        {
            var winPtr = e.Message.LParam;
            if (UnitedSetsApp.Current.Tabs.ToArray().FirstOrDefault(x => x.Windows.Any(y => y == winPtr)) is TabBase Tab)
            {
                Tab.DetachAndDispose(false);
                e.Result = 1;
            }
            else e.Result = 0;
            e.Handled = true;
        }
        if (id == ShellHookMessage & e.Message.WParam is /* HSHELL_FLASH */0x8006)
        {
            var winPtr = e.Message.LParam;

            if (UnitedSetsApp.Current.Tabs.ToArray().FirstOrDefault(x => x.Windows.Any(y => y == winPtr)) is TabBase Tab)
            {
                Tab.IsFlashing = true;
            }
        }
        e.Handled = false;
    }
}

public enum UnitedSetsCloseMode
{
    ReleaseWindow,
    CloseWindow,
    SaveCloseWindow
}
