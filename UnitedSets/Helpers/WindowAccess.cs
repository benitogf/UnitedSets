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
        // SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE
        _ = SetWindowPos(window.Handle, front.Handle, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
    }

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

    const int ERROR_ACCESS_DENIED = 5;
    // SWP_NOSIZE | SWP_NOMOVE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_ASYNCWINDOWPOS
    const uint NoChange = 0x0001 | 0x0002 | 0x0004 | 0x0010 | 0x4000;

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPos(nint window, nint insertAfter, int x, int y, int width, int height, uint flags);
}
