# Rockchip Tools

[English](README.md) | 简体中文

用于 Rockchip 开发板的 Windows 程序。支持泰山派 1M、3M、4M，CM5-IO 和 ROCK 4D，系统为
ARM64 版 Windows 10（19041 及以上）或 Windows 11。

- 查看开发板状态：固件、Windows、驱动、温度
- 更新：驱动、程序自己、Charsiu Desktop；固件只显示新版本，写入要在电脑上用 Maskrom Studio
- 修复：Wi-Fi、SSH、自检；收集诊断信息，生成一个文件用于报告问题
- 托盘和桌面上的监视器，以及 NPU 工具

在[下载页面](https://github.com/gahingwoo/rockchip-tools/releases)下载
`-windows-arm64-setup.exe` 并运行。使用方法、每块板有哪些功能、无法访问 GitHub 时怎么办：
[使用说明](docs/use.zh-CN.md)。

它会取代 woa-rockchip 和 Maskrom Studio 以前附带的 Rockchip Tools（监视器和 NPU 工具），
监视器的设置会保留。

文件没有代码签名，打开时 Windows SmartScreen 会提示。[怎么处理](docs/use.zh-CN.md#smartscreen-提示)。

## 其他 RK3588 板子

ROCK 5B、Orange Pi 5 和其他所有装了 Windows 11 的 RK3588、RK3588S 板子：安装后打开“概览”页，按写着你的板子名字的那张卡片做。
它会装上显卡和视频解码器的驱动，固件里没有显卡也可以，还能再移除。[一步一步来](docs/use.zh-CN.md#其他-rk3588-板子)。

许可证：GPL-2.0-only。
