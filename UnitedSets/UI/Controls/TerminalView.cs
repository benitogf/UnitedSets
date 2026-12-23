using System.Runtime.InteropServices;
using System.Text;
using Microsoft.UI.Xaml.Controls.Primitives;
using UnitedSets.Mvvm.Services;
using UnitedSets.Terminals;
using Windows.ApplicationModel.DataTransfer;
using Windows.System;
using WindowHoster;

namespace UnitedSets.UI.Controls;

enum TerminalCommandKind { NewTab, DuplicateTab, CloseTab, MoveTab, SelectTab }
/// <param name="Value">How many tabs to move, or the index of the tab. -1 is the last one.</param>
readonly record struct TerminalCommand(TerminalCommandKind Kind, int Value = 0);

/// <summary>
/// Shows the terminal engine, which draws into a window of its own, and passes the input of the user to it.
/// </summary>
public sealed partial class TerminalView : Grid
{
    const double ScrollBarWidth = 12;
    static readonly TimeSpan ScrollBarDuration = TimeSpan.FromSeconds(1.2);
    const int MinFontSize = 6, MaxFontSize = 48;
    const int LinesPerNotch = 3;
    const int MinOpacity = UnitedSetsAppSettings.MinTerminalOpacity;

    /// <summary>The user typed or pasted something, or the terminal answered the program.</summary>
    internal event Action<string>? Input;
    internal event Action<int, int>? CellsChanged;
    /// <summary>A shortcut that is not for the program in the terminal.</summary>
    internal event Action<TerminalCommand>? CommandRequested;

    readonly TerminalProfile profile;
    readonly TerminalOutputWatcher watcher;
    readonly Border place = new(), edge = new();
    readonly SolidColorBrush edgeBrush;
    Color background;
    static UnitedSetsAppSettings Settings => UnitedSetsApp.Current.Settings;
    static Settings.Setting[] UsedSettings => [Settings.TerminalBackground, Settings.TransparentTerminalOpacity, Settings.AcrylicTerminalOpacity];
    /// <summary>Whether what is behind the terminal should be blurred.</summary>
    internal static bool UsesAcrylic => Settings.TerminalBackground.Value is TerminalBackground.Acrylic;
    static int UsualOpacity => (UsesAcrylic ? Settings.AcrylicTerminalOpacity : Settings.TransparentTerminalOpacity).Value;
    int opacity;
    readonly ScrollBar scrollBar = new()
    {
        Orientation = Orientation.Vertical,
        IndicatorMode = ScrollingIndicatorMode.MouseIndicator,
        Width = ScrollBarWidth,
        HorizontalAlignment = HorizontalAlignment.Right,
        SmallChange = 1,
        IsTabStop = false
    };
    // The terminal takes all of the space, and makes room at its edge only while the scroll bar is used
    readonly Grid scrollBarArea = new() { Visibility = Visibility.Collapsed };
    readonly double scrollBarOverlap;
    readonly Microsoft.UI.Dispatching.DispatcherQueueTimer scrollBarTimer;
    bool isPointerOverScrollBar;
    readonly System.Threading.Lock sync = new();
    // They have to live as long as the engine can call them
    readonly TerminalEngine.ScrollCallback onScroll;
    readonly TerminalEngine.WriteCallback onWrite;
    readonly SubclassProc onMessage;
    // The engine moves its window to the corner of the window around it, so it gets one that has the right place
    nint frame, window, terminal;
    int fontSize;
    double scale;
    int viewTop, viewHeight, bufferSize;
    int wheelRemainder;
    bool swallowCharacter, isShown, updatingScrollBar, isDisposed;
    PixelRect lastPlace;
    int lastVisibleWidth;

