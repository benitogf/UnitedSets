using System.Diagnostics;
using System.Runtime.InteropServices;

namespace UnitedSets.Helpers;

/// <summary>
/// Starts an app so that its first window opens behind ours, unless the app chooses the position itself.
/// It takes a few milliseconds until <see cref="LaunchedWindowFinder"/> can move it off screen.
/// </summary>
static unsafe partial class CoveredLauncher
{
    const int Margin = 8;

    /// <exception cref="Win32Exception">The app could not be started.</exception>
    public static Process Start(string executable, string arguments, string workingDirectory, WindowEx cover)
    {
        var bounds = cover.Bounds;
        var startup = new StartupInfo
        {
            Size = (uint)sizeof(StartupInfo),
            X = bounds.Left + Margin,
            Y = bounds.Top + Margin,
            Flags = STARTF_USEPOSITION
        };
        // CreateProcess may write to the command line, so it needs its own copy
        var commandLine = $"\"{executable}\" {arguments}\0".ToCharArray();
        ProcessInformation info;
        fixed (char* commandLinePointer = commandLine)
            if (!CreateProcess(executable, commandLinePointer, 0, 0, false, 0, 0, string.IsNullOrEmpty(workingDirectory) ? null : workingDirectory, ref startup, out info))
                throw new Win32Exception(Marshal.GetLastPInvokeError());
        try { return Process.GetProcessById((int)info.ProcessId); }
        finally
        {
            _ = CloseHandle(info.Thread);
            _ = CloseHandle(info.Process);
        }
    }

    const uint STARTF_USEPOSITION = 0x00000004;

    [StructLayout(LayoutKind.Sequential)]
    struct StartupInfo
    {
        public uint Size;
        public nint Reserved;
        public nint Desktop;
        public nint Title;
        public int X;
        public int Y;
        public int Width;
        public int Height;
        public int CharsWide;
        public int CharsHigh;
        public uint FillAttribute;
        public uint Flags;
        public ushort ShowWindow;
        public ushort Reserved2Size;
        public nint Reserved2;
        public nint StandardInput;
        public nint StandardOutput;
        public nint StandardError;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct ProcessInformation
    {
        public nint Process;
        public nint Thread;
        public uint ProcessId;
        public uint ThreadId;
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateProcessW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CreateProcess(
        string application, char* commandLine, nint processAttributes, nint threadAttributes,
        [MarshalAs(UnmanagedType.Bool)] bool inheritHandles, uint flags, nint environment, string? directory,
        ref StartupInfo startup, out ProcessInformation information
    );

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint handle);
}