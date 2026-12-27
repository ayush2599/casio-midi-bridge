# Preparing a GitHub release

The source repository and release scripts are ready for a new GitHub repository. No user performances, device diagnostics, driver packages or signing keys belong in the source tree.

1. Create an empty repository under your own GitHub account and add it as the `origin` remote.
2. Review `git status`, the MIT license, README and hardware-support claims, then push `main`.
3. Check the Windows build workflow. Download its artifacts and test the installer on a supported Windows MIDI Services installation with a connected keyboard.
4. Create a version tag such as `v1.0.0` and a GitHub release. Attach the Setup EXE, portable ZIP, source ZIP and `SHA256SUMS.txt` from the same build.
5. Include known limitations: Windows x64 only, the pinned preview MIDI SDK, the required Windows MIDI loopback transport, one verified hardware identifier and unsigned application/installer binaries.

The workflow builds artifacts but does not automatically publish a public release. A production release can add Authenticode signing through protected CI secrets; regenerate checksums after signing. Never commit certificates or private keys.

To package source locally after staging the intended files:

```powershell
./scripts/SourceArchive.ps1
```

The app installer runs per-user and does not configure the USB driver automatically. One-time Keyboard setup needs administrator permission. Uninstall preserves recordings, settings, the current device driver and the service-owned MIDI pair; document that behavior in release notes.
