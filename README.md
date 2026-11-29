# HardwareFloat

HardwareFloat 是一个 Windows 半透明硬件浮窗，默认显示在屏幕右上角，约每两秒更新一次。拖动标题栏可以移动，拖动边缘或四角可以调整大小。重复启动会恢复已有浮窗。

- **CPU** 显示整体使用率和当前最热核心的温度。把鼠标停在温度上可以查看各核心读数。
- **显卡** 显示独立显存的使用率、已用和总容量、显卡核心温度，以及硬件能提供的显存芯片温度。
- **内存** 显示物理内存的使用率、已用和总容量。

没有检测到受支持的显卡时，浮窗会收起显卡一栏，继续显示 CPU 和内存。只有核显的电脑会显示驱动提供的读数，缺少独立显存数据时，使用率显示为 `—`。

## 浮窗示例

![HardwareFloat 实测浮窗，显示 CPU、显卡和内存读数](docs/hardwarefloat-preview.png)

- **看 CPU 温度。** 图中 CPU 整体使用率为 11%，当前最热的核心为 68 °C。把鼠标移到 `核心最高 68 °C` 上，可以查看各核心的读数。
- **看显存占用。** 图中显卡的 8.0 GiB 独立显存已用约 4.1 GiB，浮窗显示为 51%。显卡核心为 50 °C，显存芯片为 56 °C，两项温度可分别查看。
- **看内存占用。** 图中系统物理内存已用 43.1 GiB，总容量为 63.7 GiB，浮窗显示为 68%。

标题栏右侧的三个按钮从左到右分别是最小化到托盘、最小化到任务栏和退出。收进托盘后，左击 Windows 右下角通知区域里的图标恢复窗口。如果图标折叠在 `^` 里，先点开隐藏图标。右击托盘图标可以恢复或退出，浮窗有焦点时也可以按 Esc 退出。

![HardwareFloat 托盘图标，深蓝圆角底上的青色折线](docs/hardwarefloat-tray-icon.png)

## 运行

在 x64 Windows 10（1809 或更新版本）或 Windows 11 上双击 `HardwareFloat-Setup-1.1.1-x64.exe`。安装后从开始菜单打开 HardwareFloat。程序需要 Windows 自带的 .NET Framework 4.7.2 或更新版本。

要显示 CPU 核心温度，请在安装时勾选官方签名版 [PawnIO](https://pawnio.eu/) 驱动。如果浮窗随后显示“管理员授权测温”，点击并同意 Windows 提示即可。可用的温度和显存读数取决于具体硬件及驱动。可以在 Windows 的“已安装的应用”中卸载 HardwareFloat。PawnIO 是单独安装的共享驱动，可以在同处单独卸载。

已有便携程序或自己从源码构建时，可以在程序目录用 PowerShell 启动浮窗。

```powershell
.\HardwareFloat.exe
```

## 从源码构建

在项目目录打开 PowerShell，运行 `./Build.ps1`。它使用 Windows 的 .NET Framework 编译器，并在首次构建时从官方发布页下载及校验 LibreHardwareMonitor 0.9.6。编译出的 `HardwareFloat.exe` 位于项目根目录，运行时请保留相邻的配置文件和 `lib` 目录。

要生成安装包，运行 `./Build-Installer.ps1 -InnoCompiler 'C:\Program Files (x86)\Inno Setup 6\ISCC.exe'`，将路径改为你的 Inno Setup 6.7 或更新版本的编译器位置。安装包输出到 `dist`。

程序和安装包的版本号来自 `VERSION`。每个版本的改动见 [更新记录](CHANGELOG.md)。

## 许可

HardwareFloat 源码以 [MIT 许可证](LICENSE) 发布。传感器库、PawnIO、安装器以及其他组件的许可和源码见 [第三方许可说明](THIRD-PARTY-NOTICES.md)。
