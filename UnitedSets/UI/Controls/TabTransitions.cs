using System.Collections.Specialized;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Media.Animation;

namespace UnitedSets.UI.Controls;

/// <summary>
/// Lets the other tabs slide together when one is closed, and nothing else. An app that has started replaces its item
/// in the list, which for the list is a tab that was removed and a new one. With transitions that always stay on,
/// the tab would be gone for a moment and then slide in from the place of a closed one.
/// </summary>
static class TabTransitions
{
    static readonly TimeSpan Duration = TimeSpan.FromMilliseconds(400);

    public static void Attach(ListViewBase list)
    {
        list.ItemContainerTransitions = [];
        var timer = list.DispatcherQueue.CreateTimer();
        timer.Interval = Duration;
        timer.IsRepeating = false;
        timer.Tick += (_, _) => list.ItemContainerTransitions = [];
        list.Loaded += (_, _) =>
        {
            UnitedSetsApp.Current.Tabs.CollectionChanged -= OnTabsChanged;
            UnitedSetsApp.Current.Tabs.CollectionChanged += OnTabsChanged;
        };
        list.Unloaded += (_, _) => UnitedSetsApp.Current.Tabs.CollectionChanged -= OnTabsChanged;

        void OnTabsChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            timer.Stop();
            if (e.Action is not NotifyCollectionChangedAction.Remove)
            {
                list.ItemContainerTransitions = [];
                return;
            }
            list.ItemContainerTransitions = [new RepositionThemeTransition { IsStaggeringEnabled = false }];
            timer.Start();
        }
    }
}