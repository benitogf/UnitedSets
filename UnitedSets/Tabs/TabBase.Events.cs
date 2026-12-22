using UnitedSets.Mvvm.Services;
using UnitedSets.UI.Controls;

namespace UnitedSets.Tabs;

partial class TabBase
{
    [Event(typeof(TypedEventHandler<TabViewItem, TabViewTabCloseRequestedEventArgs>), Visibility = GeneratorVisibility.Public, Name = "TabCloseRequestedEv")]
    void TabCloseRequested(TabViewItem sender) => RequestClose(sender);

    [Event(typeof(RoutedEventHandler), Visibility = GeneratorVisibility.Public, Name = "TabCloseClickEv")]
    void TabCloseClick([CastFrom(typeof(object))] FrameworkElement sender) => RequestClose(sender);

    void RequestClose(FrameworkElement sender)
    {
        if (Settings.CloseTabBehavior.Value is CloseTabBehaviors.CloseWindow)
        {
            // Nothing is lost yet, and an app that starts takes the focus, which would dismiss the question
            if (LoadingView is not null)
            {
                _ = CancelStartAsync();
                return;
            }
            if (this is TerminalTab)
            {
                _ = TryCloseAsync();
                return;
            }
            // The tab goes away once the app has closed, which it may refuse, for example to ask about unsaved work
            new ConfirmFlyout($"Close {Title}?", "Close", () => _ = TryCloseAsync()).ShowAt(sender);
            return;
        }
        DoShowTab();
        DetachAndDispose(JumpToCursor: true);
    }
}
