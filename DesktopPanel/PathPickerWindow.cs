using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace DesktopPanel;

internal enum PathPickerKind { Folder, Application, Browser }

internal sealed class PathPickerWindow : ThemedWindow
{
    private sealed record Entry(string Path, string Label, bool Directory);

    private readonly PathPickerKind kind;
    private readonly TextBox address = new() { MaxLength = 32767 };
    private readonly ListBox entries = new() { DisplayMemberPath = nameof(Entry.Label) };
    private readonly TextBlock status = Ui.Note("");
    private readonly Button up;
    private readonly Button accept;
    private string? currentFolder;
    private string? selectedPath;
    private CancellationTokenSource? navigation;
    private bool closed;

    private PathPickerWindow(Window owner, PathPickerKind kind, string? initial)
        : base(owner, kind switch
        {
            PathPickerKind.Folder => "选择文件夹",
            PathPickerKind.Browser => "选择浏览器程序",
            _ => "选择应用或快捷方式",
        }, 630, 535, 460, 350)
    {
        this.kind = kind;
        var body = new DockPanel();
        AutomationProperties.SetName(address, "路径");
        AutomationProperties.SetName(entries, "目录内容");

        var navigationBar = Ui.Stack();
        up = Ui.IconButton("\uE70E", "上一级", () => _ = ParentAsync());
        var root = Ui.Button("此电脑", () => _ = OpenAsync(null));
        var home = Ui.Button("个人文件夹", () => _ = OpenAsync(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)));
        var desktop = Ui.Button("桌面", () => _ = OpenAsync(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)));
        navigationBar.Children.Add(Ui.Buttons(up, root, home, desktop));
        Ui.Gap(navigationBar);
        navigationBar.Children.Add(Ui.Split(address, Ui.Button("前往", () => _ = UseAddressAsync())));
        Ui.Gap(navigationBar);
        DockPanel.SetDock(navigationBar, Dock.Top);
        body.Children.Add(navigationBar);

        var footer = Ui.Stack(5);
        footer.Children.Add(status);
        var cancel = Ui.Button("取消", Close);
        cancel.IsCancel = true;
        accept = Ui.Button(kind == PathPickerKind.Folder ? "选择文件夹" : "选择文件", () => _ = AcceptAsync(), true);
        accept.IsEnabled = up.IsEnabled = false;
        var actions = Ui.Buttons(cancel, accept);
        actions.HorizontalAlignment = HorizontalAlignment.Right;
        footer.Children.Add(actions);
        DockPanel.SetDock(footer, Dock.Bottom);
        body.Children.Add(footer);
        body.Children.Add(entries);
        SetBody(body);

        address.KeyDown += (_, args) =>
        {
            if (args.Key != Key.Enter)
                return;
            args.Handled = true;
            _ = UseAddressAsync();
        };
        entries.MouseDoubleClick += (_, args) =>
        {
            var item = ItemsControl.ContainerFromElement(entries, args.OriginalSource as DependencyObject ?? entries) as ListBoxItem;
            if (item?.Content is Entry entry)
                _ = OpenEntryAsync(entry);
        };
        entries.KeyDown += (_, args) =>
        {
            if (args.Key != Key.Enter || entries.SelectedItem is not Entry entry)
                return;
            args.Handled = true;
            _ = OpenEntryAsync(entry);
        };
        entries.SelectionChanged += (_, _) =>
        {
            if (navigation is null)
                SyncActions();
        };
        Loaded += (_, _) => _ = StartAsync(initial);
        Closed += (_, _) =>
        {
            closed = true;
            navigation?.Cancel();
        };
    }

    public static string? Pick(Window owner, PathPickerKind kind, string? initial = null)
    {
        var picker = new PathPickerWindow(owner, kind, initial);
        return picker.ShowDialog() == true ? picker.selectedPath : null;
    }

    private async Task StartAsync(string? initial)
    {
        if (!string.IsNullOrWhiteSpace(initial) && Path.IsPathFullyQualified(initial))
        {
            var directory = kind == PathPickerKind.Folder ? initial : Path.GetDirectoryName(initial);
            bool exists = directory is not null && await Task.Run(() => Directory.Exists(directory));
            if (closed || currentFolder is not null || navigation is not null || entries.ItemsSource is not null)
                return;
            if (exists)
            {
                await OpenAsync(directory, kind == PathPickerKind.Folder ? null : initial);
                return;
            }
        }

        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        await OpenAsync(string.IsNullOrWhiteSpace(profile) ? null : profile);
    }

    private async Task UseAddressAsync()
    {
        string path = address.Text.Trim().Trim('"');
        if (!Path.IsPathFullyQualified(path))
        {
            status.Text = "请输入完整路径，例如 C:\\Program Files。";
            return;
        }

        if (kind != PathPickerKind.Folder && MatchesExtension(path) && await Task.Run(() => File.Exists(path)))
        {
            Finish(path);
            return;
        }

        await OpenAsync(path);
    }

    private Task ParentAsync() =>
        OpenAsync(currentFolder is null ? null : Directory.GetParent(currentFolder)?.FullName);

    private async Task OpenEntryAsync(Entry entry)
    {
        if (entry.Directory)
            await OpenAsync(entry.Path);
        else
            await AcceptAsync();
    }

    private async Task AcceptAsync()
    {
        if (navigation is not null)
            return;

        var chosen = entries.SelectedItem as Entry;
        if (kind == PathPickerKind.Folder)
        {
            var path = chosen?.Directory == true ? chosen.Path : currentFolder;
            if (path is not null && await Task.Run(() => Directory.Exists(path)))
                Finish(path);
            else
                status.Text = "请先打开或选择一个可访问的文件夹。";
            return;
        }

        if (chosen is null)
            return;
        if (chosen.Directory)
        {
            await OpenAsync(chosen.Path);
            return;
        }
        if (MatchesExtension(chosen.Path) && await Task.Run(() => File.Exists(chosen.Path)))
            Finish(chosen.Path);
        else
            status.Text = "文件已移动或不可访问，请重新选择。";
    }

    private void Finish(string path)
    {
        if (closed)
            return;
        selectedPath = path;
        DialogResult = true;
    }

    private async Task OpenAsync(string? folder, string? select = null)
    {
        if (closed)
            return;

        navigation?.Cancel();
        using var request = new CancellationTokenSource();
        navigation = request;
        accept.IsEnabled = up.IsEnabled = false;
        status.Text = "正在读取位置…";
        try
        {
            string? path = folder is null ? null : Path.GetFullPath(folder);
            Entry[] items = await Task.Run(() => Read(path, request.Token), request.Token);
            if (closed || !ReferenceEquals(navigation, request))
                return;

            currentFolder = path;
            address.Text = path ?? "";
            entries.ItemsSource = items;
            if (select is not null)
                entries.SelectedItem = items.FirstOrDefault(item => item.Path.Equals(select, StringComparison.OrdinalIgnoreCase));
            status.Text = items.Length == 0 ? "此处没有可选的项目。" : "";
        }
        catch (OperationCanceledException) { }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException or ArgumentException or NotSupportedException)
        {
            if (!closed && ReferenceEquals(navigation, request))
                status.Text = "无法打开这个位置，请检查路径或访问权限。";
        }
        finally
        {
            if (ReferenceEquals(navigation, request))
            {
                navigation = null;
                if (!closed)
                    SyncActions();
            }
        }
    }

    private Entry[] Read(string? folder, CancellationToken token)
    {
        if (folder is null)
            return DriveInfo.GetDrives().Select(drive => new Entry(drive.Name, drive.Name, true)).ToArray();

        var found = new List<Entry>();
        foreach (string path in Directory.EnumerateFileSystemEntries(folder))
        {
            token.ThrowIfCancellationRequested();
            FileAttributes attributes;
            try { attributes = File.GetAttributes(path); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException) { continue; }

            bool directory = (attributes & FileAttributes.Directory) != 0;
            if (directory || MatchesExtension(path))
            {
                string name = Path.GetFileName(path);
                found.Add(new Entry(path, directory ? name + "\\" : name, directory));
            }
        }
        return found.OrderByDescending(item => item.Directory).ThenBy(item => item.Label, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }

    private bool MatchesExtension(string path)
    {
        string extension = Path.GetExtension(path).ToLowerInvariant();
        return kind switch
        {
            PathPickerKind.Browser => extension == ".exe",
            PathPickerKind.Application => extension is ".exe" or ".lnk" or ".appref-ms",
            _ => false,
        };
    }

    private void SyncActions()
    {
        up.IsEnabled = currentFolder is not null;
        accept.IsEnabled = entries.SelectedItem is Entry || (kind == PathPickerKind.Folder && currentFolder is not null);
    }
}
