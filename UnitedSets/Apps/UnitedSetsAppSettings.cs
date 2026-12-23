using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Composition;
using EnumsNET;
using System.ComponentModel.DataAnnotations;
using UnitedSets.Apps;
using UnitedSets.Configurations;
using UnitedSets.Settings;

namespace UnitedSets.Mvvm.Services;

public partial class UnitedSetsAppSettings
{
    private static USConfig Configuration => UnitedSetsApp.Current.Configuration.PersistantService.MainConfiguration;
    public UnitedSetsAppSettings()
    {
        AllSettings = (Setting[])[
            Autosave = new(
                () => Configuration.Autosave ?? true, x => Configuration.Autosave = x
            ) {
                Title = "Autosave Settings",
                Description = "Automatically saves the settings as you edit them. Turn this off if you only want the current session to have this setting.",
                Icon = SymbolEx.Save,
                UserInterfaceVisibility = Visibility.Visible
            },
            Layout = new(
                () => Configuration.UnitedSetsLayout, x => Configuration.UnitedSetsLayout = x,
                Enum.GetValues<UnitedSetsLayouts>()
            )
            {
                Title = "Layout",
                Section = SettingSection.Tabs,
                Description = "United Sets layout style",
                Icon = SymbolEx.Move,
                UserInterfaceVisibility = Visibility.Visible,
                OOBEUserInterfaceVisibility = Visibility.Visible,
                RequiresRestart = true
            },
            CloseTabBehavior = new(
                () => Configuration.CloseTabBehaviors, x => Configuration.CloseTabBehaviors = x,
                Enum.GetValues<CloseTabBehaviors>()
            )
            {
                Title = "Closing tab behavior",
                Section = SettingSection.Tabs,
                Description = "What should United Sets do when you close the tab?",
                Icon = SymbolEx.ChromeClose,
                UserInterfaceVisibility = Visibility.Visible,
                OOBEUserInterfaceVisibility = Visibility.Visible
            },
            UserMoveWindowBehavior = new(
                () => Configuration.UserMoveWindowBehavior, x => Configuration.UserMoveWindowBehavior = x,
                Enum.GetValues<UserMoveWindowBehaviors>()
            )
            {
                Title = "Moving added window behavior",
                Section = SettingSection.Apps,
                Description = "What should United Sets do when you move the added window?",
                Icon = SymbolEx.Move,
                UserInterfaceVisibility = Visibility.Visible,
                OOBEUserInterfaceVisibility = Visibility.Visible
            },
            //TransculentWindow = new(
            //    () => cfg.Design.UseTranslucentWindow ?? false, x => cfg.Design.UseTranslucentWindow = x
            //)
            //{
            //    Title = "Use Translucent Bordering/Background",
            //    Description = "Allow the opacity of our background/borders (not the pinned apps) to be translucent",
            //    Icon = SymbolEx.PPSOneLandscape,
            //    RequiresRestart = true
            //},
            HomePageInfo = new(
                () => Configuration.HomePageBackground ?? false, x => Configuration.HomePageBackground = x
            )
            {
                Title = "Home Page Information",
                Section = SettingSection.Appearance,
                Description = "Shows the hotkeys, tips, and other information instead of the animation when no tab is open",
                Icon = SymbolEx.Home,
                UserInterfaceVisibility = Visibility.Visible,
            },
            BypassMinimumSize = new(() => Configuration.BypassMinSize, x => Configuration.BypassMinSize = x) {
                Title = "Bypass Minimum Size",
                Description = $"Allows resizing the window down to {
                    Constants.BypassMinWidth}x{Constants.BypassMinHeight
                    } (Normal minimum size is {
                    Constants.MinWidth}x{Constants.MinHeight})",
                Icon = SymbolEx.ResizeMouseSmall,
                UserInterfaceVisibility = Visibility.Visible
            },
            KeepDesktopColors = new(
                () => Configuration.KeepDesktopColors ?? false, x => Configuration.KeepDesktopColors = x
            )
            {
                Title = "Keep desktop colors",
                Section = SettingSection.Apps,
                Description = "Undo brightness and gamma changes that games in tabs make to the whole screen. Can conflict with apps that adjust screen colors",
                Icon = SymbolEx.Color,
                UserInterfaceVisibility = Visibility.Visible
            },
            BackdropMode = new(
                () => Configuration.Design!.Backdrop, x => Configuration.Design!.Backdrop = x, Enums.GetValues<USBackdrop>()
            ) {
                Title = "Window Backdrop",
                Section = SettingSection.Appearance,
                Icon = SymbolEx.Color,
                UserInterfaceVisibility = Visibility.Visible
            },
            TerminalOpacity = new(
                () => Configuration.Design!.TerminalOpacity ?? Services.TerminalOpacity.Percent80, x => Configuration.Design!.TerminalOpacity = x,
                Enums.GetValues<TerminalOpacity>()
            )
            {
                Title = "Terminal opacity",
                Section = SettingSection.Terminals,
                Description = "How much the background of terminals covers. Text gets darker below 80%. A value from Windows Terminal goes first. Ctrl+Shift+mouse wheel changes only the current tab",
                Icon = SymbolEx.Color,
                UserInterfaceVisibility = Visibility.Visible
            },
            Theme = new(
                () => Configuration.Design!.Theme ?? ElementTheme.Default, x => Configuration.Design!.Theme = x,
                Enums.GetValues<ElementTheme>()
            )
            {
                Title = "Theme Override",
                Section = SettingSection.Appearance,
                Description = "Override the windows theme",
                Icon = SymbolEx.Light,
                RequiresRestart = true,
                UserInterfaceVisibility = Visibility.Visible
            },
            Background = new(
                () => PreservedHelpers.ConvertToColor(Configuration.Design!.PrimaryBackgroundNonTranslucent ?? ""),
                x => Configuration.Design!.PrimaryBackgroundNonTranslucent = PreservedHelpers.ColorToStr(x)
            )
            {
                Title = "Background Color",
                Section = SettingSection.Appearance,
                Description = "Background color to be applied after the selected backdrop",
                Icon = SymbolEx.MailFill,
                UserInterfaceVisibility = Visibility.Visible
            },
            BorderColor = new(
                () => PreservedHelpers.ConvertToColor(Configuration.Design!.BorderColor ?? ""),
                x => Configuration.Design!.BorderColor = PreservedHelpers.ColorToStr(x)
            )
            {
                Title = "Border Color",
                Section = SettingSection.Appearance,
                Icon = SymbolEx.DeviceMonitorNoPic,
                UserInterfaceVisibility = Visibility.Visible
            },
            BorderThickness = new(
                () => PreservedHelpers.RectToThick(Configuration.Design!.BorderThickness),
                x => Configuration.Design!.BorderThickness = PreservedHelpers.ThickToRect(x)
            )
            {
                Title = "Thickness",
                Section = SettingSection.Appearance,
                Description = "Sets the thickness (useful with border color)",
                Icon = SymbolEx.ChromeMaximize,
                UserInterfaceVisibility = Visibility.Visible
            },
            CornerRadius = new(
                () => PreservedHelpers.RectToCornerRadius(Configuration.Design!.BorderCorner),
                x => Configuration.Design!.BorderCorner = PreservedHelpers.RectToCornerRadius(x)
            )
            {
                Title = "Corner Radius",
                Section = SettingSection.Appearance,
                Description = "Sets the corner radius (useful with border color)",
                Icon = SymbolEx.Checkbox,
                UserInterfaceVisibility = Visibility.Visible
            },
            WindowTitlePrefix = new(
                () => Configuration.TitlePrefix ?? "", x => Configuration.TitlePrefix = x
            )
            {
                Title = "Window Title Prefix",
                Description = "Prefix that shows up before the normal UnitedSets title",
                Icon = SymbolEx.AlignLeft,
                PlaceholderText = "None - Normal Title Mode",
                UserInterfaceVisibility = Visibility.Visible
            },
            TaskbarIcon = new(
                () => Configuration.TaskbarIco ?? "", x => Configuration.TaskbarIco = x
            )
            {
                Title = "Taskbar Icon",
                Description = "Override the taskbar icon",
                Icon = SymbolEx.Picture
            },
            //BorderGraident1 = new(
            //    () => PreservedHelpers.ConvertToColor(Configuration.Design!.BorderGradiant1 ?? ""),
            //    x => Configuration.Design!.BorderGradiant1 = PreservedHelpers.ColorToStr(x)
            //)
            //{
            //    Title = "[Transparent Window] Border Gradient (1)",
            //    Description = "Sets the border gradient if the window is transparent",
            //    Icon = SymbolEx.DeviceMonitorNoPic
            //},
            //BorderGraident2 = new(
            //    () => PreservedHelpers.ConvertToColor(Configuration.Design!.BorderGradiant2 ?? ""),
            //    x => Configuration.Design!.BorderGradiant2 = PreservedHelpers.ColorToStr(x)
            //)
            //{
            //    Title = "[Transparent Window] Border Gradient (2)",
            //    Description = "Sets the border gradient if the window is transparent",
            //    Icon = SymbolEx.DeviceMonitorNoPic
            //},
            MainMargin = new(
                () => PreservedHelpers.RectToThick(Configuration.Design!.BorderThickness),
                x => Configuration.Design!.BorderThickness = PreservedHelpers.ThickToRect(x)
            )
            {
                Title = "Main Margin",
                Description = "Sets the main margin",
                Icon = SymbolEx.ChromeMaximize,
                UserInterfaceVisibility = Visibility.Collapsed
            },
            InitialWindowSize = new(
                () => Configuration.Design!.WindowSize,
                x => Configuration.Design!.WindowSize = x
            )
            {
                Title = "Initial Window Size",
                Description = "Sets the startup window size",
                Icon = SymbolEx.WindowsInsider,
                RequiresRestart = true,
                UserInterfaceVisibility = Visibility.Collapsed
            },
            WindowPosition = new(
                () => Configuration.Design!.WindowPosition,
                x => Configuration.Design!.WindowPosition = x
            )
            {
                Title = "Window Position",
                RequiresRestart = true,
                UserInterfaceVisibility = Visibility.Collapsed
            },
            StartMaximized = new(
                () => Configuration.Design!.WindowMaximized ?? false,
                x => Configuration.Design!.WindowMaximized = x
            )
            {
                Title = "Start Maximized",
                RequiresRestart = true,
                UserInterfaceVisibility = Visibility.Collapsed
            },
        ];
        foreach (var setting in AllSettings)
            setting.PropertyChanged += delegate
            {
                if (Autosave.Value)
                {
                    UnitedSetsApp.Current.Configuration.SaveCurSettingsAsDefault();
                }
            };
    }
    public IReadOnlyList<Setting> AllSettings { get; }

    public SelectSetting<CloseTabBehaviors> CloseTabBehavior { get; }
    public OnOffSetting Autosave { get; }
    public SelectSetting<UnitedSetsLayouts> Layout { get; }
    public SelectSetting<UserMoveWindowBehaviors> UserMoveWindowBehavior { get; }
    public OnOffSetting BypassMinimumSize { get; }
    public OnOffSetting HomePageInfo { get; }
    public OnOffSetting KeepDesktopColors { get; }
    //public OnOffSetting TransculentWindow { get; }
    public TextSetting WindowTitlePrefix { get; }
    public TempLinkSetting<string> TaskbarIcon { get; }
    public ColorPickerSetting BorderColor { get; }
    //public TempLinkSetting<Color> BorderGraident1 { get; }
    //public TempLinkSetting<Color> BorderGraident2 { get; }
    public ThicknessSetting BorderThickness { get; }
    public CornerRadiusSetting CornerRadius { get; }
    public TempLinkSetting<Thickness> MainMargin { get; }
    public TempLinkSetting<SizeInt?> InitialWindowSize { get; }
    public TempLinkSetting<PointInt?> WindowPosition { get; }
    public OnOffSetting StartMaximized { get; }
    public SelectSetting<ElementTheme> Theme { get; }

    public SelectSetting<USBackdrop> BackdropMode { get; }
    public SelectSetting<TerminalOpacity> TerminalOpacity { get; }
    public ColorPickerSetting Background { get; }

    SettingsWindow? s_window;
    [RelayCommand]
    public void LaunchSettings(MainWindow mainWindow)
    {
        try
        {
            if (s_window is not null)
            {
                s_window.Activate();
                return;
            }
        }
        catch (COMException)
        {
        }
        CreateWindow(mainWindow);
        s_window.Activate();
    }

    [MemberNotNull(nameof(s_window))]
    private void CreateWindow(MainWindow mainWindow)
    {
        s_window = new(this, mainWindow);
        s_window.Closed += (_, _) => s_window = new(this, mainWindow);
    }
}
public enum USBackdrop
{
    Mica,
    Acrylic,
    Tabbed,
    Transparent
}
public enum TerminalOpacity
{
    [Display(Name = "100%")]
    Percent100 = 100,
    [Display(Name = "95%")]
    Percent95 = 95,
    [Display(Name = "90%")]
    Percent90 = 90,
    [Display(Name = "85%")]
    Percent85 = 85,
    [Display(Name = "80%")]
    Percent80 = 80,
    [Display(Name = "70%")]
    Percent70 = 70,
    [Display(Name = "60%")]
    Percent60 = 60,
    [Display(Name = "50%")]
    Percent50 = 50
}
public enum CloseTabBehaviors
{
    [Display(Name = "Detach Window")]
    DetachWindow,
    [Display(Name = "Close Window")]
    CloseWindow
}
public enum UserMoveWindowBehaviors
{
    [Display(Name = "Detach Window")]
    DetachWindow,
    Ignore
}
public enum UnitedSetsLayouts
{
    [Display(Name = "Regular")]
    HorizontalTabs,
    [Display(Name = "Vertical tabs")]
    VerticalTabs,
    [Display(Name = "(Experimental) Vertical tabs (Full Height)")]
    VerticalTabsFull
}
static class BackdropHelper
{
    public static Microsoft.UI.Xaml.Media.SystemBackdrop GetSystemBackdrop(this USBackdrop backdrop)
        => backdrop switch
        {
            USBackdrop.Acrylic => new InfiniteSystemBackdrop<DesktopAcrylicController>(MakeTranslucent),
            USBackdrop.Mica => new InfiniteSystemBackdrop<MicaController>(),
            USBackdrop.Tabbed => new InfiniteSystemBackdrop<MicaController>(x => x.Kind = MicaKind.BaseAlt),
            USBackdrop.Transparent => new WinUIEx.TransparentTintBackdrop(),
            _ => throw new ArgumentOutOfRangeException(nameof(backdrop))
        };

