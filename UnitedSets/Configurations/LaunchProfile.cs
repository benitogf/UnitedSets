namespace UnitedSets.Configurations;

/// <summary>
/// An app that can be started and opened as a tab in one step.
/// </summary>
public class LaunchProfile
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    public string Executable { get; set; } = "";
    public string Arguments { get; set; } = "";
    /// <summary>
    /// Falls back to the folder of <see cref="Executable"/> when empty.
    /// </summary>
    public string WorkingDirectory { get; set; } = "";
    /// <summary>
    /// What its tabs are called. The title of the window when empty.
    /// </summary>
    public string TabName { get; set; } = "";
    public string TabColor { get; set; } = "";
    public string TabIcon { get; set; } = "";
}
