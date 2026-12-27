; Materialmanager Setup (Inno Setup 6): iscc /DAppVersion=X.Y.Z /DSourceDir=..\publish installer\Materialmanager.iss
; Installation nur für das eigene Konto (%LOCALAPPDATA%\Programs), ohne Adminrechte: die App tauscht beim Update
; ihre EXE selbst aus und braucht dafür Schreibrecht im Programmordner. AppId nie ändern (Updates).

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\publish"
#endif
#define AppName "Materialmanager"
#define AppExe "Materialmanager.exe"
#define RepoUrl "https://github.com/Hiarni/Materialmanager"

[Setup]
AppId={{ABC32CDF-0B4E-4544-AD56-6405CECEA11C}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=Hiarni
AppPublisherURL=https://github.com/Hiarni
AppSupportURL={#RepoUrl}/issues
AppUpdatesURL={#RepoUrl}/releases
AppCopyright=Copyright (c) 2026 Hiarni
VersionInfoVersion={#AppVersion}
VersionInfoProductVersion={#AppVersion}
VersionInfoProductName={#AppName}
VersionInfoDescription={#AppName} Setup
VersionInfoCompany=Hiarni
; Keine Auswahl „Für alle Benutzer“: unter Programme dürfte die App ihre EXE beim Update nicht tauschen
PrivilegesRequired=lowest
DefaultDirName={autopf}\{#AppName}
DisableProgramGroupPage=yes
DisableDirPage=auto
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.22000
WizardStyle=modern
WizardImageFile=installerWizard.bmp
WizardSmallImageFile=installerWizardSmall.bmp
SetupIconFile=..\src\Materialmanager\app.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
LicenseFile=..\LICENSE
OutputDir=..\setup-out
OutputBaseFilename=Materialmanager-Setup
Compression=lzma2/max
SolidCompression=yes
; Läuft der Materialmanager (auch nur im Infobereich), bittet das Setup, ihn zu beenden: so sind seine Daten sicher gespeichert
AppMutex=Materialmanager.SingleInstance.7d1f
CloseApplications=force
RestartApplications=no
ShowLanguageDialog=auto
LanguageDetectionMethod=uilanguage

[Languages]
Name: "de"; MessagesFile: "compiler:Languages\German.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#SourceDir}\{#AppExe}"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\LICENSE.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\THIRD-PARTY-NOTICES.txt"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent

[Registry]
; Start mit Windows setzt die App selbst; bei der Deinstallation den Eintrag entfernen
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "{#AppName}"; Flags: uninsdeletevalue

[UninstallDelete]
; Reste eines Updates aus der App (AppUpdate.cs) und das entpackte ffmpeg (Ffmpeg.cs); Bestand und Einstellungen bleiben
Type: files; Name: "{app}\{#AppExe}.old"
Type: files; Name: "{app}\{#AppExe}.new"
Type: files; Name: "{app}\.mm-update-*"
Type: filesandordirs; Name: "{localappdata}\Materialmanager\ffmpeg"