    internal TerminalView(TerminalProfile profile, TerminalOutputWatcher watcher)
    {
        this.profile = profile;
        this.watcher = watcher;
        fontSize = profile.FontSize;
        (onScroll, onWrite, onMessage) = (OnScroll, OnWrite, OnMessage);
        // So it gets the pointer
        Background = new SolidColorBrush(Colors.Transparent);
        var padding = profile.Padding;
        place.Margin = padding;
        // Only around the terminal, because it would be visible through it
        edge.BorderThickness = padding;
        background = profile.Colors.Background;
        edge.BorderBrush = edgeBrush = new(background);
        opacity = UsualOpacity;
        foreach (var setting in UsedSettings)
            setting.PropertyChanged += OnSettingChanged;
        // The space around the terminal belongs to it too
        watcher.BackgroundChanged += color => DispatcherQueue.TryEnqueue(() => edgeBrush.Color = background = color ?? profile.Colors.Background);
        Children.Add(edge);
        Children.Add(place);
        scrollBarOverlap = Math.Max(0, ScrollBarWidth - padding.Right);
        scrollBarArea.Children.Add(new Border { Width = scrollBarOverlap, Margin = new(0, 0, padding.Right, 0), HorizontalAlignment = HorizontalAlignment.Right, Background = edgeBrush });
        scrollBarArea.Children.Add(scrollBar);
        scrollBarArea.HorizontalAlignment = HorizontalAlignment.Right;
        scrollBarArea.PointerEntered += (_, _) => isPointerOverScrollBar = true;
        scrollBarArea.PointerExited += (_, _) => isPointerOverScrollBar = false;
        scrollBarTimer = DispatcherQueue.CreateTimer();
        scrollBarTimer.Interval = ScrollBarDuration;
        scrollBarTimer.Tick += (_, _) =>
        {
            if (!isPointerOverScrollBar) HideScrollBar();
        };
        Children.Add(scrollBarArea);
        scrollBar.ValueChanged += (_, e) =>
        {
            if (!updatingScrollBar) ScrollTo((int)Math.Round(e.NewValue));
        };
        place.LayoutUpdated += (_, _) => UpdatePlace();
        PointerPressed += (_, _) => FocusTerminal();
        PointerMoved += (_, e) =>
        {
            if (e.GetCurrentPoint(this).Position.X >= ActualWidth - ScrollBarWidth) ShowScrollBar();
        };
        Loaded += (_, _) =>
        {
            XamlRoot.Changed -= OnXamlRootChanged;
            XamlRoot.Changed += OnXamlRootChanged;
        };
        Unloaded += (_, _) =>
        {
            if (XamlRoot is not null) XamlRoot.Changed -= OnXamlRootChanged;
        };
    }

    nint HostWindow => XamlRoot is null ? 0 : (nint)XamlRoot.ContentIslandEnvironment.AppWindowId.Value;
    void OnXamlRootChanged(XamlRoot sender, XamlRootChangedEventArgs args)
    {
        if (terminal != 0 && scale != sender.RasterizationScale) ApplyTheme();
        UpdatePlace();
    }

    /// <summary>Whether the user looks at this tab. The window would cover the other ones.</summary>
    internal bool IsShown
    {
        get => isShown;
        set
        {
            if (isShown == value) return;
            isShown = value;
            UpdatePlace();
            if (frame != 0) _ = ShowWindow(frame, value ? SW_SHOWNA : SW_HIDE);
        }
    }

    internal void FocusTerminal()
    {
        if (window != 0 && isShown) _ = SetFocus(window);
    }

    internal void Write(string output)
    {
        // The engine would read a zero as the end
        if (output.Contains('\0')) output = output.Replace("\0", "");
        lock (sync)
            if (terminal != 0)
                TerminalEngine.TerminalSendOutput(terminal, output);
    }

    void Create()
    {
        const uint WS_CHILD = 0x40000000, WS_CLIPCHILDREN = 0x02000000, WS_CLIPSIBLINGS = 0x04000000, SS_BLACKRECT = 4;
        frame = CreateWindowEx(0, "STATIC", null, WS_CHILD | WS_CLIPCHILDREN | WS_CLIPSIBLINGS | SS_BLACKRECT, 0, 0, 1, 1, HostWindow, 0, 0, 0);
        if (frame == 0) throw new Win32Exception(Marshal.GetLastPInvokeError());
        Marshal.ThrowExceptionForHR(TerminalEngine.CreateTerminal(frame, out window, out terminal));
        TerminalEngine.TerminalRegisterScrollCallback(terminal, Marshal.GetFunctionPointerForDelegate(onScroll));
        TerminalEngine.TerminalRegisterWriteCallback(terminal, Marshal.GetFunctionPointerForDelegate(onWrite));
        if (!SetWindowSubclass(window, Marshal.GetFunctionPointerForDelegate(onMessage), 1, 0))
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        ApplyTheme();
        if (isShown) _ = ShowWindow(frame, SW_SHOWNA);
    }

