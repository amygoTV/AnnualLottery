#define MyAppName "年会抽奖系统"
#define MyAppVersion "1.1.0"
#define MyAppExeName "年会抽奖系统.exe"

[Setup]
AppId={{8F3C4A21-7E6B-4D9A-9C31-B65B2F1A8D77}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher=年会抽奖系统
DefaultDirName={autopf}\年会抽奖系统
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
OutputDir=安装包
OutputBaseFilename=年会抽奖系统_Setup_v1.1.0
SetupIconFile=年会抽奖系统\Resources\年会抽奖系统.ico
UninstallDisplayIcon={app}\年会抽奖系统.ico
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=admin

[Languages]
Name: "chinesesimplified"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"

[Tasks]
Name: "desktopicon"; Description: "创建桌面快捷方式"; GroupDescription: "附加图标："
Name: "readmanual"; Description: "阅读使用手册（图文 HTML）"; GroupDescription: "附加任务："

[Dirs]
; 安装时即创建全部运行时目录；卸载时由 [UninstallDelete] 完整清除
Name: "{app}\中奖结果"
Name: "{app}\人员信息"
Name: "{app}\背景音乐"
Name: "{app}\主题背景"
Name: "{app}\Data"

[UninstallDelete]
; 卸载时连同安装目录及生成的全部数据一并删除
Type: filesandordirs; Name: "{app}"

; 单文件自包含发布：.NET 8 桌面运行时、WPF、SQLite 原生库与全部 NuGet 依赖均已内嵌在 exe 中，
; 目标电脑无需安装 .NET Runtime，也无需联网下载任何依赖
[Files]
Source: "发布\年会抽奖系统\年会抽奖系统.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "发布\年会抽奖系统\年会抽奖系统.ico"; DestDir: "{app}"; Flags: ignoreversion
Source: "使用手册.html"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\年会抽奖系统.ico"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\年会抽奖系统.ico"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "立即启动年会抽奖系统"; Flags: nowait postinstall skipifsilent
Filename: "{app}\使用手册.html"; Description: "阅读使用手册（图文 HTML）"; Tasks: readmanual; Flags: nowait postinstall skipifsilent shellexec