    static void MakeTranslucent(DesktopAcrylicController controller)
    {
        controller.Kind = DesktopAcrylicKind.Thin;
        var isDark = UnitedSetsApp.Current.Settings.Theme.Value switch
        {
            ElementTheme.Dark => true,
            ElementTheme.Light => false,
            _ => Application.Current.RequestedTheme is ApplicationTheme.Dark
        };
        if (!isDark) return;
        // The tab row of Windows Terminal
        controller.TintColor = Color.FromArgb(255, 0x2E, 0x2E, 0x2E);
        controller.TintOpacity = 0.5f;
        controller.LuminosityOpacity = 0.75f;
    }
}


public class InfiniteSystemBackdrop<T> : Microsoft.UI.Xaml.Media.SystemBackdrop where T : ISystemBackdropControllerWithTargets, new()
{
    public InfiniteSystemBackdrop() { }
    public InfiniteSystemBackdrop(Action<T> act) { action = act; }
    Action<T>? action;
    public bool IsInfinite { get; set; } = true;
    T? controller;

    protected override void OnTargetConnected(ICompositionSupportsSystemBackdrop connectedTarget, XamlRoot xamlRoot)
    {
        // Call the base method to initialize the default configuration object.
        base.OnTargetConnected(connectedTarget, xamlRoot);

        // This example does not support sharing MicaSystemBackdrop instances.
        if (controller is not null)
        {
            throw new Exception("This controller cannot be shared");
        }

        controller = new T();
        action?.Invoke(controller);
        // Set configuration.
        SystemBackdropConfiguration defaultConfig = GetDefaultSystemBackdropConfiguration(connectedTarget, xamlRoot);

        controller.SetSystemBackdropConfiguration(GetConfig(defaultConfig));
        // Add target.
        controller.AddSystemBackdropTarget(connectedTarget);
    }
    SystemBackdropConfiguration GetConfig(SystemBackdropConfiguration a)
        => IsInfinite ? new()
        {
            IsInputActive = IsInfinite,
            IsHighContrast = a.IsHighContrast,
            HighContrastBackgroundColor = a.HighContrastBackgroundColor,
            Theme = a.Theme
        } : a;
    protected override void OnTargetDisconnected(ICompositionSupportsSystemBackdrop disconnectedTarget)
    {
        base.OnTargetDisconnected(disconnectedTarget);

        controller?.RemoveSystemBackdropTarget(disconnectedTarget);
        controller = default;
    }
    protected override void OnDefaultSystemBackdropConfigurationChanged(ICompositionSupportsSystemBackdrop target, XamlRoot xamlRoot)
    {
        if (target == null)
            return;
        try
        {
            SystemBackdropConfiguration defaultConfig = GetDefaultSystemBackdropConfiguration(target, xamlRoot);
            controller?.SetSystemBackdropConfiguration(GetConfig(defaultConfig));
        }
        catch { }
    }
}
