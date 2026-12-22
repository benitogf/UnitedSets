using System.Runtime.InteropServices;

namespace UnitedSets.Terminals;

static partial class ProcessDirectory
{
    /// <returns>The current folder of a Windows program, or null if it can not be read.</returns>
    public static unsafe string? Find(uint processId)
    {
        const uint PROCESS_QUERY_INFORMATION = 0x0400, PROCESS_VM_READ = 0x0010;
        // Where 64 bit Windows keeps these fields
        const int parametersInPeb = 0x20, directoryInParameters = 0x38;
        if (!Environment.Is64BitProcess) return null;
        var process = OpenProcess(PROCESS_QUERY_INFORMATION | PROCESS_VM_READ, false, processId);
        if (process == 0) return null;
        try
        {
            BasicInformation basic;
            if (NtQueryInformationProcess(process, 0, &basic, sizeof(BasicInformation), out _) != 0) return null;
            nint parameters;
            NativeString directory;
            if (!ReadProcessMemory(process, basic.Peb + parametersInPeb, &parameters, sizeof(nint), out _) ||
                !ReadProcessMemory(process, parameters + directoryInParameters, &directory, sizeof(NativeString), out _) ||
                directory.Length == 0) return null;
            var text = new char[directory.Length / sizeof(char)];
            fixed (char* pointer = text)
                if (!ReadProcessMemory(process, directory.Buffer, pointer, directory.Length, out _)) return null;
            return new string(text);
        }
        finally { _ = CloseHandle(process); }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct BasicInformation
    {
        public nint ExitStatus, Peb, Affinity, Priority, Id, ParentId;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct NativeString
    {
        public ushort Length, MaximumLength;
        public nint Buffer;
    }

    [LibraryImport("kernel32.dll")]
    private static partial nint OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint id);
    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint handle);
    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool ReadProcessMemory(nint process, nint address, void* buffer, nint size, out nint read);
    [LibraryImport("ntdll.dll")]
    private static unsafe partial int NtQueryInformationProcess(nint process, int kind, void* information, int size, out int returned);
}
