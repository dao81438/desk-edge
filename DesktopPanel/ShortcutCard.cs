using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;

namespace DesktopPanel;

internal sealed class ShortcutCard(PreferencesStore store, Action showDetails, Action rebuild, Action save) : PanelCard("shortcuts", "快捷启动")
{
    private TextBlock? status;

    public override FrameworkElement Build(bool detailed)
    {
        var column = Ui.Stack();
        if (!detailed)
        {
            var manage = Ui.Button("管理 ›", showDetails);
            column.Children.Add(Ui.Split(Ui.ModuleTitle(Id, Title), manage));
            Ui.Gap(column, 6);
            if (store.Value.Shortcuts.Count == 0)
                column.Children.Add(Ui.Button("添加快捷方式", () => Edit(null), true));
            else
            {
                var links = new System.Windows.Controls.Primitives.UniformGrid
                    { Columns = Math.Min(2, store.Value.Shortcuts.Count) };
                foreach (var item in store.Value.Shortcuts.Take(5))
                {
                    var link = Ui.Button(item.Title, () => Launch(item));
                    link.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                    link.Margin = new Thickness(2);
                    link.ToolTip = item.Title;
                    var row = new DockPanel();
                    var kind = Ui.Icon(Glyph(item.Kind));
                    kind.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
                    kind.Margin = new Thickness(0, 0, 8, 0);
                    row.Children.Add(kind);
                    row.Children.Add(Ui.Text(item.Title));
                    link.Content = row;
                    links.Children.Add(link);
                }
                column.Children.Add(links);
            }
        }
        else
        {
            foreach (var item in store.Value.Shortcuts)
            {
                int index = column.Children.Count;
                var open = Ui.Button(item.Title, () => Launch(item));
                open.ToolTip = item.Target;
                open.HorizontalContentAlignment = HorizontalAlignment.Left;
                var up = Ui.IconButton("\uE70E", "上移 " + item.Title, () => Move(item, -1));
                up.IsEnabled = index > 0;
                var down = Ui.IconButton("\uE70D", "下移 " + item.Title, () => Move(item, 1));
                down.IsEnabled = index < store.Value.Shortcuts.Count - 1;
                var more = Ui.IconButton("\uE712", "编辑 " + item.Title, () => Edit(item));
                var block = Ui.Stack();
                block.Children.Add(Ui.Split(open, Ui.Buttons(up, down, more)));
                block.Children.Add(Ui.Text(KindLabel(item.Kind), 11, muted: true));
                column.Children.Add(Ui.Box(block));
            }
            column.Children.Add(Ui.Button("＋ 添加快捷方式", () => Edit(null), true));
        }
        status = Ui.Note("");
        status.Visibility = Visibility.Collapsed;
        column.Children.Add(status);
        return Ui.Box(column);
    }

