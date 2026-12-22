using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using UnitedSets.Configurations;
using UnitedSets.Helpers;
#if !DEBUG
using System.Runtime.ExceptionServices;
#endif
namespace UnitedSets;

public partial class App : Application
{
    public App()
    {
        // Lets the taskbar match our windows to the shortcut with the same id, so pinning the running app
        // pins that shortcut. Has to be set before the first window.
        if (CLI.GetVal("app-id") is { } appId)
            _ = SetCurrentProcessExplicitAppUserModelID(appId);
        Directory.CreateDirectory(USConfig.AppDataPath);
        InitializeComponent();
        // Ensure initialized
        var app = UnitedSetsApp.Current;
#if DEBUG
        RequestAttachDebugger();
#else
        UnhandledException += OnUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedException;
        AppDomain.CurrentDomain.FirstChanceException += CurrentDomain_FirstChanceException;
#endif
    }

    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int SetCurrentProcessExplicitAppUserModelID(string appId);

    async static void RequestAttachDebugger()
    {
        await Task.Delay(2000);
        if (!Debugger.IsAttached && string.Equals(Environment.GetEnvironmentVariable("UNITEDSETS_ATTACH_DEBUGGER"), "1", StringComparison.Ordinal))
            Debugger.Launch();
    }
    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        //DebugRedir.Listen();
        //if (Constants.IsFirstRun)
        //    LaunchNewOOBE();
        //else
            //LaunchNewMain();
        LaunchNewMain();
        //LaunchNewSocialPreview();
    }


    void LaunchNewOOBE()
    {
        var oobeWindow = new OOBEWindow();
        oobeWindow.Activate();
    }

    public void LaunchNewMain()
    {
        if (UnitedSetsApp.Current.MainWindow is null)
        {
            var window = new MainWindow();
            window.Activate();
        } else
        {
            UnitedSetsApp.Current.MainWindow.Activate();
        }
    }

    void LaunchNewSocialPreview()
    {
        var window = new SocialPreviewWindow();
        window.Activate();
    }


#if !DEBUG
    private static void OnUnobservedException(object? sender, UnobservedTaskExceptionEventArgs e) => e.SetObserved();

    private static void OnUnhandledException(object? sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e)
    {
        WindowHoster.HostLog.Write("error", (e.Exception?.ToString() ?? e.Message).ReplaceLineEndings(" | "));
        e.Handled = true;
    }

    private void CurrentDomain_FirstChanceException(object? sender, FirstChanceExceptionEventArgs e)
    {
    }
#endif
}

public partial class DebugRedir : StringWriter
{
    static DebugRedir? instance = null;
    public static void Listen()
    {
        instance ??= new DebugRedir(Console.Out);
    }
    private readonly TextWriter OldWriter;

    private DebugRedir(TextWriter oldWriter)
    {
        OldWriter = oldWriter;
    }
    public override void Write(string? x)
    {
        OldWriter.Write(x);
        Debug.Write(x);
        base.Write(x);
    }
    public override void WriteLine(string? x)
    {
        OldWriter.Write(x);
        Debug.WriteLine(x);
        base.WriteLine(x);
    }
}
