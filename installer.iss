[Setup]
AppName=Wander
AppVersion=0.1.0
DefaultDirName={autopf}\Wander
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=dist
OutputBaseFilename=WanderSetup
Compression=lzma2
SolidCompression=yes

[Files]
Source: "publish\*"; DestDir: "{app}"; Flags: recursesubdirs ignoreversion

[Icons]
Name: "{autoprograms}\Wander"; Filename: "{app}\Wander.exe"
Name: "{autodesktop}\Wander"; Filename: "{app}\Wander.exe"

[Run]
Filename: "{app}\Wander.exe"; Description: "Open Wander"; Flags: nowait postinstall skipifsilent
