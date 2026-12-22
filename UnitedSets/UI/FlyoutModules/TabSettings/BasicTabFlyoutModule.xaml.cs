using UnitedSets.Tabs;

namespace UnitedSets.UI.FlyoutModules;

public sealed partial class BasicTabFlyoutModule
{
    public BasicTabFlyoutModule(TabBase TabBase)
    {
        this.TabBase = TabBase;
        InitializeComponent();
        AppearancePicker.Show(TabBase.Color, TabBase.CustomIcon);
    }
    readonly TabBase TabBase;

    void AppearanceChanged()
    {
        TabBase.Color = AppearancePicker.SelectedColor;
        TabBase.CustomIcon = AppearancePicker.SelectedIcon;
    }

    [Event(typeof(TextChangedEventHandler))]
    private void TabNameTextBoxChanged()
    {
        TabBase.CustomTitle = TabNameTextBox.Text;
    }

    [Event(typeof(RoutedEventHandler))]
    private void TabNameReset()
    {
        TabNameTextBox.Text = "";
    }
}
