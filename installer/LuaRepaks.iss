; =============================================================================
; LuaRepaks Windows Setup Wizard (Inno Setup 6.7+)
; Installs LuaRepaks as a native Windows application, automatically detects and
; installs missing prerequisites (.NET 8.0 Desktop Runtime x64 & VC++ Redist x64),
; and configures Start Menu / Desktop shortcuts, Windows Startup, URI protocols,
; App Paths, and a clean Add/Remove Programs uninstaller.
; =============================================================================

#ifndef AppVersion
  #define AppVersion "2.0.0"
#endif

#ifndef PublishDir
  #define PublishDir "..\dist\installer-payload"
#endif

#ifndef OutputDirPath
  #define OutputDirPath "..\dist"
#endif

#define AppName "LuaRepaks"
#define AppPublisher "LuaRepaks"
#define AppURL "https://github.com/mrtarball/LuaRepaks"
#define AppExeName "LuaRepaks.exe"
#define DotNet8Url "https://aka.ms/dotnet/8.0/windowsdesktop-runtime-win-x64.exe"
#define VcRedistUrl "https://aka.ms/vs/17/release/vc_redist.x64.exe"

[Setup]
AppId={{8E92D64A-4B53-4E7C-9D31-2F7A91E05B6C}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#AppPublisher}
AppPublisherURL={#AppURL}
AppSupportURL={#AppURL}/issues
AppUpdatesURL={#AppURL}/releases
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
AllowNoIcons=yes
LicenseFile=..\LICENSE
OutputDir={#OutputDirPath}
OutputBaseFilename=LuaRepaks-Setup-v{#AppVersion}-x64
SetupIconFile=..\src\LuaRepaks\icon.ico
UninstallDisplayIcon={app}\{#AppExeName}
UninstallDisplayName={#AppName} {#AppVersion}
WizardStyle=modern dynamic
WizardImageFile=assets\wizard-sidebar.png
WizardImageFileDynamicDark=assets\wizard-sidebar.png
WizardSmallImageFile=assets\wizard-small.png
WizardSmallImageFileDynamicDark=assets\wizard-small.png
WizardImageStretch=yes
WizardSizePercent=110
Compression=lzma2/ultra64
SolidCompression=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
CloseApplications=yes
CloseApplicationsFilter={#AppExeName}
RestartApplications=no
DisableProgramGroupPage=auto
MinVersion=10.0.17763
VersionInfoVersion={#AppVersion}.0
VersionInfoProductName={#AppName}
VersionInfoDescription={#AppName} Setup Wizard

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[CustomMessages]
english.WelcomeLabel2=This wizard will install [name/ver] on your computer.%n%nLuaRepaks is a Hydra-inspired Windows desktop launcher for Steam manifests, FitGirl Repacks, and built-in torrent downloads.%n%nSetup will also verify required runtimes (.NET 8.0 Desktop Runtime & VC++ Redistributable) and automatically install anything missing.

[Tasks]
Name: "desktopicon"; Description: "Create a &Desktop shortcut"; GroupDescription: "Shortcuts:"
Name: "startmenu"; Description: "Create &Start Menu shortcuts (including Big Picture Mode)"; GroupDescription: "Shortcuts:"
Name: "startup"; Description: "Launch LuaRepaks automatically when &Windows starts"; GroupDescription: "Windows Startup:"
Name: "startup\minimized"; Description: "Start &minimized to the system tray on startup"; GroupDescription: "Windows Startup:"; Flags: checkedonce
Name: "protocols"; Description: "Register luarepaks:// and luatools:// browser &protocol links"; GroupDescription: "System Integration:"
Name: "apppath"; Description: "Register Windows App Path (launch from Win+R by typing 'luarepaks')"; GroupDescription: "System Integration:"

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#AppName}\{#AppName}"; Filename: "{app}\{#AppExeName}"; Tasks: startmenu; Comment: "Launch LuaRepaks"
Name: "{autoprograms}\{#AppName}\{#AppName} (Big Picture Mode)"; Filename: "{app}\{#AppExeName}"; Parameters: "--big-picture"; Tasks: startmenu; Comment: "Launch LuaRepaks in Gamepad Big Picture Mode"
Name: "{autoprograms}\{#AppName}\Uninstall {#AppName}"; Filename: "{uninstallexe}"; Tasks: startmenu
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExeName}"; Tasks: desktopicon; Comment: "LuaRepaks Desktop Launcher"

[Registry]
; Launch on Windows Startup (matches SettingsViewModel.RunValueName = "LuaRepaks")
Root: HKCU; Subkey: "SOFTWARE\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "LuaRepaks"; ValueData: """{app}\{#AppExeName}"" --minimized"; Flags: uninsdeletevalue; Tasks: startup and startup\minimized
Root: HKCU; Subkey: "SOFTWARE\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "LuaRepaks"; ValueData: """{app}\{#AppExeName}"""; Flags: uninsdeletevalue; Tasks: startup and not startup\minimized

; URI Protocol Handlers (luarepaks:// and luatools://)
Root: HKCU; Subkey: "Software\Classes\luarepaks"; ValueType: string; ValueName: ""; ValueData: "URL:LuaRepaks Protocol"; Flags: uninsdeletekey; Tasks: protocols
Root: HKCU; Subkey: "Software\Classes\luarepaks"; ValueType: string; ValueName: "URL Protocol"; ValueData: ""; Tasks: protocols
Root: HKCU; Subkey: "Software\Classes\luarepaks\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: """{app}\{#AppExeName}"",0"; Tasks: protocols
Root: HKCU; Subkey: "Software\Classes\luarepaks\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#AppExeName}"" ""%1"""; Tasks: protocols

Root: HKCU; Subkey: "Software\Classes\luatools"; ValueType: string; ValueName: ""; ValueData: "URL:LuaTools Protocol"; Flags: uninsdeletekey; Tasks: protocols
Root: HKCU; Subkey: "Software\Classes\luatools"; ValueType: string; ValueName: "URL Protocol"; ValueData: ""; Tasks: protocols
Root: HKCU; Subkey: "Software\Classes\luatools\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: """{app}\{#AppExeName}"",0"; Tasks: protocols
Root: HKCU; Subkey: "Software\Classes\luatools\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#AppExeName}"" ""%1"""; Tasks: protocols

; Windows App Paths (allows launching via Win+R -> luarepaks)
Root: HKA; Subkey: "Software\Microsoft\Windows\CurrentVersion\App Paths\luarepaks.exe"; ValueType: string; ValueName: ""; ValueData: "{app}\{#AppExeName}"; Flags: uninsdeletekey; Tasks: apppath
Root: HKA; Subkey: "Software\Microsoft\Windows\CurrentVersion\App Paths\luarepaks.exe"; ValueType: string; ValueName: "Path"; ValueData: "{app}"; Tasks: apppath

[Run]
Filename: "{app}\{#AppExeName}"; Description: "Launch {#AppName}"; Flags: nowait postinstall skipifsilent
Filename: "{app}\{#AppExeName}"; Parameters: "--big-picture"; Description: "Launch {#AppName} in Big Picture (Controller) Mode"; Flags: nowait postinstall skipifsilent unchecked

[Code]
var
  PrereqPage: TInputOptionWizardPage;
  DownloadPage: TDownloadWizardPage;
  DotNet8Installed: Boolean;
  DotNet8Version: String;
  VcRedistInstalled: Boolean;
  VcRedistVersion: String;
  DotNet8InstallerPath: String;
  VcRedistInstallerPath: String;

function FindDotNet8InRegistry(RootKey: Integer; var DetectedVer: String): Boolean;
var
  Names: TArrayOfString;
  I: Integer;
begin
  Result := False;
  if RegGetValueNames(RootKey, 'SOFTWARE\dotnet\Setup\InstalledVersions\x64\sharedfx\Microsoft.WindowsDesktop.App', Names) then
  begin
    for I := 0 to GetArrayLength(Names) - 1 do
    begin
      if Pos('8.', Names[I]) = 1 then
      begin
        DetectedVer := Names[I];
        Result := True;
        Exit;
      end;
    end;
  end;
end;

function DetectDotNet8DesktopRuntime(var DetectedVer: String): Boolean;
var
  FindRec: TFindRec;
  DotNetDir: String;
begin
  DetectedVer := '';
  Result := FindDotNet8InRegistry(HKLM32, DetectedVer);
  if Result then Exit;

  Result := FindDotNet8InRegistry(HKLM64, DetectedVer);
  if Result then Exit;

  DotNetDir := ExpandConstant('{commonpf64}\dotnet\shared\Microsoft.WindowsDesktop.App\8.*');
  if FindFirst(DotNetDir, FindRec) then
  begin
    try
      DetectedVer := FindRec.Name;
      Result := True;
    finally
      FindClose(FindRec);
    end;
  end;
end;

function DetectVcRedistX64(var DetectedVer: String): Boolean;
var
  Installed, Major: Cardinal;
begin
  DetectedVer := '';
  Result := False;
  if RegQueryDWordValue(HKLM64, 'SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\x64', 'Installed', Installed) then
  begin
    if (Installed = 1) and RegQueryDWordValue(HKLM64, 'SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\x64', 'Major', Major) then
    begin
      if Major >= 14 then
      begin
        RegQueryStringValue(HKLM64, 'SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\x64', 'Version', DetectedVer);
        Result := True;
      end;
    end;
  end;
end;

function OnDownloadProgress(const Url, FileName: String; const Progress, ProgressMax: Int64): Boolean;
begin
  if ProgressMax <> 0 then
    Log(Format('Downloading %s: %d of %d bytes', [FileName, Progress, ProgressMax]))
  else
    Log(Format('Downloading %s: %d bytes', [FileName, Progress]));
  Result := True;
end;

procedure InitializeWizard;
var
  DotNetLabel, VcLabel: String;
begin
  DotNet8Installed := DetectDotNet8DesktopRuntime(DotNet8Version);
  VcRedistInstalled := DetectVcRedistX64(VcRedistVersion);

  PrereqPage := CreateInputOptionPage(
    wpSelectDir,
    'System Requirements',
    'Verify required Windows runtimes for LuaRepaks.',
    'Setup scanned your system for the runtimes required by LuaRepaks and its native helpers. Missing components are pre-selected and will be downloaded automatically from Microsoft:',
    False,
    False
  );

  if DotNet8Installed then
    DotNetLabel := Format('Microsoft .NET 8.0 Windows Desktop Runtime (x64)  —  Installed (v%s) [Skip]', [DotNet8Version])
  else
    DotNetLabel := 'Microsoft .NET 8.0 Windows Desktop Runtime (x64)  —  Required (Downloads ~56 MB from Microsoft)';

  if VcRedistInstalled then
  begin
    if VcRedistVersion <> '' then
      VcLabel := Format('Microsoft Visual C++ 2015–2022 Redistributable (x64)  —  Installed (%s) [Skip]', [VcRedistVersion])
    else
      VcLabel := 'Microsoft Visual C++ 2015–2022 Redistributable (x64)  —  Installed [Skip]';
  end
  else
    VcLabel := 'Microsoft Visual C++ 2015–2022 Redistributable (x64)  —  Recommended (Downloads ~25 MB from Microsoft)';

  PrereqPage.Add(DotNetLabel);
  PrereqPage.Add(VcLabel);

  PrereqPage.Values[0] := not DotNet8Installed;
  PrereqPage.Values[1] := not VcRedistInstalled;

  DownloadPage := CreateDownloadPage(
    SetupMessage(msgWizardPreparing),
    SetupMessage(msgPreparingDesc),
    @OnDownloadProgress
  );
end;

function ShouldInstallDotNet8: Boolean;
begin
  Result := PrereqPage.Values[0];
end;

function ShouldInstallVcRedist: Boolean;
begin
  Result := PrereqPage.Values[1];
end;

function UpdateReadyMemo(Space, NewLine, MemoUserInfoInfo, MemoDirInfo, MemoTypeInfo,
  MemoComponentsInfo, MemoGroupInfo, MemoTasksInfo: String): String;
var
  S: String;
begin
  S := '';
  if MemoDirInfo <> '' then
    S := S + MemoDirInfo + NewLine + NewLine;

  S := S + 'System Requirements:' + NewLine;
  if ShouldInstallDotNet8 then
    S := S + Space + 'Download & install Microsoft .NET 8.0 Desktop Runtime (x64)' + NewLine
  else
    S := S + Space + Format('Microsoft .NET 8.0 Desktop Runtime (x64) — Already installed (v%s)', [DotNet8Version]) + NewLine;

  if ShouldInstallVcRedist then
    S := S + Space + 'Download & install Microsoft Visual C++ 2015–2022 Redistributable (x64)' + NewLine
  else
    S := S + Space + 'Microsoft Visual C++ 2015–2022 Redistributable (x64) — Already installed' + NewLine;

  if MemoGroupInfo <> '' then
    S := S + NewLine + MemoGroupInfo + NewLine;

  if MemoTasksInfo <> '' then
    S := S + NewLine + MemoTasksInfo + NewLine;

  Result := S;
end;

function RunElevatedInstaller(const FilePath, Params, DisplayName: String): String;
var
  ResultCode: Integer;
begin
  Result := '';
  WizardForm.StatusLabel.Caption := Format('Installing %s...', [DisplayName]);

  if IsAdmin then
  begin
    if not Exec(FilePath, Params, '', SW_HIDE, ewWaitUntilTerminated, ResultCode) then
    begin
      Result := Format('Failed to start %s installer (Windows error %d).', [DisplayName, ResultCode]);
      Exit;
    end;
    if (ResultCode <> 0) and (ResultCode <> 1638) and (ResultCode <> 3010) then
    begin
      Result := Format('%s installer exited with code %d.', [DisplayName, ResultCode]);
    end;
  end
  else
  begin
    // Per-user setup mode: smoothly request UAC elevation strictly for Microsoft's signed runtime installer
    if not ShellExec('runas', FilePath, Params, '', SW_HIDE, ewWaitUntilTerminated, ResultCode) then
    begin
      Result := Format('Could not elevate to install %s (error %d). Please install it manually or re-run setup as Administrator.', [DisplayName, ResultCode]);
    end;
  end;
end;

function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;

  if CurPageID = wpReady then
  begin
    DotNet8InstallerPath := '';
    VcRedistInstallerPath := '';

    if ShouldInstallDotNet8 or ShouldInstallVcRedist then
    begin
      DownloadPage.Clear;
      if ShouldInstallDotNet8 then
      begin
        DotNet8InstallerPath := ExpandConstant('{tmp}\windowsdesktop-runtime-8-x64.exe');
        DownloadPage.Add('{#DotNet8Url}', 'windowsdesktop-runtime-8-x64.exe', '');
      end;
      if ShouldInstallVcRedist then
      begin
        VcRedistInstallerPath := ExpandConstant('{tmp}\vc_redist.x64.exe');
        DownloadPage.Add('{#VcRedistUrl}', 'vc_redist.x64.exe', '');
      end;

      DownloadPage.Show;
      try
        try
          DownloadPage.Download;
        except
          if DownloadPage.AbortedByUser then
            Log('Prerequisite download aborted by user.')
          else
            SuppressibleMsgBox(
              'Could not download required runtime from Microsoft:' + #13#10 +
              GetExceptionMessage + #13#10#13#10 +
              'Check your internet connection and try again, or download the self-contained portable LuaRepaks.exe from GitHub Releases.',
              mbCriticalError, MB_OK, IDOK
            );
          Result := False;
        end;
      finally
        DownloadPage.Hide;
      end;
    end;
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';

  if (VcRedistInstallerPath <> '') and FileExists(VcRedistInstallerPath) then
  begin
    Result := RunElevatedInstaller(
      VcRedistInstallerPath,
      '/install /quiet /norestart',
      'Microsoft Visual C++ 2015–2022 Redistributable (x64)'
    );
    if Result <> '' then Exit;
  end;

  if (DotNet8InstallerPath <> '') and FileExists(DotNet8InstallerPath) then
  begin
    Result := RunElevatedInstaller(
      DotNet8InstallerPath,
      '/install /quiet /norestart',
      'Microsoft .NET 8.0 Windows Desktop Runtime (x64)'
    );
    if Result <> '' then Exit;
  end;
end;

procedure SyncInitialStartupSettings;
var
  DataDir, SettingsPath, JsonContent: String;
  StartOnBoot, StartMinimized: Boolean;
begin
  StartOnBoot := WizardIsTaskSelected('startup');
  StartMinimized := WizardIsTaskSelected('startup\minimized');

  // If startup was unchecked during an upgrade/reinstall, remove any prior Run key
  if not StartOnBoot then
    RegDeleteValue(HKCU, 'SOFTWARE\Microsoft\Windows\CurrentVersion\Run', 'LuaRepaks');

  // Initialize minimal settings.json on clean installs so the in-app Startup toggle matches
  DataDir := ExpandConstant('{userappdata}\LuaToolsGui');
  SettingsPath := DataDir + '\settings.json';
  if not FileExists(SettingsPath) then
  begin
    ForceDirectories(DataDir);
    if StartOnBoot and StartMinimized then
      JsonContent := '{' + #13#10 + '  "StartWithWindows": true,' + #13#10 + '  "MinimizeToTray": true' + #13#10 + '}' + #13#10
    else if StartOnBoot then
      JsonContent := '{' + #13#10 + '  "StartWithWindows": true,' + #13#10 + '  "MinimizeToTray": false' + #13#10 + '}' + #13#10
    else
      JsonContent := '{' + #13#10 + '  "StartWithWindows": false' + #13#10 + '}' + #13#10;
    SaveStringToFile(SettingsPath, JsonContent, False);
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then
  begin
    SyncInitialStartupSettings;
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  DataDir: String;
begin
  if CurUninstallStep = usPostUninstall then
  begin
    // Ensure startup registry key is cleaned up even if enabled later inside LuaRepaks Settings
    RegDeleteValue(HKCU, 'SOFTWARE\Microsoft\Windows\CurrentVersion\Run', 'LuaRepaks');

    DataDir := ExpandConstant('{userappdata}\LuaToolsGui');
    if DirExists(DataDir) and (not UninstallSilent) then
    begin
      if MsgBox(
        'Do you also want to remove your LuaRepaks settings, saved library metadata, and cached covers in:' + #13#10 +
        DataDir + #13#10#13#10 +
        'Choose No to keep your configuration if you plan to reinstall later.',
        mbConfirmation, MB_YESNO or MB_DEFBUTTON2
      ) = IDYES then
      begin
        DelTree(DataDir, True, True, True);
      end;
    end;
  end;
end;
