using UnitedSets.UI.Controls;
using UnitedSets.UI.FlyoutModules;

namespace UnitedSets.Tabs;

public abstract partial class TabBase : INotifyPropertyChanged
{
	public const bool DefaultIsSwitcherVisible = true;
	[AutoNotifyProperty]
	bool _IsSelected;
    [OptionalParameter(nameof(IsSwitcherVisible), DefaultIsSwitcherVisible)]
    public TabBase(bool IsSwitcherVisible)
    {
		AllTabs.Add(this);
        this.IsSwitcherVisible = IsSwitcherVisible;
        InitSwitcher();
    }
	protected virtual void DoShowTab() {
		UnitedSetsApp.Current.SelectedTab = this;
    }
    protected void ShowFlyout(UIElement Element, UIElement RelativeTo)
    {
        ShowFlyout([Element], RelativeTo);
    }

    protected async void ShowFlyout(UIElement[] Elements, UIElement RelativeTo) {
		await Task.Delay(300);
        StackPanel sp;
        var flyout = new BackdropedFlyout
        {
            Content = sp = new StackPanel
            {
                Width = 350,
                Spacing = 8,
                Children =
                {
                    new BasicTabFlyoutModule(this)
                }
            },
            ShouldConstrainToRootBounds = false,
            Placement = Microsoft.UI.Xaml.Controls.Primitives.FlyoutPlacementMode.Bottom
        };
        if (Elements.Length > 0)
        {
            var more = new StackPanel { Spacing = 8 };
            foreach (var element in Elements)
                more.Children.Add(element);
            // Rarely needed, and much longer than the rest
            sp.Children.Add(new Expander
            {
                Header = "Window settings",
                Content = more,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch
            });
        }
        flyout.ShowAt((FrameworkElement)RelativeTo);
    }
	protected virtual void DoRemoveTab()
    {
        UnitedSetsApp.Current.DispatcherQueue.TryEnqueue(() => UnitedSetsApp.Current.Tabs.Remove(this));
    }
}
