using CommunityToolkit.Mvvm.Input;
using UnitedSets.Configurations;
using UnitedSets.Mvvm.Services;
using UnitedSets.Settings;

namespace UnitedSets.UI.AppWindows;


public sealed partial class SettingsWindow : WinUIEx.WindowEx
{
    public UnitedSetsAppSettings Settings;

    public SettingsWindow(UnitedSetsAppSettings Settings, MainWindow mainWindow)
    {
        this.Settings = Settings;
        this.mainWindow = mainWindow;
        this.InitializeComponent();
        //themeCntrl.Visibility = USConfig.FLAGS_THEME_CHOICE_ENABLED ? Visibility.Visible : Visibility.Collapsed;
        gridMain.DataContext = this;//we have to use normal bindings for anything with a converter as winui is broke af https://github.com/microsoft/microsoft-ui-xaml/issues/4966
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        SystemBackdrop = new MicaBackdrop();
        Navigation.SelectedItem = Navigation.MenuItems[0];
    }

    void Navigation_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItem is not NavigationViewItem { Tag: string tag } item) return;
        var section = Enum.Parse<SettingSection>(tag);
        SectionTitle.Text = (string)item.Content;
        SettingsList.ItemsSource = Settings.AllSettings.Where(x => x.Section == section).ToArray();
        Apps.Visibility = section is SettingSection.Apps ? Visibility.Visible : Visibility.Collapsed;
        About.Visibility = section is SettingSection.General ? Visibility.Visible : Visibility.Collapsed;
        SettingsPanel.ChangeView(null, 0, null, disableAnimation: true);
    }

    void Navigation_DisplayModeChanged(NavigationView sender, NavigationViewDisplayModeChangedEventArgs args)
    {
        // The button only has something to do when the menu does not fit
        sender.IsPaneToggleButtonVisible = args.DisplayMode is not NavigationViewDisplayMode.Expanded;
        // In the narrowest mode it is on top of the content
        SettingsPanel.Margin = new(0, args.DisplayMode is NavigationViewDisplayMode.Minimal ? 36 : 0, 0, 0);
    }

    private MainWindow mainWindow;
    [RelayCommand]
    public void SaveDefaultSettings() => SaveCurSettingsAsDefault();
    public void SaveCurSettingsAsDefault() => UnitedSetsApp.Current.Configuration.PersistantService.ExportSettings(USConfig.DefaultConfigFile, true, true);//don't give user any choice as to what for now so will exclude current tabs
    public async Task ResetSettingsToDefault()
    {
        await UnitedSetsApp.Current.Configuration.PersistantService.ResetSettings();
        SaveCurSettingsAsDefault();
    }
}
