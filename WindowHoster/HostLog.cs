using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.UI.Dispatching;
namespace WindowHoster;

/// <summary>
/// Writes what the app and its hosted windows are doing to a file, to find out why something was slow or stuck.
/// Window titles are left out on purpose, since they can contain private information.
/// </summary>
public static partial class HostLog
{
    const int FilesToKeep = 10;
    const int SlowOperationMs = 50;
    const int StallMs = 500;

    static readonly BlockingCollection<string> Lines = new(10_000);
    static readonly ConcurrentDictionary<nint, uint> HostedWindows = [];
    static int uiThreadId;
    static volatile string? uiOperation;

    public static string Folder { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "UnitedSets", "logs"
    );

    /// <summary>Must be called on the UI thread.</summary>
    public static void Start(DispatcherQueue dispatcherQueue)
    {
        uiThreadId = Environment.CurrentManagedThreadId;
        new Thread(WriteLoop) { IsBackground = true, Name = "Log Writer" }.Start();
        new Thread(() => WatchUIThread(dispatcherQueue)) { IsBackground = true, Name = "UI Watchdog" }.Start();
        new Thread(SampleLoop) { IsBackground = true, Name = "Log Sampler" }.Start();
        Write("app", $"start pid={Environment.ProcessId} elevated={Environment.IsPrivilegedProcess} path={Environment.ProcessPath} os={Environment.OSVersion.Version} cpus={Environment.ProcessorCount}");
    }

    public static void Write(string category, string message)
        // Never wait here. Losing a line is better than slowing down what is being measured.
        => Lines.TryAdd($"{DateTime.Now:HH:mm:ss.fff} [{category}] {message}");

    public static void WindowAdded(nint window)
    {
        _ = GetWindowThreadProcessId(window, out var processId);
        HostedWindows[window] = processId;
        Write("window", $"added {Describe(window)}");
    }

    public static void WindowRemoved(nint window, string reason)
    {
        if (!HostedWindows.ContainsKey(window)) return;
        Write("window", $"removed {Describe(window)} reason={reason}");
        HostedWindows.TryRemove(window, out _);
    }

    /// <summary>
    /// Logs the operation if it is slow, and names it if the UI thread gets stuck in it.
    /// </summary>
    public static Operation Measure(string name, nint window = 0) => new(name, window);

    public readonly struct Operation : IDisposable
    {
        readonly string name;
        readonly nint window;
        readonly long start;
        readonly bool onUIThread;
        readonly string? outerOperation;
        internal Operation(string name, nint window)
        {
            this.name = name;
            this.window = window;
            start = Stopwatch.GetTimestamp();
            onUIThread = Environment.CurrentManagedThreadId == uiThreadId;
            if (!onUIThread) return;
            outerOperation = uiOperation;
            uiOperation = name;
        }
        public void Dispose()
        {
            if (onUIThread)
                uiOperation = outerOperation;
            var elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            if (elapsed >= SlowOperationMs)
                Write("slow", $"{name} took {elapsed:F0}ms thread={(onUIThread ? "UI" : "background")} {(window == 0 ? "" : Describe(window))}");
        }
    }

    public static bool IsNotResponding(nint window) => IsHungAppWindow(window);

    static string Describe(nint window)
        => $"hwnd=0x{window:X} pid={(HostedWindows.TryGetValue(window, out var processId) ? processId : 0)} responding={!IsHungAppWindow(window)}";

    static void WatchUIThread(DispatcherQueue dispatcherQueue)
    {
        using var answered = new AutoResetEvent(false);
        while (dispatcherQueue.TryEnqueue(DispatcherQueuePriority.High, () => answered.Set()))
        {
            var start = Stopwatch.GetTimestamp();
            if (!answered.WaitOne(StallMs))
            {
                Write("STALL", $"UI thread is stuck in: {uiOperation ?? "unknown"}. Hosted: {string.Join("; ", HostedWindows.Keys.Select(Describe))}");
                answered.WaitOne();
                Write("STALL", $"UI thread recovered after {Stopwatch.GetElapsedTime(start).TotalMilliseconds:F0}ms");
            }
            Thread.Sleep(250);
        }
    }

    static void SampleLoop()
    {
        const int intervalMs = 5000;
        ConcurrentDictionary<int, TimeSpan> lastCpu = [];
        while (true)
        {
            Thread.Sleep(intervalMs);
            if (HostedWindows.IsEmpty) continue;
            foreach (var processId in HostedWindows.Values.Select(x => (int)x).Append(Environment.ProcessId).Distinct())
            {
                try
                {
                    using var process = Process.GetProcessById(processId);
                    var cpu = process.TotalProcessorTime;
                    if (lastCpu.TryGetValue(processId, out var last))
                        Write("sample", $"{process.ProcessName} pid={processId} cpu={(cpu - last).TotalMilliseconds / intervalMs * 100:F0}% of one core, memory={process.WorkingSet64 >> 20}MB priority={process.PriorityClass}");
                    lastCpu[processId] = cpu;
                }
                catch (Exception e)
                {
                    Write("sample", $"pid={processId} unavailable: {e.Message}");
                }
            }
        }
    }

    static void WriteLoop()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            foreach (var old in new DirectoryInfo(Folder).GetFiles("*.log").OrderByDescending(x => x.LastWriteTimeUtc).Skip(FilesToKeep - 1))
                old.Delete();
            using var writer = new StreamWriter(Path.Combine(Folder, $"{DateTime.Now:yyyyMMdd-HHmmss}-{Environment.ProcessId}.log")) { AutoFlush = true };
            foreach (var line in Lines.GetConsumingEnumerable())
                writer.WriteLine(line);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Debug.WriteLine($"Logging stopped: {e}");
        }
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsHungAppWindow(nint window);

    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(nint window, out uint processId);
}
