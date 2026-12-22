using Get.EasyCSharp;
using WinWrapper.Windowing;
using System;
using System.ComponentModel;
using Microsoft.UI.Dispatching;
using WinWrapper;
using System.Threading.Tasks;
using System.Diagnostics;
using Process = WinWrapper.Process;
namespace WindowHoster;

public partial class RegisteredWindow : INotifyPropertyChanged
{
    /// <summary>
    /// Sets the global compatability mode check for No Moving mode
    /// </summary>
    public static Func<Window, bool>
        NoMovingModeChecker
    { get; set; } = (window) => window.Class.Name is "RAIL_WINDOW";
    /// <summary>
    /// Sets the global blacklist checker
    /// </summary>
    public static Func<Window, bool> BlacklistChecker { get; set; } = (window)
        => window.Class.Name is
            "Shell_TrayWnd" // Taskbar
            or "Progman" or "WorkerW" // Desktop
            or "WindowsDashboard" // I forget
            or "Windows.UI.Core.CoreWindow" // Quick Settings and Notification Center (other uwp apps should already be ApplicationFrameHost)
        ;
    /// <summary>
    /// Checks if the window should be detach
    /// </summary>
    public static Func<Window, bool>
        ShouldWindowBeDetachOnUserMove
    { get; set; } = (window) => true;
    internal readonly WindowStylingState InitalStylingState;
    readonly Window InitalOwner;
    public Window Window { get; }
    public bool UsesOwnerHosting { get; }
    [AutoNotifyProperty(SetVisibility = GeneratorVisibility.Private, OnChanged = nameof(CompatablityModeChanged))]
    CompatablityMode _CompatablityMode;

