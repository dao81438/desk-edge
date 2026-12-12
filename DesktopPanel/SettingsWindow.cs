using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Forms = System.Windows.Forms;

namespace DesktopPanel;

internal sealed class SettingsWindow : Window
{
    private readonly PanelWindow panel;
    private readonly PreferencesStore store;
    private readonly ThemeCatalog themes;
    private readonly StackPanel cardRows;
    private readonly StackPanel themeRows;
    private readonly Action syncBackground;
    private readonly Action syncCards;
    private readonly Action syncEdgeMarker;
    private readonly TextBlock status;
    private readonly CheckBox snap;
    private readonly CheckBox locked;
    private readonly CheckBox pinned;
    private bool syncing;

    public SettingsWindow(PanelWindow panel, PreferencesStore store, ThemeCatalog themes)
    {
        this.panel = panel;
        this.store = store;
        this.themes = themes;
        Title = "面板设置";
        FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI");
        Owner = panel;
        ShowInTaskbar = false;
        Width = 565;
        Height = 640;
        MinWidth = 475;
        MinHeight = 410;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        SourceInitialized += (_, _) => NativeWindow.Configure(new WindowInteropHelper(this).Handle, false);
        SetResourceReference(BackgroundProperty, "SettingsSurface");

        var layout = new DockPanel();
        layout.Margin = new Thickness(20, 16, 20, 16);
        var header = Ui.Stack();
        header.Children.Add(Ui.Text("面板设置", 23, true));
        Ui.Gap(header, 12);
        DockPanel.SetDock(header, Dock.Top);
        layout.Children.Add(header);

        var appearance = Ui.Stack();
        appearance.Children.Add(Ui.Text("主题", 16, true));
        Ui.Gap(appearance);
        themeRows = Ui.Stack();
        appearance.Children.Add(themeRows);
        appearance.Children.Add(Ui.Buttons(Ui.Button("打开主题文件夹", OpenThemes), Ui.Button("重新加载主题", ReloadThemes)));
        Ui.Gap(appearance, 17);
        appearance.Children.Add(BuildTypeface());
        appearance.Children.Add(Ui.Text("配色与透明度", 16, true));
        Ui.Gap(appearance);
        var background = BuildAppearance("面板背景", AppearanceLayer.Background);
        syncBackground = background.Sync;
        appearance.Children.Add(background.View);
        var components = BuildAppearance("组件卡片", AppearanceLayer.Cards);
        syncCards = components.Sync;
        appearance.Children.Add(components.View);
        var marker = BuildAppearance("贴边位置提示", AppearanceLayer.EdgeMarker);
        syncEdgeMarker = marker.Sync;
        appearance.Children.Add(marker.View);

        var window = Ui.Stack();
        window.Children.Add(Ui.Text("位置与显示", 16, true));
        Ui.Gap(window);
        var general = Ui.Stack();
        snap = AddToggle(general, "贴边吸附", UpdateWindow);
        locked = AddToggle(general, "锁定位置", UpdateWindow);
        pinned = AddToggle(general, "始终置顶", UpdateWindow);
        window.Children.Add(Ui.Box(general));
        window.Children.Add(Ui.Box(BuildHotKey()));
        window.Children.Add(Ui.Box(BuildAutoHide()));
        window.Children.Add(Ui.Box(BuildAutoStart()));

        var modules = Ui.Stack();
        modules.Children.Add(Ui.Text("模块顺序与显示", 16, true));
        Ui.Gap(modules);
        cardRows = Ui.Stack();
        modules.Children.Add(cardRows);

        status = Ui.Note("");
        DockPanel.SetDock(status, Dock.Bottom);
        layout.Children.Add(status);
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        layout.Children.Add(scroll);
        Button[] tabButtons = new Button[3];
        FrameworkElement[] pages = [appearance, window, modules];
        string[] titles = ["外观", "窗口", "模块"];
        for (int i = 0; i < titles.Length; i++)
        {
            int page = i;
            tabButtons[i] = Ui.Button(titles[i], () => ShowPage(page));
            tabButtons[i].MinWidth = 79;
        }
        header.Children.Add(Ui.Buttons(tabButtons));
        Ui.Gap(header, 16);
        Content = layout;
        ShowPage(0);

        void ShowPage(int index)
        {
            scroll.Content = pages[index];
            scroll.ScrollToTop();
            status.Text = "";
            for (int i = 0; i < tabButtons.Length; i++)
                Ui.SetButtonTheme(tabButtons[i], i == index);
        }
        SyncWindowOptions();
        RenderThemes();
        RenderCards();
    }

