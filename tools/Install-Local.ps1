<#
.SYNOPSIS
Builds United Sets and installs it so it starts as administrator without a prompt.

.DESCRIPTION
Windows does not let a normal app move the window of an app running as administrator, so United Sets
needs the same rights to host one. This copies the build to Program Files and creates a scheduled task
that starts it elevated. The copy matters: the task must not run a file that normal programs can replace.

Run it again to update. Windows asks for permission once per run.

.EXAMPLE
powershell -ExecutionPolicy Bypass -File tools\Install-Local.ps1
#>
param(
    [switch]$SkipBuild,
    # Set by the script itself when it restarts as administrator
    [string]$InstallFrom,
    [string]$User
)
$ErrorActionPreference = 'Stop'
$taskName = 'United Sets (Local)'
$appId = 'UnitedSets.Local'
$target = Join-Path $env:ProgramFiles 'UnitedSets Local'
$exe = Join-Path $target 'UnitedSets.exe'

if ($InstallFrom) {
    try {
        robocopy $InstallFrom $target /MIR /R:2 /W:1 /NFL /NDL /NJH /NJS /NP | Out-Null
        if ($LASTEXITCODE -ge 8) { throw "Copying to $target failed (robocopy $LASTEXITCODE)." }

        $action = New-ScheduledTaskAction -Execute $exe -Argument "--app-id $appId" -WorkingDirectory $target
        $principal = New-ScheduledTaskPrincipal -UserId $User -LogonType Interactive -RunLevel Highest
        # Tasks default to below normal priority, which the games started from United Sets would inherit,
        # and to being stopped after 3 days.
        $settings = New-ScheduledTaskSettingsSet -Priority 4 -ExecutionTimeLimit ([TimeSpan]::Zero) `
            -MultipleInstances Parallel -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -DontStopOnIdleEnd
        Register-ScheduledTask -TaskName $taskName -Action $action -Principal $principal -Settings $settings -Force | Out-Null
        exit 0
    }
    catch {
        Write-Host $_ -ForegroundColor Red
        Read-Host 'Press Enter to close'
        exit 1
    }
}

$repo = Split-Path $PSScriptRoot
$output = Join-Path $repo 'UnitedSets\bin\x64\DebugUnpackaged\net10.0-windows10.0.26100.0'

if (-not $SkipBuild) {
    dotnet build (Join-Path $repo 'UnitedSets\UnitedSets.csproj') -c DebugUnpackaged -p:Platform=x64 -v quiet -nologo -clp:ErrorsOnly
    if ($LASTEXITCODE -ne 0) { throw 'The build failed. If United Sets is running from the build folder, close it first.' }
}
if (Test-Path $exe) {
    try { [IO.File]::Open($exe, 'Open', 'Read', 'None').Close() }
    catch [IO.IOException] { throw 'United Sets is running. Close it and run this again.' }
}

$currentUser = [Security.Principal.WindowsIdentity]::GetCurrent().Name
$install = Start-Process powershell -Verb RunAs -Wait -PassThru -ArgumentList @(
    '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$PSCommandPath`"",
    '-InstallFrom', "`"$output`"", '-User', "`"$currentUser`""
)
if ($install.ExitCode -ne 0) { throw 'The install did not finish.' }

$shell = New-Object -ComObject WScript.Shell
$shortcutPath = Join-Path ([Environment]::GetFolderPath('Programs')) "$taskName.lnk"
$shortcut = $shell.CreateShortcut($shortcutPath)
$shortcut.TargetPath = Join-Path $env:SystemRoot 'System32\schtasks.exe'
$shortcut.Arguments = "/run /tn `"$taskName`""
$shortcut.WorkingDirectory = $target
$shortcut.IconLocation = "$exe,0"
$shortcut.WindowStyle = 7
$shortcut.Description = 'United Sets local build, running as administrator'
$shortcut.Save()

# The app sets the same id on its windows, so the taskbar treats them and this shortcut as one app.
# Without it, pinning the running app pins the exe, which then starts without administrator rights.
Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class ShortcutAppId
{
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    struct PropertyKey { public Guid Format; public uint Id; }
    [StructLayout(LayoutKind.Sequential)]
    struct PropVariant { public ushort Type; public ushort R1, R2, R3; public IntPtr Value; public IntPtr Extra; }
    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore
    {
        void GetCount(out uint count);
        void GetAt(uint index, out PropertyKey key);
        void GetValue(ref PropertyKey key, out PropVariant value);
        void SetValue(ref PropertyKey key, ref PropVariant value);
        void Commit();
    }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    static extern void SHGetPropertyStoreFromParsingName(string path, IntPtr bindContext, int flags, ref Guid iid, out IPropertyStore store);
    public static void Set(string path, string appId)
    {
        const int readWrite = 2;
        const ushort unicodeString = 31;
        Guid iid = typeof(IPropertyStore).GUID;
        IPropertyStore store;
        SHGetPropertyStoreFromParsingName(path, IntPtr.Zero, readWrite, ref iid, out store);
        PropertyKey key = new PropertyKey { Format = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), Id = 5 };
        PropVariant value = new PropVariant { Type = unicodeString, Value = Marshal.StringToCoTaskMemUni(appId) };
        try { store.SetValue(ref key, ref value); store.Commit(); }
        finally { Marshal.FreeCoTaskMem(value.Value); Marshal.ReleaseComObject(store); }
    }
}
"@
[ShortcutAppId]::Set($shortcutPath, $appId)
Write-Host "Installed. Start it with '$taskName' in the Start menu."
