using System.IO;
using System.Text.Json;
using UnitedSets.Configurations;
using Windows.ApplicationModel.AppExtensions;
using WindowHoster;

namespace UnitedSets.Terminals;

/// <summary>
/// Finds the same terminals that Windows Terminal offers, including its settings and WSL.
/// Works without Windows Terminal too, with its default settings.
/// </summary>
static class TerminalProfiles
{
    const string PowerShellId = "{61c54bbd-c2c6-5271-96e7-009a87ff44bf}", CommandPromptId = "{0caa0dad-35be-5f56-a8ff-afceeeaa6101}";
    const string LinuxIconId = "{9acb9455-ca41-5af7-950f-6bca1bc9722f}";
    const string WslSource = "Windows.Terminal.Wsl", PowerShellCoreSource = "Windows.Terminal.PowershellCore";
    static readonly JsonDocumentOptions JsonOptions = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    static IReadOnlyList<TerminalProfile> cached = [];
    static DateTime cachedSettingsTime;
    static long cachedAt = -1;

    /// <summary>The one that Windows Terminal opens by default comes first.</summary>
    public static IReadOnlyList<TerminalProfile> GetAll()
    {
        if (!TerminalEngine.IsAvailable) return [];
        var settingsTime = FindSettingsFile() is { } file ? File.GetLastWriteTimeUtc(file) : default;
        // Distributions can be added at any time, but looking for them takes a while
        if (cachedAt >= 0 && settingsTime == cachedSettingsTime && Environment.TickCount64 - cachedAt < 60_000) return cached;
        try { cached = Load(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            // Probably being edited. What was read before is still useful.
            HostLog.Write("terminal", $"settings could not be read: {e.Message}");
        }
        (cachedSettingsTime, cachedAt) = (settingsTime, Environment.TickCount64);
        return cached;
    }
    public static TerminalProfile? Find(string? id)
        => id is null ? null : GetAll().FirstOrDefault(x => x.Id.Equals(id, StringComparison.OrdinalIgnoreCase));

    static string? FindSettingsFile()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return new[]
        {
            Path.Combine(local, @"Packages\Microsoft.WindowsTerminal_8wekyb3d8bbwe\LocalState\settings.json"),
            Path.Combine(local, @"Microsoft\Windows Terminal\settings.json"),
            Path.Combine(local, @"Packages\Microsoft.WindowsTerminalPreview_8wekyb3d8bbwe\LocalState\settings.json")
        }.FirstOrDefault(File.Exists);
    }

