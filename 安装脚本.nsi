; 年会抽奖系统 NSIS 单文件安装程序（与 opencode-desktop-win-x64.exe 同为 NSIS 安装向导）
; 编译器：NSIS 3.11（makensis.exe 安装脚本.nsi）
; 内置自包含单文件主程序，目标电脑无需安装 .NET 运行时、无需联网下载任何依赖

Unicode true
!include "MUI2.nsh"
!include "FileFunc.nsh"

!define APPNAME "年会抽奖系统"
!define APPVERSION "1.2.0"
!define EXENAME "年会抽奖系统.exe"
!define ICONNAME "年会抽奖系统.ico"
!define APPICON "年会抽奖系统\Resources\${ICONNAME}"
!define PAYLOAD "发布\年会抽奖系统\${EXENAME}"
!define UNINSTKEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\${APPNAME}"

Name "${APPNAME} v${APPVERSION}"
OutFile "安装包\年会抽奖系统_Setup_v${APPVERSION}.exe"
InstallDir "C:\Program Files\${APPNAME}"
InstallDirRegKey HKLM "${UNINSTKEY}" "InstallLocation"
RequestExecutionLevel admin
SetCompressor /SOLID lzma
SetCompressorDictSize 64
ManifestDPIAware true
BrandingText "${APPNAME} · 本地离线年会抽奖软件"
ShowInstDetails show
ShowUninstDetails show

; 安装向导与卸载向导图标、版本信息
!define MUI_ICON "${APPICON}"
!define MUI_UNICON "${APPICON}"
!define MUI_ABORTWARNING
!define MUI_WELCOMEPAGE_TITLE "欢迎安装 ${APPNAME}"
!define MUI_WELCOMEPAGE_TEXT "本向导将安装 ${APPNAME} v${APPVERSION}。$\r$\n$\r$\n程序已内置 .NET 8 桌面运行时、WPF、SQLite 及全部依赖，目标电脑无需额外安装或联网下载。$\r$\n$\r$\n安装时会自动创建「中奖结果」「人员信息」「背景音乐」「主题背景」「Data」目录；卸载时会连同安装目录及生成的全部数据一并删除，请先备份中奖结果与人员资料。"
!define MUI_DIRECTORYPAGE_TEXT_TOP "请选择 ${APPNAME} 的安装目录（默认：C:\Program Files\${APPNAME}）："
!define MUI_FINISHPAGE_TITLE "${APPNAME} 安装完成"
!define MUI_FINISHPAGE_TEXT "${APPNAME} 已安装完成。$\r$\n$\r$\n按 Ctrl+S 打开设置中心，F1~F6 切换奖项，空格/回车开始或停止抽奖。$\r$\n$\r$\n安装目录下附有图文并茂的《使用手册.html》。"
!define MUI_FINISHPAGE_RUN "$INSTDIR\${EXENAME}"
!define MUI_FINISHPAGE_RUN_TEXT "立即启动 ${APPNAME}"
!define MUI_FINISHPAGE_SHOWREADME "$INSTDIR\使用手册.html"
!define MUI_FINISHPAGE_SHOWREADME_TEXT "阅读使用手册（图文 HTML）"

!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH

!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES

!insertmacro MUI_LANGUAGE "SimpChinese"

VIProductVersion "${APPVERSION}.0.0"
VIAddVersionKey /LANG=2052 "ProductName" "${APPNAME}"
VIAddVersionKey /LANG=2052 "FileDescription" "${APPNAME} 安装程序"
VIAddVersionKey /LANG=2052 "FileVersion" "${APPVERSION}"
VIAddVersionKey /LANG=2052 "ProductVersion" "${APPVERSION}"
VIAddVersionKey /LANG=2052 "LegalCopyright" "${APPNAME}"

