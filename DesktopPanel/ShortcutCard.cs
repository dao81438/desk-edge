using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace DesktopPanel;

internal sealed class ShortcutCard(PreferencesStore store, Action showDetails, Action rebuild, Action save) : PanelCard("shortcuts", "快捷启动")
{
    private const string FileFilter = "应用或 Windows 快捷方式 (*.exe;*.lnk;*.appref-ms)|*.exe;*.lnk;*.appref-ms";
    private TextBlock? status;

    public override FrameworkElement Build(bool detailed)
    {
        var column = Ui.Stack();
        if (!detailed)
        {
            var manage = Ui.Button("管理 ›", showDetails);
            column.Children.Add(Ui.Split(Ui.Text(Title, 15, true), manage));
            Ui.Gap(column, 6);
            if (store.Value.Shortcuts.Count == 0)
                column.Children.Add(Ui.Button("添加快捷方式", () => Edit(null), true));
            else
            {
                var links = Ui.Buttons(store.Value.Shortcuts.Take(5).Select(item =>
                    (UIElement)Ui.IconButton(Glyph(item.Kind), item.Title, () => Launch(item))).ToArray());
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
        if (!TargetExists(item.Kind, item.Target))
        {
            Show("无法找到「" + item.Title + "」，可在管理中修正目标。");
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(item.Target) { UseShellExecute = true })?.Dispose();
            if (status is not null)
                status.Visibility = Visibility.Collapsed;
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException or UnauthorizedAccessException)
        {
            Show("无法打开「" + item.Title + "」，请检查目标。");
        }
    }

    private void Show(string message)
    {
        if (status is null)
            return;
        status.Text = message;
        status.Visibility = Visibility.Visible;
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
        var dialog = new Window
        {
            Title = existing is null ? "添加快捷方式" : "编辑快捷方式", Width = 424, SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = Application.Current.MainWindow, ShowInTaskbar = false, FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
        };
        dialog.SetResourceReference(Window.BackgroundProperty, "SettingsSurface");
        dialog.SourceInitialized += (_, _) => NativeWindow.Configure(new System.Windows.Interop.WindowInteropHelper(dialog).Handle, false);

        var editor = Ui.Stack();
        editor.Margin = new Thickness(17);
        var selectedKind = existing?.Kind ?? ShortcutKind.Application;
        var targets = new System.Collections.Generic.Dictionary<ShortcutKind, string>();
        var kinds = Ui.Buttons();
        var name = new TextBox { Text = existing?.Title ?? "", MaxLength = 70, MinHeight = 29, VerticalContentAlignment = VerticalAlignment.Center };
        var target = new TextBox { Text = existing?.Target ?? "", MaxLength = 2048, MinHeight = 29, VerticalContentAlignment = VerticalAlignment.Center };
        var browse = Ui.Button("浏览", Browse);
        var formStatus = Ui.Note("");
        var targetLabel = Ui.Text("", 13, true);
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
        dialog.Content = editor;
        dialog.ShowDialog();

        void UpdateTarget()
        {
            bool website = selectedKind == ShortcutKind.Website;
            targetLabel.Text = selectedKind switch
            {
                ShortcutKind.Website => "网址",
                ShortcutKind.Folder => "所选文件夹",
                _ => "所选应用或快捷方式",
            };
            target.IsReadOnly = !website;
            browse.Visibility = website ? Visibility.Collapsed : Visibility.Visible;
            formStatus.Text = "";
        }

        void Browse()
        {
            if (selectedKind == ShortcutKind.Folder)
            {
                var folders = new OpenFolderDialog { Title = "选择文件夹" };
                if (folders.ShowDialog(dialog) == true)
                    target.Text = folders.FolderName;
            }
            else
            {
                var files = new OpenFileDialog { Title = "选择应用或快捷方式", Filter = FileFilter, CheckFileExists = true, DereferenceLinks = false };
                if (files.ShowDialog(dialog) == true)
                    target.Text = files.FileName;
            }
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
                    _ => "请选择现有应用或 Windows 快捷方式。",
                };
                return;
            }

            var item = new Shortcut(name.Text.Trim(), type, destination);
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

    private static bool TargetExists(ShortcutKind kind, string value) => kind switch
    {
        ShortcutKind.Website => Shortcut.IsWebsite(value),
        ShortcutKind.Folder => Path.IsPathFullyQualified(value) && Directory.Exists(value),
        ShortcutKind.Application => Path.IsPathFullyQualified(value) && File.Exists(value) &&
            new[] { ".exe", ".lnk", ".appref-ms" }.Contains(Path.GetExtension(value), StringComparer.OrdinalIgnoreCase),
        _ => false,
    };

    private static string Glyph(ShortcutKind kind) => kind switch
    {
        ShortcutKind.Application => "\uE756", ShortcutKind.Folder => "\uE8B7", _ => "\uE71B",
    };

    private static string KindLabel(ShortcutKind kind) => kind switch
    {
        ShortcutKind.Application => "应用", ShortcutKind.Folder => "文件夹", _ => "网址",
    };
}
