using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;
using WindowHoster;

namespace UnitedSets.Terminals;

/// <summary>
/// Runs a console program, for example a shell or wsl.exe, and passes its input and output on as text.
/// </summary>
sealed partial class PseudoConsole : IDisposable
{
    /// <summary>The same console that Windows Terminal uses. It is newer than the one in Windows. See Terminal.targets.</summary>
    public const string Library = "conpty.dll";

    /// <summary>Raised on a background thread.</summary>
    public event Action<string>? Output;
    /// <summary>Raised on a background thread when the program has ended and all of its output was passed on.</summary>
    public event Action<uint>? Exited;

    readonly SafeFileHandle input, output;
    readonly BlockingCollection<string> pendingInput = [];
    readonly Lock sync = new();
    nint console;
    readonly nint process;
    public uint ProcessId { get; }
    bool disposed;

    /// <param name="asAdministrator">Otherwise the program gets normal rights, even when United Sets has more.</param>
    /// <exception cref="Win32Exception">The program could not be started.</exception>
    public PseudoConsole(string commandLine, string? workingDirectory, IReadOnlyDictionary<string, string> environment, int columns, int rows, bool asAdministrator)
    {
        ThrowIfFalse(CreatePipe(out var inputRead, out input, 0, 0));
        using var _1 = inputRead;
        ThrowIfFalse(CreatePipe(out output, out var outputWrite, 0, 0));
        using var _2 = outputWrite;
        var token = asAdministrator || !Environment.IsPrivilegedProcess ? 0 : CreateNormalUserToken();
        try
        {
            var size = PackSize(columns, rows);
            var result = token == 0
                ? ConptyCreatePseudoConsole(size, inputRead, outputWrite, 0, out console)
                : ConptyCreatePseudoConsoleAsUser(token, size, inputRead, outputWrite, 0, out console);
            if (result < 0) throw new Win32Exception(result);
            (process, ProcessId) = Start(commandLine, workingDirectory, environment, token);
        }
        catch
        {
            if (console != 0) ConptyClosePseudoConsole(console);
            throw;
        }
        finally
        {
            if (token != 0) _ = CloseHandle(token);
        }
        // The console now ends together with the last program in it, which also ends the output
        _ = ConptyReleasePseudoConsole(console);
        HostLog.Write("terminal", $"started pid={ProcessId} administrator={asAdministrator} rights={(token == 0 ? "same as United Sets" : "normal")}");
    }

    /// <summary>Call after adding the event handlers.</summary>
    public void Start()
    {
        new Thread(ReadOutput) { IsBackground = true, Name = "Terminal Output" }.Start();
        new Thread(WriteInput) { IsBackground = true, Name = "Terminal Input" }.Start();
    }

    // Never waits, because the terminal can ask for this while it is handling output
    public void Write(string text)
    {
        if (!pendingInput.IsAddingCompleted)
            try { pendingInput.Add(text); }
            catch (InvalidOperationException) { }
    }

    public void Resize(int columns, int rows)
    {
        lock (sync)
            if (console != 0)
                _ = ConptyResizePseudoConsole(console, PackSize(columns, rows));
    }

    void ReadOutput()
    {
        var decoder = Encoding.UTF8.GetDecoder();
        var bytes = new byte[32 * 1024];
        var characters = new char[bytes.Length + 1];
        try
        {
            using var stream = new FileStream(output, FileAccess.Read, 0);
            for (int read; (read = stream.Read(bytes)) > 0;)
            {
                var count = decoder.GetChars(bytes, 0, read, characters, 0);
                if (count > 0)
                    Output?.Invoke(new(characters, 0, count));
            }
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException) { }
        _ = WaitForSingleObject(process, 2000);
        _ = GetExitCodeProcess(process, out var exitCode);
        _ = CloseHandle(process);
        HostLog.Write("terminal", $"ended pid={ProcessId} code={exitCode}");
        Exited?.Invoke(exitCode);
    }

