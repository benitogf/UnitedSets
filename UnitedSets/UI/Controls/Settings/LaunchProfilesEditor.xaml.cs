using System.Diagnostics;
using Microsoft.UI.Dispatching;
using Microsoft.Windows.Storage.Pickers;
using UnitedSets.Configurations;

namespace UnitedSets.UI.Controls;

public sealed partial class LaunchProfilesEditor : UserControl
{
    readonly ObservableCollection<LaunchProfile> Profiles = [.. UnitedSetsApp.Current.LaunchProfiles];
    readonly DispatcherQueueTimer saveTimer;
    string? defaultProfileId = UnitedSetsApp.Current.DefaultLaunchProfile?.Id;
    bool updatingChoices;

    public LaunchProfilesEditor()
    {
        saveTimer = DispatcherQueue.CreateTimer();
        saveTimer.Interval = TimeSpan.FromMilliseconds(400);
        saveTimer.IsRepeating = false;
        saveTimer.Tick += (_, _) => Save();
        InitializeComponent();
        UpdateChoices();
    }

    void UpdateChoices()
    {
        updatingChoices = true;
        DefaultChoice.ItemsSource = Profiles.Select(x => x.Name).Prepend("Add Window").ToArray();
        // Not found is -1, which lands on "Add Window"
        DefaultChoice.SelectedIndex = Profiles.ToList().FindIndex(x => x.Id == defaultProfileId) + 1;
        updatingChoices = false;
    }

    void Save()
    {
        UnitedSetsApp.Current.SaveLaunchProfiles(Profiles, defaultProfileId);
        UpdateChoices();
    }

    void Appearance_Changed() => saveTimer.Start();
    void Profile_TextChanged(object sender, TextChangedEventArgs e) => saveTimer.Start();

    void DefaultChoice_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (updatingChoices || DefaultChoice.SelectedIndex < 0) return;
        defaultProfileId = DefaultChoice.SelectedIndex == 0 ? null : Profiles[DefaultChoice.SelectedIndex - 1].Id;
        saveTimer.Start();
    }

    void Remove_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).Tag is not LaunchProfile profile) return;
        Profiles.Remove(profile);
        if (profile.Id == defaultProfileId)
            defaultProfileId = null;
        Save();
    }

    async void Add_Click(object sender, RoutedEventArgs e)
    {
        // The Windows App SDK picker, because the older one does not work when running as administrator
        var picker = new FileOpenPicker(XamlRoot.ContentIslandEnvironment.AppWindowId);
        picker.FileTypeFilter.Add(".exe");
        if (await picker.PickSingleFileAsync() is not { } file) return;

        var productName = FileVersionInfo.GetVersionInfo(file.Path).ProductName;
        Profiles.Add(new()
        {
            Name = string.IsNullOrWhiteSpace(productName) ? Path.GetFileNameWithoutExtension(file.Path) : productName.Trim(),
            Executable = file.Path
        });
        Save();
    }
}
