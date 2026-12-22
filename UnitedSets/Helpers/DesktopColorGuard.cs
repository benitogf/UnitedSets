using System.Runtime.InteropServices;
using System.Threading;
using WindowHoster;

namespace UnitedSets.Helpers;

/// <summary>
/// Some games change the gamma ramp, which Windows applies to the whole screen even when the game is windowed.
/// This remembers the ramps from before a game was started and puts them back while games are hosted.
/// </summary>
static partial class DesktopColorGuard
{
    // Reading takes well under a millisecond, but Windows needs about 30ms to apply a change
    const int PollMs = 15;
    // Games change the colors when they start and when they get or lose the focus
    static readonly TimeSpan WatchCloselyFor = TimeSpan.FromSeconds(3);
    const int IdlePolls = 500 / PollMs;
    // Drivers round the values they store, so an untouched ramp does not read back exactly
    const int Tolerance = 512;
    const int RampLength = 3 * 256;

    static readonly Lock Sync = new();
    static Dictionary<string, ushort[]> baseline = [];
    static int launching;
    static bool started;

    static bool HasHostedWindows
        => UnitedSetsApp.Current.Tabs.Count > 0;

    public static void Start()
    {
        if (started) return;
        started = true;
        CaptureBaseline();
        new Thread(WatchLoop) { IsBackground = true, Name = "Desktop Color Guard" }.Start();
    }

    /// <summary>
    /// Call around starting a game. It can change the colors long before its window becomes a tab.
    /// </summary>
    public static IDisposable BeginLaunch()
    {
        lock (Sync)
        {
            if (launching == 0 && !HasHostedWindows)
                CaptureBaseline();
            launching++;
        }
        return new LaunchScope();
    }

    sealed partial class LaunchScope : IDisposable
    {
        bool disposed;
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            lock (Sync) launching--;
        }
    }

    static void CaptureBaseline()
    {
        Dictionary<string, ushort[]> ramps = [];
        foreach (var display in GetDisplays())
            if (ReadRamp(display) is { } ramp)
                ramps[display] = ramp;
        lock (Sync) baseline = ramps;
    }

    static void WatchLoop()
    {
        nint lastForeground = 0;
        long lastChange = 0;
        var skipped = 0;
        while (true)
        {
            Thread.Sleep(PollMs);
            var foreground = GetForegroundWindow();
            if (foreground != lastForeground || launching > 0)
            {
                lastForeground = foreground;
                lastChange = System.Diagnostics.Stopwatch.GetTimestamp();
            }
            if (System.Diagnostics.Stopwatch.GetElapsedTime(lastChange) > WatchCloselyFor && ++skipped < IdlePolls) continue;
            skipped = 0;
            if (!UnitedSetsApp.Current.Settings.KeepDesktopColors.Value) continue;
            lock (Sync)
            {
                if (launching == 0 && !HasHostedWindows) continue;
                foreach (var (display, wanted) in baseline)
                {
                    if (ReadRamp(display) is not { } current || IsSame(current, wanted)) continue;
                    var restored = WriteRamp(display, wanted);
                    HostLog.Write("color", $"{display} was changed, restored={restored}");
                    lastChange = System.Diagnostics.Stopwatch.GetTimestamp();
                }
            }
        }
    }

    static bool IsSame(ushort[] a, ushort[] b)
    {
        for (var i = 0; i < RampLength; i++)
            if (Math.Abs(a[i] - b[i]) > Tolerance) return false;
        return true;
    }

    static ushort[]? ReadRamp(string display)
    {
        var ramp = new ushort[RampLength];
        return WithDisplay(display, dc => GetDeviceGammaRamp(dc, ramp)) ? ramp : null;
    }

    static bool WriteRamp(string display, ushort[] ramp)
        => WithDisplay(display, dc => SetDeviceGammaRamp(dc, ramp));

    static bool WithDisplay(string display, Func<nint, bool> action)
    {
        var dc = CreateDC(display, display, 0, 0);
        if (dc == 0) return false;
        try { return action(dc); }
        finally { _ = DeleteDC(dc); }
    }

    static unsafe List<string> GetDisplays()
    {
        const uint attachedToDesktop = 1;
        List<string> displays = [];
        var device = new DisplayDevice { Size = (uint)sizeof(DisplayDevice) };
        for (uint i = 0; EnumDisplayDevices(0, i, ref device, 0); i++)
            if ((device.StateFlags & attachedToDesktop) != 0)
                displays.Add(new string(device.DeviceName));
        return displays;
    }

    [StructLayout(LayoutKind.Sequential)]
    unsafe struct DisplayDevice
    {
        public uint Size;
        public fixed char DeviceName[32];
        public fixed char DeviceString[128];
        public uint StateFlags;
        public fixed char DeviceId[128];
        public fixed char DeviceKey[128];
    }

    [LibraryImport("user32.dll", EntryPoint = "EnumDisplayDevicesW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool EnumDisplayDevices(nint device, uint index, ref DisplayDevice info, uint flags);

    [LibraryImport("user32.dll")]
    private static partial nint GetForegroundWindow();

    [LibraryImport("gdi32.dll", EntryPoint = "CreateDCW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateDC(string driver, string device, nint port, nint mode);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteDC(nint dc);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetDeviceGammaRamp(nint dc, [Out] ushort[] ramp);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetDeviceGammaRamp(nint dc, ushort[] ramp);
}
