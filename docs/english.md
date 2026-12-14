# Desk Edge for Windows

A keyboard-accessible desktop panel for Windows 11 x64, built with C# and WPF. The current UI is in Simplified Chinese.

[Download DesktopPanel.exe](https://github.com/dao81438/desk-edge/releases/latest/download/DesktopPanel.exe) · [Source](https://github.com/dao81438/desk-edge) · [Example extension](../extensions/examples/focus-checklist.json)

| Dark | Light | Midnight |
| --- | --- | --- |
| ![Dark clock](panel-dark.png) | ![Light clock](panel-light.png) | ![Midnight clock](panel-blue.png) |

Windows screenshots with all seven built-in modules visible and **实色背景** (solid background) enabled. Turn it off under **面板设置 → 外观** to restore your chosen opacity.

The self-contained executable includes the .NET runtime. Launch it and use **面板设置 → 窗口** to record a global shortcut. Drag the handle to dock the panel. The same shortcut expands and collapses it.

- **快速搜索** opens from the magnifier or its own optional global hotkey. Search across saved shortcuts, snippet text and modules. Enter opens the selected item or copies a snippet. Ctrl+Enter opens a command prompt in a saved folder or command working directory. Escape dismisses the search.
- **开发工具** formats JSON with two or four spaces, minifies JSON, converts UTF-8 Base64 and URL components, and searches saved snippets. Conversions run locally. Saved snippets are plain text in the local settings file.
- **快捷启动** launches a command in your project directory or opens a file, folder or website.
- **时钟** includes timers, dated notes and a draft editor with TXT export.
- **媒体控制** controls a Windows media session. Playback support and cover art depend on your player.
- **系统音量** adjusts the master volume and individual app audio sessions.
- **连接管理** provides Wi-Fi and Bluetooth controls, with links to Windows Settings for pairing and permissions.
- **设备状态** shows CPU, memory, disk and battery status. Enable it under **模块**.
- **外观** controls themes, fonts and transparency. **模块** controls order and visibility.
- **扩展** loads a curated directory from GitHub. To try your own card, fork this repository and point the installer at your fork and the path `extensions/examples/focus-checklist.json`.

## Try it

Open search and enter `25m Break` for a countdown, `=(128+64)*4` for arithmetic, or `0xff` for base conversion. Use the arrow keys and Enter to copy a result. Your settings, shortcuts, notes and snippets live in `%LOCALAPPDATA%\DesktopPanel\settings.json` as plain text.

## Contributing

Use the .NET 10 SDK. Run these commands from the repository root.

```sh
dotnet run --project tests/PanelChecks -c Release
dotnet publish DesktopPanel/DesktopPanel.csproj -c Release -p:PublishProfile=WindowsSingleFile
```

The checks run on Windows and Linux. The app runs on Windows. For UI changes, include a screenshot, the display scale and steps to reproduce the behavior in your pull request.
