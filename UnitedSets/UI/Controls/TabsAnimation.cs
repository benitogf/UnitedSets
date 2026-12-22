using System.Numerics;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml.Hosting;
using Windows.UI.ViewManagement;

namespace UnitedSets.UI.Controls;

/// <summary>
/// An abstract window whose tabs open, switch, resize and close in an endless loop.
/// It is animated by the compositor, so it does not use the UI thread.
/// </summary>
public sealed partial class TabsAnimation : Grid
{
    static readonly TimeSpan LoopDuration = TimeSpan.FromSeconds(18);
    static readonly Vector2 Frame = new(440, 280);

    // Where a block is at a time in the loop, from 0 to 1. It moves smoothly to the next one.
    readonly record struct Key(float Time, float X, float Y, float Width, float Height, float Opacity);

    const float TabY = 14, TabHeight = 22, TabWidth = 86, FirstTab = 16, SecondTab = 110, ThirdTab = 204;
    const float MarkerY = TabY + TabHeight + 3;
    const float PaneX = 16, PaneY = 50, PaneWidth = 408, PaneHeight = 214, Gap = 8;
    const float Half = (PaneWidth - Gap) / 2, HalfHeight = (PaneHeight - Gap) / 2, RightHalf = PaneX + Half + Gap, LowerHalf = PaneY + HalfHeight + Gap;
    const float Wide = 270, Narrow = PaneWidth - Wide - Gap, NarrowX = PaneX + Wide + Gap, Tall = 140, Short = PaneHeight - Tall - Gap;

    static readonly Key[][] Blocks =
    [
        // Tabs
        [
            new(0.02f, FirstTab, TabY, 18, TabHeight, 0), new(0.07f, FirstTab, TabY, TabWidth, TabHeight, 0.30f),
            new(0.88f, FirstTab, TabY, TabWidth, TabHeight, 0.30f), new(0.94f, FirstTab, TabY, 18, TabHeight, 0)
        ],
        [
            new(0.16f, SecondTab, TabY, 18, TabHeight, 0), new(0.21f, SecondTab, TabY, TabWidth, TabHeight, 0.30f),
            new(0.62f, SecondTab, TabY, TabWidth, TabHeight, 0.30f), new(0.67f, SecondTab, TabY, 18, TabHeight, 0)
        ],
        [
            new(0.30f, ThirdTab, TabY, 18, TabHeight, 0), new(0.35f, ThirdTab, TabY, TabWidth, TabHeight, 0.30f),
            new(0.63f, ThirdTab, TabY, TabWidth, TabHeight, 0.30f), new(0.69f, SecondTab, TabY, TabWidth, TabHeight, 0.30f),
            new(0.80f, SecondTab, TabY, TabWidth, TabHeight, 0.30f), new(0.86f, SecondTab, TabY, 18, TabHeight, 0)
        ],
        // Marks the open tab
        [
            new(0.04f, FirstTab, MarkerY, 10, 2, 0), new(0.09f, FirstTab, MarkerY, TabWidth, 2, 0.60f),
            new(0.20f, FirstTab, MarkerY, TabWidth, 2, 0.60f), new(0.25f, SecondTab, MarkerY, TabWidth, 2, 0.60f),
            new(0.34f, SecondTab, MarkerY, TabWidth, 2, 0.60f), new(0.39f, ThirdTab, MarkerY, TabWidth, 2, 0.60f),
            new(0.63f, ThirdTab, MarkerY, TabWidth, 2, 0.60f), new(0.69f, SecondTab, MarkerY, TabWidth, 2, 0.60f),
            new(0.78f, SecondTab, MarkerY, TabWidth, 2, 0.60f), new(0.83f, FirstTab, MarkerY, TabWidth, 2, 0.60f),
            new(0.89f, FirstTab, MarkerY, TabWidth, 2, 0.60f), new(0.94f, FirstTab, MarkerY, 10, 2, 0)
        ],
        // Panes
        [
            new(0.05f, PaneX + 40, PaneY + 24, PaneWidth - 80, PaneHeight - 48, 0), new(0.11f, PaneX, PaneY, PaneWidth, PaneHeight, 0.16f),
            new(0.22f, PaneX, PaneY, PaneWidth, PaneHeight, 0.16f), new(0.28f, PaneX, PaneY, Half, PaneHeight, 0.16f),
            new(0.48f, PaneX, PaneY, Half, PaneHeight, 0.16f), new(0.54f, PaneX, PaneY, Wide, PaneHeight, 0.16f),
            new(0.70f, PaneX, PaneY, Wide, PaneHeight, 0.16f), new(0.76f, PaneX, PaneY, PaneWidth, PaneHeight, 0.16f),
            new(0.90f, PaneX, PaneY, PaneWidth, PaneHeight, 0.16f), new(0.97f, PaneX + 40, PaneY + 24, PaneWidth - 80, PaneHeight - 48, 0)
        ],
        [
            new(0.22f, PaneX + PaneWidth - 4, PaneY, 4, PaneHeight, 0), new(0.28f, RightHalf, PaneY, Half, PaneHeight, 0.22f),
            new(0.38f, RightHalf, PaneY, Half, PaneHeight, 0.22f), new(0.44f, RightHalf, PaneY, Half, HalfHeight, 0.22f),
            new(0.48f, RightHalf, PaneY, Half, HalfHeight, 0.22f), new(0.54f, NarrowX, PaneY, Narrow, Tall, 0.22f),
            new(0.63f, NarrowX, PaneY, Narrow, Tall, 0.22f), new(0.68f, NarrowX, PaneY, Narrow, PaneHeight, 0.22f),
            new(0.70f, NarrowX, PaneY, Narrow, PaneHeight, 0.22f), new(0.76f, PaneX + PaneWidth - 4, PaneY, 4, PaneHeight, 0)
        ],
        [
            new(0.38f, RightHalf, PaneY + PaneHeight - 4, Half, 4, 0), new(0.44f, RightHalf, LowerHalf, Half, HalfHeight, 0.28f),
            new(0.48f, RightHalf, LowerHalf, Half, HalfHeight, 0.28f), new(0.54f, NarrowX, PaneY + Tall + Gap, Narrow, Short, 0.28f),
            new(0.63f, NarrowX, PaneY + Tall + Gap, Narrow, Short, 0.28f), new(0.68f, NarrowX, PaneY + PaneHeight - 4, Narrow, 4, 0)
        ]
    ];

