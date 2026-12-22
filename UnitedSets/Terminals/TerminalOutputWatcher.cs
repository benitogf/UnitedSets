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
    }
}