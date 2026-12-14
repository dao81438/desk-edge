using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace DesktopPanel;

internal sealed class PanelWindow : Window
{
    private readonly PreferencesStore store;
    private readonly ThemeCatalog themes;
    private readonly Dictionary<string, IPanelCard> cards = new(StringComparer.Ordinal);
    private readonly DispatcherTimer timer;
    private readonly Dictionary<string, long> refreshDue = new(StringComparer.Ordinal);
    private NativeWindow.Point? lastHoverPoint;
    private NativeWindow.Point? automaticCollapsePoint;
    private readonly DispatcherTimer dragTimer;
    private readonly DispatcherTimer autoHideTimer;
    private readonly DispatcherTimer hoverTimer;
    private readonly Forms.NotifyIcon tray;
    private readonly ContextMenu trayMenu;
    private readonly System.IO.Stream programIconData;
    private readonly System.Drawing.Icon programIcon;
    private SettingsWindow? settings;
    private ThemedWindow? alarmWindow;
    private FrameworkElement? dragHandle;
    private Border? collapsedHandle;
    private Border? edgeMarker;
    private readonly HotKeyRegistration toggleKey = new(1);
    private readonly HotKeyRegistration searchKey = new(3);
    private QuickSearchWindow? searchWindow;
    private NativeWindow.Point dragStart;
    private NativeWindow.Rect dragFrame;
    private nint hwnd;
    private bool dragging;
    private bool placementQueued;
    private bool closing;
    private string activeCard = "clock";
    private bool detailed;
    private TextBlock? message;

    private Preferences Options => store.Value;

