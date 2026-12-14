using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace DesktopPanel;

internal sealed class DeveloperCard(Window owner, PreferencesStore store) : PanelCard("developer", "开发工具")
{
    private string scratch = "";

    public override FrameworkElement Build(bool detailed)
    {
        var body = Ui.Stack();
        body.Children.Add(Ui.ModuleTitle(Id, Title));
        Ui.Gap(body);
        body.Children.Add(Tool("developer", "文本转换", "JSON · Base64 · URL", OpenTools));
        Ui.Gap(body);
        body.Children.Add(Tool("snippet", "代码片段", "搜索、保存和复制模板",
            () => new SnippetWindow(owner, store, null).ShowDialog()));
        return Ui.Box(body);
    }

    private static Button Tool(string icon, string title, string description, Action open)
    {
        var button = Ui.Button(title, open);
        button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        var labels = Ui.Stack();
        labels.Children.Add(Ui.Text(title, 14, true));
        labels.Children.Add(Ui.Text(description, 12, muted: true));
        var row = new DockPanel();
        var mark = PanelIcons.Draw(icon);
        mark.Margin = new Thickness(3, 0, 14, 0);
        mark.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(mark);
        row.Children.Add(labels);
        button.Content = Ui.Split(row, Ui.Icon("\uE76C", 12));
        return button;
    }

    internal void OpenTools()
    {
        var dialog = new ThemedWindow(owner, Title, 610, 595, 490, 440)
        {
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
        };
        var layout = new Grid();
        foreach (var height in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto,
            new GridLength(1, GridUnitType.Star), GridLength.Auto })
            layout.RowDefinitions.Add(new RowDefinition { Height = height });

        var choices = Enum.GetValues<Conversion>();
        var operation = new ComboBox
        {
            ItemsSource = choices.Select(DeveloperTools.Label).ToArray(),
            SelectedIndex = Array.IndexOf(choices, store.Value.LastConversion),
        };
        AutomationProperties.SetName(operation, "转换类型");
        var indent = new ComboBox { ItemsSource = new[] { "2 空格", "4 空格" },
            SelectedIndex = store.Value.JsonIndent == 4 ? 1 : 0, Width = 90 };
        AutomationProperties.SetName(indent, "JSON 缩进");
        var input = CodeBox("输入文本");
        input.Text = scratch;
        var output = CodeBox("转换结果");
        output.IsReadOnly = true;
        var status = Ui.Note("");
        var copy = Ui.Button("复制结果", () => Copy(output.Text, status));
        var reuse = Ui.Button("结果转输入", () => input.Text = output.Text);
        var run = Ui.Button("转换", Transform, true);
        var save = Ui.Button("保存片段", () => new SnippetWindow(dialog, store, input.Text).ShowDialog());
        Add(Ui.Split(operation, Ui.Buttons(indent, Ui.Button("代码片段", LoadSnippet))), 0);
        Add(input, 1);
        Add(Ui.Split(Ui.Buttons(run, save), Ui.Buttons(reuse, copy)), 2);
        Add(output, 3);
        Add(status, 4);
        input.TextChanged += (_, _) => Reset();
        operation.SelectionChanged += (_, _) => Reset();
        indent.SelectionChanged += (_, _) => Reset();
        dialog.Closed += (_, _) =>
        {
            scratch = input.Text;
            store.Value.LastConversion = choices[operation.SelectedIndex];
            store.Value.JsonIndent = indent.SelectedIndex == 1 ? 4 : 2;
            // Persist preferences only. Scratch text stays in memory.
            store.Save();
        };
        Reset();
        dialog.SetBody(layout);
        dialog.ShowDialog();

        void Add(FrameworkElement element, int row)
        {
            Grid.SetRow(element, row);
            layout.Children.Add(element);
        }

        void LoadSnippet()
        {
            var library = new SnippetWindow(dialog, store, null, allowInsert: true);
            if (library.ShowDialog() == true)
                input.Text = library.SelectedText;
        }

        void Reset()
        {
            output.Clear();
            copy.IsEnabled = reuse.IsEnabled = false;
            save.IsEnabled = run.IsEnabled = input.Text.Length > 0;
            indent.Visibility = choices[operation.SelectedIndex] == Conversion.PrettyJson ? Visibility.Visible : Visibility.Collapsed;
            status.Text = "本机处理 · 关闭程序后清空未保存的输入";
        }

        void Transform()
        {
            try
            {
                if (input.Text.Length > 262144)
                {
                    status.Text = "单次转换最多支持 262144 个字符。";
                    return;
                }
                output.Text = DeveloperTools.Transform(choices[operation.SelectedIndex], input.Text, indent.SelectedIndex == 1 ? 4 : 2);
                copy.IsEnabled = reuse.IsEnabled = output.Text.Length > 0;
                status.Text = $"已转换 · {output.Text.Length} 个字符";
            }
            catch (JsonException error)
            {
                status.Text = $"JSON 格式错误，请检查第 {error.LineNumber + 1} 行。";
            }
            catch (Exception error) when (error is FormatException or ArgumentException)
            {
                status.Text = "无法转换，请检查编码和输入内容。";
            }
        }
    }

    internal static TextBox CodeBox(string name)
    {
        var box = new TextBox
        {
            FontFamily = new FontFamily("Cascadia Mono, Consolas, Microsoft YaHei UI"),
            FontSize = 14, AcceptsReturn = true, AcceptsTab = true, TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalContentAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 10, 0, 10),
        };
        AutomationProperties.SetName(box, name);
        return box;
    }

    internal static void Copy(string text, TextBlock status)
    {
        try
        {
            Clipboard.SetText(text);
            status.Text = "已复制。";
        }
        catch (ExternalException)
        {
            status.Text = "剪贴板正在使用，请重试。";
        }
    }
}

