using Microsoft.UI.Text;
using UnitedSets.Apps;
using UnitedSets.Configurations;
using UnitedSets.Helpers;

namespace UnitedSets.UI.Controls;

[QuickMarkup("""
    private bool ShouldUseSplitButton = true;
    <root @SizeChanged+=`UpdateShouldUseSplitButtion()` @Loaded+=`UpdateShouldUseSplitButtion()`>
        if (`ShouldUseSplitButton`)
            <SplitButton
                Padding=5 Height=30
                StretchH
                HorizontalContentAlignment=Center VerticalContentAlignment=Center
                @Click+=`OnAddTabClick()`
                Flyout=`menu`
            >
                <FluentSymbolIcon Symbol=Add20 Margin=`new(-2,-2,0,0)` />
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
        // Quiet until the pointer is over it
        foreach (var key in (string[])["SplitButtonBackground", "SplitButtonBorderBrush", "SplitButtonBorderBrushDivider"])
            Resources[key] = new SolidColorBrush(Colors.Transparent);
        menu.Opening += (_, _) => UpdateMenu();
        // An empty flyout does not open
        UpdateMenu();
        Init();
    }
    void UpdateShouldUseSplitButtion()
    {
        ShouldUseSplitButton = ActualWidth >= 70;
    }
    void OnSimplifiedAddTabClick()
    {
        if (UnitedSetsApp.Current.DefaultLaunchProfile is { } profile)
            UnitedSetsApp.Current.LaunchAsTab(profile);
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
        AddItem("Add window...", "\uE710", app.OpenAddTabDialog, isDefault: defaultProfile is null);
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
