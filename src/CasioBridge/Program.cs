using System.Text.Json;

namespace CasioMidiBridge;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        try
        {
            AppPaths.Prepare();
            if (args.Contains("--prepare-midi-port"))
            {
                try
                {
                    string endpoint = BridgeEngine.PrepareMidiPort();
                    File.WriteAllText(Path.Combine(AppPaths.DataDirectory, "port-setup-result.json"), JsonSerializer.Serialize(new
                    {
                        success = true,
                        endpoint
                    }));
                    return 0;
                }
                catch (Exception e) { File.WriteAllText(Path.Combine(AppPaths.DataDirectory, "port-setup-result.json"), JsonSerializer.Serialize(new { success = false, error = e.Message })); return 1; }
            }
            if (args.Contains("--configure-usb"))
                return DeviceSetup.Configure();
            if (args.Contains("--restore-usb"))
                return DeviceSetup.Restore();
            if (args.Contains("--device-info"))
            {
                Console.WriteLine(JsonSerializer.Serialize(DeviceSetup.Inspect()));
                return 0;
            }
            using var mutex = new Mutex(true, "Local\\CasioCTK710MidiBridge", out bool created);
            if (!created)
            {
                MessageBox.Show("The Casio MIDI bridge is already running. Close its old window before opening this version.", "Casio MIDI Bridge");
                return 0;
            }
            Application.Run(new BridgeWindow());
            return 0;
        }
        catch (Exception e)
        {
            try
            {
                File.WriteAllText(Path.Combine(AppPaths.DataDirectory, "last-error.log"), e.ToString());
            }
            catch { }
            MessageBox.Show("The bridge could not start.\r\n\r\n" + e.Message, "Casio MIDI Bridge", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }
}