    void WriteInput()
    {
        try
        {
            using var stream = new FileStream(input, FileAccess.Write, 0);
            foreach (var text in pendingInput.GetConsumingEnumerable())
                stream.Write(Encoding.UTF8.GetBytes(text));
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException) { }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        pendingInput.CompleteAdding();
        // Waits for the programs in it, which are told that their window was closed
        new Thread(() =>
        {
            nint closing;
            lock (sync) (closing, console) = (console, 0);
            if (closing != 0) ConptyClosePseudoConsole(closing);
        }) { IsBackground = false, Name = "Terminal Close" }.Start();
    }

    unsafe (nint Process, uint Id) Start(string commandLine, string? workingDirectory, IReadOnlyDictionary<string, string> environment, nint token)
    {
        nuint size = 0;
        _ = InitializeProcThreadAttributeList(null, 1, 0, ref size);
        var attributes = stackalloc byte[(int)size];
        ThrowIfFalse(InitializeProcThreadAttributeList(attributes, 1, 0, ref size));
        try
        {
            const nuint PROC_THREAD_ATTRIBUTE_PSEUDOCONSOLE = 0x00020016;
            ThrowIfFalse(UpdateProcThreadAttribute(attributes, 0, PROC_THREAD_ATTRIBUTE_PSEUDOCONSOLE, console, (nuint)sizeof(nint), 0, 0));
            const uint EXTENDED_STARTUPINFO_PRESENT = 0x00080000, CREATE_UNICODE_ENVIRONMENT = 0x00000400;
            const uint flags = EXTENDED_STARTUPINFO_PRESENT | CREATE_UNICODE_ENVIRONMENT;
            // Without this flag, the program would use the handles of United Sets if it has any
            const uint STARTF_USESTDHANDLES = 0x00000100;
            var startup = new StartupInfo { Size = (uint)sizeof(StartupInfo), Flags = STARTF_USESTDHANDLES, Attributes = attributes };
            // CreateProcess may write to the command line, so it needs its own copy
            var command = $"{commandLine}\0".ToCharArray();
            var block = CreateEnvironmentBlock(environment);
            ProcessInformation info;
            fixed (char* commandPointer = command, blockPointer = block)
                ThrowIfFalse(token == 0
                    ? CreateProcess(null, commandPointer, 0, 0, false, flags, blockPointer, workingDirectory, ref startup, out info)
                    : CreateProcessAsUser(token, null, commandPointer, 0, 0, false, flags, blockPointer, workingDirectory, ref startup, out info));
            _ = CloseHandle(info.Thread);
            return (info.Process, info.ProcessId);
        }
        finally { DeleteProcThreadAttributeList(attributes); }
    }

    static char[] CreateEnvironmentBlock(IReadOnlyDictionary<string, string> additions)
    {
        SortedDictionary<string, string> variables = new(StringComparer.OrdinalIgnoreCase);
        foreach (System.Collections.DictionaryEntry variable in Environment.GetEnvironmentVariables())
            variables[(string)variable.Key] = (string?)variable.Value ?? "";
        foreach (var (name, value) in additions)
            variables[name] = value;
        return $"{string.Concat(variables.Select(x => $"{x.Key}={x.Value}\0"))}\0".ToCharArray();
    }

    // Like "runas /trustlevel": the same user, without being an administrator
    static unsafe nint CreateNormalUserToken()
    {
        const uint SAFER_SCOPEID_USER = 2, SAFER_LEVELID_NORMALUSER = 0x20000, SAFER_LEVEL_OPEN = 1;
        ThrowIfFalse(SaferCreateLevel(SAFER_SCOPEID_USER, SAFER_LEVELID_NORMALUSER, SAFER_LEVEL_OPEN, out var level, 0));
        nint token;
        try { ThrowIfFalse(SaferComputeTokenFromLevel(level, 0, out token, 0, 0)); }
        finally { _ = SaferCloseLevel(level); }

        // The level only removes the group. This also stops it from changing files and windows of administrators.
        const int TokenIntegrityLevel = 25;
        const uint SE_GROUP_INTEGRITY = 0x20;
        ThrowIfFalse(ConvertStringSidToSid("S-1-16-8192", out var mediumIntegrity));
        try
        {
            var label = new SidAndAttributes { Sid = mediumIntegrity, Attributes = SE_GROUP_INTEGRITY };
            if (!SetTokenInformation(token, TokenIntegrityLevel, ref label, (uint)sizeof(SidAndAttributes)))
            {
                var error = Marshal.GetLastPInvokeError();
                _ = CloseHandle(token);
                throw new Win32Exception(error);
            }
        }
        finally { _ = LocalFree(mediumIntegrity); }
        return token;
    }

