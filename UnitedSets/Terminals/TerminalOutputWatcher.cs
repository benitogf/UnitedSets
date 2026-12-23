using System.Globalization;
using System.Text;

namespace UnitedSets.Terminals;

/// <summary>
/// Picks the parts out of the output that the engine handles but does not tell us about.
/// </summary>
sealed class TerminalOutputWatcher
{
    const int MaxTitleLength = 1024;
    const char Escape = '\x1b', Bell = '\a';

    /// <summary>The program changed the title of its window.</summary>
    public event Action<string>? TitleChanged;
    /// <summary>The program chose another background color, or null to go back to the usual one.</summary>
    public event Action<Color?>? BackgroundChanged;
    /// <summary>Whether the program wants to know that text was pasted instead of typed.</summary>
    public bool WantsPasteMarkers { get; private set; }
    public bool UsesMouse => mouseModes.Count > 0;
    // Programs turn on several and turn them off one by one
    readonly HashSet<string> mouseModes = [];
    /// <summary>Whether the program draws all of the screen, like an editor.</summary>
    public bool IsFullScreen { get; private set; }
    /// <summary>Whether the mouse wheel should act like the arrow keys while <see cref="IsFullScreen"/>.</summary>
    public bool WantsArrowKeysForWheel { get; private set; } = true;

    enum State { Text, Escape, Csi, Osc, OscEscape }
    State state;
    // A sequence can be split over several parts of the output
    readonly StringBuilder sequence = new();

    public void Read(string output)
    {
        foreach (var c in output)
        {
            switch (state)
            {
                case State.Text:
                    if (c == Escape) state = State.Escape;
                    break;
                case State.Escape:
                    sequence.Clear();
                    // Resets everything
                    if (c == 'c') BackgroundChanged?.Invoke(null);
                    state = c switch { '[' => State.Csi, ']' => State.Osc, Escape => State.Escape, _ => State.Text };
                    break;
                case State.Csi:
                    if (c == Escape) state = State.Escape;
                    else if (c is >= '@' and <= '~')
                    {
                        OnCsi(c);
                        state = State.Text;
                    }
                    else Add(c);
                    break;
                case State.Osc:
                    if (c == Bell)
                    {
                        OnOsc();
                        state = State.Text;
                    }
                    else if (c == Escape) state = State.OscEscape;
                    else Add(c);
                    break;
                case State.OscEscape:
                    if (c == '\\') OnOsc();
                    state = c == Escape ? State.Escape : State.Text;
                    break;
            }
        }
    }

    void Add(char c)
    {
        if (sequence.Length < MaxTitleLength)
            sequence.Append(c);
    }

    void OnCsi(char final)
    {
        if (final is not ('h' or 'l') || sequence.Length == 0 || sequence[0] != '?') return;
        var isOn = final == 'h';
        foreach (var mode in sequence.ToString(1, sequence.Length - 1).Split(';'))
            switch (mode)
            {
                case "2004":
                    WantsPasteMarkers = isOn;
                    break;
                case "1000" or "1002" or "1003":
                    if (isOn) mouseModes.Add(mode);
                    else mouseModes.Remove(mode);
                    break;
                case "1007":
                    WantsArrowKeysForWheel = isOn;
                    break;
                case "47" or "1047" or "1049":
                    IsFullScreen = isOn;
                    break;
            }
    }

    void OnOsc()
    {
        var text = sequence.ToString();
        if (text.StartsWith("0;", StringComparison.Ordinal) || text.StartsWith("2;", StringComparison.Ordinal))
            TitleChanged?.Invoke(text[2..].Trim());
        else if (text is "111" or "111;")
            BackgroundChanged?.Invoke(null);
        else if (text.StartsWith("10;", StringComparison.Ordinal) || text.StartsWith("11;", StringComparison.Ordinal))
        {
            // The first number is for the first color, and the colors after it are for the next numbers
            var colors = text.Split(';');
            var index = text[1] == '0' ? 2 : 1;
            if (index < colors.Length && ReadColor(colors[index]) is { } color)
                BackgroundChanged?.Invoke(color);
        }
    }

    /// <returns>Null if it is not a color, for example because the program only asks for the current one.</returns>
    static Color? ReadColor(string text)
    {
        string[] parts;
        if (text.StartsWith("rgb:", StringComparison.OrdinalIgnoreCase))
            parts = text[4..].Split('/');
        else if (text.StartsWith('#') && text.Length is 4 or 7 or 10 or 13)
        {
            var length = (text.Length - 1) / 3;
            parts = [text.Substring(1, length), text.Substring(1 + length, length), text.Substring(1 + 2 * length, length)];
        }
        else return null;
        if (parts.Length != 3) return null;
        Span<byte> values = stackalloc byte[3];
        for (var i = 0; i < 3; i++)
        {
            if (parts[i].Length is < 1 or > 4 || !int.TryParse(parts[i], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var value)) return null;
            values[i] = (byte)Math.Round(value * 255d / ((1 << 4 * parts[i].Length) - 1));
        }
        return Color.FromArgb(255, values[0], values[1], values[2]);
    }
}