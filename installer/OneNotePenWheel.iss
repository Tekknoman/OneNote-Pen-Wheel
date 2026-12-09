#ifndef AppVersion
  #error Supply the release version with /DAppVersion=x.y.z.
#endif
#ifndef PayloadDir
  #error Supply the self-contained publish directory with /DPayloadDir.
#endif

[Setup]
AppId={{C8961189-E2D2-4D12-8204-A17CBAB22E0B}
AppName=OneNote Pen Wheel
AppVersion={#AppVersion}
AppPublisher=Tekknoman
AppPublisherURL=https://github.com/Tekknoman/OneNote-Pen-Wheel
AppSupportURL=https://github.com/Tekknoman/OneNote-Pen-Wheel/issues
DefaultDirName={localappdata}\Programs\OneNote Pen Wheel
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
UninstallDisplayIcon={app}\OneNotePenWheel.exe
SetupIconFile=..\source\PenWheel.ico
LicenseFile=..\LICENSE
OutputDir=..\artifacts\installer
OutputBaseFilename=OneNotePenWheel-{#AppVersion}-win-x64-setup
WizardStyle=modern
SolidCompression=yes
CloseApplications=yes
RestartApplications=no

[Files]
Source: "{#PayloadDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{userprograms}\OneNote Pen Wheel"; Filename: "{app}\OneNotePenWheel.exe"

[Run]
Filename: "{app}\OneNotePenWheel.exe"; Description: "Launch OneNote Pen Wheel"; Flags: postinstall nowait skipifsilent
