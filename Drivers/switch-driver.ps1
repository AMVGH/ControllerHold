# Switches Xbox One and Series controllers between the Xbox driver and Windows' own WinUSB driver.
#   switch-driver.ps1            use WinUSB, so only ControllerHold can read the controller
#   switch-driver.ps1 -Undo      go back to the Xbox driver, and stop ControllerHold changing it
#   switch-driver.ps1 -Check     show what would be done, without changing anything
# ControllerHold runs it with -Auto, which does not wait for a key.
param([switch]$Undo, [switch]$Check, [switch]$Auto)
$ErrorActionPreference = 'Stop'
$keep = "$PSScriptRoot\keep-xbox-driver"  # ControllerHold leaves the driver alone while this exists
$failed = $false

$source = @'
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;

public static class DriverSwitch
{
    const int ClassDriver = 1, ClassProperty = 8, EnumSingleInf = 0x00010000, AllowExcluded = 0x00000800;

    [StructLayout(LayoutKind.Sequential)]
    struct DevInfo { public int Size; public Guid Class; public uint Instance; public IntPtr Reserved; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct InstallParams
    {
        public int Size, Flags, FlagsEx;
        public IntPtr Parent, Handler, Context, Queue, ClassReserved;
        public int Reserved;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string DriverPath;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DriverInfo
    {
        public int Size, Type;
        public IntPtr Reserved;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Description;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Maker;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Provider;
        public long Date;
        public long Version;
    }

