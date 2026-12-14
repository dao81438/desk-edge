![Desk Edge · 把常用工具放在屏幕边缘](docs/desk-edge.svg)

# Desk Edge · 桌边面板

[![Windows checks](https://github.com/dao81438/desk-edge/actions/workflows/checks.yml/badge.svg)](https://github.com/dao81438/desk-edge/actions/workflows/checks.yml)
[![Release](https://img.shields.io/github/v/release/dao81438/desk-edge)](https://github.com/dao81438/desk-edge/releases/latest)

**[下载 DesktopPanel.exe](https://github.com/dao81438/desk-edge/releases/latest/download/DesktopPanel.exe)** · [更新记录](https://github.com/dao81438/desk-edge/releases) · [使用指南](docs/guide.md) · [English](docs/english.md)

Desk Edge 是一个独立运行的 Windows 桌面侧边面板。写代码时，按快捷键在项目目录打开终端。开会前，调低音乐软件的音量。临时记下的文字可以留在时钟里，稍后导出为 TXT。做完这些事，把面板收回屏幕边缘，桌面只留一条位置提示。

- **Windows 11 x64** · 简体中文界面，单文件自带 .NET 运行时，无需安装 Codex。
- **七个内置模块** · 每次显示一个，顶部图标切换。面板不在任务栏和 Alt+Tab 列表中占一个位置。
- **两种打开方式** · 呼出完整面板，或直接打开快速搜索。两组全局快捷键各自设置。

## 先看看实际界面

| 黑色半透明 · 默认主题 | 白色半透明 | 午夜蓝紫 |
| :---: | :---: | :---: |
| ![深色时钟](docs/panel-dark.png) | ![浅色时钟](docs/panel-light.png) | ![午夜蓝紫时钟](docs/panel-blue.png) |

以上是 Windows 实际运行截图。为了看清界面，截图开启了**实色背景**、置顶和位置锁定，并把七个模块排在同一行。首次启动显示时钟，设备状态默认隐藏。点击图片可以查看原图。

### 第一次打开

1. 把 EXE 放在准备长期使用的文件夹，双击运行。拖动左上角六个点移到想要的位置，靠近任一屏幕边缘即可吸附。
2. 右下角依次控制置顶、位置锁定和收起。收起后，将鼠标移到短条处，点击出现的箭头展开。找不到短条时，从 Windows 通知区域打开面板。
3. 点击左下角齿轮。在「模块」打开设备状态并调整顺序，在「窗口」录制快捷键。可以单独开启登录自启动和无操作自动收起，等待时间为 5 至 3600 秒。
4. 如果背景窗口的字影响阅读，在「外观 → 配色与透明度」开启**实色背景**。关闭后恢复原来的不透明度。背景、组件和贴边短条可以分开调色，基础字号为 11 至 22。[查看最大字号实图](docs/panel-large.png)

## 七个模块能做什么

> 下面的快捷方式是演示数据。Windows 测试机没有正在播放的媒体、音频输出设备和可用的 Wi-Fi，相关截图展示了设备不可用时的界面。

**时钟** · 可以按时长倒计时，也可以指定本地时间。面板收起后，到点仍会弹出提醒，可延后 5 或 15 分钟。日历在有备注的日期显示摘要，文字编辑区自动保留草稿，可另存为 UTF-8 TXT。一次保留一个待办提醒，程序退出期间不会弹窗，重开后会检查是否过期。

| 快捷启动 | 开发工具 |
| :--- | :--- |
| ![带名称的快捷入口](docs/panel-shortcuts.png) | ![文本转换与代码片段](docs/panel-developer.png) |
| 添加应用、文件夹、网址和命令行。网址可指定浏览器，命令可指定工作目录。概览显示前五项，进「管理」调整顺序。 | 在本机格式化或压缩 JSON、转换 UTF-8 Base64 和 URL 参数。把模板保存为片段，按名称或正文找回。 |

| 媒体控制 | 系统音量 |
| :--- | :--- |
| ![播放器控制](docs/panel-media.png) | ![主音量和混音入口](docs/panel-audio.png) |
| 控制播放、暂停、切歌，可固定播放器。使用 Windows 媒体会话，曲名、封面和可用操作由播放器提供。 | 调整默认输出设备的主音量。在「应用混音」中分别调整已有音频会话的应用，也可单独静音。 |

| 连接管理 | 设备状态 |
| :--- | :--- |
| ![连接管理概览](docs/panel-connections.png) | ![CPU 和内存仪表](docs/panel-device.png) |
| 查看 Wi-Fi、连接已保存的网络，按系统权限切换 Wi-Fi 和蓝牙。首次连接、配对、VPN 和飞行模式可跳转 Windows 设置。 | 概览显示 CPU、内存用量，进入详情查看系统盘空间。有电池的设备还可显示电量和充电状态。 |

## 三个可以直接试的用法

### 带着工作目录打开终端

在「快捷启动 → 管理」添加一个文件夹，例如将 `D:\Projects\Lab` 命名为 `Lab`。点击左下角放大镜，搜索 `Lab`，按 <kbd>Enter</kbd> 打开文件夹，按 <kbd>Ctrl</kbd> + <kbd>Enter</kbd> 在该目录打开命令提示符。

如果选中的是已保存的命令，<kbd>Enter</kbd> 会执行它，<kbd>Ctrl</kbd> + <kbd>Enter</kbd> 只打开工作目录的终端。搜索范围包括已保存的条目、片段和可见模块，无需建立全盘文件索引。

### 边工作边设提醒、查数值

| 在快速搜索中输入 | 结果 |
| --- | --- |
| `25m 休息` 或 `14:30 开会` | 按回车开始倒计时或预约下一次 14:30 |
| `=(128+64)*4` | 计算得到 `768` |
| `0xff` | 换算为十进制 `255`，还可复制二进制或八进制 |
| `now` 或 `1700000000123` | 查看本地时间、Unix 秒与毫秒 |

用 ↑ ↓ 选中结果，回车执行或复制，Esc 关闭。更多格式见[搜索示例](docs/guide.md#试用快速搜索)。

### 复用一段 JSON

打开「开发工具 → 文本转换」，粘贴 `{"course":"CS101","week":3}`，选择缩进后点「转换」。用「保存片段」给输入起名。下次在快速搜索里输入 `CS101`，回车即可复制。转换输入会暂存到退出，主动保存的片段会留在本机。

## 扩展、配置和更新

- **添加模块**　在「面板设置 → 扩展」安装收录项，或填入公开 GitHub 仓库和清单相对路径。可用本仓库的 [专注检查单](extensions/examples/focus-checklist.json) 试用。扩展通过 JSON 定义文本、链接和勾选清单，勾选记录保存在本机。[编写和收录扩展](extensions/README.md)
- **自制主题**　复制[午夜蓝紫](DesktopPanel/Themes/midnight.json)，改名并调整颜色、透明度、圆角和间距，放入 `%LOCALAPPDATA%\DesktopPanel\themes`，点击「重新加载主题」。[主题格式](docs/guide.md#主题与配置)
- **本地数据**　设置、快捷方式、片段、日历备注和文字草稿保存在 `%LOCALAPPDATA%\DesktopPanel\settings.json`。内容是明文，避免保存密钥。安装或更新扩展需要访问 GitHub。[配置损坏时如何恢复](docs/guide.md#数据恢复)
- **更新版本**　从通知区域退出程序，下载新 EXE 替换原文件。若移动了程序且已开启自启动，到「面板设置 → 窗口」更新路径。

## 从源码运行

项目使用 C#、WPF 和 .NET 10。安装 .NET 10 SDK 后，在仓库根目录运行以下命令。第一条是跨平台检查，第二条需要 Windows。

```sh
dotnet run --project tests/PanelChecks -c Release
dotnet run --project DesktopPanel/DesktopPanel.csproj -c Release
```

[单文件打包与验收](docs/guide.md#构建与验证) · [窗口、搜索和刷新机制](docs/engineering.md) · [Windows 自动化检查](https://github.com/dao81438/desk-edge/actions/workflows/checks.yml)
