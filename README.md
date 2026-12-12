# Windows 桌面控制面板

面向 Windows 11 x64 的桌面组件。默认放在主屏幕右侧，从任务栏和 Alt+Tab 列表中隐藏。

[下载 Windows 运行包](https://github.com/dao81438/test/releases) · [初版界面预览](docs/desktop-panel-preview.svg)

## 使用

从 Release 下载 `DesktopPanel.exe` 后双击运行。EXE 自带 .NET 运行时。可以先把它保存到准备长期使用的目录。拖动面板标题可以换位置，靠近任何屏幕边缘时吸附。标题栏按钮可切换置顶、锁定位置和收起，收起后将鼠标移到对应的屏幕边缘，箭头出现时点击展开。也可在「面板设置 → 窗口」配置全局展开快捷键。还可从 Windows 通知区域打开面板、打开设置或退出。

在「面板设置 → 窗口」勾选「登录 Windows 后自动启动」，可为当前用户开启自启动，默认关闭。移动 EXE 后可在同处点击「更新路径」。首次运行会在 Windows 临时目录缓存少量原生运行库。

| 卡片 | 操作 |
| --- | --- |
| 媒体控制 | 播放、暂停、切歌，或在播放器选择中固定某款已建立媒体会话的应用。曲名、封面和可用按钮由播放器提供。 |
| 系统音量 | 调节默认输出设备的主音量。打开「应用混音」可分别调节已建立音频会话的应用，也可单独静音。 |
| 快捷启动 | 添加时选择应用、文件夹或网址。应用和文件夹可用系统对话框浏览，网址可直接输入。打开「管理」可排序、编辑或移除快捷方式。 |
| 连接管理 | 查看 Wi-Fi，连接已保存的网络，操作系统允许的 Wi-Fi 和蓝牙开关。首次连接、蓝牙配对和权限不足的操作通过卡片里的 Windows 设置入口处理。VPN 和飞行模式也提供设置入口。 |
| 设备状态 | 在面板设置中启用后可查看 CPU、内存、系统盘空间，以及适用设备的电量和充电状态。 |

## 主题与配置

首次启动使用黑色半透明主题，也可在面板设置中切换到白色半透明。在「配色与透明度」中可分别调整面板背景和组件卡片的颜色、不透明度，并单独恢复主题默认值。位置、主题、外观、展开快捷键、播放器选择、快捷方式和卡片布局保存在 `%LOCALAPPDATA%\DesktopPanel\settings.json`。

新主题可复制内置的 [黑色主题](DesktopPanel/Themes/dark.json) 或 [白色主题](DesktopPanel/Themes/light.json)，用自己的名称保存为 JSON，放到 `%LOCALAPPDATA%\DesktopPanel\themes`。通过「重新加载主题」可在设置中选择新主题。颜色使用 `#RRGGBB` 或 `#AARRGGBB`，透明度用 0 到 1 的小数，圆角和间距单位是 WPF 的设备无关像素。

## 构建与验证

使用 .NET 10 SDK，在仓库根目录执行以下命令。第二条命令可在 Windows 和 Linux 运行，验证几何定位、跨屏吸附、配置恢复、快捷方式校验和 Wi-Fi 数据结构大小。

```text
dotnet publish DesktopPanel/DesktopPanel.csproj -c Release -p:PublishProfile=WindowsSingleFile
dotnet run --project tests/PanelChecks -c Release
```

Windows 真机验收时，验证混合缩放的双屏吸附和断开副屏后的恢复、任务栏与 Alt+Tab 隐藏、快捷操作不抢输入焦点、媒体与混音的双向同步、网络连接与权限回退，以及黑白主题在亮暗壁纸上的表现。
