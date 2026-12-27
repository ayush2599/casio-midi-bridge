using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;

namespace CasioMidiBridge;

internal sealed record KeyboardDevice(string InstanceId, string Name, string? Service, string? Inf, string? Description, string? Provider, uint ProblemCode);
internal sealed record DriverBackup(string InstanceId, string? InfPath, string? Description, string? Provider, string? ExportDirectory);

internal static class DeviceSetup
{
    private const string HardwarePrefix = @"USB\VID_07CF&PID_6802\";
    [StructLayout(LayoutKind.Sequential)]
    private struct DeviceInfo
    {
        public uint Size; public Guid ClassGuid; public uint DevInst; public UIntPtr Reserved;
    }
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern IntPtr SetupDiGetClassDevsW(IntPtr guid, string enumerator, IntPtr parent, uint flags);
    [DllImport("setupapi.dll", SetLastError = true)] private static extern bool SetupDiEnumDeviceInfo(IntPtr set, uint index, ref DeviceInfo info);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool SetupDiGetDeviceInstanceIdW(IntPtr set, ref DeviceInfo info, StringBuilder id, uint size, out uint needed);
    [DllImport("setupapi.dll")] private static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
    [DllImport("cfgmgr32.dll")] private static extern uint CM_Get_DevNode_Status(out uint status, out uint problem, uint instance, uint flags);

    public static KeyboardDevice[] Inspect()
    {
        var result = new List<KeyboardDevice>();
        IntPtr set = SetupDiGetClassDevsW(IntPtr.Zero, "USB", IntPtr.Zero, 6);
        if (set == new IntPtr(-1))
            throw new Win32Exception(Marshal.GetLastWin32Error());
        try
        {
            for (uint index = 0; ; index++)
            {
                var info = new DeviceInfo { Size = (uint)Marshal.SizeOf<DeviceInfo>() };
                if (!SetupDiEnumDeviceInfo(set, index, ref info))
                {
                    int error = Marshal.GetLastWin32Error();
                    if (error == 259)
                        break;
                    throw new Win32Exception(error);
                }
                var id = new StringBuilder(1024);
                if (!SetupDiGetDeviceInstanceIdW(set, ref info, id, (uint)id.Capacity, out _))
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                string instance = id.ToString();
                if (!instance.StartsWith(HardwarePrefix, StringComparison.OrdinalIgnoreCase))
                    continue;
                using var device = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\" + instance);
                string? classKey = device?.GetValue("Driver") as string;
                using var driver = classKey is null ? null : Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\" + classKey);
                CM_Get_DevNode_Status(out _, out uint problem, info.DevInst, 0);
                result.Add(new(instance, device?.GetValue("FriendlyName") as string ?? "Casio USB keyboard", device?.GetValue("Service") as string,
                    driver?.GetValue("InfPath") as string, driver?.GetValue("DriverDesc") as string, driver?.GetValue("ProviderName") as string, problem));
            }
        }
        finally { SetupDiDestroyDeviceInfoList(set); }
        return result.ToArray();
    }

    private static KeyboardDevice OneKeyboard()
    {
        var keyboards = Inspect();
        if (keyboards.Length == 0)
            throw new InvalidOperationException("Connect and power on the Casio CTK-710, then run Keyboard setup again.");
        if (keyboards.Length != 1)
            throw new InvalidOperationException("Connect only one supported Casio keyboard while configuring its USB port.");
        return keyboards[0];
    }

    private static void RequireAdministrator()
    {
        var principal = new WindowsPrincipal(WindowsIdentity.GetCurrent());
        if (!principal.IsInRole(WindowsBuiltInRole.Administrator))
            throw new InvalidOperationException("Keyboard setup needs administrator permission. Open the bridge and click Keyboard setup, then approve the Windows administrator prompt.");
    }