    void OnSettingChanged(object? sender, PropertyChangedEventArgs e)
    {
        SetOpacity(UsualOpacity);
    }
    void SetOpacity(int percent)
    {
        percent = Math.Clamp(percent, MinOpacity, 100);
        if (opacity == percent) return;
        opacity = percent;
        if (terminal == 0) return;
        ApplyTheme();
        UpdatePlace();
    }

    // The engine always draws an opaque background, so the whole window is made translucent. That includes the text,
    // so its colors are brightened by as much as they lose.
    void ApplyOpacity()
    {
        const int GWL_EXSTYLE = -20, WS_EX_LAYERED = 0x00080000;
        const uint LWA_ALPHA = 2;
        edgeBrush.Opacity = opacity / 100d;
        var style = GetWindowLong(frame, GWL_EXSTYLE);
        _ = SetWindowLong(frame, GWL_EXSTYLE, opacity < 100 ? style | WS_EX_LAYERED : style & ~WS_EX_LAYERED);
        if (opacity < 100)
            _ = SetLayeredWindowAttributes(frame, 0, (byte)Math.Round(255 * opacity / 100d), LWA_ALPHA);
    }
    Color Brighten(Color color)
    {
        // About what is behind the terminal: a dark blur
        const double behind = 40;
        var share = opacity / 100d;
        return Color.FromArgb(255, Adjust(color.R), Adjust(color.G), Adjust(color.B));
        byte Adjust(byte value) => (byte)Math.Clamp((value - (1 - share) * behind) / share, 0, 255);
    }

    unsafe void ApplyTheme()
    {
        ApplyOpacity();
        scale = XamlRoot.RasterizationScale;
        var colors = profile.Colors;
        var theme = new TerminalEngine.Theme
        {
            Background = ToNative(background),
            Foreground = ToNative(Brighten(colors.Foreground)),
            SelectionBackground = ToNative(colors.SelectionBackground),
            CursorStyle = profile.CursorShape switch { "underscore" or "doubleUnderscore" => 3, "filledBox" or "emptyBox" or "vintage" => 1, _ => 5 }
        };
        for (var i = 0; i < colors.Table.Length; i++)
            theme.Colors[i] = ToNative(Brighten(colors.Table[i]));
        TerminalEngine.TerminalSetTheme(terminal, theme, profile.FontFace, fontSize, (int)Math.Round(96 * scale));
        // The number of cells can be different now
        lastPlace = default;

        static uint ToNative(Color color) => (uint)(color.R | color.G << 8 | color.B << 16);
    }

    void UpdatePlace()
    {
        if (isDisposed || HostWindow == 0 || place.ActualWidth < 1 || place.ActualHeight < 1) return;
        if (terminal == 0)
            try { Create(); }
            catch (Exception e) when (e is Win32Exception or COMException or DllNotFoundException)
            {
                HostLog.Write("terminal", $"could not be created: {e.Message}");
                Dispose();
                return;
            }
        var position = place.TransformToVisual(null).TransformPoint(default);
        var offset = HostContent.GetOffset(XamlRoot);
        var (left, top) = ((int)Math.Round(position.X * scale), (int)Math.Round(position.Y * scale));
        PixelRect next = new(left + offset.X, top + offset.Y,
            (int)Math.Round((position.X + place.ActualWidth) * scale) - left, (int)Math.Round((position.Y + place.ActualHeight) * scale) - top);
        // The terminal keeps its size and is cut off, because a new size would wrap its lines again
        var visibleWidth = next.Width - (scrollBarArea.Visibility is Visibility.Visible ? (int)Math.Round(scrollBarOverlap * scale) : 0);
        if (next == lastPlace && visibleWidth == lastVisibleWidth) return;
        var resized = (next.Width, next.Height) != (lastPlace.Width, lastPlace.Height);
        (lastPlace, lastVisibleWidth) = (next, visibleWidth);
        const uint SWP_NOACTIVATE = 0x0010, SWP_NOOWNERZORDER = 0x0200;
        // On top of the content of our window, which fills all of it
        _ = SetWindowPos(frame, 0, next.X, next.Y, visibleWidth, next.Height, SWP_NOACTIVATE | SWP_NOOWNERZORDER);
        if (!resized) return;
        if (TerminalEngine.TerminalTriggerResize(terminal, next.Width, next.Height, out var cells) < 0) return;
        CellsChanged?.Invoke(cells.Columns, cells.Rows);
    }