    bool isPlaying;
    public bool IsPlaying
    {
        get => isPlaying;
        set
        {
            if (isPlaying == value) return;
            isPlaying = value;
            Rebuild();
        }
    }

    public TabsAnimation()
    {
        Width = Frame.X;
        Height = Frame.Y;
        Loaded += (_, _) => Rebuild();
        ActualThemeChanged += (_, _) => Rebuild();
    }

    void Rebuild()
    {
        if (!isPlaying || !IsLoaded)
        {
            ElementCompositionPreview.SetElementChildVisual(this, null);
            return;
        }
        var compositor = ElementCompositionPreview.GetElementVisual(this).Compositor;
        var color = ActualTheme is ElementTheme.Light ? Color.FromArgb(255, 74, 98, 130) : Color.FromArgb(255, 132, 158, 190);
        var isAnimated = new UISettings().AnimationsEnabled;
        var container = compositor.CreateContainerVisual();
        container.Size = Frame;
        container.Children.InsertAtTop(CreateFrame(compositor, color));
        foreach (var keys in Blocks)
            container.Children.InsertAtTop(CreateBlock(compositor, color, keys, isAnimated));
        ElementCompositionPreview.SetElementChildVisual(this, container);
    }

    static ShapeVisual CreateFrame(Compositor compositor, Color color)
    {
        var geometry = compositor.CreateRoundedRectangleGeometry();
        geometry.Size = Frame - Vector2.One * 2;
        geometry.Offset = Vector2.One;
        geometry.CornerRadius = new(12);
        var shape = compositor.CreateSpriteShape(geometry);
        shape.StrokeBrush = compositor.CreateColorBrush(color);
        shape.StrokeThickness = 1.5f;
        var visual = compositor.CreateShapeVisual();
        visual.Size = Frame;
        visual.Opacity = 0.35f;
        visual.Shapes.Add(shape);
        return visual;
    }

    static ShapeVisual CreateBlock(Compositor compositor, Color color, Key[] keys, bool isAnimated)
    {
        var geometry = compositor.CreateRoundedRectangleGeometry();
        geometry.CornerRadius = new(keys[0].Height <= 2 ? 1 : 6);
        var shape = compositor.CreateSpriteShape(geometry);
        shape.FillBrush = compositor.CreateColorBrush(color);
        var visual = compositor.CreateShapeVisual();
        visual.Size = Frame;
        visual.Shapes.Add(shape);

        if (!isAnimated)
        {
            // A moment where every tab is open
            const float still = 0.45f;
            var key = keys.LastOrDefault(x => x.Time <= still, keys[0]);
            geometry.Size = new(key.Width, key.Height);
            geometry.Offset = new(key.X, key.Y);
            visual.Opacity = key.Opacity;
            return visual;
        }

        var ease = compositor.CreateCubicBezierEasingFunction(new(0.45f, 0), new(0.15f, 1));
        var size = compositor.CreateVector2KeyFrameAnimation();
        var offset = compositor.CreateVector2KeyFrameAnimation();
        var opacity = compositor.CreateScalarKeyFrameAnimation();
        foreach (var animation in new KeyFrameAnimation[] { size, offset, opacity })
        {
            animation.Duration = LoopDuration;
            animation.IterationBehavior = AnimationIterationBehavior.Forever;
        }
        foreach (var key in keys.Prepend(keys[0] with { Time = 0 }).Append(keys[^1] with { Time = 1 }))
        {
            size.InsertKeyFrame(key.Time, new(key.Width, key.Height), ease);
            offset.InsertKeyFrame(key.Time, new(key.X, key.Y), ease);
            opacity.InsertKeyFrame(key.Time, key.Opacity, ease);
        }
        geometry.StartAnimation("Size", size);
        geometry.StartAnimation("Offset", offset);
        visual.StartAnimation("Opacity", opacity);
        return visual;
    }
}