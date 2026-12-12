using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;

namespace DesktopPanel;

internal enum ClockPage { Timer, Memos, Calendar }

internal sealed class ClockWindow : Window
{
    private readonly PreferencesStore store;
    private readonly Action alarmChanged;
    private readonly CultureInfo culture = CultureInfo.GetCultureInfo("zh-CN");
    private readonly TextBlock status = Ui.Note("");

    public ClockWindow(Window owner, PreferencesStore store, ClockPage page, Action alarmChanged)
    {
        this.store = store;
        this.alarmChanged = alarmChanged;
        Owner = owner;
        Title = page switch { ClockPage.Timer => "定时提醒", ClockPage.Memos => "备忘录", _ => "日历" };
        Width = page == ClockPage.Calendar ? 625 : 455;
        Height = page switch { ClockPage.Calendar => 648, ClockPage.Memos => 530, _ => 345 };
        MinWidth = page == ClockPage.Calendar ? 410 : 345;
        MinHeight = 300;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        SourceInitialized += (_, _) => NativeWindow.Configure(new WindowInteropHelper(this).Handle, false);
        SetResourceReference(BackgroundProperty, "SettingsSurface");
        FontFamily = owner.FontFamily;
        var content = Ui.Stack();
        content.Margin = new Thickness(19, 15, 19, 15);
        content.Children.Add(Ui.Text(Title, 21, true));
        Ui.Gap(content, 10);
        content.Children.Add(page switch
        {
            ClockPage.Timer => BuildTimer(), ClockPage.Memos => BuildMemos(), _ => BuildCalendar(),
        });
        content.Children.Add(status);
        Content = new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }

    private FrameworkElement BuildTimer()
    {
        var body = Ui.Stack();
        var existing = Ui.Note("");
        body.Children.Add(existing);
        var mode = new ComboBox { ItemsSource = new[] { "倒计时（分钟）", "指定时间（24 小时制）" }, SelectedIndex = 0, MinHeight = 30 };
        body.Children.Add(mode);
        Ui.Gap(body);
        var valueLabel = Ui.Text("分钟数 · 1–10080", 13, true);
        var value = Input("分钟数或提醒时间", 8);
        value.Text = "25";
        body.Children.Add(valueLabel);
        body.Children.Add(value);
        Ui.Gap(body);
        body.Children.Add(Ui.Text("提醒内容", 13, true));
        var label = Input("提醒内容", 100);
        body.Children.Add(label);
        Ui.Gap(body, 12);
        var clear = new Button();
        Ui.SetCaption(clear, "取消当前提醒");
        var submit = new Button();
        clear.Click += (_, _) => SetAlarm(null);
        Ui.SetButtonTheme(submit, true);
        submit.Click += (_, _) => Start();
        body.Children.Add(Ui.Buttons(submit, clear));
        mode.SelectionChanged += (_, _) =>
        {
            bool duration = mode.SelectedIndex == 0;
            valueLabel.Text = duration ? "分钟数 · 1–10080" : "时间 · HH:mm";
            value.Text = duration ? "25" : DateTime.Now.AddMinutes(15).ToString("HH:mm", CultureInfo.InvariantCulture);
        };
        Sync();
        return Ui.Box(body);

        void Sync()
        {
            var pending = store.Value.Alarm;
            existing.Text = pending is null ? "当前无定时提醒。" : $"当前提醒 · {pending.Due.ToLocalTime():M月d日 HH:mm} · {pending.Label}";
            clear.IsEnabled = pending is not null;
            Ui.SetCaption(submit, pending is null ? "开始定时" : "替换当前提醒");
        }

        void Start()
        {
            var now = DateTimeOffset.Now;
            DateTimeOffset due;
            if (mode.SelectedIndex == 0)
            {
                if (!int.TryParse(value.Text, out int minutes) || minutes is < 1 or > 10080)
                {
                    status.Text = "请输入 1 到 10080 之间的分钟数。";
                    return;
                }
                due = now.AddMinutes(minutes);
            }
            else
            {
                if (!TimeOnly.TryParseExact(value.Text.Trim(), new[] { "HH:mm", "H:mm" },
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out var at))
                {
                    status.Text = "请输入有效时间，例如 09:30。";
                    return;
                }
                var local = ClockSchedule.NextLocalTime(now.LocalDateTime, at);
                if (TimeZoneInfo.Local.IsInvalidTime(local))
                {
                    status.Text = "本地时钟跳过了该时间，请选择其他时间。";
                    return;
                }
                due = new DateTimeOffset(local);
            }
            SetAlarm(new ClockAlarm(due.ToUniversalTime(), string.IsNullOrWhiteSpace(label.Text) ? "定时提醒" : label.Text.Trim()));
        }

        void SetAlarm(ClockAlarm? next)
        {
            var previous = store.Value.Alarm;
            store.Value.Alarm = next;
            if (!store.Save())
            {
                store.Value.Alarm = previous;
                status.Text = "无法保存定时提醒。";
                return;
            }
            alarmChanged();
            Sync();
            status.Text = next is null ? "已取消提醒。" : "已设置提醒。程序运行期间会在到时通知。";
        }
    }

