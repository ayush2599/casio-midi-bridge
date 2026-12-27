#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\artifacts\portable"
#endif
#ifndef OutputDir
  #define OutputDir "..\artifacts"
#endif

[Setup]
AppId={{49C04A69-65D2-457C-9C89-4BB64A84F198}
AppName=Casio MIDI Bridge
AppVersion={#AppVersion}
AppPublisher=Casio MIDI Bridge contributors
AppComments=USB MIDI input, note and chord display, and MIDI recording.
DefaultDirName={localappdata}\Programs\CasioMidiBridge
DefaultGroupName=Casio MIDI Bridge
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.26100
OutputDir={#OutputDir}
OutputBaseFilename=CasioMidiBridge-{#AppVersion}-Setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
LicenseFile=..\LICENSE
UninstallDisplayIcon={app}\CasioBridge.exe
AppMutex=Local\CasioCTK710MidiBridge
CloseApplications=yes
RestartApplications=no
SetupLogging=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Shortcuts:"; Flags: unchecked

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\Casio MIDI Bridge"; Filename: "{app}\CasioBridge.exe"; WorkingDir: "{app}"
Name: "{group}\Setup guide"; Filename: "{app}\README.md"
Name: "{autodesktop}\Casio MIDI Bridge"; Filename: "{app}\CasioBridge.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\CasioBridge.exe"; Description: "Open Casio MIDI Bridge"; Flags: nowait postinstall skipifsilent

; Uninstall removes application files only. Recordings, settings and driver backups stay in user data folders.
; No startup entry, security policy change, MIDI file association or automatic driver change is created.