    public PanelWindow(PreferencesStore store, ThemeCatalog themes)
    {
        this.store = store;
        this.themes = themes;
        Title = "桌面控制";
        FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI");
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Topmost = Options.Pinned;

        Register(new ClockCard(store, this, NotifyClock, Save));
        Register(new DeveloperCard(this, store));
        Register(new MediaCard(store, () => OpenCard("media")));
        Register(new AudioCard(() => OpenCard("audio")));
        Register(new ShortcutCard(store, () => OpenCard("shortcuts"), Render, Save));
        Register(new ConnectionCard(() => OpenCard("connections")));
        Register(new DeviceCard(() => OpenCard("device")));
        foreach (var extension in Options.Extensions)
            Register(new ExtensionCard(extension.Manifest, Options, Save));

        trayMenu = new ContextMenu { Placement = PlacementMode.MousePoint, PlacementTarget = this, HasDropShadow = false };
        trayMenu.Items.Add(TrayAction("展开桌面控制", ShowPanel));
        trayMenu.Items.Add(TrayAction("快速搜索", OpenSearch));
        trayMenu.Items.Add(TrayAction("面板设置", OpenSettings));
        trayMenu.Items.Add(new Separator());
        trayMenu.Items.Add(TrayAction("退出", Exit));
        programIconData = typeof(PanelWindow).Assembly.GetManifestResourceStream("DesktopPanel.AppIcon")!;
        programIcon = new System.Drawing.Icon(programIconData, Forms.SystemInformation.SmallIconSize);
        tray = new Forms.NotifyIcon
        {
            Text = "桌面控制", Icon = programIcon,
            Visible = true,
        };
        tray.DoubleClick += (_, _) => Dispatcher.InvokeAsync(ShowPanel);
        tray.MouseUp += (_, args) =>
        {
            if (args.Button == Forms.MouseButtons.Right)
                _ = Dispatcher.InvokeAsync(() => trayMenu.IsOpen = !trayMenu.IsOpen);
        };

        SourceInitialized += (_, _) =>
        {
            hwnd = new WindowInteropHelper(this).Handle;
            NativeWindow.Configure(hwnd, true);
            NativeWindow.SetClickThrough(hwnd, Options.Collapsed);
            HwndSource.FromHwnd(hwnd).AddHook(WindowProc);
            if (Options.OpenHotKey is { } hotKey)
                toggleKey.Change(hwnd, hotKey);
            if (Options.SearchHotKey is { } search)
                searchKey.Change(hwnd, search);
            QueuePlacement();
            _ = Dispatcher.InvokeAsync(RestartAutoHide, DispatcherPriority.ContextIdle);
        };
        ContentRendered += (_, _) => RestartAutoHide();
        IsVisibleChanged += (_, _) => _ = Dispatcher.InvokeAsync(RestartAutoHide, DispatcherPriority.ContextIdle);
        SizeChanged += (_, _) => QueuePlacement();
        DpiChanged += (_, _) => QueuePlacement();
        Loaded += (_, _) =>
        {
            QueuePlacement();
            RestartRefresh();
            RestartAutoHide();
            ((ClockCard)cards["clock"]).ArmAlarm();
        };
        dragTimer = new DispatcherTimer(DispatcherPriority.Input, Dispatcher) { Interval = TimeSpan.FromMilliseconds(16) };
        dragTimer.Tick += (_, _) =>
        {
            UpdateDrag();
            if (!NativeWindow.LeftButtonDown())
                CompleteMove();
        };
        hoverTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher) { Interval = TimeSpan.FromMilliseconds(160) };
        hoverTimer.Tick += (_, _) => UpdateHandleVisibility();
        timer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher);
        timer.Tick += (_, _) => RefreshCards();
        autoHideTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher);
        autoHideTimer.Tick += (_, _) =>
        {
            autoHideTimer.Stop();
            if (CanAutoHide())
            {
                automaticCollapsePoint = NativeWindow.Cursor();
                Collapse();
            }
        };
        AddHandler(Mouse.PreviewMouseDownEvent, new MouseButtonEventHandler((_, _) => RestartAutoHide()), true);
        AddHandler(Mouse.GotMouseCaptureEvent, new MouseEventHandler((_, _) => RestartAutoHide()), true);
        AddHandler(Mouse.LostMouseCaptureEvent, new MouseEventHandler((_, _) => RestartAutoHide()), true);
        ApplyTypeface();
        Render();
    }

    private MenuItem TrayAction(string title, Action action)
    {
        var item = new MenuItem { Header = title };
        item.Click += (_, _) => Dispatcher.InvokeAsync(action);
        return item;
    }

    private void NotifyClock(string title, string text)
    {
        alarmWindow?.Close();
        var window = new ThemedWindow(this, title, 390, 215, 315, 115, resizable: false, activate: false)
        {
            Topmost = true,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Opacity = 0,
        };
        var body = Ui.Stack();
        var reminder = Ui.Text(text, 17, true);
        reminder.TextWrapping = TextWrapping.Wrap;
        reminder.TextTrimming = TextTrimming.None;
        body.Children.Add(reminder);
        Ui.Gap(body, 18);
        var dismiss = Ui.Button("知道了", window.Close, true);
        var feedback = Ui.Note("");
        feedback.Visibility = Visibility.Collapsed;
        var actions = Ui.Buttons(Ui.Button("5 分钟后", () => Snooze(5)),
            Ui.Button("15 分钟后", () => Snooze(15)), dismiss);
        actions.HorizontalAlignment = HorizontalAlignment.Right;
        body.Children.Add(actions);
        body.Children.Add(feedback);

        void Snooze(int minutes)
        {
            var next = ClockSchedule.Snooze(text, DateTimeOffset.Now, minutes);
            if (((ClockCard)cards["clock"]).Schedule(next) is { } error)
            {
                feedback.Text = error;
                feedback.Visibility = Visibility.Visible;
                return;
            }
            window.Close();
        }

        window.SetBody(body);
        window.Closed += (_, _) => alarmWindow = null;

        void Place()
        {
            var handle = new WindowInteropHelper(window).Handle;
            if (handle == 0 || NativeWindow.FindScreen(Options.Placement.Monitor) is not { } screen)
                return;
            var rect = NativeWindow.Bounds(handle);
            NativeWindow.Move(handle,
                screen.Work.Left + Math.Max(0, (screen.Work.Width - rect.Width) / 2),
                screen.Work.Top + Math.Max(0, (screen.Work.Height - rect.Height) / 2));
        }
        window.SizeChanged += (_, _) => Place();
        window.Loaded += (_, _) =>
        {
            Place();
            window.Opacity = 1;
        };
        alarmWindow = window;
        window.Show();
    }

    internal IEnumerable<IPanelCard> OrderedCards => Options.CardOrder.Where(cards.ContainsKey).Select(id => cards[id])
        .Concat(cards.Values.Where(card => !Options.CardOrder.Contains(card.Id)));

    private void Register(IPanelCard card) => cards.Add(card.Id, card);

    private void Render()
    {
        message = null;
        dragHandle = null;
        if (Options.Collapsed)
        {
            autoHideTimer.Stop();
            RenderHandle();
            hoverTimer.Start();
            RestartRefresh();
            QueuePlacement();
            return;
        }

        hoverTimer.Stop();
        collapsedHandle = null;
        edgeMarker = null;
        NativeWindow.SetClickThrough(hwnd, false);
        Width = 352;
        var root = Shell();
        var container = new DockPanel { LastChildFill = true };
        root.Child = container;
        var header = BuildHeader();
        DockPanel.SetDock(header, Dock.Top);
        container.Children.Add(header);

        var footer = Ui.Stack(4);
        message = Ui.Note(store.ReadOnly ? "设置读取失败，本次更改无法保存。请解除文件占用或检查权限后重启。" : "");
        message.Visibility = store.ReadOnly ? Visibility.Visible : Visibility.Collapsed;
        footer.Children.Add(message);
        footer.Children.Add(BuildFooter());
        DockPanel.SetDock(footer, Dock.Bottom);
        container.Children.Add(footer);

        var scroll = new ScrollViewer
        {
            Content = cards[activeCard].Build(detailed), VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false,
        };
        container.Children.Add(scroll);

        Content = root;
        QueuePlacement();
        RestartRefresh();
    }

    private static Button ToolbarButton(string glyph, string caption, Action click, bool selected = false)
    {
        var button = Ui.IconButton(glyph, caption, click, selected);
        button.BorderBrush = Brushes.Transparent;
        if (!selected)
        {
            button.Background = Brushes.Transparent;
            button.SetResourceReference(Control.ForegroundProperty, "Muted");
        }
        return button;
    }

    private FrameworkElement BuildHeader()
    {
        var grip = Ui.Icon("\uE759", 15);
        grip.HorizontalAlignment = HorizontalAlignment.Center;
        var handle = new Border
        {
            Child = grip, Width = 24, Background = Brushes.Transparent,
            Cursor = Options.Locked ? Cursors.Arrow : Cursors.SizeAll, ToolTip = "拖动面板",
        };
        dragHandle = handle;
        handle.MouseLeftButtonDown += BeginMove;
        handle.MouseLeftButtonUp += EndMove;

        var tabs = new WrapPanel();
        tabs.Children.Add(handle);
        foreach (var card in OrderedCards.Where(card => !Options.HiddenCards.Contains(card.Id)))
        {
            var button = ToolbarButton(Ui.ModuleGlyph(card.Id), card.Title, () => SelectModule(card.Id), activeCard == card.Id);
            if (card.Id == "clock")
            {
                // Draw the clock even on systems missing the clock font glyph.
                var face = new System.Windows.Shapes.Path
                {
                    Data = Geometry.Parse("M8,1 A7,7 0 1 1 7.99,1 Z M8,4 V8 L11,10"),
                    StrokeThickness = 1.4,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round,
                    Width = 16,
                    Height = 16,
                };
                face.SetBinding(System.Windows.Shapes.Shape.StrokeProperty,
                    new System.Windows.Data.Binding(nameof(Control.Foreground)) { Source = button });
                button.Content = face;
            }
            button.Width = 44;
            button.Margin = new Thickness(5, 0, 0, 4);
            tabs.Children.Add(button);
        }
        tabs.Margin = new Thickness(0, 1, 0, 6);
        return tabs;
    }

    private FrameworkElement BuildFooter()
    {
        var actions = Ui.Buttons(
            ToolbarButton("\uE718", Options.Pinned ? "取消始终置顶" : "始终置顶",
                () => UpdateWindow(Options.Snap, Options.Locked, !Options.Pinned), Options.Pinned),
            ToolbarButton(Options.Locked ? "\uE72E" : "\uE785", Options.Locked ? "解锁位置" : "锁定位置",
                () => UpdateWindow(Options.Snap, !Options.Locked, Options.Pinned), Options.Locked),
            ToolbarButton("\uE76C", "收起到屏幕边缘", Collapse));
        var settingsButton = ToolbarButton("\uE713", "面板设置", OpenSettings);
        var navigation = Ui.Buttons(settingsButton, ToolbarButton("\uE721", "快速搜索", OpenSearch));
        if (detailed)
            navigation.Children.Add(ToolbarButton("\uE72B", "返回模块概览", () => SelectModule(activeCard)));
        return Ui.Split(navigation, actions);
    }

    private void OpenSearch()
    {
        if (searchWindow is not null)
        {
            searchWindow.Activate();
            return;
        }
        if (closing || !NativeWindow.IsWindowEnabled(hwnd))
            return;
        var dialog = new QuickSearchWindow(this, SearchEntries(), (ClockCard)cards["clock"]);
        searchWindow = dialog;
        try { dialog.ShowDialog(); }
        finally { searchWindow = null; }
        dialog.SelectedAction?.Invoke();
    }

    private IEnumerable<SearchItem> SearchEntries()
    {
        foreach (var item in Options.Shortcuts)
        {
            string detail = item.Kind == ShortcutKind.Command
                ? $"{item.WorkingDirectory} · {item.Target}" : item.Target;
            string verb = item.Kind == ShortcutKind.Command ? "运行命令" : "打开";
            yield return new(item.Title, detail, $"{ShortcutCard.KindLabel(item.Kind)} {item.Kind}",
                ShortcutCard.Glyph(item.Kind), verb, Shortcut: item);
        }
        foreach (var snippet in Options.Snippets)
            yield return new(snippet.Name, "复制代码片段", "snippet code", "\uE943", "复制", Snippet: snippet);

        if (!Options.HiddenCards.Contains("developer"))
        {
            yield return new("文本转换", "JSON · Base64 · URL", "format encode decode", "\uE943", "打开",
                Open: ((DeveloperCard)cards["developer"]).OpenTools);
            yield return new("代码片段", "搜索或新建片段", "snippets", "\uE943", "打开",
                Open: () => new SnippetWindow(this, store, null).ShowDialog());
        }
        foreach (var card in OrderedCards.Where(card => !Options.HiddenCards.Contains(card.Id)))
            yield return new(card.Title, "切换模块", card.Id, Ui.ModuleGlyph(card.Id), "切换",
                Open: () => { SelectModule(card.Id); ShowPanel(); });
        yield return new("面板设置", "主题、快捷键、模块与扩展", "settings", "\uE713", "打开", Open: OpenSettings);
    }

    private void ApplyTypeface()
    {
        var text = Options.Typeface;
        FontFamily = new FontFamily(text.Family is { Length: > 0 } family &&
            Fonts.SystemFontFamilies.Any(item => item.Source == family)
            ? $"{family}, Microsoft YaHei UI, Segoe UI" : "Microsoft YaHei UI, Segoe UI");
        Ui.SetFontScale(this, text.Size / 13.0);
        if (text.Color is { } color)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
            brush.Freeze();
            Resources["Ink"] = brush;
            Resources["Muted"] = brush;
        }
        else
        {
            Resources.Remove("Ink");
            Resources.Remove("Muted");
        }
    }

    internal void SetTypeface(PanelTypeface typeface)
    {
        Options.Typeface = typeface.Normalized();
        ApplyTypeface();
        Save();
    }

    private Border Shell()
    {
        var border = new Border { Padding = new Thickness(12), BorderThickness = new Thickness(1) };
        border.SetResourceReference(Border.BackgroundProperty, "Surface");
        border.SetResourceReference(Border.BorderBrushProperty, "Border");
        border.SetResourceReference(Border.CornerRadiusProperty, "Radius");
        // Even when Windows refuses to activate the HWND, WPF controls try to set keyboard focus on clicks.
        AddNonFocusableStyle<Button>(border);
        AddNonFocusableStyle<Slider>(border);
        return border;
    }

    private static void AddNonFocusableStyle<T>(FrameworkElement root) where T : Control
    {
        var style = new Style(typeof(T), (Style)Application.Current.FindResource(typeof(T)));
        style.Setters.Add(new Setter(FocusableProperty, false));
        root.Resources[typeof(T)] = style;
    }

    private void RenderHandle()
    {
        var edge = Options.Placement.Edge;
        bool vertical = edge is Edge.Left or Edge.Right or Edge.Floating;
        Width = vertical ? 40 : 94;
        var button = Ui.IconButton(edge switch
        {
            Edge.Left => "\uE76C",
            Edge.Top => "\uE70D",
            Edge.Bottom => "\uE70E",
            _ => "\uE76B",
        }, "展开桌面控制", Expand);
        button.Width = vertical ? 34 : 88;
        button.Height = vertical ? 76 : 33;
        var shell = Shell();
        shell.Padding = new Thickness(2);
        // Leave a barely visible hit surface at zero background and card opacity.
        var hitArea = new Grid { Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)) };
        hitArea.Children.Add(button);
        shell.Child = hitArea;
        shell.Opacity = 0;
        shell.IsHitTestVisible = false;
        collapsedHandle = shell;

        var marker = new Border
        {
            Width = vertical ? 4 : 28,
            Height = vertical ? 28 : 4,
            CornerRadius = new CornerRadius(2),
            IsHitTestVisible = false,
            HorizontalAlignment = edge switch
            {
                Edge.Left => HorizontalAlignment.Left,
                Edge.Right or Edge.Floating => HorizontalAlignment.Right,
                _ => HorizontalAlignment.Center,
            },
            VerticalAlignment = edge switch
            {
                Edge.Top => VerticalAlignment.Top,
                Edge.Bottom => VerticalAlignment.Bottom,
                _ => VerticalAlignment.Center,
            },
            Margin = new Thickness(1),
        };
        marker.SetResourceReference(Border.BackgroundProperty, "EdgeMarker");
        edgeMarker = marker;
        var surface = new Grid();
        surface.Children.Add(shell);
        surface.Children.Add(marker);
        lastHoverPoint = null;
        Content = surface;
        NativeWindow.SetClickThrough(hwnd, true);
    }

    private void UpdateHandleVisibility()
    {
        if (collapsedHandle is not { } handle || edgeMarker is not { } marker || hwnd == 0 || !IsVisible)
            return;

        var point = NativeWindow.Cursor();
        if (automaticCollapsePoint is { } origin && origin.X == point.X && origin.Y == point.Y)
            return;
        automaticCollapsePoint = null;
        if (lastHoverPoint is { } last && last.X == point.X && last.Y == point.Y)
            return;
        lastHoverPoint = point;

        int thickness = (int)Math.Ceiling(7 * VisualTreeHelper.GetDpi(this).DpiScaleX);
        bool reveal = Positioning.RevealHandle(Options.Placement.Edge, NativeWindow.Bounds(hwnd),
            point, thickness, handle.IsHitTestVisible);
        if (reveal == handle.IsHitTestVisible)
            return;
        handle.Opacity = reveal ? 1 : 0;
        handle.IsHitTestVisible = reveal;
        marker.Visibility = reveal ? Visibility.Hidden : Visibility.Visible;
        NativeWindow.SetClickThrough(hwnd, !reveal);
        if (reveal)
            NativeWindow.Raise(hwnd, Options.Pinned);
    }

    private sealed class HotKeyRegistration(int firstId)
    {
        private int id;
        private PanelHotKey? current;
        public bool Active => id != 0;
        public bool Matches(nint value) => Active && value == id;

        public bool Change(nint handle, PanelHotKey? key)
        {
            if (current == key)
                return true;
            // Acquire the replacement before releasing the previous combination.
            int next = id == firstId ? firstId + 1 : firstId;
            if (key is not null && (!key.IsValid || !NativeWindow.RegisterHotKey(handle, next, key)))
                return false;
            if (Active)
                NativeWindow.UnregisterHotKey(handle, id);
            id = key is null ? 0 : next;
            current = key;
            return true;
        }
    }

    internal bool HasHotKey(bool search) => (search ? searchKey : toggleKey).Active;

    internal bool SetHotKey(bool search, PanelHotKey? key)
    {
        if (key is not null && key == (search ? Options.OpenHotKey : Options.SearchHotKey))
            return false;
        if (!(search ? searchKey : toggleKey).Change(hwnd, key))
            return false;
        if (search)
            Options.SearchHotKey = key;
        else
            Options.OpenHotKey = key;
        Save();
        return true;
    }

    internal void SetAppearance(AppearanceLayer layer, LayerAppearance? appearance)
    {
        switch (layer)
        {
            case AppearanceLayer.Background: Options.BackgroundAppearance = appearance; break;
            case AppearanceLayer.Cards: Options.CardAppearance = appearance; break;
            case AppearanceLayer.EdgeMarker: Options.EdgeMarkerAppearance = appearance; break;
        }
        themes.Apply(Options);
        Save();
    }

    internal void Save()
    {
        if (!store.Save() && !store.ReadOnly && message is not null)
        {
            message.Text = "无法保存设置。当前更改仍可使用。";
            message.Visibility = Visibility.Visible;
        }
    }

    internal void UpdateWindow(bool snap, bool locked, bool pinned)
    {
        Options.Snap = snap;
        Options.Locked = locked;
        Options.Pinned = pinned;
        Topmost = pinned;
        Render();
        Save();
        settings?.SyncWindowOptions();
    }

    internal void SelectTheme(string id)
    {
        Options.Theme = id;
        themes.Apply(Options);
        Save();
    }

    internal void SetCardVisible(string id, bool visible)
    {
        if (id == "clock")
            return;
        if (visible)
            Options.HiddenCards.Remove(id);
        else
            Options.HiddenCards.Add(id);
        if (!visible && activeCard == id)
        {
            activeCard = "clock";
            detailed = false;
        }
        Render();
        Save();
    }

    internal void MoveCard(string id, int direction)
    {
        var order = OrderedCards.Select(card => card.Id).ToList();
        int source = order.IndexOf(id);
        int target = source + direction;
        if (source < 0 || target < 0 || target >= order.Count)
            return;
        (order[source], order[target]) = (order[target], order[source]);
        Options.CardOrder = order;
        Render();
        Save();
    }

    internal bool SetExtension(InstalledExtension extension, bool remove)
    {
        string id = extension.Manifest.CardId;
        var previous = Options.Extensions;
        var next = previous.ToList();
        int index = next.FindIndex(item => item.Manifest.CardId == id);
        if (remove)
        {
            if (index < 0)
                return true;
            next.RemoveAt(index);
        }
        else if (index < 0)
            next.Add(extension);
        else
            next[index] = extension;

        Options.Extensions = next;
        if (!store.Save())
        {
            Options.Extensions = previous;
            return false;
        }

        if (cards.Remove(id, out var old))
            old.Dispose();
        if (!remove)
            Register(new ExtensionCard(extension.Manifest, Options, Save));
        else if (activeCard == id)
        {
            activeCard = "clock";
            detailed = false;
        }
        Render();
        return true;
    }

    private void OpenCard(string id)
    {
        activeCard = id;
        detailed = true;
        Render();
    }

    private void SelectModule(string id)
    {
        if (activeCard == id && !detailed)
            return;
        activeCard = id;
        detailed = false;
        Render();
    }

    private void OpenSettings()
    {
        if (settings is not null)
        {
            if (settings.WindowState == WindowState.Minimized)
                settings.WindowState = WindowState.Normal;
            settings.Activate();
            return;
        }
        settings = new SettingsWindow(this, store, themes);
        RestartAutoHide();
        settings.Closed += (_, _) =>
        {
            settings = null;
            RestartAutoHide();
        };
        settings.Show();
        settings.Activate();
    }

    private void Collapse()
    {
        if (Options.Placement.Edge == Edge.Floating && NativeWindow.FindScreen(Options.Placement.Monitor) is { } screen)
            Options.Placement = Positioning.Capture(screen, NativeWindow.Bounds(hwnd), snap: true, force: true);
        Options.Collapsed = true;
        Render();
        Save();
    }

    private void Expand()
    {
        Options.Collapsed = false;
        automaticCollapsePoint = null;
        Render();
        RestartAutoHide();
        Save();
    }

    private void ShowPanel()
    {
        if (Options.Collapsed)
            Expand();
        else
            RestartAutoHide();
        NativeWindow.Raise(hwnd, Options.Pinned);
    }

    private void TogglePanel()
    {
        if (Options.Collapsed)
        {
            ShowPanel();
            return;
        }
        if (dragging)
            CompleteMove();
        automaticCollapsePoint = null;
        Collapse();
    }

    private nint WindowProc(nint window, int messageId, nint wParam, nint lParam, ref bool handled)
    {
        if (messageId == NativeWindow.MouseActivate)
        {
            handled = true;
            return NativeWindow.NoActivate;
        }
        if (messageId == NativeWindow.HotKeyMessage && searchKey.Matches(wParam))
        {
            handled = true;
            _ = Dispatcher.InvokeAsync(OpenSearch);
        }
        if (messageId == NativeWindow.HotKeyMessage && toggleKey.Matches(wParam))
        {
            handled = true;
            TogglePanel();
        }
        if (messageId == NativeWindow.EnableChange)
            _ = Dispatcher.InvokeAsync(RestartAutoHide, DispatcherPriority.Background);
        if (messageId is NativeWindow.DisplayChange or NativeWindow.SettingChange)
            QueuePlacement();
        return 0;
    }

    private void QueuePlacement()
    {
        if (placementQueued || dragging || hwnd == 0 || closing)
            return;
        placementQueued = true;
        _ = Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            placementQueued = false;
            ApplyPlacement();
        }));
    }

    private void ApplyPlacement()
    {
        if (closing || dragging || NativeWindow.FindScreen(Options.Placement.Monitor) is not { } screen)
            return;
        if (Options.Placement.Monitor != screen.Device)
        {
            Options.Placement = Options.Placement with { Monitor = screen.Device };
            Save();
        }

        double limit = Math.Max(100, screen.Work.Height / screen.Scale);
        if (MaxHeight != limit)
            MaxHeight = limit;
        double widthLimit = Math.Max(100, screen.Work.Width / screen.Scale);
        if (MaxWidth != widthLimit)
            MaxWidth = widthLimit;
        if (ActualWidth <= 0 || ActualHeight <= 0)
            return;

        int width = (int)Math.Ceiling(ActualWidth * screen.Scale);
        int height = (int)Math.Ceiling(ActualHeight * screen.Scale);
        var (left, top) = Positioning.Locate(Options.Placement, screen.Work, width, height);
        var frame = NativeWindow.Bounds(hwnd);
        if (left != frame.Left || top != frame.Top)
            NativeWindow.Move(hwnd, left, top);
        lastHoverPoint = null;
    }

    private void BeginMove(object sender, MouseButtonEventArgs e)
    {
        if (Options.Locked || Options.Collapsed || dragHandle is null || e.ChangedButton != MouseButton.Left)
            return;
        dragStart = NativeWindow.Cursor();
        dragFrame = NativeWindow.Bounds(hwnd);
        dragging = true;
        RestartAutoHide();
        // A nonactivating background window cannot rely on mouse capture outside its bounds.
        dragHandle.CaptureMouse();
        dragTimer.Start();
        e.Handled = true;
    }

    private void UpdateDrag()
    {
        if (!dragging)
            return;
        var cursor = NativeWindow.Cursor();
        NativeWindow.Move(hwnd, dragFrame.Left + cursor.X - dragStart.X, dragFrame.Top + cursor.Y - dragStart.Y);
    }

    private void EndMove(object sender, MouseButtonEventArgs e)
    {
        if (!dragging)
            return;
        UpdateDrag();
        CompleteMove();
        e.Handled = true;
    }

    private void CompleteMove()
    {
        dragging = false;
        dragTimer.Stop();
        dragHandle?.ReleaseMouseCapture();
        RestartAutoHide();
        var frame = NativeWindow.Bounds(hwnd);
        if (frame.Left == dragFrame.Left && frame.Top == dragFrame.Top)
            return;
        if (NativeWindow.ScreenAt(NativeWindow.Cursor()) is { } screen)
        {
            Options.Placement = Positioning.Capture(screen, frame, Options.Snap, force: false);
            Render();
            Save();
        }
    }

    internal void UpdateAutoHide(bool enabled, int seconds)
    {
        Options.AutoHide = enabled;
        Options.AutoHideSeconds = AutoHideDuration.Normalize(seconds);
        Save();
        RestartAutoHide();
    }

    private bool CanAutoHide() =>
        Options.AutoHide && !Options.Collapsed && !closing && IsVisible &&
        settings is null && !dragging && !IsMouseCaptureWithin && hwnd != 0 && NativeWindow.IsWindowEnabled(hwnd);

    private void RestartAutoHide()
    {
        autoHideTimer.Stop();
        if (!CanAutoHide())
            return;
        autoHideTimer.Interval = TimeSpan.FromSeconds(Options.AutoHideSeconds);
        autoHideTimer.Start();
    }

    private bool ShouldRefresh(IPanelCard card) =>
        !Options.Collapsed && activeCard == card.Id;

    private void RestartRefresh()
    {
        timer.Stop();
        refreshDue.Clear();
        foreach (var card in cards.Values)
        {
            if (!ShouldRefresh(card))
                card.Suspend();
        }
        if (IsLoaded)
            RefreshCards();
    }

    private void RefreshCards()
    {
        timer.Stop();
        if (closing || !IsVisible || Options.Collapsed)
            return;

        long now = Environment.TickCount64;
        long next = long.MaxValue;
        foreach (var card in cards.Values)
        {
            if (!ShouldRefresh(card))
                continue;
            int interval = card.RefreshIntervalMilliseconds(detailed);
            if (interval <= 0)
                continue;

            if (!refreshDue.TryGetValue(card.Id, out long due) || due <= now)
            {
                due = now + interval;
                refreshDue[card.Id] = due;
                _ = card.RefreshAsync(detailed);
            }
            next = Math.Min(next, due);
        }
        if (next != long.MaxValue)
        {
            timer.Interval = TimeSpan.FromMilliseconds(Math.Max(1, next - Environment.TickCount64));
            timer.Start();
        }
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!closing)
        {
            e.Cancel = true;
            if (!Options.Collapsed)
                Collapse();
        }
        base.OnClosing(e);
    }

    private void Exit()
    {
        closing = true;
        timer.Stop();
        dragTimer.Stop();
        hoverTimer.Stop();
        autoHideTimer.Stop();
        toggleKey.Change(hwnd, null);
        searchKey.Change(hwnd, null);
        tray.Visible = false;
        trayMenu.IsOpen = false;
        tray.Dispose();
        alarmWindow?.Close();
        programIcon.Dispose();
        programIconData.Dispose();
        foreach (var card in cards.Values)
            card.Dispose();
        Save();
        Application.Current.Shutdown();
    }
}