    private FrameworkElement BuildMemos()
    {
        var body = Ui.Stack();
        var list = Ui.Stack();
        body.Children.Add(list);
        var editor = Input("备忘录内容", 500, 84);
        body.Children.Add(editor);
        Ui.Gap(body);
        int selected = -1;
        var save = new Button();
        Ui.SetCaption(save, "添加备忘录");
        Ui.SetButtonTheme(save, true);
        save.Click += (_, _) => Save();
        body.Children.Add(Ui.Buttons(save, Ui.Button("清空输入", () => Edit(-1))));
        Draw();
        return body;

        void Edit(int index)
        {
            selected = index;
            editor.Text = index < 0 ? "" : store.Value.Memos[index];
            Ui.SetCaption(save, index < 0 ? "添加备忘录" : "保存修改");
            editor.Focus();
        }

        void Draw()
        {
            list.Children.Clear();
            if (store.Value.Memos.Count == 0)
                list.Children.Add(Ui.Note("暂无备忘录。"));
            for (int i = 0; i < store.Value.Memos.Count; i++)
            {
                int index = i;
                var text = Ui.Note(store.Value.Memos[index]);
                text.Margin = new Thickness(0, 0, 6, 0);
                list.Children.Add(Ui.Box(Ui.Split(text, Ui.Buttons(
                    Ui.Button("编辑", () => Edit(index)), Ui.Button("删除", () => Remove(index))))));
            }
        }

        void Save()
        {
            string text = editor.Text.Trim();
            if (text.Length == 0)
            {
                status.Text = "请输入备忘内容。";
                return;
            }
            var items = store.Value.Memos;
            string? previous = selected < 0 ? null : items[selected];
            if (previous is null)
                items.Add(text);
            else
                items[selected] = text;
            if (!store.Save())
            {
                if (previous is null)
                    items.RemoveAt(items.Count - 1);
                else
                    items[selected] = previous;
                status.Text = "无法保存备忘录。";
                return;
            }
            Edit(-1);
            Draw();
            status.Text = "备忘录已保存。";
        }

        void Remove(int index)
        {
            var items = store.Value.Memos;
            string removed = items[index];
            items.RemoveAt(index);
            if (!store.Save())
            {
                items.Insert(index, removed);
                status.Text = "无法删除备忘录。";
                return;
            }
            if (selected == index)
                Edit(-1);
            else if (selected > index)
                selected--;
            Draw();
            status.Text = "已删除备忘录。";
        }
    }

    private FrameworkElement BuildCalendar()
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var selected = today;
        var month = new DateOnly(today.Year, today.Month, 1);
        var drafts = new Dictionary<DateOnly, string>();
        var body = Ui.Stack();
        var monthHeading = Ui.Text("", 17, true);
        var older = Ui.IconButton("\uE76B", "上个月", static () => { });
        var newer = Ui.IconButton("\uE76C", "下个月", static () => { });
        var grid = new Grid();
        var dayHeading = Ui.Text("", 14, true);
        var editor = Input("当日备注", 600, 83);
        older.Click += (_, _) => MoveMonth(-1);
        newer.Click += (_, _) => MoveMonth(1);
        body.Children.Add(Ui.Split(monthHeading, Ui.Buttons(older, Ui.Button("今天", () => Select(today)), newer)));
        Ui.Gap(body);
        for (int column = 0; column < 7; column++)
            grid.ColumnDefinitions.Add(new ColumnDefinition());
        for (int row = 0; row < 7; row++)
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        body.Children.Add(grid);
        Ui.Gap(body, 10);
        body.Children.Add(dayHeading);
        body.Children.Add(editor);
        Ui.Gap(body);
        body.Children.Add(Ui.Buttons(Ui.Button("保存当日备注", SaveNote, true),
            Ui.Button("清除备注", () => { editor.Clear(); SaveNote(); })));
        LoadSelection();
        Draw();
        return body;

