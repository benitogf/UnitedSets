using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using WindowHoster;

namespace UnitedSets.Helpers;

static partial class WindowContent
{
    static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(120);
    const int SamplesPerSide = 48;
    const double BlankShare = 0.97;

    /// <summary>
    /// Waits until the window shows more than a single color. Games are blank for a while after they start or resize.
    /// </summary>
    public static Task WaitUntilDrawnAsync(WindowEx window, TimeSpan timeout) => Task.Run(async () =>
    {
        var clock = Stopwatch.StartNew();
        var drawnInARow = 0;
        while (clock.Elapsed < timeout && window.IsValid)
        {
            drawnInARow = IsDrawn(window) ? drawnInARow + 1 : 0;
            if (drawnInARow == 2) break;
            await Task.Delay(PollInterval);
        }
        HostLog.Write("launch", $"window=0x{window.Handle:X} drawn={drawnInARow == 2} after {clock.ElapsedMilliseconds}ms");
    });

    static bool IsDrawn(WindowEx window)
    {
        var size = window.Bounds.Size;
        if (size.Width < SamplesPerSide || size.Height < SamplesPerSide) return false;
        using var bitmap = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppRgb);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            var dc = graphics.GetHdc();
            var captured = PrintWindow(window.Handle, dc, PW_RENDERFULLCONTENT);
            graphics.ReleaseHdc(dc);
            if (!captured) return false;
        }
        Dictionary<int, int> colors = [];
        for (var y = 0; y < SamplesPerSide; y++)
            for (var x = 0; x < SamplesPerSide; x++)
            {
                var pixel = bitmap.GetPixel(
                    (2 * x + 1) * size.Width / (2 * SamplesPerSide),
                    (2 * y + 1) * size.Height / (2 * SamplesPerSide)
                );
                // Close shades count as the same color
                var color = (pixel.R >> 4 << 8) | (pixel.G >> 4 << 4) | (pixel.B >> 4);
                colors[color] = colors.GetValueOrDefault(color) + 1;
            }
        return colors.Values.Max() < SamplesPerSide * SamplesPerSide * BlankShare;
    }

    const uint PW_RENDERFULLCONTENT = 2;

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PrintWindow(nint window, nint dc, uint flags);
}
