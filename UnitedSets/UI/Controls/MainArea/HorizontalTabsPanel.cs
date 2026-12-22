using Microsoft.UI.Xaml.Controls.Primitives;
using UnitedSets.Tabs;

namespace UnitedSets.UI.Controls.MainArea;

[QuickMarkup("""
    using UnitedSets.Apps;
    GridLength LeftInset;
    GridLength RightInset;
    <root>
        <.RowDefinitions>
            <RowDefinition Auto />
            <RowDefinition />
        </.RowDefinitions>
        TabViewBorder = <Border Height=40 PointerMoved+=`DragRegion_PointerMoved` Background=`Solid(Colors.Transparent)`>
            DragRegion = <UnitedSetsDragRegion Background=`Solid(Colors.Transparent)` StretchH StretchV>
                <.ColumnDefinitions>
                    <ColumnDefinition Width=`LeftInset` />
                    <ColumnDefinition />
                    <ColumnDefinition Width=32 />
                    <ColumnDefinition Auto />
                </.ColumnDefinitions>
                <CaptionButtons Grid.Column=3 StretchV />
                TabView = <HorizontalTabs Grid.Column=1 Left VerticalAlignment=Bottom
                    SelectedItem=`UnitedSetsApp.Current.SelectedTab`
                    SelectedItem=>`SelectedTabBindback`
                    @SelectionChanged+=`TabSelectionChanged?.Invoke()`
                    TabStripFooter=<AddTabSplitButton
                        Canvas.ZIndex=8
                        Margin=`new(6,0,0,0)`
                        Left
                        TitleBarInteractable
                    />
                />
            </UnitedSetsDragRegion>
        </Border>
        MainAreaBorder = <Border Grid.Row=1>
            <TabVisualizer
                Tab=`UnitedSetsApp.Current.SelectedTab`
                HorizontalContentAlignment=Stretch
                VerticalContentAlignment=Stretch
            />
        </Border>
    </root>
    """)]
partial class HorizontalTabsPanel : Grid, IMainAreaPanel
{
    static object SelectedTabBindback
    {
        set => UnitedSetsApp.Current.SelectedTab = (TabBase)value;
    }
    const double RowHeight = 40, MaximizedRowHeight = 32;
    public HorizontalTabsPanel()
    {
        Init();
        // The space above the tabs is only there to grab the window, which nobody can do at the edge of the screen
        Loaded += (_, _) =>
        {
            var window = Microsoft.UI.Windowing.AppWindow.GetFromWindowId(XamlRoot.ContentIslandEnvironment.AppWindowId);
            window.Changed += (_, x) => { if (x.DidPresenterChange || x.DidSizeChange) Update(); };
            Update();

            void Update() => TabViewBorder.Height =
                window.Presenter is Microsoft.UI.Windowing.OverlappedPresenter { State: Microsoft.UI.Windowing.OverlappedPresenterState.Maximized } ? MaximizedRowHeight : RowHeight;
        };
    }
    public event Action? TabSelectionChanged;
    DateTime LatestUpdate;
    private void DragRegion_PointerMoved(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e)
    {
        if (DateTime.UtcNow - LatestUpdate < TimeSpan.FromSeconds(1))
        {
            LatestUpdate = DateTime.UtcNow;
            return;
        }
        DragRegion.UpdateRegion();
        LatestUpdate = DateTime.UtcNow;
    }
    public System.Drawing.Rectangle GetMainAreaRectangle(UIElement reference)
    {
        var Pt = MainAreaBorder.TransformToVisual(reference).TransformPoint(
            new Point(0, 0)
        );
        var size = MainAreaBorder.ActualSize;
        return new System.Drawing.Rectangle((int)Pt._x, (int)Pt._y, (int)size.X, (int)size.Y);
    }
    public void ShowClosingFlyout(FlyoutBase flyoutBase)
    => flyoutBase.ShowAt(MainAreaBorder);
}
