using System.IO;
using System.Text.Json;
using UnitedSets.Configurations;
using UnitedSets.Tabs;
using UnitedSets.Terminals;

namespace UnitedSets;

partial class UnitedSetsApp
{
    /// <summary>The set that was opened or saved last.</summary>
    public string CurrentSetName { get; private set; } = "";

    public async void SaveSet(string name)
    {
        var tabs = Tabs.ToArray();
        var selected = SelectedTab;
        var places = await TerminalTab.FindPlacesAsync([.. tabs.OfType<TerminalTab>()]);
        List<SavedSet.Tab> saved = [];
        var selectedIndex = 0;
        foreach (var tab in tabs)
        {
            var (tabName, color, icon) = tab.Appearance;
            SavedSet.Tab entry = new() { Name = tabName, Color = color, Icon = icon };
            if (tab is TerminalTab terminal)
            {
                entry.AppName = terminal.Profile.Name;
                entry.Terminal = terminal.Profile.Id;
                (entry.Directory, entry.Shell) = places[terminal];
            }
            else if ((tab.LaunchedApp ?? GetAppOf(tab)) is { } app)
            {
                entry.AppName = app.Name;
                entry.Executable = app.Executable;
                entry.Arguments = app.Arguments;
                entry.WorkingDirectory = app.WorkingDirectory;
            }
            else continue;
            if (tab == selected)
                selectedIndex = saved.Count;
            saved.Add(entry);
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
        List<TabBase> opened = [];
        List<string> missing = [];
        foreach (var tab in set.Tabs)
        {
            TabAppearance appearance = new(tab.Name, tab.Color, tab.Icon);
            if (tab.Terminal is not null)
            {
                // The id differs between computers, but the name is usually the same
                if ((TerminalProfiles.Find(tab.Terminal) ?? TerminalProfiles.GetAll().FirstOrDefault(x => x.Name == tab.AppName)) is { } profile)
                    opened.Add(new TerminalTab(profile, tab.Directory, appearance, tab.Shell));
                else
                    missing.Add(tab.AppName);
                continue;
            }
            LaunchProfile app = new()
            {
                Name = tab.AppName,
                Executable = tab.Executable,
                Arguments = tab.Arguments,
                WorkingDirectory = tab.WorkingDirectory
            };
            LaunchingTab launching = new(app, appearance);
            opened.Add(launching);
            launches.Add((app, launching));
        }
        foreach (var tab in opened)
            Tabs.Add(tab);
        if (missing.Count > 0)
            ShowMessage($"These terminals of the set are not installed: {string.Join(", ", missing.Distinct())}");
        if (opened.Count == 0) return;
        SelectedTab = opened[Math.Clamp(set.SelectedIndex, 0, opened.Count - 1)];
        // One after the other, because several games loading at once take longer than that.
        // The one the user looks at comes first.
        var first = Math.Max(0, launches.FindIndex(x => x.Tab == SelectedTab));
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