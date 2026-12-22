using Microsoft.UI.Text;
using UnitedSets.Apps;
using UnitedSets.Configurations;
using UnitedSets.Tabs;
using WinWrapper.Input;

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
        Placement = Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.BottomEdgeAlignedRight,
        ShouldConstrainToRootBounds = false
    };
    public AddTabSplitButton()
    {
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
        if (Keyboard.IsShiftDown)
            AddSplitableTab();
        else if (UnitedSetsApp.Current.DefaultLaunchProfile is { } profile)
            UnitedSetsApp.Current.LaunchAsTab(profile);
        else
            menu.ShowAt(smallBtn);
    }
    void OnAddTabClick()
    {
        if (Keyboard.IsShiftDown)
            AddSplitableTab();
        else
            UnitedSetsApp.Current.OpenDefaultTab();
    }
    void UpdateMenu()
    {
        var app = UnitedSetsApp.Current;
        var profiles = app.LaunchProfiles;
        var defaultProfile = app.DefaultLaunchProfile;

        menu.Items.Clear();
        foreach (var profile in profiles)
            AddItem(profile.Name, () => app.LaunchAsTab(profile), isDefault: profile == defaultProfile);
        if (profiles.Count > 0)
            menu.Items.Add(new MenuFlyoutSeparator());
        AddItem("Add Window", app.OpenAddTabDialog, isDefault: defaultProfile is null);
        AddItem("Add Splitable Tab", AddSplitableTab);
        menu.Items.Add(new MenuFlyoutSeparator());

        if (profiles.Count > 0)
        {
            var defaultMenu = new MenuFlyoutSubItem { Text = "+ button opens" };
            AddDefaultChoice(defaultMenu, "Add Window", null, defaultProfile is null);
            foreach (var profile in profiles)
                AddDefaultChoice(defaultMenu, profile.Name, profile, profile == defaultProfile);
            menu.Items.Add(defaultMenu);
        }
        AddItem("Manage apps...", () => app.Settings.LaunchSettings(app.MainWindow));
    }
    void AddItem(string text, Action onClick, bool isDefault = false)
    {
        var item = new MenuFlyoutItem { Text = text };
        if (isDefault)
            item.FontWeight = FontWeights.Bold;
        item.Click += (_, _) => onClick();
        menu.Items.Add(item);
    }
    static void AddDefaultChoice(MenuFlyoutSubItem parent, string text, LaunchProfile? profile, bool isChecked)
    {
        var item = new RadioMenuFlyoutItem { Text = text, GroupName = "DefaultLaunchProfile", IsChecked = isChecked };
        item.Click += (_, _) => UnitedSetsApp.Current.SaveLaunchProfiles(UnitedSetsApp.Current.LaunchProfiles, profile?.Id);
        parent.Items.Add(item);
    }
    void AddSplitableTab()
    {
        var newTab = new CellTab(Constants.IsAltTabVisible);
        UnitedSetsApp.Current.Tabs.Add(newTab);
        UnitedSetsApp.Current.SelectedTab = newTab;
    }
}
