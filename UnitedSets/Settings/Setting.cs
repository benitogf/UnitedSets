using UnitedSets.Apps;

namespace UnitedSets.Settings;

public abstract class Setting<T>(Func<T> Getter, Action<T> Setter) : Setting
{
    public T Value
    {
        get => Getter();
        set
        {
            if (EqualityComparer<T>.Default.Equals(Getter(), value))
                return;
            Setter(value);
            PropertyChanged?.Invoke(this, new(nameof(Value)));
        }
    }

    public override event PropertyChangedEventHandler? PropertyChanged;
}
/// <summary>The pages of the settings window.</summary>
public enum SettingSection
{
    Apps,
    Tabs,
    Terminals,
    Appearance,
    General
}
public abstract class Setting : INotifyPropertyChanged
{
    public required string Title { get; set; }
    public string Description { get; set; } = "";
    public SymbolEx Icon { get; set; } = default;
    public SettingSection Section { get; set; } = SettingSection.General;
    public bool RequiresRestart { get; set; } = false;
    public Visibility OOBEUserInterfaceVisibility { get; set; } = Visibility.Collapsed;
    public Visibility UserInterfaceVisibility { get; set; } = Constants.VisibleOnExperimental;

    public abstract event PropertyChangedEventHandler? PropertyChanged;
}
