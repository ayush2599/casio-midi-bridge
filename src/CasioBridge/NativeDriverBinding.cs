#nullable disable
using System;
using System.Runtime.InteropServices;
using System.ComponentModel;
using System.Text;
internal static class CasioDriverBinding
{
    [StructLayout(LayoutKind.Sequential)]
    public struct DeviceInfo
    {
        public uint cbSize; public Guid ClassGuid; public uint DevInst; public UIntPtr Reserved;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct InstallParams
    {
        public uint cbSize, Flags, FlagsEx; public IntPtr hwndParent, InstallMsgHandler, InstallMsgHandlerContext, FileQueue; public UIntPtr ClassInstallReserved; public uint Reserved;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string DriverPath;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct DriverInfo
    {
        public uint cbSize, DriverType; public UIntPtr Reserved;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Description;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string MfgName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string ProviderName;
        public System.Runtime.InteropServices.ComTypes.FILETIME DriverDate; public ulong DriverVersion;
    }
    [DllImport("setupapi.dll", SetLastError = true)] static extern IntPtr SetupDiCreateDeviceInfoList(IntPtr cls, IntPtr parent);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool SetupDiOpenDeviceInfoW(IntPtr set, string id, IntPtr parent, uint flags, ref DeviceInfo info);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool SetupDiGetDeviceInstallParamsW(IntPtr set, ref DeviceInfo info, ref InstallParams p);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool SetupDiSetDeviceInstallParamsW(IntPtr set, ref DeviceInfo info, ref InstallParams p);
    [DllImport("setupapi.dll", SetLastError = true)] static extern bool SetupDiBuildDriverInfoList(IntPtr set, ref DeviceInfo info, uint type);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool SetupDiEnumDriverInfoW(IntPtr set, ref DeviceInfo info, uint type, uint index, ref DriverInfo driver);
    [DllImport("setupapi.dll", EntryPoint = "SetupDiGetDeviceInstallParamsW", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool GetGlobalParams(IntPtr set, IntPtr info, ref InstallParams p);
    [DllImport("setupapi.dll", EntryPoint = "SetupDiSetDeviceInstallParamsW", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool SetGlobalParams(IntPtr set, IntPtr info, ref InstallParams p);
    [DllImport("setupapi.dll", EntryPoint = "SetupDiBuildDriverInfoList", SetLastError = true)] static extern bool BuildGlobalList(IntPtr set, IntPtr info, uint type);
    [DllImport("setupapi.dll", EntryPoint = "SetupDiEnumDriverInfoW", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool EnumGlobalDriver(IntPtr set, IntPtr info, uint type, uint index, ref DriverInfo driver);
    [DllImport("newdev.dll", SetLastError = true)] static extern bool DiInstallDevice(IntPtr parent, IntPtr set, ref DeviceInfo info, ref DriverInfo driver, uint flags, out bool reboot);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool SetupDiSetSelectedDriverW(IntPtr set, ref DeviceInfo info, ref DriverInfo driver);
    [DllImport("setupapi.dll", SetLastError = true)] static extern bool SetupDiCallClassInstaller(uint function, IntPtr set, ref DeviceInfo info);
    [DllImport("setupapi.dll", SetLastError = true)] static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
    static void Check(bool ok, string operation)
    {
        if (!ok)
        {
            int e = Marshal.GetLastWin32Error();
            throw new Win32Exception(e, operation + " (0x" + e.ToString("X8") + "): " + new Win32Exception(e).Message);
        }
    }
    public static void Run(string id, string inf, bool install)
    {
        RunNamed(id, inf, install, "WinUsb Device", "Microsoft");
    }
    public static void RunNamed(string id, string inf, bool install, string expectedDescription, string expectedProvider)
    {
        IntPtr set = SetupDiCreateDeviceInfoList(IntPtr.Zero, IntPtr.Zero);
        if (set == new IntPtr(-1))
            throw new Win32Exception();
        try
        {
            DeviceInfo info = new DeviceInfo();
            info.cbSize = (uint)Marshal.SizeOf(typeof(DeviceInfo));
            InstallParams p = new InstallParams();
            p.cbSize = (uint)Marshal.SizeOf(typeof(InstallParams));
            Check(GetGlobalParams(set, IntPtr.Zero, ref p), "Read install parameters");
            p.Flags |= 0x10000 | 0x800000;
            p.FlagsEx |= 0x800;
            p.DriverPath = inf;
            Check(SetGlobalParams(set, IntPtr.Zero, ref p), "Set driver list source");
            Check(BuildGlobalList(set, IntPtr.Zero, 1), "Build signed driver list");
            Check(SetupDiOpenDeviceInfoW(set, id, IntPtr.Zero, 2, ref info), "Open Casio and inherit signed driver list");
            bool found = false;
            for (uint i = 0; ; i++)
            {
                DriverInfo d = new DriverInfo();
                d.cbSize = (uint)Marshal.SizeOf(typeof(DriverInfo));
                if (!SetupDiEnumDriverInfoW(set, ref info, 1, i, ref d))
                {
                    int error = Marshal.GetLastWin32Error();
                    if (error == 259)
                        break;
                    throw new Win32Exception(error);
                }
                Console.WriteLine("Candidate: " + d.Description + " | " + d.ProviderName + " | " + d.MfgName);
                if (install && d.Description == expectedDescription && d.ProviderName == expectedProvider)
                {
                    Check(SetupDiSetSelectedDriverW(set, ref info, ref d), "Select signed Microsoft WinUSB");
                    InstallParams deviceParams = new InstallParams();
                    deviceParams.cbSize = (uint)Marshal.SizeOf(typeof(InstallParams));
                    Check(SetupDiGetDeviceInstallParamsW(set, ref info, ref deviceParams), "Read device parameters");
                    deviceParams.Flags |= 0x800000;
                    Check(SetupDiSetDeviceInstallParamsW(set, ref info, ref deviceParams), "Set quiet installation");
                    Check(SetupDiCallClassInstaller(2, set, ref info), "Install Microsoft WinUSB for Casio");
                    Check(SetupDiGetDeviceInstallParamsW(set, ref info, ref deviceParams), "Read installation result");
                    Console.WriteLine("Selected driver installed. Restart required: " + ((deviceParams.Flags & 0x180) != 0));
                    found = true;
                    break;
                }
            }
            if (install && !found)
                throw new Exception("The expected driver was not found. No substitute was selected.");
        }
        finally { SetupDiDestroyDeviceInfoList(set); }
    }
}
