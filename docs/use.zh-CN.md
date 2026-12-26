# 使用说明

[English](use.md) | 简体中文

## 安装

从[下载页面](https://github.com/gahingwoo/rockchip-tools/releases)下载
`rockchip-tools-<版本>-windows-arm64-setup.exe` 并运行，不需要其他文件。旧的 Rockchip Tools
（包括 Maskrom Studio 安装的）会被替换，监视器的位置和设置会保留。

- **修复**：再运行一次同一个安装程序。
- **卸载**：设置 > 应用 > Rockchip Tools。驱动和模型会保留。
- **换回旧版本**：先卸载新版本。安装程序不会直接降级。
- 不要在它上面再安装旧的工具包（`rk3576-tools-arm64-*.zip`）。如果已经装了，再运行一次安装程序。

### SmartScreen 提示

这些文件没有代码签名证书，所以 Windows 会显示“Windows 已保护你的电脑”。这不表示文件有问题，
只表示 Windows 不认识发布者。要确认文件正确，请与同一版本的 `SHA256SUMS` 比较：

    certutil -hashfile rockchip-tools-<版本>-windows-arm64-setup.exe SHA256

一致后，点“更多信息”，再点“仍要运行”。

## 每块板有哪些功能

| | 泰山派 1M | 泰山派 3M | CM5-IO | ROCK 4D | 泰山派 4M |
|---|---|---|---|---|---|
| 状态、温度、诊断信息 | 有 | 有 | 有 | 有 | 有 |
| 更新驱动 | 有 | 有 | 有 | 有 | 有 |
| 显卡驱动 | 有 | 有 | 有 | 有 | 开发中 |
| NPU 驱动和 NPU 工具 | 无 | 有 | 有 | 有 | 开发中 |
| 修复 Wi-Fi | 有 | 有 | 有 | 无 | 有 |
| 监视器 | 有 | 有 | 有 | 有 | 有 |
| 显示新固件 | 有 | 有 | 有 | 有 | 有 |

其他 RK3588 开发板可以更新芯片的驱动，没有固件。在不是 Rockchip 开发板的电脑上，程序可以打开，
只显示能读到的内容。

## 更新

“立即检查”会询问 GitHub，“全部更新”进行安装。安装前会先列出改动，Windows 会请求管理员权限。

新驱动（包括显卡驱动）只是先准备好，下次重启 Windows 时才生效。重启之前，请不要在设备管理器里
停用或启用设备，否则画面可能卡住。

固件只显示版本，不在这里写入。请在电脑上用
[Maskrom Studio](https://github.com/gahingwoo/maskrom-studio) 写入。

### 无法访问 GitHub 时

版本和校验和来自 `api.github.com`。目前其他服务器上还没有签名的列表，所以无法访问这个地址时，
程序不能更新任何内容，设置了镜像也一样。只有 `api.github.com` 能访问、而 `github.com` 下载很慢或
被阻断时，镜像才有用。

这时请用其他方式下载文件，例如在另一台电脑上：

- Rockchip Tools：下载安装程序并运行。
- 驱动：[woa-rockchip](https://github.com/gahingwoo/woa-rockchip/releases) 的
  `rockchip-drivers-arm64-<版本>.zip`。解压后以管理员身份运行 `install.cmd /online <板子>`，然后重启。
  `<板子>` 是 `tspi1m`、`tspi3m`、`tspi4m`、`cm5io` 或 `rock4d`。

请把每个文件与下载页面上的 SHA-256 比较。

## “SSH”页

- **允许其他电脑用 SSH 登录**：打开或关闭 SSH 服务。没有安装时，Windows 会先下载。打开后，页面上
  会显示要在另一台电脑上输入的命令。
- **修复 SSH**：其他电脑连不上时使用。会启动服务、打开防火墙，并修好缺少或损坏的文件。服务不接受的
  配置会保留为 `sshd_config.bad`。
- **允许用密码登录**：添加公钥以后可以关闭。公钥对这个 Windows 的管理员账户有效。

## “帮助”页

- **修复 Wi-Fi**：检查缺少的驱动、缺少的固件文件和无法启动的设备，并进行修复。缺少固件文件时，
  需要网络（网线），或者放有这些文件的 U 盘。
- **自检**：用 Maskrom Studio 安装的 Windows 才有。
- **收集诊断信息**：在桌面上保存一个 zip 文件，不会上传。文件里可能有设备名称和序列号，公开之前
  请先看一下。

## 监视器

登录后自动启动。右键点托盘图标可以设置：放在桌面上、总在最前，或只在打开时显示。