    private RegisteredWindow(Window WindowToHost, bool shouldBeHidden, bool concealed)
    {
        this.concealed = canBeTransparent = concealed;
        if (WindowToHost.IsMaximized)
            _ = ShowWindowAsync(WindowToHost.Handle, /* SW_RESTORE */ 9);

        InitalStylingState = WindowStylingState.GetCurrentState(WindowToHost);
        if (concealed)
            // We added this style, so it is not part of what has to be restored
            InitalStylingState = InitalStylingState with { ExStyles = InitalStylingState.ExStyles & ~LayeredStyle };
        InitalOwner = WindowToHost.Owner;

        Window = WindowToHost;
        UsesOwnerHosting = WindowToHost.Class.Name is "Chrome_WidgetWin_1";

        CompatablityMode = CompatablityMode with { NoMoving = NoMovingModeChecker(WindowToHost) };

        registeredWindowClosedEvent = WinEvents.Register(
            Window.Handle,
            WinEventTypes.ObjectDestroyed,
            Window.OwnerProcess.Id == Process.Current.Id,
            delegate
            {
                HostLog.WindowRemoved(WindowToHost.Handle, "closed");
                Closed?.Invoke();
            }
        );
        if (!CompatablityMode.NoMoving)
            registeredPosSizeChangedEvent = WinEvents.Register(
                Window.Handle,
                WinEventTypes.PositionSizeChanged,
                Window.OwnerProcess.Id == Process.Current.Id,
                async delegate
                {
                    if (CurrentController is not { } controller) return;
                    if (controller.Updating)
                        // current controller is doing the update
                        return;
                    var cachedLatestRequestedRect = controller.LatestRequestedRect;
                    if (Window.Bounds == cachedLatestRequestedRect)
                        // same position
                        return;
                    if (IsConcealed)
                    {
                        // The user can not see it, so the app is still arranging its own window
                        controller.UpdatePosition();
                        return;
                    }
                    if (ShouldWindowBeDetachOnUserMove(Window))
                        // wait for 200 millisecond, this is basically to ensure that the user
                        // has actually initiated the action and not some automated program
                        // that wants to take the window and ended up returning it back to the same positon
                        await Task.Delay(200).ContinueWith(x =>
                        {
                            var bounds = Window.Bounds;
                            if (controller.Updating || bounds == cachedLatestRequestedRect || bounds == controller.LatestRequestedRect)
                                // same position or current controller is doing the update
                                return;
                            if (ShouldWindowBeDetachOnUserMove(Window))
                                controller.DispatcherQueue.TryEnqueue(delegate
                                {
                                    HostLog.Write("window", $"hwnd=0x{Window.Handle:X} moved to {bounds}, expected {controller.LatestRequestedRect}, releasing it");
                                    Detach();
                                });
                        });
                }
            );
        registeredWindowShownEvent = WinEvents.Register(
            Window.Handle,
            WinEventTypes.WindowShown,
            Window.OwnerProcess.Id == Process.Current.Id,
            delegate
            {
                if (!IsConcealed && (CurrentController is null || !CurrentController.Updating))
                {
                    ShownByUser?.Invoke();
                }
            }
        );
        registeredWindowActivatedEvent = WinEvents.Register(
            Window.Handle,
            WinEventTypes.Foreground,
            Window.OwnerProcess.Id == Process.Current.Id,
            delegate { if (!IsConcealed) ShownByUser?.Invoke(); }
        );
        if (shouldBeHidden && IsValid)
            WindowToHost.IsVisible = false;
        Closed += delegate { BecomesInvalid?.Invoke(); };
        Detached += delegate { BecomesInvalid?.Invoke(); };
        Properties = new(this);
        HostLog.WindowAdded(WindowToHost.Handle);
    }
    readonly object windowWorkLock = new();
    Task windowWork = Task.CompletedTask;
    /// <summary>
    /// Runs work that waits for the hosted window to respond. It can be loading, busy or crashing,
    /// so this must never happen on the UI thread. Work runs in the order it was added.
    /// </summary>
    internal Task RunWindowWork(string name, Action action)
    {
        lock (windowWorkLock)
            return windowWork = windowWork.ContinueWith(_ =>
            {
                using (HostLog.Measure(name, Window.Handle))
                    action();
            }, TaskScheduler.Default);
    }
    /// <summary>
    /// Style changes only take effect on the window border after this.
    /// </summary>
    internal void ApplyFrameChange()
        => _ = SetWindowPos(Window.Handle, 0, 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
    const uint SWP_NOSIZE = 0x0001, SWP_NOMOVE = 0x0002, SWP_NOZORDER = 0x0004, SWP_NOACTIVATE = 0x0010, SWP_FRAMECHANGED = 0x0020, SWP_NOSENDCHANGING = 0x0400;
    const WindowExStyles LayeredStyle = (WindowExStyles)0x00080000;
    volatile bool canBeTransparent;
    internal WindowExStyles HostingExStyles => canBeTransparent ? LayeredStyle : default;
    /// <summary>
    /// Lets the window be hidden instantly while its host is dragged. Only for windows whose host shows a thumbnail of them.
    /// </summary>
    public void PrepareForHostDrag()
        => _ = RunWindowWork("Prepare for drag", () =>
        {
            var window = Window;
            // Already layered windows manage their own transparency
            if (canBeTransparent || !IsValid || (window.ExStyle & LayeredStyle) != 0) return;
            window.ExStyle |= LayeredStyle;
            canBeTransparent = SetLayeredWindowAttributes(window.Handle, 0, 255, LWA_ALPHA);
        });
    internal bool SetTransparent(bool transparent)
        => canBeTransparent && SetLayeredWindowAttributes(Window.Handle, 0, transparent || concealed ? (byte)0 : (byte)255, LWA_ALPHA);

    volatile bool concealed;
    /// <summary>
    /// Whether the window is still kept invisible because it is starting up. See <see cref="Conceal"/>.
    /// </summary>
    public bool IsConcealed => concealed;
    readonly TaskCompletionSource placed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal void NotifyPlaced() => placed.TrySetResult();
    /// <summary>
    /// Completes when the window is at its place in the host and all style changes are done.
    /// </summary>
    public async Task WaitUntilPlacedAsync()
    {
        await placed.Task;
        while (true)
        {
            Task work;
            lock (windowWorkLock) work = windowWork;
            if (work.IsCompleted) return;
            await work;
        }
    }
    public void Reveal()
    {
        concealed = false;
        // The end of the drag shows it otherwise
        if (!HostDrag.IsActive)
            SetTransparent(false);
    }
    /// <summary>
    /// Makes a window invisible without hiding it, so it can start up as usual without being seen.
    /// It is gone from the screen at once, but this only returns when the window handles messages.
    /// </summary>
    /// <returns>False if the window manages its own transparency, or did not allow it. It is still off screen then.</returns>
    public static bool Conceal(Window window)
    {
        // Without SWP_NOSENDCHANGING, Windows asks the app before it moves the window,
        // and a game that is still loading can take seconds to answer.
        var screen = GetVirtualScreen();
        SetWindowPos(window.Handle, 0, screen.Right + OffScreenMargin, screen.Top, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_NOSENDCHANGING);
        if ((window.ExStyle & LayeredStyle) != 0) return false;
        window.ExStyle |= LayeredStyle;
        return SetLayeredWindowAttributes(window.Handle, 0, 0, LWA_ALPHA);
    }
    /// <summary>
    /// Undoes <see cref="Conceal"/> for a window that does not become a <see cref="RegisteredWindow"/>.
    /// </summary>
    public static void UndoConceal(Window window)
    {
        SetLayeredWindowAttributes(window.Handle, 0, 255, LWA_ALPHA);
        window.ExStyle &= ~LayeredStyle;
        EnsureOnScreen(window);
    }
    const int OffScreenMargin = 200;
    /// <summary>
    /// Brings a window back that <see cref="Conceal"/> moved off screen.
    /// </summary>
    public static void EnsureOnScreen(Window window)
    {
        if (window.Bounds.IntersectsWith(GetVirtualScreen())) return;
        SetWindowPos(window.Handle, 0, OffScreenMargin, OffScreenMargin, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
    }
    static System.Drawing.Rectangle GetVirtualScreen()
    {
        const int SM_XVIRTUALSCREEN = 76, SM_YVIRTUALSCREEN = 77, SM_CXVIRTUALSCREEN = 78, SM_CYVIRTUALSCREEN = 79;
        return new(GetSystemMetrics(SM_XVIRTUALSCREEN), GetSystemMetrics(SM_YVIRTUALSCREEN), GetSystemMetrics(SM_CXVIRTUALSCREEN), GetSystemMetrics(SM_CYVIRTUALSCREEN));
    }
    /// <summary>
    /// Asks the window to close, like its close button does, and waits until it is gone.
    /// </summary>
    /// <returns>False if it is still open after <paramref name="timeout"/>, for example because it asks to save.</returns>
    public async Task<bool> CloseAsync(TimeSpan timeout)
    {
        const uint WM_CLOSE = 0x0010;
        HostLog.Write("window", $"asked hwnd=0x{Window.Handle:X} to close");
        PostMessage(Window.Handle, WM_CLOSE, 0, 0);
        var clock = Stopwatch.StartNew();
        while (Window.IsValid)
        {
            if (timeout != System.Threading.Timeout.InfiniteTimeSpan && clock.Elapsed > timeout) return false;
            await Task.Delay(50);
        }
        return true;
    }
    internal void SetVisibleWithoutWaiting(bool visible)
        => _ = ShowWindowAsync(Window.Handle, visible ? /* SW_SHOWNA */ 8 : /* SW_HIDE */ 0);
    WinEventsRegistrationParameters registeredWindowClosedEvent, registeredPosSizeChangedEvent, registeredWindowShownEvent, registeredWindowActivatedEvent;
    void CompatablityModeChanged()
    {
        if (CompatablityMode.NoOwner)
        {
            var window = Window;
            window[WindowExStyles.TOOLWINDOW] = true;
        }
    }
    internal RegisteredWindowController? CurrentController;
    DateTime TimeWhenGettingController = default;
    internal void InternalUpdateParent(Window parent)
    {
        if (UsesOwnerHosting)
        {
            var window = Window;
            window.Owner = parent;
            CompatablityMode = CompatablityMode with { NoOwner = window.Owner != parent };
            return;
        }

        // Keep games as normal top-level windows. Changing owner or taskbar styles
        // alters activation and rendering behavior in many game engines.
        CompatablityMode = CompatablityMode with { NoOwner = false };
    }
    private void Dispose()
    {
        registeredWindowClosedEvent.Unregister();
        registeredPosSizeChangedEvent.Unregister();
        registeredWindowShownEvent.Unregister();
        registeredWindowActivatedEvent.Unregister();
        IsValid = false;
    }
    /// <summary>
    /// Gets whether <see cref="RegisteredWindow"/> is still valid. <see cref="RegisteredWindow"/> is valid if the window
    /// is not detached or closed.
    /// </summary>
    public bool IsValid { get; internal set; } = true;
    /// <summary>
    /// Raises when the window becomes detached. This may cause by <see cref="Detach"/> or <see cref="DetachAsync"/> call.
    /// It may also caused by the user moving the window out of position or if the host moved too fast.
    /// </summary>
    public event Action? Detached;
    /// <summary>
    /// Raises when the window is closed.
    /// </summary>
    public event Action? Closed;
    /// <summary>
    /// Raises when the window becomes invalid.
    /// </summary>
    public event Action? BecomesInvalid;
    /// <summary>
    /// Raises when the window becomes visible either by user or programmatic action outside
    /// RegisteredWindow control.
    /// </summary>
    public event Action? ShownByUser;
    /// <inheritdoc cref="DetachAsync"/>
    public async void Detach() => await DetachAsync();
    /// <summary>
    /// Release control of the current window and reset all customizations. Do not close the window.
    /// </summary>
    public async Task DetachAsync()
    {
        lock (this)
        {
            if (!IsValid) return;
            IsValid = false;
        }

        CurrentController?.Unregister();
        var windowToHost = Window;
        HostLog.WindowRemoved(windowToHost.Handle, "detached");
        concealed = false;
        SetTransparent(false);
        await RunWindowWork("Detach", () =>
        {
            windowToHost.Region = InitalStylingState.Region;
            windowToHost.Owner = InitalOwner;
            InitalStylingState.RestoreTo(windowToHost);
            // It never got its place in a tab if it was still starting
            EnsureOnScreen(windowToHost);
            windowToHost.IsVisible = true;
            Dispose();
        });
        Detached?.Invoke();
    }

    /// <summary>
    /// Creates a new <see cref="RegisteredWindowController"/>. Only one <see cref="RegisteredWindowController"/> may exists at a time per window.
    /// </summary>
    /// <param name="parentWindow">The parent window.</param>
    /// <param name="dispatcherQueue">The dispatcher queue. Used for defining event callback thread.</param>
    /// <returns>A new registered window controller</returns>
    /// <exception cref="InvalidOperationException">If <see cref="RegisteredWindowController"/> for the current window already exists and has not been unregistered.</exception>
    public RegisteredWindowController? GetController(Window parentWindow, DispatcherQueue dispatcherQueue)
    {
        if (CurrentController is not null)
            throw new InvalidOperationException("You already have a controller. Please unregister that one to get a new controller");
        CurrentController = new(parentWindow, this, dispatcherQueue);
        TimeWhenGettingController = DateTime.UtcNow;
        return CurrentController;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>
    /// Registers a new window.
    /// </summary>
    /// <returns>A <see cref="RegisteredWindow"/> if the window is not part of the blacklist. Returns <c>null</c> otherwise.</returns>
    /// <param name="concealed">Whether <see cref="Conceal"/> was used on the window. It stays invisible until <see cref="Reveal"/>.</param>
    public static RegisteredWindow? Register(Window window, bool shouldBeHidden = false, bool concealed = false)
    {
        if (BlacklistChecker(window)) return null;
        return new(window, shouldBeHidden, concealed);
    }

    const uint LWA_ALPHA = 2;
    [System.Runtime.InteropServices.LibraryImport("user32.dll")]
    private static partial int GetSystemMetrics(int index);

    [System.Runtime.InteropServices.LibraryImport("user32.dll", EntryPoint = "PostMessageW")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static partial bool PostMessage(nint window, uint message, nint wParam, nint lParam);

    [System.Runtime.InteropServices.LibraryImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static partial bool SetWindowPos(nint window, nint insertAfter, int x, int y, int width, int height, uint flags);

    [System.Runtime.InteropServices.LibraryImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static partial bool SetLayeredWindowAttributes(nint window, uint colorKey, byte alpha, uint flags);

    [System.Runtime.InteropServices.LibraryImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static partial bool ShowWindowAsync(nint window, int command);

}
