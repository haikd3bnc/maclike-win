; Bộ cài MacLike - build bằng Inno Setup 6
#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#ifndef PublishDir
  #define PublishDir "..\publish"
#endif

[Setup]
AppId={{B6E3B4E2-6A61-4C3B-9C1E-4D6A4C1A7A11}
AppName=MacLike
AppVersion={#AppVersion}
AppPublisher=haikd3bnc
AppPublisherURL=https://github.com/haikd3bnc/maclike-win
DefaultDirName={localappdata}\Programs\MacLike
DefaultGroupName=MacLike
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
OutputDir=..\dist
OutputBaseFilename=MacLikeSetup
SetupIconFile=..\src\MacLike\Assets\app.ico
UninstallDisplayIcon={app}\MacLike.exe
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
CloseApplications=force

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Tạo biểu tượng trên màn hình nền"; GroupDescription: "Tuỳ chọn:"

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\MacLike"; Filename: "{app}\MacLike.exe"
Name: "{group}\Gỡ cài đặt MacLike"; Filename: "{uninstallexe}"
Name: "{userdesktop}\MacLike"; Filename: "{app}\MacLike.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\MacLike.exe"; Description: "Chạy MacLike ngay"; Flags: nowait postinstall skipifsilent

[UninstallRun]
; Đóng MacLike trước khi gỡ (MacLike tự hiện lại taskbar khi thoát)
Filename: "{cmd}"; Parameters: "/C taskkill /IM MacLike.exe /F"; Flags: runhidden; RunOnceId: "KillMacLike"
; Trả lại taskbar Windows như cũ
Filename: "{app}\MacLike.exe"; Parameters: "--restore"; Flags: runhidden waituntilterminated; RunOnceId: "RestoreTaskbar"

[UninstallDelete]
Type: filesandordirs; Name: "{userappdata}\MacLike"

[Registry]
; Gỡ mục tự khởi động khi gỡ cài đặt
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "MacLike"; Flags: uninsdeletevalue dontcreatekey