    void OnWrite(nint text)
    {
        try
        {
            if (Marshal.PtrToStringUni(text) is { Length: > 0 } input)
                Input?.Invoke(input);
        }
        finally { Marshal.FreeCoTaskMem(text); }
    }

    // Called on the thread that writes the output, often many times in a row
    int scrollUpdateQueued;
    void OnScroll(int top, int height, int size)
    {
        (viewTop, viewHeight, bufferSize) = (top, height, size);
        if (System.Threading.Interlocked.Exchange(ref scrollUpdateQueued, 1) == 0)
            DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, UpdateScrollBar);
    }
    void UpdateScrollBar()
    {
        System.Threading.Volatile.Write(ref scrollUpdateQueued, 0);
        updatingScrollBar = true;
        scrollBar.Maximum = Math.Max(0, bufferSize - viewHeight);
        scrollBar.ViewportSize = viewHeight;
        scrollBar.LargeChange = Math.Max(1, viewHeight - 1);
        scrollBar.Value = viewTop;
        updatingScrollBar = false;
        if (!CanScroll) HideScrollBar();
    }
    bool CanScroll => bufferSize > viewHeight;
    void ShowScrollBar()
    {
        if (!CanScroll) return;
        scrollBarArea.Visibility = Visibility.Visible;
        // From the start again if it was running
        scrollBarTimer.Stop();
        scrollBarTimer.Start();
        UpdatePlace();
    }
    void HideScrollBar()
    {
        scrollBarTimer.Stop();
        isPointerOverScrollBar = false;
        scrollBarArea.Visibility = Visibility.Collapsed;
        UpdatePlace();
    }
    void ScrollTo(int top)
    {
        if (terminal == 0) return;
        // The engine only tells us about scrolling that it did on its own
        viewTop = Math.Clamp(top, 0, Math.Max(0, bufferSize - viewHeight));
        TerminalEngine.TerminalUserScroll(terminal, viewTop);
        UpdateScrollBar();
        ShowScrollBar();
    }

    /// <summary>The user wants to see what is typed.</summary>
    void ScrollToEnd()
    {
        if (viewTop < bufferSize - viewHeight) ScrollTo(bufferSize);
    }

    nint OnMessage(nint hwnd, uint message, nint wParam, nint lParam, nuint id, nint data)
    {
        const uint WM_SETFOCUS = 0x0007, WM_KILLFOCUS = 0x0008, WM_KEYDOWN = 0x0100, WM_KEYUP = 0x0101, WM_CHAR = 0x0102,
            WM_SYSKEYDOWN = 0x0104, WM_SYSKEYUP = 0x0105, WM_MOUSEMOVE = 0x0200, WM_LBUTTONDOWN = 0x0201, WM_RBUTTONDOWN = 0x0204, WM_MOUSEWHEEL = 0x020A;
        if (terminal == 0) return DefSubclassProc(hwnd, message, wParam, lParam);
        var scanCode = (ushort)((lParam >> 16) & 0xFF);
        var flags = (ushort)((lParam >> 16) & 0xFF00);
        switch (message)
        {
            case WM_SETFOCUS:
                TerminalEngine.TerminalSetFocused(terminal, true);
                break;
            case WM_KILLFOCUS:
                TerminalEngine.TerminalSetFocused(terminal, false);
                break;
            case WM_LBUTTONDOWN:
                _ = SetFocus(window);
                break;
            case WM_MOUSEMOVE:
                const int MK_LBUTTON = 1;
                // Not while text is being selected up to the end of the line
                if ((short)lParam >= lastPlace.Width - ScrollBarWidth * scale && (wParam & MK_LBUTTON) == 0) ShowScrollBar();
                break;
            case WM_KEYDOWN or WM_SYSKEYDOWN:
                swallowCharacter = HandleShortcut((VirtualKey)wParam);
                if (swallowCharacter) return 0;
                if ((VirtualKey)wParam is not (VirtualKey.Shift or VirtualKey.Control or VirtualKey.Menu or VirtualKey.LeftWindows or VirtualKey.RightWindows))
                    ScrollToEnd();
                TerminalEngine.TerminalSendKeyEvent(terminal, (ushort)wParam, scanCode, flags, true);
                break;
            case WM_KEYUP or WM_SYSKEYUP:
                TerminalEngine.TerminalSendKeyEvent(terminal, (ushort)wParam, scanCode, flags, false);
                break;
            case WM_CHAR:
                if (swallowCharacter) return 0;
                ScrollToEnd();
                TerminalEngine.TerminalSendCharEvent(terminal, (ushort)wParam, scanCode, flags);
                return 0;
            case WM_RBUTTONDOWN:
                _ = SetFocus(window);
                if (watcher.UsesMouse && !IsDown(VirtualKey.Shift)) break;
                if (TerminalEngine.TerminalIsSelectionActive(terminal)) Copy();
                else Paste();
                return 0;
            case WM_MOUSEWHEEL:
                var delta = (short)(wParam >> 16);
                if (IsDown(VirtualKey.Control) && IsDown(VirtualKey.Shift)) SetOpacity(opacity + 5 * Math.Sign(delta));
                else if (IsDown(VirtualKey.Control)) Zoom(Math.Sign(delta));
                else if (watcher.UsesMouse && !IsDown(VirtualKey.Shift)) break;
                else Scroll(delta);
                return 0;
        }
        return DefSubclassProc(hwnd, message, wParam, lParam);
    }

    void Scroll(int delta)
    {
        const int WHEEL_DELTA = 120;
        wheelRemainder += delta * LinesPerNotch;
        var lines = wheelRemainder / WHEEL_DELTA;
        wheelRemainder %= WHEEL_DELTA;
        if (lines == 0) return;
        if (!watcher.IsFullScreen)
        {
            ScrollTo(viewTop - lines);
            return;
        }
        if (!watcher.WantsArrowKeysForWheel) return;
        // Programs like "less" have nothing to scroll here, but understand the arrow keys
        const ushort enhanced = 0x0100, upScanCode = 0x48, downScanCode = 0x50;
        var (key, scanCode) = lines > 0 ? (VirtualKey.Up, upScanCode) : (VirtualKey.Down, downScanCode);
        for (var i = Math.Abs(lines); i > 0; i--)
        {
            TerminalEngine.TerminalSendKeyEvent(terminal, (ushort)key, scanCode, enhanced, true);
            TerminalEngine.TerminalSendKeyEvent(terminal, (ushort)key, scanCode, enhanced, false);
        }
    }

    static bool IsDown(VirtualKey key) => GetKeyState((int)key) < 0;

    // The same as in Windows Terminal
    bool HandleShortcut(VirtualKey key)
    {
        var (control, shift, alt) = (IsDown(VirtualKey.Control), IsDown(VirtualKey.Shift), IsDown(VirtualKey.Menu));
        if (alt)
        {
            if (!control || shift || key is < VirtualKey.Number1 or > VirtualKey.Number9) return false;
            CommandRequested?.Invoke(new(TerminalCommandKind.SelectTab, key == VirtualKey.Number9 ? -1 : key - VirtualKey.Number1));
            return true;
        }
        const VirtualKey plus = (VirtualKey)0xBB, minus = (VirtualKey)0xBD;
        switch (control, shift, key)
        {
            case (true, _, VirtualKey.C) or (true, false, VirtualKey.Insert):
                if (TerminalEngine.TerminalIsSelectionActive(terminal)) Copy();
                // Without a selection, Ctrl+C stops the program
                else if (!shift) return false;
                return true;
            case (true, _, VirtualKey.V) or (false, true, VirtualKey.Insert):
                Paste();
                return true;
            case (true, _, VirtualKey.Tab):
                CommandRequested?.Invoke(new(TerminalCommandKind.MoveTab, shift ? -1 : 1));
                return true;
            case (true, true, VirtualKey.T):
                CommandRequested?.Invoke(new(TerminalCommandKind.NewTab));
                return true;
            case (true, true, VirtualKey.D):
                CommandRequested?.Invoke(new(TerminalCommandKind.DuplicateTab));
                return true;
            case (true, true, VirtualKey.W):
                CommandRequested?.Invoke(new(TerminalCommandKind.CloseTab));
                return true;
            case (true, false, plus or VirtualKey.Add):
                Zoom(1);
                return true;
            case (true, false, minus or VirtualKey.Subtract):
                Zoom(-1);
                return true;
            case (true, false, VirtualKey.Number0 or VirtualKey.NumberPad0):
                Zoom(0);
                return true;
            case (true, true, VirtualKey.Up):
                ScrollTo(viewTop - 1);
                return true;
            case (true, true, VirtualKey.Down):
                ScrollTo(viewTop + 1);
                return true;
            case (true, true, VirtualKey.PageUp):
                ScrollTo(viewTop - viewHeight);
                return true;
            case (true, true, VirtualKey.PageDown):
                ScrollTo(viewTop + viewHeight);
                return true;
            case (true, true, VirtualKey.Home):
                ScrollTo(0);
                return true;
            case (true, true, VirtualKey.End):
                ScrollTo(bufferSize);
                return true;
            default:
                return false;
        }
    }

    /// <param name="direction">0 goes back to the size from the settings.</param>
    void Zoom(int direction)
    {
        var next = direction == 0 ? profile.FontSize : Math.Clamp(fontSize + direction, MinFontSize, MaxFontSize);
        if (next == fontSize) return;
        fontSize = next;
        ApplyTheme();
        UpdatePlace();
    }

    void Copy()
    {
        var pointer = TerminalEngine.TerminalGetSelection(terminal);
        var text = Marshal.PtrToStringUni(pointer);
        Marshal.FreeCoTaskMem(pointer);
        if (string.IsNullOrEmpty(text)) return;
        var data = new DataPackage();
        data.SetText(text);
        try
        {
            Clipboard.SetContent(data);
            // It should still be there after United Sets was closed
            Clipboard.Flush();
        }
        catch (COMException e) { HostLog.Write("terminal", $"clipboard is not available: {e.Message}"); }
    }

    async void Paste()
    {
        string text;
        try
        {
            var content = Clipboard.GetContent();
            if (!content.Contains(StandardDataFormats.Text))
            {
                // Some programs, for example Copilot, can take an image from the clipboard on their own
                Input?.Invoke("\x16");
                return;
            }
            text = await content.GetTextAsync();
        }
        catch (COMException e)
        {
            HostLog.Write("terminal", $"clipboard is not available: {e.Message}");
            return;
        }
        // Enter is a carriage return for programs. Other control characters could do more than just paste.
        StringBuilder clean = new(text.Length);
        foreach (var c in text.ReplaceLineEndings("\r"))
            if (c is '\r' or '\t' || !char.IsControl(c))
                clean.Append(c);
        if (clean.Length == 0) return;
        ScrollToEnd();
        Input?.Invoke(watcher.WantsPasteMarkers ? $"\x1b[200~{clean}\x1b[201~" : clean.ToString());
    }

    internal void Dispose()
    {
        if (isDisposed) return;
        isDisposed = true;
        foreach (var setting in UsedSettings)
            setting.PropertyChanged -= OnSettingChanged;
        scrollBarTimer.Stop();
        lock (sync)
        {
            if (terminal != 0)
            {
                _ = RemoveWindowSubclass(window, Marshal.GetFunctionPointerForDelegate(onMessage), 1);
                TerminalEngine.DestroyTerminal(terminal);
            }
            terminal = window = 0;
        }
        if (frame != 0) _ = DestroyWindow(frame);
        frame = 0;
    }

    readonly record struct PixelRect(int X, int Y, int Width, int Height);

    const int SW_HIDE = 0, SW_SHOWNA = 8;
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate nint SubclassProc(nint window, uint message, nint wParam, nint lParam, nuint id, nint data);
    [LibraryImport("comctl32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowSubclass(nint window, nint callback, nuint id, nint data);
    [LibraryImport("comctl32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool RemoveWindowSubclass(nint window, nint callback, nuint id);
    [LibraryImport("comctl32.dll")]
    private static partial nint DefSubclassProc(nint window, uint message, nint wParam, nint lParam);
    [LibraryImport("user32.dll", EntryPoint = "CreateWindowExW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateWindowEx(uint exStyle, string className, string? name, uint style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint parameter);
    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyWindow(nint window);
    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShowWindow(nint window, int command);
    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPos(nint window, nint insertAfter, int x, int y, int width, int height, uint flags);
    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static partial int GetWindowLong(nint window, int index);
    [LibraryImport("user32.dll", EntryPoint = "SetWindowLongW")]
    private static partial int SetWindowLong(nint window, int index, int value);
    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetLayeredWindowAttributes(nint window, uint colorKey, byte alpha, uint flags);
    [LibraryImport("user32.dll")]
    private static partial nint SetFocus(nint window);
    [LibraryImport("user32.dll")]
    private static partial short GetKeyState(int key);
}
