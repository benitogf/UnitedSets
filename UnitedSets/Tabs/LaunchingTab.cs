using System.Drawing;
using System.Threading;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Media.Imaging;
using UnitedSets.Apps;
using UnitedSets.Configurations;
using UnitedSets.Helpers;

namespace UnitedSets.Tabs;

/// <summary>
/// Takes the place of an app that was started from United Sets until its window is found.
/// </summary>
public partial class LaunchingTab : TabBase
{
    readonly string name;
    readonly CancellationTokenSource cancellation = new();
    bool isDisposed;

    /// <summary>Cancelled when the user closes the tab.</summary>
    public CancellationToken Cancelled => cancellation.Token;
    /// <summary>Whether the app should be ended too, instead of only being let go.</summary>
    public bool ShouldEndApp { get; private set; }

    public override LoadingView? LoadingView { get; }
    protected override Bitmap? BitmapIcon => null;
    BitmapImage? icon;
    public override BitmapImage? Icon => icon;

    public LaunchingTab(LaunchProfile profile) : base(Constants.IsAltTabVisible)
    {
        name = profile.Name;
        LoadingView = new(name);
        executable = profile.Executable;
        LoadIcon();
    }
    static readonly Dictionary<string, BitmapImage> knownIcons = new(StringComparer.OrdinalIgnoreCase);
    readonly string executable;
    /// <summary>
    /// The icon of the window can differ from the one of the program. Using it from the start avoids a change later.
    /// </summary>
    public void RememberIcon(BitmapImage windowIcon) => knownIcons[executable] = windowIcon;

    async void LoadIcon()
    {
        if (knownIcons.TryGetValue(executable, out icon)) return;
        try
        {
            using var bitmap = await Task.Run(() =>
            {
                using var exeIcon = System.Drawing.Icon.ExtractAssociatedIcon(executable);
                return exeIcon?.ToBitmap();
            });
            if (bitmap is null) return;
            icon = await bitmap.ToXAMLBitmapImageAsync();
            OnIconChanged();
        }
        catch (Exception e) when (e is System.IO.IOException or ArgumentException or COMException)
        {
            // Only decoration. The app shows its own icon later.
        }
    }
    public override string DefaultTitle => name;
    public override IEnumerable<WindowEx> Windows => Enumerable.Repeat(default(WindowEx), 0);
    public override bool IsDisposed => isDisposed;

    public override void Focus() => DoShowTab();

    public override Task TryCloseAsync()
    {
        ShouldEndApp = true;
        Cancel();
        return Task.CompletedTask;
    }
    public override void DetachAndDispose(bool JumpToCursor = false) => Cancel();
    public override Task DetachAndDisposeAsync(bool JumpToCursor = false)
    {
        Cancel();
        return Task.CompletedTask;
    }
    void Cancel()
    {
        cancellation.Cancel();
        Remove();
    }
    public void Remove()
    {
        isDisposed = true;
        // Low priority, because the tab bar has to notice first that another tab was selected.
        // Otherwise it sees its selected tab disappear and selects one on its own.
        UnitedSetsApp.Current.DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            var app = UnitedSetsApp.Current;
            var selected = app.SelectedTab;
            app.Tabs.Remove(this);
            if (selected != this)
                app.SelectedTab = selected;
        });
    }
}