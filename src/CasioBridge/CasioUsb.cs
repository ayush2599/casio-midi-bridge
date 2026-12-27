using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace CasioMidiBridge;

internal sealed class CasioUsb : IDisposable
{
    public static readonly Guid InterfaceGuid = new("850FBD14-048A-467D-AE61-26EA415D1485");
    private SafeFileHandle? file;
    private IntPtr usb;
    private byte inputPipe;
    public int PacketSize
    {
        get; private set;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct InterfaceInfo
    {
        public uint Size; public Guid Guid; public uint Flags; public UIntPtr Reserved;
    }
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct UsbInterface
    {
        public byte Length, Type, Number, Alternate, Endpoints, Class, Subclass, Protocol, Index;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct PipeInfo
    {
        public uint Type; public byte Id; public ushort MaximumPacketSize; public byte Interval;
    }
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern IntPtr SetupDiGetClassDevsW(ref Guid guid, string? enumerator, IntPtr parent, uint flags);
    [DllImport("setupapi.dll", SetLastError = true)] private static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr device, ref Guid guid, uint index, ref InterfaceInfo info);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool SetupDiGetDeviceInterfaceDetailW(IntPtr set, ref InterfaceInfo info, IntPtr detail, uint size, out uint needed, IntPtr device);
    [DllImport("setupapi.dll")] private static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern SafeFileHandle CreateFileW(string path, uint access, uint sharing, IntPtr security, uint creation, uint flags, IntPtr template);
    [DllImport("winusb.dll", SetLastError = true)] private static extern bool WinUsb_Initialize(SafeFileHandle file, out IntPtr handle);
    [DllImport("winusb.dll", SetLastError = true)] private static extern bool WinUsb_QueryInterfaceSettings(IntPtr handle, byte alternate, out UsbInterface descriptor);
    [DllImport("winusb.dll", SetLastError = true)] private static extern bool WinUsb_QueryPipe(IntPtr handle, byte alternate, byte index, out PipeInfo pipe);
    [DllImport("winusb.dll", SetLastError = true)] private static extern bool WinUsb_SetPipePolicy(IntPtr handle, byte pipe, uint policy, uint size, ref uint value);
    [DllImport("winusb.dll", SetLastError = true)] private static extern bool WinUsb_ReadPipe(IntPtr handle, byte pipe, byte[] buffer, uint length, out uint transferred, IntPtr overlapped);
    [DllImport("winusb.dll")] private static extern bool WinUsb_Free(IntPtr handle);

    private static void Check(bool ok, string action)
    {
        if (ok)
            return;
        int code = Marshal.GetLastWin32Error();
        throw new Win32Exception(code, action + ": " + new Win32Exception(code).Message);
    }

    private static string? FindPath()
    {
        Guid guid = InterfaceGuid;
        IntPtr set = SetupDiGetClassDevsW(ref guid, null, IntPtr.Zero, 0x12);
        if (set == new IntPtr(-1))
            throw new Win32Exception(Marshal.GetLastWin32Error());
        try
        {
            for (uint index = 0; ; index++)
            {
                var info = new InterfaceInfo { Size = (uint)Marshal.SizeOf<InterfaceInfo>() };
                if (!SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref guid, index, ref info))
                {
                    int error = Marshal.GetLastWin32Error();
                    if (error == 259)
                        return null;
                    throw new Win32Exception(error);
                }
                SetupDiGetDeviceInterfaceDetailW(set, ref info, IntPtr.Zero, 0, out uint needed, IntPtr.Zero);
                if (needed < 8)
                    throw new IOException("Invalid USB interface descriptor size.");
                IntPtr buffer = Marshal.AllocHGlobal((int)needed);
                try
                {
                    Marshal.WriteInt32(buffer, IntPtr.Size == 8 ? 8 : 6);
                    Check(SetupDiGetDeviceInterfaceDetailW(set, ref info, buffer, needed, out _, IntPtr.Zero), "Read USB path");
                    string? path = Marshal.PtrToStringUni(IntPtr.Add(buffer, 4));
                    if (path?.Contains("vid_07cf&pid_6802", StringComparison.OrdinalIgnoreCase) == true)
                        return path;
                }
                finally { Marshal.FreeHGlobal(buffer); }
            }
        }
        finally { SetupDiDestroyDeviceInfoList(set); }
    }

    public CasioUsb()
    {
        string path = FindPath() ?? throw new IOException("Connect the keyboard to its configured USB port, or choose Keyboard setup to configure a new port.");
        file = CreateFileW(path, 0xC0000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
        try
        {
            if (file.IsInvalid)
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Unable to open the Casio USB device.");
            Check(WinUsb_Initialize(file, out usb), "Initialize USB input");
            Check(WinUsb_QueryInterfaceSettings(usb, 0, out var descriptor), "Read keyboard interface");
            for (byte index = 0; index < descriptor.Endpoints; index++)
            {
                Check(WinUsb_QueryPipe(usb, 0, index, out var pipe), "Read USB endpoint");
                if (pipe.Type is 2 or 3 && (pipe.Id & 128) != 0)
                {
                    inputPipe = pipe.Id;
                    PacketSize = pipe.MaximumPacketSize;
                }
            }
            if (inputPipe == 0)
                throw new IOException("No MIDI input endpoint was found.");
            uint timeout = 250;
            Check(WinUsb_SetPipePolicy(usb, inputPipe, 3, 4, ref timeout), "Set USB timeout");
        }
        catch { Dispose(); throw; }
    }

    public int Read(byte[] buffer)
    {
        if (WinUsb_ReadPipe(usb, inputPipe, buffer, (uint)buffer.Length, out uint count, IntPtr.Zero))
            return (int)count;
        int error = Marshal.GetLastWin32Error();
        if (error == 121)
            return 0;
        throw new Win32Exception(error, "Keyboard disconnected or USB input failed.");
    }

    public void Dispose()
    {
        if (usb != IntPtr.Zero)
        {
            WinUsb_Free(usb);
            usb = IntPtr.Zero;
        }
        file?.Dispose();
        file = null;
    }
}
