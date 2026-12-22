using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;

namespace UnitedSets.UI.Controls;

/// <summary>
/// Minimize, maximize and close. The ones of Windows are either lower or higher than the tab row.
/// </summary>
public sealed partial class CaptionButtons : StackPanel
{
    AppWindow? window;

    public CaptionButtons()
    {
        InitializeComponent();
        // Windows handles this one, because it shows the snap layouts over it. The others are normal buttons:
        // after a click that minimizes the window, Windows ignores the next click on its own ones.
        UnitedSetsDragRegion.SetClientKind(MaximizeButton, NonClientRegionKind.Maximize);
        Loaded += OnLoaded;
    }

    void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (window is not null) return;
        window = AppWindow.GetFromWindowId(XamlRoot.ContentIslandEnvironment.AppWindowId);
        window.Changed += (_, x) =>
        {
            if (x.DidPresenterChange || x.DidSizeChange) UpdateMaximizeIcon();
        };
        UpdateMaximizeIcon();

        // The button itself does not get the pointer
        var pointer = InputNonClientPointerSource.GetForWindowId(window.Id);
        pointer.PointerEntered += (_, x) => ShowState(x, "PointerOver");
        pointer.PointerExited += (_, x) => ShowState(x, "Normal");
        pointer.PointerPressed += (_, x) => ShowState(x, "Pressed");
        pointer.PointerReleased += (_, x) => ShowState(x, "PointerOver");
    }

    void ShowState(NonClientPointerEventArgs args, string state)
    {
        if (args.RegionKind is NonClientRegionKind.Maximize)
            VisualStateManager.GoToState(MaximizeButton, state, true);
    }

    void UpdateMaximizeIcon()
        => MaximizeIcon.Glyph = window?.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Maximized } ? "\uE923" : "\uE922";

    void Minimize_Click(object sender, RoutedEventArgs e) => (window?.Presenter as OverlappedPresenter)?.Minimize();

    void Close_Click(object sender, RoutedEventArgs e)
    {
        const uint WM_CLOSE = 0x0010;
        if (window is not null)
            _ = PostMessage((nint)window.Id.Value, WM_CLOSE, 0, 0);
    }

    [LibraryImport("user32.dll", EntryPoint = "PostMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PostMessage(nint window, uint message, nint wParam, nint lParam);
}