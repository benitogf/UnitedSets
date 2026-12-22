using System.IO;

namespace UnitedSets.Configurations;

/// <summary>
/// The tabs that were open when it was saved, so they can be opened again.
/// </summary>
public class SavedSet
{
    public class Tab
    {
        public string AppName { get; set; } = "";
        /// <summary>The id of its profile, if it is a terminal and not an app.</summary>
        public string? Terminal { get; set; }
        /// <summary>The folder that the terminal was in.</summary>
        public string? Directory { get; set; }
        /// <summary>The shell that was started inside the usual one, for example fish.</summary>
        public string? Shell { get; set; }
        public string Executable { get; set; } = "";
        public string Arguments { get; set; } = "";
        public string WorkingDirectory { get; set; } = "";
        public string? Name { get; set; }
        public string? Color { get; set; }
        public string? Icon { get; set; }
    }
    public Tab[] Tabs { get; set; } = [];
    public int SelectedIndex { get; set; }

    public static string Folder => Path.Combine(USConfig.BaseProfileFolder, "Sets");
    static string GetPath(string name) => Path.Combine(Folder, $"{name}.json");

    public static string[] GetNames()
    {
        if (!Directory.Exists(Folder)) return [];
        return [.. Directory.EnumerateFiles(Folder, "*.json").Select(x => Path.GetFileNameWithoutExtension(x)).Order(StringComparer.CurrentCultureIgnoreCase)];
    }
    public static bool IsValidName(string name)
        => !string.IsNullOrWhiteSpace(name) && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;

    public void Save(string name)
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(GetPath(name), PreservedHelpers.Serialize(this));
    }
    public static SavedSet Load(string name)
        => PreservedHelpers.Deserialize<SavedSet>(File.ReadAllText(GetPath(name))) ?? new();
    public static void Delete(string name) => File.Delete(GetPath(name));
}