using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Data;
using System.Globalization;

namespace DesktopPanel;

internal static class Ui
{
    internal static readonly DependencyProperty FontScaleProperty = DependencyProperty.RegisterAttached(
        "FontScale", typeof(double), typeof(Ui), new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.Inherits));

    internal static void SetFontScale(DependencyObject target, double scale) => target.SetValue(FontScaleProperty, scale);

    private sealed class FontScaleConverter : IValueConverter
    {
        public object Convert(object value, Type target, object parameter, CultureInfo culture) =>
            (double)parameter * (value is double scale ? scale : 1.0);

        public object ConvertBack(object value, Type target, object parameter, CultureInfo culture) =>
            Binding.DoNothing;
    }

    private static readonly FontScaleConverter ScaleConverter = new();

    public static TextBlock Text(string value, double size = 13, bool bold = false, bool muted = false)
    {
        var text = new TextBlock
        {
            Text = value, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        text.SetBinding(TextBlock.FontSizeProperty, new Binding
        {
            RelativeSource = new RelativeSource(RelativeSourceMode.Self),
            Path = new PropertyPath("(0)", FontScaleProperty), Converter = ScaleConverter, ConverterParameter = size,
        });
        if (muted)
            text.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
        return text;
    }

    public static TextBlock Icon(string glyph, double size = 15)
    {
        var icon = Text(glyph, size);
        icon.FontSize = size;
        icon.FontFamily = new FontFamily("Segoe MDL2 Assets");
        return icon;
    }

    public static string ModuleGlyph(string id) => id switch
    {
        "clock" => "\uE917",
        "developer" => "\uE943",
        "media" => "\uE8D6",
        "audio" => "\uE767",
        "shortcuts" => "\uE756",
        "connections" => "\uE701",
        "device" => "\uE950",
        _ => "\uEA86",
    };

    public static Button Button(string caption, Action click, bool primary = false)
    {
        var button = new Button();
        SetCaption(button, caption);
        if (primary)
        {
            button.SetResourceReference(Control.BackgroundProperty, "Accent");
            button.SetResourceReference(Control.ForegroundProperty, "AccentInk");
        }
        button.Click += (_, _) => click();
        return button;
    }

    public static void SetCaption(Button button, string caption)
    {
        var text = Text(caption);
        text.SetBinding(TextBlock.ForegroundProperty, new System.Windows.Data.Binding(nameof(Control.Foreground)) { Source = button });
        button.Content = text;
        AutomationProperties.SetName(button, caption);
    }

    public static Button IconButton(string glyph, string caption, Action click, bool primary = false)
    {
        var button = Button(caption, click, primary);
        var icon = Icon(glyph);
        icon.SetBinding(TextBlock.ForegroundProperty, new System.Windows.Data.Binding(nameof(Control.Foreground)) { Source = button });
        button.Content = icon;
        button.Width = 34;
        button.Padding = new Thickness(5);
        button.ToolTip = caption;
        AutomationProperties.SetName(button, caption);
        return button;
    }

    public static FrameworkElement ModuleTitle(string id, string title)
    {
        var badge = new Border
        {
            Width = 32, Height = 32, CornerRadius = new CornerRadius(10),
            Child = PanelIcons.Draw(id), Margin = new Thickness(0, 0, 9, 0),
        };
        badge.SetResourceReference(Border.BackgroundProperty, "SettingsAccentSoft");
        var row = new DockPanel { VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(badge);
        row.Children.Add(Text(title, 15, true));
        return new Viewbox { Child = row, StretchDirection = StretchDirection.DownOnly,
            HorizontalAlignment = HorizontalAlignment.Left };
    }

    public static StackPanel Stack(double top = 0) => new() { Margin = new Thickness(0, top, 0, 0) };

    public static Border Box(UIElement child, bool spaced = true)
    {
        var border = new Border { Child = child, Padding = new Thickness(12), BorderThickness = new Thickness(1) };
        border.SetResourceReference(Border.BackgroundProperty, "Card");
        border.SetResourceReference(Border.BorderBrushProperty, "Border");
        border.SetResourceReference(Border.CornerRadiusProperty, "Radius");
        if (spaced)
            border.SetResourceReference(FrameworkElement.MarginProperty, "Spacing");
        return border;
    }

    public static FrameworkElement Split(UIElement first, UIElement last)
    {
        var row = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(last, Dock.Right);
        row.Children.Add(last);
        row.Children.Add(first);
        return row;
    }

    public static StackPanel Buttons(params UIElement[] children)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var child in children)
        {
            if (child is FrameworkElement element && row.Children.Count > 0)
                element.Margin = new Thickness(5, 0, 0, 0);
            row.Children.Add(child);
        }
        return row;
    }

    public static void Gap(Panel parent, double height = 8) => parent.Children.Add(new Border { Height = height });

    public static TextBlock Note(string value)
    {
        var note = Text(value, 12);
        note.TextWrapping = TextWrapping.Wrap;
        note.TextTrimming = TextTrimming.None;
        note.Margin = new Thickness(0, 7, 0, 3);
        return note;
    }

    public static StackPanel NameAndDetail(string name, string detail)
    {
        var result = Stack();
        result.VerticalAlignment = VerticalAlignment.Center;
        result.Children.Add(Text(name, 13, true));
        result.Children.Add(Text(detail, 11, muted: true));
        return result;
    }

    public static void SetButtonTheme(Button button, bool active)
    {
        button.SetResourceReference(Control.BackgroundProperty, active ? "Accent" : "Card");
        button.SetResourceReference(Control.ForegroundProperty, active ? "AccentInk" : "Ink");
    }
}

internal interface IPanelCard : IDisposable
{
    string Id { get; }
    string Title { get; }
    FrameworkElement Build(bool detailed);
    int RefreshIntervalMilliseconds(bool detailed);
    System.Threading.Tasks.Task RefreshAsync(bool detailed);
    void Suspend();
}

internal abstract class PanelCard(string id, string title) : IPanelCard
{
    public string Id { get; } = id;
    public string Title { get; } = title;
    public abstract FrameworkElement Build(bool detailed);
    public virtual int RefreshIntervalMilliseconds(bool detailed) => 0;
    public virtual void Suspend() { }
    public virtual System.Threading.Tasks.Task RefreshAsync(bool detailed) => System.Threading.Tasks.Task.CompletedTask;
    public virtual void Dispose() { }
}
