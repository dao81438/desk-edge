using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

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
    private FrameworkElement? titleDragArea;

    public SettingsWindow(PanelWindow panel, PreferencesStore store, ThemeCatalog themes)
    {
        this.panel = panel;
        this.store = store;
        this.themes = themes;
        Title = "面板设置";
        FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI");
        Owner = panel;
        ShowInTaskbar = false;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.CanResize;
        Width = 632;
        Height = 630;
        MinWidth = 520;
        MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        SourceInitialized += (_, _) =>
        {
            var handle = new WindowInteropHelper(this).Handle;
            NativeWindow.Configure(handle, false);
            HwndSource.FromHwnd(handle).AddHook(TitleHitTest);
        };
        Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("/DesktopPanel;component/SettingsChrome.xaml", UriKind.Relative),
        });
        var buttonStyle = new Style(typeof(Button), (Style)Application.Current.FindResource(typeof(Button)));
        buttonStyle.Setters.Add(new Setter(Control.BackgroundProperty, new DynamicResourceExtension("SettingsField")));
        Resources[typeof(Button)] = buttonStyle;

        var layout = new DockPanel { Margin = new Thickness(22, 16, 22, 16) };
        var header = Ui.Stack();
        header.Children.Add(BuildTitleBar());
        AddDivider(header, 13, 12);
        DockPanel.SetDock(header, Dock.Top);
        layout.Children.Add(header);

        var appearance = Ui.Stack();
        appearance.Children.Add(Ui.Text("主题", 16, true));
        Ui.Gap(appearance);
        themeRows = Ui.Stack();
        appearance.Children.Add(themeRows);
        Ui.Gap(appearance, 12);
        appearance.Children.Add(BuildTypeface());
        appearance.Children.Add(Ui.Text("配色与透明度", 16, true));
        Ui.Gap(appearance);
        var background = BuildAppearance("面板背景", AppearanceLayer.Background);
        syncBackground = background.Sync;
        var tones = Ui.Stack();
        tones.Children.Add(background.View);
        AddDivider(tones, 4, 4);
        var components = BuildAppearance("组件卡片", AppearanceLayer.Cards);
        syncCards = components.Sync;
        tones.Children.Add(components.View);
        AddDivider(tones, 4, 4);
        var marker = BuildAppearance("贴边位置提示", AppearanceLayer.EdgeMarker);
        syncEdgeMarker = marker.Sync;
        tones.Children.Add(marker.View);
        appearance.Children.Add(SettingsBox(tones, false));

        var window = Ui.Stack();
        window.Children.Add(Ui.Text("位置与显示", 16, true));
        Ui.Gap(window);
        var general = Ui.Stack();
        snap = AddToggle(general, "贴边吸附", UpdateWindow);
        AddDivider(general, 0, 0);
        locked = AddToggle(general, "锁定位置", UpdateWindow);
        AddDivider(general, 0, 0);
        pinned = AddToggle(general, "始终置顶", UpdateWindow);
        window.Children.Add(SettingsBox(general));
        window.Children.Add(SettingsBox(BuildHotKey()));
        window.Children.Add(SettingsBox(BuildAutoHide()));
        window.Children.Add(SettingsBox(BuildAutoStart()));

        var modules = Ui.Stack();
        modules.Children.Add(Ui.Text("模块顺序与显示", 16, true));
        Ui.Gap(modules);
        cardRows = Ui.Stack();
        modules.Children.Add(SettingsBox(cardRows, false));

        status = Ui.Note("");
        DockPanel.SetDock(status, Dock.Bottom);
        layout.Children.Add(status);
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        layout.Children.Add(scroll);
        Button[] tabButtons = new Button[3];
        FrameworkElement[] pages = [appearance, window, modules];
        string[] titles = ["外观", "窗口", "模块"];
        string[] icons = ["\uE70F", "\uE737", "\uE80A"];
        for (int i = 0; i < titles.Length; i++)
        {
            int page = i;
            tabButtons[i] = ButtonWithIcon(icons[i], titles[i], () => ShowPage(page));
            tabButtons[i].MinWidth = 79;
        }
        header.Children.Add(Ui.Buttons(tabButtons));
        AddDivider(header, 11, 10);
        Content = BuildFrame(layout);
        ShowPage(0);

        void ShowPage(int index)
        {
            scroll.Content = pages[index];
            scroll.ScrollToTop();
            status.Text = "";
            for (int i = 0; i < tabButtons.Length; i++)
            {
                tabButtons[i].SetResourceReference(Control.BackgroundProperty, i == index ? "Accent" : "SettingsField");
                tabButtons[i].SetResourceReference(Control.ForegroundProperty, i == index ? "AccentInk" : "Ink");
            }
        }
        SyncWindowOptions();
        RenderThemes();
        RenderCards();
    }

    private FrameworkElement BuildFrame(UIElement content)
    {
        var frame = new Grid { Margin = new Thickness(10, 7, 10, 13) };
        var shadow = new Border
        {
            Background = Brushes.Black, CornerRadius = new CornerRadius(20), IsHitTestVisible = false,
            Effect = new DropShadowEffect { Color = Colors.Black, Opacity = 0.30, BlurRadius = 16, ShadowDepth = 5, Direction = 270 },
        };
        frame.Children.Add(shadow);
        var shell = new Border { CornerRadius = new CornerRadius(20), BorderThickness = new Thickness(1), Child = content };
        shell.SetResourceReference(Border.BackgroundProperty, "SettingsWindowSurface");
        shell.SetResourceReference(Border.BorderBrushProperty, "Border");
        frame.Children.Add(shell);

        var grip = new Thumb
        {
            Width = 19, Height = 19, HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 3, 3),
            Style = (Style)FindResource("SettingsResizeGrip"),
        };
        AutomationProperties.SetName(grip, "调整设置窗口大小");
        NativeWindow.Point origin = default;
        double width = 0, height = 0, scaleX = 1, scaleY = 1;
        grip.DragStarted += (_, _) =>
        {
            origin = NativeWindow.Cursor();
            (width, height) = (ActualWidth, ActualHeight);
            var dpi = VisualTreeHelper.GetDpi(this);
            (scaleX, scaleY) = (dpi.DpiScaleX, dpi.DpiScaleY);
        };
        grip.DragDelta += (_, _) =>
        {
            var cursor = NativeWindow.Cursor();
            Width = Math.Clamp(width + (cursor.X - origin.X) / scaleX, MinWidth, MaxWidth);
            Height = Math.Clamp(height + (cursor.Y - origin.Y) / scaleY, MinHeight, MaxHeight);
        };
        frame.Children.Add(grip);
        return frame;
    }

    private FrameworkElement BuildTitleBar()
    {
        using var stream = typeof(SettingsWindow).Assembly.GetManifestResourceStream("DesktopPanel.AppIcon")!;
        var decoder = new IconBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        var appIcon = new Image { Width = 29, Height = 29, Source = decoder.Frames.MinBy(frame => Math.Abs(frame.PixelWidth - 32)) };
        var title = Ui.Buttons(appIcon, Ui.Text("面板设置", 19, true));
        var dragArea = new Border { Child = title, Background = Brushes.Transparent, MinHeight = 39 };
        titleDragArea = dragArea;
        var minimize = Ui.IconButton("\uE921", "最小化设置窗口", () => WindowState = WindowState.Minimized);
        var close = Ui.IconButton("\uE8BB", "关闭设置窗口", Close);
        return Ui.Split(dragArea, Ui.Buttons(minimize, close));
    }

    private nint TitleHitTest(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        const int wmNcHitTest = 0x0084;
        const int htCaption = 2;
        if (message != wmNcHitTest || titleDragArea is not { IsLoaded: true } area)
            return 0;

        long screen = lParam.ToInt64();
        var point = area.PointFromScreen(new Point(unchecked((short)screen), unchecked((short)(screen >> 16))));
        if (point.X < 0 || point.Y < 0 || point.X >= area.ActualWidth || point.Y >= area.ActualHeight)
            return 0;

        handled = true;
        return htCaption;
    }

    private static Button ButtonWithIcon(string glyph, string name, Action click)
    {
        var button = Ui.Button(name, click);
        var icon = Ui.Icon(glyph, 13);
        var label = Ui.Text(name, 12, true);
        icon.SetBinding(TextBlock.ForegroundProperty, new System.Windows.Data.Binding(nameof(Foreground)) { Source = button });
        label.SetBinding(TextBlock.ForegroundProperty, new System.Windows.Data.Binding(nameof(Foreground)) { Source = button });
        button.Content = Ui.Buttons(icon, label);
        return button;
    }

    private static Border SettingsBox(UIElement child, bool spaced = true)
    {
        var box = Ui.Box(child, spaced);
        box.SetResourceReference(Border.BackgroundProperty, "SettingsCard");
        return box;
    }

    private static void AddDivider(Panel parent, double top, double bottom)
    {
        var divider = new Border { Height = 1, Margin = new Thickness(0, top, 0, bottom) };
        divider.SetResourceReference(Border.BackgroundProperty, "SettingsDivider");
        parent.Children.Add(divider);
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
        defaults.Margin = new Thickness(0, 0, 0, 0);
        foreach (var choice in choices)
        {
            bool active = current == choice.Key;
            var option = Ui.Button(choice.Name, () =>
            {
                panel.SelectTheme(choice.Key);
                RenderThemes();
                syncBackground();
                syncCards();
                syncEdgeMarker();
            }, active);
            if (active)
                AutomationProperties.SetItemStatus(option, "当前主题");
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
        var tools = Ui.Buttons(ButtonWithIcon("\uE8B7", "打开主题文件夹", OpenThemes),
            ButtonWithIcon("\uE72C", "重新加载", ReloadThemes));
        var header = Ui.Split(defaults, tools);
        header.Margin = new Thickness(0, 0, 0, 8);
        themeRows.Children.Insert(0, header);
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
        var font = new ComboBox { ItemsSource = families, MinHeight = 32 };
        var size = new TextBox { MaxLength = 2 };
        var color = new TextBox { MaxLength = 7 };
        AutomationProperties.SetName(font, "面板字体系列");
        AutomationProperties.SetName(size, "面板基础字号");
        AutomationProperties.SetName(color, "面板文字颜色");
        var fields = new Grid();
        fields.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2.3, GridUnitType.Star) });
        fields.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.8, GridUnitType.Star) });
        fields.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
        AddFontField("字体", font, 0);
        AddFontField("字号", size, 1);
        AddFontField("文字颜色", ColorField(color, "面板文字颜色", () => ((SolidColorBrush)FindResource("Ink")).Color), 2);
        body.Children.Add(fields);
        Ui.Gap(body, 8);
        var preview = Ui.Text("桌面控制 · 18:42", 15, true);
        body.Children.Add(Ui.Split(preview, Ui.Buttons(Ui.Button("恢复默认", Reset), Ui.Button("应用字体", Apply, true))));
        Sync();
        size.TextChanged += (_, _) => UpdatePreview();
        color.TextChanged += (_, _) => UpdatePreview();
        font.SelectionChanged += (_, _) => UpdatePreview();
        return SettingsBox(body);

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

        void AddFontField(string caption, UIElement control, int column)
        {
            var field = Ui.Stack();
            if (column > 0)
                field.Margin = new Thickness(8, 0, 0, 0);
            field.Children.Add(Ui.Text(caption, 11, muted: true));
            Ui.Gap(field, 4);
            field.Children.Add(control);
            Grid.SetColumn(field, column);
            fields.Children.Add(field);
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
        var range = Ui.Text($"{AutoHideDuration.MinimumSeconds}–{AutoHideDuration.MaximumSeconds} 秒", 11, muted: true);
        var save = Ui.Button("保存时长", SaveDuration);
        var row = Ui.Buttons(seconds, Ui.Text("秒"), save);
        Ui.Gap(section, 6);
        section.Children.Add(Ui.Split(row, range));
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
                status.Text = $"请输入 {AutoHideDuration.MinimumSeconds} 到 {AutoHideDuration.MaximumSeconds} 之间的秒数。";
                return;
            }
            panel.UpdateAutoHide(enabled.IsChecked == true, value);
            seconds.Text = value.ToString();
            status.Text = $"已保存等待时长：{value} 秒。";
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
        var title = Ui.Text("展开快捷键", 14, true);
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
        capture.Width = 206;
        section.Children.Add(Ui.Split(title, Ui.Buttons(capture, clear)));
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
                : "";
        }
    }

    private (FrameworkElement View, Action Sync) BuildAppearance(string title, AppearanceLayer layer)
    {
        var section = Ui.Stack();
        UIElement label = Ui.Text(title, 13, true);
        if (layer == AppearanceLayer.EdgeMarker)
        {
            var sample = new Border { Width = 19, Height = 3, CornerRadius = new CornerRadius(2), VerticalAlignment = VerticalAlignment.Center };
            sample.SetResourceReference(Border.BackgroundProperty, "EdgeMarker");
            label = Ui.Buttons(label, sample);
        }
        var hex = new TextBox { MaxLength = 7 };
        AutomationProperties.SetName(hex, title + "颜色");
        var colorField = ColorField(hex, title + "颜色",
            () => (Color)ColorConverter.ConvertFromString(themes.Layer(store.Value, layer).Color));
        var opacity = new Slider { TickFrequency = 1, IsSnapToTickEnabled = true };
        AutomationProperties.SetName(opacity, title + "不透明度");
        var percentage = Ui.Text("", 12, muted: true);
        opacity.ValueChanged += (_, args) => percentage.Text = $"{args.NewValue:0}%";
        var feedback = Ui.Note("");
        feedback.Visibility = Visibility.Collapsed;
        var apply = Ui.Button("应用", Apply, true);
        AutomationProperties.SetName(apply, title + "应用");
        var reset = Ui.Button("恢复", Reset);
        reset.ToolTip = "恢复默认值";
        AutomationProperties.SetName(reset, title + "恢复默认");
        var row = new Grid { MinHeight = 36 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(111) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(118) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var adjustment = Ui.Split(opacity, percentage);
        adjustment.Margin = new Thickness(9, 0, 9, 0);
        AddAt(row, label, 0);
        AddAt(row, colorField, 1);
        AddAt(row, adjustment, 2);
        AddAt(row, Ui.Buttons(reset, apply), 3);
        section.Children.Add(row);
        section.Children.Add(feedback);
        Sync();
        return (section, Sync);

        void Sync()
        {
            var selected = themes.Layer(store.Value, layer);
            hex.Text = "#" + selected.Color[^6..];
            opacity.Value = Math.Round(selected.Opacity * 100);
            percentage.Text = $"{opacity.Value:0}%";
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

    }

    private static void AddAt(Grid grid, UIElement element, int column)
    {
        Grid.SetColumn(element, column);
        grid.Children.Add(element);
    }

    private static FrameworkElement ColorField(TextBox hex, string caption, Func<Color> fallback)
    {
        var host = new DockPanel();
        var sample = new Border { Width = 13, Height = 13, CornerRadius = new CornerRadius(3), BorderThickness = new Thickness(1) };
        sample.SetResourceReference(Border.BorderBrushProperty, "Border");
        var swatch = new Button { Width = 29, MinHeight = 32, Padding = new Thickness(4), Content = sample, ToolTip = "选颜色" };
        AutomationProperties.SetName(swatch, caption + "选择");
        DockPanel.SetDock(swatch, Dock.Left);
        swatch.Margin = new Thickness(0, 0, 4, 0);
        host.Children.Add(swatch);
        host.Children.Add(hex);

        var popup = new Popup { PlacementTarget = swatch, Placement = PlacementMode.Bottom, AllowsTransparency = true, StaysOpen = false };
        var palette = Ui.Stack(2);
        palette.Width = 238;
        var preview = new Border { Height = 24, CornerRadius = new CornerRadius(6) };
        palette.Children.Add(preview);
        Ui.Gap(palette, 7);
        Slider red = AddChannel("红");
        Slider green = AddChannel("绿");
        Slider blue = AddChannel("蓝");
        Ui.Gap(palette, 8);
        palette.Children.Add(Ui.Buttons(Ui.Button("取消", () => popup.IsOpen = false), Ui.Button("选用颜色", () =>
        {
            hex.Text = $"#{(byte)red.Value:X2}{(byte)green.Value:X2}{(byte)blue.Value:X2}";
            popup.IsOpen = false;
        }, true)));
        var popupBody = new Border
        {
            Child = palette, Padding = new Thickness(11), CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1),
        };
        popupBody.SetResourceReference(Border.BackgroundProperty, "SettingsSurface");
        popupBody.SetResourceReference(Border.BorderBrushProperty, "Border");
        popup.Child = popupBody;
        popup.Opened += (_, _) => red.Focus();
        popupBody.PreviewKeyDown += (_, args) =>
        {
            if (args.Key != Key.Escape)
                return;
            popup.IsOpen = false;
            swatch.Focus();
            args.Handled = true;
        };
        host.Children.Insert(0, popup);

        swatch.Click += (_, _) =>
        {
            var color = Current();
            red.Value = color.R;
            green.Value = color.G;
            blue.Value = color.B;
            UpdatePreview();
            popup.IsOpen = true;
        };
        foreach (var slider in new[] { red, green, blue })
            slider.ValueChanged += (_, _) => UpdatePreview();
        hex.TextChanged += (_, _) => sample.Background = new SolidColorBrush(Current());
        sample.Background = new SolidColorBrush(Current());
        return host;

        Color Current() => LayerAppearance.IsRgb(hex.Text.Trim())
            ? (Color)ColorConverter.ConvertFromString(hex.Text.Trim()) : fallback();

        void UpdatePreview() => preview.Background = new SolidColorBrush(Color.FromRgb((byte)red.Value, (byte)green.Value, (byte)blue.Value));

        Slider AddChannel(string name)
        {
            var label = Ui.Text(name, 12);
            label.Width = 21;
            var slider = new Slider { Maximum = 255, TickFrequency = 1, IsSnapToTickEnabled = true };
            AutomationProperties.SetName(slider, name + "色分量");
            var row = new DockPanel();
            DockPanel.SetDock(label, Dock.Left);
            row.Children.Add(label);
            row.Children.Add(slider);
            palette.Children.Add(row);
            return slider;
        }
    }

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
            var moduleIcon = Ui.Icon(Ui.ModuleGlyph(card.Id), 15);
            moduleIcon.HorizontalAlignment = HorizontalAlignment.Center;
            moduleIcon.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
            var iconBox = new Border { Child = moduleIcon, Width = 32, Height = 32, CornerRadius = new CornerRadius(8) };
            iconBox.SetResourceReference(Border.BackgroundProperty, "SettingsAccentSoft");
            UIElement text = card.Id == "clock" ? Ui.NameAndDetail(card.Title, "默认模块") : Ui.Text(card.Title, 13, true);
            visible.Content = Ui.Buttons(iconBox, text);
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
            row.MinHeight = 43;
            cardRows.Children.Add(row);
            if (index < cards.Length - 1)
                AddDivider(cardRows, 4, 4);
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
