using System;
using System.Drawing;
using System.Runtime.InteropServices;
namespace WindowHoster;

/// <summary>
/// Which part of a hosted window is visible.
/// </summary>
/// <param name="Visible">What is left of the window after cropping.</param>
/// <param name="Rounded">Has the round corners. It goes beyond <paramref name="Visible"/> where they have to stay square.</param>
partial record WindowShape(Rectangle Visible, Rectangle Rounded, int CornerRadius)
{
    /// <returns>Null when all of the window is visible.</returns>
    /// <param name="container">The place in the host that the window fills.</param>
    public static WindowShape? Create(nint host, nint window, bool hasOwnShape, Size size, Windows.Foundation.Rect container, double scale, CropRegion crop)
    {
        var visible = Rectangle.FromLTRB(crop.Left, crop.Top, size.Width - crop.Right, size.Height - crop.Bottom);
        var radius = HasRoundCorners(host) && !hasOwnShape && !HasOwnFrame(window) ? (int)Math.Ceiling(8 * scale) : 0;
        var rounded = visible;
        if (radius > 0 && GetClientRect(host, out var client))
        {
            const int tolerance = 1;
            var square = radius * 2;
            // The tabs are above it
            rounded.Y -= square;
            rounded.Height += square;
            if (container.Bottom * scale < client.Bottom - tolerance)
                rounded.Height += square;
            if (container.Left * scale > tolerance)
            {
                rounded.X -= square;
                rounded.Width += square;
            }
            if (container.Right * scale < client.Right - tolerance)
                rounded.Width += square;
        }
        return radius == 0 && crop == default ? null : new(visible, rounded, radius);
    }

    /// <summary>Waits until the window has handled the change.</summary>
    public static void Apply(nint window, WindowShape? shape)
    {
        if (shape is null)
        {
            _ = SetWindowRgn(window, 0, true);
            return;
        }
        const int RGN_AND = 1;
        var (visible, rounded, radius) = shape;
        var region = CreateRectRgn(visible.Left, visible.Top, visible.Right, visible.Bottom);
        // Does not include its last row and column
        var corners = CreateRoundRectRgn(rounded.Left, rounded.Top, rounded.Right + 1, rounded.Bottom + 1, radius * 2, radius * 2);
        _ = CombineRgn(region, region, corners, RGN_AND);
        _ = DeleteObject(corners);
        // Windows owns it if this succeeds
        if (SetWindowRgn(window, region, true) == 0)
            _ = DeleteObject(region);
    }

    // Windows makes them square at the edges of the screen
    static bool HasRoundCorners(nint host)
        => OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000) && !IsZoomed(host) && !IsWindowArranged(host);
    // Windows rounds the corners of these on its own, and would stop drawing their frame if they had a shape
    static bool HasOwnFrame(nint window)
    {
        const int GWL_STYLE = -16, WS_CAPTION = 0x00C00000;
        return (GetWindowLong(window, GWL_STYLE) & WS_CAPTION) == WS_CAPTION;
    }

    readonly record struct NativeRect(int Left, int Top, int Right, int Bottom);
    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetClientRect(nint window, out NativeRect rect);
    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static partial int GetWindowLong(nint window, int index);
    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsZoomed(nint window);
    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowArranged(nint window);
    [LibraryImport("user32.dll")]
    private static partial int SetWindowRgn(nint window, nint region, [MarshalAs(UnmanagedType.Bool)] bool redraw);
    [LibraryImport("gdi32.dll")]
    private static partial nint CreateRectRgn(int left, int top, int right, int bottom);
    [LibraryImport("gdi32.dll")]
    private static partial nint CreateRoundRectRgn(int left, int top, int right, int bottom, int width, int height);
    [LibraryImport("gdi32.dll")]
    private static partial int CombineRgn(nint destination, nint first, nint second, int mode);
    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteObject(nint item);
}