    internal static void EnsureMidiConfigurationFile()
    {
        RequireAdministrator();
        using var key = Registry.LocalMachine.CreateSubKey(@"SOFTWARE\Microsoft\Windows MIDI Services");
        string? registered = key.GetValue("CurrentConfig") as string;
        if (!string.IsNullOrWhiteSpace(registered))
            return;
        const string fileName = "WindowsMidiServices.midiconfig.json";
        string directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Microsoft", "MIDI");
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, fileName);
        if (!File.Exists(path))
        {
            var skeleton = new
            {
                header = new
                {
                    configName = "Windows MIDI Services",
                    product = "Windows MIDI Services",
                    fileVersion = 1
                },
                endpointTransportPluginSettings = new Dictionary<string, object>()
            };
            using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
            JsonSerializer.Serialize(file, skeleton, new JsonSerializerOptions { WriteIndented = true });
            file.Flush(true);
        }
        // Register the normal service configuration only when none exists; preserve all existing content.
        key.SetValue("CurrentConfig", fileName, RegistryValueKind.String);
    }

    public static int Configure()
    {
        try
        {
            RequireAdministrator();
            KeyboardDevice keyboard = OneKeyboard();
            string registryPath = @"SYSTEM\CurrentControlSet\Enum\" + keyboard.InstanceId + @"\Device Parameters";
            using (var parameters = Registry.LocalMachine.OpenSubKey(registryPath))
            {
                var existing = parameters?.GetValue("DeviceInterfaceGUIDs") as string[] ?? [];
                if (keyboard.Service?.Equals("WINUSB", StringComparison.OrdinalIgnoreCase) == true
                    && existing.Contains(CasioUsb.InterfaceGuid.ToString("B"), StringComparer.OrdinalIgnoreCase))
                {
                    BridgeEngine.PrepareMidiPort();
                    MessageBox.Show("The USB connection and Windows MIDI port are configured. Close and reopen the bridge if it was waiting for setup.", "Casio keyboard setup");
                    return 0;
                }
            }

            if (MessageBox.Show("Set up the connected Casio using Microsoft's built-in WinUSB driver?\r\n\r\nOnly this keyboard's current USB connection will change. The previous driver will be backed up when available. No startup or Windows security settings will change.", "Casio keyboard setup", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return 0;
            string backupRoot = Path.Combine(AppPaths.DataDirectory, "driver-backups");
            Directory.CreateDirectory(backupRoot);
            string key = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(keyboard.InstanceId)))[..16];
            string metadataPath = Path.Combine(backupRoot, key + ".json");
            if (!File.Exists(metadataPath) && keyboard.Service?.Equals("WINUSB", StringComparison.OrdinalIgnoreCase) != true)
            {
                string? export = null;
                if (keyboard.Inf?.StartsWith("oem", StringComparison.OrdinalIgnoreCase) == true)
                {
                    export = Path.Combine(backupRoot, key);
                    Directory.CreateDirectory(export);
                    RunPnP("/export-driver", keyboard.Inf, export);
                }
                string? infPath = keyboard.Inf is null ? null : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "INF", Path.GetFileName(keyboard.Inf));
                File.WriteAllText(metadataPath, JsonSerializer.Serialize(new DriverBackup(keyboard.InstanceId, infPath, keyboard.Description, keyboard.Provider, export), new JsonSerializerOptions { WriteIndented = true }));
            }
            string winusb = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "INF", "winusb.inf");
            CasioDriverBinding.Run(keyboard.InstanceId, winusb, true);
            using (var parameters = Registry.LocalMachine.CreateSubKey(registryPath))
            {
                var existing = parameters.GetValue("DeviceInterfaceGUIDs") as string[] ?? [];
                parameters.SetValue("DeviceInterfaceGUIDs", existing.Append(CasioUsb.InterfaceGuid.ToString("B")).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(), RegistryValueKind.MultiString);
            }
            RunPnP("/restart-device", keyboard.InstanceId);
            KeyboardDevice configured = OneKeyboard();
            if (configured.Service?.Equals("WINUSB", StringComparison.OrdinalIgnoreCase) != true || configured.ProblemCode != 0)
                throw new InvalidOperationException("Windows did not finish starting the WinUSB device. Reconnect the keyboard to the same port, then check the bridge.");
            BridgeEngine.PrepareMidiPort();
            MessageBox.Show("Keyboard setup is complete. Keep using this USB port and open the bridge before your music app.", "Casio keyboard setup");
            return 0;
        }
        catch (Exception e) { MessageBox.Show(e.Message, "Casio keyboard setup", MessageBoxButtons.OK, MessageBoxIcon.Error); return 1; }
    }

    public static int Restore()
    {
        try
        {
            RequireAdministrator();
            if (Process.GetProcessesByName("CasioBridge").Length > 1)
                throw new InvalidOperationException("Close the running bridge before restoring the old driver.");
            KeyboardDevice keyboard = OneKeyboard();
            string key = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(keyboard.InstanceId)))[..16];
            string metadataPath = Path.Combine(AppPaths.DataDirectory, "driver-backups", key + ".json");
            DriverBackup? backup = File.Exists(metadataPath) ? JsonSerializer.Deserialize<DriverBackup>(File.ReadAllText(metadataPath)) : null;
            string? inf = backup?.InfPath;
            if (inf is null || !File.Exists(inf))
            {
                string repository = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32", "DriverStore", "FileRepository");
                string[] candidates = Directory.GetDirectories(repository, "ccusbx64.inf_amd64_*").Select(d => Path.Combine(d, "ccusbx64.inf")).Where(File.Exists).ToArray();
                if (candidates.Length != 1)
                    throw new InvalidOperationException("The original Casio driver could not be identified uniquely. Use Device Manager to select your previous driver. No change was made.");
                inf = candidates[0];
            }
            string text = File.ReadAllText(inf);
            if (!text.Contains("CCUSBMIDI", StringComparison.OrdinalIgnoreCase) || !text.Contains("VID_07cf&PID_6802", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("The saved package is not the expected Casio USB MIDI driver. No change was made.");
            if (MessageBox.Show("Restore the original Casio USB MIDI driver?\r\n\r\nIt may still be blocked with Code 52 on this Windows installation. The bridge needs WinUSB and will stop receiving notes on this port.", "Restore original driver", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                return 0;
            CasioDriverBinding.RunNamed(keyboard.InstanceId, inf, true, "CASIO USB MIDI", "CASIO");
            RunPnP("/restart-device", keyboard.InstanceId);
            MessageBox.Show("The previous Casio driver was selected. Windows may report its previous signature error.", "Driver restored");
            return 0;
        }
        catch (Exception e) { MessageBox.Show(e.Message, "Restore original driver", MessageBoxButtons.OK, MessageBoxIcon.Error); return 1; }
    }

    private static void RunPnP(params string[] arguments)
    {
        var start = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "pnputil.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (string argument in arguments)
            start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new IOException("Unable to start Windows driver configuration.");
        Task<string> output = process.StandardOutput.ReadToEndAsync(), error = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(30000))
            throw new IOException("Windows driver configuration is taking longer than expected. Reconnect the keyboard and try again.");
        string details = output.GetAwaiter().GetResult() + error.GetAwaiter().GetResult();
        if (process.ExitCode == 3010)
            throw new IOException("Windows requested a reboot to complete this driver operation. No reboot has been scheduled. " + details);
        if (process.ExitCode != 0)
            throw new IOException("Windows driver configuration failed. " + details);
    }
}
