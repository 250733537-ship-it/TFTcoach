#define ProductName "弈册 TFTCoach"
#define ProductVersion "3.7.0"
#define Program "TFTCoach.exe"

[Setup]
AppId={{33877397-C804-437B-AF03-BFE991B3D17C}
AppName={#ProductName}
AppVersion={#ProductVersion}
AppVerName={#ProductName} {#ProductVersion}
AppPublisher=TFTCoach
VersionInfoVersion={#ProductVersion}.0
VersionInfoDescription=弈册 TFTCoach 离线安装程序
VersionInfoProductName={#ProductName}
VersionInfoCompany=TFTCoach
DefaultDirName={localappdata}\Programs\TFTCoach
DefaultGroupName={#ProductName}
UninstallDisplayName={#ProductName} {#ProductVersion}
UninstallDisplayIcon={app}\TFTCoach.ico
UninstallFilesDir={app}\uninstall
SetupIconFile=assets\TFTCoach.ico
MinVersion=10.0.18362
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\dist
OutputBaseFilename=TFTCoach-{#ProductVersion}-Windows-x64-Setup
Compression=lzma2/fast
SolidCompression=no
WizardStyle=modern
DisableWelcomePage=no
DisableDirPage=no
DisableProgramGroupPage=yes
AllowNoIcons=yes
UsePreviousAppDir=yes
UsePreviousSetupType=yes
UsePreviousTasks=yes
ShowLanguageDialog=no
ChangesEnvironment=no
CloseApplications=no
RestartApplications=no
SetupLogging=no
AllowCancelDuringInstall=yes

[Languages]
Name: "zhcn"; MessagesFile: "assets\ChineseSimplified.isl"

[Messages]
WelcomeLabel1=安装弈册 TFTCoach
WelcomeLabel2=版本 {#ProductVersion}    ·    Windows 64 位%n%n安装包内含阵容榜单、实时教学、海克斯对比和录像标注。安装时无需联网。%n%n推荐安装使用 CPU 识别棋子。需要 Qwen 视觉模型时，请在组件页面勾选。%n%n更新已安装的版本前，请先停止录制并退出弈册。
SelectDirLabel3=为弈册选择一个当前用户可以写入的文件夹。
SelectDirBrowseLabel=设置、阵容缓存和棋子特征会保存在此处。录像保存位置可在程序内单独设置。
SelectComponentsDesc=选择要安装的功能
SelectComponentsLabel2=推荐使用 YOLO 低占用模式。Qwen 视觉模型需另占约 3 GB 磁盘空间，适用于支持 CUDA 的 NVIDIA 显卡。
SelectTasksDesc=选择快捷方式
SelectTasksLabel2=开始菜单中可找到弈册和使用指南。还可以创建桌面快捷方式。
FinishedLabel=打开「实时教学」即可使用 YOLO。首次录像请先选择保存目录。DSH 推演需要单独安装和配置 DSH。
FinishedLabelNoIcons=打开安装目录中的 TFTCoach.exe 即可使用。首次录像请先选择保存目录。
ConfirmUninstall=确定要卸载 %1 吗？%n%n录制的视频、个人设置和手动标注的外观会保留。

[Types]
Name: "standard"; Description: "推荐安装    ·    YOLO 与 S19 棋子特征"
Name: "full"; Description: "完整安装    ·    另含 Qwen3-VL 本地视觉模型"
Name: "custom"; Description: "自定义安装"; Flags: iscustom

[Components]
Name: "core"; Description: "弈册主程序、YOLO、阵容数据和录像工具"; Types: standard full custom; Flags: fixed
Name: "looks"; Description: "S19 棋子外观特征包（13 名英雄，54 个样本）"; Types: standard full
Name: "vision"; Description: "Qwen3-VL 2B 视觉模型与 CUDA 运行库"; Types: full

[Tasks]
Name: "desktopicon"; Description: "创建桌面快捷方式"; GroupDescription: "快捷方式"

[Files]
; Explicit payload list. No settings, API credentials, original captures or MCP paths.
Source: "..\TFTCoach.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\TFTBridge.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "assets\TFTCoach.ico"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\使用指南.md"; DestDir: "{app}"; DestName: "弈册使用指南.txt"; Flags: ignoreversion
Source: "安装说明.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\stats-v2.json"; DestDir: "{app}"; Flags: onlyifdoesntexist
Source: "..\augments-v1.json"; DestDir: "{app}"; Flags: onlyifdoesntexist
Source: "..\extra-icons.zip"; DestDir: "{app}"; Flags: onlyifdoesntexist
Source: "..\detector\onnxruntime.dll"; DestDir: "{app}\detector"; Flags: ignoreversion
Source: "..\detector\README.md"; DestDir: "{app}\detector"; Flags: ignoreversion
Source: "..\detector\LICENSE"; DestDir: "{app}\detector"; Flags: ignoreversion
Source: "..\detector\ThirdPartyNotices.txt"; DestDir: "{app}\detector"; Flags: ignoreversion
Source: "..\detector\YOLO-LICENSE.txt"; DestDir: "{app}\detector"; Flags: ignoreversion
Source: "assets\Inno-Setup-LICENSE.txt"; DestDir: "{app}\licenses"; Flags: ignoreversion
Source: "..\local-looks.bin"; DestDir: "{app}"; Components: looks; Flags: onlyifdoesntexist
Source: "..\vision\组件说明.md"; DestDir: "{app}\vision"; Components: vision; Flags: ignoreversion
Source: "..\vision\SHA256.txt"; DestDir: "{app}\vision"; Components: vision; Flags: ignoreversion
Source: "assets\llama-license.txt"; DestDir: "{app}\licenses"; Components: vision; Flags: ignoreversion
Source: "assets\qwen-license.txt"; DestDir: "{app}\licenses"; Components: vision; Flags: ignoreversion
Source: "assets\cuda-license.txt"; DestDir: "{app}\licenses"; Components: vision; Flags: ignoreversion
Source: "..\vision\bin\LICENSE-LLVM-OpenMP"; DestDir: "{app}\vision\bin"; Components: vision; Flags: ignoreversion
Source: "..\vision\bin\llama-server.exe"; DestDir: "{app}\vision\bin"; Components: vision; Flags: ignoreversion
Source: "..\vision\bin\llama-server-impl.dll"; DestDir: "{app}\vision\bin"; Components: vision; Flags: ignoreversion
Source: "..\vision\bin\llama-common.dll"; DestDir: "{app}\vision\bin"; Components: vision; Flags: ignoreversion
Source: "..\vision\bin\llama.dll"; DestDir: "{app}\vision\bin"; Components: vision; Flags: ignoreversion
Source: "..\vision\bin\mtmd.dll"; DestDir: "{app}\vision\bin"; Components: vision; Flags: ignoreversion
Source: "..\vision\bin\ggml.dll"; DestDir: "{app}\vision\bin"; Components: vision; Flags: ignoreversion
Source: "..\vision\bin\ggml-base.dll"; DestDir: "{app}\vision\bin"; Components: vision; Flags: ignoreversion
Source: "..\vision\bin\ggml-cpu-alderlake.dll"; DestDir: "{app}\vision\bin"; Components: vision; Flags: ignoreversion
Source: "..\vision\bin\ggml-cpu-haswell.dll"; DestDir: "{app}\vision\bin"; Components: vision; Flags: ignoreversion
Source: "..\vision\bin\ggml-cpu-x64.dll"; DestDir: "{app}\vision\bin"; Components: vision; Flags: ignoreversion
Source: "..\vision\bin\libomp.dll"; DestDir: "{app}\vision\bin"; Components: vision; Flags: ignoreversion
Source: "..\vision\bin\cudart64_12.dll"; DestDir: "{app}\vision\bin"; Components: vision; Flags: ignoreversion
#ifndef SmokeOnly
Source: "..\vision\bin\cublas64_12.dll"; DestDir: "{app}\vision\bin"; Components: vision; Flags: ignoreversion
Source: "..\vision\bin\cublasLt64_12.dll"; DestDir: "{app}\vision\bin"; Components: vision; Flags: ignoreversion
Source: "..\vision\bin\ggml-cuda.dll"; DestDir: "{app}\vision\bin"; Components: vision; Flags: ignoreversion
Source: "..\vision\mmproj.gguf"; DestDir: "{app}\vision"; Components: vision; Flags: ignoreversion
Source: "..\vision\model.gguf"; DestDir: "{app}\vision"; Components: vision; Flags: ignoreversion
#endif

[Icons]
Name: "{group}\弈册 TFTCoach"; Filename: "{app}\{#Program}"; WorkingDir: "{app}"; IconFilename: "{app}\TFTCoach.ico"; Comment: "云顶之弈阵容与对局教学"
Name: "{group}\实时教学"; Filename: "{app}\{#Program}"; Parameters: "--live"; WorkingDir: "{app}"; IconFilename: "{app}\TFTCoach.ico"
Name: "{group}\使用指南"; Filename: "{app}\弈册使用指南.txt"; WorkingDir: "{app}"
Name: "{autodesktop}\弈册 TFTCoach"; Filename: "{app}\{#Program}"; WorkingDir: "{app}"; IconFilename: "{app}\TFTCoach.ico"; Tasks: desktopicon

[Run]
Filename: "{app}\{#Program}"; Description: "启动弈册 TFTCoach"; WorkingDir: "{app}"; Flags: nowait postinstall skipifsilent

[Code]
function CheckDestination(const Folder: String): String;
begin
  Result := '';
  if (FileExists(AddBackslash(Folder) + 'TFTCoach.exe') or
      FileExists(AddBackslash(Folder) + 'TFTBridge.exe')) and
      not FileExists(AddBackslash(Folder) + 'uninstall\unins000.exe') then
    Result := '这里已有弈册便携版或开发文件。请另选安装目录，保留原程序和数据。';
end;

function NextButtonClick(CurPageID: Integer): Boolean;
var
  Reason: String;
begin
  Result := True;
  if CurPageID = wpSelectDir then begin
    Reason := CheckDestination(WizardDirValue);
    if Reason <> '' then begin
      SuppressibleMsgBox(Reason, mbError, MB_OK, IDOK);
      Result := False;
    end;
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := CheckDestination(ExpandConstant('{app}'));
end;