    static uint PackSize(int columns, int rows) => (uint)(ushort)Math.Clamp(columns, 1, short.MaxValue) | (uint)Math.Clamp(rows, 1, short.MaxValue) << 16;
    static void ThrowIfFalse(bool succeeded)
    {
        if (!succeeded) throw new Win32Exception(Marshal.GetLastPInvokeError());
    }

    [StructLayout(LayoutKind.Sequential)]
    struct SidAndAttributes
    {
        public nint Sid;
        public uint Attributes;
    }

    [StructLayout(LayoutKind.Sequential)]
    unsafe struct StartupInfo
    {
        public uint Size;
        public nint Reserved, Desktop, Title;
        public int X, Y, Width, Height, CharsWide, CharsHigh;
        public uint FillAttribute, Flags;
        public ushort ShowWindow, Reserved2Size;
        public nint Reserved2, StandardInput, StandardOutput, StandardError;
        public byte* Attributes;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct ProcessInformation
    {
        public nint Process, Thread;
        public uint ProcessId, ThreadId;
    }

    [LibraryImport(Library)]
    private static partial int ConptyCreatePseudoConsole(uint size, SafeFileHandle input, SafeFileHandle output, uint flags, out nint console);
    [LibraryImport(Library)]
    private static partial int ConptyCreatePseudoConsoleAsUser(nint token, uint size, SafeFileHandle input, SafeFileHandle output, uint flags, out nint console);
    [LibraryImport(Library)]
    private static partial int ConptyResizePseudoConsole(nint console, uint size);
    [LibraryImport(Library)]
    private static partial int ConptyReleasePseudoConsole(nint console);
    [LibraryImport(Library)]
    private static partial void ConptyClosePseudoConsole(nint console);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CreatePipe(out SafeFileHandle read, out SafeFileHandle write, nint attributes, uint size);
    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool InitializeProcThreadAttributeList(byte* list, int count, uint flags, ref nuint size);
    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool UpdateProcThreadAttribute(byte* list, uint flags, nuint attribute, nint value, nuint size, nint previous, nint returnSize);
    [LibraryImport("kernel32.dll")]
    private static unsafe partial void DeleteProcThreadAttributeList(byte* list);
    [LibraryImport("kernel32.dll", EntryPoint = "CreateProcessW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool CreateProcess(
        string? application, char* commandLine, nint processAttributes, nint threadAttributes, [MarshalAs(UnmanagedType.Bool)] bool inheritHandles,
        uint flags, char* environment, string? directory, ref StartupInfo startup, out ProcessInformation information);
    [LibraryImport("advapi32.dll", EntryPoint = "CreateProcessAsUserW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool CreateProcessAsUser(
        nint token, string? application, char* commandLine, nint processAttributes, nint threadAttributes, [MarshalAs(UnmanagedType.Bool)] bool inheritHandles,
        uint flags, char* environment, string? directory, ref StartupInfo startup, out ProcessInformation information);
    [LibraryImport("kernel32.dll")]
    private static partial uint WaitForSingleObject(nint handle, uint milliseconds);
    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetExitCodeProcess(nint process, out uint code);
    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint handle);
    [LibraryImport("kernel32.dll")]
    private static partial nint LocalFree(nint memory);
    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SaferCreateLevel(uint scope, uint level, uint flags, out nint handle, nint reserved);
    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SaferComputeTokenFromLevel(nint level, nint inputToken, out nint token, uint flags, nint reserved);
    [LibraryImport("advapi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SaferCloseLevel(nint level);
    [LibraryImport("advapi32.dll", EntryPoint = "ConvertStringSidToSidW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ConvertStringSidToSid(string text, out nint sid);
    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetTokenInformation(nint token, int kind, ref SidAndAttributes information, uint size);
}