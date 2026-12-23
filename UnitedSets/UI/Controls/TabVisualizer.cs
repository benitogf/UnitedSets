using UnitedSets.Cells.Data;
using UnitedSets.Helpers;
using UnitedSets.Tabs;
using UnitedSets.UI.Controls.Cells;
using WindowHoster;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System.Runtime.InteropServices;

namespace UnitedSets.UI.Controls;
[DependencyProperty<TabBase>("Tab", UseNullableReferenceType = true, GenerateLocalOnPropertyChangedMethod = true)]
public partial class TabVisualizer : TemplateControl<Grid>
{
    Grid? rootElement;
    readonly Dictionary<TabBase, UIElement> _cachedVisuals = [];
    nint _thumbnail;
    nint _thumbnailSource;

    protected override void Initialize(Grid rootElement)
    {
        this.rootElement = rootElement;
        // When our window is in front of the app, the user sees and clicks its thumbnail
        rootElement.Background = new SolidColorBrush(Colors.Transparent);
        rootElement.PointerPressed += (_, _) => FocusHostedWindow();
        SizeChanged += (_, _) =>
        {
            UpdateThumbnailBounds();
            if (!HostDrag.IsActive)
                FocusHostedWindow();
        };
        Loaded += (_, _) =>
        {
            HostDrag.Ended -= OnHostDragEnded;
            HostDrag.Ended += OnHostDragEnded;
            UnitedSetsApp.Current.Tabs.CollectionChanged -= OnTabsChanged;
            UnitedSetsApp.Current.Tabs.CollectionChanged += OnTabsChanged;
            UnitedSetsApp.Current.MainWindow.Activated -= OnWindowActivated;
            UnitedSetsApp.Current.MainWindow.Activated += OnWindowActivated;
        };
        Unloaded += (_, _) =>
        {
            HostDrag.Ended -= OnHostDragEnded;
            UnitedSetsApp.Current.Tabs.CollectionChanged -= OnTabsChanged;
            UnitedSetsApp.Current.MainWindow.Activated -= OnWindowActivated;
            ClearThumbnail();
        };
        OnTabChanged(null, Tab);
    }

    UIElement GetOrCreateVisual(TabBase tab)
    {
        if (_cachedVisuals.TryGetValue(tab, out var cached))
            return cached;

        UIElement visual = tab switch
        {
            CellTab ct => (UIElement)new GenericCellVisualizer(ct.MainCell).WithCustomCode(vis =>
            {
                ct.MainCellProperty.ApplyAndRegisterForNewValue(x => vis.Cell = x);
                ct.CellMarginProperty.ApplyAndRegisterForNewValue(x => vis.CellMargin = x);
            }),
            WindowHostTab wt => (UIElement)new WindowHost { AssociatedWindow = wt.RegisteredWindow },
            LaunchingTab => new Grid(),
            TerminalTab terminal => terminal.View,
            _ => throw new System.InvalidCastException("Unknown tab type")
        };

        if (tab is WindowHostTab { LoadingView: not null } starting)
            starting.Started += () => DispatcherQueue.TryEnqueue(() => OnAppStarted(starting));

        _cachedVisuals[tab] = visual;
        return visual;
    }

    // Terminals and the empty window are translucent, so the apps of other tabs would be visible behind them
    void HideAppsBehind()
    {
        var isTranslucent = Tab is null or TerminalTab;
        foreach (var window in UnitedSetsApp.Current.Tabs.SelectMany(x => x.HostedWindows))
            window.IsAway = isTranslucent;
    }

    async void OnTabsChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
    {
        HideAppsBehind();
        if (e.NewItems is not null)
            DispatcherQueue.TryEnqueue(() =>
            {
                // Apps that open in the background need their place too, or they stay on the desktop
                foreach (var tab in e.NewItems.OfType<TabBase>().Where(x => x is WindowHostTab or TerminalTab))
                    if (tab != Tab && UnitedSetsApp.Current.Tabs.Contains(tab))
                        PrepareInBackground(tab);
            });
        if (e.OldItems is null) return;
        // Moving a tab removes it and adds it again
        await Task.Delay(1000);
        foreach (var (tab, visual) in _cachedVisuals.ToArray())
        {
            if (tab == Tab || UnitedSetsApp.Current.Tabs.Contains(tab)) continue;
            _cachedVisuals.Remove(tab);
            rootElement?.Children.Remove(visual);
        }
    }

