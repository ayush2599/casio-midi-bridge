# Contributing

Build and run the core tests before proposing a change. Keep hardware access and Windows dependencies out of `CasioMidiBridge.Core` so its behavior stays testable without a keyboard.

For MIDI and recording changes, add tests for timing, channel isolation, sustain, malformed input and cleanup where relevant. For new hardware identifiers, provide a manual test report and explain the device's USB packet format; do not assume every Casio uses the same protocol.

Never commit your recordings, device-instance backups, recovery keys, logs, local paths, credentials, or SDK/install archives. Share only the minimum sanitized diagnostic details needed to reproduce an issue. The issue template deliberately does not ask for private performances.

Changes must preserve the narrow scope of USB setup: only the selected supported keyboard may be rebound. Do not add automatic security-policy changes, certificate installation, startup tasks or system-wide USB filters.

The project uses .NET 10 and C# formatting settings in `.editorconfig`. Source contributions are accepted under the repository's MIT license.
