using UnitedSets.Configurations;

namespace UnitedSets.UI.Controls;

/// <summary>
/// Asks for the name to save the open tabs under.
/// </summary>
sealed partial class SaveSetFlyout : BackdropedFlyout
{
    public SaveSetFlyout()
    {
        ShouldConstrainToRootBounds = false;
        Placement = Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.BottomEdgeAlignedLeft;
        var app = UnitedSetsApp.Current;
        var existing = SavedSet.GetNames();
        var name = new TextBox { Header = "Save the open tabs as", PlaceholderText = "Name", Text = app.CurrentSetName };
        var save = new Button { MinWidth = 90, Style = (Style)Application.Current.Resources["AccentButtonStyle"] };
        var cancel = new Button { Content = "Cancel", MinWidth = 90 };
        void Update()
        {
            var text = name.Text.Trim();
            save.IsEnabled = SavedSet.IsValidName(text);
            save.Content = existing.Contains(text, StringComparer.OrdinalIgnoreCase) ? "Replace" : "Save";
        }
        void Save()
        {
            if (!save.IsEnabled) return;
            Hide();
            app.SaveSet(name.Text.Trim());
        }
        name.TextChanged += (_, _) => Update();
        name.KeyDown += (_, e) =>
        {
            if (e.Key is Windows.System.VirtualKey.Enter) Save();
        };
        save.Click += (_, _) => Save();
        cancel.Click += (_, _) => Hide();
        Content = new StackPanel
        {
            Width = 260,
            Spacing = 14,
            Children =
            {
                name,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Spacing = 8,
                    Children = { save, cancel }
                }
            }
        };
        Update();
        Opened += (_, _) =>
        {
            name.Focus(FocusState.Programmatic);
            name.SelectAll();
        };
    }
}