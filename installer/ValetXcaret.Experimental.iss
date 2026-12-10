[Setup]
AppId={{7B4CB9DE-AC6D-4AAB-85E8-429CA8ECEB35}
AppName=Valet Xcaret Arte Local Experimental
AppVersion=0.5.5
DefaultDirName={localappdata}\Programs\ValetXcaretExperimental
DefaultGroupName=Valet Xcaret Arte Local Experimental
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\dist
OutputBaseFilename=ValetXcaret-Experimental-Setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
UninstallDisplayIcon={app}\ValetXcaret.exe
CloseApplications=yes
RestartApplications=no
DisableProgramGroupPage=yes
#ifndef ValetInstallerTest
SignTool=Valet
SignedUninstaller=yes
#endif

[Languages]
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"

[Tasks]
Name: "desktopicon"; Description: "Crear un acceso directo en el escritorio"; Flags: unchecked

[Files]
Source: "..\publish\ValetXcaret.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\Valet Xcaret Arte Local Experimental"; Filename: "{app}\ValetXcaret.exe"
Name: "{autodesktop}\Valet Xcaret Arte Local Experimental"; Filename: "{app}\ValetXcaret.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\ValetXcaret.exe"; Description: "Abrir Valet Xcaret Arte Local Experimental"; Flags: nowait postinstall skipifsilent
