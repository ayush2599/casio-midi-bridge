# Setup and troubleshooting

## First launch

Install the per-user app or extract the whole portable ZIP. Keep all DLLs beside the EXE. Connect the CTK-710 using a USB data cable, power it on, and open the bridge before FL Studio.

On first use, select **Keyboard setup**. The elevated helper only targets present devices whose instance ID starts with `USB\VID_07CF&PID_6802\`. It stops if zero or multiple matching keyboards are present. When an original third-party driver is available, its package and metadata are backed up before rebinding the device to Microsoft's inbox `winusb.inf`.

Setup also creates and saves a Windows MIDI Services loopback pair for this user. It preserves existing service configuration, creating and registering a minimal configuration only if none is registered. The saved pair returns when the MIDI service starts; open the bridge app manually to receive keyboard input. Close and reopen the bridge after initial setup if requested.

Driver and MIDI-port setup require administrator approval. Normal bridging, note display, chord analysis and recording run without elevation. Setup does not change USB-controller drivers, edit firmware, install a root certificate, modify Secure Boot or driver-signature enforcement, or schedule a restart. If Windows says a reboot is required, the helper reports that requirement and does not restart the machine.

## FL Studio

In **Options > MIDI settings > Input**, select **Casio CTK-710 Bridge**, enable it, and select **(generic controller)**. Select a playable instrument channel such as FL Keys. An empty project with a drum sample selected will produce that drum sound rather than a piano.

Leave the same-named **Output** disabled. It is the other direction of a software loopback, not a route back to the keyboard. The input remains listed when the bridge closes; keep the bridge running to receive physical key presses.

If FL Studio shows **FAIL** or **Undefined external error** after a driver/service change, save any open project and reopen FL Studio after the bridge is connected. A device refresh is not always enough to clear cached driver state. Restarting the Windows MIDI service is not part of normal app use.

If the bridge sees notes but an app is silent, check that the app has enabled the correct MIDI input and selected an instrument, then check its audio output. The bridge itself does not synthesize sound or change the laptop's volume.

## New USB port

Windows may create a separate device instance for another physical USB port. Use **Keyboard setup** again with the keyboard connected to that port. Existing device-interface GUID values are preserved when the bridge's GUID is added.

## MIDI service unavailable

This app needs a Windows MIDI Services service named `MidiSrv`, and the loopback transport must be available. It does not install or replace that Windows component. Check the [Windows MIDI Services project](https://microsoft.github.io/MIDI/) for Microsoft's current availability information. Use a supported Windows installation; weakening Windows security is not a setup step for this app.

## Restore the old Casio driver

Close the bridge first. From an administrator PowerShell window in the application's directory, run:

```powershell
./CasioBridge.exe --restore-usb
```

Read the confirmation before accepting. Restoration uses the saved original package, or an existing uniquely identifiable Casio `ccusbx64.inf` package in the driver store. It refuses an unexpected driver package. The legacy Casio driver may return to **Code 52** on modern Windows; this bridge exists to avoid depending on that driver.

Uninstalling the app does not automatically change a device's driver. If you want the old driver, restore it before uninstalling. The old Casio package is not bundled with this repository.

Uninstall also leaves the service-owned MIDI pair in place so DAW mappings and other service configuration remain intact. To remove it, close MIDI apps and remove only this bridge's pair using the Windows MIDI Services configuration tools. Do not delete the shared service configuration file, which can contain other ports.

## Data locations

- Application/settings/status and device backups: `%LOCALAPPDATA%\CasioMidiBridge`.
- Recordings by default: the current user's Documents folder, under `Casio MIDI Bridge\Recordings`.
- Installed application by default: `%LOCALAPPDATA%\Programs\CasioMidiBridge`.

Recordings can use another folder selected in the app. Uninstalling preserves user recordings, settings and backups. No performances are uploaded by the app, and status JSON contains connection/counter information rather than a note-by-note transcript.

## Recording errors

The app writes a `.mid.recording` file during the take and renames it only after completing the MIDI track. Normal Stop / Close finalizes the take and releases held notes and pedal state in the file. An incomplete file can remain after a crash or disk error. Preserve it if recovery matters; automatic repair/recovery is not implemented.

If a final rename fails, the complete take remains at the `.recording` path. Correct the filesystem problem and retry Stop. The app does not overwrite a different existing take.
