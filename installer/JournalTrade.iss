[Setup]
AppId={{A3C0B120-9D76-4C39-AE4A-8C1C8F7A9201}
AppName=Journal Trade
AppVersion=1.0.0
AppPublisher=Journal Trade
DefaultDirName={autopf}\Journal Trade
DefaultGroupName=Journal Trade
OutputDir=..\installer-output
OutputBaseFilename=JournalTrade-Setup-x64
Compression=lzma
SolidCompression=yes
WizardStyle=modern
ArchitecturesInstallIn64BitMode=x64
PrivilegesRequired=admin

[Files]
Source: "..\publish\*"; DestDir: "{app}"; Flags: recursesubdirs ignoreversion

[Icons]
Name: "{group}\Journal Trade"; Filename: "{app}\JournalTrade.exe"
Name: "{autodesktop}\Journal Trade"; Filename: "{app}\JournalTrade.exe"; Tasks: desktopicon

[Tasks]
Name: "desktopicon"; Description: "ایجاد میانبر روی دسکتاپ"; GroupDescription: "میانبرها:"