    private void Launch(Shortcut item)
    {
        string? error = TryLaunch(item);
        if (status is not null)
        {
            status.Text = error ?? "";
            status.Visibility = error is null ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    internal static string? TryLaunch(Shortcut item, bool openTerminal = false)
    {
        if (!openTerminal && !TargetExists(item.Kind, item.Target))
        {
            return "无法找到「" + item.Title + "」，可在管理中修正目标。";
        }

        try
        {
            if (openTerminal || item.Kind == ShortcutKind.Command)
            {
                if (CommandDirectory(item.Kind == ShortcutKind.Folder ? item.Target : item.WorkingDirectory) is not { } directory)
                {
                    return "命令行的工作目录不可用，请在管理中重新选择。";
                }
                var open = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"))
                {
                    UseShellExecute = false,
                    WorkingDirectory = directory,
                    Arguments = openTerminal ? "/d" : $"/d /s /k \"{item.Target}\"",
                };
                Process.Start(open)?.Dispose();
            }
            else if (item.Kind == ShortcutKind.Website && item.Browser is { } browser)
            {
                if (!BrowserCatalog.IsExecutable(browser))
                {
                    return "指定的浏览器不可用，请在管理中重新选择。";
                }
                var open = new ProcessStartInfo(browser) { UseShellExecute = false };
                open.ArgumentList.Add(item.Target);
                Process.Start(open)?.Dispose();
            }
            else
                Process.Start(new ProcessStartInfo(item.Target) { UseShellExecute = true })?.Dispose();
            return null;
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException or UnauthorizedAccessException)
        {
            return "无法打开「" + item.Title + "」，请检查目标。";
        }
    }

    private void Move(Shortcut item, int direction)
    {
        var items = store.Value.Shortcuts;
        int index = items.FindIndex(candidate => ReferenceEquals(candidate, item));
        int destination = index + direction;
        if (index < 0 || destination < 0 || destination >= items.Count)
            return;
        (items[index], items[destination]) = (items[destination], items[index]);
        save();
        rebuild();
    }

    private void Edit(Shortcut? existing)
    {
        var dialog = new ThemedWindow(Application.Current.MainWindow,
            existing is null ? "添加快捷方式" : "编辑快捷方式", 505, 415, 450, 325)
        {
            SizeToContent = SizeToContent.Height,
        };

        var editor = Ui.Stack();
        var selectedKind = existing?.Kind ?? ShortcutKind.Application;
        var targets = new System.Collections.Generic.Dictionary<ShortcutKind, string>();
        var kinds = Ui.Buttons();
        var name = new TextBox { Text = existing?.Title ?? "", MaxLength = 70, MinHeight = 29, VerticalContentAlignment = VerticalAlignment.Center };
        var target = new TextBox { Text = existing?.Target ?? "", MaxLength = 2048, MinHeight = 29, VerticalContentAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(name, "快捷方式名称");
        var browse = Ui.Button("浏览", Browse);
        var commandSection = Ui.Stack(9);
        var directory = new TextBox
        {
            Text = existing?.WorkingDirectory ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            MaxLength = 2048,
        };
        AutomationProperties.SetName(directory, "工作目录");
        commandSection.Children.Add(Ui.Text("工作目录", 13, true));
        commandSection.Children.Add(Ui.Split(directory, Ui.Button("选择工作目录", () =>
        {
            if (PathPickerWindow.Pick(dialog, PathPickerKind.Folder, directory.Text) is { } path)
                directory.Text = path;
        })));
        commandSection.Children.Add(Ui.Note("使用 Windows 命令提示符运行，执行结束后保留窗口。"));
        var formStatus = Ui.Note("");
        var targetLabel = Ui.Text("", 13, true);
        var browserOptions = new System.Collections.ObjectModel.ObservableCollection<BrowserChoice>
        {
            new("系统默认浏览器", null),
        };
        var browser = new ComboBox
        {
            ItemsSource = browserOptions,
            DisplayMemberPath = nameof(BrowserChoice.Name),
            MinHeight = 30,
        };
        System.Windows.Automation.AutomationProperties.SetName(browser, "网址浏览器");
        bool browsersLoaded = false;
        var browserSection = Ui.Stack(9);
        browserSection.Children.Add(Ui.Text("浏览器", 13, true));
        browserSection.Children.Add(Ui.Split(browser, Ui.Button("浏览其他…", PickBrowser)));
        foreach (var type in Enum.GetValues<ShortcutKind>())
        {
            var option = new RadioButton
            {
                Content = KindLabel(type), IsChecked = selectedKind == type,
                VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 6, 15, 4),
            };
            option.SetResourceReference(Control.ForegroundProperty, "Ink");
            option.Checked += (_, _) =>
            {
                targets[selectedKind] = target.Text;
                selectedKind = type;
                target.Text = targets.TryGetValue(type, out var previous) ? previous : "";
                UpdateTarget();
            };
            kinds.Children.Add(option);
        }
        editor.Children.Add(Ui.Text("类型", 13, true));
        editor.Children.Add(kinds);
        Ui.Gap(editor);
        editor.Children.Add(Ui.Text("名称", 13, true));
        editor.Children.Add(name);
        Ui.Gap(editor);
        editor.Children.Add(targetLabel);
        editor.Children.Add(Ui.Split(target, browse));
        editor.Children.Add(browserSection);
        editor.Children.Add(commandSection);
        editor.Children.Add(formStatus);
        var apply = Ui.Button("保存", Apply, true);
        apply.IsDefault = true;
        var cancel = Ui.Button("取消", () => dialog.Close());
        cancel.IsCancel = true;
        var actions = Ui.Buttons(cancel, apply);
        if (existing is not null)
        {
            var remove = Ui.Button("移除", () =>
            {
                store.Value.Shortcuts.RemoveAll(item => ReferenceEquals(item, existing));
                save();
                dialog.Close();
                rebuild();
            });
            editor.Children.Add(Ui.Split(remove, actions));
        }
        else
        {
            actions.HorizontalAlignment = HorizontalAlignment.Right;
            editor.Children.Add(actions);
        }
        UpdateTarget();
        dialog.SetBody(editor);
        dialog.ShowDialog();

        void UpdateTarget()
        {
            bool website = selectedKind == ShortcutKind.Website;
            bool command = selectedKind == ShortcutKind.Command;
            targetLabel.Text = selectedKind switch
            {
                ShortcutKind.Website => "网址",
                ShortcutKind.Command => "命令",
                ShortcutKind.Folder => "所选文件夹",
                _ => "所选应用或快捷方式",
            };
            AutomationProperties.SetName(target, targetLabel.Text);
            target.IsReadOnly = !website && !command;
            browse.Visibility = website || command ? Visibility.Collapsed : Visibility.Visible;
            commandSection.Visibility = command ? Visibility.Visible : Visibility.Collapsed;
            browserSection.Visibility = website ? Visibility.Visible : Visibility.Collapsed;
            if (website && !browsersLoaded)
            {
                browsersLoaded = true;
                foreach (var installed in BrowserCatalog.Installed())
                    browserOptions.Add(installed);
                SelectBrowser(existing?.Browser);
            }
            formStatus.Text = "";
        }

        void PickBrowser()
        {
            string? initial = (browser.SelectedItem as BrowserChoice)?.Path;
            if (PathPickerWindow.Pick(dialog, PathPickerKind.Browser, initial) is { } path)
                SelectBrowser(path);
        }

        void SelectBrowser(string? path)
        {
            var choice = browserOptions.FirstOrDefault(item => string.Equals(item.Path, path, StringComparison.OrdinalIgnoreCase));
            if (choice is null && path is not null)
            {
                choice = new BrowserChoice(Path.GetFileNameWithoutExtension(path), path);
                browserOptions.Add(choice);
            }
            browser.SelectedItem = choice ?? browserOptions[0];
        }

        void Browse()
        {
            var kind = selectedKind == ShortcutKind.Folder ? PathPickerKind.Folder : PathPickerKind.Application;
            if (PathPickerWindow.Pick(dialog, kind, target.Text) is { } path)
                target.Text = path;
            if (string.IsNullOrWhiteSpace(name.Text) && target.Text.Length > 0)
                name.Text = Path.GetFileNameWithoutExtension(Path.TrimEndingDirectorySeparator(target.Text));
        }

        void Apply()
        {
            var type = selectedKind;
            string destination = target.Text.Trim();
            if (string.IsNullOrWhiteSpace(name.Text))
            {
                formStatus.Text = "请输入快捷方式名称。";
                return;
            }
            if (!TargetExists(type, destination))
            {
                formStatus.Text = type switch
                {
                    ShortcutKind.Folder => "请选择一个现有文件夹。",
                    ShortcutKind.Website => "请输入以 http:// 或 https:// 开头的网址。",
                    ShortcutKind.Command => "请输入一条命令，可包含参数。",
                    _ => "请选择现有应用或 Windows 快捷方式。",
                };
                return;
            }

            string? browserPath = type == ShortcutKind.Website ? (browser.SelectedItem as BrowserChoice)?.Path : null;
            if (browserPath is not null && !BrowserCatalog.IsExecutable(browserPath))
            {
                formStatus.Text = "请选择现有浏览器程序，或使用系统默认浏览器。";
                return;
            }
            string? workingDirectory = type == ShortcutKind.Command ? directory.Text.Trim().Trim('"') : null;
            if (type == ShortcutKind.Command && CommandDirectory(workingDirectory) is null)
            {
                formStatus.Text = "请选择现有的工作目录，目录须在本地盘符或已映射的网络驱动器下。";
                return;
            }
            var item = new Shortcut(name.Text.Trim(), type, destination, browserPath, workingDirectory);
            var items = store.Value.Shortcuts;
            int index = items.FindIndex(candidate => ReferenceEquals(candidate, existing));
            if (index < 0)
                items.Add(item);
            else
                items[index] = item;
            save();
            dialog.Close();
            rebuild();
        }
    }

    private static string? CommandDirectory(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
            return null;
        string path = Environment.ExpandEnvironmentVariables(input);
        // Command Prompt requires a drive-letter working directory, including mapped drives.
        return path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' &&
            Path.IsPathFullyQualified(path) && Directory.Exists(path) ? path : null;
    }

    private static bool TargetExists(ShortcutKind kind, string value) => kind switch
    {
        ShortcutKind.Website => Shortcut.IsWebsite(value),
        ShortcutKind.Command => Shortcut.IsCommand(value),
        ShortcutKind.Folder => Path.IsPathFullyQualified(value) && Directory.Exists(value),
        ShortcutKind.Application => Path.IsPathFullyQualified(value) && File.Exists(value) &&
            new[] { ".exe", ".lnk", ".appref-ms" }.Contains(Path.GetExtension(value), StringComparer.OrdinalIgnoreCase),
        _ => false,
    };

    internal static string Glyph(ShortcutKind kind) => kind switch
    {
        ShortcutKind.Application => "\uE756", ShortcutKind.Folder => "\uE8B7",
        ShortcutKind.Command => "\uE7C5", _ => "\uE71B",
    };

    internal static string KindLabel(ShortcutKind kind) => kind switch
    {
        ShortcutKind.Application => "应用", ShortcutKind.Folder => "文件夹",
        ShortcutKind.Command => "命令行", _ => "网址",
    };
}