    static List<TerminalProfile> Load()
    {
        var builtIn = Read(Path.Combine(TerminalEngine.Folder, "defaults.json"));
        var user = FindSettingsFile() is { } file ? Read(file) : default;
        var distributions = WslDistribution.GetAll();

        Dictionary<string, JsonElement> schemes = new(StringComparer.OrdinalIgnoreCase);
        List<(string Source, JsonElement Profile, string Folder)> fragments = [];
        AddSchemes(builtIn);
        foreach (var (source, path) in FindFragments())
        {
            JsonElement fragment;
            try { fragment = Read(path); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { continue; }
            AddSchemes(fragment);
            foreach (var profile in GetArray(fragment, "profiles"))
                fragments.Add((source, profile, Path.GetDirectoryName(path)!));
        }
        AddSchemes(user);

        var userProfiles = GetProperty(user, "profiles");
        var userDefaults = GetProperty(userProfiles, "defaults");
        var list = userProfiles.ValueKind is JsonValueKind.Array ? GetArray(user, "profiles") : GetArray(userProfiles, "list");
        List<TerminalProfile> result = [.. list.Select(Create).OfType<TerminalProfile>()];
        // Windows Terminal only adds new ones to its settings when it is opened
        foreach (var distribution in distributions)
            if (!distribution.IsInternal && !list.Any(x =>
                distribution.IsSourceOf(GetString(x, "source")) || GetString(x, "source") == WslSource && GetString(x, "name") == distribution.Name))
                result.Add(Build($"wsl:{distribution.Name}", distribution.Name, distribution.CommandLine, "~", [userDefaults]));
        if (list.Count == 0)
            result.AddRange(GetArray(builtIn, "profiles").Select(Create).OfType<TerminalProfile>());

        var defaultId = GetString(user, "defaultProfile") ?? PowerShellId;
        return [.. result.OrderBy(x => x.Id.Equals(defaultId, StringComparison.OrdinalIgnoreCase) || x.Name == defaultId ? 0 : 1)];

        void AddSchemes(JsonElement settings)
        {
            foreach (var scheme in GetArray(settings, "schemes"))
                if (GetString(scheme, "name") is { } name)
                    schemes[name] = scheme;
        }

        TerminalProfile? Create(JsonElement profile)
        {
            if (GetBoolean(profile, "hidden") == true) return null;
            var id = GetString(profile, "guid");
            var name = GetString(profile, "name");
            var source = GetString(profile, "source");
            if (id is null && name is null) return null;

            // The first one that has a setting wins
            List<JsonElement> layers = [profile, userDefaults];
            var fragmentFolder = "";
            foreach (var fragment in fragments)
            {
                var isUpdate = GetString(fragment.Profile, "updates") is { } updated && updated.Equals(id, StringComparison.OrdinalIgnoreCase);
                var isOrigin = fragment.Source == source && (GetString(fragment.Profile, "name") is { } own && own == name || id is not null && GetString(fragment.Profile, "guid") == id);
                if (!isUpdate && !isOrigin) continue;
                layers.Add(fragment.Profile);
                if (isOrigin) fragmentFolder = fragment.Folder;
            }

            var commandLine = Get(layers, GetString, "commandline");
            var directory = Get(layers, GetString, "startingDirectory");
            // The programs that come with distributions can not start in a folder, but wsl.exe can
            var distribution = distributions.FirstOrDefault(x => x.IsSourceOf(source)) ??
                (source == WslSource ? distributions.FirstOrDefault(x => x.Name == name) : null);
            if (distribution is not null)
            {
                commandLine = distribution.CommandLine;
                directory ??= "~";
            }
            commandLine ??= source switch
            {
                null when Is(PowerShellId) => @"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe",
                null when Is(CommandPromptId) => @"%SystemRoot%\System32\cmd.exe",
                PowerShellCoreSource => FindPowerShellCore(),
                _ => null
            };
            // Some need more than a program, for example Azure Cloud Shell
            if (commandLine is null) return null;
            return Build(id ?? name!, name ?? Path.GetFileNameWithoutExtension(commandLine), commandLine, directory, layers, fragmentFolder);

            bool Is(string other) => other.Equals(id, StringComparison.OrdinalIgnoreCase);
        }

        TerminalProfile Build(string id, string name, string commandLine, string? directory, List<JsonElement> layers, string folder = "")
        {
            var isLinux = WslDistribution.GetName(commandLine) is not null;
            var font = layers.Select(x => GetProperty(x, "font")).ToList();
            var schemeName = Get(layers, GetSchemeName, "colorScheme") ?? "Campbell";
            if (!schemes.TryGetValue(schemeName, out var scheme))
                schemes.TryGetValue("Campbell", out scheme);
            return new()
            {
                Id = id,
                Name = name,
                CommandLine = Environment.ExpandEnvironmentVariables(commandLine),
                StartingDirectory = isLinux ? directory : Environment.ExpandEnvironmentVariables(directory ?? "%USERPROFILE%"),
                Icon = FindIcon(Get(layers, GetString, "icon"), folder, isLinux ? LinuxIconId : id),
                TabTitle = Get(layers, GetString, "tabTitle") ?? "",
                SuppressTitleChanges = GetValue(layers, GetBoolean, "suppressApplicationTitle") ?? false,
                TabColor = Get(layers, GetString, "tabColor") ?? "",
                AsAdministrator = GetValue(layers, GetBoolean, "elevate") ?? false,
                CloseOnExit = Get(layers, GetCloseOnExit, "closeOnExit") ?? "automatic",
                FontFace = (Get(font, GetString, "face") ?? Get(layers, GetString, "fontFace") ?? "Cascadia Mono").Split(',')[0].Trim(),
                FontSize = (int)Math.Clamp(Math.Round(GetValue(font, GetNumber, "size") ?? GetValue(layers, GetNumber, "fontSize") ?? 12), 4, 72),
                Padding = ReadPadding(Get(layers, GetString, "padding")),
                CursorShape = Get(layers, GetString, "cursorShape") ?? "bar",
                Opacity = GetValue(layers, GetNumber, "opacity") is { } opacity ? (int)opacity : null,
                Colors = TerminalColors.Create(x => Get(layers, GetString, x) ?? GetString(scheme, x))
            };
        }
    }

    static IEnumerable<(string Source, string Path)> FindFragments()
    {
        foreach (var root in new[] { Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.CommonApplicationData })
        {
            var folder = Path.Combine(Environment.GetFolderPath(root), @"Microsoft\Windows Terminal\Fragments");
            if (!Directory.Exists(folder)) continue;
            foreach (var source in Directory.EnumerateDirectories(folder))
                foreach (var file in Directory.EnumerateFiles(source, "*.json"))
                    yield return (Path.GetFileName(source), file);
        }
        foreach (var (source, folder) in FindPackagedFragments())
            foreach (var file in Directory.EnumerateFiles(folder, "*.json"))
                yield return (source, file);
    }

    // Apps from the store, for example Ubuntu
    static List<(string Source, string Folder)> FindPackagedFragments()
    {
        List<(string, string)> found = [];
        try
        {
            var extensions = Task.Run(async () => await AppExtensionCatalog.Open("com.microsoft.windows.terminal.settings").FindAllAsync()).Result;
            foreach (var extension in extensions)
            {
                var publicFolder = Task.Run(async () => await extension.GetPublicFolderAsync()).Result;
                if (publicFolder is null) continue;
                var folder = Path.Combine(publicFolder.Path, "Fragments");
                if (Directory.Exists(folder))
                    found.Add((extension.Package.Id.FamilyName, folder));
            }
        }
        catch (Exception e) when (e is AggregateException or COMException or UnauthorizedAccessException)
        {
            HostLog.Write("terminal", $"packaged settings are not available: {e.Message}");
        }
        return found;
    }

    static string? FindPowerShellCore()
        => new[] { @"%ProgramFiles%\PowerShell\7\pwsh.exe", @"%LOCALAPPDATA%\Microsoft\WindowsApps\pwsh.exe" }
            .Select(Environment.ExpandEnvironmentVariables).FirstOrDefault(File.Exists) is { } path ? $"\"{path}\"" : null;

    static string FindIcon(string? icon, string fragmentFolder, string fallbackId)
    {
        const string packagePrefix = "ms-appx:///ProfileIcons/";
        if (icon?.StartsWith(packagePrefix, StringComparison.OrdinalIgnoreCase) == true)
            fallbackId = Path.GetFileNameWithoutExtension(icon[packagePrefix.Length..]);
        else if (icon is { Length: 1 } && icon[0] is >= '\uE000' and <= '\uF8FF')
            return $"{TabAppearance.GlyphPrefix}{(int)icon[0]:X4}";
        else if (!string.IsNullOrWhiteSpace(icon) && !icon.Contains("://"))
        {
            var path = Path.Combine(fragmentFolder, Environment.ExpandEnvironmentVariables(icon));
            if (File.Exists(path)) return Path.GetFullPath(path);
        }
        var own = Path.Combine(TerminalEngine.Folder, "ProfileIcons", $"{fallbackId}.scale-200.png");
        // The symbol of a command prompt
        return File.Exists(own) ? own : $"{TabAppearance.GlyphPrefix}E756";
    }

    static Thickness ReadPadding(string? text)
    {
        // Windows Terminal has some by default. Here nothing should be around the terminal unless it is asked for.
        if (text is null) return default;
        var values = text.Split(',').Select(x => double.TryParse(x, System.Globalization.CultureInfo.InvariantCulture, out var value) ? value : 0).ToArray();
        return values.Length switch
        {
            1 => new(values[0]),
            2 => new(values[0], values[1], values[0], values[1]),
            4 => new(values[0], values[1], values[2], values[3]),
            _ => default
        };
    }

    static JsonElement Read(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path), JsonOptions);
        return document.RootElement.Clone();
    }
    static JsonElement GetProperty(JsonElement element, string name)
        => element.ValueKind is JsonValueKind.Object && element.TryGetProperty(name, out var value) ? value : default;
    static List<JsonElement> GetArray(JsonElement element, string name)
        => GetProperty(element, name) is { ValueKind: JsonValueKind.Array } array ? [.. array.EnumerateArray()] : [];
    static T? Get<T>(IEnumerable<JsonElement> layers, Func<JsonElement, string, T?> read, string name) where T : class
        => layers.Select(x => read(x, name)).FirstOrDefault(x => x is not null);
    static T? GetValue<T>(IEnumerable<JsonElement> layers, Func<JsonElement, string, T?> read, string name) where T : struct
        => layers.Select(x => read(x, name)).FirstOrDefault(x => x is not null);
    static string? GetString(JsonElement element, string name) => GetProperty(element, name) switch
    {
        { ValueKind: JsonValueKind.String } value => value.GetString(),
        { ValueKind: JsonValueKind.Number } value => value.GetRawText(),
        _ => null
    };
    static double? GetNumber(JsonElement element, string name)
        => GetProperty(element, name) is { ValueKind: JsonValueKind.Number } value ? value.GetDouble() : null;
    static bool? GetBoolean(JsonElement element, string name)
        => GetProperty(element, name) is { ValueKind: JsonValueKind.True or JsonValueKind.False } value ? value.GetBoolean() : null;
    static string? GetSchemeName(JsonElement element, string name)
        // There can be one for each theme of Windows
        => GetString(element, name) ?? GetString(GetProperty(element, name), "dark");
    static string? GetCloseOnExit(JsonElement element, string name)
        => GetBoolean(element, name) is { } closes ? closes ? "graceful" : "never" : GetString(element, name);
}
