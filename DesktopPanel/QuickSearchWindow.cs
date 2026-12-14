using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace DesktopPanel;

internal sealed class QuickSearchWindow : ThemedWindow
{
    private readonly TextBox query = new() { FontSize = 16, MinHeight = 42, MaxLength = 200 };
    private readonly ListBox results = new() { Margin = new Thickness(0, 10, 0, 10) };
    private readonly TextBlock hint = Ui.Note("");
    private readonly Button run;
    private readonly Button terminal;
    private readonly SearchItem[] items;
    private readonly ClockCard clock;
    public Action? SelectedAction { get; private set; }

    public QuickSearchWindow(Window owner, IEnumerable<SearchItem> entries, ClockCard clock)
        : base(owner, "快速搜索", 660, 535, 525, 345)
    {
        this.clock = clock;
        items = entries.ToArray();
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var body = new DockPanel();
        AutomationProperties.SetName(query, "搜索快捷方式、片段或模块");
        AutomationProperties.SetName(results, "搜索结果");
        results.ItemTemplate = (DataTemplate)FindResource("SearchRow");
        VirtualizingPanel.SetVirtualizationMode(results, VirtualizationMode.Recycling);
        DockPanel.SetDock(query, Dock.Top);
        body.Children.Add(query);
        run = Ui.Button("打开", () => Execute(false), true);
        terminal = Ui.Button("打开终端", () => Execute(true));
        terminal.ToolTip = "Ctrl + Enter";
        var footer = Ui.Split(hint, Ui.Buttons(terminal, run));
        DockPanel.SetDock(footer, Dock.Bottom);
        body.Children.Add(footer);
        body.Children.Add(results);
        SetBody(body);
        query.TextChanged += (_, _) => Filter();
        results.SelectionChanged += (_, _) => UpdateSelection();
        results.MouseDoubleClick += (_, args) =>
        {
            if (ItemsControl.ContainerFromElement(results, args.OriginalSource as DependencyObject ?? results) is ListBoxItem)
                Execute(false);
        };
        PreviewKeyDown += OnKey;
        Loaded += (_, _) => query.Focus();
        Filter();
    }

    private SearchItem? Selected => results.SelectedItem as SearchItem;

    private void Filter()
    {
        var matches = SearchItem.Find(items, query.Text);
        string text = query.Text;
        if (text.TrimStart().StartsWith('='))
        {
            ShowCalculation(text.TrimStart()[1..]);
            return;
        }
        if (ClockSchedule.ParseReminder(text, DateTimeOffset.Now) is { } alarm)
        {
            matches = matches.Prepend(new SearchItem(alarm.Label, $"提醒 · {alarm.Due.ToLocalTime():M月d日 HH:mm:ss}",
                "", "\uE917", "设提醒", Execute: () =>
                {
                    var next = ClockSchedule.ParseReminder(text, DateTimeOffset.Now);
                    return next is null ? "时间无效。" : clock.Schedule(next);
                }));
        }
        var answers = QuickAnswers.Find(text, DateTimeOffset.Now).Select(answer =>
            new SearchItem(answer.Value, answer.Description, "", "\uE8C8", "复制", CopyText: answer.Value));
        results.ItemsSource = answers.Concat(matches).ToArray();
        if (results.Items.Count > 0)
        {
            results.SelectedIndex = 0;
            results.ScrollIntoView(results.SelectedItem);
        }
        UpdateSelection();
    }

    private void ShowCalculation(string expression)
    {
        results.ItemsSource = null;
        UpdateSelection();
        try
        {
            string value = Calculator.Evaluate(expression).ToString(System.Globalization.CultureInfo.InvariantCulture);
            results.ItemsSource = new[] { new SearchItem(value, "计算结果", "", "\uE8EF", "复制", CopyText: value) };
            results.SelectedIndex = 0;
        }
        catch (DivideByZeroException) { hint.Text = "除数不能为零。"; }
        catch (OverflowException) { hint.Text = "数字超出计算范围。"; }
        catch (FormatException) { hint.Text = "请输入完整算式，例如 =(128+64)*4"; }
    }

    private void UpdateSelection()
    {
        var entry = Selected;
        run.IsEnabled = entry is not null;
        Ui.SetCaption(run, entry?.Verb ?? "打开");
        terminal.Visibility = entry?.HasTerminal == true ? Visibility.Visible : Visibility.Collapsed;
        hint.Text = entry is null ? "没有匹配项，请换个关键词。" : "↑ ↓ 选择　Enter 执行　Esc 关闭";
        if (string.IsNullOrWhiteSpace(query.Text))
            hint.Text = "试试 25m 休息、now、0xFF 或 =128*4";
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
            Close();
        else if (e.Key == Key.Enter && (query.IsKeyboardFocused || results.IsKeyboardFocusWithin))
        {
            if (!e.IsRepeat)
                Execute(Keyboard.Modifiers == ModifierKeys.Control);
        }
        else if (query.IsKeyboardFocused && results.Items.Count > 0 && e.Key is Key.Up or Key.Down)
        {
            int delta = e.Key == Key.Up ? -1 : 1;
            results.SelectedIndex = Math.Clamp(results.SelectedIndex + delta, 0, results.Items.Count - 1);
            results.ScrollIntoView(results.SelectedItem);
        }
        else
            return;
        e.Handled = true;
    }

    private void Execute(bool openTerminal)
    {
        if (Selected is not { } entry || (openTerminal && !entry.HasTerminal))
            return;
        if (entry.Execute is not null)
        {
            if (entry.Execute() is { } message)
            {
                hint.Text = message;
                return;
            }
        }
        else if (entry.Shortcut is { } shortcut)
        {
            if (ShortcutCard.TryLaunch(shortcut, openTerminal) is { } error)
            {
                hint.Text = error;
                return;
            }
        }
        else if ((entry.CopyText ?? entry.Snippet?.Body) is { } content)
        {
            try { Clipboard.SetText(content); }
            catch (ExternalException)
            {
                hint.Text = "剪贴板正在使用，请重试。";
                return;
            }
        }
        else
            SelectedAction = entry.Open;
        Close();
    }
}
