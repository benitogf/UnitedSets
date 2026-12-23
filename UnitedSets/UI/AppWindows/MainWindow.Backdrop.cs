using UnitedSets.Tabs;
using UnitedSets.UI.Controls;
using WindowHoster;

namespace UnitedSets.UI.AppWindows;

partial class MainWindow
{
    WindowBackdrop? backdrop;

    void SetupBackdrop()
    {
        TransparentBackdrop.Prepare(Win32Window.Handle, WindowMessageMonitor);
        SystemBackdrop = new TransparentBackdrop();
        backdrop = new(Win32Window.Handle, RootGrid);
        Settings.TerminalBackground.PropertyChanged += (_, _) => UpdateBackdrop();
        // The row of tabs is lower while the window is maximized
        RootGrid.LayoutUpdated += (_, _) => UpdateBackdrop();
    }

    /// <summary>Lets the user see the desktop behind transparent terminals, and only there.</summary>
    internal void UpdateBackdrop()
    {
        if (RootGrid.XamlRoot is null) return;
        if (UnitedSetsApp.Current.SelectedTab is not TerminalTab || TerminalView.UsesAcrylic)
        {
            backdrop?.SetOpening(null);
            return;
        }
        var place = MainAreaPanel.GetMainAreaRectangle(RootGrid);
        var scale = RootGrid.XamlRoot.RasterizationScale;
        var offset = HostContent.GetOffset(RootGrid.XamlRoot);
        backdrop?.SetOpening(((int)Math.Round(place.X * scale) + offset.X, (int)Math.Round(place.Y * scale) + offset.Y));
    }
}
