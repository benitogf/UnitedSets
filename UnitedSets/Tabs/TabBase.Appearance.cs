using Microsoft.UI.Xaml.Media.Imaging;
using UnitedSets.Configurations;
using UnitedSets.Helpers;

namespace UnitedSets.Tabs;

partial class TabBase
{
    static readonly SolidColorBrush NoColor = new(Colors.Transparent);

    string? color;
    public string? Color
    {
        get => color;
        set
        {
            if (string.IsNullOrWhiteSpace(value)) value = null;
            if (color == value) return;
            color = value;
            ColorBrush = value is null ? NoColor : PreservedHelpers.ColorStrToBrush(value);
            InvokePropertyChanged(nameof(ColorBrush));
            InvokePropertyChanged(nameof(TabTheme));
        }
    }
    public Brush ColorBrush { get; private set; } = NoColor;
    // The colors need white text
    public ElementTheme TabTheme => color is null ? ElementTheme.Default : ElementTheme.Dark;

    string? customIcon;
    BitmapImage? customImage;
    public string? CustomIcon
    {
        get => customIcon;
        set
        {
            if (string.IsNullOrWhiteSpace(value)) value = null;
            if (customIcon == value) return;
            customIcon = value;
            LoadCustomIcon();
        }
    }
    async void LoadCustomIcon()
    {
        var icon = customIcon;
        var image = await TabIcon.LoadImageAsync(icon);
        // Another one was chosen meanwhile
        if (icon != customIcon) return;
        customImage = image;
        IconGlyph = TabIcon.GetGlyph(icon);
        InvokePropertyChanged(nameof(IconGlyph));
        InvokePropertyChanged(nameof(DisplayIcon));
    }
    public string IconGlyph { get; private set; } = "";
    public BitmapImage? DisplayIcon => IconGlyph.Length > 0 ? null : customImage ?? Icon;

    public TabAppearance Appearance
    {
        get => new(CustomTitle, Color, CustomIcon);
        set
        {
            CustomTitle = value.Name ?? "";
            Color = value.Color;
            CustomIcon = value.Icon;
        }
    }

    /// <summary>
    /// The app this tab was opened with, if it was started from United Sets.
    /// </summary>
    public LaunchProfile? LaunchedApp { get; protected set; }
}