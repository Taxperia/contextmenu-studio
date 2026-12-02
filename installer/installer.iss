; ContextMenu Studio — Inno Setup installer script
; Build: ISCC /DAppVersion=1.0.0 /DSourceDir=..\publish\x64 installer\installer.iss

#define AppName "ContextMenu Studio"
#define AppPublisher "ContextMenu Studio Contributors"
#define AppExe "ContextMenuStudio.exe"
#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\publish\x64"
#endif

[Setup]
AppId={{8A6B2C41-53D7-4E2A-9F0C-CMSTUDIO1000}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher={#AppPublisher}
DefaultDirName={autopf}\ContextMenu Studio
; Per-user install is the default when the machine dir is not writable
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
OutputDir=output
OutputBaseFilename=ContextMenuStudio-{#AppVersion}-x64-setup
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
UninstallDisplayIcon={app}\{#AppExe}
SetupIconFile=..\src\ContextMenuStudio.App\Assets\app.ico
MinVersion=6.2

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "turkish"; MessagesFile: "compiler:Languages\Turkish.isl"
Name: "german"; MessagesFile: "compiler:Languages\German.isl"
Name: "french"; MessagesFile: "compiler:Languages\French.isl"
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked
Name: "keepdata"; Description: "Keep my custom menu items and backups when uninstalling"; GroupDescription: "Data:"; Flags: checkedonce

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[UninstallDelete]
; The app data folder (backups, settings DB, logs) is intentionally NOT deleted here.
; The keepdata task choice is recorded below; Explorer registrations created by the
; user are removed by the uninstaller helper only when the user opts in.

[Code]
const
  RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';

// Deletes cms_* verb keys under one flat user-classes root.
procedure CleanRoot(ShellRoot: String);
var
  SubKeys: array of String;
  J: Integer;
begin
  if RegGetSubkeyNames(HKEY_CURRENT_USER, ShellRoot, SubKeys) then
    for J := 0 to GetArrayLength(SubKeys) - 1 do
      if Pos('cms_', LowerCase(SubKeys[J])) = 1 then
        RegDeleteKeyIncludingSubkeys(HKEY_CURRENT_USER, ShellRoot + '\' + SubKeys[J]);
end;

// Sweeps every documented root where ContextMenu Studio registers custom verbs.
// Only app created keys (cms_ prefix) are removed; nothing else is touched.
procedure RemoveAppVerbs;
var
  Extensions: array of String;
  J: Integer;
begin
  CleanRoot('Software\Classes\*\shell');
  CleanRoot('Software\Classes\AllFilesystemObjects\shell');
  CleanRoot('Software\Classes\Directory\shell');
  CleanRoot('Software\Classes\Directory\Background\shell');
  CleanRoot('Software\Classes\Drive\shell');
  CleanRoot('Software\Classes\CLSID\{20D04FE0-3AEA-1069-A2D8-08002B30309D}\shell');
  CleanRoot('Software\Classes\CLSID\{645FF040-5081-101B-9F08-00AA002F954E}\shell');

  if RegGetSubkeyNames(HKEY_CURRENT_USER, 'Software\Classes\SystemFileAssociations', Extensions) then
    for J := 0 to GetArrayLength(Extensions) - 1 do
      CleanRoot('Software\Classes\SystemFileAssociations\' + Extensions[J] + '\shell');
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Answer: Integer;
begin
  if CurUninstallStep = usUninstall then
  begin
    // Remove the startup entry we may have created.
    RegDeleteValue(HKEY_CURRENT_USER, RunKey, 'ContextMenuStudio');

    Answer := MsgBox(
      'Do you also want to remove menu items created with ContextMenu Studio?' + #13#10 +
      '(Your backups stay in %LOCALAPPDATA%\ContextMenuStudio either way.)',
      mbConfirmation, MB_YESNO);
    if Answer = IDYES then
      RemoveAppVerbs;

    if not IsTaskSelected('keepdata') then
    begin
      Answer := MsgBox('Also delete application data (settings, backups, logs)?', mbConfirmation, MB_YESNO);
      if Answer = IDYES then
        DelTree(ExpandConstant('{localappdata}\ContextMenuStudio'), True, True, True);
    end;
  end;
end;
