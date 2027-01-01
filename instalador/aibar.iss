; Instalador do AIBar (Inno Setup 6.6 ou mais novo).
; Instala so para o usuario atual, sem pedir administrador.
#ifndef Versao
  #define Versao "0.0.0"
#endif
#define ChaveRun "Software\Microsoft\Windows\CurrentVersion\Run"

[Setup]
AppId={{6B0E0B5C-3C0B-4E0B-9B1D-5A1BA2F0A7C1}
AppName=AIBar
AppVersion={#Versao}
AppVerName=AIBar {#Versao}
AppPublisher=suethttps
AppPublisherURL=https://github.com/suethttps/AIbar
AppSupportURL=https://github.com/suethttps/AIbar/issues
VersionInfoVersion={#Versao}
DefaultDirName={autopf}\AIBar
PrivilegesRequired=lowest
MinVersion=10.0
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableReadyPage=yes
CloseApplications=no
WizardStyle=modern dynamic
WizardImageFile=lateral.bmp
WizardSmallImageFile=topo.bmp
SetupIconFile=aibar.ico
UninstallDisplayIcon={app}\AIBar.exe
UninstallDisplayName=AIBar
OutputDir=saida
OutputBaseFilename=AIBar-Setup
Compression=lzma2
SolidCompression=yes

[Languages]
Name: "ptbr"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"

[Tasks]
Name: "iniciar"; Description: "Iniciar o AIBar com o Windows"

[Files]
Source: "..\AIBar.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\AIBar"; Filename: "{app}\AIBar.exe"

[Registry]
; Mesmo valor que o menu "Iniciar com o Windows" do proprio app usa.
Root: HKCU; Subkey: "{#ChaveRun}"; ValueType: string; ValueName: "AIBar"; ValueData: """{app}\AIBar.exe"""; Tasks: iniciar
Root: HKCU; Subkey: "{#ChaveRun}"; ValueType: none; ValueName: "AIBar"; Flags: deletevalue; Tasks: not iniciar

[Run]
Filename: "{app}\AIBar.exe"; Description: "Abrir o AIBar agora"; Flags: nowait postinstall skipifsilent

[Code]
// O app fica na bandeja, sem janela para fechar: encerra antes de trocar ou apagar o .exe.
procedure FecharAIBar;
var
  Codigo: Integer;
begin
  if Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM AIBar.exe', '', SW_HIDE, ewWaitUntilTerminated, Codigo) and (Codigo = 0) then
    Sleep(800);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  FecharAIBar;
  Result := '';
end;

procedure CurUninstallStepChanged(Passo: TUninstallStep);
begin
  if Passo = usUninstall then
  begin
    FecharAIBar;
    RegDeleteValue(HKEY_CURRENT_USER, '{#ChaveRun}', 'AIBar');
  end;
end;
