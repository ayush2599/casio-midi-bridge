# Casio MIDI Bridge

A Windows app that makes a Casio CTK-710 usable as a MIDI controller through Microsoft's built-in WinUSB driver. Play into FL Studio or another MIDI app, see the notes and chords you are playing, and record local MIDI takes.

![Casio MIDI Bridge](docs/screenshot.png)

## Features

- **MIDI input for other apps:** publishes `Casio CTK-710 Bridge`, including a classic Windows MIDI input for DAWs and Web MIDI clients.
- **Note names:** sounding notes, MIDI numbers, octave names, channel and velocity. Choose sharps or flats.
- **Chord names:** common triads, sevenths, sixths, suspended, added-ninth and ninth chords; slash-chord inversions and alternative readings for ambiguous sets of notes.
- **Local MIDI recording:** Start / Stop and save to `.mid`, with real-time timing, channels, velocity, sustain, controllers, program changes and pitch bend. No quantization is applied.
- **Reconnect support:** keeps the MIDI port alive while waiting for the keyboard to be plugged back in.
- **Keyboard setup:** binds the supported keyboard to Microsoft WinUSB and prepares a persistent Windows MIDI loopback port. Administrator permission is needed once for setup, not for normal playing.

There is no on-screen piano keyboard. Use your DAW's keyboard or piano roll for that view.

## Requirements and support

- Windows 11 x64, build 26100 or later, **with Windows MIDI Services and its loopback transport available**. A Windows version number alone does not guarantee the service is present.
- A Casio CTK-710 connected by a USB data cable. The supported hardware identifier is `USB\VID_07CF&PID_6802`.
- Tested locally on the CTK-710 with Windows build 26300 and FL Studio 21. Other Casio models sharing this identifier have not been verified.

The app is self-contained; end users do not need the .NET SDK. The Windows MIDI Services API dependency is currently pinned to Microsoft's **preview** SDK `0.99.107-preview.15`. This is a community workaround with limited hardware coverage, not a replacement driver certified by Casio.

## Install and play

1. Run `CasioMidiBridge-1.0.0-Setup.exe`, or extract the portable `win-x64.zip` into its own folder.
2. Connect and power on the keyboard. Open **Casio MIDI Bridge**.
3. On first use, choose **Keyboard setup** to prepare the USB connection and MIDI port. Read the device-specific confirmation and approve the administrator prompt. Close and reopen the bridge after setup if requested.
4. Wait for **Connected - ready to play**.
5. Open FL Studio: **Options > MIDI settings > Input > Casio CTK-710 Bridge > Enable**, with **(generic controller)** selected.
6. Select an instrument such as FL Keys and play. Keep the bridge running; minimizing it is fine.

Start the bridge before the DAW. On MIDI-capable websites, select the same input and handle the site's MIDI permission yourself. A different physical USB port can need its own Keyboard setup.

Select the bridge under **Input** only. Windows may also list a same-named loopback output; this app does not send DAW output back to the Casio. The MIDI port stays listed while the bridge is closed, but physical keyboard input needs the app running.

The app installer is per-user. It adds a Start menu shortcut and an uninstaller, with an optional desktop shortcut. It does not add a startup task, change driver-signature enforcement, disable Secure Boot, modify Windows security policy, or change MIDI-file associations. Release artifacts are currently **unsigned**; a production signing certificate is not included in this repository.

## See notes and chords

The note display uses scientific pitch notation: **MIDI 60 = C4**. Sounding notes include notes held by sustain; the last-note line also shows the channel and velocity. Octave doublings are ignored when matching chords.

Chord names describe the current set of pitch classes. They do not infer a song's key or harmonic context. For example, C6 and Am7/C can describe the same notes; the app shows alternatives. An incomplete or unmatched set stays unlabeled rather than inventing missing notes.

The CTK-710 sends fixed note-on velocity 100. The bridge preserves it; it cannot recover physical touch sensitivity that the keyboard does not transmit.

## Record a MIDI take

1. Set **Export tempo (BPM)**. Match your DAW's project tempo if you plan to import without reading the file's tempo.
2. Click **Start recording** and play. Notes already held at the start are included.
3. Click **Stop and save**. The take is saved to `Documents\Casio MIDI Bridge\Recordings` by default. Use **Change save folder** for a different location.
4. Click **Show last take** or **Open recordings**, then drag the `.mid` into your DAW.

Recording preserves actual elapsed timing; the export BPM determines the file's tick scale and tempo event. Files are format 0, one track, 480 ticks per quarter note. The recorder adds note/pedal cleanup at the end to avoid stuck voices. Closing the app normally saves the active take. A disconnect during recording inserts cleanup and preserves the elapsed gap until reconnecting.

Takes stay on your computer. A take is written as `.mid.recording` until finalized, and data is flushed periodically. After a crash or storage error, a partial file can remain; automatic crash recovery is not implemented. Do not delete it if you need to attempt recovery.

## Build, test and package

Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0), matching `global.json`, then run in PowerShell:

```powershell
./scripts/Bootstrap.ps1
dotnet run --project tests/CasioMidiBridge.Tests -c Release
./scripts/Build.ps1
```

For the installer, use an existing Inno Setup compiler:

```powershell
./scripts/Build.ps1 -Installer -IsccPath 'C:\Path\To\ISCC.exe'
```

Or explicitly fetch and extract the pinned, checksum-verified portable compiler into `.tools`:

```powershell
./scripts/Build.ps1 -Installer -FetchInstallerCompiler
```

Builds produce `artifacts/portable`, a portable ZIP, an optional installer EXE, and `SHA256SUMS.txt`. `Bootstrap.ps1` retrieves the Microsoft MIDI SDK from Microsoft's GitHub release and verifies its pinned SHA-256. No proprietary Casio driver is bundled. Dependency lock files are tracked.

The test harness has no test-framework dependency. It exercises real behavior in the platform-independent core: malformed packets, note-on/off, sustain and channels, chord inversions and ambiguity, MIDI timing, cleanup and file structure. Hardware and FL Studio testing are manual; CI does not pretend to test a connected keyboard.

## Repository layout

```text
src/CasioMidiBridge.Core/    MIDI decoding, note state, chords, file recording
src/CasioBridge/            Windows UI, WinUSB, MIDI Services and device setup
tests/                     Core tests without a physical keyboard
scripts/                   Verified dependencies, build and source packaging
installer/                 Per-user Inno Setup definition
docs/                      Setup, architecture and manual verification
.github/                   Build workflow and issue templates
```

See [setup and troubleshooting](docs/SETUP.md), [architecture](docs/ARCHITECTURE.md), [manual tests](docs/TESTING.md), [contributing](CONTRIBUTING.md), and [third-party notices](NOTICE.md).

## Limitations

- Keyboard-to-computer input only. DAW-to-Casio output and SysEx transfers are not implemented.
- The recorder stores channel performance messages, not MIDI clock or SysEx dumps.
- One supported keyboard and one bridge instance per user session.
- A third-party app can cache MIDI-device state. Reopen that app after a MIDI-service reset or a driver change.
- Hardware support and installer upgrade paths need wider testing before treating this as a general-purpose driver solution.

## License

[MIT](LICENSE). Independent project; not affiliated with CASIO, Microsoft or Image-Line. Recordings, diagnostics, driver backups, local settings, dependency archives and release binaries are excluded from source control.