    [DllImport("setupapi.dll", SetLastError = true)]
    static extern IntPtr SetupDiCreateDeviceInfoList(IntPtr cls, IntPtr parent);
    [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool SetupDiOpenDeviceInfoW(IntPtr set, string id, IntPtr parent, int flags, ref DevInfo dev);
    [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool SetupDiGetDeviceInstallParamsW(IntPtr set, ref DevInfo dev, ref InstallParams p);
    [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool SetupDiSetDeviceInstallParamsW(IntPtr set, ref DevInfo dev, ref InstallParams p);
    [DllImport("setupapi.dll", SetLastError = true)]
    static extern bool SetupDiBuildDriverInfoList(IntPtr set, ref DevInfo dev, int type);
    [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool SetupDiEnumDriverInfoW(IntPtr set, ref DevInfo dev, int type, int index, ref DriverInfo info);
    [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool SetupDiSetSelectedDriverW(IntPtr set, ref DevInfo dev, ref DriverInfo info);
    [DllImport("setupapi.dll", SetLastError = true)]
    static extern IntPtr SetupDiCreateDeviceInfoList(ref Guid cls, IntPtr parent);
    [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool SetupDiSetDeviceRegistryPropertyW(IntPtr set, ref DevInfo dev, int property, string value, int bytes);
    [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool SetupDiGetDeviceInstallParamsW(IntPtr set, IntPtr dev, ref InstallParams p);
    [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool SetupDiSetDeviceInstallParamsW(IntPtr set, IntPtr dev, ref InstallParams p);
    [DllImport("setupapi.dll", SetLastError = true)]
    static extern bool SetupDiBuildDriverInfoList(IntPtr set, IntPtr dev, int type);
    [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool SetupDiEnumDriverInfoW(IntPtr set, IntPtr dev, int type, int index, ref DriverInfo info);
    [DllImport("setupapi.dll")]
    static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
    [DllImport("newdev.dll", SetLastError = true)]
    static extern bool DiInstallDevice(IntPtr parent, IntPtr set, ref DevInfo dev, ref DriverInfo info, int flags, out bool restart);

    static void Need(bool ok, string step)
    {
        if (!ok) throw new Win32Exception(Marshal.GetLastWin32Error(), step + ": " + new Win32Exception(Marshal.GetLastWin32Error()).Message);
    }

    static void Limit(ref InstallParams p, string inf)
    {
        p.Flags |= EnumSingleInf;
        p.FlagsEx |= AllowExcluded;
        p.DriverPath = inf;
    }

    static InstallParams NewParams() { return new InstallParams { Size = Marshal.SizeOf(typeof(InstallParams)) }; }
    static DriverInfo NewDriver() { return new DriverInfo { Size = Marshal.SizeOf(typeof(DriverInfo)) }; }

    /// Whether the inf file offers the model for a device category. Changes nothing.
    public static bool Offers(Guid category, string inf, string model)
    {
        IntPtr set = SetupDiCreateDeviceInfoList(ref category, IntPtr.Zero);
        Need(set != new IntPtr(-1), "Create list");
        try
        {
            var p = NewParams();
            Need(SetupDiGetDeviceInstallParamsW(set, IntPtr.Zero, ref p), "Read options");
            Limit(ref p, inf);
            Need(SetupDiSetDeviceInstallParamsW(set, IntPtr.Zero, ref p), "Set options");
            Need(SetupDiBuildDriverInfoList(set, IntPtr.Zero, ClassDriver), "Read driver file");
            var info = NewDriver();
            for (int i = 0; SetupDiEnumDriverInfoW(set, IntPtr.Zero, ClassDriver, i, ref info); i++)
                if (info.Description == model) return true;
            return false;
        }
        finally { SetupDiDestroyDeviceInfoList(set); }
    }

    static IntPtr Open(string device, out DevInfo dev)
    {
        IntPtr set = SetupDiCreateDeviceInfoList(IntPtr.Zero, IntPtr.Zero);
        Need(set != new IntPtr(-1), "Create list");
        dev = new DevInfo { Size = Marshal.SizeOf(typeof(DevInfo)) };
        Need(SetupDiOpenDeviceInfoW(set, device, IntPtr.Zero, 0, ref dev), "Open controller");
        return set;
    }

    /// Moves one device to a category, then gives it the model from the inf file.
    /// Windows only offers drivers from a device's own category. Returns whether to restart.
    public static bool Install(string device, Guid category, string inf, string model)
    {
        DevInfo dev;
        IntPtr set = Open(device, out dev);
        try
        {
            string value = category.ToString("B").ToUpperInvariant();
            Need(SetupDiSetDeviceRegistryPropertyW(set, ref dev, ClassProperty, value, (value.Length + 1) * 2), "Change category");
        }
        finally { SetupDiDestroyDeviceInfoList(set); }

        set = Open(device, out dev);
        try
        {
            var p = NewParams();
            Need(SetupDiGetDeviceInstallParamsW(set, ref dev, ref p), "Read options");
            Limit(ref p, inf);
            Need(SetupDiSetDeviceInstallParamsW(set, ref dev, ref p), "Set options");
            Need(SetupDiBuildDriverInfoList(set, ref dev, ClassDriver), "Read driver file");

            var info = NewDriver();
            for (int i = 0; SetupDiEnumDriverInfoW(set, ref dev, ClassDriver, i, ref info); i++)
            {
                if (info.Description != model) continue;
                bool restart;
                Need(SetupDiSetSelectedDriverW(set, ref dev, ref info), "Select driver");
                Need(DiInstallDevice(IntPtr.Zero, set, ref dev, ref info, 0, out restart), "Install driver");
                return restart;
            }

            throw new InvalidOperationException("'" + model + "' was not offered");
        }
        finally { SetupDiDestroyDeviceInfoList(set); }
    }
}
'@

$category = [guid]'88BAE032-5A81-49f0-BC3D-A4FF138216D6'  # Universal Serial Bus devices
$inf = "$env:windir\INF\winusb.inf"
$model = 'WinUsb Device'

# Forgetting the device makes Windows choose its usual driver again.
function Restore-Driver($id) {
    pnputil /remove-device $id
    pnputil /scan-devices
}

function Get-Controllers {
    Get-ChildItem 'HKLM:\SYSTEM\CurrentControlSet\Enum\USB' | Get-ChildItem -ErrorAction SilentlyContinue | ForEach-Object {
        if ($_.GetValue('CompatibleIDs') -contains 'USB\Class_FF&SubClass_47&Prot_D0') {
            $id = $_.Name -replace '^.*\\Enum\\', ''
            if (Get-PnpDevice -InstanceId $id -PresentOnly -ErrorAction SilentlyContinue) {
                [pscustomobject]@{ Id = $id; Driver = $_.GetValue('Service') }
            }
        }
    }
}

try {
    $admin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole('Administrators')
    if (-not $Check -and -not $admin) { throw 'Run this as administrator.' }

    if ($Undo -and -not $Check) { Set-Content $keep 'Delete this file to let ControllerHold change the driver again.' }
    elseif (-not $Check) { Remove-Item $keep -ErrorAction SilentlyContinue }

    $found = @(Get-Controllers)
    if (-not $found) { throw 'No Xbox One or Series controller is plugged in.' }
    Add-Type -TypeDefinition $source

    foreach ($c in $found) {
        "Controller $($c.Id), driver now: $($c.Driver)"
        if ($Undo) {
            if ($c.Driver -ne 'WinUSB') { '  Already on the Xbox driver.'; continue }
            if ($Check) { '  Would go back to the Xbox driver.'; continue }
            Restore-Driver $c.Id
        }
        else {
            if ($c.Driver -eq 'WinUSB') { '  Already on WinUSB.'; continue }
            if (-not [DriverSwitch]::Offers($category, $inf, $model)) { throw "Windows does not offer '$model'." }
            if ($Check) { '  WinUSB is available. Nothing was changed.'; continue }
            try { $restart = [DriverSwitch]::Install($c.Id, $category, $inf, $model) }
            catch {
                "  Failed: $($_.Exception.Message)"
                '  Putting the Xbox driver back.'
                Restore-Driver $c.Id
                $failed = $true
                continue
            }
            '  Switched to WinUSB.'
            if ($restart) { '  Windows wants a restart to finish.' }
        }
    }

    if (-not $Check) {
        Start-Sleep 2
        Get-Controllers | ForEach-Object { "Now: $($_.Id), driver: $($_.Driver)" }
        'Unplug the controller and plug it back in.'
    }
}
catch { "Failed: $($_.Exception.Message)"; $failed = $true }

if (-not $Check -and -not $Auto) { Read-Host 'Press Enter to close' | Out-Null }
exit [int]$failed
