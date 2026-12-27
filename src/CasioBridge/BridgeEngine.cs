using System.Diagnostics;
using CasioMidiBridge.Core;
using Windows.Devices.Midi2;
using Windows.Devices.Midi2.Transports.Loopback;
using Windows.Devices.Midi2.ServiceConfig;

namespace CasioMidiBridge;

internal static class BridgeEngine
{
    public const string EndpointName = "Casio CTK-710 Bridge";
    private const string SenderName = "Casio MIDI Bridge Sender";
    public static string PrepareMidiPort()
    {
        if (!MidiApi.EnsureServiceAvailable())
            throw new InvalidOperationException("Windows MIDI service is unavailable.");
        return EnsureLoopback(true);
    }

    private static string EnsureLoopback(bool saveConfiguration = false)
    {
        if (saveConfiguration)
            DeviceSetup.EnsureMidiConfigurationFile();
        if (!MidiLoopbackManager.IsTransportAvailable)
            throw new InvalidOperationException("Windows MIDI loopback transport is unavailable. See the setup guide.");
        string user = System.Security.Principal.WindowsIdentity.GetCurrent().User?.Value ?? Environment.UserName;
        string suffix = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(user)))[..8].ToLowerInvariant();
        string senderId = "ctk710_bridge_a_" + suffix, inputId = "ctk710_bridge_b_" + suffix;
        var existing = MidiLoopbackManager.GetActiveLoopbackEntries().FirstOrDefault(entry =>
            entry.EndpointA.EndpointDeviceId.Contains(senderId, StringComparison.OrdinalIgnoreCase)
            && entry.EndpointB.EndpointDeviceId.Contains(inputId, StringComparison.OrdinalIgnoreCase));
        var sender = new MidiLoopbackEndpointDefinition(SenderName, "Internal bridge sending endpoint", senderId) { CreateOnlyUmpEndpoint = true };
        var input = new MidiLoopbackEndpointDefinition(EndpointName, "Casio keyboard input for music applications", inputId) { CreateOnlyUmpEndpoint = false };
        var creation = new MidiLoopbackCreationConfig(sender, input);
        if (existing is not null)
        {
            if (saveConfiguration)
            {
                var json = creation.ConfigJson;
                var transports = json.GetNamedObject("endpointTransportPluginSettings");
                var transport = transports.First().Value.GetObject();
                var create = transport.GetNamedObject("create");
                var definition = create.First().Value;
                create.Clear();
                create.SetNamedValue(existing.AssociationId.ToString("B"), definition);
                var saved = MidiServiceTransportPluginConfigManager.SaveUpdate(MidiLoopbackManager.TransportId, json);
                if (!saved.Success)
                    throw new IOException("MIDI port is available but its configuration could not be saved: " + saved.ErrorMessage);
            }
            return existing.EndpointA.EndpointDeviceId;
        }
        var principal = new System.Security.Principal.WindowsPrincipal(System.Security.Principal.WindowsIdentity.GetCurrent());
        if (!principal.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator))
            throw new InvalidOperationException("Choose Keyboard setup once to prepare the Windows MIDI port. Normal playing and recording do not need administrator permission.");
        var response = MidiLoopbackManager.CreateTransientLoopback(creation);
        if (!response.Success || response.CreatedLoopbackEntry is null)
        {
            File.WriteAllText(Path.Combine(AppPaths.DataDirectory, "loopback-diagnostic.json"), creation.ConfigJson.Stringify());
            throw new InvalidOperationException("Unable to create the Casio MIDI input (" + response.ErrorCode + "): " + response.ErrorMessage);
        }
        if (saveConfiguration)
        {
            var saved = MidiServiceTransportPluginConfigManager.SaveUpdate(creation);
            if (!saved.Success)
                throw new IOException("MIDI port is available but its configuration could not be saved: " + saved.ErrorMessage);
        }
        // The service owns this pair. Reuse it on reopen; do not destroy it on app exit.
        // This avoids the affected Windows virtual-device transport's teardown deadlock (MIDI#1047).
        return response.CreatedLoopbackEntry.EndpointA.EndpointDeviceId;
    }

    public static void Run(BridgeState state, CancellationToken stop)
    {
        try
        {
            state.Status = "Connecting to Windows MIDI service...";
            if (!MidiApi.EnsureServiceAvailable())
                throw new InvalidOperationException("Windows MIDI Services is unavailable. See the setup guide.");
            state.Status = "Preparing Casio MIDI input...";
            string senderEndpointId = EnsureLoopback();
            state.Status = "Creating Windows MIDI session...";
            using var session = MidiSession.Create(EndpointName) ?? throw new InvalidOperationException("MIDI session creation failed.");
            var connection = session.CreateEndpointConnection(senderEndpointId)
                ?? throw new InvalidOperationException("Device-side MIDI connection failed.");
            if (!connection.Open())
                throw new InvalidOperationException("Unable to open the virtual MIDI input.");
            state.MidiReady = true;
            void Silence()
            {
                for (uint channel = 0; channel < 16; channel++)
                {
                    connection.SendSingleMessageWords(0, 0x20B04000u | (channel << 16));
                    connection.SendSingleMessageWords(0, 0x20B07B00u | (channel << 16));
                }
                state.ResetNotes();
            }
            try
            {
                while (!stop.IsCancellationRequested)
                {
                    try
                    {
                        using var usb = new CasioUsb();
                        state.UsbConnected = true;
                        state.LastError = "";
                        state.Status = "Connected - ready to play";
                        byte[] buffer = new byte[Math.Max(64, usb.PacketSize)];
                        while (!stop.IsCancellationRequested)
                        {
                            int count = usb.Read(buffer);
                            long timestamp = Stopwatch.GetTimestamp();
                            for (int offset = 0; offset + 3 < count; offset += 4)
                            {
                                if (!UsbMidiDecoder.TryDecode(buffer.AsSpan(offset, 4), out var message))
                                    continue;
                                state.Receive(message, timestamp);
                                var result = connection.SendSingleMessageWords(0, message.ToUmp());
                                if (!MidiEndpointConnection.SendMessageSucceeded(result))
                                    Interlocked.Increment(ref state.SendFailures);
                            }
                        }
                    }
                    catch (Exception e)
                    {
                        if (state.UsbConnected)
                            Silence();
                        state.UsbConnected = false;
                        state.Status = "Waiting for the keyboard";
                        state.LastError = e.Message;
                        if (stop.WaitHandle.WaitOne(1000))
                            break;
                    }
                }
            }
            finally
            {
                Silence();
                session.DisconnectEndpointConnection(connection.ConnectionId);
                state.MidiReady = false;
                state.UsbConnected = false;
                state.Status = "Stopped";
            }
        }
        catch (Exception e) { state.Status = "Unable to start MIDI bridge"; state.LastError = e.Message; }
    }
}
