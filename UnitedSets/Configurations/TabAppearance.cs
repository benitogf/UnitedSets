namespace UnitedSets.Configurations;

/// <summary>
/// How a tab looks, when it is not left to the app inside it.
/// </summary>
/// <param name="Name">Empty for the title of the window.</param>
/// <param name="Color">For example "#C0392B", or empty for no color.</param>
/// <param name="Icon">The path of an image or program, <see cref="GlyphPrefix"/> and a character code, or empty for the icon of the window.</param>
public readonly record struct TabAppearance(string? Name, string? Color, string? Icon)
{
    public const string GlyphPrefix = "glyph:";

    // All of them are dark enough for white text
    public static readonly string[] Colors =
    [
        "#B3372B", "#B0500F", "#8A6A00", "#4C7A1E", "#1E7A4C", "#007A78",
        "#0A6EA8", "#3D55B5", "#6B45B0", "#96379C", "#AD2F63", "#5A6472"
    ];
    // From the icon font of Windows
    public static readonly string[] Glyphs =
    [
        "E7FC", "E734", "EB51", "E945", "EA18", "E706", "E708", "E80F", "E77B", "E7C1", "E8D7", "E90F"
    ];
}