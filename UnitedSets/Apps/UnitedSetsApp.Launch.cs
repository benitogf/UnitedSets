using UnitedSets.Configurations;
using UnitedSets.Helpers;
using UnitedSets.Tabs;
using UnitedSets.Terminals;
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

    /// <summary>The terminal that the add tab button opens, if it is not an app.</summary>
    internal TerminalProfile? DefaultTerminal
        => DefaultLaunchProfile is null ? TerminalProfiles.Find(Configuration.MainConfiguration.DefaultLaunchProfileId) : null;
    public bool HasDefaultTab => DefaultLaunchProfile is not null || DefaultTerminal is not null;

    public void OpenDefaultTab()
    {
        if (DefaultLaunchProfile is { } profile)
            LaunchAsTab(profile);
        else if (DefaultTerminal is { } terminal)
            OpenTerminal(terminal);
        else
            OpenAddTabDialog();
    }

    internal void OpenTerminal(TerminalProfile profile, string? directory = null, TabAppearance? appearance = null, string? shell = null)
    {
        var tab = new TerminalTab(profile, directory, appearance, shell);
        Tabs.Add(tab);
        SelectedTab = tab;
    }

    public void LaunchAsTab(LaunchProfile profile)
    {
        var launching = new LaunchingTab(profile);
        Tabs.Add(launching);
        SelectedTab = launching;
        _ = LaunchAsync(profile, launching);
    }

    /// <param name="launching">Already one of the tabs. The app takes its place.</param>
    async Task LaunchAsync(LaunchProfile profile, LaunchingTab launching)
    {
        try
        {
            launching.LoadingView.Start();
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
            _ = KeepFocusInCurrentAppAsync((uint)process.Id, launching);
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
            if (WindowHostTab.Create(window, launching, found.Concealed) is not { } tab)
            {
                RegisteredWindow.UndoConceal(window);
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

    // Apps take the focus while they start, even when the user is busy in another tab
    async Task KeepFocusInCurrentAppAsync(uint processId, LaunchingTab launching)
    {
        while (Tabs.FirstOrDefault(x => x.LoadingView == launching.LoadingView) is { } starting)
        {
            if (SelectedTab != starting && SelectedTab is WindowHostTab { LoadingView: null } or TerminalTab &&
                WindowEx.ForegroundWindow is var foreground && foreground.IsValid && foreground.OwnerProcess.Id == processId)
            {
                var givenBack = ReturnFocusToSelectedTab();
                HostLog.Write("tab", $"pid={processId} took the focus while starting, given back={givenBack}");
            }
            await Task.Delay(100);
        }
    }

    /// <summary>For when an app took the focus that was not asked to.</summary>
    public bool ReturnFocusToSelectedTab()
    {
        switch (SelectedTab)
        {
            case WindowHostTab hosted:
                hosted.NoteActivatedByHost();
                return WindowAccess.TakeFocusFor(hosted.Window);
            case TerminalTab terminal:
                var succeeded = WindowAccess.TakeFocusFor(MainWindow.Win32Window);
                terminal.View.FocusTerminal();
                return succeeded;
            default:
                return false;
        }
    }

    // A separate window, because hosted windows cover anything drawn inside the main window
    public void ShowMessage(string message)
        => DispatcherQueue.TryEnqueue(() => _ = MainWindow.ShowMessageDialogAsync(message, "United Sets"));
}
