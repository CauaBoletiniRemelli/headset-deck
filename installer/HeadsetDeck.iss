; Instalador do Headset Deck (Inno Setup 6).
; Gerar: build.ps1 na raiz do repositório, ou
;   ISCC.exe /DAppVersion=0.1.0 installer\HeadsetDeck.iss
; Espera o executável já publicado em artifacts\publish\HeadsetDeck.exe.

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#define AppName "Headset Deck"
#define AppExe "HeadsetDeck.exe"

[Setup]
; Identificador fixo: é o que faz uma versão nova substituir a anterior. Não mude.
AppId={{0E5381D4-FDA4-43A1-9C0F-58402289D6DC}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=Cauã Boletini Remelli
AppCopyright=Copyright © 2026 Cauã Boletini Remelli
AppComments=Configurador gratuito e de código aberto para headsets H2015 Pro e compatíveis. Projeto não oficial.
VersionInfoVersion={#AppVersion}

; A pessoa escolhe a pasta de instalação.
DefaultDirName={autopf}\{#AppName}
DisableDirPage=no
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes

; Permite instalar só para o usuário atual, sem pedir administrador.
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog

ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763

LicenseFile=..\LICENSE
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
OutputDir=..\artifacts
OutputBaseFilename=HeadsetDeck-{#AppVersion}-Setup
Compression=lzma2/ultra64
SolidCompression=yes
SetupIconFile=..\assets\HeadsetDeck.ico
WizardStyle=modern
CloseApplications=yes

[Languages]
Name: "ptbr"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "..\artifacts\publish\{#AppExe}"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Registry]
; "Iniciar com o Windows" é gravado pelo próprio app. Só garante que a desinstalação o remova.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueName: "HeadsetDeck"; ValueType: none; Flags: uninsdeletevalue dontcreatekey

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent
