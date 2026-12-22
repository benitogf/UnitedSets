using System.Numerics;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml.Hosting;

namespace UnitedSets.UI.Controls;

/// <summary>
/// A progress bar for an app that is starting. How long that takes is not known, so it slows down towards the end
/// instead of stopping. It is animated by the compositor, which keeps it smooth while the UI thread is busy.
/// </summary>
public sealed partial class LoadingView : Grid
{
    const float BarWidth = 260;
    static readonly TimeSpan TypicalDuration = TimeSpan.FromSeconds(9);
    static readonly TimeSpan CompleteDuration = TimeSpan.FromMilliseconds(250);
    public static readonly TimeSpan FadeDuration = TimeSpan.FromMilliseconds(220);

    readonly string name;
    readonly TextBlock text;
    readonly InsetClip clip;
    bool completed;

    public LoadingView(string name)
    {
        this.name = name;
        Background = (Brush)Application.Current.Resources["TabContentBrush"];
        text = new() { Text = $"{name} starts after the other apps", HorizontalAlignment = HorizontalAlignment.Center, Opacity = 0.7 };
        var bar = new Border
        {
            Width = BarWidth,
            Height = 4,
            CornerRadius = new(2),
            Background = (Brush)Application.Current.Resources["AccentFillColorDefaultBrush"]
        };
        var track = new Border
        {
            Width = BarWidth,
            Height = 4,
            CornerRadius = new(2),
            Background = (Brush)Application.Current.Resources["ControlStrokeColorDefaultBrush"]
        };
        Children.Add(new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Spacing = 16,
            Children =
            {
                text,
                new Grid { Children = { track, bar } }
            }
        });

        var visual = ElementCompositionPreview.GetElementVisual(bar);
        var compositor = visual.Compositor;
        clip = compositor.CreateInsetClip(0, 0, BarWidth, 0);
        visual.Clip = clip;

    }

    public void Start()
    {
        text.Text = $"Starting {name}";
        var compositor = clip.Compositor;
        var progress = compositor.CreateScalarKeyFrameAnimation();
        progress.Duration = TypicalDuration * 4;
        progress.InsertKeyFrame(0, BarWidth);
        progress.InsertKeyFrame(0.25f, BarWidth * 0.12f, compositor.CreateCubicBezierEasingFunction(new Vector2(0.2f, 0.5f), new Vector2(0.6f, 0.9f)));
        progress.InsertKeyFrame(1, BarWidth * 0.02f, compositor.CreateLinearEasingFunction());
        clip.StartAnimation(nameof(InsetClip.RightInset), progress);
    }

    /// <summary>
    /// Fills the bar and fades out.
    /// </summary>
    public async Task CompleteAsync()
    {
        if (completed) return;
        completed = true;
        var compositor = clip.Compositor;
        var fill = compositor.CreateScalarKeyFrameAnimation();
        fill.Duration = CompleteDuration;
        fill.InsertKeyFrame(1, 0);
        clip.StartAnimation(nameof(InsetClip.RightInset), fill);
        await Task.Delay(CompleteDuration);

        var fade = compositor.CreateScalarKeyFrameAnimation();
        fade.Duration = FadeDuration;
        fade.InsertKeyFrame(1, 0);
        ElementCompositionPreview.GetElementVisual(this).StartAnimation("Opacity", fade);
    }
}