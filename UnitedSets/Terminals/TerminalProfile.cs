using UnitedSets.Configurations;

namespace UnitedSets.Terminals;

/// <summary>
/// A terminal the user can open, with the settings it has in Windows Terminal.
/// </summary>
sealed record TerminalProfile
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string CommandLine { get; init; }
    public string? StartingDirectory { get; init; }
    /// <summary>See <see cref="TabAppearance.Icon"/>.</summary>
    public string Icon { get; init; } = "";
    /// <summary>Empty to use the title that the program sets.</summary>
    public string TabTitle { get; init; } = "";
    public bool SuppressTitleChanges { get; init; }
    public string TabColor { get; init; } = "";
    public bool AsAdministrator { get; init; }
    public string CloseOnExit { get; init; } = "automatic";
    public string FontFace { get; init; } = "Cascadia Mono";
    public int FontSize { get; init; } = 12;
    /// <summary>Stays in the background color of the profile, also when a program chooses another one for the terminal.</summary>
    public Thickness Padding { get; init; }
    public string CursorShape { get; init; } = "bar";
    /// <summary>In percent. Null to use the one from our own settings.</summary>
    public int? Opacity { get; init; }
    public required TerminalColors Colors { get; init; }
}

/// <param name="Table">The 16 colors that programs use by number.</param>
sealed record TerminalColors(Color Background, Color Foreground, Color SelectionBackground, Color[] Table)
{
    static readonly string[] Names =
    [
        "black", "red", "green", "yellow", "blue", "purple", "cyan", "white",
        "brightBlack", "brightRed", "brightGreen", "brightYellow", "brightBlue", "brightPurple", "brightCyan", "brightWhite"
    ];

    /// <param name="get">Returns the text of a color like "#0C0C0C", or null if it is not set.</param>
    public static TerminalColors Create(Func<string, string?> get)
    {
        Color Read(string name, string fallback)
        {
            try { return PreservedHelpers.ConvertToColor(get(name) ?? fallback); }
            catch (Exception e) when (e is ArgumentException or FormatException) { return PreservedHelpers.ConvertToColor(fallback); }
        }
        return new(Read("background", "#0C0C0C"), Read("foreground", "#CCCCCC"), Read("selectionBackground", "#FFFFFF"), [.. Names.Select(x => Read(x, "#CCCCCC"))]);
    }
}