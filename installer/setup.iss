#ifndef AppVersion
  #error Build with scripts\build-release.ps1
#endif
[Setup]
SetupIconFile=..\src\MarkLite\MDLite.ico
AppId={{73208D8F-02FC-4818-AE96-008772986529}
AppName=MDLite
AppVersion={#AppVersion}
AppVerName=MDLite {#AppVersion}
VersionInfoVersion={#AppVersion}
DefaultDirName={localappdata}\Programs\MDLite
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
MinVersion=10.0
UninstallDisplayIcon={app}\MDLite.exe
UninstallDisplayName=MDLite
CloseApplications=yes
CloseApplicationsFilter=MarkLite.exe,MarkLite.dll,MDLite.exe,MDLite.dll,WebView2Loader.dll
RestartApplications=no
ChangesAssociations=yes
WizardStyle=modern
Compression=lzma2/fast
SolidCompression=yes
OutputDir=..\release\setup
OutputBaseFilename=MDLite-Setup-v{#AppVersion}

[Tasks]
Name: "desktopicon"; Description: "创建桌面快捷方式"; Flags: unchecked
Name: "associate"; Description: "将 MDLite 注册为 .md 文件的打开方式"; Flags: unchecked

[InstallDelete]
Type: files; Name: "{app}\MarkLite.exe"; Check: IsLegacyInstall
Type: files; Name: "{userprograms}\MarkLite.lnk"; Check: IsLegacyInstall
Type: files; Name: "{userdesktop}\MarkLite.lnk"; Check: IsLegacyInstall

[Files]
Source: "..\release\app\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{userprograms}\MDLite"; Filename: "{app}\MDLite.exe"
Name: "{userdesktop}\MDLite"; Filename: "{app}\MDLite.exe"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\RegisteredApplications"; ValueName: "MarkLite"; Flags: deletevalue; Check: IsLegacyInstall
Root: HKCU; Subkey: "Software\Classes\MarkLite.Document"; ValueType: string; ValueData: "Markdown 文档"; Flags: uninsdeletekey; Tasks: associate
Root: HKCU; Subkey: "Software\Classes\MarkLite.Document\DefaultIcon"; ValueType: string; ValueData: """{app}\MDLite.exe"",0"; Tasks: associate
Root: HKCU; Subkey: "Software\Classes\MarkLite.Document\shell\open\command"; ValueType: string; ValueData: """{app}\MDLite.exe"" ""%1"""; Tasks: associate
Root: HKCU; Subkey: "Software\Classes\.md\OpenWithProgids"; ValueType: string; ValueName: "MarkLite.Document"; ValueData: ""; Flags: uninsdeletevalue uninsdeletekeyifempty; Tasks: associate
Root: HKCU; Subkey: "Software\Classes\.md"; ValueType: string; ValueData: "MarkLite.Document"; Flags: createvalueifdoesntexist; Tasks: associate
Root: HKCU; Subkey: "Software\MDLite\Capabilities"; ValueType: string; ValueName: "ApplicationName"; ValueData: "MDLite"; Flags: uninsdeletekey; Tasks: associate
Root: HKCU; Subkey: "Software\MDLite\Capabilities"; ValueType: string; ValueName: "ApplicationDescription"; ValueData: "Markdown 阅读与编辑"; Tasks: associate
Root: HKCU; Subkey: "Software\MDLite\Capabilities\FileAssociations"; ValueType: string; ValueName: ".md"; ValueData: "MarkLite.Document"; Tasks: associate
Root: HKCU; Subkey: "Software\RegisteredApplications"; ValueType: string; ValueName: "MDLite"; ValueData: "Software\MDLite\Capabilities"; Flags: uninsdeletevalue; Tasks: associate

[Run]
Filename: "{app}\MDLite.exe"; Description: "启动 MDLite"; Flags: nowait postinstall skipifsilent

[Code]
function IsLegacyInstall: Boolean;
var
  OldPath: String;
begin
  Result := RegQueryStringValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{73208D8F-02FC-4818-AE96-008772986529}_is1', 'InstallLocation', OldPath) and
    (CompareText(RemoveBackslashUnlessRoot(OldPath), ExpandConstant('{app}')) = 0);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  if CheckForMutexes('Local\MarkLite.Unsaved') then
    Result := 'MDLite 有未保存的修改。请保存文档或关闭窗口后重试。';
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  ProgId, DataDir: String;
begin
  if CurUninstallStep <> usPostUninstall then exit;
  if RegQueryStringValue(HKCU, 'Software\Classes\.md', '', ProgId) and
     (ProgId = 'MarkLite.Document') then
    RegDeleteValue(HKCU, 'Software\Classes\.md', '');
  if UninstallSilent then exit;
  DataDir := ExpandConstant('{userappdata}\MarkLite');
  if DirExists(DataDir) and
     (MsgBox('是否保留 MDLite 历史记录、窗口设置和浏览器缓存？' + #13#10 +
       '选择“否”将删除这些数据，不会删除 Markdown 文档。', mbConfirmation, MB_YESNO) = IDNO) then
  begin
    DeleteFile(DataDir + '\history.json');
    DeleteFile(DataDir + '\settings.json');
    DelTree(DataDir + '\WebView2', True, True, True);
    RemoveDir(DataDir);
  end;
end;