; 主程序（必需）：复制零依赖单文件 exe、图标，创建运行时目录与卸载程序
Section "${APPNAME}（必需）" SecMain
  SectionIn RO
  SetOutPath "$INSTDIR"
  File "${PAYLOAD}"
  File "${APPICON}"
  File "使用手册.html"

  ; 安装时即创建全部运行时目录；卸载阶段一并完整删除
  CreateDirectory "$INSTDIR\中奖结果"
  CreateDirectory "$INSTDIR\人员信息"
  CreateDirectory "$INSTDIR\背景音乐"
  CreateDirectory "$INSTDIR\主题背景"
  CreateDirectory "$INSTDIR\Data"

  ; 开始菜单快捷方式
  CreateDirectory "$SMPROGRAMS\${APPNAME}"
  CreateShortcut "$SMPROGRAMS\${APPNAME}\${APPNAME}.lnk" "$INSTDIR\${EXENAME}" "" "$INSTDIR\${ICONNAME}"
  CreateShortcut "$SMPROGRAMS\${APPNAME}\卸载 ${APPNAME}.lnk" "$INSTDIR\卸载.exe" "" "$INSTDIR\${ICONNAME}"

  ; 控制面板「程序和功能」注册信息
  WriteRegStr HKLM "${UNINSTKEY}" "DisplayName" "${APPNAME}"
  WriteRegStr HKLM "${UNINSTKEY}" "DisplayVersion" "${APPVERSION}"
  WriteRegStr HKLM "${UNINSTKEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKLM "${UNINSTKEY}" "UninstallString" "$\"$INSTDIR\卸载.exe$\""
  WriteRegStr HKLM "${UNINSTKEY}" "DisplayIcon" "$INSTDIR\${ICONNAME}"
  WriteRegDWORD HKLM "${UNINSTKEY}" "NoModify" 1
  WriteRegDWORD HKLM "${UNINSTKEY}" "NoRepair" 1
  WriteUninstaller "$INSTDIR\卸载.exe"
SectionEnd

; 桌面快捷方式（默认勾选）
Section "创建桌面快捷方式" SecDesktop
  CreateShortcut "$DESKTOP\${APPNAME}.lnk" "$INSTDIR\${EXENAME}" "" "$INSTDIR\${ICONNAME}"
SectionEnd

; 卸载：彻底清空安装目录（含中奖结果/人员信息/背景音乐/主题背景/Data 等全部生成文件）与快捷方式、注册表项
Section "Uninstall"
  Delete "$SMPROGRAMS\${APPNAME}\${APPNAME}.lnk"
  Delete "$SMPROGRAMS\${APPNAME}\卸载 ${APPNAME}.lnk"
  RMDir /r /REBOOTOK "$SMPROGRAMS\${APPNAME}"
  Delete "$DESKTOP\${APPNAME}.lnk"
  Delete /REBOOTOK "$INSTDIR\${EXENAME}"
  Delete /REBOOTOK "$INSTDIR\${ICONNAME}"
  Delete /REBOOTOK "$INSTDIR\使用手册.html"
  Delete /REBOOTOK "$INSTDIR\卸载.exe"
  RMDir /r /REBOOTOK "$INSTDIR\中奖结果"
  RMDir /r /REBOOTOK "$INSTDIR\人员信息"
  RMDir /r /REBOOTOK "$INSTDIR\背景音乐"
  RMDir /r /REBOOTOK "$INSTDIR\主题背景"
  RMDir /r /REBOOTOK "$INSTDIR\Data"
  RMDir /REBOOTOK "$INSTDIR"
  DeleteRegKey HKLM "${UNINSTKEY}"
SectionEnd

LangString DESC_SecMain ${LANG_SIMPCHINESE} "安装主程序（内置全部依赖）、图标与运行时目录，注册卸载信息。"
LangString DESC_SecDesktop ${LANG_SIMPCHINESE} "在桌面创建「${APPNAME}」启动快捷方式。"
!insertmacro MUI_FUNCTION_DESCRIPTION_BEGIN
  !insertmacro MUI_DESCRIPTION_TEXT ${SecMain} $(DESC_SecMain)
  !insertmacro MUI_DESCRIPTION_TEXT ${SecDesktop} $(DESC_SecDesktop)
!insertmacro MUI_FUNCTION_DESCRIPTION_END
