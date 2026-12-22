using System.Drawing;
using System.IO;
using System.Text.RegularExpressions;
using Microsoft.UI.Xaml.Media.Imaging;
using UnitedSets.Apps;
using UnitedSets.Configurations;
using UnitedSets.Helpers;
using UnitedSets.Terminals;
using WindowHoster;

namespace UnitedSets.Tabs;

/// <summary>
/// A terminal, with the engine of Windows Terminal but inside our own window.
/// </summary>
public partial class TerminalTab : TabBase
{
    internal TerminalProfile Profile { get; }
    public TerminalView View { get; }

    readonly string? distribution;
    readonly string id = Guid.NewGuid().ToString("N");
    readonly TerminalOutputWatcher watcher = new();
    readonly string? directory, shell;
    PseudoConsole? console;
    string programTitle = "";
    bool isDisposed;
    volatile bool hasExited;
    BitmapImage? icon;

    /// <param name="directory">Where to start instead of the folder from the settings.</param>
    /// <param name="shell">What to run instead of the usual shell. Only for WSL.</param>
    internal TerminalTab(TerminalProfile profile, string? directory = null, TabAppearance? appearance = null, string? shell = null) : base(Constants.IsAltTabVisible)
    {
        Profile = profile;
        this.directory = directory;
        this.shell = shell;
        distribution = WslDistribution.GetName(profile.CommandLine);
        View = new(profile, watcher);
        View.CellsChanged += OnCellsChanged;
        View.Input += OnInput;
        View.CommandRequested += OnCommand;
        if (!profile.SuppressTitleChanges)
            watcher.TitleChanged += title => UnitedSetsApp.Current.DispatcherQueue.TryEnqueue(() =>
            {
                programTitle = profile.AsAdministrator ? title : AdministratorPrefix().Replace(title, "");
                TitleChanged();
            });
        var background = profile.Colors.Background;
        // The text on tabs is white, so light backgrounds keep the usual color
        if (0.299 * background.R + 0.587 * background.G + 0.114 * background.B < 110)
            ContentBrush = new SolidColorBrush(background);
        Appearance = appearance ?? new("", profile.TabColor, "");
        LoadIcon();
    }

    // The command prompt puts "Administrator: ", or the same in the language of Windows, in front of its path.
    // It looks at the user and not at the rights that we took away.
    [GeneratedRegex(@"^[^:\\]{2,40}: (?=[A-Za-z]:\\)")]
    private static partial Regex AdministratorPrefix();

    async void LoadIcon()
    {
        icon = await TabIcon.LoadImageAsync(Profile.Icon);
        if (icon is not null)
            OnIconChanged();
        else if (CustomIcon is null)
            CustomIcon = Profile.Icon;
    }

    void OnCellsChanged(int columns, int rows)
    {
        if (console is not null)
            console.Resize(columns, rows);
        else if (!hasExited)
            Start(columns, rows);
    }

    void Start(int columns, int rows)
    {
        var commandLine = Profile.CommandLine;
        var start = directory ?? Profile.StartingDirectory;
        string? workingDirectory = null;
        if (distribution is null)
            workingDirectory = Directory.Exists(start) ? start : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        else
        {
            if (!string.IsNullOrWhiteSpace(start))
                commandLine = WslDistribution.AddDirectory(commandLine, start);
            if (shell is not null)
                commandLine = WslDistribution.AddShell(commandLine, shell);
        }
        // Programs look at the first two to find out what the terminal can do. WSLENV passes them on to Linux.
        var shared = $"WT_SESSION:WT_PROFILE_ID:{WslDistribution.TabVariable}";
        var existing = Environment.GetEnvironmentVariable("WSLENV");
        Dictionary<string, string> environment = new()
        {
            ["WT_SESSION"] = Guid.ParseExact(id, "N").ToString(),
            ["WT_PROFILE_ID"] = Profile.Id,
            [WslDistribution.TabVariable] = id,
            ["WSLENV"] = string.IsNullOrEmpty(existing) ? shared : $"{shared}:{existing}"
        };
        try
        {
            console = new(commandLine, workingDirectory, environment, columns, rows, Profile.AsAdministrator);
        }
        catch (Win32Exception e)
        {
            hasExited = true;
            HostLog.Write("terminal", $"could not be started: {e.Message}");
            View.Write($"\x1b[31mCould not start {Profile.Name}: {e.Message}\x1b[0m\r\n");
            return;
        }
        console.Output += text =>
        {
            watcher.Read(text);
            View.Write(text);
        };
        console.Exited += OnExited;
        console.Start();
    }

