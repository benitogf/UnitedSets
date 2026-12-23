using System.Numerics;
using System.Runtime.InteropServices;
using Microsoft.UI.Composition;
using Microsoft.UI.Composition.SystemBackdrops;
using UnitedSets.Mvvm.Services;
using WindowHoster;
using WinRT;
using Windows.UI.Composition.Desktop;
using CompositionBrush = Windows.UI.Composition.CompositionBrush;
using SpriteVisual = Windows.UI.Composition.SpriteVisual;

namespace UnitedSets.UI.AppWindows;

/// <summary>
/// The material behind the content of a window. Unlike the one that a window has on its own, it can leave out a part,
/// where the desktop is visible as it is.
/// </summary>
/// <remarks>The window needs a transparent backdrop, because this is drawn below it.</remarks>
sealed partial class WindowBackdrop
{
    readonly nint window;
    readonly FrameworkElement content;
    ISystemBackdropControllerWithTargets? controller;
    Target? target;
    DesktopWindowTarget? windowTarget;
    SpriteVisual? above, before;
    (int X, int Y)? opening;

    public WindowBackdrop(nint window, FrameworkElement content)
    {
        this.window = window;
        this.content = content;
        content.ActualThemeChanged += (_, _) => UpdateTheme();
        content.Loaded += (_, _) => UpdateTheme();
    }

    public void SetMaterial(USBackdrop material)
    {
        if (controller is not null && target is not null)
            controller.RemoveSystemBackdropTarget(target);
        (controller as IDisposable)?.Dispose();
        windowTarget?.Dispose();
        (target, windowTarget, above, before) = (null, null, null, null);

        content.DispatcherQueue.EnsureSystemDispatcherQueue();
        controller = material.CreateController();
        if (controller is null) return;
        UpdateTheme();
        controller.AddSystemBackdropTarget(target = new(OnBrushChanged));
    }

    /// <summary>
    /// Leaves out everything to the right of and below a point, in pixels. Null to leave out nothing.
    /// </summary>
    public void SetOpening((int X, int Y)? value)
    {
        if (opening == value) return;
        opening = value;
        Arrange();
    }

    void UpdateTheme() => controller?.SetSystemBackdropConfiguration(new()
    {
        // It should look the same while an app in a tab has the focus
        IsInputActive = true,
        Theme = content.ActualTheme switch
        {
            ElementTheme.Dark => SystemBackdropTheme.Dark,
            ElementTheme.Light => SystemBackdropTheme.Light,
            _ => SystemBackdropTheme.Default
        }
    });

    void OnBrushChanged(CompositionBrush? brush)
    {
        if (brush is null)
        {
            if (above is not null) above.Brush = null;
            if (before is not null) before.Brush = null;
            return;
        }
        if (windowTarget is null)
        {
            var compositor = brush.Compositor;
            windowTarget = CreateTarget(compositor, window);
            var root = compositor.CreateContainerVisual();
            root.RelativeSizeAdjustment = Vector2.One;
            above = compositor.CreateSpriteVisual();
            before = compositor.CreateSpriteVisual();
            root.Children.InsertAtTop(above);
            root.Children.InsertAtTop(before);
            windowTarget.Root = root;
            Arrange();
        }
        above!.Brush = brush;
        before!.Brush = brush;
    }

    // Relative to the window where possible, so nothing lags behind while the user changes its size
    void Arrange()
    {
        if (above is null || before is null) return;
        var (x, y) = opening ?? default;
        above.RelativeSizeAdjustment = opening is null ? Vector2.One : Vector2.UnitX;
        above.Size = new(0, y);
        before.IsVisible = x > 0;
        before.Offset = new(0, y, 0);
        before.RelativeSizeAdjustment = Vector2.UnitY;
        before.Size = new(x, -y);
    }

    static unsafe DesktopWindowTarget CreateTarget(Windows.UI.Composition.Compositor compositor, nint window)
    {
        // ICompositorDesktopInterop
        Guid iid = new("29E691FA-4567-4DCA-B319-D0F207EB6807");
        Marshal.ThrowExceptionForHR(Marshal.QueryInterface(((IWinRTObject)compositor).NativeObject.ThisPtr, in iid, out var interop));
        try
        {
            nint result;
            // CreateDesktopWindowTarget is the first method after those of IUnknown
            var create = (delegate* unmanaged[Stdcall]<nint, nint, int, nint*, int>)(*(void***)interop)[3];
            Marshal.ThrowExceptionForHR(create(interop, window, /* below the content */ 0, &result));
            try { return DesktopWindowTarget.FromAbi(result); }
            finally { Marshal.Release(result); }
        }
        finally { Marshal.Release(interop); }
    }

    /// <summary>Takes the brush that a controller would otherwise give to a whole window.</summary>
    sealed partial class Target(Action<CompositionBrush?> onChanged) : ICompositionSupportsSystemBackdrop
    {
        CompositionBrush? brush;
        public CompositionBrush? SystemBackdrop
        {
            get => brush;
            set => onChanged(brush = value);
        }
    }
}
