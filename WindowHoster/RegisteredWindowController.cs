using Get.EasyCSharp;
using WinWrapper.Windowing;
using Windows.Win32;
using Windows.Win32.Foundation;
using System;
using System.Diagnostics;
using System.Drawing;
using Microsoft.UI.Dispatching;
using System.Threading.Tasks;
using System.Threading;
using WinWrapper.Input;
namespace WindowHoster;

public partial class RegisteredWindowController
{
    internal bool Updating { get; private set; }
    volatile bool isRegistered = true;
    Window Parent;
    RegisteredWindow self;
    [Property(OnChanged = nameof(CointainerRectangleChanged))]
    Windows.Foundation.Rect _ContainerRectangle;
    internal Rectangle LatestRequestedRect { get; private set; }
    internal void UpdatePosition() => updateRequested.Set();

    void ApplyPosition()
    {
        if (!isRegistered || hiddenForDrag) return;
        if (self.CompatablityMode.NoMoving) return;
        Updating = true;
        try
        {
            var window = self.Window;
            if (!TryGetRequestedRect(out var requestedRect)) return;
            // Before it gets its new size, so its corners never stick out
            UpdateShape(requestedRect);
            if (LatestRequestedRect == requestedRect && window.Bounds == requestedRect)
            {
                self.NotifyPlaced();
                return;
            }
            LatestRequestedRect = requestedRect;
            var moveStart = Stopwatch.GetTimestamp();
            RegisteredWindow.SetPosition(window, requestedRect);
            RecordMove(Stopwatch.GetElapsedTime(moveStart).TotalMilliseconds);
            if (queueSetVisible)
            {
                queueSetVisible = false;
                window.IsVisible = true;
            }
            self.NotifyPlaced();
        }
        finally
        {
            Updating = false;
            // A new drag can have started while the window was still being placed
            if (hiddenForDrag)
                self.MoveOffScreen();
            // It can also be over already. Then the window is at an outdated place.
            else if (TryGetRequestedRect(out var latestRect) && latestRect != LatestRequestedRect)
                UpdatePosition();
        }
    }
    bool TryGetRequestedRect(out Rectangle requestedRect)
    {
        Point windowOffset;
        unsafe
        {
            _ = PInvoke.MapWindowPoints(
                (HWND)Parent.Handle,
                default,
                &windowOffset,
                1
            );
        }
        // Not the display of the window, which can be off screen
        var rasterizationScale = Parent.CurrentDisplay.ScaleFactor / 100d;
        requestedRect = RectToScreen(ContainerRectangle, windowOffset, rasterizationScale);
        if (requestedRect.Width <= 0 || requestedRect.Height <= 0) return false;
        if (self.Properties.ActivateCrop)
        {
            var cropRegion = self.Properties.CropRegion;
            requestedRect = requestedRect with
            {
                X = requestedRect.X - cropRegion.Left,
                Y = requestedRect.Y - cropRegion.Top,
                Width = requestedRect.Width + cropRegion.Left + cropRegion.Right,
                Height = requestedRect.Height + cropRegion.Top + cropRegion.Bottom
            };
        }
        if (self.IsConcealed || self.IsAway)
            // It already gets its size, so it can draw everything before it is shown
            requestedRect.X = RegisteredWindow.GetOffScreenX();
        return true;
    }
    WindowShape? shape;
    void UpdateShape(Rectangle requestedRect)
    {
        var next = WindowShape.Create(Parent.Handle, self.Window.Handle, self.InitalStylingState.Region is not null, requestedRect.Size, ContainerRectangle,
            Parent.CurrentDisplay.ScaleFactor / 100d, self.Properties.ActivateCrop ? self.Properties.CropRegion : default);
        if (next == shape && !self.Properties.ForceInvalidateCrop) return;
        self.Properties.ForceInvalidateCrop = false;
        // Without this, windows that never needed a shape would lose the one they gave themselves
        if (next is not null || shape is not null)
            WindowShape.Apply(self.Window.Handle, next);
        shape = next;
    }
    volatile bool hiddenForDrag;
    /// <summary>Whether the window is off screen on purpose.</summary>
    internal bool IsWindowAway => hiddenForDrag || self.IsConcealed || self.IsAway;
    void HostDragStarted(nint host)
    {
        // Windows with owner hosting have no thumbnail that could be shown meanwhile
        if (host != Parent.Handle || self.CompatablityMode.NoMoving || self.UsesOwnerHosting) return;
        hiddenForDrag = true;
        self.MoveOffScreen();
    }
    void HostDragEnded(nint host)
    {
        if (host != Parent.Handle) return;
        hiddenForDrag = false;
        UpdatePosition();
    }
    int moveCount;
    double moveTotalMs, moveMaxMs;
    long moveBatchStart;
    // One line per second of movement, showing how long the hosted window takes to accept each move
    void RecordMove(double elapsedMs)
    {
        if (moveCount == 0) moveBatchStart = Stopwatch.GetTimestamp();
        moveCount++;
        moveTotalMs += elapsedMs;
        moveMaxMs = Math.Max(moveMaxMs, elapsedMs);
        var batch = Stopwatch.GetElapsedTime(moveBatchStart).TotalMilliseconds;
        if (batch < 1000) return;
        HostLog.Write("move", $"hwnd=0x{self.Window.Handle:X} moves={moveCount} in {batch:F0}ms, window took avg={moveTotalMs / moveCount:F1}ms max={moveMaxMs:F1}ms");
        moveCount = 0;
        moveTotalMs = moveMaxMs = 0;
    }
    static Rectangle RectToScreen(Windows.Foundation.Rect rect, Point WindowPosOffset, double RasterizationScale)
    {
        // Rounding the size on its own would leave a gap at the end
        return Rectangle.FromLTRB(
            (int)Math.Round(rect.Left * RasterizationScale) + WindowPosOffset.X,
            (int)Math.Round(rect.Top * RasterizationScale) + WindowPosOffset.Y,
            (int)Math.Round(rect.Right * RasterizationScale) + WindowPosOffset.X,
            (int)Math.Round(rect.Bottom * RasterizationScale) + WindowPosOffset.Y
        );
    }
    bool queueSetVisible;
    internal readonly DispatcherQueue DispatcherQueue;
    internal RegisteredWindowController(Window Parent, RegisteredWindow self, DispatcherQueue dispatcherQueue)
    {
        this.Parent = Parent;
        
        this.self = self;
        DispatcherQueue = dispatcherQueue;
        var window = self.Window;
        //window.DwmAttribute.Set(DwmWindowAttribute.DWMWA_CLOAK, 0);
        queueSetVisible = true;
        self.InternalUpdateParent(Parent);
        WinEvents.Register(Parent.Handle, WinEventTypes.PositionSizeChanged, false, ParentPositionChangedHandler);
        HostDrag.Started += HostDragStarted;
        HostDrag.Ended += HostDragEnded;
        thread = new(ThreadLoop) { IsBackground = true };
        thread.Start();
        UpdatePosition();
    }
    readonly Thread thread;
    void ParentPositionChangedHandler(WinEventTypes eventType, nint hwnd, int idObject, int idChild, uint idEventThread, uint dwmsEventTime)
    {
        // we can't update immedietly when the handler is called
        // so we do it in another thread
        UpdatePosition();
    }
    void CointainerRectangleChanged()
    {
        UpdatePosition();
    }
    readonly AutoResetEvent updateRequested = new(false);
    void ThreadLoop()
    {
        while (isRegistered)
        {
            updateRequested.WaitOne();
            if (isRegistered)
                ApplyPosition();
            // Every hosted window follows a drag, so do not send games more moves than they can draw.
            // Requests made meanwhile are merged into the next pass, so the final position is never lost.
            if (isRegistered)
                Thread.Sleep(1000 / 60);
        }
    }
    internal void Unregister()
    {
        isRegistered = false;
        updateRequested.Set();
        HostDrag.Started -= HostDragStarted;
        HostDrag.Ended -= HostDragEnded;
        WinEvents.Unregister(Parent.Handle, WinEventTypes.PositionSizeChanged, false, ParentPositionChangedHandler);
        //window.DwmAttribute.Set(DwmWindowAttribute.DWMWA_CLOAK, 1);
        if (self.IsValid)
            self.SetVisibleWithoutWaiting(false);
        if (self.CurrentController == this)
            self.CurrentController = null;
        // The thread is not joined: it can be waiting for a window that stopped responding.
        // Parent and self stay set because it may still be using them.
    }
}
