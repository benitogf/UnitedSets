namespace UnitedSets.UI.Controls;

public partial class HomeBackground : Grid
{
    public HomeBackground()
    {
        InitializeComponent();
        var showInfo = UnitedSetsApp.Current.Settings.HomePageInfo;
        showInfo.PropertyChanged += (_, _) => Update();
        // Hidden while a tab is open, when nothing should be drawn behind the hosted app
        RegisterPropertyChangedCallback(VisibilityProperty, (_, _) => Update());
        Update();

        void Update()
        {
            info.Visibility = showInfo.Value ? Visibility.Visible : Visibility.Collapsed;
            animation.Visibility = showInfo.Value ? Visibility.Collapsed : Visibility.Visible;
            animation.IsPlaying = !showInfo.Value && Visibility is Visibility.Visible;
        }
    }
}