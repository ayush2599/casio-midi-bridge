# Architecture

```mermaid
flowchart LR
    K[Casio CTK-710 USB] --> W[Microsoft WinUSB]
    W --> D[USB MIDI packet decoder]
    D --> T[Note and sustain state]
    T --> C[Note names and chord labels]
    D --> R[Local Standard MIDI File recorder]
    D --> U[Windows MIDI Services loopback pair]
    U --> A[FL Studio / MIDI apps / Web MIDI]
```

## Transport

`CasioUsb` enumerates only the application's configured device-interface GUID and accepts the known Casio hardware identifier. The CTK-710's observed input endpoint is interrupt IN `0x82`, while its output endpoint is bulk OUT `0x01`. The app reads bulk or interrupt input endpoints through WinUSB with a finite timeout so cancellation and unplugging can be handled.

USB MIDI event packets are validated and translated to MIDI 1.0 UMP words. The bridge sends into endpoint A of a service-owned loopback pair; endpoint B exposes `Casio CTK-710 Bridge` to MIDI apps, including WinMM clients. Endpoint A is UMP-only to avoid an extra legacy port. Stable identifiers include a hash of the user's SID, avoiding duplicate pairs across launches. An app mapping may need refreshing when migrating from the earlier prototype's virtual-device backend.

The elevated setup helper saves the pair through the SDK's configuration manager, preserving existing transport entries. When no MIDI configuration is registered, it creates a minimal file in `%ProgramData%\Microsoft\MIDI` and registers it using the service's `CurrentConfig` registry value. The service loads the saved pair on subsequent service starts. This does not launch the bridge automatically.

Closing the app disconnects its ordinary MIDI session but leaves the service-owned pair intact. This avoids the Windows virtual-device transport shutdown deadlock reported in [Microsoft MIDI issue 1047](https://github.com/microsoft/MIDI/issues/1047). A same-named loopback output may also be visible; it is not a DAW-to-keyboard route.

The app creates no kernel driver. The inbox Microsoft driver handles USB access; the app's process handles packet interpretation and MIDI forwarding. Setup uses standard Windows SetupAPI calls for the supported per-device driver binding and requires elevation for driver and MIDI-port configuration. Normal use is unelevated.

## Core

`CasioMidiBridge.Core` has no Windows or third-party package dependency:

- `MidiMessage` and `UsbMidiDecoder`: validate short MIDI messages and USB packet framing.
- `NoteTracker`: independent held/sounding state per channel, sustain, all-notes-off, reset and recording prelude.
- `ChordDetector`: exact pitch-class templates, bass-aware inversion labels, octave-doubling removal and alternative interpretations.
- `MidiRecorder`: streaming format-0 MIDI files, monotonic elapsed time, tempo/tick conversion, end-of-take cleanup and atomic final naming.

The input worker updates the note tracker and recorder behind a narrow shared lock. UI controls are refreshed on the Windows Forms thread. Chord analysis runs on display snapshots rather than in the USB input callback. Periodic status snapshots do not log individual notes or write to the installation directory.

## Recording

The recorder writes full MIDI status bytes, avoiding running-status ambiguity. It stores channel performance messages only. Tempo is a fixed microseconds-per-quarter-note meta event; 480 PPQN timestamps are calculated from `Stopwatch` timestamps. Notes already sounding when recording starts are seeded with matching sustain state. Notes still held on Stop are explicitly released, then pedal and all-notes-off cleanup are written.

Long silent gaps are split with empty text meta events to keep SMF variable-length quantities within the four-byte limit. Files are finalized by patching the track length and renaming the temporary file. A finalized take whose rename fails remains available for a retry.

## Build boundary

The pinned Windows MIDI SDK is downloaded only during bootstrap, with a known SHA-256. The application is published self-contained for Windows x64. Inno Setup builds a per-user installer; the app's recordings and settings live outside its install directory and survive uninstall. CI exercises the core and compiles/packages the Windows app; it does not claim hardware coverage without a connected keyboard.
