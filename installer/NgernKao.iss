; NgernKao-Setup: one installer for the three programs of NgernKao (เงินเข้า).
; Built by .github/workflows/build.yml:
;   ISCC /DMyVersion=x.y.z /DNumVersion=x.y.z /DSrc=<folder with the three published exes> installer\NgernKao.iss
; The receiving accounts, the PIN lock, the logs and the server's data are in
; %ProgramData% and stay when the program is uninstalled or installed again.

#ifndef MyVersion
  #define MyVersion "0.0.0"
#endif
#ifndef NumVersion
  #define NumVersion "0.0.0"
#endif
#ifndef Src
  #define Src "..\out"
#endif

[Setup]
AppId={{6B0C2F7E-5E3A-4E44-9C9B-8D1A9F3C2E41}
AppName=NgernKao (เงินเข้า)
AppVersion={#MyVersion}
AppVerName=NgernKao (เงินเข้า) {#MyVersion}
AppPublisher=NgernKao contributors
AppPublisherURL=https://github.com/wongzaputt/ngernkao
AppSupportURL=https://github.com/wongzaputt/ngernkao/issues
AppUpdatesURL=https://github.com/wongzaputt/ngernkao/releases
DefaultDirName={autopf}\NgernKao
DefaultGroupName=NgernKao (เงินเข้า)
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
LicenseFile=..\LICENSE
InfoBeforeFile=before-install.txt
OutputDir=..\publish
OutputBaseFilename=NgernKao-Setup-{#MyVersion}
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
; A running copy is closed before its exe is replaced, and started again at the end.
CloseApplications=force
RestartApplications=no
UninstallDisplayName=NgernKao (เงินเข้า)
UninstallDisplayIcon={app}\NgernKao.exe
VersionInfoVersion={#NumVersion}
VersionInfoDescription=NgernKao (เงินเข้า) Setup

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"

[Types]
Name: "single";  Description: "ร้านที่มีคอมเครื่องเดียว (NgernKao)"
Name: "cashier"; Description: "เครื่องแคชเชียร์ ของร้านที่ใช้เครื่องเจ้าของ (NgernKaoClient)"
Name: "owner";   Description: "เครื่องเจ้าของ (NgernKaoServer)"
Name: "ownersell"; Description: "เครื่องเจ้าของที่ขายของใน Express ด้วย (NgernKaoServer + NgernKaoClient)"

[Components]
Name: "single";        Description: "NgernKao — ร้านที่มีคอมเครื่องเดียว บัญชีล็อกด้วย PIN";                     Types: single;  Flags: exclusive
Name: "client";        Description: "NgernKaoClient — เครื่องแคชเชียร์ ขอ QR จากเครื่องเจ้าของ";                   Types: cashier; Flags: exclusive
Name: "server";        Description: "NgernKaoServer — เครื่องเจ้าของ เก็บบัญชี จับคู่เครื่อง และบันทึก QR";        Types: owner ownersell; Flags: exclusive
Name: "server\client"; Description: "NgernKaoClient ในเครื่องเจ้าของ (เครื่องเจ้าของขายของใน Express ด้วย)";        Types: ownersell; Flags: dontinheritcheck

[Tasks]
Name: "autostart";   Description: "เปิดโปรแกรมเองเมื่อเข้า Windows (ทุก user ในเครื่องนี้)"
Name: "desktopicon"; Description: "สร้างไอคอนบน Desktop"; Flags: unchecked
Name: "tabletport";  Description: "เปิดพอร์ต 8765 ใน Windows Firewall สำหรับแท็บเล็ตจอลูกค้า"; Components: single; Flags: unchecked
Name: "serverport";  Description: "เปิดพอร์ต 8766 ใน Windows Firewall ให้เครื่องแคชเชียร์และแท็บเล็ตเชื่อมต่อได้"; Components: server

[Files]
Source: "{#Src}\NgernKao.exe";       DestDir: "{app}"; Components: single;                Flags: ignoreversion
Source: "{#Src}\NgernKaoClient.exe"; DestDir: "{app}"; Components: client or server\client; Flags: ignoreversion
Source: "{#Src}\NgernKaoServer.exe"; DestDir: "{app}"; Components: server;                Flags: ignoreversion
Source: "..\LICENSE";                DestDir: "{app}"; DestName: "LICENSE.txt"

; An exe of a role this PC no longer has (e.g. changed from one PC to a cashier PC).
[InstallDelete]
Type: files; Name: "{app}\NgernKao.exe";       Components: not single
Type: files; Name: "{app}\NgernKaoClient.exe"; Components: not (client or server\client)
Type: files; Name: "{app}\NgernKaoServer.exe"; Components: not server

[Icons]
Name: "{group}\เงินเข้า";                    Filename: "{app}\NgernKao.exe";       Components: single
Name: "{group}\เงินเข้า เครื่องแคชเชียร์";   Filename: "{app}\NgernKaoClient.exe"; Components: client or server\client
Name: "{group}\เงินเข้า เครื่องเจ้าของ";     Filename: "{app}\NgernKaoServer.exe"; Components: server
Name: "{group}\หน้าผู้ดูแล (เครื่องเจ้าของ)"; Filename: "http://localhost:8766/admin"; Components: server
Name: "{group}\ถอนการติดตั้ง";               Filename: "{uninstallexe}"
Name: "{autodesktop}\เงินเข้า";                  Filename: "{app}\NgernKao.exe";       Components: single;                Tasks: desktopicon
Name: "{autodesktop}\เงินเข้า เครื่องแคชเชียร์"; Filename: "{app}\NgernKaoClient.exe"; Components: client or server\client; Tasks: desktopicon
Name: "{autodesktop}\เงินเข้า เครื่องเจ้าของ";   Filename: "{app}\NgernKaoServer.exe"; Components: server;                Tasks: desktopicon

[Registry]
; Start with Windows, for every user of this PC.
Root: HKLM; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "NgernKao";       ValueData: """{app}\NgernKao.exe""";       Components: single;                Tasks: autostart; Flags: uninsdeletevalue
Root: HKLM; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "NgernKaoClient"; ValueData: """{app}\NgernKaoClient.exe"""; Components: client or server\client; Tasks: autostart; Flags: uninsdeletevalue
Root: HKLM; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "NgernKaoServer"; ValueData: """{app}\NgernKaoServer.exe"""; Components: server;                Tasks: autostart; Flags: uninsdeletevalue
; Before 0.4 each program set its own per-user entry for an exe put anywhere: removed for the user running Setup
; (the programs remove it for the other users when they start).
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueName: "NgernKao";       Flags: deletevalue dontcreatekey
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueName: "NgernKaoClient"; Flags: deletevalue dontcreatekey
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueName: "NgernKaoServer"; Flags: deletevalue dontcreatekey

[Run]
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""NgernKaoServer"""; Flags: runhidden waituntilterminated; Components: server; Tasks: serverport
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall add rule name=""NgernKaoServer"" dir=in action=allow protocol=TCP localport=8766 profile=private,domain program=""{app}\NgernKaoServer.exe"""; Flags: runhidden waituntilterminated; Components: server; Tasks: serverport; StatusMsg: "เปิดพอร์ต 8766 ใน Windows Firewall..."
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""NgernKao tablet"""; Flags: runhidden waituntilterminated; Components: single; Tasks: tabletport
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall add rule name=""NgernKao tablet"" dir=in action=allow protocol=TCP localport=8765 profile=private,domain program=""{app}\NgernKao.exe"""; Flags: runhidden waituntilterminated; Components: single; Tasks: tabletport; StatusMsg: "เปิดพอร์ต 8765 ใน Windows Firewall..."
Filename: "{app}\NgernKaoServer.exe"; Description: "เปิด NgernKaoServer (หน้าผู้ดูแลจะเปิดในเบราว์เซอร์)"; Components: server; Flags: postinstall nowait skipifsilent runasoriginaluser
Filename: "{app}\NgernKaoClient.exe"; Description: "เปิด NgernKaoClient";                                  Components: client or server\client; Flags: postinstall nowait skipifsilent runasoriginaluser
Filename: "{app}\NgernKao.exe";       Description: "เปิด NgernKao";                                        Components: single; Flags: postinstall nowait skipifsilent runasoriginaluser

[UninstallRun]
Filename: "{sys}\taskkill.exe"; Parameters: "/F /IM NgernKao.exe";       Flags: runhidden; RunOnceId: "KillNgernKao"
Filename: "{sys}\taskkill.exe"; Parameters: "/F /IM NgernKaoClient.exe"; Flags: runhidden; RunOnceId: "KillClient"
Filename: "{sys}\taskkill.exe"; Parameters: "/F /IM NgernKaoServer.exe"; Flags: runhidden; RunOnceId: "KillServer"
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""NgernKaoServer""";  Flags: runhidden; RunOnceId: "FwServer"
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""NgernKao tablet"""; Flags: runhidden; RunOnceId: "FwTablet"

[Messages]
SelectComponentsLabel2=เลือกว่าเครื่องนี้เป็นเครื่องแบบไหน (ช่องด้านบน) แล้วกด Next
ComponentsDiskSpaceMBLabel=

[Code]
// A cashier PC and the one-PC program use the same hotkey (Ctrl+Alt+Q): never both.
function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;
  if (CurPageID = wpSelectComponents) and WizardIsComponentSelected('single') and
     (WizardIsComponentSelected('client') or WizardIsComponentSelected('server\client')) then
  begin
    MsgBox('เลือก NgernKao (เครื่องเดียว) คู่กับ NgernKaoClient ในเครื่องเดียวกันไม่ได้ เพราะใช้ปุ่ม Ctrl+Alt+Q เดียวกัน', mbError, MB_OK);
    Result := False;
  end;
end;
