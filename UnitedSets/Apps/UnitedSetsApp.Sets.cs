using System.IO;
using System.Text.Json;
using UnitedSets.Configurations;
using UnitedSets.Tabs;

namespace UnitedSets;

partial class UnitedSetsApp
{
    /// <summary>The set that was opened or saved last.</summary>
    public string CurrentSetName { get; private set; } = "";

    public void SaveSet(string name)
    {
        List<SavedSet.Tab> saved = [];
        var selectedIndex = 0;
        foreach (var tab in Tabs)
        {
            var app = tab.LaunchedApp ?? GetAppOf(tab);
            if (app is null) continue;
            if (tab == SelectedTab)
                selectedIndex = saved.Count;
            var (tabName, color, icon) = tab.Appearance;
            saved.Add(new()
            {
                AppName = app.Name,
                Executable = app.Executable,
                Arguments = app.Arguments,
                WorkingDirectory = app.WorkingDirectory,
                Name = tabName,
                Color = color,
                Icon = icon
            });
        }
        try
        {
            new SavedSet { Tabs = [.. saved], SelectedIndex = selectedIndex }.Save(name);
            CurrentSetName = name;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ShowMessage($"Could not save the set: {e.Message}");
        }
    }

    // Windows that were added while they were already running
    static LaunchProfile? GetAppOf(TabBase tab)
    {
        if (tab is not WindowHostTab { Window: var window } || Utils.GetOwnerProcessModuleFilename(window) is not { } executable) return null;
        return new() { Name = Path.GetFileNameWithoutExtension(executable), Executable = executable };
    }

    /// <summary>
    /// Adds the tabs of the set to the ones that are already open.
    /// </summary>
    public async void OpenSet(string name)
    {
        SavedSet set;
        try { set = SavedSet.Load(name); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            ShowMessage($"Could not open the set: {e.Message}");
            return;
        }
        CurrentSetName = name;
        List<(LaunchProfile App, LaunchingTab Tab)> launches = [];
        foreach (var tab in set.Tabs)
        {
            LaunchProfile app = new()
            {
                Name = tab.AppName,
                Executable = tab.Executable,
                Arguments = tab.Arguments,
                WorkingDirectory = tab.WorkingDirectory
            };
            LaunchingTab launching = new(app, new(tab.Name, tab.Color, tab.Icon));
            Tabs.Add(launching);
            launches.Add((app, launching));
        }
        if (launches.Count == 0) return;
        var first = Math.Clamp(set.SelectedIndex, 0, launches.Count - 1);
        SelectedTab = launches[first].Tab;
        // One after the other, because several games loading at once take longer than that.
        // The one the user looks at comes first.
        foreach (var (app, tab) in launches.Skip(first).Take(1).Concat(launches.Take(first)).Concat(launches.Skip(first + 1)))
        {
            if (tab.Cancelled.IsCancellationRequested) continue;
            await LaunchAsync(app, tab);
            // The next app would slow this one down, so let the user see it first
            for (var i = 0; i < 100 && SelectedTab?.LoadingView == tab.LoadingView; i++)
                await Task.Delay(100);
        }
    }
}