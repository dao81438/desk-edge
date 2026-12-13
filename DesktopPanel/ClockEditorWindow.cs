using System;
using System.IO;
using System.Security;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;

namespace DesktopPanel;

internal sealed class ClockEditorWindow : ThemedWindow
{
    public ClockEditorWindow(Window owner, PreferencesStore store)
        : base(owner, "文字编辑", 590, 480, 420, 320)
    {
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var input = new TextBox
        {
            Text = store.Value.ClockDraft,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalContentAlignment = VerticalAlignment.Top,
        };
        AutomationProperties.SetName(input, "编辑文字");
        var state = Ui.Note("草稿会自动保存在本机。");
        var export = Ui.Button("另存为 TXT", () =>
        {
            var dialog = new TextExportWindow(this, input.Text);
            if (dialog.ShowDialog() == true)
                state.Text = $"已另存为 {dialog.ExportedPath}";
        }, true);
        export.IsEnabled = input.Text.Length > 0;
        export.HorizontalAlignment = HorizontalAlignment.Right;

        var footer = Ui.Stack(8);
        footer.Children.Add(export);
        footer.Children.Add(state);
        DockPanel.SetDock(footer, Dock.Bottom);
        var layout = new DockPanel();
        layout.Children.Add(footer);
        layout.Children.Add(input);
        SetBody(layout);
        Loaded += (_, _) => { input.Focus(); input.CaretIndex = input.Text.Length; };

        bool pending = false;
        var autosave = new DispatcherTimer(DispatcherPriority.Background, Dispatcher) { Interval = TimeSpan.FromMilliseconds(500) };
        autosave.Tick += (_, _) => Flush();
        input.TextChanged += (_, _) =>
        {
            store.Value.ClockDraft = input.Text;
            pending = true;
            export.IsEnabled = input.Text.Length > 0;
            autosave.Stop();
            autosave.Start();
        };
        Closing += (_, _) => Flush();

        void Flush()
        {
            autosave.Stop();
            if (!pending)
                return;
            pending = !store.Save();
            state.Text = pending ? "无法保存草稿，可以使用「另存为 TXT」。" : "草稿已保存。";
        }
    }
}

internal sealed class TextExportWindow : ThemedWindow
{
    private readonly string text;
    private readonly TextBox directory = Input("保存位置");
    private readonly TextBox fileName = Input("文件名");
    private readonly TextBlock status = Ui.Note("");
    private readonly Button save;
    private readonly Button browse;
    private string? confirmPath;
    private bool writing;

    public string? ExportedPath { get; private set; }

    public TextExportWindow(Window owner, string text)
        : base(owner, "另存为 TXT", 535, 315, 455, 300, resizable: false)
    {
        this.text = text;
        SizeToContent = SizeToContent.Height;
        directory.Text = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        if (directory.Text.Length == 0)
            directory.Text = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        fileName.Text = $"文字-{DateTime.Now:yyyyMMdd-HHmmss}.txt";
        fileName.MaxLength = 255;
        browse = Ui.Button("选择文件夹", () =>
        {
            if (PathPickerWindow.Pick(this, PathPickerKind.Folder, directory.Text) is { } chosen)
                directory.Text = chosen;
        });
        save = Ui.Button("保存", () => _ = ExportAsync(), true);
        save.IsDefault = true;
        var cancel = Ui.Button("取消", Close);
        cancel.IsCancel = true;

        var layout = Ui.Stack();
        layout.Children.Add(Ui.Text("保存位置", 13, true));
        layout.Children.Add(Ui.Split(directory, browse));
        Ui.Gap(layout);
        layout.Children.Add(Ui.Text("文件名", 13, true));
        layout.Children.Add(fileName);
        layout.Children.Add(status);
        var actions = Ui.Buttons(cancel, save);
        actions.HorizontalAlignment = HorizontalAlignment.Right;
        layout.Children.Add(actions);
        SetBody(layout);
        directory.TextChanged += (_, _) => ResetConfirmation();
        fileName.TextChanged += (_, _) => ResetConfirmation();
        Loaded += (_, _) => { fileName.Focus(); fileName.Select(0, fileName.Text.Length - 4); };
        Closing += (_, args) => args.Cancel = writing;
    }

    private static TextBox Input(string label)
    {
        var input = new TextBox();
        AutomationProperties.SetName(input, label);
        return input;
    }

    private void ResetConfirmation()
    {
        if (confirmPath is null)
            return;
        confirmPath = null;
        Ui.SetCaption(save, "保存");
        status.Text = "";
    }

    private async Task ExportAsync()
    {
        if (writing)
            return;

        string folder = directory.Text.Trim().Trim('"');
        string name = fileName.Text.Trim();
        if (!Path.IsPathFullyQualified(folder))
        {
            status.Text = "请选择文件夹，或输入完整的保存路径。";
            return;
        }
        if (!name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
            name += ".txt";
        if (name.Length <= 4 || name.Length > 255 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            name.AsSpan(0, name.IndexOf('.')).Trim().IsEmpty)
        {
            status.Text = "请输入有效的文件名。";
            return;
        }

        string? path = null;
        writing = true;
        save.IsEnabled = browse.IsEnabled = directory.IsEnabled = fileName.IsEnabled = false;
        try
        {
            path = Path.Combine(Path.GetFullPath(folder), name);
            bool overwrite = string.Equals(confirmPath, path, StringComparison.OrdinalIgnoreCase);
            await Task.Run(() => WriteText(path, text, overwrite));
            ExportedPath = path;
        }
        catch (IOException) when (path is not null && confirmPath is null && File.Exists(path))
        {
            confirmPath = path;
            Ui.SetCaption(save, "覆盖文件");
            status.Text = "已有同名文件。再次点击「覆盖文件」即可替换。";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException or ArgumentException or NotSupportedException)
        {
            status.Text = "无法写入文件，请检查保存位置、文件名和写入权限。";
        }
        finally
        {
            writing = false;
            save.IsEnabled = browse.IsEnabled = directory.IsEnabled = fileName.IsEnabled = true;
        }
        if (ExportedPath is not null)
            DialogResult = true;
    }

    private static void WriteText(string destination, string source, bool overwrite)
    {
        string temp = Path.Combine(Path.GetDirectoryName(destination)!, $".desk-edge-{Guid.NewGuid():N}.tmp");
        var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            using (file)
            using (var writer = new StreamWriter(file, new UTF8Encoding(false)))
                writer.Write(source);
            File.Move(temp, destination, overwrite);
        }
        finally
        {
            File.Delete(temp);
        }
    }
}
