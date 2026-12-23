using System.Drawing;
using Microsoft.UI.Xaml;
using Windows.Win32;
using Windows.Win32.Foundation;
namespace WindowHoster;

/// <summary>
/// Where the XAML content is in its window. It starts below the line that Windows draws at the top edge,
/// while the positions of other windows and thumbnails are relative to that edge.
/// </summary>
public static class HostContent
{
    /// <returns>In pixels.</returns>
    public static Point GetOffset(XamlRoot root)
    {
        var content = root.CoordinateConverter.ConvertLocalToScreen(new Windows.Foundation.Point());
        Point window = default;
        unsafe
        {
            _ = PInvoke.MapWindowPoints((HWND)(nint)root.ContentIslandEnvironment.AppWindowId.Value, default, &window, 1);
        }
        return new(content.X - window.X, content.Y - window.Y);
    }
}
