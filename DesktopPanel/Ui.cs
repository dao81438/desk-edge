using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace DesktopPanel;

internal static class Ui
{
    public static TextBlock Text(string value, double size = 13, bool bold = false, bool muted = false)
    {
        var text = new TextBlock
        {
            Text = value, FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        if (muted)
            text.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
        return text;
    }

    public static TextBlock Icon(string glyph, double size = 15)
    {
        var icon = Text(glyph, size);
        icon.FontFamily = new FontFamily("Segoe MDL2 Assets");
        return icon;
    }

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

    public static TextBlock Note(string value) => new()
    {
        Text = value, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 7, 0, 3),
    };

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
