using Microsoft.UI.Xaml.Media.Imaging;
using System.Drawing;
using WindowHoster;

namespace UnitedSets.Tabs;

partial class TabBase
{   
    protected abstract Bitmap? BitmapIcon { get; }
    public abstract BitmapImage? Icon { get; }
    public abstract string DefaultTitle { get; }

    public abstract IEnumerable<WindowEx> Windows { get; }
    public virtual IEnumerable<RegisteredWindow> HostedWindows => [];
    /// <summary>Shown over the tab while its app is starting.</summary>
    public virtual LoadingView? LoadingView => null;
    /// <summary>Ends an app that is still starting. There is nothing to lose yet, so it is not asked to close.</summary>
    public virtual Task CancelStartAsync() => TryCloseAsync();
    //public abstract bool Selected { get; set; }
    public abstract bool IsDisposed { get; }
    
    public abstract void DetachAndDispose(bool JumpToCursor = false);
    public abstract Task DetachAndDisposeAsync(bool JumpToCursor = false);
    ///// <summary>
    ///// Release the ownership of the window without detaching or disposing it.
    ///// </summary>
    //public abstract void ReleaseOwnership(Window window);
    public abstract Task TryCloseAsync();
    
    [Event(typeof(PointerEventHandler), Name = "TabClickEv")]
    public abstract void Focus();

    public virtual void UpdateStatusLoop() { }

    [Event(typeof(DoubleTappedEventHandler), Name = "TabDoubleTapped", Visibility = GeneratorVisibility.Public)]
    protected virtual void OnDoubleClick([CastFrom(typeof(object))] UIElement sender, DoubleTappedRoutedEventArgs args) { }
    [Event(typeof(RightTappedEventHandler), Name = "TabRightTapped", Visibility = GeneratorVisibility.Public)]
    protected virtual void OnRightClick([CastFrom(typeof(object))] UIElement sender, RightTappedRoutedEventArgs args) { }
}
