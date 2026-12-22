using System.Runtime.InteropServices;

namespace UnitedSets.Helpers;

static partial class WindowAccess
{
    /// <summary>
    /// Whether Windows stops us from moving the window, which happens when it runs as administrator and we do not.
    /// </summary>
    public static bool IsBlocked(WindowEx window)
        => !SetWindowPos(window.Handle, 0, 0, 0, 0, 0, NoChange)
        && Marshal.GetLastPInvokeError() == ERROR_ACCESS_DENIED;

    /// <summary>
    /// Moves one of our windows directly behind another one, without activating it.
    /// </summary>
    public static void PlaceBehind(WindowEx window, WindowEx front)
    {
        if (window.IsMinimized) return;
        // SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE | SWP_NOSENDCHANGING, so it is not held up by a busy window
        _ = SetWindowPos(window.Handle, front.Handle, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010 | 0x0400);
    }

    /// <summary>
    /// Whether nothing the user can see is between the app and our window around it. Our own menus do not count.
    /// </summary>
    /// <param name="isOurs">Tells which windows are apps in other tabs. They are covered anyway.</param>
    public static bool IsDirectlyBehind(WindowEx host, WindowEx app, Func<nint, bool> isOurs)
    {
        const uint GW_HWNDNEXT = 2;
        var bounds = host.Bounds;
        for (var below = GetWindow(app.Handle, GW_HWNDNEXT); below != 0; below = GetWindow(below, GW_HWNDNEXT))
        {
            if (below == host.Handle) return true;
            var window = WindowEx.FromWindowHandle(below);
            if (!window.IsVisible || isOurs(below) || IsCloaked(below) || !window.Bounds.IntersectsWith(bounds)) continue;
            _ = GetWindowThreadProcessId(below, out var processId);
            if (processId != Environment.ProcessId) return false;
        }
        return false;
    }

    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(nint window, out int processId);

    static bool IsCloaked(nint window)
    {
        const uint DWMWA_CLOAKED = 14;
        return DwmGetWindowAttribute(window, DWMWA_CLOAKED, out var cloaked, sizeof(int)) == 0 && cloaked != 0;
    }
    [LibraryImport("dwmapi.dll")]
    private static partial int DwmGetWindowAttribute(nint window, uint attribute, out int value, int size);

    public static bool IsBehind(WindowEx window, WindowEx front)
    {
        const uint GW_HWNDPREV = 3;
        for (var above = window.Handle; above != 0; above = GetWindow(above, GW_HWNDPREV))
            if (above == front.Handle) return true;
        return false;
    }

    [LibraryImport("user32.dll")]
    private static partial nint GetWindow(nint window, uint command);

    /// <summary>
    /// Works without being the active app, unlike activating the window.
    /// </summary>
    public static void BringToFront(WindowEx window)
    {
        const nint HWND_TOPMOST = -1, HWND_NOTOPMOST = -2;
        foreach (var layer in (ReadOnlySpan<nint>)[HWND_TOPMOST, HWND_NOTOPMOST])
            // SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE
            _ = SetWindowPos(window.Handle, layer, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
    }

    /// <summary>
    /// Gives the focus to a window even if another app has it now.
    /// </summary>
    public static bool TakeFocusFor(WindowEx window)
    {
        // Windows only lets an app do this that received the last input, so send a mouse move of zero pixels
        var input = new MouseInput { Type = 0, Flags = /* MOUSEEVENTF_MOVE */ 1 };
        _ = SendInput(1, ref input, Marshal.SizeOf<MouseInput>());
        return SetForegroundWindow(window.Handle);
    }

    // The INPUT structure for a mouse, including the padding in front of the pointer sized fields
    [StructLayout(LayoutKind.Sequential)]
    struct MouseInput
    {
        public nint Type;
        public int X;
        public int Y;
        public uint Data;
        public uint Flags;
        public uint Time;
        public nint ExtraInfo;
    }

    [LibraryImport("user32.dll")]
    private static partial uint SendInput(uint count, ref MouseInput input, int size);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetForegroundWindow(nint window);

    const int ERROR_ACCESS_DENIED = 5;
    // SWP_NOSIZE | SWP_NOMOVE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_ASYNCWINDOWPOS
    const uint NoChange = 0x0001 | 0x0002 | 0x0004 | 0x0010 | 0x4000;

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPos(nint window, nint insertAfter, int x, int y, int width, int height, uint flags);
}
