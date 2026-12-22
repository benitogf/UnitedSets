using Microsoft.UI.Text;
using UnitedSets.Apps;
using UnitedSets.Configurations;
using UnitedSets.Helpers;
using UnitedSets.Terminals;

namespace UnitedSets.UI.Controls;

[QuickMarkup("""
    private bool ShouldUseSplitButton = true;
    <root @SizeChanged+=`UpdateShouldUseSplitButtion()` @Loaded+=`UpdateShouldUseSplitButtion()`>
        if (`ShouldUseSplitButton`)
            <SplitButton
                Padding=0 Height=24
                StretchH
                HorizontalContentAlignment=Center VerticalContentAlignment=Center
                @Click+=`OnAddTabClick()`
                Flyout=`menu`
            >
                <FontIcon Glyph=`"\uE710"` FontSize=12 />
            </SplitButton>
        else
            smallBtn = <Button
                Padding=5 StretchH
                Content = <SymbolIcon Symbol=Add />
                ContextFlyout=`menu`
                @Click+=`OnSimplifiedAddTabClick()`
            />
    </root>
    """)]
partial class AddTabSplitButton : Grid
{
    readonly MenuFlyout menu = new()
    {
        Placement = Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.BottomEdgeAlignedLeft,
        ShouldConstrainToRootBounds = false
    };
    readonly Dictionary<string, Microsoft.UI.Xaml.Media.Imaging.BitmapImage?> icons = [];

    public AddTabSplitButton()
    {
        // The measures of Windows Terminal
        Resources["SplitButtonBackground"] = Application.Current.Resources["AddTabBrush"];
        Resources["SplitButtonBorderBrush"] = Resources["SplitButtonBorderBrushPointerOver"] = Resources["SplitButtonBorderBrushPressed"] = new SolidColorBrush(Colors.Transparent);
        Resources["SplitButtonPrimaryButtonSize"] = Resources["SplitButtonSecondaryButtonSize"] = 31d;
        menu.Opening += (_, _) => UpdateMenu();
        // An empty flyout does not open
        UpdateMenu();
        Init();
    }
    void UpdateShouldUseSplitButtion()
    {
        ShouldUseSplitButton = ActualWidth >= 50;
    }
    void OnSimplifiedAddTabClick()
    {
        if (UnitedSetsApp.Current.HasDefaultTab)
            UnitedSetsApp.Current.OpenDefaultTab();
        else
            menu.ShowAt(smallBtn);
    }
    static void OnAddTabClick() => UnitedSetsApp.Current.OpenDefaultTab();
    void UpdateMenu()
    {
        var app = UnitedSetsApp.Current;
        var profiles = app.LaunchProfiles;
        var defaultProfile = app.DefaultLaunchProfile;

        menu.Items.Clear();
        foreach (var profile in profiles)
        {
            var item = AddItem(profile.Name, "", () => app.LaunchAsTab(profile), isDefault: profile == defaultProfile);
            SetAppIcon(item, string.IsNullOrWhiteSpace(profile.TabIcon) ? profile.Executable : profile.TabIcon);
        }
        if (profiles.Count > 0)
            menu.Items.Add(new MenuFlyoutSeparator());
        var terminals = TerminalProfiles.GetAll();
        foreach (var terminal in terminals)
        {
            var item = AddItem(terminal.Name, "", () => app.OpenTerminal(terminal), isDefault: terminal == app.DefaultTerminal);
            SetAppIcon(item, terminal.Icon);
        }
        if (terminals.Count > 0)
            menu.Items.Add(new MenuFlyoutSeparator());
        AddItem("Add window...", "\uE710", app.OpenAddTabDialog, isDefault: !app.HasDefaultTab);
        menu.Items.Add(new MenuFlyoutSeparator());

        var openSet = new MenuFlyoutSubItem { Text = "Open set", Icon = new FontIcon { Glyph = "\uE838" } };
        foreach (var name in SavedSet.GetNames())
        {
            var item = new MenuFlyoutItem { Text = name };
            item.Click += (_, _) => app.OpenSet(name);
            openSet.Items.Add(item);
        }
        if (openSet.Items.Count > 0)
        {
            openSet.Items.Add(new MenuFlyoutSeparator());
            var openFolder = new MenuFlyoutItem { Text = "Show files" };
            openFolder.Click += (_, _) => System.Diagnostics.Process.Start("explorer.exe", $"\"{SavedSet.Folder}\"");
            openSet.Items.Add(openFolder);
        }
        else
            openSet.IsEnabled = false;
        menu.Items.Add(openSet);
        AddItem("Save set...", "\uE74E", () => new SaveSetFlyout().ShowAt(this)).IsEnabled = app.Tabs.Count > 0;
        menu.Items.Add(new MenuFlyoutSeparator());
        AddItem("Settings", "\uE713", () => app.Settings.LaunchSettings(app.MainWindow));
    }
    async void SetAppIcon(MenuFlyoutItem item, string icon)
    {
        if (TabIcon.GetGlyph(icon) is { Length: > 0 } glyph)
        {
            item.Icon = new FontIcon { Glyph = glyph };
            return;
        }
        if (!icons.TryGetValue(icon, out var image))
            icons[icon] = image = await TabIcon.LoadImageAsync(icon);
        if (image is not null)
            item.Icon = new ImageIcon { Source = image };
    }
    MenuFlyoutItem AddItem(string text, string glyph, Action onClick, bool isDefault = false)
    {
        var item = new MenuFlyoutItem { Text = text };
        if (glyph.Length > 0)
            item.Icon = new FontIcon { Glyph = glyph };
        if (isDefault)
            item.FontWeight = FontWeights.SemiBold;
        item.Click += (_, _) => onClick();
        menu.Items.Add(item);
        return item;
    }
}
