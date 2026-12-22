namespace UnitedSets.UI.Controls;

/// <summary>
/// A small question next to what it is about. It is its own window, so hosted windows do not cover it.
/// </summary>
sealed partial class ConfirmFlyout : BackdropedFlyout
{
    public ConfirmFlyout(string question, string confirmText, Action onConfirm)
    {
        var confirm = new Button
        {
            Content = confirmText,
            MinWidth = 90,
            Style = (Style)Application.Current.Resources["AccentButtonStyle"]
        };
        var cancel = new Button { Content = "Cancel", MinWidth = 90 };
        confirm.Click += (_, _) =>
        {
            Hide();
            onConfirm();
        };
        cancel.Click += (_, _) => Hide();
        Content = new StackPanel
        {
            Spacing = 14,
            Children =
            {
                new TextBlock { Text = question, TextWrapping = TextWrapping.Wrap, MaxWidth = 280 },
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Spacing = 8,
                    Children = { confirm, cancel }
                }
            }
        };
        Opened += (_, _) => confirm.Focus(FocusState.Programmatic);
    }
}