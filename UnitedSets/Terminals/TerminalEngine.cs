using System.Runtime.InteropServices;

namespace UnitedSets.Terminals;

/// <summary>
/// The renderer and input handling of Windows Terminal. It is the unchanged, signed library from Microsoft's
/// release. See Terminal.targets for the version. The signatures belong to HwndTerminal.hpp of that version.
/// </summary>
static partial class TerminalEngine
{
    const string Library = "Microsoft.Terminal.Control.dll";
    public static string Folder { get; } = Path.Combine(AppContext.BaseDirectory, "Terminal");
    /// <summary>False on platforms that the build has no terminal for.</summary>
    public static bool IsAvailable { get; } = System.IO.File.Exists(Path.Combine(Folder, Library));

    static TerminalEngine()
    {
        NativeLibrary.SetDllImportResolver(typeof(TerminalEngine).Assembly, (name, _, _) =>
            name is Library or PseudoConsole.Library ? NativeLibrary.Load(Path.Combine(Folder, name)) : 0);
    }

    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct Theme
    {
        // Colors are 0x00BBGGRR
        public uint Background, Foreground, SelectionBackground, CursorStyle;
        public fixed uint Colors[16];
    }
    [StructLayout(LayoutKind.Sequential)]
    public struct CellSize
    {
        public int Columns, Rows;
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    public delegate void ScrollCallback(int viewTop, int viewHeight, int bufferSize);
    /// <param name="text">A string that the receiver has to free.</param>
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    public delegate void WriteCallback(nint text);

    [LibraryImport(Library)] public static partial int CreateTerminal(nint parent, out nint window, out nint terminal);
    [LibraryImport(Library)] public static partial void DestroyTerminal(nint terminal);
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf16)] public static partial void TerminalSendOutput(nint terminal, string text);
    [LibraryImport(Library)] public static partial void TerminalRegisterScrollCallback(nint terminal, nint callback);
    [LibraryImport(Library)] public static partial void TerminalRegisterWriteCallback(nint terminal, nint callback);
    [LibraryImport(Library)] public static partial int TerminalTriggerResize(nint terminal, int width, int height, out CellSize size);
    [LibraryImport(Library)] public static partial void TerminalUserScroll(nint terminal, int viewTop);
    [LibraryImport(Library)] public static partial nint TerminalGetSelection(nint terminal);
    [LibraryImport(Library)] [return: MarshalAs(UnmanagedType.U1)] public static partial bool TerminalIsSelectionActive(nint terminal);
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf16)] public static partial void TerminalSetTheme(nint terminal, Theme theme, string fontFamily, int fontSize, int dpi);
    [LibraryImport(Library)] public static partial void TerminalSendKeyEvent(nint terminal, ushort key, ushort scanCode, ushort flags, [MarshalAs(UnmanagedType.U1)] bool isDown);
    [LibraryImport(Library)] public static partial void TerminalSendCharEvent(nint terminal, ushort character, ushort scanCode, ushort flags);
    [LibraryImport(Library)] public static partial void TerminalSetFocused(nint terminal, [MarshalAs(UnmanagedType.U1)] bool focused);
}