    public void SyncWindowOptions()
    {
        syncing = true;
        snap.IsChecked = store.Value.Snap;
        locked.IsChecked = store.Value.Locked;
        pinned.IsChecked = store.Value.Pinned;
        syncing = false;
    }

    private void UpdateWindow()
    {
        if (!syncing)
            panel.UpdateWindow(snap.IsChecked == true, locked.IsChecked == true, pinned.IsChecked == true);
    }

    private void RenderThemes()
    {
        themeRows.Children.Clear();
        var choices = themes.Choices.ToArray();
        string current = choices.Any(choice => choice.Key == store.Value.Theme) ? store.Value.Theme : "dark";
        var defaults = Ui.Buttons();
        defaults.Margin = new Thickness(0, 0, 0, 8);
        foreach (var choice in choices)
        {
            bool active = current == choice.Key;
            var option = Ui.Button(choice.Name + (active ? "  ✓" : ""), () =>
            {
                panel.SelectTheme(choice.Key);
                RenderThemes();
                syncBackground();
                syncCards();
                syncEdgeMarker();
            }, active);
            if (choice.Key is "dark" or "light")
            {
                if (defaults.Children.Count > 0)
                    option.Margin = new Thickness(7, 0, 0, 0);
                defaults.Children.Add(option);
            }
            else
            {
                option.Margin = new Thickness(0, 0, 0, 7);
                option.HorizontalContentAlignment = HorizontalAlignment.Left;
                themeRows.Children.Add(option);
            }
        }
        themeRows.Children.Insert(0, defaults);
    }

    private void ReloadThemes()
    {
        themes.Reload();
        if (!themes.Choices.Any(choice => choice.Key == store.Value.Theme))
            panel.SelectTheme("dark");
        else
            themes.Apply(store.Value);
        RenderThemes();
        syncBackground();
        syncCards();
        syncEdgeMarker();
        status.Text = "主题已重新加载。";
    }

    private FrameworkElement BuildTypeface()
    {
        const string systemDefault = "系统默认字体";
        var body = Ui.Stack();
        body.Children.Add(Ui.Text("面板字体", 16, true));
        Ui.Gap(body);
        string[] families = Fonts.SystemFontFamilies.Select(font => font.Source).Distinct()
            .OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase).Prepend(systemDefault).ToArray();
        var font = new ComboBox { ItemsSource = families, MinHeight = 31 };
        var size = new TextBox { Width = 58, MaxLength = 2, MinHeight = 30 };
        var color = new TextBox { Width = 110, MaxLength = 7, MinHeight = 30 };
        AutomationProperties.SetName(font, "面板字体系列");
        AutomationProperties.SetName(size, "面板基础字号");
        AutomationProperties.SetName(color, "面板文字颜色");
        body.Children.Add(Ui.Split(Ui.Text("字体"), font));
        Ui.Gap(body, 6);
        body.Children.Add(Ui.Buttons(Ui.Text("字号"), size, Ui.Text("颜色"), color, Ui.Button("选颜色", PickColor)));
        Ui.Gap(body, 8);
        var preview = Ui.Note("桌面控制 · 18:42 · 今日备注");
        preview.HorizontalAlignment = HorizontalAlignment.Left;
        body.Children.Add(preview);
        body.Children.Add(Ui.Buttons(Ui.Button("应用字体", Apply, true), Ui.Button("恢复默认", Reset)));
        Sync();
        size.TextChanged += (_, _) => UpdatePreview();
        color.TextChanged += (_, _) => UpdatePreview();
        font.SelectionChanged += (_, _) => UpdatePreview();
        return Ui.Box(body);

        void Sync()
        {
            var selected = store.Value.Typeface;
            font.SelectedItem = selected.Family ?? systemDefault;
            if (font.SelectedIndex < 0)
                font.SelectedIndex = 0;
            size.Text = selected.Size.ToString();
            color.Text = selected.Color ?? "";
            UpdatePreview();
        }

