using System.Diagnostics;
using System.Runtime.InteropServices;
using WindowHoster;

namespace UnitedSets.UI.AppWindows;

// Windows shows an empty window first and the content some time later, and removes it at once when it is closed
partial class MainWindow
{
    static readonly TimeSpan FadeInDuration = TimeSpan.FromMilliseconds(180), FadeOutDuration = TimeSpan.FromMilliseconds(140), BackdropWarmUp = TimeSpan.FromMilliseconds(150);

    /// <summary>Call before the window is activated for the first time.</summary>
    void HideUntilDrawn()
    {
        SetCloaked(true);
        SetOpacity(0);
        ((FrameworkElement)Content).Loaded += OnLoaded;

        void OnLoaded(object sender, RoutedEventArgs e)
        {
            ((FrameworkElement)sender).Loaded -= OnLoaded;
            var frames = 0;
            CompositionTarget.Rendered += OnRendered;

            // The first ones do not have everything yet, for example the translucent background
            async void OnRendered(object? sender, RenderedEventArgs e)
            {
                if (++frames < 3) return;
                CompositionTarget.Rendered -= OnRendered;
                SetCloaked(false);
                // Windows only starts to draw the translucent background when it shows the window. It is black until then.
                SetOpacity(1 / 255d);
                await Task.Delay(BackdropWarmUp);
                await FadeAsync(0, 1, FadeInDuration);
                // Windows can draw it faster without this
                Win32Window[WinWrapper.Windowing.WindowExStyles.Layered] = false;
            }
        }
    }

    /// <summary>
    /// Fades out together with the app in the selected tab, which can take a while to close after that.
    /// </summary>
    async Task FadeOutAsync()
    {
        // The app is another window. Its picture in ours stays and fades too.
        HostDrag.Start(Win32Window.Handle);
        await FadeAsync(1, 0, FadeOutDuration);
        AppWindow.Hide();
    }

    async Task FadeAsync(double from, double to, TimeSpan duration)
    {
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed < duration)
        {
            var progress = clock.Elapsed / duration;
            // Slows down towards the end
            SetOpacity(from + (to - from) * (1 - Math.Pow(1 - progress, 3)));
            await Task.Delay(8);
        }
        SetOpacity(to);
    }

    void SetOpacity(double opacity)
    {
        const uint LWA_ALPHA = 2;
        Win32Window[WinWrapper.Windowing.WindowExStyles.Layered] = true;
        _ = SetLayeredWindowAttributes(Win32Window.Handle, 0, (byte)Math.Round(255 * opacity), LWA_ALPHA);
    }

    void SetCloaked(bool cloaked)
    {
        const uint DWMWA_CLOAK = 13;
        var value = cloaked ? 1 : 0;
        _ = DwmSetWindowAttribute(Win32Window.Handle, DWMWA_CLOAK, ref value, sizeof(int));
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetLayeredWindowAttributes(nint window, uint colorKey, byte alpha, uint flags);
    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(nint window, uint attribute, ref int value, int size);
}