    void OnInput(string text)
    {
        if (!hasExited)
            console?.Write(text);
        // There is nothing left to type into, so Enter closes the tab
        else if (text.Contains('\r'))
            UnitedSetsApp.Current.DispatcherQueue.TryEnqueue(Close);
    }

    void OnExited(uint code)
    {
        hasExited = true;
        var close = Profile.CloseOnExit switch
        {
            "always" => true,
            "never" => false,
            _ => code == 0
        };
        if (close)
            UnitedSetsApp.Current.DispatcherQueue.TryEnqueue(Close);
        else
            View.Write($"\r\n[The program ended with code {code}. Press Enter to close this tab.]\r\n");
    }

    void OnCommand(TerminalCommand command)
    {
        var app = UnitedSetsApp.Current;
        switch (command.Kind)
        {
            case TerminalCommandKind.NewTab:
                app.OpenDefaultTab();
                break;
            case TerminalCommandKind.DuplicateTab:
                Duplicate();
                break;
            case TerminalCommandKind.CloseTab:
                Close();
                break;
            case TerminalCommandKind.MoveTab:
                app.SelectedTab = app.Tabs[(app.Tabs.IndexOf(this) + command.Value + app.Tabs.Count) % app.Tabs.Count];
                break;
            case TerminalCommandKind.SelectTab:
                app.SelectedTab = command.Value < 0 ? app.Tabs[^1] : app.Tabs.ElementAtOrDefault(command.Value) ?? this;
                break;
        }
    }

    async void Duplicate()
    {
        var (folder, inner) = (await FindPlacesAsync([this]))[this];
        UnitedSetsApp.Current.OpenTerminal(Profile, folder, Appearance, inner);
    }

    /// <returns>The folders and shells that the terminals are in now, or were started with if that is not known.</returns>
    public static async Task<Dictionary<TerminalTab, (string? Directory, string? Shell)>> FindPlacesAsync(IReadOnlyCollection<TerminalTab> tabs)
    {
        var found = tabs.ToDictionary(x => x, x => (x.directory, x.shell));
        var running = tabs.Where(x => x.console is not null && !x.hasExited).ToArray();
        foreach (var group in running.Where(x => x.distribution is not null).GroupBy(x => x.distribution!))
        {
            var places = await WslDistribution.FindPlacesAsync(group.Key);
            foreach (var tab in group)
                if (places.TryGetValue(tab.id, out var place))
                    found[tab] = (place.Directory, place.Shell.Length > 0 ? place.Shell : null);
        }
        foreach (var tab in running.Where(x => x.distribution is null))
            if (ProcessDirectory.Find(tab.console!.ProcessId) is { } folder)
                found[tab] = (folder, null);
        return found;
    }
    protected override Bitmap? BitmapIcon => null;
    public override BitmapImage? Icon => icon;
    public override string DefaultTitle
        => programTitle.Length > 0 ? programTitle : Profile.TabTitle.Length > 0 ? Profile.TabTitle : Profile.Name;
    public override IEnumerable<WindowEx> Windows => [];
    public override bool IsDisposed => isDisposed;
    public override void Focus() => DoShowTab();

    void Close()
    {
        if (isDisposed) return;
        isDisposed = true;
        console?.Dispose();
        View.Dispose();
        DoRemoveTab();
    }
    public override Task TryCloseAsync()
    {
        Close();
        return Task.CompletedTask;
    }
    // It has no window of its own that could go on without us
    public override void DetachAndDispose(bool JumpToCursor = false) => Close();
    public override Task DetachAndDisposeAsync(bool JumpToCursor = false) => TryCloseAsync();

    protected override void OnDoubleClick(UIElement sender, DoubleTappedRoutedEventArgs args) => ShowFlyout([], sender);
    protected override void OnRightClick(UIElement sender, RightTappedRoutedEventArgs args) => OnDoubleClick(sender, null!);
}