        void UpdatePreview()
        {
            preview.FontFamily = font.SelectedIndex > 0 ? new FontFamily((string)font.SelectedItem) : FontFamily;
            if (int.TryParse(size.Text, out int value) && value is >= PanelTypeface.MinimumSize and <= PanelTypeface.MaximumSize)
                preview.FontSize = value;
            if (LayerAppearance.IsRgb(color.Text.Trim()))
                preview.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color.Text.Trim()));
            else
                preview.SetResourceReference(TextBlock.ForegroundProperty, "Ink");
        }

        void PickColor()
        {
            using var picker = new Forms.ColorDialog
            {
                FullOpen = true,
                Color = LayerAppearance.IsRgb(color.Text) ? System.Drawing.ColorTranslator.FromHtml(color.Text) : System.Drawing.Color.White,
            };
            if (picker.ShowDialog(new DialogOwner(new WindowInteropHelper(this).Handle)) == Forms.DialogResult.OK)
                color.Text = $"#{picker.Color.R:X2}{picker.Color.G:X2}{picker.Color.B:X2}";
        }

        void Apply()
        {
            string hex = color.Text.Trim();
            if (!int.TryParse(size.Text, out int value) || value is < PanelTypeface.MinimumSize or > PanelTypeface.MaximumSize ||
                (hex.Length > 0 && !LayerAppearance.IsRgb(hex)))
            {
                status.Text = "字号范围为 11–22。文字颜色可留空跟随主题，或使用 #RRGGBB。";
                return;
            }
            panel.SetTypeface(new PanelTypeface(font.SelectedIndex > 0 ? (string)font.SelectedItem : null,
                hex.Length == 0 ? null : hex, value));
            status.Text = "已更新面板字体。";
        }

        void Reset()
        {
            panel.SetTypeface(new PanelTypeface(null, null));
            Sync();
            status.Text = "已恢复默认字体。";
        }
    }

    private FrameworkElement BuildAutoHide()
    {
        var section = Ui.Stack();
        var enabled = Toggle("一段时间未点击面板时自动收起");
        enabled.IsChecked = store.Value.AutoHide;
        section.Children.Add(enabled);
        var seconds = new TextBox
        {
            Text = store.Value.AutoHideSeconds.ToString(),
            Width = 66, MaxLength = 4, MinHeight = 30, VerticalContentAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetName(seconds, "自动收起等待秒数");
        var feedback = Ui.Note($"等待 {AutoHideDuration.MinimumSeconds}–{AutoHideDuration.MaximumSeconds} 秒。");
        var save = Ui.Button("保存时长", SaveDuration);
        var row = Ui.Buttons(seconds, Ui.Text("秒"), save);
        section.Children.Add(row);
        section.Children.Add(feedback);
        enabled.Click += (_, _) => panel.UpdateAutoHide(enabled.IsChecked == true, store.Value.AutoHideSeconds);
        seconds.KeyDown += (_, args) =>
        {
            if (args.Key == Key.Enter)
            {
                args.Handled = true;
                SaveDuration();
            }
        };
        return section;

        void SaveDuration()
        {
            if (!int.TryParse(seconds.Text, out int value) || !AutoHideDuration.IsValid(value))
            {
                feedback.Text = $"请输入 {AutoHideDuration.MinimumSeconds} 到 {AutoHideDuration.MaximumSeconds} 之间的秒数。";
                return;
            }
            panel.UpdateAutoHide(enabled.IsChecked == true, value);
            seconds.Text = value.ToString();
            feedback.Text = $"已保存等待时长：{value} 秒。";
        }
    }

    private FrameworkElement BuildAutoStart()
    {
        var section = Ui.Stack();
        var enabled = Toggle("登录 Windows 后自动启动");
        var feedback = Ui.Note("");
        var update = new Button();
        Ui.SetCaption(update, "更新路径");
        update.Click += (_, _) => Apply(true);
        section.Children.Add(Ui.Split(enabled, update));
        section.Children.Add(feedback);
        enabled.Click += (_, _) => Apply(enabled.IsChecked == true);
        Sync(AutoStart.Read());
        return section;

        void Apply(bool desired)
        {
            bool saved = AutoStart.SetEnabled(desired);
            Sync(AutoStart.Read());
            if (!saved)
                feedback.Text = "Windows 未能保存启动设置。";
        }

        void Sync(AutoStart.State state)
        {
            enabled.IsChecked = state.Enabled;
            enabled.IsEnabled = state.Available;
            update.Visibility = state.Available && state.Enabled && !state.MatchesCurrentPath
                ? Visibility.Visible : Visibility.Collapsed;
            feedback.Text = !state.Available ? "当前无法读取启动设置。" :
                state.Enabled && !state.MatchesCurrentPath ? "已登记的启动路径与当前 EXE 不同。" :
                "仅为当前 Windows 用户设置。";
        }
    }

    private FrameworkElement BuildHotKey()
    {
        var section = Ui.Stack();
        section.Children.Add(Ui.Text("展开快捷键", 14, true));
        var hint = Ui.Note("");
        var capture = new TextBox
        {
            IsReadOnly = true, MinHeight = 31, VerticalContentAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetName(capture, "输入展开快捷键组合");
        var clear = new Button();
        Ui.SetCaption(clear, "清除");
        clear.Click += (_, _) =>
        {
            panel.SetOpenHotKey(null);
            Update();
            hint.Text = "展开快捷键已关闭。";
        };
        Ui.Gap(section, 5);
        section.Children.Add(Ui.Split(capture, clear));
        section.Children.Add(hint);
        capture.PreviewKeyDown += (_, args) =>
        {
            var key = args.Key == Key.System ? args.SystemKey : args.Key;
            if (key is Key.Tab or Key.Escape)
                return;

            args.Handled = true;
            if (args.IsRepeat || key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
                or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
                return;

            var chord = new PanelHotKey((HotKeyModifiers)Keyboard.Modifiers, (uint)KeyInterop.VirtualKeyFromKey(key));
            if (!chord.IsValid)
            {
                hint.Text = "请用 Ctrl、Alt 或 Win 搭配字母、数字、空格、方向键或功能键。";
                return;
            }

            if (!panel.SetOpenHotKey(chord))
            {
                hint.Text = $"{chord.Display()} 已被占用或为系统保留，请换一个组合。";
                return;
            }

            Update();
            hint.Text = "已设置。按此快捷键可展开面板。";
        };
        Update();
        return section;

        void Update()
        {
            var current = store.Value.OpenHotKey;
            capture.Text = current?.Display() ?? "点击这里，然后按键";
            clear.IsEnabled = current is not null;
            hint.Text = current is not null && !panel.HasOpenHotKey
                ? "已保存的快捷键当前无法注册，请重新设置。"
                : "按下组合键后立即生效。";
        }
    }

    private (FrameworkElement View, Action Sync) BuildAppearance(string title, AppearanceLayer layer)
    {
        var section = Ui.Stack();
        section.Children.Add(Ui.Text(title, 14, true));
        Ui.Gap(section, 5);
        if (layer == AppearanceLayer.EdgeMarker)
        {
            var sample = new Border { Width = 28, Height = 4, CornerRadius = new CornerRadius(2), VerticalAlignment = VerticalAlignment.Center };
            sample.SetResourceReference(Border.BackgroundProperty, "EdgeMarker");
            section.Children.Add(Ui.Buttons(Ui.Text("预览", 12, muted: true), sample));
            Ui.Gap(section, 6);
        }
        var hex = new TextBox { MaxLength = 7, MinHeight = 31, VerticalContentAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(hex, title + "颜色");
        var pick = Ui.Button("选颜色", PickColor);
        section.Children.Add(Ui.Split(hex, pick));
        Ui.Gap(section, 5);
        var opacity = new Slider { TickFrequency = 1, IsSnapToTickEnabled = true };
        AutomationProperties.SetName(opacity, title + "不透明度");
        var percentage = Ui.Text("", 12, muted: true);
        opacity.ValueChanged += (_, args) => percentage.Text = $"不透明度 {args.NewValue:0}%";
        section.Children.Add(Ui.Split(opacity, percentage));
        Ui.Gap(section, 5);
        var feedback = Ui.Note("");
        feedback.Visibility = Visibility.Collapsed;
        var apply = Ui.Button("应用", Apply, true);
        AutomationProperties.SetName(apply, title + "应用");
        section.Children.Add(Ui.Buttons(apply, Ui.Button(layer == AppearanceLayer.EdgeMarker ? "恢复默认" : "恢复主题默认", Reset)));
        section.Children.Add(feedback);
        Sync();
        return (Ui.Box(section), Sync);

        void Sync()
        {
            var selected = themes.Layer(store.Value, layer);
            hex.Text = "#" + selected.Color[^6..];
            opacity.Value = Math.Round(selected.Opacity * 100);
            percentage.Text = $"不透明度 {opacity.Value:0}%";
            feedback.Visibility = Visibility.Collapsed;
        }

        void Apply()
        {
            string color = hex.Text.Trim();
            if (!LayerAppearance.IsRgb(color))
            {
                feedback.Text = "请输入 #RRGGBB 格式的颜色，或点击选颜色。";
                feedback.Visibility = Visibility.Visible;
                return;
            }

            var current = themes.Layer(store.Value, layer);
            var saved = store.Value.GetAppearance(layer);
            string? newColor = color.Equals("#" + current.Color[^6..], StringComparison.OrdinalIgnoreCase)
                ? saved?.Color : color.ToUpperInvariant();
            double? newOpacity = opacity.Value == Math.Round(current.Opacity * 100)
                ? saved?.Opacity : opacity.Value / 100;
            panel.SetAppearance(layer, new LayerAppearance(newColor, newOpacity));
            Sync();
        }

        void Reset()
        {
            panel.SetAppearance(layer, null);
            Sync();
        }

        void PickColor()
        {
            using var picker = new Forms.ColorDialog
            {
                FullOpen = true,
                Color = LayerAppearance.IsRgb(hex.Text) ? System.Drawing.ColorTranslator.FromHtml(hex.Text) : System.Drawing.Color.White,
            };
            if (picker.ShowDialog(new DialogOwner(new WindowInteropHelper(this).Handle)) == Forms.DialogResult.OK)
                hex.Text = $"#{picker.Color.R:X2}{picker.Color.G:X2}{picker.Color.B:X2}";
        }
    }

    private sealed record DialogOwner(nint Handle) : Forms.IWin32Window;

    private void OpenThemes()
    {
        try
        {
            System.IO.Directory.CreateDirectory(ThemeCatalog.Folder);
            Process.Start(new ProcessStartInfo(ThemeCatalog.Folder) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException or UnauthorizedAccessException or System.IO.IOException)
        {
            status.Text = "无法打开主题文件夹。";
        }
    }

    private void RenderCards()
    {
        cardRows.Children.Clear();
        var cards = panel.OrderedCards.ToArray();
        for (int index = 0; index < cards.Length; index++)
        {
            var card = cards[index];
            var visible = Toggle(card.Title);
            visible.IsChecked = !store.Value.HiddenCards.Contains(card.Id);
            visible.IsEnabled = card.Id != "clock";
            if (!visible.IsEnabled)
                visible.ToolTip = "时钟是默认模块";
            visible.Checked += (_, _) => panel.SetCardVisible(card.Id, true);
            visible.Unchecked += (_, _) => panel.SetCardVisible(card.Id, false);
            var up = Ui.IconButton("\uE70E", $"上移{card.Title}", () => Reorder(card.Id, -1));
            up.IsEnabled = index > 0;
            var down = Ui.IconButton("\uE70D", $"下移{card.Title}", () => Reorder(card.Id, 1));
            down.IsEnabled = index < cards.Length - 1;
            var row = Ui.Split(visible, Ui.Buttons(up, down));
            cardRows.Children.Add(Ui.Box(row));
        }
    }

    private void Reorder(string id, int direction)
    {
        panel.MoveCard(id, direction);
        RenderCards();
    }

    private static CheckBox AddToggle(Panel parent, string title, Action update)
    {
        var item = Toggle(title);
        item.Checked += (_, _) => update();
        item.Unchecked += (_, _) => update();
        parent.Children.Add(item);
        return item;
    }

    private static CheckBox Toggle(string title)
    {
        var item = new CheckBox { Content = title, MinHeight = 29, VerticalContentAlignment = VerticalAlignment.Center };
        item.SetResourceReference(ForegroundProperty, "Ink");
        AutomationProperties.SetName(item, title);
        return item;
    }
}
