# HardwareFloat

HardwareFloat 是一个 Windows 半透明硬件浮窗，默认常驻屏幕右上角，约每两秒更新一次。拖动标题栏可以移动，点右上角的 × 或按 Esc 可以关闭。

- **CPU** 显示整体使用率和当前最热核心的温度。把鼠标停在温度上可以查看各核心读数。
- **显卡** 显示独立显存的使用率、已用和总容量、显卡核心温度，以及硬件能提供的显存芯片温度。
- **内存** 显示物理内存的使用率、已用和总容量。

## 运行

在 64 位 Windows 10 或 11 上运行 `HardwareFloat.exe`，程序需要 .NET Framework 4.7.2 或更新版本。CPU 核心温度需要安装官方签名版 [PawnIO](https://pawnio.eu/)。如果浮窗显示“管理员授权测温”，点击并同意 Windows 提示即可。可用的温度和显存读数取决于具体硬件及驱动。

## 从源码构建

在项目目录打开 PowerShell，运行 `./Build.ps1`。它使用 Windows 的 .NET Framework 编译器，并在首次构建时从官方发布页下载及校验 LibreHardwareMonitor 0.9.6。编译出的 `HardwareFloat.exe` 位于项目根目录，运行时请保留相邻的配置文件和 `lib` 目录。

## 许可

HardwareFloat 源码以 [MIT 许可证](LICENSE) 发布。传感器库沿用 [LibreHardwareMonitor 的 MPL 2.0 许可证](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/blob/v0.9.6/LICENSE)，对应源码见 [v0.9.6](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/tree/v0.9.6)。PawnIO 按其官方许可另行提供。
