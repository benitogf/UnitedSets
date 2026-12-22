using System;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
namespace WindowHoster;

/// <summary>
/// Removes hosted windows from the taskbar without changing their style or owner, which games can react badly to.
/// </summary>
static class TaskbarButton
{
    static readonly Lazy<ITaskbarList?> Taskbar = new(() =>
    {
        try
        {
            var taskbar = (ITaskbarList)new TaskbarList();
            taskbar.HrInit();
            return taskbar;
        }
        catch (COMException e)
        {
            HostLog.Write("taskbar", $"not available: {e.Message}");
            return null;
        }
    });

    // The taskbar adds the button again some time after a window was shown or activated, later when the PC is busy
    static readonly int[] RemovalDelaysMs = [0, 20, 40, 60, 100, 300, 1000, 4000];
    static readonly ConcurrentDictionary<nint, int> Removals = [];

    public static void Remove(nint window)
    {
        if (window == 0) return;
        var removal = Removals.AddOrUpdate(window, 1, (_, last) => last + 1);
        _ = Task.Run(async () =>
        {
            foreach (var delay in RemovalDelaysMs)
            {
                await Task.Delay(delay);
                // Restored, or a newer removal has taken over
                if (!Removals.TryGetValue(window, out var current) || current != removal) return;
                Taskbar.Value?.DeleteTab(window);
            }
        });
    }
    public static void Restore(nint window)
    {
        Removals.TryRemove(window, out _);
        _ = Task.Run(() => Taskbar.Value?.AddTab(window));
    }

    [ComImport, Guid("56FDF344-FD6D-11d0-958A-006097C9A090"), ClassInterface(ClassInterfaceType.None)]
    class TaskbarList;

    [ComImport, Guid("56FDF342-FD6D-11d0-958A-006097C9A090"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ITaskbarList
    {
        void HrInit();
        [PreserveSig] int AddTab(nint window);
        [PreserveSig] int DeleteTab(nint window);
        [PreserveSig] int ActivateTab(nint window);
        [PreserveSig] int SetActiveAlt(nint window);
    }
}