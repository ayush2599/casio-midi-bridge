# Reporting a security concern

Please do not post credentials, recovery keys, personal recordings or full system logs in a public issue. If a hosted copy of this repository enables GitHub private vulnerability reporting, use that channel. No private reporting service is configured by this local source package.

Security-sensitive areas include device-identifier validation, the per-device driver binding, dependency verification, installer paths and MIDI-file writing. Do not weaken Windows protections to troubleshoot the app. The current app uses the signed Microsoft WinUSB driver and the Windows MIDI service.

The installer and application are not code-signed by this project. Checksums identify a particular release artifact; they do not establish a trusted publisher. Obtain releases from the maintainer's chosen repository and verify the source and build process when needed.