    void PrepareInBackground(TabBase tab)
    {
        if (rootElement is null || _cachedVisuals.ContainsKey(tab)) return;
        if (tab is WindowHostTab hosted)
            PlaceBehindHost(hosted);
        var visual = GetOrCreateVisual(tab);
        visual.Opacity = 0;
        visual.IsHitTestVisible = false;
        rootElement.Children.Add(visual);
    }
    static Task PlaceBehindHost(WindowHostTab tab)
        => Task.Run(() => WindowAccess.PlaceBehind(tab.Window, UnitedSetsApp.Current.MainWindow.Win32Window));

    // The taskbar only knows our window, but the user wants to go on in the app
    async void OnWindowActivated(object sender, WindowActivatedEventArgs args)
    {
        if (args.WindowActivationState is WindowActivationState.Deactivated) return;
        // The user clicked on something in our own window
        if (args.WindowActivationState is WindowActivationState.PointerActivated && Tab is not TerminalTab) return;
        // A question may be about to be shown
        await Task.Delay(100);
        if (XamlRoot is null || VisualTreeHelper.GetOpenPopupsForXamlRoot(XamlRoot).Count > 0 || HostDrag.IsActive) return;
        FocusHostedWindow();
    }

    // The view stays the same while the launching tab is replaced by the tab with the app, so the user sees no change
    LoadingView? shownLoadingView;
    void ShowLoadingView(LoadingView? view)
    {
        if (rootElement is null || shownLoadingView == view) return;
        if (shownLoadingView is not null)
            rootElement.Children.Remove(shownLoadingView);
        shownLoadingView = view;
        if (view is not null)
            rootElement.Children.Add(view);
    }

    async void OnAppStarted(WindowHostTab tab)
    {
        await tab.PrepareBehindAsync();
        if (Tab != tab || tab.LoadingView is not { } view)
        {
            tab.FinishLoading();
            return;
        }
        UpdateThumbnail(tab, opacity: 0);
        await view.CompleteAsync();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (clock.Elapsed < LoadingView.FadeDuration && Tab == tab)
        {
            UpdateThumbnailBounds((byte)(255 * (clock.Elapsed / LoadingView.FadeDuration)));
            await Task.Delay(8);
        }
        tab.FinishLoading();
        if (Tab != tab) return;
        UpdateThumbnailBounds();
        ShowLoadingView(null);
        ActivateWindows(tab);
    }

    void SetAllVisualsHiddenExcept(UIElement? toShow)
    {
        if (rootElement is null) return;
        foreach (var child in rootElement.Children)
        {
            var isSelected = child == toShow || child == shownLoadingView;
            child.Opacity = isSelected ? 1 : 0;
            child.IsHitTestVisible = isSelected;
            if (child is TerminalView terminal)
                terminal.IsShown = child == toShow;
        }
    }

    async void FocusTerminalAsync()
    {
        // A click on a tab gives it the focus after it was selected
        foreach (var delay in (int[])[0, 60, 150])
        {
            await Task.Delay(delay);
            if (Tab is TerminalTab && XamlRoot is not null && VisualTreeHelper.GetOpenPopupsForXamlRoot(XamlRoot).Count == 0)
                FocusHostedWindow();
        }
    }

    void OnHostDragEnded(nint host)
    {
        if (host == HostHandle)
            FocusHostedWindow();
    }

    nint HostHandle => XamlRoot is null ? 0 : (nint)XamlRoot.ContentIslandEnvironment.AppWindowId.Value;

    // Moving or resizing United Sets takes focus from the game. Without focus some games handle messages
    // only once per second and do not adapt to their new size, so give it back.
    void FocusHostedWindow()
    {
        if (Tab is TerminalTab terminal)
        {
            if (GetForegroundWindow() == HostHandle) terminal.View.FocusTerminal();
            return;
        }
        if (Tab is WindowHostTab { RegisteredWindow.UsesOwnerHosting: false } tab &&
            HostHandle != 0 && GetForegroundWindow() == HostHandle)
            ActivateWindows(tab);
    }

