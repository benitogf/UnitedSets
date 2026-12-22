using Microsoft.UI.Xaml.Media.Imaging;
using System.Drawing;

namespace UnitedSets.Tabs;

partial class WindowHostTab
{
    public override IEnumerable<WindowEx> Windows => Enumerable.Repeat(Window, 1);
    public override IEnumerable<WindowHoster.RegisteredWindow> HostedWindows => [RegisteredWindow];
    // The name the user knows it by. The title of a window can change at any time.
    public override string DefaultTitle => LaunchedApp?.Name ?? Window.TitleText;

    [Property(
        OverrideKeyword = true,
        Visibility = GeneratorVisibility.Protected,
        SetVisibility = GeneratorVisibility.DoNotGenerate
    )]
    Bitmap? _BitmapIcon;
    [Property(PropertyName = "Icon", OverrideKeyword = true, SetVisibility = GeneratorVisibility.DoNotGenerate)]
    BitmapImage? _IconBmpImg;
    
    [Property(CustomGetExpression = "_IsDisposed || !Window.IsValid", SetVisibility = GeneratorVisibility.DoNotGenerate, OverrideKeyword = true)]
    bool _IsDisposed = false;
}
