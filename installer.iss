; =====================================================================
; NexusTerm - Inno Setup Script
; =====================================================================

#ifndef MyAppVersion
#define MyAppVersion GetStringFileInfo("src\Presentation\bin\Release\net8.0-windows\win-x64\NexusTerm.exe", "ProductVersion")
#endif
#define PlusPos Pos("+", MyAppVersion)
#if PlusPos > 0
#define MyAppVersionClean Copy(MyAppVersion, 1, PlusPos - 1)
#else
#define MyAppVersionClean MyAppVersion
#endif

[Setup]
AppId={{D3FA7F52-3E89-4D88-97F7-C1E9A4B8F32C}
AppName=NexusTerm
AppVerName=NexusTerm
AppVersion={#MyAppVersion}
AppPublisher=B.O
DefaultDirName={autopf}\NexusTerm
DirExistsWarning=no
DefaultGroupName=NexusTerm
AllowNoIcons=yes
; Options de compression
Compression=lzma2/max
SolidCompression=yes
; Sortie de l'installable
OutputDir=dist
OutputBaseFilename=NexusTerm_Setup_v{#MyAppVersionClean}
SetupIconFile=src\Presentation\Resources\Icons\icon.ico
WizardImageFile=src\Presentation\Resources\Icons\wizard-large.bmp
WizardSmallImageFile=src\Presentation\Resources\Icons\wizard-small.bmp
VersionInfoCompany=B.O
VersionInfoDescription=NexusTerm Installer
VersionInfoVersion={#MyAppVersionClean}
UninstallDisplayIcon={app}\NexusTerm.exe
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
WizardStyle=modern
ChangesAssociations=yes

[Languages]
Name: "french"; MessagesFile: "compiler:Languages\French.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
; Source de la build Release framework-dependent + installateur .NET 8 exécuté uniquement si NeedsDotNet8() est vrai
Source: "src\Presentation\bin\Release\net8.0-windows\win-x64\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "src\Presentation\Resources\Icons\ntbx.ico"; DestDir: "{app}"; Flags: ignoreversion
Source: "prerequisites\windowsdesktop-runtime-8-win-x64.exe"; DestDir: "{tmp}"; Flags: deleteafterinstall; Check: NeedsDotNet8

[Registry]
; Association du format de sauvegarde .ntbx avec NexusTerm
Root: HKA; Subkey: "Software\Classes\.ntbx"; ValueType: string; ValueName: ""; ValueData: "NexusTerm.Backup"; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\NexusTerm.Backup"; ValueType: string; ValueName: ""; ValueData: "Sauvegarde NexusTerm"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\NexusTerm.Backup\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: "{app}\ntbx.ico,0"
Root: HKA; Subkey: "Software\Classes\NexusTerm.Backup\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\NexusTerm.exe"" ""%1"""

[Icons]
Name: "{group}\NexusTerm"; Filename: "{app}\NexusTerm.exe"
Name: "{group}\{cm:UninstallProgram,NexusTerm}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\NexusTerm"; Filename: "{app}\NexusTerm.exe"; Tasks: desktopicon

[UninstallDelete]
Type: filesandordirs; Name: "{app}"

[Run]
Filename: "{tmp}\windowsdesktop-runtime-8-win-x64.exe"; Parameters: "/install /quiet /norestart"; StatusMsg: "Installation de .NET 8 Desktop Runtime..."; Flags: waituntilterminated; Check: NeedsDotNet8
Description: "{cm:LaunchProgram,NexusTerm}"; Filename: "{app}\NexusTerm.exe"; Flags: nowait postinstall

[Code]
function NeedsDotNet8(): Boolean;
var
  FindRec: TFindRec;
  DotNetDir: String;
begin
  Result := True;
  DotNetDir := ExpandConstant('{pf64}\dotnet\shared\Microsoft.WindowsDesktop.App');
  if DirExists(DotNetDir) and FindFirst(DotNetDir + '\8.*', FindRec) then
  begin
    Result := False;
    FindClose(FindRec);
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  DataDir: String;
begin
  if (CurUninstallStep = usPostUninstall) and (not UninstallSilent) then
  begin
    DataDir := ExpandConstant('{localappdata}\NexusTerm');
    if DirExists(DataDir) then
    begin
      if MsgBox('NexusTerm a été désinstallé.' + #13#10 + #13#10 +
                'Souhaitez-vous également supprimer vos données personnelles (sessions, identifiants, paramètres) ?' + #13#10 +
                'Cliquez sur Non pour les conserver en vue d''une future réinstallation.',
                mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
      begin
        DelTree(DataDir, True, True, True);
      end;
    end;
  end;
end;