internal sealed class SnippetWindow : ThemedWindow
{
    public string SelectedText { get; private set; } = "";

    public SnippetWindow(Window owner, PreferencesStore store, string? initial, bool allowInsert = false)
        : base(owner, "代码片段", 580, 610, 480, 495)
    {
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var layout = new DockPanel();
        var header = Ui.Stack();
        var search = new TextBox();
        AutomationProperties.SetName(search, "搜索片段");
        var list = new ListBox { DisplayMemberPath = nameof(Snippet.Name), Height = 108, Margin = new Thickness(0, 7, 0, 7) };
        AutomationProperties.SetName(list, "片段列表");
        var name = new TextBox { MaxLength = 80 };
        AutomationProperties.SetName(name, "片段名称");
        var code = DeveloperCard.CodeBox("片段内容");
        var feedback = Ui.Note("");
        var remove = new Button();
        var insert = Ui.Button("填入工具", () => { SelectedText = code.Text; DialogResult = true; });
        insert.Visibility = allowInsert ? Visibility.Visible : Visibility.Collapsed;
        var copy = Ui.Button("复制", () => DeveloperCard.Copy(code.Text, feedback));
        var save = new Button();
        Ui.SetCaption(save, "保存");
        Ui.SetButtonTheme(save, true);
        Snippet? current = null;
        bool confirming = false;
        bool modified = false;
        string originalInput = "";
        var create = new Button();
        var discard = new Button();
        Ui.SetCaption(create, "新建");
        Ui.SetCaption(discard, "放弃修改");
        remove.Click += (_, _) => Remove();
        save.Click += (_, _) => Save();
        create.Click += (_, _) => Edit(null);
        discard.Click += (_, _) => Edit(current);
        header.Children.Add(Ui.Text("搜索名称或内容", 13, true));
        header.Children.Add(Ui.Split(search, Ui.Buttons(discard, create)));
        header.Children.Add(list);
        header.Children.Add(Ui.Text("片段名称", 13, true));
        header.Children.Add(name);
        DockPanel.SetDock(header, Dock.Top);
        layout.Children.Add(header);
        var footer = Ui.Stack();
        footer.Children.Add(Ui.Split(remove, Ui.Buttons(copy, insert, save)));
        footer.Children.Add(feedback);
        DockPanel.SetDock(footer, Dock.Bottom);
        layout.Children.Add(footer);
        layout.Children.Add(code);
        SetBody(layout);

        Closing += (_, args) =>
        {
            if (!modified || DialogResult == true)
                return;
            args.Cancel = true;
            feedback.Text = "有未保存的修改。请先保存或点击「放弃修改」。";
        };
        search.TextChanged += (_, _) => Filter();
        list.SelectionChanged += (_, _) =>
        {
            if (list.SelectedItem is Snippet item)
                Edit(item);
        };
        name.TextChanged += (_, _) => Update();
        code.TextChanged += (_, _) => Update();
        Filter();
        originalInput = initial ?? "";
        code.Text = originalInput;
        Loaded += (_, _) => { if (initial is null) search.Focus(); else name.Focus(); };

        void Filter()
        {
            var matches = store.Value.Snippets.Where(item => item.Matches(search.Text.Trim())).ToArray();
            list.ItemsSource = matches;
            if (current is not null && matches.Contains(current))
                list.SelectedItem = current;
            else
                Edit(null);
        }

        void Update()
        {
            confirming = false;
            Ui.SetCaption(remove, "删除");
            remove.IsEnabled = current is not null;
            copy.IsEnabled = insert.IsEnabled = code.Text.Length > 0;
            save.IsEnabled = copy.IsEnabled && !string.IsNullOrWhiteSpace(name.Text);
            modified = name.Text != (current?.Name ?? "") || code.Text != (current?.Body ?? originalInput);
            bool draft = modified || originalInput.Length > 0;
            discard.IsEnabled = draft;
            create.IsEnabled = search.IsEnabled = list.IsEnabled = !draft;
            feedback.Text = draft ? "保存或放弃修改后，可切换片段。" : "";
        }

        void Edit(Snippet? item)
        {
            originalInput = "";
            current = item;
            if (item is null)
                list.SelectedIndex = -1;
            name.Text = item?.Name ?? "";
            code.Text = item?.Body ?? "";
            Update();
        }

        void Save()
        {
            var item = new Snippet(name.Text.Trim(), code.Text);
            if (store.Value.Snippets.Any(other => other != current && other.Name.Equals(item.Name, StringComparison.OrdinalIgnoreCase)))
            {
                feedback.Text = "已有同名片段，请更换名称。";
                return;
            }
            Commit(item);
        }

        void Remove()
        {
            if (confirming)
                Commit(null);
            else
            {
                confirming = true;
                Ui.SetCaption(remove, "确认删除");
                feedback.Text = $"再次点击以删除「{current?.Name}」。";
            }
        }

        void Commit(Snippet? item)
        {
            var previous = store.Value.Snippets;
            var next = previous.Where(entry => entry != current).ToList();
            if (item is not null)
                next.Insert(0, item);
            store.Value.Snippets = next;
            if (!store.Save())
            {
                store.Value.Snippets = previous;
                feedback.Text = "保存失败，请检查本地目录权限。";
                return;
            }
            search.Clear();
            Filter();
            Edit(item);
            list.SelectedItem = item;
            feedback.Text = item is null ? "已删除。" : "片段已保存。";
        }
    }
}
