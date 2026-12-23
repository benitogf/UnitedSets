namespace UnitedSets.Settings;

public partial class PercentSetting(Func<int> Getter, Action<int> Setter) : Setting<int>(Getter, Setter)
{
    public int Minimum { get; init; }

    public double ToSlider(int value) => value;
    public void FromSlider(double value) => Value = (int)Math.Round(value);
    public string Format(int value) => $"{value}%";
}
