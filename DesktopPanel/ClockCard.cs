using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace DesktopPanel;

internal sealed class ClockCard : PanelCard
{
    private readonly PreferencesStore store;
    private readonly Window owner;
    private readonly Action<string, string> notify;
    private readonly Action save;
    private readonly DispatcherTimer alarmTimer;
    private readonly CultureInfo culture = CultureInfo.GetCultureInfo("zh-CN");
    private TextBlock? time;
    private TextBlock? secondDigits;
    private TextBlock? date;
    private TextBlock? alarm;
    private TextBlock? todayNote;
    private TextBlock? draftPreview;
    private string? completed;

    public ClockCard(PreferencesStore store, Window owner, Action<string, string> notify, Action save) : base("clock", "时钟")
    {
        this.store = store;
        this.owner = owner;
        this.notify = notify;
        this.save = save;
        alarmTimer = new DispatcherTimer(DispatcherPriority.Normal, owner.Dispatcher);
        alarmTimer.Tick += (_, _) => ArmAlarm();
    }

    public override int RefreshIntervalMilliseconds(bool detailed) => 1000;

    public override FrameworkElement Build(bool detailed)
    {
        var body = Ui.Stack();
        var header = new Grid { MinHeight = 102 };
        System.Windows.Automation.AutomationProperties.SetName(header, Title);
        header.Children.Add((FrameworkElement)Application.Current.FindResource("ClockScenery"));
        time = Ui.Text("", 43, true);
        secondDigits = Ui.Text("", 17, muted: true);
        secondDigits.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
        secondDigits.VerticalAlignment = VerticalAlignment.Bottom;
        secondDigits.Margin = new Thickness(0, 0, 0, 9);
        var digits = Ui.Buttons(time, secondDigits);
        date = Ui.Text("", 13, muted: true);
        var display = Ui.Stack();
        display.Children.Add(digits);
        display.Children.Add(date);
        header.Children.Add(new Viewbox
        {
            Margin = new Thickness(5, 0, 124, 0),
            HorizontalAlignment = HorizontalAlignment.Left,
            StretchDirection = StretchDirection.DownOnly,
            Child = display,
        });
        body.Children.Add(header);
        alarm = Ui.Note("");
        todayNote = Ui.Note("");
        body.Children.Add(alarm);
        body.Children.Add(todayNote);
        Ui.Gap(body, 10);
        var actions = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1 };
        foreach (var (iconId, action) in new[]
        {
            ("timer", Ui.Button("定时", () => Open(ClockPage.Timer))),
            ("calendar", Ui.Button("日历", () => Open(ClockPage.Calendar))),
            ("editor", Ui.Button("文字编辑", OpenEditor)),
        })
        {
            var label = (FrameworkElement)action.Content;
            action.Content = null;
            var icon = new Viewbox { Width = 16, Height = 16, Child = PanelIcons.Draw(iconId, action) };
            action.Content = new Viewbox { StretchDirection = StretchDirection.DownOnly, Child = Ui.Buttons(icon, label) };
            action.MinHeight = 38;
            action.Padding = new Thickness(1, 6, 1, 6);
            action.Margin = new Thickness(3, 0, 3, 0);
            actions.Children.Add(action);
        }
        body.Children.Add(actions);
        draftPreview = Ui.Note("");
        draftPreview.MaxHeight = 38;
        draftPreview.TextTrimming = TextTrimming.CharacterEllipsis;
        body.Children.Add(draftPreview);
        RenderDraftPreview();
        RenderTime();
        return Ui.Box(body);
    }

    public override System.Threading.Tasks.Task RefreshAsync(bool detailed)
    {
        RenderTime();
        return System.Threading.Tasks.Task.CompletedTask;
    }

    public override void Suspend() => (time, secondDigits, date, alarm, todayNote, draftPreview) = (null, null, null, null, null, null);

    public override void Dispose() => alarmTimer.Stop();

    public string? Schedule(ClockAlarm alarm)
    {
        if (store.Value.Alarm is { } current)
            return $"已有提醒「{current.Label}」，请在时钟中取消或替换。";
        store.Value.Alarm = alarm;
        if (!store.Save())
        {
            store.Value.Alarm = null;
            return "无法保存提醒。";
        }
        completed = null;
        ArmAlarm();
        RenderTime();
        return null;
    }

    public void ArmAlarm()
    {
        alarmTimer.Stop();
        if (store.Value.Alarm is not { } pending)
            return;

        TimeSpan remaining = pending.Due - DateTimeOffset.UtcNow;
        if (remaining <= TimeSpan.Zero)
        {
            store.Value.Alarm = null;
            save();
            completed = pending.Label;
            notify("时间到了", pending.Label);
            System.Media.SystemSounds.Asterisk.Play();
            RenderTime();
            return;
        }

        alarmTimer.Interval = TimeSpan.FromMilliseconds(Math.Clamp(remaining.TotalMilliseconds, 10, 60_000));
        alarmTimer.Start();
    }

    private void Open(ClockPage page)
    {
        new ClockWindow(owner, store, page, () =>
        {
            completed = null;
            ArmAlarm();
            RenderTime();
        }).ShowDialog();
        RenderTime();
    }

    private void OpenEditor()
    {
        new ClockEditorWindow(owner, store).ShowDialog();
        RenderDraftPreview();
    }

    private void RenderDraftPreview()
    {
        if (draftPreview is null)
            return;
        var draft = store.Value.ClockDraft.AsSpan().Trim();
        int length = Math.Min(100, draft.Length);
        if (length < draft.Length && char.IsHighSurrogate(draft[length - 1]))
            length--;
        draftPreview.Text = length < draft.Length ? draft[..length].ToString() + "…" : draft.ToString();
        draftPreview.Visibility = draft.IsEmpty ? Visibility.Collapsed : Visibility.Visible;
    }

    private void RenderTime()
    {
        if (time is null || secondDigits is null || date is null || alarm is null || todayNote is null)
            return;
        var now = DateTimeOffset.Now;
        secondDigits.Text = now.ToString("ss", culture);
        string clockText = now.ToString("HH:mm", culture);
        if (time.Text != clockText)
            time.Text = clockText;
        date.Text = now.ToString("yyyy年M月d日 · dddd", culture);

        string? alarmText = null;
        if (store.Value.Alarm is { } pending)
        {
            var left = pending.Due - now;
            int seconds = (int)Math.Clamp(Math.Ceiling(left.TotalSeconds), 0, int.MaxValue);
            alarmText = $"提醒 {pending.Due.ToLocalTime():M月d日 HH:mm} · 剩余 {seconds / 3600:00}:{seconds / 60 % 60:00}:{seconds % 60:00}";
        }
        else if (completed is not null)
            alarmText = "提醒时间已到 · " + completed;

        alarm.Text = alarmText ?? "";
        alarm.Visibility = alarmText is null ? Visibility.Collapsed : Visibility.Visible;
        bool hasNote = store.Value.CalendarNotes.TryGetValue(DateOnly.FromDateTime(now.Date), out var note);
        if (hasNote)
            todayNote.Text = "今日备注 · " + (note!.Length > 85 ? note[..85] + "…" : note);
        todayNote.Visibility = hasNote ? Visibility.Visible : Visibility.Collapsed;
    }
}
