using Microsoft.Windows.Storage.Pickers;
using UnitedSets.Configurations;
using UnitedSets.Helpers;

namespace UnitedSets.UI.Controls;

/// <summary>
/// Lets the user choose the color and icon of a tab.
/// </summary>
[DependencyProperty(typeof(LaunchProfile), "App", UseNullableReferenceType = true, GenerateLocalOnPropertyChangedMethod = true)]
public sealed partial class TabAppearancePicker : StackPanel
{
    const double ChoiceSize = 26;
    static readonly FontFamily IconFont = new("Segoe Fluent Icons,Segoe MDL2 Assets");

    public string? SelectedColor { get; private set; }
    public string? SelectedIcon { get; private set; }
    public event Action? Changed;

    readonly List<(string? Value, Button Button)> colorChoices = [], iconChoices = [];
    readonly TextBlock imageName = new() { VerticalAlignment = VerticalAlignment.Center, Opacity = 0.7, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 150 };

    public TabAppearancePicker()
    {
        Spacing = 8;
        Children.Add(new TextBlock { Text = "Color" });
        Children.Add(CreateChoices(colorChoices, TabAppearance.Colors, "No color",
            x => new Border { Background = PreservedHelpers.ColorStrToBrush(x), CornerRadius = new(4) },
            x => { SelectedColor = x; NotifyChanged(); }
        ));
        Children.Add(new TextBlock { Text = "Icon", Margin = new(0, 4, 0, 0) });
        Children.Add(CreateChoices(iconChoices, [.. TabAppearance.Glyphs.Select(x => TabAppearance.GlyphPrefix + x)], "Icon of the app",
            x => new FontIcon { Glyph = TabIcon.GetGlyph(x), FontFamily = IconFont, FontSize = 14 },
            x => { SelectedIcon = x; NotifyChanged(); }
        ));
        var chooseImage = new Button { Content = "Choose image..." };
        chooseImage.Click += (_, _) => ChooseImage();
        Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { chooseImage, imageName } });
        UpdateSelection();
    }

    public void Show(string? color, string? icon)
    {
        SelectedColor = string.IsNullOrWhiteSpace(color) ? null : color;
        SelectedIcon = string.IsNullOrWhiteSpace(icon) ? null : icon;
        UpdateSelection();
    }

    partial void OnAppChanged(LaunchProfile? oldValue, LaunchProfile? newValue)
        => Show(newValue?.TabColor, newValue?.TabIcon);

    void NotifyChanged()
    {
        UpdateSelection();
        if (App is { } app)
        {
            app.TabColor = SelectedColor ?? "";
            app.TabIcon = SelectedIcon ?? "";
        }
        Changed?.Invoke();
    }

    void UpdateSelection()
    {
        Mark(colorChoices, SelectedColor);
        Mark(iconChoices, SelectedIcon);
        imageName.Text = SelectedIcon is null || TabIcon.GetGlyph(SelectedIcon).Length > 0 ? "" : Path.GetFileName(SelectedIcon);

        static void Mark(List<(string? Value, Button Button)> choices, string? selected)
        {
            foreach (var (value, button) in choices)
                button.BorderBrush = value == selected
                    ? (Brush)Application.Current.Resources["TextFillColorPrimaryBrush"]
                    : new SolidColorBrush(Colors.Transparent);
        }
    }

    static Grid CreateChoices(List<(string? Value, Button Button)> choices, string[] values, string noneText, Func<string, UIElement> createContent, Action<string?> onClick)
    {
        const int columns = 7;
        var grid = new Grid { ColumnSpacing = 6, RowSpacing = 6, HorizontalAlignment = HorizontalAlignment.Left };
        for (var i = 0; i < columns; i++)
            grid.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        foreach (var value in values.Prepend<string?>(null))
        {
            var button = new Button
            {
                Width = ChoiceSize,
                Height = ChoiceSize,
                Padding = new(2),
                BorderThickness = new(2),
                CornerRadius = new(6),
                Background = new SolidColorBrush(Colors.Transparent),
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                VerticalContentAlignment = VerticalAlignment.Stretch,
                Content = value is null
                    ? new FontIcon { Glyph = "\uE711", FontFamily = IconFont, FontSize = 11, Opacity = 0.7 }
                    : createContent(value)
            };
            var name = value is null ? noneText : value.Replace(TabAppearance.GlyphPrefix, "Icon ");
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, name);
            if (value is null)
                ToolTipService.SetToolTip(button, name);
            button.Click += (_, _) => onClick(value);
            if (choices.Count % columns == 0)
                grid.RowDefinitions.Add(new() { Height = GridLength.Auto });
            Grid.SetRow(button, choices.Count / columns);
            Grid.SetColumn(button, choices.Count % columns);
            choices.Add((value, button));
            grid.Children.Add(button);
        }
        return grid;
    }

    async void ChooseImage()
    {
        var picker = new FileOpenPicker(XamlRoot.ContentIslandEnvironment.AppWindowId);
        foreach (var type in TabIcon.FileTypes)
            picker.FileTypeFilter.Add(type);
        if (await picker.PickSingleFileAsync() is not { } file) return;
        SelectedIcon = file.Path;
        NotifyChanged();
    }
}