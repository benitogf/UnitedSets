using UnitedSets.Configurations;
using UnitedSets.Helpers;
using UnitedSets.Tabs;
using WindowHoster;

namespace UnitedSets;

partial class UnitedSetsApp
{
    const int ERROR_ELEVATION_REQUIRED = 740;

    public IReadOnlyList<LaunchProfile> LaunchProfiles => Configuration.MainConfiguration.LaunchProfiles ?? [];

    /// <summary>
    /// What the add tab button starts, or null when it opens the "Add Window" dialog.
    /// </summary>
    public LaunchProfile? DefaultLaunchProfile
        => LaunchProfiles.FirstOrDefault(x => x.Id == Configuration.MainConfiguration.DefaultLaunchProfileId);

    public void SaveLaunchProfiles(IEnumerable<LaunchProfile> profiles, string? defaultProfileId)
    {
        Configuration.MainConfiguration.LaunchProfiles = [.. profiles];
        Configuration.MainConfiguration.DefaultLaunchProfileId = defaultProfileId;
        if (Settings.Autosave.Value)
            Configuration.SaveCurSettingsAsDefault();
    }

    public void OpenDefaultTab()
    {
        if (DefaultLaunchProfile is { } profile)
            LaunchAsTab(profile);
        else
            OpenAddTabDialog();
    }

    public async void LaunchAsTab(LaunchProfile profile)
    {
        var launching = new LaunchingTab(profile);
        Tabs.Add(launching);
        SelectedTab = launching;
        try
        {
            using var colors = DesktopColorGuard.BeginLaunch();
            using var finder = new LaunchedWindowFinder();
            using var process = CoveredLauncher.Start(
                profile.Executable, profile.Arguments,
                string.IsNullOrWhiteSpace(profile.WorkingDirectory)
                    ? Path.GetDirectoryName(profile.Executable) ?? ""
                    : profile.WorkingDirectory,
                cover: MainWindow.Win32Window
            );
            HostLog.Write("launch", $"started {Path.GetFileName(profile.Executable)} pid={process.Id}");
            LaunchedWindowFinder.Result found = default;
            try
            {
                found = await finder.WaitForMainWindowAsync((uint)process.Id, launching.Cancelled);
            }
            catch (OperationCanceledException)
            {
                HostLog.Write("launch", $"pid={process.Id} cancelled, end app={launching.ShouldEndApp}");
                if (launching.ShouldEndApp)
                    process.Kill(entireProcessTree: true);
                return;
            }
            HostLog.Write("launch", $"pid={process.Id} window=0x{found.Window:X} concealed={found.Concealed}");
            if (found.Window == 0)
            {
                ShowMessage($"{profile.Name} did not open a window, so no tab was added.");
                return;
            }
            var window = WindowEx.FromWindowHandle(found.Window);
            if (WindowHostTab.Create(window, found.Concealed ? launching : null) is not { } tab)
            {
                if (found.Concealed)
                    RegisteredWindow.UndoConceal(window);
                else
                    RegisteredWindow.EnsureOnScreen(window);
                return;
            }
            // Replaced in place, so the tab does not seem to close and open again
            var wasSelected = SelectedTab == launching;
            Tabs[Tabs.IndexOf(launching)] = tab;
            if (wasSelected)
                SelectedTab = tab;
        }
        catch (Win32Exception e) when (e.NativeErrorCode == ERROR_ELEVATION_REQUIRED)
        {
            ShowMessage($"{profile.Name} runs as administrator. Run United Sets as administrator to open it as a tab.");
        }
        catch (Exception e)
        {
            ShowMessage($"Could not start {profile.Name}: {e.Message}");
        }
        finally
        {
            launching.Remove();
        }
    }

    // A separate window, because hosted windows cover anything drawn inside the main window
    public void ShowMessage(string message)
        => DispatcherQueue.TryEnqueue(() => _ = MainWindow.ShowMessageDialogAsync(message, "United Sets"));
}
