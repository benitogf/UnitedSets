using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using WindowHoster;

namespace UnitedSets.Terminals;

/// <summary>
/// A Linux distribution installed in the Windows Subsystem for Linux.
/// </summary>
sealed partial record WslDistribution(string Name, string PackageFamily)
{
    /// <summary>Marks everything that runs in a terminal tab, to find it again inside Linux.</summary>
    public const string TabVariable = "UNITEDSETS_TAB";
    static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);
    // The full path, so no other program with that name can be started instead
    static string Executable { get; } = Path.Combine(Environment.SystemDirectory, "wsl.exe");

    // Names have no spaces, and wsl.exe would take quotes as a part of them
    public string CommandLine => $"\"{Executable}\" -d {Name}";
    /// <summary>Whether it only belongs to another app.</summary>
    public bool IsInternal
        => Name.StartsWith("docker-desktop", StringComparison.OrdinalIgnoreCase) || Name.StartsWith("rancher-desktop", StringComparison.OrdinalIgnoreCase);
    public bool IsSourceOf(string? profileSource)
        => PackageFamily.Length > 0 && PackageFamily.Equals(profileSource, StringComparison.OrdinalIgnoreCase);

    public static List<WslDistribution> GetAll()
    {
        List<WslDistribution> found = [];
        using var root = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Lxss");
        foreach (var id in root?.GetSubKeyNames() ?? [])
        {
            using var key = root!.OpenSubKey(id);
            if (key?.GetValue("DistributionName") is string name)
                found.Add(new(name, key.GetValue("PackageFamilyName") as string ?? ""));
        }
        return found;
    }

    /// <returns>The distribution that the command line opens, or null if it is not for WSL.</returns>
    public static string? GetName(string commandLine)
    {
        var match = WslCommand().Match(commandLine);
        return match.Success ? match.Groups["name"].Value : null;
    }
    [GeneratedRegex("""\bwsl(\.exe)?"?\s+(.*\s)?(-d|--distribution)\s+"?(?<name>[^"\s]+)"?""", RegexOptions.IgnoreCase)]
    private static partial Regex WslCommand();

    public static string AddDirectory(string commandLine, string directory) => $"{commandLine} --cd {Quote(directory)}";

    // Windows programs read backslashes in front of a quote as part of the text
    static string Quote(string text)
        => $"\"{Regex.Replace(Regex.Replace(text, @"(\\*)""", "$1$1\\\""), @"(\\+)$", "$1$1")}\"";

    /// <param name="shell">Started from the usual shell, like the user did, so it gets the same environment.</param>
    public static string AddShell(string commandLine, string shell)
        // It becomes part of a command, so only take what we know
        => OtherShells.Contains(shell) ? $"{commandLine} -e sh -c \"exec $SHELL -lic 'exec {shell}'\"" : commandLine;
    static readonly string[] OtherShells = ["fish", "zsh", "nu", "xonsh", "elvish", "ksh", "tcsh", "pwsh"];

    /// <param name="Shell">The one that the user started inside the usual one, or empty.</param>
    public readonly record struct Place(string Directory, string Shell);

    // One line for each process of a tab: tab, whether it is in the foreground, whether it leads a job, start time, name, folder.
    // The name of the process comes first in "stat" and can contain anything, so it is cut off.
    const string FindPlacesScript = """
        for f in /proc/[0-9]*/environ; do
          d=${f%/environ}
          t=$(tr '\0' '\n' <"$f" 2>/dev/null | sed -n 's/^UNITEDSETS_TAB=//p')
          [ -n "$t" ] || continue
          set -- $(sed 's/.*) //' "$d/stat" 2>/dev/null)
          [ $# -ge 20 ] || continue
          l=0 g=0
          [ "${d#/proc/}" = "$3" ] && l=1
          [ $l = 1 ] && [ "$3" = "$6" ] && g=1
          shift 9
          printf '%s\t%s\t%s\t%s\t%s\t%s\n' "$t" "$g" "$l" "${11}" "$(cat "$d/comm" 2>/dev/null)" "$(readlink "$d/cwd" 2>/dev/null)"
        done 2>/dev/null

        """;

    /// <summary>
    /// Asks Linux where each tab is, which works for every shell without setting it up.
    /// </summary>
    /// <returns>The places by the value of <see cref="TabVariable"/>. Tabs that could not be found are missing.</returns>
    public static async Task<Dictionary<string, Place>> FindPlacesAsync(string distribution)
    {
        Dictionary<string, Place> found = [];
        try
        {
            using var process = Process.Start(new ProcessStartInfo(Executable, ["-d", distribution, "-e", "sh"])
            {
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                StandardInputEncoding = new UTF8Encoding(false),
                StandardOutputEncoding = Encoding.UTF8,
                CreateNoWindow = true
            })!;
            await process.StandardInput.WriteAsync(FindPlacesScript.ReplaceLineEndings("\n"));
            process.StandardInput.Close();
            string output;
            try { output = await process.StandardOutput.ReadToEndAsync().WaitAsync(Timeout); }
            catch (TimeoutException)
            {
                process.Kill();
                HostLog.Write("terminal", $"{distribution} did not say which folders are open");
                return found;
            }
            var processes = from line in output.Split('\n')
                            let parts = line.Split('\t', 6)
                            where parts.Length == 6 && parts[5].StartsWith('/')
                            select (Tab: parts[0], IsForeground: parts[1] == "1", IsLeader: parts[2] == "1", Started: long.TryParse(parts[3], out var time) ? time : 0, Name: parts[4], Folder: parts[5]);
            // The shell the user sees can run inside another one that stays in the home folder
            foreach (var tab in processes.GroupBy(x => x.Tab))
            {
                var byAge = tab.OrderBy(x => x.Started).ToArray();
                // The first one is the usual shell, which starts on its own
                var shell = byAge.Skip(1).LastOrDefault(x => x.IsLeader && OtherShells.Contains(x.Name)).Name;
                found[tab.Key] = new(byAge.OrderByDescending(x => x.IsForeground).First().Folder, shell ?? "");
            }
        }
        catch (Exception e) when (e is Win32Exception or IOException or InvalidOperationException)
        {
            HostLog.Write("terminal", $"folders of {distribution} are unknown: {e.Message}");
        }
        return found;
    }
}
