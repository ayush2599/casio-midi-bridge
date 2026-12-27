# Verification

## Automated core tests

```powershell
dotnet run --project tests/CasioMidiBridge.Tests -c Release
```

The executable test harness returns a nonzero exit code on failure. It checks packet validation and UMP conversion, note names, sustain and channel isolation, chord families/inversions/ambiguity, and MIDI-file structure, timing, cleanup and long-gap encoding. It uses isolated note/chord exercises, not a copyrighted song or a captured user performance.

For independent file-parser fixtures:

```powershell
dotnet run --project tests/CasioMidiBridge.Tests -c Release -- --fixtures artifacts/test-fixtures
```

The local development verification additionally opened these MIDI files with the independent Mido parser and checked their real-time durations. Mido is a development-only check, not an application dependency.

## Manual hardware acceptance

1. Open the bridge with the supported keyboard connected. Confirm **Connected - ready to play**.
2. Confirm the normal Windows MIDI input `Casio CTK-710 Bridge` can be opened by a separate client.
3. Play and release single notes. Confirm note names, MIDI numbers, octave, channel and velocity match.
4. Play an isolated C-major chord, then its E-bass inversion. Confirm C and C/E. Check the **Use flats** option on notes/chords with accidentals.
5. If a sustain pedal is available, hold the pedal and release keys. Sounding notes should remain until the pedal is released.
6. Enable the input in FL Studio and load FL Keys. Confirm the physical keyboard produces the instrument's sound.
7. Start recording, play a few notes/chords, then Stop and save. Open the file in an independent MIDI parser or import it into the DAW. Check note-on/off, duration and any sustain messages.
8. Start a take while a key is held; stop while another key is held. Check the beginning and ending contain the expected cleanup and no stuck notes.
9. Unplug/reconnect in the same port. The bridge should recover while its virtual input stays available. During a recording, the gap should remain in the saved take.
10. Close/reopen the bridge twice. Confirm the service remains responsive, no duplicate instance can start and only one bridge input is listed. The service-owned port remains available while the app is closed.
11. With MIDI apps closed and work saved, restart only `MidiSrv`. Reopen the bridge unelevated and confirm the saved loopback pair returns without a new setup prompt.

## Installer acceptance

- Install per-user into a test directory, with post-install launch disabled for unattended verification.
- Launch the installed app without the .NET SDK on PATH; it must use its bundled runtime.
- Confirm the installer's files/shortcuts/uninstall entry and that no startup entry is created.
- Uninstall the test installation. Application files should be removed; user recordings/settings and the device's driver must remain.
- Keep the working portable bridge separate from installer-test paths.

The installer and application are unsigned. Testing an unsigned local build does not replace production code-signing or wider SmartScreen/reputation testing.
