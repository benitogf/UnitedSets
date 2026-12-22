using System;
namespace WindowHoster;

/// <summary>
/// Tells hosted windows when the user is dragging or resizing the window that hosts them.
/// </summary>
/// <remarks>
/// Moving another app's window waits until that app handles its messages. Some games do that only once per
/// second while unfocused, so they can not follow a drag. They are made transparent instead, which does not
/// wait, while the host shows their live thumbnail. The real window is placed once, when the drag ends.
/// </remarks>
public static class HostDrag
{
    static nint activeHost;
    internal static event Action<nint>? Started;
    public static event Action<nint>? Ended;
    public static bool IsActive => activeHost != 0;

    public static void Start(nint host)
    {
        if (activeHost == host) return;
        activeHost = host;
        HostLog.Write("drag", "start");
        Started?.Invoke(host);
    }
    public static void End(nint host)
    {
        if (activeHost != host) return;
        activeHost = 0;
        HostLog.Write("drag", "end");
        Ended?.Invoke(host);
    }
}
