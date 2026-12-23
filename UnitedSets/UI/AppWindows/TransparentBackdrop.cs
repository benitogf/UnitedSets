using System.Runtime.InteropServices;
using Microsoft.UI.Composition;
using WinUIEx.Messaging;

namespace UnitedSets.UI.AppWindows;

/// <summary>Lets everything behind the window show through where it has no content.</summary>
sealed partial class TransparentBackdrop : Microsoft.UI.Xaml.Media.SystemBackdrop
{
    Windows.UI.Composition.Compositor? compositor;

    /// <summary>Call this for the window that uses it. Without it, Windows draws the empty parts black.</summary>
    public static void Prepare(nint window, WindowMessageMonitor messages)
    {
        AllowTransparency(window);
        messages.WindowMessageReceived += (_, e) =>
        {
            const uint WM_ERASEBKGND = 0x0014, WM_DWMCOMPOSITIONCHANGED = 0x031E;
            const int BLACK_BRUSH = 4;
            if (e.Message.MessageId is WM_DWMCOMPOSITIONCHANGED)
                AllowTransparency(window);
            else if (e.Message.MessageId is WM_ERASEBKGND && GetClientRect(window, out var area))
            {
                // Black is transparent for windows with an alpha channel
                _ = FillRect((nint)e.Message.WParam, in area, GetStockObject(BLACK_BRUSH));
                e.Result = 1;
                e.Handled = true;
            }
        };
    }

    protected override void OnTargetConnected(ICompositionSupportsSystemBackdrop connectedTarget, XamlRoot xamlRoot)
    {
        xamlRoot.Content?.DispatcherQueue.EnsureSystemDispatcherQueue();
        compositor ??= new();
        connectedTarget.SystemBackdrop = compositor.CreateColorBrush(Color.FromArgb(0, 0, 0, 0));
    }
    protected override void OnTargetDisconnected(ICompositionSupportsSystemBackdrop disconnectedTarget)
        => disconnectedTarget.SystemBackdrop = null;
    // It looks the same with every theme
    protected override void OnDefaultSystemBackdropConfigurationChanged(ICompositionSupportsSystemBackdrop target, XamlRoot xamlRoot) { }

    static void AllowTransparency(nint window)
    {
        const uint DWM_BB_ENABLE = 1, DWM_BB_BLURREGION = 2;
        // Outside of the window, because only the alpha channel is wanted and not the blur
        var nowhere = CreateRectRgn(-2, -2, -1, -1);
        BlurBehind options = new(DWM_BB_ENABLE | DWM_BB_BLURREGION, 1, nowhere, 0);
        _ = DwmEnableBlurBehindWindow(window, in options);
        _ = DeleteObject(nowhere);
    }

    readonly record struct BlurBehind(uint Flags, int Enable, nint Region, int TransitionOnMaximized);
    readonly record struct NativeRect(int Left, int Top, int Right, int Bottom);
    [LibraryImport("dwmapi.dll")]
    private static partial int DwmEnableBlurBehindWindow(nint window, in BlurBehind options);
    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetClientRect(nint window, out NativeRect rect);
    [LibraryImport("user32.dll")]
    private static partial int FillRect(nint deviceContext, in NativeRect rect, nint brush);
    [LibraryImport("gdi32.dll")]
    private static partial nint GetStockObject(int index);
    [LibraryImport("gdi32.dll")]
    private static partial nint CreateRectRgn(int left, int top, int right, int bottom);
    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteObject(nint item);
}
