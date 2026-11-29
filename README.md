# HardwareFloat

[![赞助（待开放）](https://img.shields.io/badge/%E8%B5%9E%E5%8A%A9-%E5%BE%85%E5%BC%80%E6%94%BE-ea4aaa?logo=githubsponsors&logoColor=white)](#赞助)

HardwareFloat 是一个 Windows 半透明硬件浮窗，默认显示在屏幕右上角，约每半秒读取一次硬件。拖动标题栏可以移动，拖动边缘或四角可以调整大小。重复启动会恢复已有浮窗。

- **CPU** 显示整体使用率、当前频率与最高频率，以及最高核心温度。电脑只提供 CPU 封装温度时，界面会标注为「封装温度」。把鼠标停在频率或温度读数上，可以查看可用的各核心读数。
- **显卡** 显示专用显存的使用率、已用和总容量，以及显卡核心温度。显存优先使用 Windows 的专用显存占用读数。
- **内存** 显示物理内存的使用率、已用和总容量。

没有检测到受支持的显卡时，浮窗会收起显卡一栏，继续显示 CPU 和内存。只有核显的电脑会显示驱动提供的读数，缺少独立显存数据时，使用率显示为 `—`。

## 浮窗示例

![HardwareFloat 实测浮窗，显示 CPU、显卡和内存读数](docs/hardwarefloat-preview.png)

- **看 CPU 频率。** `当前频率/最高频率  2.0/5.1GHz` 表示当前采样中最快的核心运行在 2.0 GHz，程序启动后读到的最高单核频率是 5.1 GHz。
- **看显存占用。** 绿色条对应显存使用率，下面显示已用和总容量。同一栏的红条对应显卡核心温度。
- **看内存占用。** 内存一栏同时显示物理内存的使用率、已用和总容量。

常规和极简窗口的五条色条都从窗口左边缘开始，右边缘是满格。蓝、绿、紫条按使用率填充，两条红条分别显示 CPU 和显卡核心温度，以 100 °C 为满格。

标题栏右侧的三个按钮从左到右分别是最小化到托盘、最小化到任务栏和退出。收进托盘后，左击 Windows 右下角通知区域里的图标恢复窗口。如果图标折叠在 `^` 里，先点开隐藏图标。右击托盘图标可以恢复或退出，浮窗有焦点时也可以按 Esc 退出。

![HardwareFloat 托盘图标，带琥珀色内核的切角芯片](docs/hardwarefloat-tray-icon.png)

### 游戏极简模式

从左下角或右下角往里收，窗口宽度缩到 270 个逻辑像素以下时会自动进入极简模式。也可以往上拖，缩到低于常规窗口的最小高度后继续上拖即可切换。极简浮窗保留半透明和置顶，画面里只显示 CPU、GPU、RAM 和色条。把窗口拉宽或拉高即可恢复详细读数。

![HardwareFloat 极简浮窗，依次显示蓝、红、绿、红、紫五条色条](docs/hardwarefloat-compact.png)

蓝条显示 CPU 使用率，绿条显示显存占用率，紫条显示内存占用率。两条红色温度条分别对应 CPU 和显卡核心，范围为 0 至 100 °C。改变窗口宽度时，色条会按比例变长或变短。缺少传感器读数时，该色条为空。右击可以展开常规窗口、收进托盘或退出。

## 运行

在 x64 Windows 10（1809 或更新版本）或 Windows 11 上双击 `HardwareFloat-Setup-1.2.8-x64.exe`。安装后从开始菜单打开 HardwareFloat。程序需要 Windows 自带的 .NET Framework 4.7.2 或更新版本。

CPU 核心温度和频率可能需要官方签名版 [PawnIO](https://pawnio.eu/) 驱动和管理员权限。可在安装时勾选驱动，看到“管理员授权”后点击并同意 Windows 提示。可用的读数取决于具体硬件及驱动。可以在 Windows 的“已安装的应用”中卸载 HardwareFloat，PawnIO 可在同处单独卸载。

已有便携程序或自己从源码构建时，可以在程序目录用 PowerShell 启动浮窗。

```powershell
.\HardwareFloat.exe
```

## 从源码构建

在项目目录打开 PowerShell，运行 `./Build.ps1`。它使用 Windows 的 .NET Framework 编译器，并在首次构建时从官方发布页下载及校验 LibreHardwareMonitor 0.9.6。编译出的 `HardwareFloat.exe` 位于项目根目录，运行时请保留相邻的配置文件和 `lib` 目录。

要生成安装包，运行 `./Build-Installer.ps1 -InnoCompiler 'C:\Program Files (x86)\Inno Setup 6\ISCC.exe'`，将路径改为你的 Inno Setup 6.7 或更新版本的编译器位置。安装包输出到 `dist`。

程序和安装包的版本号来自 `VERSION`。每个版本的改动见 [更新记录](CHANGELOG.md)。

## 赞助

HardwareFloat 达到 500 Stars 后开放赞助，届时会在这里公布赞助入口。

## 许可

HardwareFloat 源码以 [MIT 许可证](LICENSE) 发布。传感器库、PawnIO、安装器以及其他组件的许可和源码见 [第三方许可说明](THIRD-PARTY-NOTICES.md)。
