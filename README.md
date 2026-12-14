# Desk Edge · 桌边面板

[![Windows checks](https://github.com/dao81438/desk-edge/actions/workflows/checks.yml/badge.svg)](https://github.com/dao81438/desk-edge/actions/workflows/checks.yml)
[![Release](https://img.shields.io/github/v/release/dao81438/desk-edge)](https://github.com/dao81438/desk-edge/releases/latest)

![Desk Edge 贴边面板与时钟设计预览](docs/desk-edge.svg)

**[下载 DesktopPanel.exe](https://github.com/dao81438/desk-edge/releases/latest/download/DesktopPanel.exe)**　·　[更新记录](https://github.com/dao81438/desk-edge/releases)　·　[使用指南](docs/guide.md)　·　[English](docs/english.md)

把时钟、项目入口和常用工具放在屏幕边缘。用快捷键展开面板，或直接搜索文件夹、运行常用命令、复制代码片段。适用于 **Windows 11 x64**，单文件自带 .NET 运行时。

## 选一套主题

![三款内置主题设计预览，从左到右为黑色半透明、白色半透明和午夜蓝紫](docs/themes.svg)

*内置主题设计预览，默认使用黑色半透明。*

在「面板设置 → 外观」切换主题。背景、卡片和贴边短条可以分别调整颜色与透明度。可自选字体，基础字号可调范围为 11 到 22。

## 第一次打开

1. **放到顺手的位置**　双击运行，拖动左上角手柄靠近任意屏幕边缘。点右下角箭头收起，鼠标移到短条处即可看到展开箭头。
2. **设好快捷键**　在「面板设置 → 窗口」分别录制面板收放和快速搜索的组合键。面板收起后也能直接搜索。
3. **留下常用模块**　点顶部图标切换模块。在「面板设置 → 模块」调整顺序、隐藏模块，或打开默认隐藏的设备状态。

## 用一次快速搜索

点左下角的放大镜，输入 `25m 休息`，按 <kbd>Enter</kbd>。25 分钟后，即使面板已收起，提醒也会弹出。

![快速搜索设计预览，展示项目、命令和代码片段的搜索结果](docs/quick-search.svg)

| 试着输入 | 可以做什么 |
| --- | --- |
| 已添加的项目文件夹名 | 按 <kbd>Enter</kbd> 打开文件夹，按 <kbd>Ctrl</kbd> + <kbd>Enter</kbd> 在该目录打开命令提示符 |
| 代码片段名或正文 | 选中片段，按 <kbd>Enter</kbd> 复制 |
| `14:30 开会` | 设置下一次本地时间 14:30 的提醒 |
| `=(128+64)*4`、`0xff`、`now` | 计算表达式、换算进制或转换时间戳，按方向键选择要复制的结果 |

## 更多功能

- **时钟**　用日历记录日期备注，编辑自动保存的草稿，或另存为 TXT。
- **开发工具与快捷启动**　[格式化 JSON、转换 Base64、保存片段](docs/guide.md#文本转换与代码片段)，为网址指定浏览器，为命令指定工作目录。
- **媒体与系统**　切换播放器，单独调节应用音量，管理 Wi-Fi 和蓝牙，查看 CPU、内存和电池状态。

[模块与操作说明](docs/guide.md#面板操作与模块) · [自定义主题](docs/guide.md#主题与配置) · [数据恢复](docs/guide.md#数据恢复) · [制作扩展](extensions/README.md) · [构建与验证](docs/guide.md#构建与验证) · [实现说明](docs/engineering.md)
