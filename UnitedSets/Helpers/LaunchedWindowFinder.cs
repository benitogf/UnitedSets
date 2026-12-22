using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using WindowHoster;

namespace UnitedSets.Helpers;

/// <summary>
/// Finds the main window of a process we start, including when that process is only a launcher for another one.
/// Its windows are made invisible as soon as they are created, so the user does not see the app start up.
/// </summary>
sealed partial class LaunchedWindowFinder : IDisposable
{
    static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);
    static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(100);
    static readonly TimeSpan ConcealTimeout = TimeSpan.FromSeconds(10);
    // A window has to stay this long, so it is not one that only flashes during startup
    static readonly TimeSpan MinimumWindowAge = TimeSpan.FromMilliseconds(300);

    // Windows reuses process ids, so an old orphan can look like our child
    readonly HashSet<uint> existingProcesses = [.. EnumerateProcesses().Select(x => x.Id)];
    readonly TaskCompletionSource<uint> launched = new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly ConcurrentDictionary<nint, Task<bool>> concealed = [];
    readonly WindowEx cover;
    uint hookThreadId;
    volatile bool disposed;

    /// <summary>
    /// Create this before starting the process, so no window is missed.
    /// </summary>
    /// <param name="cover">Our window, which hides the new windows until they can be made invisible.</param>
    public LaunchedWindowFinder(WindowEx cover)
    {
        this.cover = cover;
        using var ready = new ManualResetEventSlim();
        new Thread(() => WatchNewWindows(ready)) { IsBackground = true, Name = "Launched Window Watcher" }.Start();
        ready.Wait();
    }

    public readonly record struct Result(nint Window, bool Concealed);

    /// <returns>The window, or a zero handle if the app exited or showed no window in time.</returns>
    public async Task<Result> WaitForMainWindowAsync(uint processId, CancellationToken cancellation)
    {
        launched.TrySetResult(processId);
        nint candidate = 0;
        var clock = Stopwatch.StartNew();
        var candidateSince = TimeSpan.Zero;
        while (clock.Elapsed < Timeout)
        {
            await Task.Delay(PollInterval, cancellation).ConfigureAwait(false);
            var family = GetFamily(processId, out var anyAlive);
            var window = FindMainWindow(family);
            if (window == 0 && !anyAlive) return default;
            if (window != candidate)
            {
                candidate = window;
                candidateSince = clock.Elapsed;
            }
            if (window == 0 || clock.Elapsed - candidateSince < MinimumWindowAge) continue;

            var isConcealed = false;
            if (concealed.TryGetValue(window, out var concealing) &&
                await Task.WhenAny(concealing, Task.Delay(ConcealTimeout, cancellation)).ConfigureAwait(false) == concealing)
            {
                isConcealed = await concealing.ConfigureAwait(false);
                // From here on the tab takes care of showing it
                concealed.TryRemove(window, out _);
            }
            return new(window, isConcealed);
        }
        return default;
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        launched.TrySetCanceled();
        const uint WM_QUIT = 0x0012;
        PostThreadMessage(hookThreadId, WM_QUIT, 0, 0);
        foreach (var (window, concealing) in concealed)
            _ = concealing.ContinueWith(
                x =>
                {
                    var left = WindowEx.FromWindowHandle(window);
                    if (!x.Result || !left.IsValid) return;
                    RegisteredWindow.UndoConceal(left);
                },
                TaskContinuationOptions.OnlyOnRanToCompletion
            );
    }

    void WatchNewWindows(ManualResetEventSlim ready)
    {
        const uint EVENT_OBJECT_CREATE = 0x8000, EVENT_OBJECT_SHOW = 0x8002;
        hookThreadId = GetCurrentThreadId();
        WinEventProc callback = (_, _, window, idObject, idChild, _, _) =>
        {
            if (disposed || idObject != 0 || idChild != 0) return;
            _ = GetWindowThreadProcessId(window, out var processId);
            if (existingProcesses.Contains(processId) || concealed.ContainsKey(window) || !CanBeMainWindow(window)) return;
            // It waits for the app to handle messages, which must not delay noticing the next window
            concealed.TryAdd(window, Task.Run(() => ConcealAsync(window, processId)));
        };
        var hook = SetWinEventHook(EVENT_OBJECT_CREATE, EVENT_OBJECT_SHOW, 0, callback, 0, 0, 0);
        ready.Set();
        while (GetMessage(out _, 0, 0, 0) > 0) { }
        _ = UnhookWinEvent(hook);
        GC.KeepAlive(callback);
    }

    async Task<bool> ConcealAsync(nint window, uint processId)
    {
        var start = Stopwatch.GetTimestamp();
        if (!GetFamily(await launched.Task, out _).Contains(processId)) return false;
        var wasVisible = IsWindowVisible(window);
        var needsCover = LooksLikeMainWindow(window);
        if (needsCover) CoveredLauncher.Cover(cover);
        bool success;
        try
        {
            success = RegisteredWindow.Conceal(WindowEx.FromWindowHandle(window));
        }
        finally
        {
            if (needsCover) CoveredLauncher.Uncover(cover);
        }
        if (success)
            HostLog.Write("launch", $"concealed window=0x{window:X} class={GetClassName(window)} took={Stopwatch.GetElapsedTime(start).TotalMilliseconds:F0}ms visible before={wasVisible} after={IsWindowVisible(window)}");
        return success;
    }

    HashSet<uint> GetFamily(uint rootId, out bool anyAlive)
    {
        HashSet<uint> family = [rootId];
        var processes = EnumerateProcesses();
        bool added;
        do
        {
            added = false;
            foreach (var (id, parentId) in processes)
                if (family.Contains(parentId) && !existingProcesses.Contains(id))
                    added |= family.Add(id);
        } while (added);
        anyAlive = processes.Any(x => family.Contains(x.Id));
        return family;
    }

    static nint FindMainWindow(HashSet<uint> family)
    {
        nint window = 0;
        while ((window = FindWindowEx(0, window, null, null)) != 0)
        {
            _ = GetWindowThreadProcessId(window, out var processId);
            if (family.Contains(processId) && IsWindowVisible(window) && !IsToolWindow(window) &&
                GetWindow(window, GW_OWNER) == 0 && GetWindowTextLength(window) > 0)
                return window;
        }
        return 0;
    }

    // Dialogs are left alone, because an app that fails to start tells the user with one
    static bool CanBeMainWindow(nint window)
        => GetAncestor(window, GA_ROOT) == window
        && GetWindow(window, GW_OWNER) == 0
        && !IsToolWindow(window)
        && GetClassName(window) is not "#32770";

    // Not the small hidden helper windows that many apps create
    static bool LooksLikeMainWindow(nint window)
        => (GetWindowLong(window, GWL_STYLE) & WS_CAPTION) == WS_CAPTION
        && WindowEx.FromWindowHandle(window).Bounds is { Width: > 200, Height: > 150 };

    static bool IsToolWindow(nint window) => (GetWindowLong(window, GWL_EXSTYLE) & WS_EX_TOOLWINDOW) != 0;

    static unsafe string GetClassName(nint window)
    {
        var buffer = stackalloc char[256];
        return new(buffer, 0, GetClassName(window, buffer, 256));
    }

    static List<(uint Id, uint ParentId)> EnumerateProcesses()
    {
        List<(uint, uint)> processes = [];
        var snapshot = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
        if (snapshot == -1) return processes;
        try
        {
            var entry = new ProcessEntry { Size = (uint)Marshal.SizeOf<ProcessEntry>() };
            for (var ok = Process32First(snapshot, ref entry); ok; ok = Process32Next(snapshot, ref entry))
                processes.Add((entry.ProcessId, entry.ParentProcessId));
        }
        finally
        {
            _ = CloseHandle(snapshot);
        }
        return processes;
    }

    const uint GW_OWNER = 4;
    const uint GA_ROOT = 2;
    const int GWL_STYLE = -16;
    const int GWL_EXSTYLE = -20;
    const int WS_CAPTION = 0x00C00000;
    const int WS_EX_TOOLWINDOW = 0x80;
    const uint TH32CS_SNAPPROCESS = 2;

    delegate void WinEventProc(nint hook, uint eventType, nint window, int idObject, int idChild, uint threadId, uint time);

    [StructLayout(LayoutKind.Sequential)]
    struct Message
    {
        public nint Window;
        public uint Id;
        public nint WParam;
        public nint LParam;
        public uint Time;
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    unsafe struct ProcessEntry
    {
        public uint Size;
        public uint Usage;
        public uint ProcessId;
        public nuint DefaultHeapId;
        public uint ModuleId;
        public uint Threads;
        public uint ParentProcessId;
        public int PriorityClassBase;
        public uint Flags;
        public fixed char ExeFile[260];
    }

    [LibraryImport("user32.dll")]
    private static partial nint SetWinEventHook(uint eventMin, uint eventMax, nint module, WinEventProc callback, uint processId, uint threadId, uint flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UnhookWinEvent(nint hook);

    [LibraryImport("user32.dll", EntryPoint = "GetMessageW")]
    private static partial int GetMessage(out Message message, nint window, uint filterMin, uint filterMax);

    [LibraryImport("user32.dll", EntryPoint = "PostThreadMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PostThreadMessage(uint threadId, uint message, nint wParam, nint lParam);

    [LibraryImport("kernel32.dll")]
    private static partial uint GetCurrentThreadId();

    [LibraryImport("user32.dll")]
    private static partial nint GetAncestor(nint window, uint flags);

    [LibraryImport("user32.dll", EntryPoint = "GetClassNameW")]
    private static unsafe partial int GetClassName(nint window, char* buffer, int length);

    [LibraryImport("user32.dll", EntryPoint = "FindWindowExW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint FindWindowEx(nint parent, nint childAfter, string? className, string? title);

    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(nint window, out uint processId);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowVisible(nint window);

    [LibraryImport("user32.dll")]
    private static partial nint GetWindow(nint window, uint command);

    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static partial int GetWindowLong(nint window, int index);

    [LibraryImport("user32.dll", EntryPoint = "GetWindowTextLengthW")]
    private static partial int GetWindowTextLength(nint window);

    [LibraryImport("kernel32.dll")]
    private static partial nint CreateToolhelp32Snapshot(uint flags, uint processId);

    [LibraryImport("kernel32.dll", EntryPoint = "Process32FirstW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool Process32First(nint snapshot, ref ProcessEntry entry);

    [LibraryImport("kernel32.dll", EntryPoint = "Process32NextW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool Process32Next(nint snapshot, ref ProcessEntry entry);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint handle);
}