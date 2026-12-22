using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace UnitedSets.Helpers;

/// <summary>
/// Starts an app so that its first window opens behind ours, unless the app chooses the position itself.
/// Making a window invisible only works once it handles messages, and games can take seconds until they do.
/// Until then our window covers it.
/// </summary>
static unsafe partial class CoveredLauncher
{
    const int Margin = 8;
    static readonly Lock CoverLock = new();
    static volatile int coverCount;
    /// <summary>Whether our window has to stay in front right now.</summary>
    public static bool IsCovering => coverCount > 0;

    /// <exception cref="Win32Exception">The app could not be started.</exception>
    public static Process Start(string executable, string arguments, string workingDirectory, WindowEx cover)
    {
        var bounds = cover.Bounds;
        var startup = new StartupInfo
        {
            Size = (uint)sizeof(StartupInfo),
            X = bounds.Left + Margin,
            Y = bounds.Top + Margin,
            Flags = STARTF_USEPOSITION
        };
        // CreateProcess may write to the command line, so it needs its own copy
        var commandLine = $"\"{executable}\" {arguments}\0".ToCharArray();
        ProcessInformation info;
        fixed (char* commandLinePointer = commandLine)
            if (!CreateProcess(executable, commandLinePointer, 0, 0, false, 0, 0, string.IsNullOrEmpty(workingDirectory) ? null : workingDirectory, ref startup, out info))
                throw new Win32Exception(Marshal.GetLastPInvokeError());
        try { return Process.GetProcessById((int)info.ProcessId); }
        finally
        {
            _ = CloseHandle(info.Thread);
            _ = CloseHandle(info.Process);
        }
    }

    /// <summary>
    /// Keeps our window in front of everything until each call has a matching <see cref="Uncover"/>.
    /// An app that starts takes the foreground, so being the active window is not enough.
    /// </summary>
    public static void Cover(WindowEx cover)
    {
        lock (CoverLock)
        {
            coverCount++;
            // Every time, because activating a hosted window moves ours behind it
            SetLayer(cover, HWND_TOPMOST);
        }
    }
    public static void Uncover(WindowEx cover)
    {
        lock (CoverLock)
            if (--coverCount == 0)
                SetLayer(cover, HWND_NOTOPMOST);
    }
    /// <summary>
    /// Works without being the active app, unlike activating the window.
    /// </summary>
    public static void BringToFront(WindowEx window)
    {
        Cover(window);
        Uncover(window);
    }
    static void SetLayer(WindowEx window, nint layer)
    {
        var clock = Stopwatch.StartNew();
        var shouldBeTopmost = layer == HWND_TOPMOST;
        var attempts = 0;
        bool applied;
        do
        {
            if (attempts++ > 0) Thread.Sleep(2);
            // SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE
            _ = SetWindowPos(window.Handle, layer, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
            // Windows can report success without doing it when we are not the active app
            applied = (GetWindowLong(window.Handle, GWL_EXSTYLE) & WS_EX_TOPMOST) != 0 == shouldBeTopmost;
        } while (!applied && clock.Elapsed < LayerTimeout);
        if (attempts > 1)
            WindowHoster.HostLog.Write("launch", $"cover in front={shouldBeTopmost} applied={applied} attempts={attempts} took={clock.ElapsedMilliseconds}ms");
    }
    static readonly TimeSpan LayerTimeout = TimeSpan.FromMilliseconds(30);
    const int GWL_EXSTYLE = -20;
    const int WS_EX_TOPMOST = 0x8;

    const nint HWND_TOPMOST = -1, HWND_NOTOPMOST = -2;

    const uint STARTF_USEPOSITION = 0x00000004;

    [StructLayout(LayoutKind.Sequential)]
    struct StartupInfo
    {
        public uint Size;
        public nint Reserved;
        public nint Desktop;
        public nint Title;
        public int X;
        public int Y;
        public int Width;
        public int Height;
        public int CharsWide;
        public int CharsHigh;
        public uint FillAttribute;
        public uint Flags;
        public ushort ShowWindow;
        public ushort Reserved2Size;
        public nint Reserved2;
        public nint StandardInput;
        public nint StandardOutput;
        public nint StandardError;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct ProcessInformation
    {
        public nint Process;
        public nint Thread;
        public uint ProcessId;
        public uint ThreadId;
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateProcessW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CreateProcess(
        string application, char* commandLine, nint processAttributes, nint threadAttributes,
        [MarshalAs(UnmanagedType.Bool)] bool inheritHandles, uint flags, nint environment, string? directory,
        ref StartupInfo startup, out ProcessInformation information
    );

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint handle);

    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static partial int GetWindowLong(nint window, int index);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPos(nint window, nint insertAfter, int x, int y, int width, int height, uint flags);
}