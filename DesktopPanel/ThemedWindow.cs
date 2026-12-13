using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace DesktopPanel;

internal class ThemedWindow : Window
{
    private readonly bool resizable;
    private readonly bool allowMinimize;
    private FrameworkElement? titleDragArea;

    public ThemedWindow(Window owner, string title, double width, double height, double minWidth, double minHeight,
        bool resizable = true, bool allowMinimize = false, bool activate = true)
    {
        this.resizable = resizable;
        this.allowMinimize = allowMinimize;
        Owner = owner;
        Title = title;
        FontFamily = owner.FontFamily;
        ShowInTaskbar = false;
        ShowActivated = activate;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = resizable ? ResizeMode.CanResize : ResizeMode.NoResize;
        Width = width;
        Height = height;
        MinWidth = minWidth;
        MinHeight = minHeight;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        SourceInitialized += (_, _) =>
        {
            var handle = new WindowInteropHelper(this).Handle;
            NativeWindow.Configure(handle, !activate);
            if (activate)
                HwndSource.FromHwnd(handle).AddHook(TitleHitTest);
        };
        ApplyButtonStyle();
    }

    public void SetBody(UIElement body)
    {
        var layout = new DockPanel { Margin = new Thickness(22, 16, 22, 16) };
        var header = Ui.Stack();
        header.Children.Add(BuildTitleBar());
        AddDivider(header, 13, 12);
        DockPanel.SetDock(header, Dock.Top);
        layout.Children.Add(header);
        layout.Children.Add(body);
        Content = BuildFrame(layout);
    }

    private void ApplyButtonStyle()
    {
        var buttons = new Style(typeof(Button), (Style)Application.Current.FindResource(typeof(Button)));
        buttons.Setters.Add(new Setter(Control.BackgroundProperty, new DynamicResourceExtension("SettingsField")));
        Resources[typeof(Button)] = buttons;
    }

    protected static Border ThemedBox(UIElement child, bool spaced = true)
    {
        var box = Ui.Box(child, spaced);
        box.SetResourceReference(Border.BackgroundProperty, "SettingsCard");
        return box;
    }

    protected static void AddDivider(Panel parent, double top, double bottom)
    {
        var divider = new Border { Height = 1, Margin = new Thickness(0, top, 0, bottom) };
        divider.SetResourceReference(Border.BackgroundProperty, "SettingsDivider");
        parent.Children.Add(divider);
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
        if (!resizable)
            return frame;

        var grip = new Thumb
        {
            Width = 19, Height = 19, HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 3, 3),
            Style = (Style)FindResource("SettingsResizeGrip"),
        };
        AutomationProperties.SetName(grip, "调整窗口大小");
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
        using var stream = typeof(ThemedWindow).Assembly.GetManifestResourceStream("DesktopPanel.AppIcon")!;
        var decoder = new IconBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        var appIcon = new Image { Width = 29, Height = 29, Source = decoder.Frames.MinBy(frame => Math.Abs(frame.PixelWidth - 32)) };
        var title = Ui.Buttons(appIcon, Ui.Text(Title, 19, true));
        var dragArea = new Border { Child = title, Background = Brushes.Transparent, MinHeight = 39 };
        titleDragArea = dragArea;
        var close = Ui.IconButton("\uE8BB", allowMinimize ? "关闭设置窗口" : "关闭" + Title, Close);
        if (!allowMinimize)
            return Ui.Split(dragArea, close);

        var minimize = Ui.IconButton("\uE921", "最小化设置窗口", () => WindowState = WindowState.Minimized);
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
}