    static void ActivateWindows(TabBase tab)
    {
        (tab as WindowHostTab)?.NoteActivatedByHost();
        foreach (var window in tab.Windows)
        {
            if (window.IsValid)
            {
                if (IsIconic(window.Handle))
                    _ = ShowWindowAsync(window.Handle, 9);
                _ = SetWindowPos(window.Handle, 0, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x4000);
                _ = SetForegroundWindow(window.Handle);
            }
        }
    }

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPos(nint window, nint insertAfter, int x, int y, int width, int height, uint flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsIconic(nint window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShowWindowAsync(nint window, int command);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetForegroundWindow(nint window);

    [LibraryImport("user32.dll")]
    private static partial nint GetForegroundWindow();

    void UpdateThumbnail(TabBase tab, byte opacity = 255)
    {
        if (tab is WindowHostTab windowTab && windowTab.RegisteredWindow.UsesOwnerHosting)
        {
            ClearThumbnail();
            return;
        }

        var source = tab.Windows.FirstOrDefault(x => x.IsValid).Handle;
        if (source == 0 || XamlRoot is null) return;

        if (_thumbnailSource == source)
        {
            UpdateThumbnailBounds(opacity);
            return;
        }

        var destination = (nint)XamlRoot.ContentIslandEnvironment.AppWindowId.Value;
        if (DwmRegisterThumbnail(destination, source, out var thumbnail) != 0)
            return;

        var oldThumbnail = _thumbnail;
        _thumbnail = thumbnail;
        _thumbnailSource = source;
        UpdateThumbnailBounds(opacity);
        if (oldThumbnail != 0)
            _ = DwmUnregisterThumbnail(oldThumbnail);
    }

    byte _thumbnailOpacity = 255;
    void UpdateThumbnailBounds() => UpdateThumbnailBounds(Tab?.LoadingView is null ? (byte)255 : _thumbnailOpacity);
    void UpdateThumbnailBounds(byte opacity)
    {
        _thumbnailOpacity = opacity;
        if (_thumbnail == 0 || XamlRoot?.Content is not FrameworkElement root) return;

        var position = TransformToVisual(root).TransformPoint(default);
        var scale = XamlRoot.RasterizationScale;
        var offset = HostContent.GetOffset(XamlRoot);
        var properties = new DwmThumbnailProperties
        {
            Flags = 0x00000001 | 0x00000004 | 0x00000008 | 0x00000010,
            Opacity = opacity,
            Destination = new NativeRect
            {
                Left = (int)Math.Round(position.X * scale) + offset.X,
                Top = (int)Math.Round(position.Y * scale) + offset.Y,
                Right = (int)Math.Round((position.X + ActualWidth) * scale) + offset.X,
                Bottom = (int)Math.Round((position.Y + ActualHeight) * scale) + offset.Y
            },
            Visible = 1,
            SourceClientAreaOnly = 0
        };
        _ = DwmUpdateThumbnailProperties(_thumbnail, ref properties);
    }

    void ClearThumbnail()
    {
        if (_thumbnail != 0)
            _ = DwmUnregisterThumbnail(_thumbnail);
        _thumbnail = 0;
        _thumbnailSource = 0;
    }

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmRegisterThumbnail(nint destination, nint source, out nint thumbnail);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmUnregisterThumbnail(nint thumbnail);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmUpdateThumbnailProperties(nint thumbnail, ref DwmThumbnailProperties properties);

    [StructLayout(LayoutKind.Sequential)]
    struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct DwmThumbnailProperties
    {
        public uint Flags;
        public NativeRect Destination;
        public NativeRect Source;
        public byte Opacity;
        public int Visible;
        public int SourceClientAreaOnly;
    }

    partial void OnTabChanged(TabBase? oldValue, TabBase? newValue)
    {
        if (rootElement is null) return;

        HideAppsBehind();
        UnitedSetsApp.Current.MainWindow.UpdateBackdrop();
        if (newValue is null)
        {
            ClearThumbnail();
            ShowLoadingView(null);
            SetAllVisualsHiddenExcept(null);
            return;
        }

        var visual = GetOrCreateVisual(newValue);
        if (!rootElement.Children.Contains(visual))
            rootElement.Children.Add(visual);

        HostLog.Write("tab", $"showing {newValue.GetType().Name} hwnd=0x{newValue.Windows.FirstOrDefault().Handle:X} loading={newValue.LoadingView is not null}");
        using var _ = HostLog.Measure("Switch tab", newValue.Windows.FirstOrDefault().Handle);
        ShowLoadingView(newValue.LoadingView);
        SetAllVisualsHiddenExcept(visual);
        if (newValue.LoadingView is null)
            UpdateThumbnail(newValue);
        else
            ClearThumbnail();
        // Also while it is starting off screen, because games without focus take seconds for every step
        ActivateWindows(newValue);
        if (newValue is TerminalTab)
        {
            ClearThumbnail();
            // An app from another tab would stay in front of our window
            var foreground = GetForegroundWindow();
            if (UnitedSetsApp.Current.Tabs.Any(x => x.Windows.Any(y => y.Handle == foreground)))
                UnitedSetsApp.Current.ReturnFocusToSelectedTab();
            FocusTerminalAsync();
        }
    }
}