        void Select(DateOnly next)
        {
            drafts[selected] = editor.Text;
            selected = next;
            month = new DateOnly(next.Year, next.Month, 1);
            LoadSelection();
            Draw();
        }

        void LoadSelection()
        {
            dayHeading.Text = selected.ToString("yyyy年M月d日 · dddd", culture);
            editor.Text = drafts.TryGetValue(selected, out var draft)
                ? draft : store.Value.CalendarNotes.GetValueOrDefault(selected, "");
        }

        void MoveMonth(int number)
        {
            Select(month.AddMonths(number));
        }

        void Draw()
        {
            grid.Children.Clear();
            monthHeading.Text = month.ToString("yyyy年M月", culture);
            older.IsEnabled = month > DateOnly.MinValue;
            newer.IsEnabled = month < new DateOnly(9999, 12, 1);
            string[] week = ["一", "二", "三", "四", "五", "六", "日"];
            for (int column = 0; column < 7; column++)
            {
                var header = Ui.Text(week[column], 12, muted: true);
                header.HorizontalAlignment = HorizontalAlignment.Center;
                Add(header, 0, column);
            }
            int index = 0;
            foreach (var day in ClockSchedule.MonthGrid(month))
            {
                var cell = Ui.Stack();
                cell.Children.Add(Ui.Text(day.Day.ToString(), 13, true, day.Month != month.Month));
                if (store.Value.CalendarNotes.TryGetValue(day, out var note))
                    cell.Children.Add(Ui.Text(note.Replace('\r', ' ').Replace('\n', ' '), 10, muted: true));
                var button = Ui.Button(day.ToString("yyyy-MM-dd"), () => Select(day), day == selected);
                button.Height = 48;
                button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                if (day == selected)
                {
                    foreach (TextBlock text in cell.Children)
                        text.SetResourceReference(TextBlock.ForegroundProperty, "AccentInk");
                }
                button.Padding = new Thickness(4, 2, 4, 2);
                button.Margin = new Thickness(2);
                button.Content = cell;
                button.ToolTip = note is null ? day.ToString("yyyy-MM-dd") : day.ToString("yyyy-MM-dd") + "\n" + note;
                AutomationProperties.SetName(button, (string)button.ToolTip);
                Add(button, index / 7 + 1, index % 7);
                index++;
            }
        }

        void Add(UIElement element, int row, int column)
        {
            Grid.SetRow(element, row);
            Grid.SetColumn(element, column);
            grid.Children.Add(element);
        }

        void SaveNote()
        {
            var notes = store.Value.CalendarNotes;
            bool existed = notes.TryGetValue(selected, out var previous);
            string value = editor.Text.Trim();
            if (value.Length == 0)
                notes.Remove(selected);
            else
                notes[selected] = value;

            if (!store.Save())
            {
                if (existed)
                    notes[selected] = previous!;
                else
                    notes.Remove(selected);
                status.Text = "无法保存当日备注。";
                return;
            }
            drafts.Remove(selected);
            status.Text = value.Length == 0 ? "已清除当日备注。" : "当日备注已保存。";
            Draw();
        }
    }

    private static TextBox Input(string label, int maxLength, double height = 31)
    {
        var input = new TextBox { MaxLength = maxLength, MinHeight = height };
        if (height > 31)
        {
            input.AcceptsReturn = true;
            input.TextWrapping = TextWrapping.Wrap;
            input.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        }
        AutomationProperties.SetName(input, label);
        return input;
    }
}
