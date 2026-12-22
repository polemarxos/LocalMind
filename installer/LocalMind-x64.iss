; Inno Setup for LocalMind.
; At the start it asks: install only for me (no administrator, in %LOCALAPPDATA%\Programs, the default)
; or for all users (administrator, in Program Files). Command line: /CURRENTUSER or /ALLUSERS.
; The app updates itself by replacing its files in this folder (it downloads the portable release file
; by its exact name, never the Setup), so in an all-users install the folder is made writable for users.
#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\dist\app"
#endif

[Setup]
AppId={{CAE17D46-F54D-54D2-9F38-8A30E1E4A00F}
AppName=LocalMind
AppVersion={#AppVersion}
AppVerName=LocalMind {#AppVersion}
AppPublisher=polemarxos
AppPublisherURL=https://polemarxos.github.io/app/localmind/
AppSupportURL=https://github.com/polemarxos/LocalMind/issues
DefaultDirName={autopf}\LocalMind
DefaultGroupName=LocalMind
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog commandline
UsePreviousPrivileges=yes
OutputDir=..\dist
OutputBaseFilename=LocalMind-x64-Setup-{#AppVersion}
SetupIconFile=..\src\LocalMind\app.ico
UninstallDisplayIcon={app}\LocalMind.exe
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
CloseApplications=yes
RestartApplications=no

[Languages]
#if FileExists(CompilerPath + "Languages\Unofficial\Greek.isl")
Name: "greek"; MessagesFile: "compiler:Languages\Unofficial\Greek.isl"
#elif FileExists(CompilerPath + "Languages\Greek.isl")
Name: "greek"; MessagesFile: "compiler:Languages\Greek.isl"
#endif
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Dirs]
; Self-update writes here, also in an all-users install.
Name: "{app}"; Permissions: users-modify

[Files]
Source: "{#SourceDir}\LocalMind.exe"; DestDir: "{app}"; Flags: ignoreversion

[UninstallDelete]
; Files the app made itself (update leftovers, downloaded tools, settings, logs)
Type: files; Name: "{app}\LocalMind*.old*"
Type: files; Name: "{app}\*.old.exe"
Type: filesandordirs; Name: "{app}\Engine"
Type: filesandordirs; Name: "{app}\LocalMind.exe.WebView2"

[Icons]
Name: "{group}\LocalMind"; Filename: "{app}\LocalMind.exe"
Name: "{group}\{cm:UninstallProgram,LocalMind}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\LocalMind"; Filename: "{app}\LocalMind.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\LocalMind.exe"; Description: "{cm:LaunchProgram,LocalMind}"; Flags: nowait postinstall skipifsilent shellexec

[Code]
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if (CurUninstallStep = usUninstall) and not UninstallSilent then
    if MsgBox('Να σβηστούν και τα δεδομένα σου (Models, Data, Outputs);' + #13#10 +
              'Delete your data too (Models, Data, Outputs)?' + #13#10#13#10 +
              'Όχι / No = μένουν στον φάκελο για επόμενη εγκατάσταση. They stay for a later install.',
              mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
    begin
      DelTree(ExpandConstant('{app}\Models'), True, True, True);
      DelTree(ExpandConstant('{app}\Data'), True, True, True);
      DelTree(ExpandConstant('{app}\Outputs'), True, True, True);
    end;
end;
