; =====================================================================
; NexusTerm - Inno Setup Script
; =====================================================================

#define MyAppVersion "1.0.0"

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
OutputBaseFilename=NexusTerm_Setup_v{#MyAppVersion}
SetupIconFile=src\Presentation\Resources\Icons\icon.ico
WizardImageFile=src\Presentation\Resources\Icons\wizard-large.bmp
WizardSmallImageFile=src\Presentation\Resources\Icons\wizard-small.bmp
VersionInfoCompany=B.O
VersionInfoDescription=NexusTerm Installer
VersionInfoVersion={#MyAppVersion}.0
UninstallDisplayIcon={app}\NexusTerm.exe
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
WizardStyle=modern

[Languages]
Name: "french"; MessagesFile: "compiler:Languages\French.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
; Source de la build Release framework-dependent + runtime .NET 8 embarqué
Source: "src\Presentation\bin\Release\net8.0-windows\win-x64\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "prerequisites\windowsdesktop-runtime-8-win-x64.exe"; DestDir: "{tmp}"; Flags: deleteafterinstall; Check: NeedsDotNet8

[Icons]
Name: "{group}\NexusTerm"; Filename: "{app}\NexusTerm.exe"
Name: "{group}\{cm:UninstallProgram,NexusTerm}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\NexusTerm"; Filename: "{app}\NexusTerm.exe"; Tasks: desktopicon

[UninstallDelete]
Type: filesandordirs; Name: "{app}"

[Run]
Filename: "{tmp}\windowsdesktop-runtime-8-win-x64.exe"; Parameters: "/install /quiet /norestart"; StatusMsg: "Installation de .NET 8 Desktop Runtime..."; Flags: waituntilterminated; Check: NeedsDotNet8
Description: "{cm:LaunchProgram,NexusTerm}"; Filename: "{app}\NexusTerm.exe"; Flags: nowait postinstall skipifsilent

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

var
  DeleteUserData: Boolean;

function InitializeUninstall(): Boolean;
var
  Form: TSetupForm;
  PromptLabel: TNewStaticText;
  KeepDataCheckBox: TNewCheckBox;
  YesButton, NoButton: TNewButton;
begin
  DeleteUserData := False;
  Result := True;

  if UninstallSilent then
    Exit;

  Form := CreateCustomForm(ScaleX(500), ScaleY(145), False, False);
  try
    Form.Caption := 'Désinstallation - NexusTerm';
    Form.Position := poScreenCenter;

    PromptLabel := TNewStaticText.Create(Form);
    PromptLabel.Parent := Form;
    PromptLabel.Left := ScaleX(20);
    PromptLabel.Top := ScaleY(18);
    PromptLabel.Width := ScaleX(460);
    PromptLabel.Caption := 'Voulez-vous vraiment désinstaller complètement NexusTerm ainsi que tous ses composants ?';
    PromptLabel.WordWrap := True;

    KeepDataCheckBox := TNewCheckBox.Create(Form);
    KeepDataCheckBox.Parent := Form;
    KeepDataCheckBox.Left := ScaleX(20);
    KeepDataCheckBox.Top := ScaleY(60);
    KeepDataCheckBox.Width := ScaleX(460);
    KeepDataCheckBox.Height := ScaleY(24);
    KeepDataCheckBox.Caption := 'Conserver mes données personnelles (sessions, identifiants, paramètres)';
    KeepDataCheckBox.Checked := True;

    YesButton := TNewButton.Create(Form);
    YesButton.Parent := Form;
    YesButton.Left := ScaleX(308);
    YesButton.Top := ScaleY(102);
    YesButton.Width := ScaleX(80);
    YesButton.Height := ScaleY(26);
    YesButton.Caption := 'Oui';
    YesButton.ModalResult := mrYes;

    NoButton := TNewButton.Create(Form);
    NoButton.Parent := Form;
    NoButton.Left := ScaleX(400);
    NoButton.Top := ScaleY(102);
    NoButton.Width := ScaleX(80);
    NoButton.Height := ScaleY(26);
    NoButton.Caption := 'Non';
    NoButton.ModalResult := mrNo;
    NoButton.Default := True;
    NoButton.Cancel := True;

    if Form.ShowModal() = mrYes then
    begin
      Result := True;
      DeleteUserData := not KeepDataCheckBox.Checked;
    end
    else
    begin
      Result := False;
    end;
  finally
    Form.Free();
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  DataDir: String;
begin
  if (CurUninstallStep = usPostUninstall) and DeleteUserData then
  begin
    DataDir := ExpandConstant('{localappdata}\NexusTerm');
    if DirExists(DataDir) then
    begin
      DelTree(DataDir, True, True, True);
    end;
  end;
end;
