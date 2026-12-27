# Changelog

## 1.0.0

- Added note names, MIDI numbers, octave/channel/velocity details and sharp/flat naming.
- Added exact chord matching, inversions, octave-doubling support and alternative interpretations.
- Added streaming MIDI recording, export tempo, recording-folder controls, normal-close saving and end-of-take cleanup.
- Added sustain-aware note state and disconnect cleanup.
- Retained WinUSB input and moved the MIDI output to a persistent service-owned loopback pair to avoid virtual-device transport shutdown hangs. The user-facing port name is unchanged; migrating apps may need their cached input refreshed.
- Added per-device USB setup and optional original-driver restoration, a per-user installer, portable distribution, core tests, source packaging and Windows build automation.

This release follows a hardware-tested local prototype. The Windows MIDI SDK is still a pinned preview dependency; broader hardware coverage is not claimed.
